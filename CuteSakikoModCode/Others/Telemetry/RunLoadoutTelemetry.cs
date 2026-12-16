using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CuteSakikoMod.CuteSakikoModCode.Systems.Skin.Core;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;

namespace CuteSakikoMod.CuteSakikoModCode.Others.Telemetry;

/// <summary>
///     跑局开始时记录每位玩家的皮肤 / 初始牌组 / 初始遗物，跑局结束时补进
///     run_history.localized 的 players[]，供 PostHog 统计按角色分组。
///     初始状态优先取 RunStartedEvent 当下的真实牌组 / 遗物；读档或快照缺失时
///     从本局保存的皮肤预设重建（预设就是 LocalStartingDeck / LocalStartingRelics 的来源）。
/// </summary>
public static class RunLoadoutTelemetry
{
    private static bool _initialized;

    private static readonly ConditionalWeakTable<RunState, Dictionary<ulong, JsonObject>> Snapshots =
        new();

    public static void Init()
    {
        if (_initialized) return;
        _initialized = true;
        RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(OnRunStarted);
        RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(OnRunLoaded);
    }

    private static void OnRunStarted(RunStartedEvent evt)
    {
        try
        {
            Snapshots.Remove(evt.RunState);
            Snapshots.Add(evt.RunState, BuildSnapshots(evt.RunState, useLiveDeck: true));
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[Telemetry] RunStarted loadout snapshot failed: {ex.Message}");
        }
    }

    private static void OnRunLoaded(RunLoadedEvent evt)
    {
        try
        {
            // 读档时 player.Deck / Relics 已经是跑局中状态，不能拿来当“初始”。
            // 只有没有 RunStarted 快照（例如重启后读档）才用预设重建。
            if (!Snapshots.TryGetValue(evt.RunState, out _))
                Snapshots.Add(evt.RunState, BuildSnapshots(evt.RunState, useLiveDeck: false));
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[Telemetry] RunLoaded loadout snapshot failed: {ex.Message}");
        }
    }

    /// <summary>在 CaptureLocalizedRun 的 players[] 上补字段；state 缺失时静默跳过。</summary>
    public static void AttachToRunPlayers(JsonArray players, RunState? state)
    {
        if (state == null) return;
        try
        {
            var snapshots = Snapshots.TryGetValue(state, out var existing)
                ? existing
                : BuildSnapshots(state, useLiveDeck: false);
            foreach (var playerNode in players)
            {
                if (playerNode is not JsonObject playerObj) continue;
                var netId = 0UL;
                if (playerObj["net_id"] is JsonValue netIdValue)
                    ulong.TryParse(netIdValue.ToString(), out netId);
                if (!snapshots.TryGetValue(netId, out var snapshot)) continue;
                foreach (var kv in snapshot)
                    playerObj[kv.Key] = kv.Value?.DeepClone();
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[Telemetry] Attach run loadout failed: {ex.Message}");
        }
    }

    private static Dictionary<ulong, JsonObject> BuildSnapshots(RunState state, bool useLiveDeck)
    {
        var result = new Dictionary<ulong, JsonObject>();
        foreach (var player in state.Players)
        {
            try
            {
                var snapshot = BuildPlayerSnapshot(player, useLiveDeck);
                if (snapshot != null) result[player.NetId] = snapshot;
            }
            catch (Exception ex)
            {
                Entry.Logger.Warn($"[Telemetry] Loadout snapshot skipped player: {ex.Message}");
            }
        }
        return result;
    }

    private static JsonObject? BuildPlayerSnapshot(Player player, bool useLiveDeck)
    {
        var characterType = player.Character.GetType();
        var registry = CharacterSkinRegistry.ForCharacter(characterType);
        if (registry == null || registry.AllSkins.Count == 0) return null;

        var choice = SkinDataStore.GetRunChoice(player, characterType);
        var skin = CharacterSkinRegistry.GetSkin(characterType, choice.ArtSkinIndex);
        if (skin == null) return null;

        var deckIndex = Math.Clamp(choice.DeckPresetIndex, 0, Math.Max(0, skin.DeckPresets.Count - 1));
        var relicIndex = Math.Clamp(choice.RelicPresetIndex, 0, Math.Max(0, skin.RelicPresets.Count - 1));
        var deckPreset = skin.DeckPresets.Count > 0 ? skin.DeckPresets[deckIndex] : null;
        var relicPreset = skin.RelicPresets.Count > 0 ? skin.RelicPresets[relicIndex] : null;

        var deckIds = useLiveDeck && player.Deck.Cards.Count > 0
            ? player.Deck.Cards.Select(card => card.Id.ToString()).ToList()
            : DeckIdsFromPreset(deckPreset);
        var relicIds = useLiveDeck && player.Relics.Count > 0
            ? player.Relics.Select(relic => relic.Id.ToString()).ToList()
            : RelicIdsFromPreset(relicPreset);

        var snapshot = new JsonObject
        {
            ["skin_id"] = skin.Id,
            ["skin_name"] = CuteSakikoModTelemetry.LocalizeByKey("characters", skin.DisplayNameKey),
            ["skin_index"] = (int)Math.Clamp(choice.ArtSkinIndex, 0, registry.AllSkins.Count - 1),
            ["deck_preset_id"] = deckPreset?.Id ?? "",
            ["deck_preset_name"] = deckPreset != null
                ? CuteSakikoModTelemetry.LocalizeByKey("characters", deckPreset.DisplayNameKey)
                : "",
            ["deck_preset_index"] = deckIndex,
            ["relic_preset_id"] = relicPreset?.Id ?? "",
            ["relic_preset_name"] = relicPreset != null
                ? CuteSakikoModTelemetry.LocalizeByKey("characters", relicPreset.DisplayNameKey)
                : "",
            ["relic_preset_index"] = relicIndex,
            ["starting_hp"] = relicPreset?.StartingHp ?? 0,
            ["starting_gold"] = relicPreset?.StartingGold ?? 0,
            ["starting_deck_ids"] = ToJsonArray(deckIds),
            ["starting_deck_names"] = ToJsonArray(deckIds.Select(CuteSakikoModTelemetry.LocalizeCard)),
            ["starting_relic_ids"] = ToJsonArray(relicIds),
            ["starting_relic_names"] = ToJsonArray(relicIds.Select(CuteSakikoModTelemetry.LocalizeRelic)),
            ["loadout_source"] = useLiveDeck ? "run_start" : "preset_fallback",
        };
        return snapshot;
    }

    private static List<string> DeckIdsFromPreset(DeckPreset? preset)
    {
        var ids = new List<string>();
        if (preset == null) return ids;
        foreach (var (cardType, count) in preset.Cards)
        {
            var id = ModelDb.GetId(cardType).ToString();
            for (var i = 0; i < Math.Max(count, 0); i++) ids.Add(id);
        }
        return ids;
    }

    private static List<string> RelicIdsFromPreset(RelicPreset? preset)
    {
        var ids = new List<string>();
        if (preset == null) return ids;
        foreach (var relicType in preset.RelicTypes)
            ids.Add(ModelDb.GetId(relicType).ToString());
        return ids;
    }

    private static JsonArray ToJsonArray(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values) array.Add(value);
        return array;
    }
}
