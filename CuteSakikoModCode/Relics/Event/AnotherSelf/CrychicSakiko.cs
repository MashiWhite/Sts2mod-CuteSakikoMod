using CuteSakikoMod.CuteSakikoModCode.Map;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event.AnotherSelf;

/// <summary>
///     月光小祥：
///     拾起时，第 2 阶段的地图长度缩短为原来的 75%，并从自己的角色卡池中自选 1 张稀有牌加入牌组。
/// </summary>
public class CrychicSakiko : CuteSakikoEventRelic
{
    public override RelicRarity Rarity => RelicRarity.Ancient;

    public override async Task AfterObtained()
    {
        await base.AfterObtained();
        var owner = Owner;
        if (owner?.RunState is not RunState runState) return;

        await OfferRareCardChoice(owner, runState);

        // 与改版前一致：若当前已是第 2 阶段（actIndex 1），要重生成地图才会套用 75% 缩放。
        if (runState.CurrentActIndex == 1)
            await RunManager.Instance.GenerateMap();
    }

    private async Task OfferRareCardChoice(Player owner, RunState runState)
    {
        if (owner.Character == null) return;

        var options = CardCreationOptions.ForNonCombatWithUniformOdds(
                new[] { owner.Character.CardPool },
                c => c.Rarity == CardRarity.Rare)
            .WithFlags(CardCreationFlags.NoRarityModification);
        var rewardPool = options.GetPossibleCards(owner).ToList();
#if STS2_AT_LEAST_0_113_0
        rewardPool = rewardPool.Where(c => c.IsAllowedInRun(runState)).ToList();
#endif
        if (rewardPool.Count == 0) return;

        var candidates = rewardPool.Select(c => runState.CreateCard(c, owner)).ToList();
        var prompt = new LocString("relics", Id.Entry + ".selectionPrompt");
        var prefs = new CardSelectorPrefs(prompt, 1, 1) { Cancelable = false };
        var selected = (await CardSelectCmd.FromSimpleGrid(
            new BlockingPlayerChoiceContext(), candidates, owner, prefs)).FirstOrDefault();
        if (selected == null) return;

        var card = runState.CreateCard(ModelDb.GetById<CardModel>(selected.Id), owner);
        var addResult = await CardPileCmd.Add(card, PileType.Deck);
        CardCmd.PreviewCardPileAdd(addResult);
    }

    public override ActMap ModifyGeneratedMap(IRunState runState, ActMap map, int actIndex)
    {
        if (actIndex != 1)
            return map;

        // 如果地图已经被本模组的缩放地图接管，不再重复缩放
        if (map is ScaledActMap)
            return map;

        return new ScaledActMap((RunState)runState, map, 0.75);
    }
}
