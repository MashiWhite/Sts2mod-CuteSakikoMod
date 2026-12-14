using System;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class MasqueradeInvitationEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/masquerade_invitation.png"
    );

    public override bool IsShared => false;

    /// <summary>需要祥子才能解锁专属分支，归“需要 mod 角色的事件”。</summary>
    protected override bool NeedsModCharacter => true;



    protected override bool IsAllowedInternal(IRunState runState)
    {
        return true;
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        return new List<EventOption>
        {
            new(this, EnterDarkness, InitialOptionKey("CONTINUE"))
        };
    }

    private Task EnterDarkness()
    {
        var healAmount = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.15m);
        var lossAmount = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.05m);
        var options = new List<EventOption>
        {
            OptionWithVars("SECOND", "ACCEPT", Accept, d => d.Add("Heal", healAmount)),
            OptionWithVars("SECOND", "REFUSE", Refuse, d => d.Add("HpLoss", lossAmount))
                .ThatDoesDamage(lossAmount)
        };

        if (HasSakiPlayer())
        {
            options.Add(RelicOptionWithCustomText<MasqueradeRhapsody>(
                "SECOND", "BLIND_PERFORMANCE", BlindPerformance));
        }
        else
        {
            // 锁定选项：无回调，仅显示锁定文本
            options.Add(new EventOption(this, null, ModOptionKey("SECOND", "BLIND_PERFORMANCE_LOCKED")));
        }

        SetEventState(PageDescription("SECOND"), options);
        return Task.CompletedTask;
    }

    private bool HasSakiPlayer()
    {
        if (Owner?.RunState == null) return false;
        return Owner.RunState.Players.Any(p => p.Character is CuteSaki);
    }

    private async Task Accept()
    {
        var healAmount = Math.Floor(Owner!.Creature.MaxHp * 0.15m);
        await CreatureCmd.Heal(Owner.Creature, healAmount);
        SetEventFinished(PageDescription("ACCEPT_SUCCESS"));
    }

    private async Task Refuse()
    {
        var lossAmount = Math.Floor(Owner!.Creature.MaxHp * 0.05m);
        await CreatureCmd.Damage
        (
            new ThrowingPlayerChoiceContext(),
            Owner!.Creature,
            lossAmount,
            ValueProp.Unblockable | ValueProp.Unpowered,
            null,
            null
        );


        var selected = await CardSelectCmd.FromDeckForRemoval(
            Owner,
            new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, 1)
        );
        var card = selected.FirstOrDefault();
        if (card != null) await CardPileCmd.RemoveFromDeck(card);

        SetEventFinished(PageDescription("REFUSE_SUCCESS"));
    }

    private async Task BlindPerformance()
    {
        var relic = ModelDb.Relic<MasqueradeRhapsody>().ToMutable();
        await RelicCmd.Obtain(relic, Owner!);
        SetEventFinished(PageDescription("BLIND_PERFORMANCE_SUCCESS"));
    }
}
