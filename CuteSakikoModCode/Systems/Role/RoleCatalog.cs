using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>角色的一步效果：伤害/格挡/自 Buff/敌方 Debuff/回复/召唤。顺序按字段固定执行。</summary>
/// <summary>强化类效果的施加对象：只自己 / 只其他盟友 / 自己和所有盟友。</summary>
public enum BuffTargetKind
{
    Self,
    AlliesOnly,
    SelfAndAllies
}

/// <summary>
///     角色来源：Monster = 怪物意图角色，可进入随机池；
///     Token = 专用角色，只能由遗物 / 能力 / 卡牌按 roleId 显式加入剧本堆，随机池不会抽到。
/// </summary>
public enum RoleKind
{
    Monster,
    Token
}

public sealed record RoleEffects(
    int Damage = 0,
    int Hits = 1,
    int Block = 0,
    int Strength = 0,
    int Dexterity = 0,
    int Thorns = 0,
    int Vulnerable = 0,
    int Frail = 0,
    int Weak = 0,
    int Shrink = 0,
    int HealAmount = 0,
    bool HealPercent = false,
    bool TemporaryBuffs = false,
    BuffTargetKind BuffTarget = BuffTargetKind.SelfAndAllies,
    int PlantRandom = 0,
    bool PlantUpgraded = false,
    bool RetainHand = false,
    bool UpgradeHandOnUpgrade = false,
    int DrawCards = 0,
    int DrawCardsUpgraded = 0,
    int GainEnergy = 0,
    int HardToKill = 0,
    int HardToKillUpgraded = 0,
    // 莫提斯（专属角色）：暂时移除自身所有能力（升级版只移除负面效果），扮演结束时返还。
    bool SuppressOwnPowers = false);

/// <summary>角色条目：怪物 + 意图 + 效果文案 + 可执行效果。卡面 owner 用怪物图；召唤意图用 both。</summary>
public sealed record RoleDef(
    string RoleId,
    string MonsterName,
    string MoveName,
    string EffectText,
    string? SecondMonsterName = null,
    bool IsSummon = false,
    RoleEffects? Effects = null,
    string? MoveId = null,
    RoleKind Kind = RoleKind.Monster,
    string? TitleOverride = null,
    string? EffectTextUpgraded = null)
{
    /// <summary>标题用游戏内本地化：怪物名取 monsters.&lt;ID&gt;.name，意图名取 moves.&lt;ID&gt;.title；取不到才回退。</summary>
    public string Title => TitleOverride ?? $"『{RoleCatalog.LocalizedMonsterName(MonsterName)}』的{RoleCatalog.LocalizedMoveName(MonsterName, MoveId, MoveName)}";
    public RoleEffects EffectData => Effects ?? new RoleEffects();

    /// <summary>卡面文件名：同一怪物的不同意图共用一张 owner 图。</summary>
    public string PortraitKey => MonsterName.ToLowerInvariant().Replace(" ", "_");
}

