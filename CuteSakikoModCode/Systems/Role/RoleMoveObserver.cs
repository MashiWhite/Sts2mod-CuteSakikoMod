using System;
using System.Collections.Generic;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     观察只由玩家的卡牌/能力/遗物主动调用（ObserveCmd / ObserveNow）；
///     已移除所有自动观察补丁（PowerCmd.Apply / GainBlock / Heal）。
/// </summary>
public static class RoleMoveObserver
{
    private static readonly Dictionary<string, RoleEffects> Observed = new();
    private static readonly HashSet<string> Registered = new();

    public static void Record(RoleEffects effects, MonsterModel monster, MoveState move, Player? cardOwner)
    {
        var key = monster.Id.Entry + "|" + move.Id;
        var current = Observed.TryGetValue(key, out var existing) ? existing : new RoleEffects();
        var merged = current with
        {
            Damage = Math.Max(current.Damage, effects.Damage),
            Hits = Math.Max(current.Hits, effects.Hits),
            Block = Math.Max(current.Block, effects.Block),
            Strength = current.Strength + effects.Strength,
            Dexterity = current.Dexterity + effects.Dexterity,
            Thorns = current.Thorns + effects.Thorns,
            Vulnerable = current.Vulnerable + effects.Vulnerable,
            Frail = current.Frail + effects.Frail,
            Weak = current.Weak + effects.Weak,
            Shrink = current.Shrink + effects.Shrink,
            HealAmount = current.HealAmount + effects.HealAmount,
            HealPercent = current.HealPercent || effects.HealPercent,
            TemporaryBuffs = current.TemporaryBuffs || effects.TemporaryBuffs,
            BuffTarget = effects.BuffTarget,
            PlantRandom = current.PlantRandom + effects.PlantRandom,
            PlantUpgraded = current.PlantUpgraded || effects.PlantUpgraded,
            RetainHand = current.RetainHand || effects.RetainHand,
            UpgradeHandOnUpgrade = current.UpgradeHandOnUpgrade || effects.UpgradeHandOnUpgrade,
            DrawCards = current.DrawCards + effects.DrawCards,
            DrawCardsUpgraded = Math.Max(current.DrawCardsUpgraded, effects.DrawCardsUpgraded),
            GainEnergy = current.GainEnergy + effects.GainEnergy,
            HardToKill = current.HardToKill + effects.HardToKill,
            HardToKillUpgraded = Math.Max(current.HardToKillUpgraded, effects.HardToKillUpgraded)
        };
        Observed[key] = merged;
        if (merged == new RoleEffects()) return;
        TryLearn(monster, move, merged, cardOwner);
    }

    /// <summary>观察瞬间从怪物的全部意图里随机抽一个学；仍走 接口 &gt; L3 &gt; 动态 的优先级。</summary>
    public static void ObserveNow(Player player, MonsterModel monster, bool temporary = false)
    {
        var pool = MonsterIntentParser.ParseAll(monster);
        if (pool.Count == 0) return;
        var pick = pool[Random.Shared.Next(pool.Count)];
        TryLearn(monster, pick.Move, pick.Role.EffectData, player, pick.Role.EffectText, temporary);
    }

    private static void TryLearn(MonsterModel monster, MoveState move, RoleEffects effects, Player? cardOwner,
        string? fallbackText = null, bool temporary = false)
    {
        var declared = monster is IRoleLearnableMove learnable &&
                       learnable.TryGetRoleEffect(move.Id, out var declaredEffects)
            ? declaredEffects
            : null;

        // 1) 接口。2) L3 内置表（直接学已有角色）。3) 观察生成 OBS_。
        if (declared == null)
        {
            var l3 = FindL3(monster, move);
            if (l3 != null)
            {
                Learn(monster, l3.RoleId, l3, cardOwner, temporary);
                return;
            }
        }

        if (declared != null) effects = declared;
        var roleId = (declared != null ? "DCL_" : "OBS_") + monster.Id.Entry + "_" + move.Id;
        if (Registered.Add(roleId))
        {
            // 解析器已经登记过同 id 的动态角色时，保留它的召唤标记（IsSummon / SecondMonsterName）。
            var existing = RoleCatalog.Get(roleId);
            var role = new RoleDef(roleId, monster.Id.Entry, RoleCatalog.MoveDisplayName(move.Id),
                fallbackText ?? RoleEffectText.Build(effects),
                existing?.SecondMonsterName,
                existing?.IsSummon ?? false,
                effects,
                move.Id);
            RoleCatalog.RegisterObserved(role);
        }

        Learn(monster, roleId, RoleCatalog.Get(roleId), cardOwner, temporary);
    }

    private static RoleDef? FindL3(MonsterModel monster, MoveState move)
    {
        var monsterKey = RoleCatalog.NormalizeMoveKey(monster.Id.Entry);
        var moveKey = RoleCatalog.NormalizeMoveKey(move.Id);
        return RoleCatalog.MonsterRoles.FirstOrDefault(r =>
            RoleCatalog.NormalizeMoveKey(r.MonsterName) == monsterKey &&
            RoleCatalog.NormalizeMoveKey(r.MoveName) == moveKey);
    }

    private static void Learn(MonsterModel monster, string roleId, RoleDef? role, Player? cardOwner,
        bool temporary = false)
    {
        if (role == null) return;
        var combatState = CombatManager.Instance.DebugOnlyGetState();
        if (combatState == null) return;

        // 只有观察了这只怪物的玩家（观察来源的 owner）和触发这次观察的卡牌 owner 才学。
        var learners = new HashSet<Player>();
        if (cardOwner != null) learners.Add(cardOwner);
        foreach (var player in combatState.Players)
            if (ObservationStorage.HasObserved(player, monster.Id) || RunObservationStorage.HasObserved(player, monster.Id))
                learners.Add(player);

        foreach (var player in learners)
        {
            var added = temporary
                ? RoleStorage.AddTemporaryRole(player, roleId)
                : RoleStorage.AddRole(player, roleId);
            if (!added) continue;
            ScriptCardPile.AddRoleCard(player, roleId);
            RoleActivation.OnRoleGranted(player);
        }
    }

    private static void AddAttack(MonsterModel monster, ref RoleEffects effects)
    {
        if (effects.Damage > 0) return;
        var attack = monster.NextMove.Intents.OfType<AttackIntent>().FirstOrDefault();
        if (attack == null) return;
        effects = effects with
        {
            Damage = (int)(attack.DamageCalc?.Invoke() ?? 0m),
            Hits = Math.Max(1, attack.Repeats)
        };
    }
}
