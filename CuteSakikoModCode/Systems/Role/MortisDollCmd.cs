using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Normal;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Powers.Mocks;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using MinionLib.Commands;
using MinionLib.Minion;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     Mortis 玩偶召唤/切换命令。
///     通过 MinionLib 的 MinionCmd.AddMinion 召唤并纳入随从布局/重排体系。
/// </summary>
public static class MortisDollCmd
{
    public const string AnonWangAttack = "ANONWANG_ATTACK";
    public const string AnonWangDefend = "ANONWANG_DEFEND";
    public const string SmallChocolateSnailSummon = "SMALL_CHOCOLATE_SNAIL_SUMMON";

    private static readonly Dictionary<Creature, RoleEffects> DollIntentEffects = new();
    private static readonly Dictionary<Creature, bool> DollExplodes = new();
    private static readonly Dictionary<Creature, SummonProxy> DollProxies = new();

    /// <summary>0.107~0.115 的 MonsterModel 都把状态机存在这个私有字段里，没有公开 setter。</summary>
    private static readonly FieldInfo? MonsterMoveStateField = typeof(MonsterModel)
        .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
        .FirstOrDefault(f => typeof(MonsterMoveStateMachine).IsAssignableFrom(f.FieldType));

    /// <summary>Proxy 的 Creature 指向玩偶；玩偶自己的 MonsterModel 也挂上同一个状态机，供 RollMove/分支判断使用。</summary>
    private sealed record SummonProxy(MonsterModel Monster, string SourceId, MonsterMoveStateMachine Machine);

    /// <summary>记录玩偶当前复制的意图效果，供回合结束时真正执行。</summary>
    public static void SetIntentEffects(Creature doll, RoleEffects effects) => DollIntentEffects[doll] = effects;

    /// <summary>玩家回合结束时：玩偶按当前复制的意图行动（攻击敌人/格挡/强化/削弱/回复）。</summary>
    public static async Task ActDoll(Creature doll)
    {
        if (doll == null || doll.IsDead)
        {
            if (doll != null) ForgetDoll(doll);
            return;
        }

        // 玩家已经死亡时，玩偶不再行动，并立即清掉，避免死亡队友的玩偶继续输出。
        var owner = doll.PetOwner;
        if (owner?.Creature is { IsAlive: false })
        {
            await CreatureCmd.Kill(doll);
            return;
        }

        var combatState = doll.CombatState;
        if (combatState == null) return;

        // 召唤意图：用被召唤怪物完整的原生状态机行动（不再只复制单个 MoveState 的数值）。
        if (DollProxies.ContainsKey(doll))
        {
            await ActProxyMove(doll);
            return;
        }

        if (!DollIntentEffects.TryGetValue(doll, out var e)) return;
        if (e == default) return;

        var ctx = new ThrowingPlayerChoiceContext();
        var monsters = combatState.Enemies.Where(x => !x.IsDead).ToList();

        if (e.Damage > 0 && monsters.Count > 0)
        {
            var attack = DamageCmd.Attack(e.Damage)
                .WithHitCount(Math.Max(1, e.Hits))
                .FromMonster(doll.Monster!)
                .TargetingRandomOpponents(combatState);
            if (RoleVfx.HitVfx(doll.Monster?.Id.Entry ?? "") is { } hitVfx)
                attack = attack.WithHitFx(hitVfx);
            await attack.Execute(ctx);
        }

        if (e.Block > 0)
            await CreatureCmd.GainBlock(doll, e.Block, ValueProp.Move, null);

        // 强化类意图给所有盟友（玩偶、玩家、其他玩家），不是只给自己。
        var sideAllies = combatState.GetCreaturesOnSide(doll.Side).Where(x => !x.IsDead).ToList();
        var allies = e.BuffTarget switch
        {
            BuffTargetKind.Self => new List<Creature> { doll },
            BuffTargetKind.AlliesOnly => sideAllies.Where(x => x != doll).ToList(),
            _ => sideAllies
        };
        foreach (var ally in allies)
        {
            if (e.Strength > 0) await PowerCmd.Apply<StrengthPower>(ctx, ally, e.Strength, doll, null);
            if (e.Dexterity > 0) await PowerCmd.Apply<DexterityPower>(ctx, ally, e.Dexterity, doll, null);
            if (e.Thorns > 0) await PowerCmd.Apply<ThornsPower>(ctx, ally, e.Thorns, doll, null);
        }

        foreach (var enemy in monsters)
        {
            if (e.Vulnerable > 0) await PowerCmd.Apply<VulnerablePower>(ctx, enemy, e.Vulnerable, doll, null);
            if (e.Frail > 0) await PowerCmd.Apply<FrailPower>(ctx, enemy, e.Frail, doll, null);
            if (e.Weak > 0) await PowerCmd.Apply<WeakPower>(ctx, enemy, e.Weak, doll, null);
            if (e.Shrink > 0) await PowerCmd.Apply<ShrinkPower>(ctx, enemy, e.Shrink, doll, null);
        }

        if (e.HealAmount > 0)
            await CreatureCmd.Heal(doll, e.HealAmount);
        else if (e.HealPercent)
        {
            var lost = doll.MaxHp - doll.CurrentHp;
            var amount = (int)Math.Ceiling(lost * 0.1m);
            if (amount > 0) await CreatureCmd.Heal(doll, amount);
        }

        // 爆炸类意图（活雾的气态炸弹等）：造成伤害后自身死亡。
        if (DollExplodes.TryGetValue(doll, out var explodes) && explodes && !doll.IsDead)
            await CreatureCmd.Kill(doll);
    }

