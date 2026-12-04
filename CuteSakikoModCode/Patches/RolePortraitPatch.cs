using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>角色卡卡面：优先用游戏内动态渲染缓存的 ImageTexture；静态 base_role 也铺 role_art_bg。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.Portrait), MethodType.Getter)]
public static class RolePortraitPatch
{
    public static void Postfix(CardModel __instance, ref Texture2D __result)
    {
        if (__instance is not RoleCard role) return;

        // 没有指定怪物意图（RoleId 为空/未收录）：直接用 base_role.png，不铺底色。
        if (RoleCatalog.Get(role.RoleId) == null) return;

        if (RolePortraitRenderer.TryGet(role.RoleId, out var texture) && texture != null)
        {
            __result = texture;
            return;
        }

        var staticPath = role.CustomPortraitPath;
        if (staticPath == CardModel.MissingPortraitPath
            || (staticPath != null && staticPath.EndsWith("/base_role.png")))
        {
            var fallback = RolePortraitRenderer.GetFallbackTexture();
            if (fallback != null) __result = fallback;
        }
    }
}
