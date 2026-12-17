using CuteSakikoMod.CuteSakikoModCode.Powers.Basic;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     同一道影子：
///     每回合开始获得 5 层压力；每场战斗第一次（未致死地）低于 20% 生命时，
///     回复到 20% 最大生命，并获得 5 敏捷 + 1 力量。
/// </summary>
public sealed class SameShadow : CuteSakikoEventRelic
{
    private bool _shadowTriggered;

    public override RelicRarity Rarity => RelicRarity.Event;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get
        {
            yield return HoverTipFactory.FromPower<PressurePower>();
            yield return HoverTipFactory.FromPower<DexterityPower>();
            yield return HoverTipFactory.FromPower<StrengthPower>();
        }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            yield return new DynamicVar("DexterityPower", 5m);
            yield return new DynamicVar("StrengthPower", 1m);
        }
    }

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        _shadowTriggered = false;

        // 进战斗就判断一次：如果已经低于 20%，不等挨打，立刻触发。
        if (Owner?.Creature != null && Owner.Creature.CurrentHp < Owner.Creature.MaxHp * 0.2m)
            await TriggerShadow(new ThrowingPlayerChoiceContext());
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || Owner?.Creature == null) return;
        await PressureCmd.Apply(choiceContext, Owner.Creature, 5m, Owner.Creature, null);
    }

    /// <summary>
    ///     致命一击也按「低于 20%」处理：先把这一击的 HP 损失压到最多留 1 点，
    ///     让目标活到 AfterDamageReceived，再在那里回复到 20% 并给敏捷/力量。
    ///     文本不写这个防死效果。
    ///     注意：这里只返回伤害数值，不能再顺手记「本击致死」的共享状态——后续
    ///     ModifyHpLostAfterOstyLate（如大小姐的从容、Buffer）或其他后置减伤仍可能把本次伤害归零；
    ///     是否触发统一以实际结算后的 CurrentHp 为准（见 AfterDamageReceived）。
    /// </summary>
    public override decimal ModifyHpLostAfterOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource
#if STS2_AT_LEAST_0_115_0
        , DamagePreviewTiming timing
#endif
        )
    {
        if (Owner?.Creature == null || target != Owner.Creature || _shadowTriggered) return amount;
        if (amount < Owner.Creature.CurrentHp) return amount;
        return Math.Max(0m, Owner.Creature.CurrentHp - 1m);
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (Owner?.Creature == null || target != Owner.Creature || _shadowTriggered) return;

        // 只认实际结算后的当前生命：ModifyHpLostAfterOsty 算出的致死会被后续
        // ModifyHpLostAfterOstyLate（大小姐的从容、Buffer 等）或其他后置减伤改成 0，
        // 若沿用 Modify 阶段的旧标志就会在实际没掉血/生命仍高于 20% 时误触发力敏。
        // 真致死已被 ModifyHpLostAfterOsty 留到 1 点，此处 CurrentHp 必然低于 20%，正常触发；
        // 20% 整不算「低于」。
        var threshold = Owner.Creature.MaxHp * 0.2m;
        if (Owner.Creature.CurrentHp >= threshold) return;

        await TriggerShadow(choiceContext);
    }

    private async Task TriggerShadow(PlayerChoiceContext choiceContext)
    {
        if (Owner?.Creature == null || _shadowTriggered) return;

        _shadowTriggered = true;
        var threshold = Owner.Creature.MaxHp * 0.2m;
        var missing = threshold - Owner.Creature.CurrentHp;
        if (missing > 0) await CreatureCmd.Heal(Owner.Creature, missing);

        await PowerCmd.Apply<DexterityPower>(
            choiceContext, Owner.Creature, DynamicVars["DexterityPower"].IntValue, Owner.Creature, null);
        await PowerCmd.Apply<StrengthPower>(
            choiceContext, Owner.Creature, DynamicVars["StrengthPower"].IntValue, Owner.Creature, null);
        Flash();
    }
}
