using STS2RitsuLib.RunData;

namespace CuteSakikoMod.CuteSakikoModCode.Singletons;

/// <summary>
///     四季的全局存档数据。放在本局 RunSavedData 里，跨房间 / 跨战斗保留；
///     LastRound 只用于同一回合去重（多个持有者/多次 hook 只涨一次）。
/// </summary>
public sealed class FourSeasonsRunData
{
    public int TurnCounter { get; set; }
    public int LastRound { get; set; }
}

public static class FourSeasonsManager
{
    public static RunSavedData<FourSeasonsRunData>? RunDataSlot { get; set; }

    /// <summary>1-3 春、4-6 夏、7-9 秋、10-12 冬、13-15 春……</summary>
    public static int SeasonOf(int turnCounter)
    {
        if (turnCounter <= 0) return 0;
        return (turnCounter - 1) / 3 % 4;
    }
}
