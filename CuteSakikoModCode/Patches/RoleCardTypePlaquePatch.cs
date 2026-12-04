using System.Reflection;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Others;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Nodes.Cards;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>角色卡的类型牌匾显示「角色」，不用原版「任务」。</summary>
[HarmonyPatch(typeof(NCard), "UpdateTypePlaque")]
internal static class RoleCardTypePlaquePatch
{
    private static readonly FieldInfo? TypeLabelField = AccessTools.Field(typeof(NCard), "_typeLabel");

    private static void Postfix(NCard __instance)
    {
        if (__instance.Model is not RoleCard) return;
        if (TypeLabelField?.GetValue(__instance) is not MegaLabel label) return;
        label.SetTextAutoSize(RoleTypeText());
    }

    private static string RoleTypeText()
    {
        try
        {
            var title = ModKeywordRegistry.GetTitle(CutesakiKeywords.Role.GetModCardKeyword())?.GetFormattedText();
            if (!string.IsNullOrWhiteSpace(title)) return title;
        }
        catch
        {
            // 本地化未就绪时回退。
        }

        return "角色";
    }
}
