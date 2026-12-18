using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Skin.Core;

public static class SkinResolver
{
    private static readonly Dictionary<Type, CharacterSkinChoice> _localCache = [];
    private static readonly Dictionary<ulong, Dictionary<Type, CharacterSkinChoice>> _remoteCache = [];

    public static ulong LocalNetId { get; private set; }

    public static void SetLocalNetId(ulong netId)
    {
        LocalNetId = netId;
    }

    public static CharacterSkinChoice GetLocalChoice(Type characterType)
    {
        return _localCache.TryGetValue(characterType, out var c) ? c : new CharacterSkinChoice();
    }

    /// <summary>取任意玩家（本机或远端缓存）的完整皮肤/预设选择。</summary>
    public static CharacterSkinChoice GetChoiceForPlayer(ulong netId, Type characterType)
    {
        if (netId == LocalNetId)
            return GetLocalChoice(characterType);

        if (_remoteCache.TryGetValue(netId, out var perChar)
            && perChar.TryGetValue(characterType, out var choice))
            return choice.Clone();

        return new CharacterSkinChoice();
    }

    public static CharacterSkinDefinition? GetLocalSkin(Type characterType)
    {
        return CharacterSkinRegistry.GetSkin(characterType, GetLocalChoice(characterType).ArtSkinIndex);
    }

    public static void SetLocalChoice(Type characterType, CharacterSkinChoice choice)
    {
        _localCache[characterType] = choice;
    }

    public static void ModifyLocalChoice(Type characterType, Action<CharacterSkinChoice> mutator)
    {
        if (!_localCache.TryGetValue(characterType, out var choice))
            _localCache[characterType] = choice = new CharacterSkinChoice();
        mutator(choice);
    }

    public static bool HasRemote(ulong netId, Type characterType)
    {
        return _remoteCache.TryGetValue(netId, out var m) && m.ContainsKey(characterType);
    }

    public static CharacterSkinDefinition? GetSkinForPlayer(ulong netId, Type characterType)
    {
        if (netId == LocalNetId)
            return GetLocalSkin(characterType);

        if (_remoteCache.TryGetValue(netId, out var perChar)
            && perChar.TryGetValue(characterType, out var choice))
            return CharacterSkinRegistry.GetSkin(characterType, choice.ArtSkinIndex);

        return CharacterSkinRegistry.GetSkin(characterType, 0);
    }

    public static void CacheRemote(ulong netId, Type characterType, CharacterSkinChoice choice)
    {
        if (!_remoteCache.TryGetValue(netId, out var perChar))
            _remoteCache[netId] = perChar = [];
        perChar[characterType] = choice;
    }

    public static void ClearRemoteCache()
    {
        _remoteCache.Clear();
    }

    /// <summary>
    ///     跑局开始时遍历所有玩家。★ 强制覆盖本机缓存——因为客机 join 存档时不会走大厅，
    ///     唯一的本机皮肤来源就是 run snapshot。
    /// </summary>
    public static void SyncFromRun(RunState run, ulong localNetId)
    {
        SetLocalNetId(localNetId);
        ClearRemoteCache();

        GD.Print($"[SkinResolver] SyncFromRun: localNetId={localNetId}, players={run.Players.Count}");

        foreach (var player in run.Players)
        {
            var netId = player.NetId;
            foreach (var registry in CharacterSkinRegistry.GetAll())
            {
                var charType = registry.CharacterType;
                var isLocal = netId == localNetId;
                var hasRunChoice = SkinDataStore.TryGetRunChoice(run, netId, charType, out var choice);
                var source = "run";

                if (isLocal && !hasRunChoice)
                {
                    // 新一局如果本机没改过皮肤，角色选择界面可能只靠本地缓存显示 Mortis，
                    // 大厅贡献里没有显式记录。此时不能用默认 0 覆盖显示中的选择；
                    // 保留本地缓存并回填进本局数据，后续保存/读档才能继续用同一套皮肤和预设。
                    choice = _localCache.TryGetValue(charType, out var cached)
                        ? cached.Clone()
                        : new CharacterSkinChoice();
                    source = "local-preserved";
                }
                else if (!hasRunChoice)
                {
                    choice = new CharacterSkinChoice();
                    source = "default";
                }

                GD.Print($"[SkinResolver]   player={netId} char={charType.Name} " +
                         $"art={choice.ArtSkinIndex} isLocal={isLocal} source={source}");

                if (isLocal)
                {
                    _localCache[charType] = choice.Clone();
                    // 只写当前角色本身；本机其它角色未参与本局，不需要写进存档。
                    if (player.Character?.GetType() == charType)
                        SkinDataStore.SetRunChoice(run, netId, charType, choice);
                }
                else
                {
                    CacheRemote(netId, charType, choice);
                }
            }
        }
    }

    /// <summary>
    ///     从大厅数据同步（用于角色选择界面）。
    ///     forceResetLocal 仅为调用兼容保留：不再清空本机缓存。
    ///     大厅里有本机显式数据才覆盖本机；没有时保留已有本地选择，避免界面刚选的
    ///     皮肤/卡组被默认值冲掉。远端只缓存大厅已有数据。
    /// </summary>
    public static void SyncFromLobby(StartRunLobby lobby, bool forceResetLocal = false)
    {
        if (lobby == null) return;

        var localId = lobby.NetService.NetId;
        SetLocalNetId(localId);

        _remoteCache.Clear();

        // ★ 不再整表清空本机缓存：如果大厅里还没有本机数据（例如刚在角色选择里切了卡组、
        //   大厅贡献尚未写回），清空会把刚选的卡组重置成默认，出现「界面显示 Mortis、进局却是小睦」。
        foreach (var p in lobby.Players)
        {
            if (p.character == null) continue;
            var charType = p.character.GetType();
            if (!CharacterSkinRegistry.HasSkins(charType)) continue;

            var hasData = SkinDataStore.HasLobbyChoice(lobby, p.id, charType);
            var choice = hasData
                ? SkinDataStore.GetLobbyChoice(lobby, p.id, charType)
                : new CharacterSkinChoice();

            if (p.id == localId)
            {
                if (hasData)
                    _localCache[charType] = choice.Clone();
                else if (!_localCache.ContainsKey(charType))
                    _localCache[charType] = choice.Clone();
            }
            else
            {
                if (hasData)
                    CacheRemote(p.id, charType, choice);
            }
        }
    }

    public static Type? GetCurrentCharacterTypeFromLobby(StartRunLobby? lobby)
    {
        return lobby?.LocalPlayer.character?.GetType();
    }

    public static IReadOnlyList<ICharacterSkinRegistry> GetAllRegistries()
    {
        return CharacterSkinRegistry.GetAll();
    }
}
