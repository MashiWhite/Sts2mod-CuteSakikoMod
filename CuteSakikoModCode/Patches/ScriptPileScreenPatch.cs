using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Patches;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Screens;
using STS2RitsuLib.CardPiles;
using STS2RitsuLib.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     剧本堆界面：补上原版牌组那样的底部说明；打开时再刷一次角色卡面与泛光。
/// </summary>
[HarmonyPatch(typeof(NCardPileScreen), "_Ready")]
internal static class ScriptPileScreenPatch
{
    private static readonly AccessTools.FieldRef<NCardPileScreen, MegaRichTextLabel> BottomLabelRef =
        AccessTools.FieldRefAccess<NCardPileScreen, MegaRichTextLabel>("_bottomLabel");

    private static void Postfix(NCardPileScreen __instance)
    {
        if (__instance.Pile is not ModCardPile pile) return;

        var scriptId = ModContentRegistry.GetQualifiedCardPileId(Entry.ModId, "Script");
        if (pile.Definition.Id != scriptId) return;

        var label = BottomLabelRef.Invoke(__instance);
        if (label != null)
        {
            label.Text = "[center]" + new LocString("static_hover_tips", "CUTE_SAKIKO_MOD_CARDPILE_SCRIPT.info")
                .GetFormattedText();
            label.Visible = true;
        }

        var player = pile.Cards.FirstOrDefault()?.Owner;
        if (player != null)
            _ = RefreshAsync(__instance, player);
    }

    private static async Task RefreshAsync(Node node, Player player)
    {
        // 等网格把卡建出来，再统一刷卡面/泛光，避免后建出来的卡没有特效。
        var tree = node.GetTree();
        if (tree == null) return;
        await node.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await node.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        await RolePortraitRenderer.EnsureForRoles(player, 1);
        RolePortraitRenderer.RefreshRoleCards(player);
        RoleCardGlowPatch.RefreshAll();
    }
}
