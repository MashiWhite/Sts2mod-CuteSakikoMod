using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Character.Mygo;
using CuteSakikoMod.CuteSakikoModCode.Compat;
using CuteSakikoMod.CuteSakikoModCode.Potions.Shared.Event;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class AstronomyClubEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/astronomy_club.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => true;

    protected override bool RequiresMultiplayerToUnlock => true;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = new List<EventOption>(BeginPagedInitialOptions("INITIAL", GoChoice))
        {
            new(this, GoChoice, InitialOptionKey("SKIP_STORY"))
        };
        return options;
    }

    private Task GoChoice()
    {
        var maxHpLoss = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.08m);

        var options = new List<EventOption>
        {
            new EventOption(
                this,
                Look,
                ModOptionKey("CHOICE", "LOOK"),
                HoverTipFactory.FromPotion<StarStonePotion>()),
            OptionWithVars("CHOICE", "SNEAK_SNS", SneakSns, d => d.Add("MaxHpLoss", maxHpLoss))
                .ThatDoesDamage(maxHpLoss)
        };

        if (HasAnonAndSaki())
            options.Add(RelicOptionWithCustomText<Telescope>("CHOICE", "RELIC", UseTelescope));
        else
            options.Add(new EventOption(this, null, ModOptionKey("CHOICE", "RELIC_LOCKED")));

        SetEventState(PageLoc("CHOICE"), options);
        return Task.CompletedTask;
    }

    private bool HasAnonAndSaki()
    {
        if (Owner?.RunState == null) return false;
        var hasAnon = Owner.RunState.Players.Any(player => player.Character is CuteAnon);
        var hasSaki = Owner.RunState.Players.Any(player => player.Character is CuteSaki);
        return hasAnon && hasSaki;
    }

    private async Task Look()
    {
        if (Owner == null) return;
        await PlayerCmd.GainMaxPotionCount(1, Owner);
        await PotionCmd.TryToProcure(ModelDb.Potion<StarStonePotion>().ToMutable(), Owner);
        await ShowPagedFinal("LOOK_DESC");
    }

    private async Task SneakSns()
    {
        if (Owner == null) return;

        // 原表「失去最大生命值 8% 的生命值」= 按最大生命算数值，扣除当前生命（不是减少最大生命）。
        await DamageCompat.Damage(
            new ThrowingPlayerChoiceContext(),
            Owner.Creature,
            Math.Floor(Owner.Creature.MaxHp * 0.08m),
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

        await ShowPagedFinal("SNEAK_SNS_DESC");
    }

    private async Task UseTelescope()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<Telescope>().ToMutable(), Owner);
        await ShowPagedFinal("RELIC_DESC");
    }

    private LocString PageLoc(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
}
