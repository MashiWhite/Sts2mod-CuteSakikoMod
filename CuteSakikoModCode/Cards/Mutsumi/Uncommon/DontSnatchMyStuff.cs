using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     别抢我的东西（小睦/Cucumber 蓝卡）：1c 技能。
///     选择 1 张手牌中的技能牌（尚未持有保留）并为其添加保留；升级后改为手牌中所有技能牌获得保留。
/// </summary>
public class DontSnatchMyStuff() : CuteMutsumiCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Cucumber;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromKeyword(CardKeyword.Retain)];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (IsUpgraded)
        {
            var skillCards = PileType.Hand.GetPile(Owner).Cards
                .Where(c => c.Type == CardType.Skill && !c.Keywords.Contains(CardKeyword.Retain))
                .ToList();

            foreach (var skillCard in skillCards)
                CardCmd.ApplyKeyword(skillCard, CardKeyword.Retain);

            return;
        }

        var prompt = new LocString(
            "cards",
            "CUTE_SAKIKO_MOD_CARD_DONT_SNATCH_MY_STUFF.selectionScreenPrompt");
        var prefs = new CardSelectorPrefs(prompt, 1);
        var selected = (await CardSelectCmd.FromHand(
            choiceContext,
            Owner,
            prefs,
            c => c.Type == CardType.Skill && !c.Keywords.Contains(CardKeyword.Retain),
            this)).FirstOrDefault();

        if (selected != null)
            CardCmd.ApplyKeyword(selected, CardKeyword.Retain);
    }
}
