using CuteSakikoMod.CuteSakikoModCode.Singletons;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     四季：
///     每 3 回合切换一次季节（本局全局保留）；遗物本体只显示当前季节，
///     悬浮提示显示完整四季。伤害/格挡效果见 ModifyDamage / ModifyBlock。
/// </summary>
public sealed class FourSeasons : CuteSakikoEventRelic
{
    private static readonly string[] SeasonImageNames = { "Spring", "Summer", "Autumn", "Winter" };
    private const string DefaultSmallIconPath = "res://CuteSakikoMod/images/relics/FourSeasons.png";
    private const string DefaultBigIconPath = "res://CuteSakikoMod/images/relics/big/FourSeasons.png";

    public override bool ShowCounter => true;

    public override int DisplayAmount => TurnsUntilNextSeason();

    public override RelicRarity Rarity => RelicRarity.Event;

    // 图鉴（Owner == null）保持四色四季图；局内按当前季节切换小图/大图。
    // 必须走 RitsuLib 的 AssetProfile（它会 Harmony 前缀覆盖 PackedIconPath/BigIconPath）。
    public override RelicAssetProfile AssetProfile
    {
        get
        {
            // 图鉴/预加载会拿 canonical 模型调 AssetProfile；canonical 不能访问 Owner，
            // 否则会抛 CanonicalModelException。
            if (!IsMutable || Owner == null)
                return new RelicAssetProfile(DefaultSmallIconPath, DefaultSmallIconPath, DefaultBigIconPath);
            var name = SeasonImageNames[GetSeasonIndex()];
            var icon = $"res://CuteSakikoMod/images/relics/season/FourSeasons{name}.png";
            var big = $"res://CuteSakikoMod/images/relics/big/season/FourSeasons{name}.png";
            return new RelicAssetProfile(icon, icon, big);
        }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get { yield return new DynamicVar("Season", 0m); }
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get
        {
            var title = new LocString("relics", "CUTE_SAKIKO_MOD_RELIC_FOUR_SEASONS.hover_title");
            var desc = new LocString("relics", "CUTE_SAKIKO_MOD_RELIC_FOUR_SEASONS.hover_desc");
            yield return new HoverTip(title, desc);
        }
    }

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        if (Owner?.RunState is RunState runState && FourSeasonsManager.RunDataSlot != null)
            FourSeasonsManager.RunDataSlot.Modify(runState, data => data.LastRound = 0);
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner) return Task.CompletedTask;
        if (Owner?.RunState is not RunState runState) return Task.CompletedTask;
        if (Owner.Creature?.CombatState == null) return Task.CompletedTask;
        if (FourSeasonsManager.RunDataSlot == null) return Task.CompletedTask;

        var round = Owner.Creature.CombatState.RoundNumber;
        var data = FourSeasonsManager.RunDataSlot.Get(runState);

        // 同一回合只涨一次；多持有者/多次 hook 都靠 LastRound 去重。
        if (data.LastRound != round)
        {
            FourSeasonsManager.RunDataSlot.Modify(runState, d =>
            {
                d.LastRound = round;
                d.TurnCounter++;
            });
            data = FourSeasonsManager.RunDataSlot.Get(runState);
        }

        UpdateSeasonVar(FourSeasonsManager.SeasonOf(data.TurnCounter));
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

#if CSK_GAME_108_OR_NEWER
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
#else
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
#endif
    {
        return GetSeasonIndex() switch
        {
            0 => 0.75m, // 春：全体受到伤害 -25%
            1 when dealer != null => 1.25m, // 夏：全体造成伤害 +25%
            3 when dealer != null => 0.75m, // 冬：全体造成伤害 -25%
            _ => 1m
        };
    }

    public override decimal ModifyBlockMultiplicative(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        return GetSeasonIndex() == 2 ? 1.25m : 1m; // 秋：全体获得格挡 +25%
    }

    private int GetSeasonIndex()
    {
        if (!IsMutable) return 0;
        if (Owner?.RunState is RunState runState && FourSeasonsManager.RunDataSlot != null)
            return FourSeasonsManager.SeasonOf(FourSeasonsManager.RunDataSlot.Get(runState).TurnCounter);
        return 0;
    }

    /// <summary>当前季节还剩几回合切换；UI 右下角计数器显示这个数。</summary>
    private int TurnsUntilNextSeason()
    {
        if (!IsMutable) return 3;
        if (Owner?.RunState is not RunState runState || FourSeasonsManager.RunDataSlot == null)
            return 3;
        var turnCounter = FourSeasonsManager.RunDataSlot.Get(runState).TurnCounter;
        if (turnCounter <= 0) return 3;
        return 3 - (turnCounter - 1) % 3;
    }

    private void UpdateSeasonVar(int season)
    {
        if (DynamicVars.TryGetValue("Season", out var seasonVar))
            seasonVar.BaseValue = season;
        RelicIconChanged();
        Flash();
    }
}
