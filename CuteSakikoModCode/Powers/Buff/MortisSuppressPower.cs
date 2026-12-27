using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

/// <summary>
///     莫提斯（专属角色）：暂时移除自身所有能力（升级版只移除负面效果），扮演结束时返还。
///     与 MasqueradePower 同思路：用 RemoveInternal 摘下原 PowerModel 实例（不触发 AfterRemoved），
///     保留实例与层数；返还时 ApplyInternal 原样放回，不重复触发 AfterApplied / 数值修正。
/// </summary>
public sealed class MortisSuppressPower : CuteSakikoModPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>true = 升级版角色：只移除负面效果；false = 未升级：移除全部能力。</summary>
    [SavedProperty] public bool DebuffsOnly { get; set; }

    private readonly List<(PowerModel Power, int Amount)> _removed = new();

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        Capture();
        return Task.CompletedTask;
    }

    private void Capture()
    {
        var owner = Owner;
        if (owner == null) return;
        foreach (var power in owner.Powers.ToList())
        {
            if (ReferenceEquals(power, this)) continue;
            if (power is MasqueradePower or SandpitPower) continue; // 其它特殊玩法的全局标记，不摘
            if (DebuffsOnly && power.TypeForCurrentAmount != PowerType.Debuff) continue;
            _removed.Add((power, power.Amount));
            power.RemoveInternal();
        }
    }

    /// <summary>扮演结束：按原顺序放回被移除的能力，然后移除本标记。</summary>
    public async Task RestoreAndRemove(PlayerChoiceContext ctx)
    {
        var owner = Owner;
        if (owner != null && !owner.IsDead)
        {
            foreach (var (power, amount) in _removed)
            {
                if (amount == 0) continue;
                power.ApplyInternal(owner, amount, true);
            }
        }
        _removed.Clear();
        await PowerCmd.Remove(this);
    }
}
