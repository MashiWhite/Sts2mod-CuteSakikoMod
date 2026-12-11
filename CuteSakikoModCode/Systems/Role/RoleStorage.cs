using System;
using System.Collections.Generic;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.RunData;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>玩家级剧本数据：整局保存的角色 id（分号分隔）。</summary>
public class PlayerRoleData
{
    public string RoleIdsData { get; set; } = "";

    /// <summary>其中被升级过的 Token 角色（分号分隔）；剧本堆重建时按此恢复升级状态。</summary>
    public string UpgradedRoleIdsData { get; set; } = "";

    // 当前扮演角色与已施加的临时 Buff：跨读档保留，避免重载后扣不回去。
    public string ActingRoleId { get; set; } = "";
    public int TempStrength { get; set; }
    public int TempDexterity { get; set; }
    public int TempThorns { get; set; }
    public string DebuffsData { get; set; } = "";
    public string BuffsData { get; set; } = "";
}

/// <summary>
///     剧本角色存储：所有玩家共用；Mortis 由角色初始化给 5 条，其他玩家通过事件拿到 Mortis 
///     角色相关卡时走保底给 1 条。
/// </summary>
public static class RoleStorage
{
    private static readonly Dictionary<Player, List<string>> Temporary = new();

    // 「我不想看到你的脸」本场暂时移除的角色：只活在当前战斗的内存里。
    // 战斗房间本身不参与存档（读档会从战斗开始重来），游戏也只在进房间/战斗结束时写盘，
    // 所以不需要写进 PlayerRoleData；战斗开始/结束时清掉并把角色牌放回剧本堆。
    private static readonly Dictionary<Player, HashSet<string>> RemovedForCombat = new();
    public static PlayerRunSavedData<PlayerRoleData>? PlayerDataSlot { get; set; }

