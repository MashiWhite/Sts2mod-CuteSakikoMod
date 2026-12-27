using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     红温（Mortis 白卡）：3c 攻击。造成 30 点伤害；若自身言刃大于 10 层，则伤害翻倍（30→60）。
///     升级后基础伤害 40（翻倍为 80）。
/// </summary>
public class RedHot() : CuteMutsumiCard(3, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(30m),
        new ExtraDamageVar(30m),
        new CalculatedDamageVar(ValueProp.Move)
            .WithMultiplier((card, _) =>
            {
                var owner = card.Owner;
                if (owner?.Creature == null) return 0m;
                var wordBlade = owner.Creature.GetPower<WordBladePower>();
                return wordBlade != null && wordBlade.Amount > 10 ? 1m : 0m;
            })
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<WordBladePower>()];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Target == null) return;

        await DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["CalculationBase"].UpgradeValueBy(10m); // 30 → 40
        DynamicVars["ExtraDamage"].UpgradeValueBy(10m); // 翻倍部分 30 → 40
    }
}
