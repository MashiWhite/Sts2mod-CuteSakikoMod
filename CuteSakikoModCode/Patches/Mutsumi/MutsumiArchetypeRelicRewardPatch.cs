using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Patches.Mutsumi;

/// <summary>
///     睦的流派遗物过滤：和卡池一样，不换遗物池对象，只在奖励抽取时给
///     <see cref="RelicFactory.PullNextRelicFromFront(Player, RelicRarity, Func{RelicModel, bool})" />
///     的 filter 叠一层「通用遗物 + 当前流派遗物」。
///     覆盖战斗奖励、精英/Boss 奖励、商店与事件奖励（最终都走 RelicFactory）。
/// </summary>
[HarmonyPatch(typeof(RelicFactory), nameof(RelicFactory.PullNextRelicFromFront),
    [typeof(Player), typeof(RelicRarity), typeof(Func<RelicModel, bool>)])]
public static class MutsumiArchetypeRelicRewardPatch
{
    private static void Prefix(Player player, ref Func<RelicModel, bool> filter)
    {
        if (player?.Character is not CuteMutsumi) return;

        var choice = MutsumiArchetypeChoice.Get(player);
        var previous = filter;
        filter = relic => (previous?.Invoke(relic) ?? true) && IsAllowed(relic, choice);
    }

    private static bool IsAllowed(RelicModel relic, MutsumiArchetype choice)
    {
        return relic is not IMutsumiArchetypeRelic tagged || tagged.Archetype == choice;
    }
}
