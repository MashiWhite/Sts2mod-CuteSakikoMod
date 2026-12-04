using System.Collections.Generic;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>角色卡按效果追加力量/敏捷/易伤等悬浮提示；RitsuLib 把 ExtraHoverTips 封了，所以补在 HoverTips 上。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.HoverTips), MethodType.Getter)]
internal static class RoleCardHoverTipPatch
{
    private static void Postfix(CardModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (__instance is not RoleCard card) return;
        var extra = BuildTips(card.RoleId);
        if (extra.Count == 0) return;
        __result = __result.Concat(extra).Distinct().ToList();
    }

    private static List<IHoverTip> BuildTips(string roleId)
    {
        var tips = new List<IHoverTip>();
        var effects = RoleCatalog.Get(roleId)?.EffectData;
        if (effects == null) return tips;

        if (effects.Block > 0) tips.Add(HoverTipFactory.Static(StaticHoverTip.Block));
        if (effects.Strength > 0) tips.Add(HoverTipFactory.FromPower<StrengthPower>(effects.Strength));
        if (effects.Dexterity > 0) tips.Add(HoverTipFactory.FromPower<DexterityPower>(effects.Dexterity));
        if (effects.Thorns > 0) tips.Add(HoverTipFactory.FromPower<ThornsPower>(effects.Thorns));
        if (effects.Vulnerable > 0) tips.Add(HoverTipFactory.FromPower<VulnerablePower>(effects.Vulnerable));
        if (effects.Frail > 0) tips.Add(HoverTipFactory.FromPower<FrailPower>(effects.Frail));
        if (effects.Weak > 0) tips.Add(HoverTipFactory.FromPower<WeakPower>(effects.Weak));
        if (effects.Shrink > 0) tips.Add(HoverTipFactory.FromPower<ShrinkPower>(effects.Shrink));
        return tips;
    }
}
