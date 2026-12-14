using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Rooms;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     四季虫歌：在「？」房间内失去最大生命值时，少失去 1 点（最低到 0）。
///     统一拦 CreatureCmd.LoseMaxHp；只改 amount，不碰不同版本的第四个参数。
/// </summary>
[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.LoseMaxHp))]
internal static class FourSeasonsSongMaxHpPatch
{
    [HarmonyPrefix]
    private static void Prefix(Creature creature, ref decimal amount)
    {
        if (amount <= 0m) return;
        var player = creature.Player;
        if (player == null) return;
        if (!player.Relics.Any(relic => relic is FourSeasonsSong)) return;
        if (player.RunState.CurrentRoom?.RoomType != RoomType.Event) return;
        amount = Math.Max(0m, amount - 1m);
    }
}
