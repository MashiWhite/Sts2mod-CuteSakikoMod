using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Singletons;

/// <summary>
///     永久/临时移除效果的统一管理器。
///     卡牌只负责“什么时候该移除”，这里负责“移除哪一份、是否同时移除战斗副本”。
/// </summary>
[RegisterSingleton]
public sealed class CardRemovalManager : HookedSingletonModel
{
    public enum RemovalMode
    {
        OnPlaySelf,
        AfterPlayCount,
        OnLethalTrigger
    }

    private readonly List<string> _history = [];

    public CardRemovalManager() : base(HookType.None)
    {
    }

    public static CardRemovalManager Instance =>
#if STS2_AT_LEAST_0_113_0
        ModelDb.RunModel<CardRemovalManager>();
#else
        ModelDb.Singleton<CardRemovalManager>();
#endif

    /// <summary>本轮已执行的移除记录，格式为 mode:cardId:ownerNetId。</summary>
    public IReadOnlyList<string> History => _history;

    public Task<bool> RemoveOnPlayAsync(CardModel source) =>
        RemovePermanentAsync(source, RemovalMode.OnPlaySelf);

    /// <summary>计数类移除：牌组本体和战斗副本一起移除，避免副本从消耗堆被捞回。</summary>
    public Task<bool> RemoveAfterPlayCountAsync(CardModel source) =>
        RemovePermanentAsync(source, RemovalMode.AfterPlayCount);

    public Task<bool> RemoveOnLethalTriggerAsync(CardModel source) =>
        RemovePermanentAsync(source, RemovalMode.OnLethalTrigger);

    private async Task<bool> RemovePermanentAsync(
        CardModel source,
        RemovalMode mode,
        bool removeCombatCopy = true)
    {
        if (source?.Owner == null) return false;

        var removed = false;

        // 优先移除 DeckVersion；没有 DeckVersion 的卡再按 Id 从牌组找本体。
        var deckCard = source.DeckVersion as CardModel;
        if (deckCard?.Pile?.Type != PileType.Deck)
            deckCard = source.Owner.Deck.Cards.FirstOrDefault(card => card.Id == source.Id);

        if (deckCard?.Pile?.Type == PileType.Deck)
        {
            await CardPileCmd.RemoveFromDeck(deckCard);
            removed = true;
        }

        if (removeCombatCopy
            && source.CombatState != null
            && source.CombatState.ContainsCard(source))
        {
            await CardPileCmd.RemoveFromCombat(source);
            removed = true;
        }

        if (removed)
            Record(source, mode);

        return removed;
    }

    private void Record(CardModel source, RemovalMode mode)
    {
        _history.Add($"{mode}:{source.Id}:{source.Owner?.NetId}");
    }
}
