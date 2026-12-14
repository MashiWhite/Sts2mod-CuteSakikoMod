using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Relics;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     四季遗物在局内换季时，RelicModel.Icon 的路径已经变了，
///     但 NRelicInventoryHolder 只在 OnModelChanged 时刷新纹理；
///     这里在 DisplayAmountChanged（每回合都会触发）后重设当前图标。
/// </summary>
[HarmonyPatch(typeof(NRelicInventoryHolder), "OnDisplayAmountChanged")]
internal static class FourSeasonsIconRefreshPatch
{
    private static void Postfix(NRelicInventoryHolder __instance)
    {
        var relic = __instance.Relic;
        if (relic?.Model is not FourSeasons) return;
        relic.Icon.Texture = relic.Model.Icon;
        if (relic.Outline != null)
            relic.Outline.Texture = relic.Model.IconOutline;
    }
}
