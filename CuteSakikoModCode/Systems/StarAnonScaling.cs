using System;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;

namespace CuteSakikoMod.CuteSakikoModCode.Systems;

/// <summary>
///     星爱音的飞返/装填成长与磨损。
///     同幕原版 Boss（Queen+火炬头 630、TestSubject 636、Aeonglass 535）血量基准约 600；
///     零计数高进阶等效约 75%，飞返×读档乘积达到 800 时等效约 150%。
///     成长只来自玩家真实读档与真实打出的飞返，Boss 意图不再自喂计数。
/// </summary>
public static class StarAnonScaling
{
    /// <summary>旧版成长式里 P×R 的归一化乘积（未含增幅系数）。</summary>
    public const int LegacyGrowthProduct = 1000;

    /// <summary>读档/飞返成长的归一化增幅：1.25 × P × R / 1000，即 P×R 达到 800 时成长封顶。</summary>
    public const decimal ProgressAmplification = 1.25m;

    /// <summary>回血率下限（百分比，作用于上回合未格挡伤害）。</summary>
    public const int BaseHealPercent = 5;

    /// <summary>回血率上限（百分比）。</summary>
    public const int MaxHealPercent = 30;

    /// <summary>每次 BuffStrength 类动作的基础力量。</summary>
    public const int StrengthBase = 2;

    /// <summary>每次 BuffStrength 类动作随成长进度额外增加的最大力量（满档每次共 6）。</summary>
    public const int StrengthGrowthBonus = 4;

    /// <summary>LastRetrograde 每玩家基础出牌上限。</summary>
    public const int BaseCardLimitPerPlayer = 30;

    /// <summary>每层读档降低的出牌上限（较旧版 -4 略微加重）。</summary>
    public const int CardLimitDecreasePerReload = 5;

    /// <summary>LastRetrograde 每玩家每回合最少可出牌数；避免读档多了被锁死。</summary>
    public const int MinCardLimitPerPlayer = 12;

    /// <summary>成长进度 u：min(1, 1.25 × P × R / 1000)。</summary>
    public static decimal Progress(int playCount, int reloads)
    {
        if (playCount <= 0 || reloads <= 0) return 0m;
        var progress = ProgressAmplification * playCount * reloads / LegacyGrowthProduct;
        return progress >= 1m ? 1m : progress;
    }

    /// <summary>每条命的额外生命上限按进阶分档：普通 230、高进阶 150、恐惧 110。</summary>
    public static int HpBoostCap()
    {
        var cap = 230;
#if STS2_AT_LEAST_0_113_0
        if (AscensionHelper.IsDread()) cap = 110;
        else if (AscensionHelper.HasAscension(AscensionLevel.ToughEnemies)) cap = 150;
#endif
        return cap;
    }

    public static int HpBoost(int playCount, int reloads)
    {
        var progress = Progress(playCount, reloads);
        if (progress <= 0m) return 0;
        var cap = HpBoostCap();
        var boost = (int)Math.Round(cap * progress, MidpointRounding.AwayFromZero);
        return Math.Min(boost, cap);
    }

    /// <summary>每次 BuffStrength 类动作的力量：2 + floor(4 × u)，从 2 渐增至 6；力量总量不设上限。</summary>
    public static int StrengthAmount(int playCount, int reloads)
    {
        var progress = Progress(playCount, reloads);
        return StrengthBase + (int)Math.Floor(StrengthGrowthBonus * progress);
    }

    /// <summary>回血率（百分比）：5% + 25% × u，范围 5%～30%。</summary>
    public static float HealPercent(int playCount, int reloads)
    {
        var progress = Progress(playCount, reloads);
        return (float)(BaseHealPercent + (MaxHealPercent - BaseHealPercent) * progress);
    }

    /// <summary>每个玩家单独计算，不再按人数乘总上限。</summary>
    public static int CardLimit(int reloads)
    {
        return Math.Max(MinCardLimitPerPlayer, BaseCardLimitPerPlayer - reloads * CardLimitDecreasePerReload);
    }

    /// <summary>飞返基础伤害（未计升级 +6 与恐惧减半）：max(3, 10 - ceil(1.25 × 读档次数))。</summary>
    public static int FlybackBaseDamage(int reloads)
    {
        var wear = (int)Math.Ceiling(ProgressAmplification * reloads);
        return Math.Max(3, 10 - wear);
    }
}