    /// <summary>执行玩偶当前的原生 MoveState，并把状态机推进到下一招。</summary>
    private static async Task ActProxyMove(Creature doll)
    {
        if (!DollProxies.TryGetValue(doll, out var proxy)) return;
        var monster = doll.Monster;
        var machine = monster?.MoveStateMachine;
        var combatState = doll.CombatState;
        if (monster == null || machine == null || combatState == null || !ReferenceEquals(machine, proxy.Machine))
        {
            ForgetDoll(doll);
            return;
        }

        // 刚换上新状态机但首招 RollMove 失败时仍是默认 UNSET_MOVE，不能拿去执行。
        var move = monster.NextMove;
        if (move == null || string.Equals(move.Id, "UNSET_MOVE", StringComparison.Ordinal))
            return;

        var monsters = combatState.Enemies.Where(x => !x.IsDead).ToList();
        if (monsters.Count == 0) return;

        // 原生 perform 以 proxy 为模型实例、以玩偶为 Creature：天然支持爆炸后自毁、
        // 能力/特殊行为以及完整的技能序列。执行完必须通知状态机，下一回合 RollMove 才会按 FollowUpState 前进。
        // 召唤意图的原生 perform 会把援军加进「敌方」列表（TwoTailedRat 的 CALL_FOR_BACKUP 等），
        // 复制到玩家侧的玩偶上只会资敌；这类意图保留显示并空过这一招，继续推进状态机。
        if (!move.Intents.OfType<SummonIntent>().Any())
        {
            // 加状态牌的原版招式（EyeWithTeeth 的 Distract 等）内部按「目标是玩家」取 target.Player，
            // 传敌人会空引用；这类招式改为对玩偶的主人结算，状态牌进入主人的牌堆。
            // 其余攻击/格挡/强化/削弱仍以敌方存活单位为目标（玩家的敌方就是玩偶的敌方）。
            var targets = move.Intents.OfType<StatusIntent>().Any()
                ? GetStatusCardTargets(doll, combatState)
                : monsters;
            try
            {
                await move.PerformMove(targets);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn($"[MortisDollCmd] Native move {proxy.SourceId}/{move.Id} failed: {ex}");
            }
        }
        machine.OnMovePerformed(move);

        if (doll.IsDead || combatState.Enemies.All(x => x.IsDead))
        {
            ForgetDoll(doll);
            return;
        }

        var owner = doll.PetOwner;
        if (owner?.Creature is { IsAlive: false }) return;

        TryRollNextDollMove(doll, proxy, combatState);
    }

