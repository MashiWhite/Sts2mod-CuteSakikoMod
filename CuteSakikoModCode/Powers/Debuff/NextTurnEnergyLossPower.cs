using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Debuff;

/// <summary>
///     下回合失去能量：玩家下回合能量重置后失去 Amount 点能量，然后移除。
///     Amount 为 1 时即「下回合失去 1 点能量」。
/// </summary>
public sealed class NextTurnEnergyLossPower : CuteSakikoModPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override async Task AfterEnergyReset(Player player)
    {
        if (player != Owner.Player) return;
        var amount = Amount;
        await PowerCmd.Remove(this);
        if (amount > 0)
            await PlayerCmd.LoseEnergy(amount, player);
    }
}
