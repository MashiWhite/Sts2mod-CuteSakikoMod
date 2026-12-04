using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

/// <summary>
///     玩偶当前显示的角色，仅用于 UI（标题/卡面/血量）。
///     角色效果的结算在玩家侧的 RoleActivation；玩偶只由召唤意图创建。
/// </summary>
public sealed class MortisDollRolePower : CuteSakikoModPower
{
    public override PowerType Type => PowerType.Buff;

    // 仅用于存玩偶当前角色；不在 power 栏显示「扮演」。
    protected override bool IsVisibleInternal => false;
    public override PowerStackType StackType => PowerStackType.Single;

    [SavedProperty]
    public string RoleId { get; set; } = "";

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (Owner == null) return;
        if (side != Owner.Side) return;
        await MortisDollCmd.ActDoll(Owner);
    }

    public override Task AfterRemoved(Creature oldOwner)
    {
        MortisDollUI.RemovePanel(oldOwner);
        return Task.CompletedTask;
    }
}
