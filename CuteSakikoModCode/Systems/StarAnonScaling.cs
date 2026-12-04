using System;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;

namespace CuteSakikoMod.CuteSakikoModCode.Systems;

/// <summary>
///     星爱音的飞返/装填成长上限。
///     同幕原版 Boss（Queen+火炬头 630、TestSubject 636、Aeonglass 535）血量区间约 535~636；
///     星爱音两条命基础为普通 240~320 / 高进阶 440~520 / 恐惧 520~600，
///     因此成长加成最多补到「高进阶两条命 ≈ 650」，再高就会明显超过同幕原版。
/// </summary>
public static class StarAnonScaling
{
    /// <summary>最大生命成长上限按进阶分档：普通 300、高进阶 100、恐惧 60。</summary>

    /// <summary>时之表额外治疗上限：总治疗 = 20% + 5% = 25%，即最多回复上回合伤害的 50%。</summary>
    public const int MaxExtraHealPercent = 5;

    /// <summary>力量成长上限：2 基础 + 最多 10，单次 BuffStrength 最多 +12。</summary>
    public const int MaxStrengthAmount = 12;

    /// <summary>LastRetrograde 每玩家基础出牌上限。</summary>
    public const int BaseCardLimitPerPlayer = 30;

    /// <summary>每层装填降低的出牌上限。</summary>
    public const int CardLimitDecreasePerReload = 4;

    /// <summary>LastRetrograde 每玩家每回合最少可出牌数；避免 SL 多了被锁死。</summary>
    public const int MinCardLimitPerPlayer = 12;

    public static int HpBoost(int playCount, int reloads)
    {
        if (playCount <= 0 || reloads <= 0) return 0;

        var cap = 300;
#if STS2_AT_LEAST_0_113_0
        if (AscensionHelper.IsDread()) cap = 60;
        else if (AscensionHelper.HasAscension(AscensionLevel.ToughEnemies)) cap = 100;
#endif

        return Math.Min(playCount * reloads / 10, cap);
    }

    public static int StrengthAmount(int playCount, int reloads)
    {
        var amount = 2 + (int)(playCount / 100f * reloads);
        return Math.Min(amount, MaxStrengthAmount);
    }

    public static float ExtraHealPercent(int playCount, int reloads)
    {
        if (playCount <= 0 || reloads <= 0) return 0f;
        return Math.Min(playCount / 50f * reloads, MaxExtraHealPercent);
    }

    /// <summary>每个玩家单独计算，不再按人数乘总上限。</summary>
    public static int CardLimit(int reloads)
    {
        return Math.Max(MinCardLimitPerPlayer, BaseCardLimitPerPlayer - reloads * CardLimitDecreasePerReload);
    }
}
