using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

/// <summary>
///     有Witch在哭：等待持有者受到实际伤害（未格挡/过量伤害 &gt; 0）；
///     受到伤害后的下一个玩家回合开始时获得 Amount 点力量并移除。
/// </summary>
public sealed class WitchIsCryingPower : CuteSakikoModPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    /// <summary>打出后是否已受到过伤害；受击后置 true，下个回合开始时结算力量并移除。</summary>
    [SavedProperty] public bool Triggered { get; set; }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner) return Task.CompletedTask;
        if (Triggered) return Task.CompletedTask;
        if (result.UnblockedDamage + result.OverkillDamage <= 0) return Task.CompletedTask;

        Triggered = true;
        Flash();
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player.Creature != Owner) return;
        if (!Triggered) return;

        var strength = Amount;
        await PowerCmd.Remove(this);
        if (strength > 0)
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, strength, Owner, null);
    }
}
