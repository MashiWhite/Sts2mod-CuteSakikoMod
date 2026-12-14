using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Character.Mygo;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class LockedRoomEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/locked_room.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => true;

    /// <summary>选项 3 需要爱音 + 祥子两名玩家，属于刚需多人；只在多人模式出现。</summary>
    protected override bool RequiresMultiplayerToUnlock => true;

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
        SetEventState(PageDescription("SECOND"), new List<EventOption>
        {
            new(this, GoSecondPart2, ModOptionKey("SECOND", "CONTINUE"))
        });
        return Task.CompletedTask;
    }

    private Task GoSecondPart2()
    {
        return ShowPagedPage("SECOND_PART2", GoThird);
    }

    private Task GoThird()
    {
        return ShowPagedPage("THIRD", GoThirdPart2);
    }

    private Task GoThirdPart2()
    {
        SetEventState(PageDescription("THIRD_PART2"), new List<EventOption>
        {
            new(this, GoFourthPart1, ModOptionKey("THIRD_PART2", "CONTINUE"))
        });
        return Task.CompletedTask;
    }

    private Task GoFourthPart1()
    {
        return ShowPagedPage("FOURTH_PART1", GoFourth);
    }

    private Task GoFourth()
    {
        var options = new List<EventOption>
        {
            new(this, EnsemblePart1, ModOptionKey("FOURTH", "ENSEMBLE")),
            new(this, PraisePart1, ModOptionKey("FOURTH", "PRAISE"))
        };

        if (HasAnonAndSaki())
            options.Add(RelicOptionWithCustomText<DoorSign>("FOURTH", "TRY", TryPart1));
        else
            options.Add(new EventOption(this, null, ModOptionKey("FOURTH", "TRY_LOCKED")));

        SetEventState(PageDescription("FOURTH"), options);
        return Task.CompletedTask;
    }

    private bool HasAnonAndSaki()
    {
        if (Owner?.RunState == null) return false;
        var hasAnon = Owner.RunState.Players.Any(player => player.Character is CuteAnon);
        var hasSaki = Owner.RunState.Players.Any(player => player.Character is CuteSaki);
        return hasAnon && hasSaki;
    }

    private async Task EnsemblePart1()
    {
        if (Owner == null) return;

        // 奖励必须前置：结局 Part1 带「立即退出」跳过，不能等 Part2 的 onDone 再发升级。
        var cards = Owner.Deck.Cards
            .Where(card => card.IsUpgradable)
            .TakeRandom(2, Owner.RunState.Rng.CombatCardSelection)
            .ToList();
        foreach (var card in cards)
            CardCmd.Upgrade(card);

        await ShowPagedPage("ENSEMBLE_PART1", EnsemblePart2, allowSkip: true);
    }

    private Task EnsemblePart2()
    {
        return ShowPagedFinal("ENSEMBLE_PART2");
    }

    private async Task PraisePart1()
    {
        if (Owner == null) return;
        await CreatureCmd.GainMaxHp(Owner.Creature, 7m);
        await ShowPagedPage("PRAISE_PART1", PraisePart2, allowSkip: true);
    }

    private Task PraisePart2()
    {
        return ShowPagedFinal("PRAISE_PART2");
    }

    private async Task TryPart1()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<DoorSign>().ToMutable(), Owner);
        await ShowPagedPage("TRY_PART1", TryPart2, allowSkip: true);
    }

    private Task TryPart2()
    {
        return ShowPagedFinal("TRY_PART2");
    }

    private LocString PageDescription(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
}
