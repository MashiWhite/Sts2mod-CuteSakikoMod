using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     天文部的旧望远镜：
///     每场战斗首次抽牌前，查看抽牌堆顶部的 5 张牌，可将其中任意张移到牌堆底。
/// </summary>
public sealed class Telescope : CuteSakikoEventRelic
{
    private const int CardsToLookAt = 5;
    private bool _usedThisCombat;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        _usedThisCombat = false;
    }

    public override async Task BeforeHandDraw(
        Player player,
        PlayerChoiceContext choiceContext,
        ICombatState combatState)
    {
        if (!IsMutable || player != Owner || _usedThisCombat) return;
        if (Owner.PlayerCombatState?.TurnNumber != 1) return;

        _usedThisCombat = true;

        var drawPile = PileType.Draw.GetPile(Owner);
        var topCards = drawPile.Cards.Take(CardsToLookAt).ToList();
        if (topCards.Count == 0) return;

        Flash();

        var prompt = new LocString("relics", Id.Entry + ".selectionScreenPrompt");
        var prefs = new CardSelectorPrefs(prompt, 0, topCards.Count);
        var selected = (await CardSelectCmd.FromCombatPile(
            choiceContext,
            drawPile,
            Owner,
            prefs,
            topCards.Contains)).ToHashSet();

        foreach (var card in topCards)
        {
            if (selected.Contains(card) && drawPile.Cards.Contains(card))
                drawPile.MoveToBottomInternal(card);
        }
    }
}
