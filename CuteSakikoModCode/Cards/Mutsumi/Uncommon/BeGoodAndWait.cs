using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     乖乖等人（通用蓝卡）：1c 技能，保留。
///     获得 4 点格挡；每保留在手牌中 1 回合，额外格挡值 +3（升级后 +5），打出后清零。
/// </summary>
public class BeGoodAndWait() : CuteMutsumiCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    private const decimal BaseBlock = 4m;

    /// <summary>本场战斗中此牌因保留而累积的回合数；打出后清零。</summary>
    [SavedProperty] private int RetainedTurns { get; set; }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Retain];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(BaseBlock, ValueProp.Move),
        new DynamicVar("RetainBonus", 3m)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block)];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var block = DynamicVars.Block.BaseValue;
        await CreatureCmd.GainBlock(Owner.Creature, block, ValueProp.Move, cardPlay);

        RetainedTurns = 0;
        RefreshBlockValue();
    }

    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Pile?.Type == PileType.Hand)
        {
            RetainedTurns++;
            RefreshBlockValue();
        }

        return Task.CompletedTask;
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        RefreshBlockValue();
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        RefreshBlockValue();
    }

    protected override void OnUpgrade()
    {
        DynamicVars["RetainBonus"].UpgradeValueBy(2m);
        RefreshBlockValue();
    }

    private void RefreshBlockValue()
    {
        DynamicVars.Block.BaseValue =
            BaseBlock + RetainedTurns * DynamicVars["RetainBonus"].BaseValue;
    }
}
