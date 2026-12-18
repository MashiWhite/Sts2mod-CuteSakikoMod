using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     不被需要的是你（小睦/Cucumber 金卡）：1c 攻击，消耗。
///     将目标的正面[力量]转化为自身的[言刃]（升级后转化的层数翻倍），然后造成 10 点伤害。
/// </summary>
public class NotNeededIsYou() : CuteMutsumiCard(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Cucumber;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(10m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<WordBladePower>(),
        HoverTipFactory.FromPower<StrengthPower>()
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Target == null) return;

        var targetStrength = cardPlay.Target.GetPower<StrengthPower>();
        var strengthAmount = targetStrength?.Amount ?? 0;

        // 只有正面力量可转化为正层数言刃；负数/零力量不转化，仍造成伤害。
        if (targetStrength != null && strengthAmount > 0)
        {
            var wordBladeAmount = IsUpgraded ? strengthAmount * 2 : strengthAmount;
            await PowerCmd.ModifyAmount(
                choiceContext,
                targetStrength,
                -strengthAmount,
                Owner.Creature,
                this);
            await PowerCmd.Apply<WordBladePower>(
                choiceContext,
                Owner.Creature,
                wordBladeAmount,
                Owner.Creature,
                this);
        }

        // 先转化再攻击：本牌的攻击会按既有言刃规则吃刚获得的言刃并结算后清空。
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);
    }
}
