using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     翻涌的回忆（若叶睦通用白卡）：-1c 技能，无法打出。
///     抽到时与弃牌堆1张随机牌交换位置；升级后改为从弃牌堆选择1张。
///     弃牌堆为空时留在手牌、不产生效果。
/// </summary>
public class SurgingMemory()
    : CuteMutsumiCard(-1, CardType.Skill, CardRarity.Common, TargetType.Self)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable];

    public override async Task AfterCardDrawn(
        PlayerChoiceContext choiceContext,
        CardModel card,
        bool fromHandDraw)
    {
        if (card != this || Owner == null) return;

        var discardPile = PileType.Discard.GetPile(Owner);
        if (discardPile == null || discardPile.Cards.Count == 0) return;

        // 让抽牌动画先落位，再交换。
        await Cmd.Wait(0.25f);

        // 快照当前弃牌堆；本牌此时还在手牌，不在候选内。
        var discardCards = discardPile.Cards.ToList();
        if (discardCards.Count == 0) return;

        CardModel? swapCard;
        if (IsUpgraded)
        {
            var prefs = new CardSelectorPrefs(
                new LocString("cards", "CUTE_SAKIKO_MOD_CARD_SURGING_MEMORY.selectPrompt"),
                1);
            swapCard = (await CardSelectCmd.FromSimpleGrid(
                choiceContext,
                discardCards,
                Owner,
                prefs)).FirstOrDefault();
        }
        else
        {
            swapCard = Owner.RunState.Rng.CombatCardSelection.NextItem(discardCards);
        }

        if (swapCard == null) return;

        // 先把手牌里的本牌放进弃牌堆腾出位置，再把选中的牌换进手牌。
        await CardPileCmd.Add(this, PileType.Discard);
        await CardPileCmd.Add(swapCard, PileType.Hand);
    }
}