    private static IReadOnlyList<Creature> GetStatusCardTargets(Creature doll, ICombatState combatState)
    {
        var owner = doll.PetOwner ?? doll.Player;
        if (owner?.Creature is { IsAlive: true } self)
            return new List<Creature> { self };
        return combatState.PlayerCreatures.Where(x => !x.IsDead).ToList();
    }

    private static void ForgetDoll(Creature doll)
    {
        DollProxies.Remove(doll);
        DollIntentEffects.Remove(doll);
        DollExplodes.Remove(doll);
        DollSummonPowers.Remove(doll);
    }

    /// <summary>清掉本场战斗的玩偶缓存（战斗结束时由 RoleActivation.Clear 调用）。</summary>
    public static void Clear()
    {
        DollProxies.Clear();
        DollIntentEffects.Clear();
        DollExplodes.Clear();
        DollSummonPowers.Clear();
    }

    /// <summary>通过 MinionLib 召唤随从：交给 MinionLib 设置站位并纳入随从重排，视觉缩放保持 0.8。</summary>
    public static async Task<Creature?> AddMortis(Player player, PlayerChoiceContext? choiceContext = null)
    {
        if (player?.Creature?.CombatState == null) return null;

        var ctx = choiceContext ?? new ThrowingPlayerChoiceContext();
        var doll = await MinionCmd.AddMinion<MortisDoll>(ctx, player, new MinionSummonOptions(
            Position: MinionPosition.Back));
        if (doll == null) return null;

        var node = NCombatRoom.Instance?.GetCreatureNode(doll);
        if (node != null) node.Scale = new Vector2(0.8f, 0.8f);
        return doll;
    }

    /// <summary>
    /// 取被召唤怪物的可变副本，生成它自己的完整 MoveStateMachine（只读的 canonical 没有状态机，
    /// 之前直接读 summoned.MoveStateMachine 会得到 null），再把同一个状态机挂到玩偶的 MonsterModel 上。
    /// 这样玩偶就能通过原版 RollMove 依据 FollowUpState / 条件分支 / 权重与历史来选招。
    /// </summary>
    private static bool TryAdoptMoveSet(Creature doll, MonsterModel summoned, out SummonProxy proxy)
    {
        proxy = null!;
        try
        {
            var proxyMonster = summoned.ToMutable();
            proxyMonster.Creature = doll;
            proxyMonster.ResetStateMachine();
            proxyMonster.SetUpForCombat();
            try { proxyMonster.RunRng = doll.Monster!.RunRng; }
            catch (InvalidOperationException) { /* 克隆体已经带了 RunRng 时沿用 */ }

            var machine = proxyMonster.MoveStateMachine;
            if (machine == null || MonsterMoveStateField == null) return false;

            // OVICOPTER 的召唤意图：原版先产 ToughEgg（蛋阶段只有 HATCH_MOVE 破壳招），
            // 孵化后才进入 NIBBLE_MOVE。玩偶跳过蛋阶段，直接把当前状态切到孵化后的意图组
            // （ToughEgg.AfterHatchedState = NIBBLE_MOVE；本游戏没有独立的 ToughEggHatchling 模型类）。
            if (proxyMonster is ToughEgg egg)
            {
                egg.IsHatched = true;
                if (egg.AfterHatchedState is { } hatched)
                    machine.ForceCurrentState(hatched);
            }

            MonsterMoveStateField.SetValue(doll.Monster, machine);
            proxy = new SummonProxy(proxyMonster, summoned.Id.Entry, machine);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[MortisDollCmd] TryAdoptMoveSet({summoned.Id.Entry}) failed: {ex}");
            return false;
        }
    }

    /// <summary>用玩偶模型自己的 RollMove 选下一招（随机分支读取的也是玩偶身上的同一台状态机）。</summary>
    private static bool TryRollNextDollMove(Creature doll, SummonProxy proxy, ICombatState combatState)
    {
        try
        {
            var monster = doll.Monster;
            var machine = monster?.MoveStateMachine;
            if (monster == null || machine == null || !ReferenceEquals(machine, proxy.Machine)) return false;

            monster.RollMove(combatState.PlayerCreatures);
            var next = monster.NextMove;

            // proxy 是 MoveState 闭包捕获的模型实例；同步它的 NextMove，并让 SetMoveImmediate 刷新原生意图 UI。
            proxy.Monster.SetMoveImmediate(next, true);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[MortisDollCmd] RollNextMove({proxy.SourceId}) failed: {ex}");
            return false;
        }
    }
    private static readonly Dictionary<Creature, List<PowerModel>> DollSummonPowers = new();

