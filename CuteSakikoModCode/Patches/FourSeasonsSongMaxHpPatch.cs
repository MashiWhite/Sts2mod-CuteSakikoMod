using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     四季虫歌：失去最大生命值时，少失去 1 点（最低到 0）——所有来源生效，不限房间
///     （2026-12-15 用户裁定改实现：黑猫的注视开战扣最大生命也按这个口径减 1，不再只认？房间）。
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
        amount = Math.Max(0m, amount - 1m);
    }
}
