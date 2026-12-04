using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     保底触发：任何玩家把 Mortis 角色相关卡（带 Mortis 流派的卡）加入牌组时，
///     如果还没有剧本角色，就随机补 1 条到剧本堆。
/// </summary>
[HarmonyPatch(typeof(CardPile), nameof(CardPile.AddInternal))]
public static class RolePityPatch
{
    public static void Postfix(CardPile __instance, CardModel card)
    {
        if (__instance == null || card == null) return;
        if (__instance.Type != PileType.Deck) return;
        if (card is not IMutsumiArchetypeCard { Archetype: MutsumiArchetype.Mortis }) return;
        RoleStorage.GrantPity(card.Owner);
    }
}