    /// <summary>玩偶能力跟随新召唤物：先移除上一套复制的能力，再复制新召唤物的 Buff 能力。</summary>
    private static async Task ApplySummonedPowers(Player player, Creature doll, string roleId)
    {
        var ctx = new ThrowingPlayerChoiceContext();

        if (DollSummonPowers.TryGetValue(doll, out var oldPowers))
        {
            foreach (var power in oldPowers.ToList())
                if (power != null && power.Owner == doll)
                    await PowerCmd.Remove(power);
            oldPowers.Clear();
        }

        var role = RoleCatalog.Get(roleId);
        if (role?.IsSummon != true || string.IsNullOrEmpty(role.SecondMonsterName)) return;

        var combatState = doll.CombatState;
        if (combatState == null) return;

        var key = NormalizeKey(role.SecondMonsterName!);
        var source = combatState.Enemies.FirstOrDefault(enemy =>
            enemy.Monster != null && NormalizeKey(enemy.Monster.Id.Entry).EndsWith(key, StringComparison.Ordinal));

        var copied = new List<PowerModel>();
        if (source != null)
        {
            foreach (var power in source.Powers.Where(p => p.TypeForCurrentAmount == PowerType.Buff).ToList())
            {
                var canonical = ModelDb.GetById<PowerModel>(power.Id);
                if (canonical == null) continue;
                await PowerCmd.Apply(ctx, canonical.ToMutable(), doll, power.Amount, doll, null);
                var applied = doll.Powers.FirstOrDefault(p => p.Id.Equals(power.Id));
                if (applied != null) copied.Add(applied);
            }
        }
        else if (key.Contains("PARAFRIGHT", StringComparison.Ordinal))
        {
            // 寄生惧魔：每回合开始自动复活并保留力量。
            await PowerCmd.Apply<IllusionPower>(ctx, doll, 1m, doll, null);
            if (doll.GetPower<IllusionPower>() is { } applied)
                copied.Add(applied);
        }
        else if (roleId == SmallChocolateSnailSummon)
        {
            // 没找到实际召唤物时，按原版小巧克力螺的 1~10 随机「美味」兜底。
            var delicious = player.RunState.Rng.MonsterAi.NextInt(1, 11);
            await PowerCmd.Apply<DeliciousPower>(ctx, doll, delicious, doll, null);
            if (doll.GetPower<DeliciousPower>() is { } applied)
                copied.Add(applied);
        }

        DollSummonPowers[doll] = copied;
    }

    private static string NormalizeKey(string value) => value.Replace(' ', '_').ToUpperInvariant();
    /// <summary>
    ///     召唤或切换玩偶角色。
    ///     没玩偶：召唤 5 HP 玩偶，挂角色/链接。
    ///     有玩偶：移除旧角色意图（直接改 RoleId），+5 当前血量；满血时 +5 上限。
    /// </summary>
    public static async Task SummonOrSwitch(Player player, string roleId, PlayerChoiceContext? choiceContext = null)
    {
        if (player?.Creature?.CombatState == null) return;

        var ctx = choiceContext ?? new ThrowingPlayerChoiceContext();
        var doll = player.PlayerCombatState?.GetPet<MortisDoll>();

        if (doll == null || !doll.IsAlive)
        {
            doll = await AddMortis(player, ctx);
            if (doll == null) return;
            await PowerCmd.Apply<MortisDollRolePower>(ctx, doll, 1m, null, null);
            var newRole = doll.GetPower<MortisDollRolePower>();
            if (newRole != null) newRole.RoleId = roleId;

            await PowerCmd.Apply<MortisDollLinkPower>(ctx, player.Creature, 1m, null, null);
        }
        else
        {
            if (doll.CurrentHp >= doll.MaxHp)
                await CreatureCmd.GainMaxHp(doll, 5m);
            else
                await CreatureCmd.Heal(doll, 5m);

            var role = doll.GetPower<MortisDollRolePower>();
            if (role == null)
            {
                await PowerCmd.Apply<MortisDollRolePower>(ctx, doll, 1m, null, null);
                role = doll.GetPower<MortisDollRolePower>();
            }
            if (role != null) role.RoleId = roleId;
        }

        // 召唤爪牙意图 → 玩偶保留（不消失），能力换成新角色召唤物的能力。
        await ApplySummonedPowers(player, doll, roleId);

        await SyncIntent(doll, RoleCatalog.Get(roleId));

        // 换角色后刷新剧本堆卡面与「正在扮演」泛光。
        RolePortraitRenderer.RefreshRoleCards(player);
    }

