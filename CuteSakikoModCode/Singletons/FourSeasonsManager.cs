using STS2RitsuLib.RunData;

namespace CuteSakikoMod.CuteSakikoModCode.Singletons;

/// <summary>
///     四季的全局存档数据。放在本局 RunSavedData 里，跨房间 / 跨战斗保留；
///     LastRound 只用于同一回合去重（多个持有者/多次 hook 只涨一次）。
///     起始季节不在这里：每位玩家的 FourSeasons 遗物各自存一份（[SavedProperty]）。
/// </summary>
public sealed class FourSeasonsRunData
{
    public int TurnCounter { get; set; }
    public int LastRound { get; set; }
}

public static class FourSeasonsManager
{
    public static RunSavedData<FourSeasonsRunData>? RunDataSlot { get; set; }

    /// <summary>
    ///     按持有者各自的起始季节偏移当前季节：1-3 为起始季节、4-6 为下一季，依此类推循环；
    ///     turnCounter ≤ 0 或 startSeason 无效时按春（0）处理。
    /// </summary>
    public static int SeasonOf(int turnCounter, int startSeason)
    {
        var start = startSeason is >= 0 and < 4 ? startSeason : 0;
        if (turnCounter <= 0) return start;
        return (start + (turnCounter - 1) / 3) % 4;
    }
}
