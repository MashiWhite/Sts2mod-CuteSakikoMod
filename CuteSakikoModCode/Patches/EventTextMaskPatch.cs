using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     给本 mod 的事件加一层横向黑幕遮罩。
///     用 ColorRect + 内联 shader 画黑幕（不用 GradientTexture2D：运行时生成的
///     渐变纹理在本作里会变白）。左透明、右黑，保证文字区始终有足够对比度。
/// </summary>
[HarmonyPatch(typeof(NEventLayout), nameof(NEventLayout.SetEvent))]
internal static class EventTextMaskPatch
{
    private static void Postfix(NEventLayout __instance, EventModel eventModel)
    {
        // 先古之民“丰川祥子？”也以 CUTE_SAKIKO_MOD_EVENT_ 开头，会被下面按前缀加的普通事件文字黑幕误伤。
        // 2026-12-16 按用户要求只回滚先古界面（保留普通事件的遮罩）。
        if (eventModel is AncientEventModel)
            return;
        if (eventModel == null ||
            !eventModel.Id.Entry.StartsWith("CUTE_SAKIKO_MOD_EVENT_", StringComparison.Ordinal))
            return;
        if (__instance.GetNodeOrNull<Control>("CuteEventTextMask") != null)
            return;

        var shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                uniform float dark_start = 0.30;
                uniform float dark_end = 0.44;
                uniform float dark_alpha = 0.82;
                void fragment() {
                    float t = smoothstep(dark_start, dark_end, SCREEN_UV.x);
                    COLOR = vec4(0.0, 0.0, 0.0, t * dark_alpha);
                }
                """
        };
        var material = new ShaderMaterial { Shader = shader };
        var overlay = new ColorRect
        {
            Name = "CuteEventTextMask",
            Color = Colors.White,
            Material = material,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        __instance.AddChild(overlay);
        // ♥ 不能只按 NEventLayout 的矩形铺：事件布局的本体上下各缩了 39px，
        // 而 Portrait 会画到面板外，底部会漏出一条没有遮罩的亮边。
        // 直接把遮罩铺满整个视口（坐标从父节点换算，避免受 NEventLayout 偏移影响）。
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        overlay.Position = -__instance.GetGlobalRect().Position;
        overlay.Size = __instance.GetViewportRect().Size;

        var portrait = __instance.GetNodeOrNull<Control>("%Portrait");
        var index = portrait?.GetIndex() ?? 0;
        __instance.MoveChild(overlay, Math.Min(index + 1, __instance.GetChildCount() - 1));
    }
}
