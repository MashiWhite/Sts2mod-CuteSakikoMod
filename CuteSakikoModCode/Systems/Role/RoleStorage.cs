using System;
using System.Collections.Generic;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.RunData;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>玩家级剧本数据：整局保存的角色 id（分号分隔）。</summary>
public class PlayerRoleData
{
    public string RoleIdsData { get; set; } = "";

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

    public static bool AddRole(Player player, string roleId)
    {
        var roles = GetRoles(player).ToList();
        if (roles.Contains(roleId)) return false;
        roles.Add(roleId);
        SetRoles(player, string.Join(";", roles));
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
