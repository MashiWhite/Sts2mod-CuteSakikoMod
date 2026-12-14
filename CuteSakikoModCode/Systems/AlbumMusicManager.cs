using CuteSakikoMod.CuteSakikoModCode.Others.Config;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Systems;

/// <summary>
///     P8「sumimi专辑」：可暂停/续播、不循环的 BGM。
///     与 <see cref="AudioManager" /> 的循环型 mod 音乐分开管理（不复用会 Finished 重播的 PlayMusicInternal），
///     但复用它的音频读取、BGM 音量公式（ModBgmVolume × 主音量 × 游戏 BGM 音量）与主线程约定。
///     播放期间由文件末尾的 Harmony 前缀压住 NRunMusicController 的换曲入口，保持跨战斗接管原版 BGM；
///     战斗结束 / 换房间只调用 UpdateTrack（只改 FMOD 参数），不会重新起播原版音乐。
/// </summary>
public static class AlbumMusicManager
{
    public const string MusicFileName = "here_the_world.mp3";

    private static AudioStreamPlayer? _player;
    private static Node? _albumAudioRoot;
    private static bool _isPlaying;
    private static double _resumePositionSeconds;

    // 仅用于「专辑自己调用 NRunMusicController.StopMusic()」时，避免被 StopMusic 的 Harmony 前缀当成外部停曲。
    private static bool _suppressingNativeForAlbum;

    public static bool IsPlaying => _isPlaying;

    /// <summary>手动暂停时记录的位置（秒）；自然放完 / 退出 Run 时清零。</summary>
    public static double ResumePositionSeconds => _resumePositionSeconds;

    /// <summary>
    ///     遗物右键入口：播放中 → 暂停并记录进度；已停止（含暂停保存了进度）→ 从记录位置续播或从头播放。
    ///     返回 true 表示状态确实切换成功。
    /// </summary>
    public static bool ToggleFromRelic()
    {
        if (!AudioManager.IsMainThread())
        {
            Callable.From(() => ToggleFromRelic()).CallDeferred();
            return false;
        }

        if (!ModConfig.EnableAudio) return false;
        return _isPlaying ? PauseInternal() : StartOrResumeInternal();
    }

    /// <summary>关闭 mod 音频开关时（AudioManager.StopMusicInternal 发现 EnableAudio=false）暂停专辑并交还原版 BGM。</summary>
    internal static void PauseForAudioDisabled()
    {
        if (!_isPlaying) return;
        if (!AudioManager.IsMainThread())
        {
            Callable.From(PauseForAudioDisabled).CallDeferred();
            return;
        }
        PauseInternal();
    }

    /// <summary>主音量 / 游戏 BGM 音量 / ModBgmVolume 变化时刷新专辑音量（与 AudioManager 的 BGM 同一公式）。</summary>
    public static void RefreshVolume()
    {
        if (!AudioManager.IsMainThread())
        {
            Callable.From(RefreshVolume).CallDeferred();
            return;
        }
        if (_player == null || !GodotObject.IsInstanceValid(_player)) return;
        _player.VolumeDb = AudioManager.LinearToDb(AudioManager.CalculateFinalBgmVolume(1f));
    }

    /// <summary>
    ///     退出整个 Run（RunManager.CleanUp 前缀）时调用：停掉专辑、清零进度和播放状态，并交还原版 BGM。
    ///     下次 Run 从 0 秒重新开始，不会残留上一局的位置或音频节点。
    /// </summary>
    public static void ResetForRunCleanup()
    {
        if (!AudioManager.IsMainThread())
        {
            Callable.From(ResetForRunCleanup).CallDeferred();
            return;
        }

        var wasPlaying = _isPlaying;
        _isPlaying = false;
        _resumePositionSeconds = 0;

        var player = _player;
        _player = null;
        if (player != null && GodotObject.IsInstanceValid(player))
        {
            player.Stop();
            player.QueueFree();
        }

        if (wasPlaying)
            RestoreNativeMusic();
    }

    // ==================== 播放状态机 ====================

    private static bool StartOrResumeInternal()
    {
        if (RunManager.Instance?.IsInProgress != true) return false;

        var path = AudioManager.ResolveAudioPath(MusicFileName);
        var stream = AudioManager.LoadAudioStream(path);
        if (stream == null)
        {
            GD.PushWarning($"[CuteSakikoMod] sumimi 专辑音频加载失败: {path}");
            return false;
        }

        EnsureAudioRoot();
        if (_albumAudioRoot == null || !GodotObject.IsInstanceValid(_albumAudioRoot)) return false;

        // 记录位置可能因为上一局的清理没来得及跑而越界：越界就从头播。
        // 明确关掉循环：这里要的是“放完触发 Finished → 停止并恢复原版”，不是 AudioManager.PlayMusic 的 Finished 重播。
        if (stream is AudioStreamMP3 mp3) mp3.Loop = false;
        else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = false;

        var length = stream.GetLength();
        var startFrom = _resumePositionSeconds;
        if (double.IsNaN(startFrom) || double.IsInfinity(startFrom) || startFrom < 0) startFrom = 0;
        if (length > 0 && startFrom >= length - 0.05) startFrom = 0;

        // 专辑播放期间独占 BGM：先停掉 AudioManager 自己的循环型 mod BGM，再停原版音乐。
        AudioManager.StopModLoopMusicForAlbum();
        TakeOverNativeMusic();

        // 每次播放/续播都新建一个 AudioStreamPlayer：手动 Stop 后旧实例迟到的 Finished 会因为 _player 已换而被忽略。
        var player = new AudioStreamPlayer
        {
            Name = "SumimiAlbumPlayer",
            Stream = stream,
            Bus = "Master",
            VolumeDb = AudioManager.LinearToDb(AudioManager.CalculateFinalBgmVolume(1f))
        };
        _albumAudioRoot.AddChild(player);
        _player = player;
        _isPlaying = true;

        player.Finished += () => OnPlayerFinished(player);
        // AudioStreamMP3.Loop 默认 false；Play(fromPosition) 直接从记录位置开始（等价于 Seek + Play，
        // 且不会先响一帧 0 秒）。续播与从头播都走这里。
        player.Play((float)startFrom);
        return true;
    }

