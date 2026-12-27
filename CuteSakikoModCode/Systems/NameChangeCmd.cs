using System.Reflection;
using System.Text.RegularExpressions;
using CuteSakikoMod.CuteSakikoModCode.NetMessage;
using CuteSakikoMod.CuteSakikoModCode.Others;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Systems;

public static class NameChangeCmd
{
    private const int MaxNameLength = 30;
    private const string NameSenseDialogScenePath = "res://CuteSakikoMod/scenes/ui/anon_namesense_dialog.tscn";

    public static async Task ShowRenameDialog(Player targetPlayer)
    {
        var targetName = targetPlayer.Character.Title.GetFormattedText();

        var titleLoc = new LocString("cards", "CUTE_SAKIKO_MOD_CARD_NAME_SENSE.dialog.title");
        titleLoc.Add("target", targetName);
        var title = titleLoc.GetFormattedText();

        var placeholderLoc = new LocString("cards", "CUTE_SAKIKO_MOD_CARD_NAME_SENSE.dialog.placeholder");
        placeholderLoc.Add("target", targetName);
        var placeholder = placeholderLoc.GetFormattedText();

        var confirmLoc = new LocString("cards", "CUTE_SAKIKO_MOD_CARD_NAME_SENSE.dialog.confirm");
        var confirmText = confirmLoc.GetFormattedText();

        var cancelLoc = new LocString("cards", "CUTE_SAKIKO_MOD_CARD_NAME_SENSE.dialog.cancel");
        var cancelText = cancelLoc.GetFormattedText();

        var scene = GD.Load<PackedScene>(NameSenseDialogScenePath);
        if (scene == null)
        {
            GD.PushError($"[NameSense] 无法加载改名场景：{NameSenseDialogScenePath}");
            return;
        }

        var dialog = scene.Instantiate<Control>();
        var dim = dialog.GetNode<ColorRect>("Dim");
        var titleLabel = dialog.GetNode<Label>("Card/Title");
        var lineEdit = dialog.GetNode<LineEdit>("Card/NameInput");
        var confirmButton = dialog.GetNode<Button>("Card/ConfirmButton");
        var cancelButton = dialog.GetNode<Button>("Card/CancelButton");

        titleLabel.Text = title;
        lineEdit.PlaceholderText = placeholder;
        lineEdit.MaxLength = MaxNameLength;
        confirmButton.Text = confirmText;
        cancelButton.Text = cancelText;

        var tcs = new TaskCompletionSource<string?>();
        var closed = false;

        void Close(string? value)
        {
            if (closed) return;
            closed = true;
            tcs.TrySetResult(value);
        }

        void Submit()
        {
            var rawName = lineEdit.Text.Trim();
            Close(SanitizePlayerName(rawName));
        }

        confirmButton.Pressed += Submit;
        cancelButton.Pressed += () => Close(null);
        lineEdit.TextSubmitted += _ => Submit();
        lineEdit.GuiInput += inputEvent =>
        {
            if (inputEvent is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
            {
                lineEdit.AcceptEvent();
                Close(null);
            }
        };
        dim.GuiInput += inputEvent =>
        {
            if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                dim.AcceptEvent();
                Close(null);
            }
        };
        dialog.TreeExiting += () => Close(null);

        var parent = NGame.Instance ?? (Node?)NRun.Instance?.GlobalUi;
        if (parent == null)
        {
            dialog.QueueFree();
            return;
        }

        parent.AddChildSafely(dialog);
        dialog.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        lineEdit.CallDeferred("grab_focus");

        var newName = await tcs.Task;
        if (GodotObject.IsInstanceValid(dialog))
            dialog.QueueFree();

        if (!string.IsNullOrEmpty(newName))
        {
            // 1. 本地存储
            var runState = GetCurrentRunState();
            if (runState != null)
                PlayerNameData.PlayerNameSlot.Modify(runState, targetPlayer.NetId,
                    data => { data.CustomName = newName; });

            // 2. 立即刷新 UI
            RefreshAllPlayerNameUI();

            // 3. 网络广播
            var netService = RunManager.Instance?.NetService;
            if (netService != null && netService.Type != NetGameType.Singleplayer)
                netService.SendMessage<NameChangeMessage>(new NameChangeMessage
                {
                    TargetNetId = targetPlayer.NetId,
                    NewName = newName
                });
        }
    }

