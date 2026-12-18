using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Patches.Mutsumi;

/// <summary>
///     「教我变成“本物”」只能指定其他玩家的玩家角色：AnyAlly 原本也允许自己和宠物，
///     这里收窄 IsValidTarget，只接受 target.Player 存在、不是 Owner、且 target 正是该玩家的 Creature。
/// </summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.IsValidTarget))]
public static class TeachMeToBeRealTargetPatch
{
    private static void Postfix(CardModel __instance, Creature? target, ref bool __result)
    {
        if (!__result || __instance is not TeachMeToBeReal || target == null) return;
        if (__instance.Owner == null) return;

        var targetPlayer = target.Player;
        if (targetPlayer == null || targetPlayer == __instance.Owner || target != targetPlayer.Creature)
            __result = false;
    }
}
