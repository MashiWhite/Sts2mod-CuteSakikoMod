using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     本场战斗的「观察」状态：每个玩家观察了哪些敌人、各多少次；战斗结束清空。
/// </summary>
public static class ObservationStorage
{
    private static readonly Dictionary<Player, Dictionary<ModelId, int>> Observed = new();

    public static void Observe(Player player, MonsterModel monster, int count = 1)
    {
        if (count <= 0) return;
        if (!Observed.TryGetValue(player, out var counts))
            Observed[player] = counts = new Dictionary<ModelId, int>();
        counts[monster.Id] = counts.GetValueOrDefault(monster.Id) + count;
    }

    public static int GetCount(Player player, ModelId monsterId) =>
        Observed.TryGetValue(player, out var counts) && counts.TryGetValue(monsterId, out var count) ? count : 0;

    public static bool HasObserved(Player player, ModelId monsterId) => GetCount(player, monsterId) > 0;

    public static void Clear() => Observed.Clear();
}
