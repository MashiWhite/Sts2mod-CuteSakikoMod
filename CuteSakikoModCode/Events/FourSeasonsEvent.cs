using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class FourSeasonsEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/four_seasons.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => false;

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
        var options = new List<EventOption>
        {
            RelicOptionWithCustomText<FourSeasons>("SECOND", "TRUTH", Truth)
        };

        // 生命值必须严格高于 80%；恰好 80% 算锁定。
        if (Owner?.Creature != null && Owner.Creature.CurrentHp > Owner.Creature.MaxHp * 0.8m)
            options.Add(RelicOptionWithCustomText<FourSeasonsSong>("SECOND", "LIE", Lie));
        else
            options.Add(new EventOption(this, null, ModOptionKey("SECOND", "LIE_LOCKED")));

        SetEventState(PageDescription("SECOND"), options);
        return Task.CompletedTask;
    }

    private async Task Truth()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<FourSeasons>().ToMutable(), Owner);
        await ShowPagedFinal("TRUTH_DESC");
    }

    private Task Lie()
    {
        SetEventState(PageDescription("LIE_PART1_INTRO"), new List<EventOption>
        {
            new(this, LieOptions, ModOptionKey("LIE_PART1_INTRO", "CONTINUE"))
        });
        return Task.CompletedTask;
    }

    private Task LieOptions()
    {
        SetEventState(PageDescription("LIE_PART1"), new List<EventOption>
        {
            RelicOptionWithCustomText<FourSeasonsSong>("LIE_PART1", "WAKE_FOR_SNOW", WakeForSnow)
        });
        return Task.CompletedTask;
    }

    private async Task WakeForSnow()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<FourSeasonsSong>().ToMutable(), Owner);
        await ShowPagedFinal("LIE_PART2");
    }

    private LocString PageDescription(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
}