    private static bool PauseInternal()
    {
        if (!_isPlaying) return false;

        // 先翻状态、摘掉 _player，再 Stop：即使有迟到信号，也不会被当成“自然放完”去清零进度。
        _isPlaying = false;
        var player = _player;
        _player = null;

        if (player != null && GodotObject.IsInstanceValid(player))
        {
            var length = player.Stream?.GetLength() ?? 0;
            double position = player.GetPlaybackPosition();
            if (double.IsNaN(position) || double.IsInfinity(position) || position < 0) position = 0;
            // 文档说明 GetPlaybackPosition 受混音帧精度影响，建议加上进入当前帧后的混音时间。
            if (length > 0) position = Math.Min(length, position + AudioServer.GetTimeSinceLastMix());
            _resumePositionSeconds = position;
            player.Stop();
            player.QueueFree();
        }

        RestoreNativeMusic();
        return true;
    }

    private static void OnPlayerFinished(AudioStreamPlayer player)
    {
        // 已经被手动暂停 / 清理 / 换新实例：旧 Finished 直接忽略，不能重复恢复或覆盖刚记录的进度。
        if (!ReferenceEquals(_player, player)) return;
        if (!_isPlaying) return;

        // 全曲自然放完：视为停止，恢复原版 BGM，进度清零（下次从头播放）。
        _isPlaying = false;
        _player = null;
        _resumePositionSeconds = 0;

        if (GodotObject.IsInstanceValid(player)) player.QueueFree();
        RestoreNativeMusic();
    }

    private static void TakeOverNativeMusic()
    {
        var controller = NRunMusicController.Instance;
        if (controller == null) return;

        _suppressingNativeForAlbum = true;
        try
        {
            controller.StopMusic();
        }
        finally
        {
            _suppressingNativeForAlbum = false;
        }
    }

    private static void RestoreNativeMusic()
    {
        // 正常路径下其它 mod 循环音乐在专辑播放期间会被 AudioManager.PlayMusicInternal 忽略，这里是兜底：
        // 若仍有人占用，就不抢原版 BGM，让它按自己的 StopMusic 流程恢复。
        if (AudioManager.HasActiveModMusic) return;
        NRunMusicController.Instance?.UpdateMusic();
    }

    private static void EnsureAudioRoot()
    {
        if (_albumAudioRoot != null && GodotObject.IsInstanceValid(_albumAudioRoot)) return;
        var root = (Engine.GetMainLoop() as SceneTree)?.Root;
        if (root == null) return;
        _albumAudioRoot = new Node { Name = "CuteSakikoAlbumAudio" };
        root.AddChild(_albumAudioRoot);
    }

    /// <summary>
    ///     供 Harmony 的 NRunMusicController.StopMusic 前缀调用：若是专辑以外的调用方要求停止 Run 音乐
    ///     （例如战败 / 退出 / 节点销毁），专辑立刻一起收尾且不再恢复原版，避免盖住结束音乐。
    /// </summary>
    internal static void OnNativeStopMusicCalled()
    {
        if (_suppressingNativeForAlbum) return;
        if (!_isPlaying) return;
        if (!AudioManager.IsMainThread()) return;

        _isPlaying = false;
        _resumePositionSeconds = 0;
        var player = _player;
        _player = null;
        if (player != null && GodotObject.IsInstanceValid(player))
        {
            player.Stop();
            player.QueueFree();
        }
    }
}

// ==================== 原版 BGM 接管锁 ====================
// 播放期间：原版 RunMusicController 的换曲入口全部跳过（换幕 UpdateMusic、遭遇战 CustomBgm、事件临时曲）。
// 暂停 / 自然放完 / 清理后再调用 UpdateMusic 时 IsPlaying 已为 false，前缀放行，正常恢复原版 BGM。
// 换房间 / 战斗结束只调用 UpdateTrack（只改 FMOD 参数），本就不起播原版音乐，因此无需拦截。

[HarmonyPatch(typeof(NRunMusicController), "UpdateMusic")]
internal static class SumimiAlbumSuppressUpdateMusicPatch
{
    private static bool Prefix() => !AlbumMusicManager.IsPlaying;
}

[HarmonyPatch(typeof(NRunMusicController), "PlayCustomMusic")]
internal static class SumimiAlbumSuppressPlayCustomMusicPatch
{
    private static bool Prefix() => !AlbumMusicManager.IsPlaying;
}

[HarmonyPatch(typeof(NRunMusicController), "StopCustomMusic")]
internal static class SumimiAlbumSuppressStopCustomMusicPatch
{
    private static bool Prefix() => !AlbumMusicManager.IsPlaying;
}

[HarmonyPatch(typeof(NRunMusicController), "StopMusic")]
internal static class SumimiAlbumObserveStopMusicPatch
{
    private static void Prefix() => AlbumMusicManager.OnNativeStopMusicCalled();
}
