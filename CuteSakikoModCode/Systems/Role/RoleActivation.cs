using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Planting;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Normal;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     角色扮演系统的玩家级入口，不依赖遗物、不挂可见能力：
///     Mortis（莫提斯卡池）开局随机 5 条；其他角色拿到角色/相关卡后同样生效。
///     角色状态与临时 Buff / 敌人 Debuff 记录持久化到 RoleStorage，战斗结束清空。
/// </summary>
public static class RoleActivation
{
    private sealed class AppliedDebuff
    {
        public uint CombatId;
        public string Kind = "";
        public int Amount;
        public Creature? Target;
    }

    private sealed class AppliedBuff
    {
        public string Kind = "";
        public int Amount;
        /// <summary>施加前该能力的层数；-1 = 之前没有。用于扮演结束时恢复。</summary>
        public int PreviousAmount = -1;
    }

    private sealed class AlliedBuff
    {
        public Creature Target = null!;
        public string Kind = "";
        public int Amount;
    }

    private sealed class RoleState
    {
        public string RoleId = "";
        public int LastRound;
        public readonly List<AppliedBuff> Buffs = new();
        public readonly List<AlliedBuff> Allies = new();
        public readonly List<AppliedDebuff> Debuffs = new();
    }

    private static readonly Dictionary<Player, RoleState> States = new();

    public static string GetActiveRoleId(Player? player)
    {
        if (player == null) return "";
        if (States.TryGetValue(player, out var state)) return state.RoleId;
        return RoleStorage.GetActing(player).RoleId;
    }

