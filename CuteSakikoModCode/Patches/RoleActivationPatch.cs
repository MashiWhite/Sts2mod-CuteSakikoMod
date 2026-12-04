using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Hooks;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     玩家回合开始前，为「有角色的玩家」确保扮演能力并结算；
///     不依赖 Mortis 初始遗物，其他角色拿到角色/相关卡后同样触发。
/// </summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.AfterSideTurnStart))]
internal static class RoleActivationPatch
{
    private static void Prefix(ICombatState combatState, CombatSide side)
    {
        if (side != CombatSide.Player) return;
        foreach (var player in combatState.Players)
            _ = RoleActivation.EnsureForTurn(player, combatState);
    }
}