/// <summary>
///     42 条怪物角色（base Act 1 28 + mod Weak 5 14）+ 5 条专属 Token 角色。
///     一层只是初始填充；全怪物/其他 Act/其他 mod 后续再加。
/// </summary>
public static class RoleCatalog
{
    public static readonly IReadOnlyList<RoleDef> All =
    [
        // ---- 专属 Token 角色：只能由 GrantTokenRole 显式加入 ----
        new("MUTSUMI_TOKEN", "MUTSUMI", "小睦", "随机种植1张植物牌。",
            Effects: new(PlantRandom: 1),
            Kind: RoleKind.Token,
            TitleOverride: "『小睦』",
            EffectTextUpgraded: "随机种植1张升级版植物牌。"),
        new("ELEGANT_CHILD", "ELEGANT_CHILD", "优雅的孩子", "本回合保留你的手牌。扮演结束时失去。",
            Effects: new(RetainHand: true, UpgradeHandOnUpgrade: true),
            Kind: RoleKind.Token,
            TitleOverride: "『优雅的孩子』",
            EffectTextUpgraded: "本回合保留你的手牌，并升级手牌中的牌。扮演结束时失去。"),
        new("DINING_ETIQUETTE", "DINING_ETIQUETTE", "餐桌的礼仪", "抽1张牌，获得1点能量。",
            Effects: new(DrawCards: 1, DrawCardsUpgraded: 2, GainEnergy: 1),
            Kind: RoleKind.Token,
            TitleOverride: "『餐桌的礼仪』",
            EffectTextUpgraded: "抽2张牌，获得1点能量。"),
        new("BUG_CATCHER", "BUG_CATCHER", "喜欢抓小虫子", "获得10层难以灭杀。扮演结束时失去。",
            Effects: new(HardToKill: 10, HardToKillUpgraded: 7),
            Kind: RoleKind.Token,
            TitleOverride: "『喜欢抓小虫子』",
            EffectTextUpgraded: "获得7层难以灭杀。扮演结束时失去。"),
        new("MORTIS_TOKEN", "MORTIS", "莫提斯", "暂时移除自身所有能力。",
            Effects: new(SuppressOwnPowers: true),
            Kind: RoleKind.Token,
            TitleOverride: "『莫提斯』",
            EffectTextUpgraded: "暂时移除自身所有负面效果。"),

        // ---- base Act 1：特殊 7 ----
        new("FLYCONID_VULNERABLE_SPORES", "FLYCONID", "Vulnerable Spores", "给予所有敌人 2 层易伤。扮演结束时失去。",
            Effects: new(Vulnerable: 2)),
        new("FLYCONID_FRAIL_SPORES", "FLYCONID", "Frail Spores", "造成 8 点伤害，并给予所有敌人 2 层脆弱。扮演结束时失去。",
            Effects: new(Damage: 8, Frail: 2)),
        new("TOADPOLE_SPIKEN", "TOADPOLE", "Spiken", "获得 2 层荆棘。扮演结束时失去。",
            Effects: new(Thorns: 2, TemporaryBuffs: true)),
        new("MAWLER_ROAR", "MAWLER", "Roar", "给予所有敌人 3 层易伤。扮演结束时失去。",
            Effects: new(Vulnerable: 3)),
        new("SHRINKER_SHRINKER", "SHRINKER BEETLE", "Shrinker", "给予所有敌人 1 层缩小。扮演结束时失去。",
            Effects: new(Shrink: 1)),
        new("TRACKER_TRACK", "TRACKER RUBY RAIDER", "Track", "给予所有敌人 2 层脆弱。扮演结束时失去。",
            Effects: new(Frail: 2)),
        new("FOGMOG_ILLUSION", "FOGMOG", "Illusion", "召唤莫提斯玩偶，复制目标的意图和能力。",
            "EYE WITH TEETH", true),

        // ---- base Act 1：基础 21 ----
        new("FLYCONID_SMASH", "FLYCONID", "Smash", "造成 11 点伤害。", Effects: new(Damage: 11)),
        new("TOADPOLE_WHIRL", "TOADPOLE", "Whirl", "造成 7 点伤害。", Effects: new(Damage: 7)),
        new("MAWLER_RIP_AND_TEAR", "MAWLER", "Rip and Tear", "造成 14 点伤害。", Effects: new(Damage: 14)),
        new("MAWLER_CLAW", "MAWLER", "Claw", "造成 4 点伤害 2 次。", Effects: new(Damage: 4, Hits: 2)),
        new("SHRINKER_CHOMP", "SHRINKER BEETLE", "Chomp", "造成 7 点伤害。", Effects: new(Damage: 7)),
        new("SHRINKER_STOMP", "SHRINKER BEETLE", "Stomp", "造成 13 点伤害。", Effects: new(Damage: 13)),
        new("FOGMOG_SWIPE", "FOGMOG", "Swipe", "造成 8 点伤害，并获得 1 点力量。扮演结束时失去。",
            Effects: new(Damage: 8, Strength: 1, TemporaryBuffs: true)),
        new("FOGMOG_HEADBUTT", "FOGMOG", "Headbutt", "造成 14 点伤害。", Effects: new(Damage: 14)),
        new("FUZZY_ACID_GOOP", "FUZZY WURM CRAWLER", "Acid Goop", "造成 4 点伤害。", Effects: new(Damage: 4)),
        new("FUZZY_INHALE", "FUZZY WURM CRAWLER", "Inhale", "获得 7 点力量。扮演结束时失去。",
            Effects: new(Strength: 7, TemporaryBuffs: true)),
        new("NIBBIT_BUTT", "NIBBIT", "Butt", "造成 12 点伤害。", Effects: new(Damage: 12)),
        new("NIBBIT_SLICE", "NIBBIT", "Slice", "造成 6 点伤害，并获得 5 点格挡。",
            Effects: new(Damage: 6, Block: 5)),
        new("NIBBIT_HISS", "NIBBIT", "Hiss", "获得 2 点力量。扮演结束时失去。",
            Effects: new(Strength: 2, TemporaryBuffs: true)),
        new("ASSASSIN_KILLSHOT", "ASSASSIN RUBY RAIDER", "Killshot", "造成 10 点伤害。", Effects: new(Damage: 10)),
        new("AXE_SWING", "AXE RUBY RAIDER", "Swing", "造成 5 点伤害，并获得 5 点格挡。",
            Effects: new(Damage: 5, Block: 5)),
        new("AXE_BIG_SWING", "AXE RUBY RAIDER", "Big Swing", "造成 12 点伤害。", Effects: new(Damage: 12)),
        new("BRUTE_BEAT", "BRUTE RUBY RAIDER", "Beat", "造成 7 点伤害。", Effects: new(Damage: 7)),
        new("BRUTE_ROAR", "BRUTE RUBY RAIDER", "Roar", "获得 3 点力量。扮演结束时失去。",
            Effects: new(Strength: 3, TemporaryBuffs: true)),
        new("CROSSBOW_FIRE", "CROSSBOW RUBY RAIDER", "Fire", "造成 14 点伤害。", Effects: new(Damage: 14)),
        new("CROSSBOW_RELOAD", "CROSSBOW RUBY RAIDER", "Reload", "获得 3 点格挡。", Effects: new(Block: 3)),
        new("TRACKER_HOUNDS", "TRACKER RUBY RAIDER", "Hounds", "造成 1 点伤害 8 次。", Effects: new(Damage: 1, Hits: 8)),

        // ---- 本 mod Weak 5（一层初始填充） 14 ----
        new("ANONWANG_ATTACK", "ANONWANG", "Attack", "造成 5 点伤害。", Effects: new(Damage: 5)),
        new("ANONWANG_DEFEND", "ANONWANG", "Defend", "获得 6 点格挡。", Effects: new(Block: 6)),
        new("ANONWANG_BUFF", "ANONWANG", "Buff", "获得 1 点力量与 1 点敏捷。扮演结束时失去。",
            Effects: new(Strength: 1, Dexterity: 1, TemporaryBuffs: true)),
        new("ARALUO_HEAVY_ATTACK", "ARALUO", "Heavy Attack", "造成 12 点伤害。", Effects: new(Damage: 12)),
        new("ARALUO_POWER_UP", "ARALUO", "Power Up", "获得 2 点力量。扮演结束时失去。",
            Effects: new(Strength: 2, TemporaryBuffs: true)),
        new("ARALUO_LIGHT_ATTACK", "ARALUO", "Light Attack", "造成 1 点伤害 2 次。", Effects: new(Damage: 1, Hits: 2)),
        new("TIANSULUO_OH_YEAH", "TIANSULUO", "Oh Yeah", "造成 4 点伤害，并获得 3 点格挡。",
            Effects: new(Damage: 4, Block: 3)),
        new("TIANSULUO_ACTING_CUTE", "TIANSULUO", "Acting Cute", "获得 3 点格挡，并给予所有敌人 1 层虚弱。扮演结束时失去。",
            Effects: new(Block: 3, Weak: 1)),
        new("TIANSULUO_HAPPY", "TIANSULUO", "Happy", "获得 2 点力量与 2 点格挡。扮演结束时失去。",
            Effects: new(Strength: 2, Block: 2, TemporaryBuffs: true)),
        new("TIANXIANGLUO_DESUWA", "TIANXIANGLUO", "Desuwa", "造成 5 点伤害，并获得 2 点格挡。",
            Effects: new(Damage: 5, Block: 2)),
        new("TIANXIANGLUO_ACTING_CUTE", "TIANXIANGLUO", "Acting Cute", "获得 2 点格挡，并给予所有敌人 1 层虚弱。扮演结束时失去。",
            Effects: new(Block: 2, Weak: 1)),
        new("TIANXIANGLUO_HAPPY", "TIANXIANGLUO", "Happy", "获得 1 点力量与 1 点格挡。扮演结束时失去。",
            Effects: new(Strength: 1, Block: 1, TemporaryBuffs: true)),
        new("XIAOYIN_THROW_BUN", "XIAOYIN", "Throw Bun", "造成 5 点伤害 2 次。", Effects: new(Damage: 5, Hits: 2)),
        new("XIAOYIN_EAT_BUN", "XIAOYIN", "Eat Bun", "获得 2 点力量，回复 10% 已损失生命。扮演结束时失去。",
            Effects: new(Strength: 2, HealPercent: true, TemporaryBuffs: true))
    ];

