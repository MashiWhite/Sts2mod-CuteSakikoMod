#if STS2_AT_LEAST_0_113_0
using CuteSakikoMod.CuteSakikoModCode.Encounters.Boss;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     TimeWatch 与四季虫歌的第三幕 Boss 兼容：
///     只有四季虫歌 → 立希；两者都有 → 星爱音第一、立希第二（前提是双 Boss 槽）。
///     普通模式只有一个 Boss 槽时，按 TimeWatch 优先级取星爱音。
/// </summary>
internal static class GloryBossCompat
{
    public static void Apply(Player? owner)
    {
        if (owner?.RunState == null) return;
        var glory = owner.RunState.Acts.FirstOrDefault(act => act is Glory);
        if (glory == null) return;
        if (!owner.Relics.Any(relic => relic is FourSeasonsSong)) return;

        var starAnon = ModelDb.GetById<EncounterModel>(ModelDb.GetId<StarAnonEncounter>());
        var taki = ModelDb.GetById<EncounterModel>(ModelDb.GetId<TenDayTakiEncounter>());
        var hasTimeWatch = owner.Relics.Any(relic => relic is TimeWatch);

        if (hasTimeWatch)
        {
            if (glory.BossEncounter.Id != starAnon.Id)
                glory.SetBossEncounter(starAnon);

            if (glory.HasSecondBoss && glory.SecondBossEncounter?.Id != taki.Id)
                glory.SetSecondBossEncounter(taki);
        }
        else
        {
            if (glory.BossEncounter.Id != taki.Id)
                glory.SetBossEncounter(taki);

            // 双 Boss 时如果随机第二 Boss 正好也是立希，换成星爱音，避免重复。
            if (glory.HasSecondBoss && glory.SecondBossEncounter?.Id == taki.Id)
                glory.SetSecondBossEncounter(starAnon);
        }
    }
}
#endif
