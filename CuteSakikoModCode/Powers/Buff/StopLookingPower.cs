using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

/// <summary>
///     不要再看了：下 Amount 张打出的牌回到手牌（可叠层；smartDescription 显示剩余张数）。
///     只有真正落进弃牌堆或消耗堆的已打出牌才回手并扣 1 层；
///     能力牌、被移除的牌已经离开战斗，不消耗层数；
///     「不要再看了」本身不触发回手（所有副本，不是只排除刚造出 Power 的来源牌），防 0 费循环。
/// </summary>
public sealed class StopLookingPower : CuteSakikoModPower
{
    // 进入 Play 的首张牌。嵌套自动打出时保留外层牌，它才是“下一张打出的牌”。
    private CardModel? _nextPlayedCard;
    private bool _returning;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override async Task AfterCardChangedPilesLate(
        CardModel card,
        PileType oldPileType,
        AbstractModel? clonedBy)
    {
        if (_returning) return;

        var player = Owner?.Player;
        if (player == null || card.Owner != player) return;

        // 这类卡本身不触发回手 Power（不按来源实例排除；所有副本都跳过）：
        // 否则已有 Power 时再打出「不要再看了」会被回手，0 费可无限循环。
        if (card is StopLooking) return;

        var pileType = card.Pile?.Type;
        if (pileType == PileType.Play)
        {
            // 手动 / 自动出牌都先进入 Play 再结算 OnPlay。
            if (oldPileType == PileType.Play) return;
            if (_nextPlayedCard != null && _nextPlayedCard.Pile?.Type == PileType.Play) return;
            _nextPlayedCard = card;
            return;
        }

        if (card != _nextPlayedCard) return;
        _nextPlayedCard = null;

        // 能力牌 / 被移除的牌最终 Pile 为 None：无法回手，也不扣层。
        if (pileType != PileType.Discard && pileType != PileType.Exhaust) return;
        if (Amount <= 0) return;

        // 手牌已满时保持原堆、不扣层，避免 CardPileCmd.Add 自动改送入弃牌堆。
        var hand = PileType.Hand.GetPile(player);
        if (hand == null || hand.Cards.Count >= CardPile.MaxCardsInHand) return;

        _returning = true;
        try
        {
            Flash();
            await CardPileCmd.Add(card, PileType.Hand);
            if (card.Pile?.Type == PileType.Hand)
                await PowerCmd.Decrement(this);
        }
        finally
        {
            _returning = false;
        }
    }
}
