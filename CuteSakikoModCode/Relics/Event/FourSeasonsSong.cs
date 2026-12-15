using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     四季虫歌：
///     在「？」房间内受到的伤害 -50%；失去最大生命值时少失去 1 点（最低到 0，所有来源，不限房间）。
///     最大生命损失由 FourSeasonsSongMaxHpPatch 统一拦截。
/// </summary>
public sealed class FourSeasonsSong : CuteSakikoEventRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;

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
        if (Owner?.Creature == null || target != Owner.Creature) return 1m;
        if (Owner.RunState?.CurrentRoom?.RoomType != RoomType.Event) return 1m;
        return 0.5m;
    }

    public override async Task AfterObtained()
    {
        await base.AfterObtained();
#if STS2_AT_LEAST_0_113_0
        GloryBossCompat.Apply(Owner);
#endif
    }
}
