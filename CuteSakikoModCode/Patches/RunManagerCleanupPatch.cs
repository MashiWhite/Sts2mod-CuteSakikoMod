using CuteSakikoMod.CuteSakikoModCode.Systems;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
public static class RunManagerCleanupPatch
{
    public static void Prefix()
    {
        // 专辑 BGM 独立于 AudioManager 的循环音乐；退出整个 Run 时先停专辑、清进度并恢复原版 BGM。
        AlbumMusicManager.ResetForRunCleanup();
        AudioManager.StopMusic();
    }
}
