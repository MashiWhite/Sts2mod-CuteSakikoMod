using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Patches.Mutsumi;
using CuteSakikoMod.CuteSakikoModCode.Pools.Mutsumi;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     交给你了（通用金卡）：0c 技能，消耗。
///     获得 1 次「若叶睦另一面」专属卡池的卡牌奖励（标准三选一，可跳过）。
///     本牌跨战斗记录打出次数，打出 3 次后从牌组永久移除；升级后固有。
/// </summary>
public class HandedToYou() : CuteMutsumiCard(0, CardType.Skill, CardRarity.Rare, TargetType.Self)
{
    private const int MaxPlays = 3;
    private const string CucumberTargetKey = "CUTE_SAKIKO_MOD_CARD_HANDED_TO_YOU.poolCucumber";
    private const string MortisTargetKey = "CUTE_SAKIKO_MOD_CARD_HANDED_TO_YOU.poolMortis";
    private const string AllMutsumiTargetKey = "CUTE_SAKIKO_MOD_CARD_HANDED_TO_YOU.poolAllMutsumi";

    private int _timesPlayed;

    [SavedProperty]
    public int TimesPlayed
    {
        get => _timesPlayed;
        set
        {
            AssertMutable();
            _timesPlayed = value;
            RefreshPlaysVar();
        }
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar("Plays", MaxPlays),
        new StringVar("TargetPool",
            new LocString("cards", CucumberTargetKey).GetFormattedText())
    ];

    public override void AfterCreated()
    {
        base.AfterCreated();
        RefreshVars();
    }

    public override async Task AfterCardEnteredCombat(CardModel card)
    {
        if (card == this)
            RefreshVars();
        await base.AfterCardEnteredCombat(card);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        RefreshVars();

        var next = TimesPlayed + 1;
        TimesPlayed = next;

        // 手牌里的是战斗副本；持久计数要同步回牌组里的本体。
        var deckCard = DeckVersion as HandedToYou;
        if (deckCard != null)
            deckCard.TimesPlayed = next;

        await GrantOppositePoolReward();

        if (next < MaxPlays)
            return;

        // 第 3 次后整张牌永久消失：先摘掉 Exhaust，防止自动进消耗堆后被捞回；
        // 这张牌与其他“随机消耗牌”一样由卡牌自己 Remove，不走 CardRemovalManager。
        RemoveKeyword(CardKeyword.Exhaust);

        deckCard ??= Owner.Deck.Cards.OfType<HandedToYou>().FirstOrDefault();
        if (deckCard?.Pile?.Type == PileType.Deck)
            await CardPileCmd.RemoveFromDeck(deckCard);

        if (CombatState?.ContainsCard(this) == true)
            await CardPileCmd.RemoveFromCombat(this);
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        new HoverTip(
            new LocString("cards", "CUTE_SAKIKO_MOD_CARD_HANDED_TO_YOU.removeTip.title"),
            new LocString("cards", "CUTE_SAKIKO_MOD_CARD_HANDED_TO_YOU.removeTip.description").GetFormattedText())
    ];
    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Innate);
    }

    private MutsumiArchetype GetTargetArchetype()
    {
        var current = MutsumiArchetypeChoice.Get(Owner);
        return current == MutsumiArchetype.Cucumber
            ? MutsumiArchetype.Mortis
            : MutsumiArchetype.Cucumber;
    }

    private bool IsMutsumiOwner => Owner.Character is CuteMutsumi;

    private async Task GrantOppositePoolReward()
    {
        var mutsumiOwner = IsMutsumiOwner;
        var target = GetTargetArchetype();

        // 睦本人：只取另一面流派的专属卡；其他角色：睦的两个流派 + 通用卡全收。
        // 卡池实例必须取角色自己的：ModelDb.CardPool<CuteMutsumiCardPool>() 取到的模组卡池实例
        // 的 AllCards 可能为空，会让 CardFactory 报「couldn't generate a valid rarity」。
        var pool = Owner.Character is CuteMutsumi mutsumi
            ? mutsumi.CardPool
            : ModelDb.Character<CuteMutsumi>()?.CardPool;
        if (pool == null) return;

        var options = CardCreationOptions.ForNonCombatWithDefaultOdds(
                new[] { pool },
                c => c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare
                     && (!mutsumiOwner
                         || (c is IMutsumiArchetypeCard tagged && tagged.Archetype == target)))
            .WithFlags(CardCreationFlags.NoRarityModification);

        // 防御：没有可抽的卡时直接跳过，避免卡住整场战斗。
        if (!options.GetPossibleCards(Owner).Any()) return;

        // 本牌故意只给「另一面」流派，不能叠加 MutsumiArchetypeRewardPatch 的「当前流派」过滤。
        MutsumiArchetypeRewardPatch.MarkRewardFilterBypass(options);
        var rewards = new List<Reward> { new CardReward(options, 3, Owner) };
        await RewardsCmd.OfferCustom(Owner, rewards);
    }

    private void RefreshVars()
    {
        RefreshPlaysVar();

        if (Owner == null) return;
        if (!DynamicVars.TryGetValue("TargetPool", out var value) || value is not StringVar targetPool)
            return;

        // 睦本人显示另一面的具体卡池名；其他角色显示若叶睦整个卡池。
        var key = !IsMutsumiOwner
            ? AllMutsumiTargetKey
            : GetTargetArchetype() == MutsumiArchetype.Mortis
                ? MortisTargetKey
                : CucumberTargetKey;
        targetPool.StringValue = new LocString("cards", key).GetFormattedText();
    }

    private void RefreshPlaysVar()
    {
        if (DynamicVars.TryGetValue("Plays", out var plays))
            plays.BaseValue = Math.Max(0, MaxPlays - TimesPlayed);
    }
}
