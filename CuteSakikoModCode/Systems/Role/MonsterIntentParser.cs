using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>一个 MoveState 解析出的角色条目；观察时按它学。</summary>
public sealed record ParsedMove(MoveState Move, RoleDef Role);

/// <summary>
///     进入战斗时解析怪物所有 MoveState 的所有意图；观察时从该池随机抽一个。
///     攻击数值来自 AttackIntent.DamageCalc；格挡/强化/弱化/治疗/召唤由
///     <see cref="RoleEffectReader" /> 读 perform 方法体（反射/IL），读不到才留 0 等 L2 补。
/// </summary>
public static class MonsterIntentParser
{
    private static readonly Dictionary<ModelId, List<ParsedMove>> Cache = new();

    public static IReadOnlyList<ParsedMove> ParseAll(MonsterModel monster)
    {
        if (Cache.TryGetValue(monster.Id, out var cached)) return cached;

        var moves = new List<ParsedMove>();
        var machine = monster.MoveStateMachine;
        if (machine != null)
            foreach (var state in machine.States.Values)
            {
                if (state is not MoveState move) continue;
                var parsed = BuildRole(monster, move);
                if (parsed != null) moves.Add(parsed);
            }

        Cache[monster.Id] = moves;
        return moves;
    }

    public static void Clear() => Cache.Clear();

    private static ParsedMove? BuildRole(MonsterModel monster, MoveState move)
    {
        var attackEffects = new RoleEffects();

        var attack = move.Intents.OfType<AttackIntent>().FirstOrDefault();
        if (attack != null)
            attackEffects = attackEffects with
            {
                Damage = (int)(attack.DamageCalc?.Invoke() ?? 0m),
                Hits = Math.Max(1, attack.Repeats)
            };

        var read = RoleEffectReader.Read(monster, move);
        var effects = read.Effects with
        {
            // 攻击数值以 AttackIntent 为准；IL 读到的只在意图没有数值时兜底。
            Damage = attackEffects.Damage > 0 ? attackEffects.Damage : read.Effects.Damage,
            Hits = Math.Max(attackEffects.Hits, read.Effects.Hits)
        };

        var isSummon = read.IsSummon || move.Intents.OfType<SummonIntent>().Any();
        var secondMonster = read.SummonMonsterName == null
            ? null
            : RoleCatalog.MonsterDisplayName(read.SummonMonsterName);

        var suffix = BuildIntentSuffix(move, effects, isSummon);
        if (effects == new RoleEffects() && suffix.Length == 0) return null;

        var text = RoleEffectText.Build(effects);
        if (suffix.Length > 0) text += suffix + "。";

        var roleId = "OBS_" + monster.Id.Entry + "_" + move.Id;
        var role = new RoleDef(
            roleId,
            monster.Id.Entry,
            RoleCatalog.MoveDisplayName(move.Id),
            text,
            secondMonster,
            isSummon,
            effects,
            move.Id);
        RoleCatalog.RegisterObserved(role);
        return new ParsedMove(move, role);
    }

    /// <summary>意图里没被数值覆盖的类型补一句无数字后缀；召唤始终没有数字。</summary>
    private static string BuildIntentSuffix(MoveState move, RoleEffects effects, bool isSummon)
    {
        var parts = new List<string>();
        foreach (var intent in move.Intents)
        {
            var text = intent switch
            {
                DefendIntent when effects.Block == 0 => "格挡",
                BuffIntent when effects.Strength + effects.Dexterity + effects.Thorns == 0 => "强化",
                DebuffIntent when effects.Vulnerable + effects.Frail + effects.Weak + effects.Shrink == 0 =>
                    "弱化",
                HealIntent when effects.HealAmount == 0 => "治疗",
                SummonIntent => "召唤",
                _ => null
            };
            if (!string.IsNullOrEmpty(text)) parts.Add(text);
        }

        if (isSummon && !parts.Contains("召唤")) parts.Add("召唤");

        return parts.Count == 0 ? "" : string.Join("、", parts);
    }
}
