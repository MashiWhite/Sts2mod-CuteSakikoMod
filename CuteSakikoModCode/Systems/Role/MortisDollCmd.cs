using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Normal;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Powers.Mocks;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     Mortis 玩偶召唤/切换命令。
///     自己实现 AddMortis：CreateCreature + AddPetInternal + CreatureCmd.Add，再手动排到玩家侧后方，
///     不依赖 PlayerCmd.AddPet 的默认布局。
/// </summary>
public static class MortisDollCmd
{
    public const string AnonWangAttack = "ANONWANG_ATTACK";
    public const string AnonWangDefend = "ANONWANG_DEFEND";
    public const string SmallChocolateSnailSummon = "SMALL_CHOCOLATE_SNAIL_SUMMON";

    private static readonly Dictionary<Creature, RoleEffects> DollIntentEffects = new();
    private static readonly Dictionary<Creature, bool> DollExplodes = new();
    private static readonly Dictionary<Creature, SummonProxy> DollProxies = new();

    private sealed record SummonProxy(MonsterModel Monster, MoveState Move);

    /// <summary>记录玩偶当前复制的意图效果，供回合结束时真正执行。</summary>
    public static void SetIntentEffects(Creature doll, RoleEffects effects) => DollIntentEffects[doll] = effects;

    /// <summary>玩家回合结束时：玩偶按当前复制的意图行动（攻击敌人/格挡/强化/削弱/回复）。</summary>
    public static async Task ActDoll(Creature doll)
    {
        if (doll == null || doll.IsDead)
        {
            DollProxies.Remove(doll);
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
        if (!DollIntentEffects.TryGetValue(doll, out var e)) return;
        if (e == default) return;

        var ctx = new ThrowingPlayerChoiceContext();
        var monsters = combatState.Enemies.Where(x => !x.IsDead).ToList();

        // 优先直接用被召唤怪物的原生 MoveState 执行：以玩偶为施法者，天然支持爆炸后自毁、
        // 卵→幼虫的变形、额外的能力/复活等特殊行为。
        if (DollProxies.TryGetValue(doll, out var proxy) && e.Damage <= 0)
        {
            await proxy.Move.PerformMove(monsters);
            return;
        }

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

    /// <summary>自定义召唤：模板怪物 + NCreature 工厂 + 玩家后侧站位。</summary>
    public static async Task<Creature?> AddMortis(Player player)
    {
        if (player?.Creature?.CombatState == null) return null;

        var combatState = player.Creature.CombatState;
        var canonical = ModelDb.Monster<MortisDoll>();
        if (canonical == null) return null;

        var doll = combatState.CreateCreature(canonical.ToMutable(), player.Creature.Side, null);
        if (doll == null) return null;

        player.PlayerCombatState.AddPetInternal(doll);
        await CreatureCmd.Add(doll);
        await PositionBesidePlayer(player, doll);
        return doll;
    }

    private static SummonProxy? TryCreateProxy(Creature doll, MonsterModel summoned)
    {
        try
        {
            var proxy = summoned.ToMutable();
            proxy.Creature = doll;
            return new SummonProxy(proxy, proxy.MoveStateMachine!.States.Values.OfType<MoveState>().First());
        }
        catch
        {
            return null;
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
    public static async Task SummonOrSwitch(Player player, string roleId)
    {
        if (player?.Creature?.CombatState == null) return;

        var ctx = new ThrowingPlayerChoiceContext();
        var doll = player.PlayerCombatState?.GetPet<MortisDoll>();

        if (doll == null || !doll.IsAlive)
        {
            doll = await AddMortis(player);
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

        SyncIntent(doll, RoleCatalog.Get(roleId));

        // 换角色后刷新剧本堆卡面与「正在扮演」泛光。
        RolePortraitRenderer.RefreshRoleCards(player);
        MortisDollUI.Attach(player);
    }

    /// <summary>按角色效果生成原生意图图标（攻击/防御/强化/削弱/回复/召唤）。</summary>
    private static void SyncIntent(Creature doll, RoleDef? role)
    {
        var monster = doll.Monster;
        if (monster == null) return;

        // 召唤类：直接复制被召唤怪物的意图（小巧克力螺/眼牙等），而不是显示「召唤」图标。
        if (role?.IsSummon == true && !string.IsNullOrEmpty(role.SecondMonsterName))
        {
            var summoned = RoleCatalog.FindMonster(role.SecondMonsterName!);
            if (summoned != null)
            {
                // 先做一份被召唤怪物的可变副本，把 Creature 指到玩偶，原生 MoveState 就能在玩偶身上执行。
                var proxy = TryCreateProxy(doll, summoned);
                var proxyMoves = proxy?.Monster.MoveStateMachine?.States.Values.OfType<MoveState>().ToList();
                if (proxy != null && proxyMoves is { Count: > 0 })
                {
                    var rng0 = doll.Player?.RunState.Rng.MonsterAi;
                    var proxyMove = proxyMoves[rng0 != null ? rng0.NextInt(proxyMoves.Count) : Random.Shared.Next(proxyMoves.Count)];
                    DollProxies[doll] = new SummonProxy(proxy.Monster, proxyMove);
                    var parsedPick = MonsterIntentParser.ParseAll(summoned)
                        .FirstOrDefault(item => item.Move.Id == proxyMove.Id);
                    SetIntentEffects(doll, parsedPick?.Role.EffectData ?? new RoleEffects());
                    monster.SetMoveImmediate(proxyMove, true);
                    return;
                }

                var moves = MonsterIntentParser.ParseAll(summoned);
                if (moves.Count > 0)
                {
                    var rng = doll.Player?.RunState.Rng.MonsterAi;
                    var pick = rng != null ? moves[rng.NextInt(moves.Count)] : moves[Random.Shared.Next(moves.Count)];
                    SetIntentEffects(doll, pick.Role.EffectData);
                    DollExplodes[doll] = pick.Move.Id.Contains("EXPLODE", StringComparison.OrdinalIgnoreCase)
                        || pick.Move.Id.Contains("SELF_DESTRUCT", StringComparison.OrdinalIgnoreCase);
                    monster.SetMoveImmediate(pick.Move, true);
                    return;
                }
            }
        }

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

    /// <summary>把玩偶排到玩家侧后方，缩小一点，避免和玩家立绘重叠。</summary>
    private static async Task PositionBesidePlayer(Player player, Creature doll)
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;
        var tree = room.GetTree();
        if (tree == null) return;

        // 等 NCreature 节点建出来。
        await room.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await room.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        var playerNode = room.GetCreatureNode(player.Creature);
        var dollNode = room.GetCreatureNode(doll);
        if (playerNode == null || dollNode == null) return;

        // 多人：按座位左右交替排开，避免多个玩偶叠在同一个位置。
        var players = player.RunState.Players.ToList();
        var index = Math.Max(0, players.IndexOf(player));
        var side = index % 2 == 0 ? 1 : -1;
        var tier = index / 2;
        dollNode.GlobalPosition = playerNode.GlobalPosition + new Vector2(120 * side, 30 + 50 * tier);
        dollNode.Scale = new Vector2(0.8f, 0.8f);
    }
}
