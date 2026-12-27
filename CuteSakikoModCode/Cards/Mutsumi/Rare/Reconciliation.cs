using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     和解（通用睦金卡）：1c 技能。获得 6 点格挡；消耗自身所有言刃，每有 1 层使格挡值 +4。
///     升级后基础 9 点、每层 +5。卡面 {Block} 动态变量显示总值（基础 + 当前言刃层数 × 每层加成）。
/// </summary>
public class Reconciliation() : CuteMutsumiCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self)
{
    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new ReconciliationBlockVar(),
        new DynamicVar("BladeBonus", 4m)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<WordBladePower>()];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = Owner;
        var stacks = Math.Max(0, owner.Creature.GetPower<WordBladePower>()?.Amount ?? 0);
        var baseBlock = IsUpgraded ? 9m : 6m;
        var perStack = DynamicVars["BladeBonus"].BaseValue;
        var total = baseBlock + stacks * perStack;

        await CreatureCmd.GainBlock(owner.Creature, total, ValueProp.Move, cardPlay);
        if (stacks > 0)
            await PowerCmd.Remove<WordBladePower>(owner.Creature);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3m); // 6 → 9
        DynamicVars["BladeBonus"].UpgradeValueBy(1m); // 4 → 5
    }

    /// <summary>动态 Block：基础(6/9) + 当前言刃层数 × 每层加成(4/5)，使卡面 6(9) 的位置显示总值。</summary>
    private sealed class ReconciliationBlockVar : BlockVar
    {
        public ReconciliationBlockVar() : base("Block", 6m, ValueProp.Move)
        {
        }

        public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target,
            bool runGlobalHooks)
        {
            var baseBlock = 6m + (card.IsUpgraded ? 3m : 0m);
            var perStack = 4m + (card.IsUpgraded ? 1m : 0m);
            var owner = card.Owner;
            var stacks = Math.Max(0, owner?.Creature.GetPower<WordBladePower>()?.Amount ?? 0);
            BaseValue = baseBlock + stacks * perStack;
            base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        }
    }
}