    private static readonly Dictionary<string, RoleDef> ById =
        All.ToDictionary(r => r.RoleId, StringComparer.Ordinal);

    private static readonly Dictionary<string, RoleDef> ObservedRoles = new();

    public static void RegisterObserved(RoleDef role) => ObservedRoles[role.RoleId] = role;

    public static RoleDef? Get(string roleId) =>
        !string.IsNullOrEmpty(roleId) &&
        (ById.TryGetValue(roleId, out var role) || ObservedRoles.TryGetValue(roleId, out role))
            ? role
            : null;

    /// <summary>怪物意图角色：可进入随机池。</summary>
    public static IEnumerable<RoleDef> MonsterRoles => All.Where(r => r.Kind == RoleKind.Monster);

    /// <summary>专用角色：只能由遗物 / 能力 / 卡牌按 roleId 显式加入剧本堆。</summary>
    public static IEnumerable<RoleDef> TokenRoles => All.Where(r => r.Kind == RoleKind.Token);

    /// <summary>随机选角池：只含 Monster，Token 永远不进随机。</summary>
    public static IEnumerable<RoleDef> RandomPool => MonsterRoles;

    public static bool IsRandomEligible(string roleId) => Get(roleId)?.Kind == RoleKind.Monster;

    public static bool IsTokenRole(string roleId) => Get(roleId)?.Kind == RoleKind.Token;

