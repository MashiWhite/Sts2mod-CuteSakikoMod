using CuteSakikoMod.CuteSakikoModCode.Others.Config;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using CuteSakikoMod.CuteSakikoModCode.Systems.Memory;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interactions.RightClick;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     P8 sumimi 专辑：右键播放《Here, the world!》，播放期间接管原版 BGM 并跨战斗持续；
///     再次右键暂停并记录进度、恢复原版 BGM，之后再右键从记录位置续播。
///     除右键外没有其他战斗效果。
/// </summary>
public sealed class SumimiAlbum : CuteSakikoEventRelic, IModRightClickableRelic
{
    private bool _forgotThisCombat;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        _forgotThisCombat = false;
    }

    /// <summary>
    ///     每场战斗第二回合（开局手牌抽完后）选择一张手牌遗忘。
    ///     右键音频由 RitsuLib 的同步右键在全体客户端统一调度，不影响这个主要效果。
    /// </summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (!IsMutable || player != Owner || _forgotThisCombat) return;
        if (player.PlayerCombatState?.TurnNumber != 2 || player.Creature == null) return;

        var hand = PileType.Hand.GetPile(player).Cards;
        if (hand.Count == 0) return;

        _forgotThisCombat = true;
        var prompt = new LocString("relics", Id.Entry + ".selectionScreenPrompt");
        var prefs = new CardSelectorPrefs(prompt, 1);
        var selected = (await CardSelectCmd.FromHand(choiceContext, player, prefs, null, this)).FirstOrDefault();
        if (selected == null) return;

        await MemoryCmd.Forget(choiceContext, new[] { selected });
        Flash();
    }

    // RitsuLib 的右键分发挂在遗物栏控件的鼠标释放上，不检查 CombatManager；
    // 因此地图 / 事件 / 商店 / 休整点等只要遗物栏可见、且处于 PlayPhase 或非战斗阶段就能使用。
    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        if (!IsMutable) return false;
        var owner = Owner;
        if (owner == null || !LocalContext.IsMe(owner)) return false;
        if (RunManager.Instance?.IsInProgress != true) return false;
        if (!ModConfig.EnableAudio) return false;
        return true;
    }

    public bool CanExecuteRightClick(ModRightClickExecutionContext context)
    {
        // 联机时 RitsuLib 会把一次成功的右键同步到所有客户端，每个客户端都会
        // 以自己的 SumimiAlbum（可能是另一位玩家拥有的那张）进入这里。
        // 不能再按 LocalContext.IsMe 拦截，否则只有发起者的音频会动，无法统一调度。
        if (context.Player == null) return false;
        if (RunManager.Instance?.IsInProgress != true) return false;
        return ModConfig.EnableAudio;
    }

    public Task OnRightClick(ModRightClickExecutionContext context)
    {
        // 所有客户端按同一顺序执行同一条同步右键：第一下全体播放，
        // 第二位玩家右键自己的专辑时，全体在同一个播放状态上切换为暂停，
        // 不会各自启动第二首。音量/开关仍是每台机器的本地表现。
        if (context.Player == null) return Task.CompletedTask;
        if (!ModConfig.EnableAudio) return Task.CompletedTask;

        if (AlbumMusicManager.ToggleFromRelic())
            Flash();

        return Task.CompletedTask;
    }
}
