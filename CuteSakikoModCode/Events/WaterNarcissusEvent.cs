using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Compat;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class WaterNarcissusEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/water_narcissus.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => true;

    protected override bool RequiresMultiplayerToUnlock => false;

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
        var maxHpLoss = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.10m);

        var options = new List<EventOption>
        {
            new EventOption(
                this,
                Leave,
                ModOptionKey("CHOICE", "LEAVE"),
                HoverTipFactory.FromPotion<LiquidMemories>()),
            OptionWithVars("CHOICE", "SELF_PITY", SelfPity, d => d.Add("MaxHpLoss", maxHpLoss))
                .ThatDoesDamage(maxHpLoss),
            RelicOptionWithCustomText<WaterMask>("CHOICE", "SIT", Sit)
        };

        SetEventState(PageLoc("CHOICE"), options);
        return Task.CompletedTask;
    }

    private async Task Leave()
    {
        if (Owner == null) return;
        await PotionCmd.TryToProcure(ModelDb.Potion<LiquidMemories>().ToMutable(), Owner);
        await PotionCmd.TryToProcure(ModelDb.Potion<LiquidMemories>().ToMutable(), Owner);
        await ShowPagedFinal("LEAVE_DESC");
    }

    private async Task SelfPity()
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

        await ShowPagedFinal("SELF_PITY_DESC");
    }

    private async Task Sit()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<WaterMask>().ToMutable(), Owner);
        await ShowPagedFinal("SIT_DESC");
    }

    private LocString PageLoc(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
}
