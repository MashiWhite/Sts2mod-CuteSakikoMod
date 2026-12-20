using System.Collections.Generic;
using System.Linq;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.DawnStar;

/// <summary>黎明之星轮盘赌的纯规则（下注区、赔率、逃跑概率/伤害曲线）。主机与客户端共用。</summary>
public static class DawnStarRouletteRules
{
    public const int SmallChip = 5;
    public const int BigChip = 50;

    public const int PhaseBetting = 0;
    public const int PhaseSpinning = 1;
    public const int PhaseSettling = 2;
    public const int PhaseEnded = 3;

    public const int ExitNone = 0;
    public const int ExitExchange = 1;
    public const int ExitEscape = 2;

    public const int OutcomeNone = 0;
    public const int OutcomeExchange = 1;
    public const int OutcomeEscapeSafe = 2;
    public const int OutcomeEscapeCaught = 3;

    public const int ActionPlace = 0;
    public const int ActionAllIn = 1;
    public const int ActionReset = 2;
    public const int ActionVoteSpin = 3;
    public const int ActionExitExchange = 4;
    public const int ActionExitEscape = 5;
    public const int ActionVoteLeave = 6;
    public const int ActionBorrow = 7;

    public const double SpinAnimationSeconds = 3.4;

    /// <summary>欧洲轮盘顺时针刻度（自顶部开始）。</summary>
    public static readonly int[] WheelOrder =
    [
        0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10,
        5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26
    ];

    private static readonly HashSet<int> RedNumbers =
    [
        1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36
    ];

    private static readonly string[] SimpleBets =
    [
        "red", "black", "odd", "even", "low", "high",
        "dozen0", "dozen1", "dozen2", "col0", "col1", "col2"
    ];

    /// <summary>每 5 筹码欠款的“被抓住概率 n%”增量：先快后慢，18 档合计 50。</summary>
    private static readonly int[] EscapeChanceSteps =
        [10, 8, 5, 4, 4, 3, 3, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1];

    /// <summary>每 5 筹码欠款的“被抓后失去生命 m%”增量：先快后慢，18 档合计 90。</summary>
    private static readonly int[] EscapeDamageSteps =
        [22, 12, 9, 7, 6, 5, 4, 4, 3, 3, 2, 2, 2, 2, 2, 2, 2, 1];

    public static bool IsRed(int number) => RedNumbers.Contains(number);

    public static int WheelIndex(int number)
    {
        for (var i = 0; i < WheelOrder.Length; i++)
            if (WheelOrder[i] == number)
                return i;
        return 0;
    }

    public static bool IsValidBetId(string? betId)
    {
        if (string.IsNullOrEmpty(betId)) return false;
        if (betId.StartsWith("num:", System.StringComparison.Ordinal))
            return int.TryParse(betId.AsSpan(4), out var n) && n >= 0 && n <= 36;
        return SimpleBets.Contains(betId);
    }

    public static string NumberBetId(int number) => $"num:{number}";

    /// <summary>中奖时返还的倍数（含本金）；0 表示未中。</summary>
    public static int GetPayoutMultiplier(string? betId, int result)
    {
        if (string.IsNullOrEmpty(betId)) return 0;
        if (betId.StartsWith("num:", System.StringComparison.Ordinal))
        {
            return int.TryParse(betId.AsSpan(4), out var n) && n == result ? 36 : 0;
        }

        switch (betId)
        {
            case "red": return result != 0 && IsRed(result) ? 2 : 0;
            case "black": return result != 0 && !IsRed(result) ? 2 : 0;
            case "odd": return result != 0 && result % 2 == 1 ? 2 : 0;
            case "even": return result != 0 && result % 2 == 0 ? 2 : 0;
            case "low": return result is >= 1 and <= 18 ? 2 : 0;
            case "high": return result is >= 19 and <= 36 ? 2 : 0;
            case "dozen0": return result is >= 1 and <= 12 ? 3 : 0;
            case "dozen1": return result is >= 13 and <= 24 ? 3 : 0;
            case "dozen2": return result is >= 25 and <= 36 ? 3 : 0;
            // 下注表从上到下三排：3,6,...36（col0）/2,5,...35（col1）/1,4,...34（col2）。
            case "col0": return result > 0 && result % 3 == 0 ? 3 : 0;
            case "col1": return result > 0 && result % 3 == 2 ? 3 : 0;
            case "col2": return result > 0 && result % 3 == 1 ? 3 : 0;
            default: return 0;
        }
    }

    public static int EscapeChancePercent(int debt)
    {
        if (debt <= 0) return 0;
        var steps = System.Math.Min(EscapeChanceSteps.Length, debt / 5);
        var total = 0;
        for (var i = 0; i < steps; i++) total += EscapeChanceSteps[i];
        return total;
    }

    public static int EscapeDamagePercent(int debt)
    {
        if (debt <= 0) return 0;
        var steps = System.Math.Min(EscapeDamageSteps.Length, debt / 5);
        var total = 0;
        for (var i = 0; i < steps; i++) total += EscapeDamageSteps[i];
        return total;
    }
}
