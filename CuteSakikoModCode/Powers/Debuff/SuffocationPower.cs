using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Debuff;

/// <summary>
///     窒息（可叠层 Debuff）：在持有者的回合开始时，受到等同于层数的固定真实伤害，
///     随后层数减少 1（参考中毒的回合开始时触发与逐层衰减；伤害走本 mod 的固定真实伤害线路：
///     Unblockable | Unpowered + ModifyDamageHookType.None + WordBladeDamageScope，绕过格挡、
///     力量/虚弱/易伤与减伤，并放行坚固外壳）。
/// </summary>
public sealed class SuffocationPower : CuteSakikoModPower
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override bool AllowNegative => false;

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (Owner == null || Owner.IsDead || Amount <= 0) return;
        if (!participants.Contains(Owner)) return;

        var stacks = Amount;
        var props = ValueProp.Unblockable | ValueProp.Unpowered;
        using var _ = WordBladeDamageScope.Enter();
#if STS2_AT_LEAST_0_113_0
        await CreatureCmd.Damage(
            new ThrowingPlayerChoiceContext(),
            new[] { Owner },
            stacks,
            props,
            null,
            null,
            null,
            ModifyDamageHookType.None);
#elif CSK_GAME_111_OR_NEWER
        await CreatureCmd.Damage(
            new ThrowingPlayerChoiceContext(),
            new[] { Owner },
            stacks,
            props,
            null,
            null,
            null);
#else
        await CreatureCmd.Damage(
            new ThrowingPlayerChoiceContext(),
            new[] { Owner },
            stacks,
            props,
            null,
            null);
#endif
        if (Owner.IsAlive)
            await PowerCmd.Decrement(this);
    }
}