    public static IReadOnlyList<string> GetRoles(Player? player)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return Array.Empty<string>();
        var runState = player.RunState as RunState;
        if (runState == null) return Array.Empty<string>();
        var permanent = Parse(PlayerDataSlot.Get(runState, player.NetId)?.RoleIdsData);
        if (!Temporary.TryGetValue(player, out var temporary) || temporary.Count == 0) return permanent;
        return permanent.Concat(temporary).Distinct().ToList();
    }

    public static void SetRoles(Player? player, string data)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return;
        PlayerDataSlot.Modify(player, d => d.RoleIdsData = data);
    }

    /// <summary>已升级的 Token 角色 id。</summary>
    public static IReadOnlyList<string> GetUpgradedRoles(Player? player)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return Array.Empty<string>();
        var runState = player.RunState as RunState;
        if (runState == null) return Array.Empty<string>();
        return Parse(PlayerDataSlot.Get(runState, player.NetId)?.UpgradedRoleIdsData);
    }

    public static bool IsRoleUpgraded(Player? player, string roleId) =>
        !string.IsNullOrEmpty(roleId) && GetUpgradedRoles(player).Contains(roleId);

    public static void MarkRoleUpgraded(Player? player, string roleId)
    {
        if (player?.RunState == null || PlayerDataSlot == null || string.IsNullOrEmpty(roleId)) return;
        var upgraded = GetUpgradedRoles(player).ToHashSet();
        if (!upgraded.Add(roleId)) return;
        PlayerDataSlot.Modify(player, d => d.UpgradedRoleIdsData = string.Join(";", upgraded));
    }

    public readonly record struct ActingState(string RoleId, int Strength, int Dexterity, int Thorns);

    public static ActingState GetActing(Player? player)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return new ActingState("", 0, 0, 0);
        var runState = player.RunState as RunState;
        if (runState == null) return new ActingState("", 0, 0, 0);
        var data = PlayerDataSlot.Get(runState, player.NetId);
        return data == null
            ? new ActingState("", 0, 0, 0)
            : new ActingState(data.ActingRoleId, data.TempStrength, data.TempDexterity, data.TempThorns);
    }

    public static string GetBuffs(Player? player)
    {
        var runState = player?.RunState as RunState;
        if (runState == null || PlayerDataSlot == null) return "";
        return PlayerDataSlot.Get(runState, player!.NetId)?.BuffsData ?? "";
    }

    public static void SetBuffs(Player? player, string data)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return;
        PlayerDataSlot.Modify(player, d => d.BuffsData = data);
    }
    public static string GetDebuffs(Player? player)
    {
        var runState = player?.RunState as RunState;
        if (runState == null || PlayerDataSlot == null) return "";
        return PlayerDataSlot.Get(runState, player!.NetId)?.DebuffsData ?? "";
    }

    public static void SetDebuffs(Player? player, string data)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return;
        PlayerDataSlot.Modify(player, d => d.DebuffsData = data);
    }
    public static void SetActing(Player? player, string roleId, int strength, int dexterity, int thorns)
    {
        if (player?.RunState == null || PlayerDataSlot == null) return;
        PlayerDataSlot.Modify(player, d =>
        {
            d.ActingRoleId = roleId;
            d.TempStrength = strength;
            d.TempDexterity = dexterity;
            d.TempThorns = thorns;
        });
    }
    /// <summary>本场战斗临时观察到的角色：只进内存，战斗结束移除。</summary>
    public static bool AddTemporaryRole(Player player, string roleId)
    {
        if (GetRoles(player).Contains(roleId)) return false;
        if (!Temporary.TryGetValue(player, out var list))
        {
            list = new List<string>();
            Temporary[player] = list;
        }
        list.Add(roleId);
        return true;
    }

    public static bool IsTemporaryRole(Player? player, string roleId) =>
        player != null && Temporary.TryGetValue(player, out var list) && list.Contains(roleId);
    public static IReadOnlyList<string> TakeTemporaryRoles(Player player)
    {
        if (!Temporary.TryGetValue(player, out var list)) return Array.Empty<string>();
        Temporary.Remove(player);
        return list;
    }

    public static void ClearTemporary() => Temporary.Clear();
    public static bool HasRoles(Player? player) => GetRoles(player).Count > 0;

    /// <summary>本场战斗是否已把该角色从剧本堆暂时移除（不再自动扮演、重建时也不补）。</summary>
    public static bool IsRemovedForCombat(Player? player, string roleId)
    {
        if (player == null || string.IsNullOrEmpty(roleId)) return false;
        return RemovedForCombat.TryGetValue(player, out var removed) && removed.Contains(roleId);
    }

    /// <summary>本场战斗暂时移除一个角色；战斗开始/结束时由 <see cref="TakeRemovedForCombat" /> 清空并放回剧本堆。</summary>
    public static void AddRemovedForCombat(Player? player, string roleId)
    {
        if (player == null || string.IsNullOrEmpty(roleId)) return;
        if (!RemovedForCombat.TryGetValue(player, out var removed))
        {
            removed = new HashSet<string>();
            RemovedForCombat[player] = removed;
        }
        removed.Add(roleId);
    }

    /// <summary>取出本场战斗暂时移除的角色并清空记录（战斗开始/结束时调用）。</summary>
    public static IReadOnlyList<string> TakeRemovedForCombat(Player? player)
    {
        if (player == null) return Array.Empty<string>();
        if (!RemovedForCombat.TryGetValue(player, out var removed)) return Array.Empty<string>();
        RemovedForCombat.Remove(player);
        return removed.ToList();
    }

    public static void ClearRemovedForCombat() => RemovedForCombat.Clear();

    public static bool AddRole(Player player, string roleId)
    {
        var roles = GetRoles(player).ToList();
        if (roles.Contains(roleId)) return false;
        roles.Add(roleId);
        SetRoles(player, string.Join(";", roles));
        return true;
    }

    /// <summary>
    ///     显式授予专用角色（RoleKind.Token）：只接受 Token，随机池永远抽不到。
    ///     遗物 / 能力 / 卡牌要指定某个专用角色进剧本堆时走这里。
    /// </summary>
    public static bool GrantTokenRole(Player player, string roleId, bool upgraded = false)
    {
        if (player == null) return false;
        var role = RoleCatalog.Get(roleId);
        if (role == null || role.Kind != RoleKind.Token) return false;

        var added = AddRole(player, roleId);
        if (!added)
        {
            // 已有该角色：升级请求只把现有角色卡升级，不重复给角色。
            if (!upgraded) return false;
            MarkRoleUpgraded(player, roleId);
            ScriptCardPile.AddRoleCard(player, roleId, true);
            return true;
        }

        if (upgraded) MarkRoleUpgraded(player, roleId);
        ScriptCardPile.AddRoleCard(player, roleId, upgraded);
        RoleActivation.OnRoleGranted(player);
        return true;
    }

    public static IReadOnlyList<string> EnsureRoles(Player player, int count)
    {
        var roles = GetRoles(player);
        if (roles.Count == 0 && count > 0)
        {
            roles = RoleCatalog.RollStarting(count).Select(r => r.RoleId).ToList();
            SetRoles(player, string.Join(";", roles));
        }
        return roles;
    }

    /// <summary>保底：没有剧本的玩家拿到 Mortis 角色相关卡时，随机补 1 条角色。</summary>
    public static void GrantPity(Player? player)
    {
        if (player == null || PlayerDataSlot == null) return;
        // Mortis 由角色初始化给 5 条，不走保底；其他角色拿到相关卡才补。
        if (MutsumiArchetypeChoice.IsMortis(player)) return;
        if (HasRoles(player)) return;
        var role = RoleCatalog.RollStarting(1).FirstOrDefault();
        if (role == null) return;
        SetRoles(player, role.RoleId);
        RoleActivation.OnRoleGranted(player);
    }

    private static IReadOnlyList<string> Parse(string? data) =>
        string.IsNullOrEmpty(data)
            ? Array.Empty<string>()
            : data.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
}
