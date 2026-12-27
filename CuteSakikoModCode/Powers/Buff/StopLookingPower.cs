using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

/// <summary>
///     不要再看了：除「不要再看了」自身外，下 Amount 张打出的牌结算完成后回到手牌（可叠层）。
///     回手放在 AfterCardPlayedLate（原版 MakeItSo / RightHandHand 同款时机）：此时该牌仍在 Play 堆、
///     OnPlay 已结束、结果堆尚未搬移，此时 CardPileCmd.Add(card, Hand) 由原版正常处理 NCard/Holder。
///     旧实现在 AfterCardChangedPilesLate 里等牌先落进弃牌/消耗堆再立刻回手，此时 NCard 还在打出队列上，
///     回手会和即将清理的 holder/节点冲突（duplicate-to-hand、NCard disposed、ObjectDisposedException 刷屏）。
///     只对本来会去弃牌堆或消耗堆的牌生效（能力牌/被移除的牌 ResultPile 不是 Discard/Exhaust，不扣层）；
///     手牌已满时不回手、不扣层；不再看了自身（所有副本）跳过；嵌套自动打出的牌只算最外层。
/// </summary>
public sealed class StopLookingPower : CuteSakikoModPower
{
    private readonly List<CardModel> _playStack = new();

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        _playStack.Add(cardPlay.Card);
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayedLate(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var card = cardPlay.Card;
        var isRoot = _playStack.Count == 1 && ReferenceEquals(_playStack[0], card);
        var index = _playStack.LastIndexOf(card);
        if (index >= 0) _playStack.RemoveAt(index);
        if (!isRoot) return; // 嵌套自动打出（如茄子重放）只算最外层那张

        var player = Owner?.Player;
        if (player == null || card.Owner != player) return;
        if (card is StopLooking) return;
        if (Amount <= 0) return;
        if (!cardPlay.IsLastInSeries) return;
        if (cardPlay.ResultPile != PileType.Discard && cardPlay.ResultPile != PileType.Exhaust) return;

        var hand = PileType.Hand.GetPile(player);
        if (hand == null || hand.Cards.Count >= CardPile.MaxCardsInHand) return;

        Flash();
        await CardPileCmd.Add(card, PileType.Hand);
        if (card.Pile?.Type == PileType.Hand)
            await PowerCmd.Decrement(this);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        // 兜底：若某张牌在回合中途异常终止（未走到 AfterCardPlayedLate），避免残留的栈影响下回合。
        _playStack.Clear();
        return Task.CompletedTask;
    }
}
