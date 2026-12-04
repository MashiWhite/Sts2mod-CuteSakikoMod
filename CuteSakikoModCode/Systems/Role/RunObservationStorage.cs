using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.RunData;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>本局游戏的「观察」状态：跨战斗保存；key 用怪物 Id.Entry。</summary>
public sealed class ObservedMonstersData
{
    public Dictionary<string, int> Counts { get; set; } = new();
}

public static class RunObservationStorage
{
    public static PlayerRunSavedData<ObservedMonstersData>? PlayerDataSlot { get; set; }

    public static void Observe(Player player, MonsterModel monster, int count = 1)
    {
        if (player?.RunState == null || PlayerDataSlot == null || count <= 0) return;
        var key = monster.Id.Entry;
        PlayerDataSlot.Modify(player, d =>
        {
            d.Counts ??= new Dictionary<string, int>();
            d.Counts[key] = d.Counts.GetValueOrDefault(key) + count;
        });
    }

    public static int GetCount(Player player, ModelId monsterId)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return 0;
        if (player.RunState is not RunState runState) return 0;
        var data = PlayerDataSlot.Get(runState, player.NetId);
        return data?.Counts?.GetValueOrDefault(monsterId.Entry) ?? 0;
    }

    public static bool HasObserved(Player player, ModelId monsterId) => GetCount(player, monsterId) > 0;
}
