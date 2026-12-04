using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Boss;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Weak;
using CuteSakikoMod.CuteSakikoModCode.Others;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     角色扮演时的原版招式特效：按怪物名给攻击意图补上原版 hit VFX；
///     自定义投掷物（小小萤的馒头、Miyako 的丢东西）先从玩家飞向敌人，落地后再结算伤害。
/// </summary>
public static class RoleVfx
{
    private static readonly Dictionary<string, string> HitVfxByMonster = new()
    {
        // base Act 1
        ["FLYCONID"] = "vfx/vfx_attack_blunt",
        ["TOADPOLE"] = "vfx/vfx_attack_blunt",
        ["MAWLER"] = "vfx/vfx_attack_slash",
        ["SHRINKER_BEETLE"] = "vfx/vfx_attack_slash",
        ["TRACKER_RUBY_RAIDER"] = "vfx/vfx_attack_slash",
        ["FOGMOG"] = "vfx/vfx_attack_slash",
        ["FUZZY_WURM_CRAWLER"] = "vfx/vfx_attack_slash",
        ["NIBBIT"] = "vfx/vfx_attack_slash",
        ["ASSASSIN_RUBY_RAIDER"] = "vfx/vfx_attack_slash",
        ["AXE_RUBY_RAIDER"] = "vfx/vfx_attack_slash",
        ["BRUTE_RUBY_RAIDER"] = "vfx/vfx_attack_blunt",
        ["CROSSBOW_RUBY_RAIDER"] = "vfx/vfx_attack_slash",
        // 本 mod Weak
        ["ANONWANG"] = "vfx/vfx_attack_slash",
        ["ARALUO"] = "vfx/vfx_attack_slash",
        ["TIANSULUO"] = "vfx/vfx_attack_slash",
        ["TIANXIANGLUO"] = "vfx/vfx_attack_slash"
    };

    private static readonly Dictionary<string, string> CustomVfxByMonster = new()
    {
        ["XIAOYIN"] = Xiaoyin.BunVfxPath,
        ["MIYAKO"] = Miyako.ThrowVfxPath
    };

    public static string? HitVfx(string monsterName) => Lookup(HitVfxByMonster, monsterName);

    public static string? CustomVfx(string monsterName) => Lookup(CustomVfxByMonster, monsterName);

    /// <summary>单个投掷物：从玩家飞向指定敌人，落地后返回。</summary>
    public static async Task PlayProjectileAsync(Player player, string path, Creature target)
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;
        var parent = room.CombatVfxContainer;
        if (parent == null) return;

        var playerNode = room.GetCreatureNode(player.Creature);
        var targetNode = room.GetCreatureNode(target);
        if (playerNode == null || targetNode == null) return;

        var start = playerNode.VfxSpawnPosition;
        var end = targetNode.Hitbox.GlobalPosition + targetNode.Hitbox.Size / 2f;

        var vfx = VfxUtil.GenVFXNode(path);
        parent.AddChild(vfx);
        vfx.GlobalPosition = start;

        var tween = vfx.CreateTween();
        tween.TweenMethod(
            Callable.From<float>(t =>
            {
                if (GodotObject.IsInstanceValid(vfx))
                    vfx.GlobalPosition = start.Lerp(end, t);
            }),
            0.0f,
            1.0f,
            0.25f);

        await WaitTweenAsync(room, tween);
        if (GodotObject.IsInstanceValid(vfx))
            vfx.QueueFree();
    }

    /// <summary>
    ///     自定义投掷物：从玩家位置飞向每个存活敌人，等全部落地后返回，
    ///     由调用方在返回后再结算伤害，保证特效和伤害不脱节。
    /// </summary>
    public static async Task PlayProjectilesAsync(Player player, string path, ICombatState combatState)
    {
        var room = NCombatRoom.Instance;
        if (room == null) return;
        var parent = room.CombatVfxContainer;
        if (parent == null) return;

        var playerNode = room.GetCreatureNode(player.Creature);
        if (playerNode == null) return;
        var start = playerNode.VfxSpawnPosition;

        var waits = new List<Task>();
        var spawned = new List<Node2D>();
        foreach (var enemy in combatState.Enemies)
        {
            if (enemy.IsDead) continue;
            var enemyNode = room.GetCreatureNode(enemy);
            if (enemyNode == null) continue;
            var end = enemyNode.Hitbox.GlobalPosition + enemyNode.Hitbox.Size / 2f;

            var vfx = VfxUtil.GenVFXNode(path);
            parent.AddChild(vfx);
            spawned.Add(vfx);
            vfx.GlobalPosition = start;

            var tween = vfx.CreateTween();
            tween.TweenMethod(
                Callable.From<float>(t =>
                {
                    if (GodotObject.IsInstanceValid(vfx))
                        vfx.GlobalPosition = start.Lerp(end, t);
                }),
                0.0f,
                1.0f,
                0.35f);
            waits.Add(WaitTweenAsync(room, tween));
        }

        if (waits.Count > 0)
            await Task.WhenAll(waits);

        foreach (var node in spawned)
            if (GodotObject.IsInstanceValid(node))
                node.QueueFree();
    }

    private static async Task WaitTweenAsync(Node node, Tween tween)
    {
        await node.ToSignal(tween, Tween.SignalName.Finished);
    }

    private static string? Lookup(Dictionary<string, string> map, string monsterName)
    {
        var normalized = Normalize(monsterName);
        if (map.TryGetValue(normalized, out var exact)) return exact;

        // 观测到的 mod 怪物 ID 可能带前缀（如 CUTE_SAKIKO_MOD_MONSTER_XIAOYIN），按后缀匹配。
        foreach (var (key, value) in map)
        {
            if (normalized.EndsWith("_" + key, System.StringComparison.Ordinal)
                || normalized.EndsWith(key, System.StringComparison.Ordinal))
                return value;
        }

        return null;
    }

    private static string Normalize(string monsterName) =>
        monsterName.Replace(' ', '_').ToUpperInvariant();
}