    // 加到 NameChangeCmd 里
    public static void SetPlayerNameDirect(Player player, string newName)
    {
        var runState = GetCurrentRunState();
        if (runState == null) return;

        PlayerNameData.PlayerNameSlot.Modify(runState, player.NetId, data => { data.CustomName = newName; });

        RefreshAllPlayerNameUI();

        var netService = RunManager.Instance?.NetService;
        if (netService != null && netService.Type != NetGameType.Singleplayer)
            netService.SendMessage<NameChangeMessage>(new NameChangeMessage
            {
                TargetNetId = player.NetId,
                NewName = newName
            });
    }

    public static void RefreshAllPlayerNameUI()
    {
        var nrun = NRun.Instance;
        if (nrun == null) return;

        var platform = RunManager.Instance.NetService.Platform;

        // 1. 左上角玩家列表
        RefreshMultiplayerPlayerStates(nrun, platform);

        // 2. 战斗中玩家模型下方名字
        RefreshCombatPlayerNames(nrun, platform);

        // 3. 大厅远程玩家列表（如果存在）
        RefreshLobbyPlayers(nrun, platform);
    }

    private static void RefreshMultiplayerPlayerStates(NRun nrun, PlatformType platform)
    {
        var container = nrun.GlobalUi?.MultiplayerPlayerContainer;
        if (container == null) return;

        // 直接遍历子节点（均为 NMultiplayerPlayerState）
        var children = container.GetChildren();
        foreach (var child in children)
            if (child is NMultiplayerPlayerState playerState && playerState.Player != null)
            {
                // 调用会被补丁拦截的原始方法，自动返回自定义名字
                var newName = PlatformUtil.GetPlayerNameRaw(platform, playerState.Player.NetId);

                // 反射获取 _nameplateLabel 并调用 SetTextAutoSize
                var labelField = typeof(NMultiplayerPlayerState).GetField("_nameplateLabel",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (labelField?.GetValue(playerState) is MegaLabel label) label.SetTextAutoSize(newName);
            }

        // 确保容器可见并刷新
        container.ShowImmediately();
        container.QueueRedraw();
    }

    private static void RefreshCombatPlayerNames(NRun nrun, PlatformType platform)
    {
        var combatRoom = nrun.CombatRoom;
        if (combatRoom == null) return;

        foreach (var creatureNode in combatRoom.CreatureNodes)
        {
            var creature = creatureNode.Entity;
            if (creature == null || !creature.IsPlayer || creature.Player == null) continue;

            var stateDisplayField = typeof(NCreature).GetField("_stateDisplay",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (stateDisplayField == null) continue;

            var stateDisplay = stateDisplayField.GetValue(creatureNode);
            if (stateDisplay == null) continue;

            var nameLabelField = stateDisplay.GetType().GetField("_nameplateLabel",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (nameLabelField?.GetValue(stateDisplay) is MegaLabel nameLabel)
            {
                var newName = PlatformUtil.GetPlayerNameRaw(platform, creature.Player.NetId);
                nameLabel.SetTextAutoSize(newName);
            }
        }
    }

    private static void RefreshLobbyPlayers(NRun nrun, PlatformType platform)
    {
        var container = nrun.GlobalUi?.GetNodeOrNull<Control>("RemoteLobbyPlayerContainer");
        if (container == null) return;

        foreach (var child in container.GetChildren())
            if (child is NRemoteLobbyPlayer playerNode)
            {
                var method = typeof(NRemoteLobbyPlayer).GetMethod("RefreshVisuals",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                method?.Invoke(playerNode, null);
            }
    }

    private static string SanitizePlayerName(string input)
    {
        if (string.IsNullOrEmpty(input)) return null;
        var sanitized = Regex.Replace(input, @"\[\/?[a-zA-Z0-9_\-=#]+\]", "");
        sanitized = new string(sanitized.Where(c => c >= 32 && c != '[' && c != ']' && c != '<' && c != '>').ToArray());
        if (sanitized.Length > MaxNameLength)
            sanitized = sanitized[..MaxNameLength];
        return string.IsNullOrWhiteSpace(sanitized) ? null : sanitized.Trim();
    }

    public static RunState? GetCurrentRunState()
    {
        var nrun = NRun.Instance;
        if (nrun == null) return null;
        var field = typeof(NRun).GetField("_state", BindingFlags.NonPublic | BindingFlags.Instance);
        return field?.GetValue(nrun) as RunState;
    }
}