    /// <summary>玩家回合开始：确保角色/剧本堆，随机换角色并结算一次。</summary>
    public static async Task EnsureForTurn(Player? player, ICombatState? combatState, PlayerChoiceContext? choiceContext = null)
    {
        try
        {
            if (player?.Creature == null || combatState == null) return;
            EnsureStartingRoles(player);
            if (!RoleStorage.HasRoles(player)) return;

            await ScriptCardPile.EnsureInitializedAsync(player);

            var state = GetState(player, combatState);
            if (state.LastRound == combatState.RoundNumber) return;
            state.LastRound = combatState.RoundNumber;

            await ExecuteTurn(player, combatState, state, choiceContext: choiceContext);
            SaveState(player, state);
            RolePortraitRenderer.RefreshRoleCards(player);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleActivation] EnsureForTurn failed: {ex.Message}");
        }
    }

    /// <summary>立即扮演指定角色（「医生你在吗」）：不随机、不等到下回合，结算后同样写回存档。</summary>
    public static async Task ActNow(Player? player, string roleId, PlayerChoiceContext? choiceContext = null)
    {
        try
        {
            if (player?.Creature == null) return;
            var combatState = player.Creature.CombatState;
            if (combatState == null) return;
            if (string.IsNullOrEmpty(roleId) || RoleCatalog.Get(roleId) == null) return;

            var state = GetState(player, combatState);
            state.LastRound = combatState.RoundNumber;
            await ExecuteTurn(player, combatState, state, roleId, choiceContext);
            SaveState(player, state);
            RolePortraitRenderer.RefreshRoleCards(player);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleActivation] ActNow failed: {ex.Message}");
        }
    }

    /// <summary>
    ///     剧本堆里的角色牌消失（如被「我不想看到你的脸」暂时移除）时的回退：
    ///     若正是本回合正在扮演的角色，立刻收掉它给的临时 Buff / 敌人 Debuff 和召唤物，
    ///     但**不**自动扮演下一个角色；本回合不再结算，下一次回合开始才重新选角色。
    /// </summary>
    public static async Task OnRoleCardRemoved(Player? player, string roleId, PlayerChoiceContext? choiceContext = null)
    {
        try
        {
            if (player?.Creature == null || string.IsNullOrEmpty(roleId)) return;
            var combatState = player.Creature.CombatState;
            if (combatState == null) return;

            var state = GetState(player, combatState);
            if (state.RoleId == roleId)
            {
                var ctx = choiceContext ?? new ThrowingPlayerChoiceContext();
                await RemoveTemporaryBuffs(player, state, ctx);
                await RemoveEnemyDebuffs(player, combatState, state, ctx);
                state.RoleId = "";
                // 保持 LastRound 为当前回合：保证本回合不会再自动挑选下一个角色。
                state.LastRound = combatState.RoundNumber;
                SaveState(player, state);
            }

            await RemoveDollForRole(player, roleId);
            RolePortraitRenderer.RefreshRoleCards(player);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleActivation] OnRoleCardRemoved failed: {ex.Message}");
        }
    }

    /// <summary>召唤类角色的玩偶仍在沿用这个角色时一并撤掉，避免角色牌没了玩偶还在演。</summary>
    private static async Task RemoveDollForRole(Player player, string roleId)
    {
        if (RoleCatalog.Get(roleId)?.IsSummon != true) return;

        var doll = player.PlayerCombatState?.GetPet<MortisDoll>();
        if (doll == null || !doll.IsAlive) return;
        if (doll.GetPower<MortisDollRolePower>()?.RoleId != roleId) return;

        await CreatureCmd.Kill(doll);

        if (player.Creature?.GetPower<MortisDollLinkPower>() is { } link)
            await PowerCmd.Remove(link);
    }

    /// <summary>开局时就把角色和剧本堆准备好（不用等进战斗）。</summary>
    public static void EnsureRunStart(IRunState? runState)
    {
        try
        {
            if (runState == null) return;
            foreach (var player in runState.Players)
            {
                if (player == null) continue;
                if (MutsumiArchetypeChoice.IsMortis(player) && RoleStorage.GetRoles(player).Count == 0)
                    RoleStorage.EnsureRoles(player, 5);
                if (!RoleStorage.HasRoles(player)) continue;
                _ = PopulatePileAsync(player);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleActivation] EnsureRunStart failed: {ex.Message}");
        }
    }

    private static async Task PopulatePileAsync(Player player)
    {
        try
        {
            await ScriptCardPile.EnsureInitializedAsync(player);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleActivation] PopulatePile failed: {ex.Message}");
        }
    }

    /// <summary>任何玩家获得新角色/相关卡后调用：补牌堆，下一次回合开始就会结算。</summary>
    public static void OnRoleGranted(Player? player)
    {
        if (player == null) return;
        _ = OnRoleGrantedAsync(player);
    }

    private static async Task OnRoleGrantedAsync(Player player)
    {
        try
        {
            if (player.Creature == null) return;
            await ScriptCardPile.EnsureInitializedAsync(player);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleActivation] OnRoleGranted failed: {ex.Message}");
        }
    }

    public static void Clear()
    {
        MortisDollCmd.Clear();
        foreach (var player in States.Keys.ToList())
        {
            if (player.Creature.GetPower<MortisDollLinkPower>() is { } link)
                _ = PowerCmd.Remove(link);
            RoleStorage.SetActing(player, "", 0, 0, 0);
            RoleStorage.SetBuffs(player, "");
            RoleStorage.SetDebuffs(player, "");
        }
        States.Clear();
    }

    private static RoleState GetState(Player player, ICombatState combatState)
    {
        if (States.TryGetValue(player, out var state)) return state;

        // 读档后内存状态为空，从存盘恢复当前角色、临时 Buff 计数和敌人 Debuff 记录。
        var saved = RoleStorage.GetActing(player);
        state = new RoleState { RoleId = saved.RoleId };

        var buffsData = RoleStorage.GetBuffs(player);
        if (!string.IsNullOrEmpty(buffsData))
        {
            foreach (var part in buffsData.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var bits = part.Split(':');
                if (bits.Length < 2) continue;
                if (!int.TryParse(bits[1], out var amount) || amount <= 0) continue;
                var previous = bits.Length >= 3 && int.TryParse(bits[2], out var prev) ? prev : -1;
                state.Buffs.Add(new AppliedBuff { Kind = bits[0], Amount = amount, PreviousAmount = previous });
            }
        }
        else
        {
            // 旧存档迁移：以前的 TempStrength/TempDexterity/TempThorns 就是累计贡献。
            if (saved.Strength > 0) state.Buffs.Add(new AppliedBuff { Kind = "STR", Amount = saved.Strength });
            if (saved.Dexterity > 0) state.Buffs.Add(new AppliedBuff { Kind = "DEX", Amount = saved.Dexterity });
            if (saved.Thorns > 0) state.Buffs.Add(new AppliedBuff { Kind = "THORNS", Amount = saved.Thorns });
        }

        foreach (var part in RoleStorage.GetDebuffs(player).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split(':');
            if (bits.Length != 3) continue;
            if (!uint.TryParse(bits[0], out var combatId)) continue;
            if (!int.TryParse(bits[2], out var amount) || amount <= 0) continue;
            var target = combatState.Enemies.FirstOrDefault(c => (c.CombatId ?? 0) == combatId && !c.IsDead);
            if (target == null) continue;
            state.Debuffs.Add(new AppliedDebuff
            {
                CombatId = combatId,
                Kind = bits[1],
                Amount = amount,
                Target = target
            });
        }

        States[player] = state;
        return state;
    }

    private static void SaveState(Player player, RoleState state)
    {
        RoleStorage.SetActing(player, state.RoleId, 0, 0, 0);
        RoleStorage.SetBuffs(player, string.Join(";",
            state.Buffs.Select(b => b.PreviousAmount >= 0
                ? $"{b.Kind}:{b.Amount}:{b.PreviousAmount}"
                : $"{b.Kind}:{b.Amount}")));
        RoleStorage.SetDebuffs(player, string.Join(";",
            state.Debuffs.Select(d => $"{d.CombatId}:{d.Kind}:{d.Amount}")));
    }

    private static async Task ExecuteTurn(Player player, ICombatState combatState, RoleState state, string? forcedRole = null, PlayerChoiceContext? choiceContext = null)
    {
        if (!string.IsNullOrEmpty(forcedRole))
        {
            // 立即扮演：不随机，先把上一个角色的临时效果收掉。
            // 玩偶/人偶同伤不再随角色切换消失，只在本场战斗结束时清理。
            var castCtx = choiceContext ?? new ThrowingPlayerChoiceContext();
            await RemoveTemporaryBuffs(player, state, castCtx);
            await RemoveEnemyDebuffs(player, combatState, state, castCtx);
            state.RoleId = forcedRole;
        }
        else
        {
            // 本场战斗被「我不想看到你的脸」暂时移除的角色不再参与自动扮演；
            // 剧本堆里已经没有卡的角色也不选（避免选到没有卡面的角色、伤害因 roleCard==null 不结算）。
            var roles = RoleStorage.GetRoles(player)
                .Where(r => !RoleStorage.IsRemovedForCombat(player, r))
                .ToList();
            var pileRoleIds = ScriptCardPile.Get(player)?.Cards.OfType<RoleCard>()
                .Select(c => c.RoleId)
                .Where(id => !string.IsNullOrEmpty(id))
                .ToHashSet();
            if (pileRoleIds is { Count: > 0 })
                roles = roles.Where(pileRoleIds.Contains).ToList();
            if (roles.Count > 0)
            {
                var next = player.RunState.Rng.UpFront.NextItem(roles) ?? "";
                if (!string.IsNullOrEmpty(next))
                {
                    // 玩偶/人偶同伤不再随角色切换消失，只在本场战斗结束时清理。
                    // 上一次扮演结束：先清掉临时 Buff 和给敌人的 Debuff，再进入这次的角色。
                    var castCtx = choiceContext ?? new ThrowingPlayerChoiceContext();
                    await RemoveTemporaryBuffs(player, state, castCtx);
                    await RemoveEnemyDebuffs(player, combatState, state, castCtx);
                    state.RoleId = next;
                }
            }
        }

        var role = RoleCatalog.Get(state.RoleId);
        if (role == null) return;

        // 这回合自动扮演的是哪张：屏幕中央预览 0.7 秒，再飞回剧本堆。
        _ = RolePlayPreview.Play(player, state.RoleId);

        // 由 Hook.AfterPlayerTurnStart 传入的队列上下文（或卡牌打出的 choiceContext）优先；
        // 旧的 fire-and-forget 路径才会退回 ThrowingPlayerChoiceContext（抽到需要选牌的牌会抛异常）。
        var ctx = choiceContext ?? new ThrowingPlayerChoiceContext();

        if (role.IsSummon)
        {
            // 召唤意图：召唤/刷新 Mortis 玩偶；负面爪牙效果跳过。
            await MortisDollCmd.SummonOrSwitch(player, state.RoleId, ctx);
            return;
        }

        var e = role.EffectData;
        var roleCard = ScriptCardPile.Get(player)?.Cards.OfType<RoleCard>()
            .FirstOrDefault(c => c.RoleId == state.RoleId);

        if (e.Damage > 0 && roleCard != null)
        {
            // 每一段单独随机目标：投掷物飞向该段目标并命中同一个敌人，避免特效和伤害脱节。
            var hits = Math.Max(1, e.Hits);
            var targets = combatState.Enemies.Where(c => !c.IsDead).ToList();
            var projectileVfx = RoleVfx.CustomVfx(role.MonsterName);
            var hitVfx = RoleVfx.HitVfx(role.MonsterName);
            var rng = player.RunState.Rng.CombatTargets;

            for (var hit = 0; hit < hits; hit++)
            {
                targets = combatState.Enemies.Where(c => !c.IsDead).ToList();
                if (targets.Count == 0) break;

                var target = rng.NextItem(targets);
                if (target == null) break;

                if (projectileVfx != null)
                    await RoleVfx.PlayProjectileAsync(player, projectileVfx, target);

                // Unpowered：不吃力量/活力/言刃等任何加成，也不会消耗它们。
                var attack = DamageCmd.Attack(e.Damage)
                    .WithHitCount(1)
                    .FromCard(roleCard, null)
                    .Unpowered()
                    .Targeting(target);
                if (hitVfx != null)
                    attack = attack.WithHitFx(hitVfx);
                await attack.Execute(ctx);
            }
        }

        if (e.Block > 0)
            await CreatureCmd.GainBlock(player.Creature, e.Block, ValueProp.Move, null);

        // 强化类意图按「所有盟友」结算：自己、莫提斯玩偶、其他玩家都吃到。
        await ApplyAlliedBuff<StrengthPower>(ctx, player, state, e.Strength, "STR", e.BuffTarget);
        await ApplyAlliedBuff<DexterityPower>(ctx, player, state, e.Dexterity, "DEX", e.BuffTarget);
        await ApplyAlliedBuff<ThornsPower>(ctx, player, state, e.Thorns, "THORNS", e.BuffTarget);

        if (e.Vulnerable > 0)
            await ApplyDebuff<VulnerablePower>(player, combatState, state, ctx, "VULN", e.Vulnerable);

        if (e.Frail > 0)
            await ApplyDebuff<FrailPower>(player, combatState, state, ctx, "FRAIL", e.Frail);

        if (e.Weak > 0)
            await ApplyDebuff<WeakPower>(player, combatState, state, ctx, "WEAK", e.Weak);

        if (e.Shrink > 0)
            await ApplyDebuff<ShrinkPower>(player, combatState, state, ctx, "SHRINK", e.Shrink);

        if (e.HealAmount > 0)
            await CreatureCmd.Heal(player.Creature, e.HealAmount);

        if (e.HealPercent)
        {
            var lost = player.Creature.MaxHp - player.Creature.CurrentHp;
            var amount = (int)Math.Ceiling(lost * 0.1m);
            if (amount > 0) await CreatureCmd.Heal(player.Creature, amount);
        }

        if (e.PlantRandom > 0)
            await PlantRandomCards(player, e.PlantRandom, e.PlantUpgraded || roleCard?.IsUpgraded == true);

        if (e.RetainHand)
        {
            var before = player.Creature.GetPower<RetainHandPower>()?.Amount ?? 0;
            await PowerCmd.Apply<RetainHandPower>(ctx, player.Creature, 1m, player.Creature, roleCard);
            var after = player.Creature.GetPower<RetainHandPower>()?.Amount ?? 0;
            if (after > before)
                state.Buffs.Add(new AppliedBuff
                {
                    Kind = "RETAIN",
                    Amount = after - before,
                    PreviousAmount = before
                });
        }

        if (e.UpgradeHandOnUpgrade && roleCard?.IsUpgraded == true)
            UpgradeHandCards(player);

        if (e.DrawCards > 0)
        {
            var draws = roleCard?.IsUpgraded == true && e.DrawCardsUpgraded > 0
                ? e.DrawCardsUpgraded
                : e.DrawCards;
            await CardPileCmd.Draw(ctx, draws, player);
        }

        if (e.GainEnergy > 0)
            await PlayerCmd.GainEnergy(e.GainEnergy, player);

        if (e.HardToKill > 0 || e.HardToKillUpgraded > 0)
        {
            var amount = roleCard?.IsUpgraded == true && e.HardToKillUpgraded > 0
                ? e.HardToKillUpgraded
                : e.HardToKill;
            if (amount > 0)
            {
                // 难以灭杀是「单次伤害上限」buff：层数越低越强，重复扮演取更优值，不叠成更弱的层数。
                var existing = player.Creature.GetPower<HardToKillPower>();
                var before = existing?.Amount ?? 0;
                var applied = false;
                if (existing == null)
                {
                    await PowerCmd.Apply<HardToKillPower>(
                        ctx, player.Creature, amount, player.Creature, roleCard);
                    applied = true;
                }
                else if (existing.Amount > amount)
                {
                    existing.SetAmount(amount);
                    applied = true;
                }

                // 已有更强（更低）的层数时不覆盖，也不登记回退。
                if (applied)
                    state.Buffs.Add(new AppliedBuff
                    {
                        Kind = "H2K",
                        Amount = amount,
                        PreviousAmount = before
                    });
            }
        }
        if (e.SuppressOwnPowers)
        {
            // 专属角色「莫提斯」：暂时移除自身所有能力；升级版只移除负面效果。
            // 被移除的 Power 原样保存在 MortisSuppressPower 中，扮演结束时由 RemoveTemporaryBuffs 返还。
            if (player.Creature.GetPower<MortisSuppressPower>() is { } existing)
                await existing.RestoreAndRemove(ctx);
            var suppress = (MortisSuppressPower)ModelDb.Power<MortisSuppressPower>().ToMutable();
            suppress.DebuffsOnly = roleCard?.IsUpgraded == true;
            await PowerCmd.Apply(ctx, suppress, player.Creature, 1m, player.Creature, roleCard);
        }
    }

    /// <summary>升级手牌中的所有可升级牌；角色卡升级版专用。</summary>
    private static void UpgradeHandCards(Player player)
    {
        var hand = PileType.Hand.GetPile(player);
        if (hand == null) return;
        foreach (var card in hand.Cards.ToList())
        {
            if (!card.IsUpgradable) continue;
            // 自动扮演不弹升级预览，避免回合开始时连续弹卡。
            CardCmd.Upgrade(card, CardPreviewStyle.None);
        }
    }

    /// <summary>
    ///     随机种植：动态检索所有 <see cref="PlantingCardBase" />（黄瓜、茄子及未来植物），
    ///     逐个新建、按需升级，再放进种植堆。种植槽不足时整次跳过。
    /// </summary>
    private static async Task PlantRandomCards(Player player, int count, bool upgraded)
    {
        if (count <= 0 || !PlantingCardPile.CanPlant(player, count)) return;
        // 战斗内生成的牌必须登记进 CombatState：RunState.CreateCard 只登记 RunState，
        // 这样种出的卡从种植牌堆手动打出时会被 AddDuringManualCardPlay 的 ContainsCard 拒绝。
        var combatState = player.Creature?.CombatState;
        if (combatState == null) return;

        var pool = ModelDb.AllCardPools
            .SelectMany(p => p.AllCards)
            .Where(c => c is PlantingCardBase)
            .GroupBy(c => c.Id)
            .Select(g => g.First())
            .ToList();
        if (pool.Count == 0) return;

        var pileType = PlantingCardPile.GetPileType();
        var plantedTurn = player.PlayerCombatState?.TurnNumber ?? 0;
        for (var i = 0; i < count; i++)
        {
            var template = player.RunState.Rng.CombatCardSelection.NextItem(pool);
            if (template == null) break;

            var card = combatState.CreateCard(template, player);
            if (upgraded && card.IsUpgradable)
            {
                card.UpgradeInternal();
                card.FinalizeUpgradeInternal();
            }

            if (card is PlantingCardBase plant)
                plant.PlantedTurn = plantedTurn;

            await CardPileCmd.AddGeneratedCardToCombat(card, pileType, player);
        }
    }

    private static async Task ApplyDebuff<T>(
        Player player,
        ICombatState combatState,
        RoleState state,
        PlayerChoiceContext ctx,
        string kind,
        int amount) where T : PowerModel
    {
        foreach (var enemy in combatState.Enemies.ToList())
        {
            if (enemy.IsDead) continue;
            var before = enemy.GetPower<T>()?.Amount ?? 0;
            await PowerCmd.Apply<T>(ctx, enemy, amount, player.Creature, null);
            var delta = (enemy.GetPower<T>()?.Amount ?? 0) - before;
            if (delta <= 0) continue; // 被神器等挡掉时不记，避免误扣别人的层数
            state.Debuffs.Add(new AppliedDebuff
            {
                CombatId = enemy.CombatId ?? 0,
                Kind = kind,
                Amount = delta,
                Target = enemy
            });
        }
    }

    private static async Task RemoveEnemyDebuffs(Player player, ICombatState combatState, RoleState state, PlayerChoiceContext ctx)
    {
        if (state.Debuffs.Count == 0) return;
        foreach (var debuff in state.Debuffs.ToList())
        {
            var target = debuff.Target;
            if (target == null || target.IsDead) continue;

            // 按当前实际层数封顶，只扣掉自己施加的那部分。
            switch (debuff.Kind)
            {
                case "VULN":
                {
                    var take = Math.Min(target.GetPower<VulnerablePower>()?.Amount ?? 0, debuff.Amount);
                    if (take > 0) await PowerCmd.Apply<VulnerablePower>(ctx, target, -take, player.Creature, null);
                    break;
                }
                case "FRAIL":
                {
                    var take = Math.Min(target.GetPower<FrailPower>()?.Amount ?? 0, debuff.Amount);
                    if (take > 0) await PowerCmd.Apply<FrailPower>(ctx, target, -take, player.Creature, null);
                    break;
                }
                case "WEAK":
                {
                    var take = Math.Min(target.GetPower<WeakPower>()?.Amount ?? 0, debuff.Amount);
                    if (take > 0) await PowerCmd.Apply<WeakPower>(ctx, target, -take, player.Creature, null);
                    break;
                }
                case "SHRINK":
                {
                    var take = Math.Min(target.GetPower<ShrinkPower>()?.Amount ?? 0, debuff.Amount);
                    if (take > 0) await PowerCmd.Apply<ShrinkPower>(ctx, target, -take, player.Creature, null);
                    break;
                }
            }
        }
        state.Debuffs.Clear();
    }

    private static async Task RemoveTemporaryBuffs(Player player, RoleState state, PlayerChoiceContext ctx)
    {
        if (player.Creature == null) return;
        // 「莫提斯」扮演结束：先把被暂时移除的能力原样放回，再清理其它临时 Buff。
        if (player.Creature.GetPower<MortisSuppressPower>() is { } suppress)
            await suppress.RestoreAndRemove(ctx);
        foreach (var buff in state.Buffs.ToList())
        {
            // 按当前实际层数封顶，只扣掉自己施加的那部分。
            switch (buff.Kind)
            {
                case "STR":
                {
                    var take = Math.Min(player.Creature.GetPower<StrengthPower>()?.Amount ?? 0, buff.Amount);
                    if (take > 0) await PowerCmd.Apply<StrengthPower>(ctx, player.Creature, -take, player.Creature, null);
                    break;
                }
                case "DEX":
                {
                    var take = Math.Min(player.Creature.GetPower<DexterityPower>()?.Amount ?? 0, buff.Amount);
                    if (take > 0) await PowerCmd.Apply<DexterityPower>(ctx, player.Creature, -take, player.Creature, null);
                    break;
                }
                case "THORNS":
                {
                    var take = Math.Min(player.Creature.GetPower<ThornsPower>()?.Amount ?? 0, buff.Amount);
                    if (take > 0) await PowerCmd.Apply<ThornsPower>(ctx, player.Creature, -take, player.Creature, null);
                    break;
                }
                case "H2K":
                {
                    var power = player.Creature.GetPower<HardToKillPower>();
                    if (power == null) break;
                    if (buff.PreviousAmount > 0) power.SetAmount(buff.PreviousAmount);
                    else await PowerCmd.Remove(power);
                    break;
                }
                case "RETAIN":
                {
                    var power = player.Creature.GetPower<RetainHandPower>();
                    if (power == null) break;
                    if (buff.PreviousAmount > 0) power.SetAmount(buff.PreviousAmount);
                    else await PowerCmd.Remove(power);
                    break;
                }
            }
        }
        state.Buffs.Clear();

        foreach (var buff in state.Allies.ToList())
        {
            if (buff.Target == null || buff.Target.IsDead) continue;
            switch (buff.Kind)
            {
                case "STR":
                {
                    var take = Math.Min(buff.Target.GetPower<StrengthPower>()?.Amount ?? 0, buff.Amount);
                    if (take > 0) await PowerCmd.Apply<StrengthPower>(ctx, buff.Target, -take, player.Creature, null);
                    break;
                }
                case "DEX":
                {
                    var take = Math.Min(buff.Target.GetPower<DexterityPower>()?.Amount ?? 0, buff.Amount);
                    if (take > 0) await PowerCmd.Apply<DexterityPower>(ctx, buff.Target, -take, player.Creature, null);
                    break;
                }
                case "THORNS":
                {
                    var take = Math.Min(buff.Target.GetPower<ThornsPower>()?.Amount ?? 0, buff.Amount);
                    if (take > 0) await PowerCmd.Apply<ThornsPower>(ctx, buff.Target, -take, player.Creature, null);
                    break;
                }
            }
        }
        state.Allies.Clear();
    }

    /// <summary>把强化效果施加到所有存活盟友，并记录每只盟友实际获得的层数。</summary>
    private static async Task ApplyAlliedBuff<T>(PlayerChoiceContext ctx, Player player, RoleState state,
        int amount, string kind, BuffTargetKind target) where T : PowerModel
    {
        if (amount <= 0 || player.Creature?.CombatState == null) return;
        var sideCreatures = player.Creature.CombatState.GetCreaturesOnSide(player.Creature.Side)
            .Where(c => !c.IsDead)
            .ToList();

        // 意图解析出的对象：只自己 / 只其他盟友 / 自己和所有盟友。
        var allies = target switch
        {
            BuffTargetKind.Self => new List<Creature> { player.Creature },
            BuffTargetKind.AlliesOnly => sideCreatures.Where(c => c != player.Creature).ToList(),
            _ => sideCreatures
        };

        foreach (var ally in allies)
        {
            var before = ally.GetPower<T>()?.Amount ?? 0;
            await PowerCmd.Apply<T>(ctx, ally, amount, player.Creature, null);
            var delta = (ally.GetPower<T>()?.Amount ?? 0) - before;
            if (delta <= 0) continue;
            if (ally == player.Creature)
                state.Buffs.Add(new AppliedBuff { Kind = kind, Amount = delta });
            else
                state.Allies.Add(new AlliedBuff { Target = ally, Kind = kind, Amount = delta });
        }
    }
    /// <summary>Mortis 由莫提斯卡池给 5 条；其他角色不自动补。</summary>
    private static void EnsureStartingRoles(Player player)
    {
        if (MutsumiArchetypeChoice.IsMortis(player) && RoleStorage.GetRoles(player).Count == 0)
            RoleStorage.EnsureRoles(player, 5);
    }
}
