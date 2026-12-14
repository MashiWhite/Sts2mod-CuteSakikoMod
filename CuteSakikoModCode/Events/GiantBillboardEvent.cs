using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

/// <summary>
///     P8「巨大的广告牌」：普通事件（无角色门槛、无多人标记、不共享随机）。
///     选项 1 花 200 金币买 sumimi 专辑；选项 2 变化一张最近加入牌组的牌（诅咒则移除）；
///     选项 3 移除初始卡组之外的全部牌，并按移除张数给卡牌奖励。
/// </summary>
[RegisterSharedEvent]
public sealed class GiantBillboardEvent : CuteSakikoEvent
{
    private const int AlbumPrice = 200;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/giant_billboard.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => false;

    protected override bool RequiresMultiplayerToUnlock => false;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = new List<EventOption>(BeginPagedInitialOptions("INITIAL", GoSecond))
        {
            new(this, GoSecond, InitialOptionKey("SKIP_STORY"))
        };
        return options;
    }

    // 选项页：金币不足时把 BUY 换成只显示条件的 BUY_LOCKED，仍可看到需要 200 金币。
    private Task GoSecond()
    {
        var options = new List<EventOption>();

        if ((Owner?.Gold ?? 0) >= AlbumPrice)
            options.Add(RelicOptionWithCustomText<SumimiAlbum>("SECOND", "BUY", BuyAlbum));
        else
            options.Add(new EventOption(this, null, ModOptionKey("SECOND", "BUY_LOCKED")));

        options.Add(new EventOption(this, ListenToTheEnd, ModOptionKey("SECOND", "LISTEN")));
        options.Add(new EventOption(this, ForgetEverything, ModOptionKey("SECOND", "FORGET")));

        SetEventState(PageLoc("SECOND"), options);
        return Task.CompletedTask;
    }

    // 选项 1：支付 200 金币，获得 sumimi专辑（遗物提示由 RelicOptionWithCustomText 提供）。
    private async Task BuyAlbum()
    {
        if (Owner == null) return;

        // 进本页后若金币发生变化导致不够：不扣、不发遗物，刷新回选项页（此时 BUY 已变锁定项）。
        if (Owner.Gold < AlbumPrice)
        {
            await GoSecond();
            return;
        }

        await PlayerCmd.LoseGold(AlbumPrice, Owner, GoldLossType.Spent);
        await RelicCmd.Obtain(ModelDb.Relic<SumimiAlbum>().ToMutable(), Owner);
        await ShowPagedFinal("BUY_DESC");
    }

    // 选项 2：取「最晚加入牌组」的那一张（不弹选牌）；诅咒 → 移除，其他 → 随机变化。
    private async Task ListenToTheEnd()
    {
        if (Owner == null) return;

        // 牌组按加入顺序追加；同一层加入多张时取牌堆末尾（最后加入）的那张。
        var deck = Owner.Deck.Cards.ToList();
        var newestFloor = deck
            .Where(card => card.FloorAddedToDeck.HasValue)
            .Select(card => card.FloorAddedToDeck!.Value)
            .DefaultIfEmpty(0)
            .Max();
        var selected = deck.LastOrDefault(card => card.FloorAddedToDeck == newestFloor)
                       ?? deck.LastOrDefault();

        if (selected != null)
        {
            if (selected.Type == CardType.Curse)
                await CardPileCmd.RemoveFromDeck(selected);
            else if (selected.Type != CardType.Quest && selected.IsTransformable)
                await CardCmd.TransformToRandom(selected, Rng, CardPreviewStyle.EventLayout);
        }

        await ShowPagedFinal("LISTEN_DESC");
    }

    // 选项 3：移除初始卡组之外的全部牌；按移除张数逐张发卡牌奖励（每次三选一）。
    private async Task ForgetEverything()
    {
        if (Owner == null) return;

        // Character.StartingDeck 是该角色的起始卡组模板；按 ModelId 判定「初始牌」，升级不影响 Id。
        var starterIds = Owner.Character.StartingDeck.Select(card => card.Id).ToHashSet();
        var toRemove = Owner.Deck.Cards
            .Where(card => !starterIds.Contains(card.Id))
            .ToList();

        if (toRemove.Count > 0)
        {
            // 只动牌组（PileType.Deck），不碰战斗中的手牌/抽牌堆/弃牌堆。
            // 一次性移除多张时关掉逐张移除动画，避免长牌组刷屏与卡顿。
            await CardPileCmd.RemoveFromDeck(toRemove, showPreview: false);

            var rewards = new List<Reward>(toRemove.Count);
            for (var i = 0; i < toRemove.Count; i++)
            {
                var options = CardCreationOptions.ForNonCombatWithDefaultOdds(
                    new[] { Owner.Character.CardPool });
                rewards.Add(new CardReward(options, 3, Owner));
            }
            // 与现有事件（Dislocation/GoldDog 等）同一写法：一次 RewardsSet 里挂 N 个 CardReward，
            // 玩家逐个三选一；奖励在移除完成后才生成，不会把奖励卡再算进 toRemove。
            await RewardsCmd.OfferCustom(Owner, rewards);
        }

        await ShowPagedFinal("FORGET_DESC");
    }

    private LocString PageLoc(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
}
