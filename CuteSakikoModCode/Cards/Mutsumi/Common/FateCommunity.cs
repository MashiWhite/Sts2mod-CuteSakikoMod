using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     我们是命运共同体（Mortis 白卡）：1c 技能。获得 8 点格挡，并给予目标敌人 8 点格挡。
///     升级：获得 10 点格挡，给予 6 点格挡。
/// </summary>
public class FateCommunity() : CuteMutsumiCard(1, CardType.Skill, CardRarity.Common, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(8m, ValueProp.Move),
        new IntVar("EnemyBlock", 8)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.Static(StaticHoverTip.Block)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);

        var target = cardPlay.Target;
        if (target != null && target.IsAlive)
            // 给敌人的格挡不吃任何修正，保证就是牌面数值。
            await CreatureCmd.GainBlock(target, DynamicVars["EnemyBlock"].IntValue, ValueProp.Unpowered, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["EnemyBlock"].UpgradeValueBy(-2m);
    }
}