    /// <summary>
    /// 召唤意图：把被召唤怪物的完整 MoveStateMachine（全部招式、FollowUp、条件分支、随机权重与历史）
    /// 复制到玩偶；同一个召唤物再次被扮演时保留当前推进位置。找不到目标才退回通用意图图标。
    /// </summary>
    private static async Task SyncIntent(Creature doll, RoleDef? role)
    {
        var monster = doll.Monster;
        if (monster == null) return;

        // 召唤类：直接接管被召唤怪物的整组意图（小巧克力螺/眼牙等），而不是显示「召唤」图标。
        if (role?.IsSummon == true && !string.IsNullOrEmpty(role.SecondMonsterName))
        {
            var summoned = RoleCatalog.FindMonster(role.SecondMonsterName!);
            if (summoned != null)
            {
                var sourceId = summoned.Id.Entry;
                if (DollProxies.TryGetValue(doll, out var existing) &&
                    string.Equals(existing.SourceId, sourceId, StringComparison.Ordinal) &&
                    ReferenceEquals(monster.MoveStateMachine, existing.Machine))
                {
                    // 同一只召唤物：保留状态机已经推进到的位置，不重置整套意图。
                    return;
                }

                if (TryAdoptMoveSet(doll, summoned, out var adopted))
                {
                    DollProxies[doll] = adopted;
                    DollIntentEffects.Remove(doll);
                    DollExplodes.Remove(doll);
                    if (doll.CombatState is { } combatState && TryRollNextDollMove(doll, adopted, combatState))
                        return;
                    // 首招没 Roll 出来时不能留下指向旧状态机的 NextMove；撤掉代理走通用兜底。
                    DollProxies.Remove(doll);
                }
            }
        }

        // 找不到/无法克隆时退回通用召唤意图。必须先撤掉旧代理并恢复玩偶自己的空状态机，
        // 否则 ActDoll 仍会按旧代理的原生招式行动。
        if (DollProxies.Remove(doll))
        {
            try
            {
                monster.ResetStateMachine();
                monster.SetUpForCombat();
            }
            catch (Exception ex)
            {
                Log.Warn($"[MortisDollCmd] Reset move state machine failed: {ex.Message}");
            }
        }
        DollIntentEffects.Remove(doll);
        DollExplodes.Remove(doll);

        var e = role?.EffectData ?? new RoleEffects();
        var intents = new List<AbstractIntent>();
        if (e.Damage > 0)
        {
            if (e.Hits > 1) intents.Add(new MultiAttackIntent(e.Damage, e.Hits));
            else intents.Add(new SingleAttackIntent(e.Damage));
        }
        if (e.Block > 0) intents.Add(new DefendIntent());
        if (e.Strength > 0 || e.Dexterity > 0 || e.Thorns > 0) intents.Add(new BuffIntent());
        if (e.Vulnerable > 0 || e.Frail > 0 || e.Weak > 0 || e.Shrink > 0) intents.Add(new DebuffIntent());
        if (e.HealAmount > 0 || e.HealPercent) intents.Add(new HealIntent());
        if (role?.IsSummon == true) intents.Add(new SummonIntent());
        if (intents.Count == 0) intents.Add(new UnknownIntent());

        var move = new MoveState("MORTIS_DOLL_ROLE_INTENT", _ => Task.CompletedTask, intents.ToArray());
        monster.SetMoveImmediate(move, true);
    }

}