    /// <summary>按角色里存的怪物名找模型：先精确匹配 Id.Entry，再按归一化后缀匹配（mod 怪物 ID 带前缀）。</summary>
    public static MonsterModel? FindMonster(string monsterName)
    {
        if (string.IsNullOrEmpty(monsterName)) return null;
        var exact = monsterName.Replace(' ', '_').ToUpperInvariant();
        try
        {
            // 0.107~0.114 都有 ModelDb.Monsters；0.114 才有的 ModelDb.All 不能用。
            var monsters = ModelDb.Monsters.ToList();
            var found = monsters.FirstOrDefault(m =>
                string.Equals(m.Id.Entry, exact, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;

            var normalized = NormalizeMoveKey(monsterName);
            return monsters.FirstOrDefault(m =>
                NormalizeMoveKey(m.Id.Entry).EndsWith(normalized, StringComparison.Ordinal));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>怪物名走 monsters.&lt;ID&gt;.name；取不到回退成可读的 ID。</summary>
    public static string LocalizedMonsterName(string monsterName)
    {
        if (string.IsNullOrEmpty(monsterName)) return "";
        var monster = FindMonster(monsterName);
        if (monster != null)
        {
            try
            {
                var title = monster.Title?.GetFormattedText();
                if (!string.IsNullOrWhiteSpace(title)) return title;
            }
            catch
            {
                // 本地化还没加载时回退。
            }

            var byKey = Localized("monsters", monster.Id.Entry + ".name");
            if (!string.IsNullOrWhiteSpace(byKey)) return byKey;
        }

        return MoveDisplayName(monsterName);
    }

    /// <summary>意图名走 monsters.&lt;ID&gt;.moves.&lt;MoveId&gt;.title；动/静态 id 都对不上时回退 MoveName。</summary>
    public static string LocalizedMoveName(string monsterName, string? moveId, string fallback)
    {
        var monster = FindMonster(monsterName);
        if (monster == null) return fallback;

        foreach (var candidate in MoveKeyCandidates(moveId, fallback))
        {
            var text = Localized("monsters", monster.Id.Entry + ".moves." + candidate + ".title");
            if (!string.IsNullOrWhiteSpace(text)) return text;
        }

        return fallback;
    }

    private static IEnumerable<string> MoveKeyCandidates(string? moveId, string fallback)
    {
        if (!string.IsNullOrEmpty(moveId)) yield return moveId;

        var slug = fallback.Replace(' ', '_').ToUpperInvariant();
        if (!string.Equals(slug, moveId, StringComparison.Ordinal)) yield return slug;

        if (slug.EndsWith("_MOVE", StringComparison.Ordinal))
            yield return slug[..^5];
        else
            yield return slug + "_MOVE";
    }

    private static string? Localized(string table, string key)
    {
        try
        {
            return LocString.GetIfExists(table, key)?.GetFormattedText();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>把 move id（"RIP_AND_TEAR_MOVE"）转成标题用的名字（"RIP AND TEAR"）。</summary>
    public static string MoveDisplayName(string moveId)
    {
        if (string.IsNullOrEmpty(moveId)) return "";
        var name = moveId.EndsWith("_MOVE", StringComparison.OrdinalIgnoreCase)
            ? moveId[..^5]
            : moveId;
        return name.Replace('_', ' ');
    }

    /// <summary>把怪物类名（"EyeWithTeeth"）转成卡面/文案用的名字（"EYE WITH TEETH"）。</summary>
    public static string MonsterDisplayName(string typeName)
    {
        if (string.IsNullOrEmpty(typeName)) return "";
        var sb = new System.Text.StringBuilder(typeName.Length + 8);
        for (var i = 0; i < typeName.Length; i++)
        {
            var c = typeName[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(typeName[i - 1])) sb.Append(' ');
            sb.Append(char.ToUpperInvariant(c));
        }

        return sb.ToString();
    }

    /// <summary>L3 比对用：去掉 _MOVE 后缀与分隔符、统一大写；"Butt" 与 "BUTT_MOVE" 视为同一条。</summary>
    public static string NormalizeMoveKey(string moveId)
    {
        if (string.IsNullOrEmpty(moveId)) return "";
        var name = moveId.EndsWith("_MOVE", StringComparison.OrdinalIgnoreCase)
            ? moveId[..^5]
            : moveId;
        return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    }

    /// <summary>开局随机 5 条；同怪不同意图允许；条目唯一。只从 Monster 池抽。</summary>
    public static IReadOnlyList<RoleDef> RollStarting(int count = 5, Random? rng = null)
    {
        rng ??= Random.Shared;
        return RandomPool.OrderBy(_ => rng.Next()).Take(count).ToList();
    }
}
