using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>角色卡显示前按 RoleId 重新计算效果描述，修复读档后回退默认文案的问题。</summary>
[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals))]
internal static class RoleCardTextPatch
{
    private static void Prefix(NCard __instance)
    {
        if (__instance.Model is RoleCard roleCard) roleCard.RefreshRoleText();
    }
}
