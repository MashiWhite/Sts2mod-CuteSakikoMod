using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>读取结果：数值 + 是否是召唤意图 + 被召唤的怪物类型名（读不到为 null）。</summary>
public sealed record RoleReadResult(RoleEffects Effects, bool IsSummon, string? SummonMonsterName);

/// <summary>
///     不进战斗、不等怪物行动，直接把 MoveState 的 perform 方法体（异步状态机的 MoveNext）
///     交给 <see cref="IlInspector" /> 扫一遍，读出格挡/力量/敏捷/荆棘/易伤/脆弱/虚弱/缩小/治疗/攻击次数，
///     以及是否召唤、召唤什么。读不到的部分保持 0，仍由 L2 观察兜底。
/// </summary>
public static class RoleEffectReader
{
    private static readonly ConcurrentDictionary<MoveState, MethodBase> PerformCache = new();

    public static RoleReadResult Read(MonsterModel monster, MoveState move)
    {
        var method = ResolvePerform(move);
        if (method == null) return new RoleReadResult(new RoleEffects(), false, null);

        var analysis = IlInspector.Analyze(method);
        var effects = new RoleEffects();
        var isSummon = false;
        string? summonMonster = null;

        foreach (var effect in analysis.Effects)
        {
            if (effect.Kind == IlEffectKind.Summon)
            {
                isSummon = true;
                summonMonster ??= effect.SummonTypeName;
                continue;
            }

            var raw = analysis.Resolve(effect.Amount, monster);
            if (raw == null) continue;
            var value = (int)Math.Round(raw.Value, MidpointRounding.AwayFromZero);

            switch (effect.Kind)
            {
                case IlEffectKind.Damage when value > 0 && effects.Damage == 0:
                    // 攻击数值优先用 AttackIntent.DamageCalc；这里只补自定义意图读不到的情况。
                    effects = effects with { Damage = value };
                    break;
                case IlEffectKind.HitCount when value > 0:
                    effects = effects with { Hits = Math.Max(effects.Hits, value) };
                    break;
                case IlEffectKind.Block when value > 0:
                    effects = effects with { Block = effects.Block + value };
                    break;
                case IlEffectKind.Heal when value > 0:
                    effects = effects with { HealAmount = effects.HealAmount + value };
                    break;
                case IlEffectKind.ApplyPower:
                    effects = ApplyPower(effects, effect.PowerTypeName, value, effect.BuffTarget);
                    break;
            }
        }

        return new RoleReadResult(effects, isSummon, summonMonster);
    }

    /// <summary>战斗结束后清缓存，避免 MoveState 实例随战斗累积。</summary>
    public static void Clear() => PerformCache.Clear();

    private static RoleEffects ApplyPower(RoleEffects effects, string? powerName, int value, IlBuffTarget target)
    {
        if (string.IsNullOrEmpty(powerName) || value == 0) return effects;

        // 0.114 的缩小以 -1 表示"强效"；玩家这边按正层数执行。
        if (powerName == "ShrinkPower") return effects with { Shrink = effects.Shrink + Math.Abs(value) };

        // 负数是怪物在移除自己的力量/荆棘等，不算角色的正面效果。
        if (value < 0) return effects;

        var buffTarget = target switch
        {
            IlBuffTarget.Self => BuffTargetKind.Self,
            IlBuffTarget.AlliesOnly => BuffTargetKind.AlliesOnly,
            _ => BuffTargetKind.SelfAndAllies
        };

        return powerName switch
        {
            "StrengthPower" => effects with
                { Strength = effects.Strength + value, TemporaryBuffs = true, BuffTarget = buffTarget },
            "DexterityPower" => effects with
                { Dexterity = effects.Dexterity + value, TemporaryBuffs = true, BuffTarget = buffTarget },
            "ThornsPower" => effects with
                { Thorns = effects.Thorns + value, TemporaryBuffs = true, BuffTarget = buffTarget },
            "VulnerablePower" => effects with { Vulnerable = effects.Vulnerable + value },
            "FrailPower" => effects with { Frail = effects.Frail + value },
            "WeakPower" => effects with { Weak = effects.Weak + value },
            _ => effects
        };
    }

    /// <summary>MoveState 的 perform 委托 → 实际方法体（异步方法取状态机的 MoveNext）。</summary>
    private static MethodBase? ResolvePerform(MoveState move)
    {
        if (move == null) return null;
        if (PerformCache.TryGetValue(move, out var cached)) return cached;

        var perform = GetPerformDelegate(move);
        var method = perform?.Method;
        if (method == null) return null;

        var stateMachine = method.GetCustomAttribute<AsyncStateMachineAttribute>(false);
        if (stateMachine?.StateMachineType != null)
        {
            var moveNext = stateMachine.StateMachineType.GetMethod("MoveNext",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (moveNext != null) method = moveNext;
        }

        PerformCache[move] = method;
        return method;
    }

    private static Delegate? GetPerformDelegate(MoveState move)
    {
        var type = typeof(MoveState);

        var field = type.GetField("_onPerform", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field?.GetValue(move) is Delegate direct) return direct;

        foreach (var candidate in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic |
                                                 BindingFlags.Public))
            if (typeof(Delegate).IsAssignableFrom(candidate.FieldType) &&
                candidate.GetValue(move) is Delegate delegated)
                return delegated;

        var property = type.GetProperty("Perform", BindingFlags.Instance | BindingFlags.NonPublic |
                                                   BindingFlags.Public);
        return property?.GetValue(move) as Delegate;
    }
}
