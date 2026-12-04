using System;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     正在扮演的角色卡显示原版 ShouldGlowRed 同款红光；本场战斗临时角色显示淡蓝。
///     不挂额外特效节点，图鉴/卡堆/手牌通用。
/// </summary>
[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals))]
internal static class RoleCardGlowPatch
{
    private static readonly Color TemporaryGlowColor = new(0.55f, 0.82f, 1f, 0.98f);

    private static void Postfix(NCard __instance)
    {
        Apply(__instance);
    }

    /// <summary>场景里所有角色卡重新套一次泛光；卡多时后建出来的卡也能补上。</summary>
    internal static void RefreshAll()
    {
        if (Engine.GetMainLoop() is not SceneTree tree) return;
        foreach (var node in tree.Root.FindChildren("*", "NCard", true, false))
        {
            if (node is NCard card)
                Apply(card);
        }
    }

    internal static void Apply(NCard card)
    {
        try
        {
            if (card.Model is not RoleCard roleCard) return;
            if (!roleCard.IsMutable)
            {
                Hide(card);
                return;
            }

            var active = RoleActivation.GetActiveRoleId(roleCard.Owner);

            // 还没有动态卡面时，借卡牌出现的时机按需补渲染（战斗外也能渲染）。
            if (!RolePortraitRenderer.TryGet(roleCard.RoleId, out _))
                RolePortraitRenderer.RequestRender(roleCard.Owner);

            if (!string.IsNullOrEmpty(active) && roleCard.RoleId == active)
                Show(card, NCardHighlight.red); // 正在扮演优先：红
            else if (RoleStorage.IsTemporaryRole(roleCard.Owner, roleCard.RoleId))
                Show(card, TemporaryGlowColor); // 本场战斗临时角色：淡蓝
            else
                Hide(card);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoleCardGlow] {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void Show(NCard card, Color color)
    {
        var highlight = card.CardHighlight;
        if (highlight == null) return;
        highlight.AnimShow();
        highlight.Modulate = color;
    }

    private static void Hide(NCard card)
    {
        var highlight = card.CardHighlight;
        if (highlight == null) return;
        highlight.AnimHide();
    }
}
