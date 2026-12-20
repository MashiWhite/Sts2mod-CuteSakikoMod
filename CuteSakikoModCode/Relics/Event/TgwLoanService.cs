using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>一次成功贷款的结果（与 TgwCard 的商店贷款规则一致）。</summary>
public readonly record struct TgwLoanResult(bool IsFirst, int Principal, int Debt, int Level);

/// <summary>
///     丰川贷款的共享办理入口：商店 TogawaLoanButton 与黎明之星轮盘的 TGW 按钮共用同一套
///     TgwCard 资格/利息/楼层记录逻辑，避免两处规则分叉。
/// </summary>
public static class TgwLoanService
{
    public static bool CanLoan(Player player)
    {
        var relic = player.GetRelic<TgwCard>();
        return relic == null || relic.CanLoan(player);
    }

    public static int PreviewPrincipal(Player player)
    {
        return player.GetRelic<TgwCard>()?.LoanPrincipal ?? 50;
    }

    public static bool IsSupportedPrincipal(int principal)
    {
        return principal is 50 or 75 or 100 or 125;
    }

    public static int GetLoanDebt(int principal)
    {
        return (int)Math.Ceiling(principal * TgwCard.InterestMultiplier);
    }

    /// <summary>轮盘兑换离开已从可用资金扣过欠款：清 TgwCard 欠款/升级状态，不重复动金币。</summary>
    public static bool RepayFromRoulette(Player player)
    {
        return player.GetRelic<TgwCard>()?.RepayFromRoulette() ?? false;
    }

    public static async Task<TgwLoanResult?> TryTakeLoanAsync(Player player)
    {
        var relic = player.GetRelic<TgwCard>();
        int principal;
        int debt;
        int level;
        bool isFirst;

        if (relic == null)
        {
            var obtained = await RelicCmd.Obtain<TgwCard>(player);
            if (obtained == null) return null;
            isFirst = true;
            relic = obtained;
            principal = relic.LoanPrincipal;
            debt = relic.LoanDebt;
            level = relic.Level;
        }
        else
        {
            if (!relic.CanLoan(player)) return null;
            isFirst = false;
            principal = relic.LoanPrincipal;
            debt = relic.LoanDebt;
            level = relic.Level;
        }

        relic.Debt = debt;
        relic.MarkLoaned(player);
        relic.SetLoaning(true);
        try
        {
            await PlayerCmd.GainGold(principal, player);
        }
        finally
        {
            relic.SetLoaning(false);
        }
        relic.Flash();
        return new TgwLoanResult(isFirst, principal, debt, level);
    }
}
