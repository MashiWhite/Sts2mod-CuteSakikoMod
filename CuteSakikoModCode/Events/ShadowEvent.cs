using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Compat;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class ShadowEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/shadow.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => true;

    protected override bool RequiresMultiplayerToUnlock => false;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = new List<EventOption>(BeginPagedInitialOptions("INITIAL", GoSecond))
        {
            new(this, GoFourth, InitialOptionKey("SKIP_STORY"))
        };
        return options;
    }

    private Task GoSecond()
    {
        return ShowPagedPage("SECOND", GoThird);
    }

    private Task GoThird()
    {
        return ShowPagedPage("THIRD", GoFourth);
    }

    private Task GoFourth()
    {
        var healAmount = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.15m);
        var maxHpLoss = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.10m);

        var options = new List<EventOption>
        {
            OptionWithVars("FOURTH", "STOKE_FIRE", StokeFire, d => d.Add("Heal", healAmount)),
            OptionWithVars("FOURTH", "SEND_BACK", SendBack, d => d.Add("MaxHpLoss", maxHpLoss))
                .ThatDoesDamage(maxHpLoss)
        };

        if (HasSaki())
            options.Add(RelicOptionWithCustomText<SameShadow>("FOURTH", "BLOW_OUT", BlowOutPart1));
        else
            options.Add(new EventOption(this, null, ModOptionKey("FOURTH", "BLOW_OUT_LOCKED")));

        SetEventState(PageDescription("FOURTH"), options);
        return Task.CompletedTask;
    }

    private bool HasSaki()
    {
        return Owner?.RunState != null
               && Owner.RunState.Players.Any(player => player.Character is CuteSaki);
    }

    private async Task StokeFire()
    {
        if (Owner == null) return;
        await CreatureCmd.Heal(Owner.Creature, Math.Floor(Owner.Creature.MaxHp * 0.15m));
        await ShowPagedFinal("STOKE_FIRE_DESC");
    }

    private async Task SendBack()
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

        await ShowPagedPage("SEND_BACK_DESC_PART1", FinishSendBack, allowSkip: true);
    }

    private async Task FinishSendBack()
    {
        await ShowPagedFinal("SEND_BACK_DESC");
    }

    private async Task BlowOutPart1()
    {
        if (Owner == null) return;

        // 奖励必须前置：BlowOutPart1 允许「立即退出」，不能等 Part2 的 onDone 才发遗物。
        await RelicCmd.Obtain(ModelDb.Relic<SameShadow>().ToMutable(), Owner);
        await ShowPagedPage("BLOW_OUT_PART1", BlowOutPart2, allowSkip: true);
    }

    private Task BlowOutPart2()
    {
        return ShowPagedFinal("BLOW_OUT_PART2");
    }

    private LocString PageDescription(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
}
