using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     绷住（Mortis 白卡）：2c 技能。获得 16 点格挡；
///     每次弃牌阶段位于手牌中时，本牌的格挡值减少 5 点。
///     升级后 19 点格挡、每次减少 4 点。
/// </summary>
public class HoldItTogether() : CuteMutsumiCard(2, CardType.Skill, CardRarity.Common, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    private const decimal BaseBlock = 16m;

    /// <summary>本场战斗中此牌在弃牌阶段位于手牌而累积的衰减次数；打出不会清零。</summary>
    [SavedProperty] private int DecayCount { get; set; }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(BaseBlock, ValueProp.Move),
        new DynamicVar("Decay", 5m)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block)];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
    }

    /// <summary>
    ///     弃牌阶段结算：无论此牌被弃掉还是因保留留在手牌，只要此时在手牌里就衰减一次。
    ///     Hook.AfterFlush 在牌被移入弃牌堆之后触发，因此同时检查 flushedCards 与 retainedCards。
    /// </summary>
    public override Task AfterFlush(
        PlayerChoiceContext choiceContext,
        Player player,
        IReadOnlyCollection<CardModel> flushedCards,
        IReadOnlyCollection<CardModel> retainedCards)
    {
        if (player != Owner) return Task.CompletedTask;
        if (!flushedCards.Contains(this) && !retainedCards.Contains(this)) return Task.CompletedTask;

        DecayCount++;
        RefreshBlockValue();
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
        DynamicVars.Block.UpgradeValueBy(3m); // 16 → 19
        DynamicVars["Decay"].UpgradeValueBy(-1m); // 5 → 4
        RefreshBlockValue();
    }

    private void RefreshBlockValue()
    {
        var fullBlock = BaseBlock + (IsUpgraded ? 3m : 0m);
        DynamicVars.Block.BaseValue = Math.Max(0m, fullBlock - DecayCount * DynamicVars["Decay"].BaseValue);
    }
}
