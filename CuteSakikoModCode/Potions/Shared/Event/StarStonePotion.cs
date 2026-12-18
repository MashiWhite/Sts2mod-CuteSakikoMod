using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Potions.Shared.Event;

/// <summary>
///     星石药水：
///     从目标玩家角色卡池的奖励范围中有放回抽 10 张，至少选 1 张永久加入牌组；
///     若战斗中使用的，再为每张选中的牌生成一张独立手牌复制。
/// </summary>
public sealed class StarStonePotion : CuteSakikoSharedPotion
{
    private const int CandidateCount = 10;

    public override PotionRarity Rarity => PotionRarity.Event;
    public override PotionUsage Usage => PotionUsage.AnyTime;
    public override TargetType TargetType => TargetType.AnyPlayer;

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        PotionModel.AssertValidForTargetedPotion(target);
        if (target?.Player is not { } player) return;
        var character = player.Character;
        if (character == null) return;

        var options = CardCreationOptions.ForNonCombatWithUniformOdds(new[] { character.CardPool });
        var rewardCards = options.GetPossibleCards(player)
            .Where(c => c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare);
#if STS2_AT_LEAST_0_113_0
        // IsAllowedInRun 是 0.113 才加入的：旧版 GetPossibleCards 已经按各自卡池/条件过滤。
        rewardCards = rewardCards.Where(c => c.IsAllowedInRun(player.RunState));
#endif
        var rewardPool = rewardCards.ToList();
        if (rewardPool.Count == 0) return;

        var rng = player.RunState.Rng.CombatCardGeneration;
        var candidates = new List<CardModel>(CandidateCount);
        for (var i = 0; i < CandidateCount; i++)
        {
            var template = rewardPool[rng.NextInt(rewardPool.Count)];
            candidates.Add(player.RunState.CreateCard(template, player));
        }

        var prompt = new LocString("potions", Id.Entry + ".selectionScreenPrompt");
        var prefs = new CardSelectorPrefs(prompt, 1, candidates.Count);
        var selected = (await CardSelectCmd.FromSimpleGrid(choiceContext, candidates, player, prefs)).ToList();
        var selectedSet = selected.ToHashSet();

        var combatState = CombatManager.Instance.IsInProgress ? player.Creature?.CombatState : null;
        var handCopies = new List<CardModel>();
        var addedResults = new List<CardPileAddResult>();

        foreach (var candidate in candidates)
        {
            if (!selectedSet.Contains(candidate))
            {
                player.RunState.RemoveCard(candidate);
                continue;
            }

            var canonical = candidate.CanonicalInstance;
            var addResult = await CardPileCmd.Add(candidate, PileType.Deck);
            if (addResult.success)
                addedResults.Add(addResult);

            if (combatState != null)
                handCopies.Add(combatState.CreateCard(canonical, player));
        }

        if (combatState != null)
        {
            foreach (var handCopy in handCopies)
                await CardPileCmd.AddGeneratedCardToCombat(handCopy, PileType.Hand, player);
        }

        // 牌组顶栏只在 Deck 的 CardAddFinished 后刷新数量；CardPileCmd.Add 本身不会触发它，
        // 需要由 PreviewCardPileAdd 的卡牌飞行预览结束回调 InvokeCardAddFinished。
        // 一次选多张时合并为一次预览；超过 5 张改用 MessyLayout，避免横向排布出屏。
        if (addedResults.Count > 0)
        {
            var style = addedResults.Count <= 5
                ? CardPreviewStyle.HorizontalLayout
                : CardPreviewStyle.MessyLayout;
            CardCmd.PreviewCardPileAdd(addedResults, 1.2f, style);
        }
    }
}
