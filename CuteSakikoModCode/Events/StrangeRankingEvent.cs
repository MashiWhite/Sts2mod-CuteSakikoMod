using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Cards.Saki.Common;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Character.Mygo;
using CuteSakikoMod.CuteSakikoModCode.Compat;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class StrangeRankingEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/strange_ranking.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => true;

    protected override bool RequiresMultiplayerToUnlock => true;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = new List<EventOption>(BeginPagedInitialOptions("INITIAL", GoSecond))
        {
            new(this, GoSecond, InitialOptionKey("SKIP_STORY"))
        };
        return options;
    }

    private Task GoSecond()
    {
        var maxHpLoss = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.10m);

        var options = new List<EventOption>
        {
            new(this, TakeWork, ModOptionKey("SECOND", "WORK"),
                HoverTipFactory.FromCardWithCardHoverTips<Work>(upgrade: true).ToArray()),
            OptionWithVars("SECOND", "VOTE", VoteForSakiko, d => d.Add("MaxHpLoss", maxHpLoss))
                .ThatDoesDamage(maxHpLoss)
        };

        if (HasAnonAndSaki())
            options.Add(RelicOptionWithCustomText<HusbandRanking>("SECOND", "HUSBAND", TakeRanking));
        else
            options.Add(new EventOption(this, null, ModOptionKey("SECOND", "HUSBAND_LOCKED")));

        SetEventState(PageDescription("SECOND"), options);
        return Task.CompletedTask;
    }

    private bool HasAnonAndSaki()
    {
        if (Owner?.RunState == null) return false;
        var hasAnon = Owner.RunState.Players.Any(player => player.Character is CuteAnon);
        var hasSaki = Owner.RunState.Players.Any(player => player.Character is CuteSaki);
        return hasAnon && hasSaki;
    }

    // 选项 1：将一张「客服工作+」加入牌组。
    private async Task TakeWork()
    {
        if (Owner == null) return;

        var card = Owner.RunState.CreateCard<Work>(Owner);
        CardCmd.Upgrade(card);
        var added = await CardPileCmd.Add(card, PileType.Deck);
        CardCmd.PreviewCardPileAdd(added);
        await ShowPagedFinal("WORK_DESC");
    }

    // 选项 2：失去当前生命（数值=最大生命值 10%），并从牌组移除一张牌。
    private async Task VoteForSakiko()
    {
        if (Owner == null) return;

        // 原表「失去最大生命值 10% 的生命值」= 按最大生命算数值，扣除当前生命（不是减少最大生命）。
        await DamageCompat.Damage(
            new ThrowingPlayerChoiceContext(),
            Owner.Creature,
            Math.Floor(Owner.Creature.MaxHp * 0.10m),
            ValueProp.Unblockable | ValueProp.Unpowered,
            null,
            null);

        if (!IsTakenOverByDirectConnect(Owner))
        {
            var selected = await CardSelectCmd.FromDeckForRemoval(
                Owner,
                new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, 1));
            var card = selected.FirstOrDefault();
            if (card != null)
                await CardPileCmd.RemoveFromDeck(card);
        }

        await ShowPagedFinal("VOTE_DESC");
    }

    // 选项 3：获得事件遗物「最想当老公的榜单」。
    private async Task TakeRanking()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<HusbandRanking>().ToMutable(), Owner);
        await ShowPagedFinal("HUSBAND_DESC");
    }

}
