using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using CuteSakikoMod.CuteSakikoModCode.Systems.DawnStar;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Nodes;

/// <summary>
///     黎明之星·黑红轮盘赌的全屏小游戏界面（1920×1080 设计舞台等比缩放）。
///     左侧自绘轮盘+下注区，右侧可滚动玩家信息面板与筹码/重置/投票旋转/离开按钮。
/// </summary>
public partial class DawnStarRouletteScreen : Control
{
    private const string EventEntry = "CUTE_SAKIKO_MOD_EVENT_DAWN_STAR_EVENT";
    private const float DesignWidth = 1920f;
    private const float DesignHeight = 1080f;

    private static readonly Color Gold = new("#d7b26a");
    private static readonly Color GoldBright = new("#ffe29a");
    private static readonly Color TextMain = new("#f3e8d2");
    private static readonly Color TextDim = new("#aebdca");
    private static readonly Color Mint = new("#91d5b4");
    private static readonly Color PanelBorder = new("#2c4059");

    private static DawnStarRouletteScreen? _instance;

    private Control _stage = null!;
    private DawnStarRouletteBoard _board = null!;
    private ScrollContainer _infoScroll = null!;
    private VBoxContainer _infoBox = null!;
    private Label _statusLabel = null!;
    private Label _resultLabel = null!;
    private Label _hintLabel = null!;
    private Button _btn5 = null!;
    private Button _btn50 = null!;
    private Button _btnAllIn = null!;
    private TextureButton _btnTgwLoan = null!;
    private Button _btnReset = null!;
    private Button _btnSpin = null!;
    private Button _btnLeave = null!;

    private ColorRect _modalBackdrop = null!;
    private Panel _modalPanel = null!;
    private Button _btnExitExchange = null!;
    private RichTextLabel _exitExchangeDesc = null!;
    private Button _btnExitEscape = null!;
    private RichTextLabel _exitEscapeDesc = null!;

    private string _selectedBetId = string.Empty;
    private string _statusOverride = string.Empty;
    private bool _modalOpen;
    private bool _loanInProgress;
    private bool _tgwLoanEnabled;
    private HoverTip? _tgwHoverTip;
    private bool _tgwHoverVisible;
    private int _lastRewardEffectSpinId;
    private Label? _rewardPopup;

    public static void OpenIfNeeded()
    {
        if (_instance != null && IsInstanceValid(_instance)) return;
        var parent = NRun.Instance?.GlobalUi;
        if (parent == null)
        {
            Entry.Logger.Warn("[DawnStar] NRun.GlobalUi 不存在，无法打开轮盘赌界面");
            return;
        }
        var screen = new DawnStarRouletteScreen { Name = "DawnStarRouletteScreen" };
        _instance = screen;
        screen.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        parent.AddChild(screen);
    }

    public static void CloseIfOpen()
    {
        if (_instance != null && IsInstanceValid(_instance))
            _instance.QueueFree();
        _instance = null;
    }

    private static string Loc(string key)
    {
        var fullKey = $"{EventEntry}.ui.{key}";
        try
        {
            return LocString.Exists("events", fullKey)
                ? new LocString("events", fullKey).GetFormattedText()
                : key;
        }
        catch
        {
            return key;
        }
    }

    private static string LocFormat(string key, params object[] args)
    {
        var text = Loc(key);
        for (var i = 0; i < args.Length; i++)
            text = text.Replace($"#{i}#", Convert.ToString(args[i], CultureInfo.InvariantCulture) ?? string.Empty);
        return text;
    }

    private static Color ReadableNameColor(DawnStarPlayerState player)
    {
        var color = new Color(player.ColorR, player.ColorG, player.ColorB);
        if (color.Luminance < 0.35f) color = color.Lightened(0.45f);
        return color;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;

        var bg = new ColorRect
        {
            Color = new Color("#0a111b"),
            MouseFilter = MouseFilterEnum.Ignore
        };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        _stage = new Control
        {
            Name = "DesignStage",
            Position = Vector2.Zero,
            Size = new Vector2(DesignWidth, DesignHeight),
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_stage);

        _board = new DawnStarRouletteBoard
        {
            Localize = Loc
        };
        _stage.AddChild(_board);
        _board.BetSelected += OnBetSelected;
        _board.SpinAnimationFinished += OnSpinAnimationFinished;
        _board.SpinStarted += OnSpinStarted;

        BuildInfoPanel();
        BuildControls();
        BuildExitModal();

        DawnStarRouletteSession.StateChanged += OnSessionStateChanged;
        GetViewport().SizeChanged += RefreshScale;
        RefreshScale();
        OnSessionStateChanged();
    }

    public override void _ExitTree()
    {
        HideTgwHoverTip();
        DawnStarRouletteSession.StateChanged -= OnSessionStateChanged;
        if (IsInstanceValid(_board)) _board.SpinStarted -= OnSpinStarted;
        try
        {
            GetViewport().SizeChanged -= RefreshScale;
        }
        catch
        {
            // 退出树时视口可能已失效
        }
        if (ReferenceEquals(_instance, this)) _instance = null;
        base._ExitTree();
    }

    private void RefreshScale()
    {
        if (!IsInstanceValid(_stage)) return;
        var viewport = GetViewportRect().Size;
        if (viewport.X <= 0 || viewport.Y <= 0) return;
        var scale = Math.Min(viewport.X / DesignWidth, viewport.Y / DesignHeight);
        if (scale <= 0) scale = 1;
        _stage.Scale = new Vector2((float)scale, (float)scale);
        _stage.Position = (viewport - new Vector2(DesignWidth, DesignHeight) * (float)scale) * 0.5f;
    }

    private void BuildInfoPanel()
    {
        var title = new Label
        {
            Text = Loc("info_title"),
            Position = new Vector2(1312, 38),
            Size = new Vector2(544, 36)
        };
        title.AddThemeFontSizeOverride("font_size", 25);
        title.AddThemeColorOverride("font_color", GoldBright);
        _stage.AddChild(title);

        _infoScroll = new ScrollContainer
        {
            Position = new Vector2(1312, 86),
            Size = new Vector2(544, 474),
            MouseFilter = MouseFilterEnum.Stop,
            FocusMode = FocusModeEnum.None,
            FollowFocus = true
        };
        _infoScroll.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        _stage.AddChild(_infoScroll);

        _infoBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(500, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass
        };
        _infoBox.AddThemeConstantOverride("separation", 9);
        _infoScroll.AddChild(_infoBox);
        var vbar = _infoScroll.GetVScrollBar();
        if (vbar != null)
        {
            vbar.CustomMinimumSize = new Vector2(14, 0);
            vbar.AddThemeStyleboxOverride("scroll", MakeBox(new Color("#0d1622"), new Color("#1e2d3f"), 1, 7));
            vbar.AddThemeStyleboxOverride("grabber", MakeBox(new Color("#526b82"), new Color("#708ea8"), 1, 7));
            vbar.AddThemeStyleboxOverride("grabber_highlight", MakeBox(new Color("#7694ae"), new Color("#a8c2d9"), 1, 7));
            vbar.AddThemeStyleboxOverride("grabber_pressed", MakeBox(new Color("#a2bdd3"), new Color("#d6e5f2"), 1, 7));
        }

        _statusLabel = new Label
        {
            Position = new Vector2(1312, 560),
            Size = new Vector2(544, 30),
            Text = Loc("waiting_state")
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 16);
        _statusLabel.AddThemeColorOverride("font_color", Mint);
        _stage.AddChild(_statusLabel);
    }

    private void BuildControls()
    {
        var controlsTitle = new Label
        {
            Text = Loc("controls_title"),
            Position = new Vector2(1312, 624),
            Size = new Vector2(544, 28)
        };
        controlsTitle.AddThemeFontSizeOverride("font_size", 20);
        controlsTitle.AddThemeColorOverride("font_color", Gold);
        _stage.AddChild(controlsTitle);

        _btn5 = MakeButton(Loc("btn_5"), new Rect2(1312, 660, 134, 68),
            new Color("#1c3545"), new Color("#26495f"), new Color("#132533"), new Color("#141b24"),
            new Color("#486b86"), TextMain, 24);
        _btn50 = MakeButton(Loc("btn_50"), new Rect2(1456, 660, 134, 68),
            new Color("#33465a"), new Color("#415a73"), new Color("#243443"), new Color("#141b24"),
            new Color("#6485a0"), TextMain, 24);
        _btnAllIn = MakeButton(Loc("btn_allin"), new Rect2(1600, 660, 122, 68),
            new Color("#715a2d"), new Color("#8b6f37"), new Color("#55431f"), new Color("#141b24"),
            new Color("#d6b86a"), new Color("#fff1cb"), 23);
        // TGW 贷款按钮使用用户新图，嵌在第一排筹码/All in 按钮旁边，不再像商店那样贴屏边浮动。
        _btnTgwLoan = new TextureButton
        {
            Name = "TgwLoanButton",
            TextureNormal = GD.Load<Texture2D>("res://CuteSakikoMod/images/others/others/togawa_group_icon2.png"),
            IgnoreTextureSize = true,
            StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
            Position = new Vector2(1732, 660),
            Size = new Vector2(124, 68),
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            FocusMode = FocusModeEnum.None
        };
        _btnTgwLoan.Pressed += OnTgwLoanPressed;
        _btnTgwLoan.MouseEntered += OnTgwLoanHover;
        _btnTgwLoan.MouseExited += OnTgwLoanUnhover;
        _stage.AddChild(_btnTgwLoan);
        _btnReset = MakeButton(Loc("btn_reset"), new Rect2(1312, 742, 260, 68),
            new Color("#2c3b4c"), new Color("#3b5066"), new Color("#202d3a"), new Color("#141b24"),
            new Color("#5a7690"), TextMain, 23);
        _btnSpin = MakeButton(Loc("spin_votes").Replace("#0#", "0").Replace("#1#", "0"),
            new Rect2(1592, 742, 276, 68),
            new Color("#1c5a4b"), new Color("#287460"), new Color("#134236"), new Color("#141b24"),
            new Color("#5cc0a0"), new Color("#eefcf4"), 23);
        _btnLeave = MakeButton(Loc("leave_votes").Replace("#0#", "0").Replace("#1#", "0"),
            new Rect2(1312, 970, 544, 68),
            new Color("#5a2b37"), new Color("#763747"), new Color("#3f1d26"), new Color("#141b24"),
            new Color("#c47b86"), new Color("#ffe9e5"), 24);

        _btn5.Pressed += () => OnPlaceChip(5);
        _btn50.Pressed += () => OnPlaceChip(50);
        _btnAllIn.Pressed += OnAllIn;
        _btnReset.Pressed += OnReset;
        _btnSpin.Pressed += OnVoteSpin;
        _btnLeave.Pressed += OnVoteLeave;

        _resultLabel = new Label
        {
            Position = new Vector2(1312, 830),
            Size = new Vector2(544, 58),
            Text = Loc("select_hint")
        };
        _resultLabel.AddThemeFontSizeOverride("font_size", 21);
        _resultLabel.AddThemeColorOverride("font_color", TextMain);
        _resultLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _stage.AddChild(_resultLabel);

        _hintLabel = new Label
        {
            Position = new Vector2(1312, 902),
            Size = new Vector2(544, 56),
            Text = Loc("hints")
        };
        _hintLabel.AddThemeFontSizeOverride("font_size", 15);
        _hintLabel.AddThemeColorOverride("font_color", TextDim);
        _hintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _stage.AddChild(_hintLabel);
    }

    private Button MakeButton(
        string text, Rect2 rect, Color normalBg, Color hoverBg, Color pressedBg, Color disabledBg,
        Color border, Color fontColor, int fontSize)
    {
        var btn = new Button
        {
            Text = text,
            Position = rect.Position,
            Size = rect.Size,
            MouseFilter = MouseFilterEnum.Stop,
            FocusMode = FocusModeEnum.None,
            ClipText = true
        };
        ApplyButtonStyles(btn, normalBg, hoverBg, pressedBg, disabledBg, border, fontColor, fontSize);
        _stage.AddChild(btn);
        return btn;
    }

    private static void ApplyButtonStyles(
        Button btn, Color normalBg, Color hoverBg, Color pressedBg, Color disabledBg,
        Color border, Color fontColor, int fontSize)
    {
        btn.AddThemeStyleboxOverride("normal", MakeBox(normalBg, border, 2, 13));
        btn.AddThemeStyleboxOverride("hover", MakeBox(hoverBg, border.Lightened(0.18f), 2, 13));
        btn.AddThemeStyleboxOverride("pressed", MakeBox(pressedBg, border, 2, 13));
        btn.AddThemeStyleboxOverride("disabled", MakeBox(disabledBg, new Color("#2b3644"), 2, 13));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeColorOverride("font_color", fontColor);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_pressed_color", fontColor);
        btn.AddThemeColorOverride("font_disabled_color", new Color("#596878"));
        btn.AddThemeFontSizeOverride("font_size", fontSize);
    }

    private static StyleBoxFlat MakeBox(Color bg, Color border, int borderWidth, int radius)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius
        };
    }

    private void BuildExitModal()
    {
        _modalBackdrop = new ColorRect
        {
            Position = Vector2.Zero,
            Size = new Vector2(DesignWidth, DesignHeight),
            Color = new Color(0.01f, 0.02f, 0.03f, 0.72f),
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false
        };
        _stage.AddChild(_modalBackdrop);

        _modalPanel = new Panel
        {
            Position = new Vector2(510, 170),
            Size = new Vector2(900, 740),
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false
        };
        _modalPanel.AddThemeStyleboxOverride("panel", MakeBox(new Color("#131f2f"), Gold, 2, 22));
        _stage.AddChild(_modalPanel);

        var title = new Label
        {
            Text = Loc("exit_title"),
            Position = new Vector2(42, 28),
            Size = new Vector2(816, 42)
        };
        title.AddThemeFontSizeOverride("font_size", 30);
        title.AddThemeColorOverride("font_color", GoldBright);
        _modalPanel.AddChild(title);

        var subtitle = new Label
        {
            Text = Loc("exit_subtitle"),
            Position = new Vector2(42, 78),
            Size = new Vector2(816, 34),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        subtitle.AddThemeFontSizeOverride("font_size", 18);
        subtitle.AddThemeColorOverride("font_color", TextDim);
        _modalPanel.AddChild(subtitle);

        _btnExitExchange = new Button
        {
            Text = Loc("exit_exchange"),
            Position = new Vector2(50, 138),
            Size = new Vector2(800, 74),
            MouseFilter = MouseFilterEnum.Stop,
            FocusMode = FocusModeEnum.None
        };
        ApplyButtonStyles(_btnExitExchange,
            new Color("#1c5046"), new Color("#286a5b"), new Color("#143a33"), new Color("#17222e"),
            new Color("#58a890"), new Color("#ebfff7"), 25);
        _btnExitExchange.Pressed += OnExitExchangePressed;
        _modalPanel.AddChild(_btnExitExchange);

        _exitExchangeDesc = new RichTextLabel
        {
            Position = new Vector2(64, 220),
            Size = new Vector2(772, 52),
            BbcodeEnabled = true,
            FitContent = false,
            ScrollActive = false,
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _exitExchangeDesc.AddThemeFontSizeOverride("normal_font_size", 19);
        _exitExchangeDesc.AddThemeColorOverride("default_color", Mint);
        _modalPanel.AddChild(_exitExchangeDesc);

        _btnExitEscape = new Button
        {
            Text = Loc("exit_escape"),
            Position = new Vector2(50, 304),
            Size = new Vector2(800, 74),
            MouseFilter = MouseFilterEnum.Stop,
            FocusMode = FocusModeEnum.None
        };
        ApplyButtonStyles(_btnExitEscape,
            new Color("#4a2f3c"), new Color("#653e50"), new Color("#34202a"), new Color("#17222e"),
            new Color("#b17d90"), new Color("#fff0ee"), 25);
        _btnExitEscape.Pressed += OnExitEscapePressed;
        _modalPanel.AddChild(_btnExitEscape);

        _exitEscapeDesc = new RichTextLabel
        {
            Position = new Vector2(64, 386),
            Size = new Vector2(772, 78),
            BbcodeEnabled = true,
            FitContent = false,
            ScrollActive = false,
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _exitEscapeDesc.AddThemeFontSizeOverride("normal_font_size", 19);
        _exitEscapeDesc.AddThemeColorOverride("default_color", new Color("#f0c6cd"));
        _modalPanel.AddChild(_exitEscapeDesc);

        var note = new Label
        {
            Text = Loc("exit_note"),
            Position = new Vector2(42, 520),
            Size = new Vector2(816, 96),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        note.AddThemeFontSizeOverride("font_size", 16);
        note.AddThemeColorOverride("font_color", TextDim);
        _modalPanel.AddChild(note);
    }

    private DawnStarPlayerState? LocalPlayer(DawnStarRouletteState? state)
    {
        if (state == null) return null;
        var localId = DawnStarRouletteSession.LocalNetId;
        var player = state.Players.FirstOrDefault(p => p.NetId == localId);
        if (player == null && state.Players.Count == 1) player = state.Players[0];
        return player;
    }

    private void OnSessionStateChanged()
    {
        if (!IsInstanceValid(_board)) return;
        var state = DawnStarRouletteSession.CurrentState;
        _board.SelectedBetId = _selectedBetId;
        _board.ApplyState(state);

        var local = LocalPlayer(state);
        var localActive = state != null && !state.SessionEnded
                          && state.Phase == DawnStarRouletteRules.PhaseBetting
                          && local != null
                          && local.ExitChoice == DawnStarRouletteRules.ExitNone;
        if (!localActive || (!string.IsNullOrEmpty(_statusOverride) && _statusOverride != Loc("need_bet")))
            _statusOverride = string.Empty;

        // 全员投票离开后进入 Settling：自动为尚未选择最终方式的本地玩家弹出结算选项。
        var needsSettlementChoice = state != null && !state.SessionEnded
                                    && state.Phase == DawnStarRouletteRules.PhaseSettling
                                    && local != null
                                    && local.ExitChoice == DawnStarRouletteRules.ExitNone;
        if (needsSettlementChoice)
        {
            if (!_modalOpen)
            {
                _modalOpen = true;
                _modalBackdrop.Visible = true;
                _modalPanel.Visible = true;
            }
            RefreshExitModal(state!, local!);
        }
        else if (_modalOpen)
        {
            HideExitModal();
        }

        RebuildInfo(state);
        RefreshControls(state, local);
        TryPlayRewardEffect(state);
    }

    private void RebuildInfo(DawnStarRouletteState? state)
    {
        var oldScroll = _infoScroll.ScrollVertical;
        foreach (var child in _infoBox.GetChildren())
        {
            _infoBox.RemoveChild(child);
            child.QueueFree();
        }

        if (state == null)
        {
            AddInfoLabel(Loc("waiting_state"), 19, TextDim);
        }
        else
        {
            foreach (var player in state.Players)
            {
                var name = player.ExitChoice != DawnStarRouletteRules.ExitNone
                    ? player.Name + Loc("left_suffix")
                    : player.Name;
                AddInfoLabel(LocFormat("player_header", name, player.Cash, player.Debt),
                    21, ReadableNameColor(player));
                var small = player.HandSmall + state.Chips.Count(c =>
                    c.OwnerNetId == player.NetId && c.Value == DawnStarRouletteRules.SmallChip);
                var big = player.HandBig + state.Chips.Count(c =>
                    c.OwnerNetId == player.NetId && c.Value == DawnStarRouletteRules.BigChip);
                AddInfoLabel(LocFormat("player_chips", small, big), 18, TextMain);
                AddInfoLabel(BuildBetPreview(state, player), 17, new Color("#e8cf9c"));
                var separator = new ColorRect
                {
                    Color = new Color(1f, 0.91f, 0.75f, 0.14f),
                    CustomMinimumSize = new Vector2(500, 1)
                };
                _infoBox.AddChild(separator);
            }
        }
        _infoScroll.SetDeferred("scroll_vertical", oldScroll);
    }

    private void AddInfoLabel(string text, int fontSize, Color color)
    {
        var label = new Label
        {
            Text = text,
            CustomMinimumSize = new Vector2(500, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        _infoBox.AddChild(label);
    }

    private static int HeldChipValue(DawnStarPlayerState player)
    {
        return player.HandBig * DawnStarRouletteRules.BigChip
               + player.HandSmall * DawnStarRouletteRules.SmallChip;
    }

    private string GetBetDisplayName(string betId)
    {
        if (betId.StartsWith("num:", StringComparison.Ordinal))
            return LocFormat("bet_num", betId.Substring(4));
        return betId switch
        {
            "dozen0" => "1-12",
            "dozen1" => "13-24",
            "dozen2" => "25-36",
            "col0" => Loc("bet_col0"),
            "col1" => Loc("bet_col1"),
            "col2" => Loc("bet_col2"),
            _ => Loc("bet_" + betId)
        };
    }

    /// <summary>信息面板里的实时下注预览：按玩家、按注区汇总桌面上每处筹码枚数与面值。</summary>
    private string BuildBetPreview(DawnStarRouletteState state, DawnStarPlayerState player)
    {
        var entries = new List<string>();
        foreach (var group in state.Chips.Where(c => c.OwnerNetId == player.NetId).GroupBy(c => c.BetId))
        {
            var count = group.Count();
            var value = group.Sum(c => c.Value);
            entries.Add(LocFormat("bet_entry", GetBetDisplayName(group.Key), value, count));
        }
        if (entries.Count == 0) return Loc("bets_none");
        return Loc("bets_prefix") + string.Join(Loc("bet_separator"), entries);
    }

    private void RefreshControls(DawnStarRouletteState? state, DawnStarPlayerState? local)
    {
        var phaseBetting = state != null && !state.SessionEnded
                           && state.Phase == DawnStarRouletteRules.PhaseBetting;
        var localActive = phaseBetting && local != null
                          && local.ExitChoice == DawnStarRouletteRules.ExitNone;
        var canAct = localActive && !_board.IsSpinAnimating;
        var canPlace = canAct && !string.IsNullOrEmpty(_selectedBetId);

        var canAfford5 = local != null && (local.HandSmall > 0 || local.Cash >= DawnStarRouletteRules.SmallChip);
        var canAfford50 = local != null && (local.HandBig > 0 || local.Cash >= DawnStarRouletteRules.BigChip);
        _btn5.Disabled = !canPlace || !canAfford5;
        _btn50.Disabled = !canPlace || !canAfford50;
        _btnAllIn.Disabled = !canPlace || local == null
                             || (local.HandSmall == 0 && local.HandBig == 0
                                 && local.Cash < DawnStarRouletteRules.SmallChip);
        _btnReset.Disabled = !canAct;
        // 旋转/离开都是可反复点击切换的投票按钮：投过票仍保持可点，以便再次点击取消。
        _btnSpin.Disabled = !canAct;
        _btnLeave.Disabled = !canAct;
        UpdateTgwLoanButton(state, local, canAct);
        var active = state?.Players.Count(p => p.ExitChoice == DawnStarRouletteRules.ExitNone) ?? 0;
        var spinVotes = state?.Players.Count(p =>
            p.ExitChoice == DawnStarRouletteRules.ExitNone && p.VotedSpin) ?? 0;
        var leaveVotes = state?.Players.Count(p =>
            p.ExitChoice == DawnStarRouletteRules.ExitNone && p.VotedLeave) ?? 0;
        _btnSpin.Text = LocFormat("spin_votes", spinVotes, active);
        _btnLeave.Text = LocFormat("leave_votes", leaveVotes, active);

        if (state == null)
        {
            _resultLabel.Text = string.Empty;
            _statusLabel.Text = Loc("waiting_state");
            return;
        }

        string status;
        if (!string.IsNullOrEmpty(_statusOverride))
            status = _statusOverride;
        else if (state.SessionEnded)
            status = Loc("choice_wait");
        else if (state.Phase == DawnStarRouletteRules.PhaseSpinning)
            status = Loc("spinning");
        else if (state.Phase == DawnStarRouletteRules.PhaseSettling)
            status = local != null && local.ExitChoice != DawnStarRouletteRules.ExitNone
                ? Loc("choice_wait")
                : Loc("settling_prompt");
        else if (local?.VotedSpin == true)
            status = Loc("voted_spin");
        else if (local?.VotedLeave == true)
            status = Loc("voted_leave");
        else if (string.IsNullOrEmpty(_selectedBetId))
            status = Loc("choose_bet");
        else
            status = Loc("ready");
        _statusLabel.Text = status;

        if (state.SessionEnded)
        {
            _resultLabel.Text = Loc("choice_wait");
        }
        else if (state.Phase == DawnStarRouletteRules.PhaseSpinning)
        {
            _resultLabel.Text = Loc("spinning");
        }
        else if (state.Phase == DawnStarRouletteRules.PhaseSettling)
        {
            _resultLabel.Text = local != null && local.ExitChoice != DawnStarRouletteRules.ExitNone
                ? Loc("choice_wait")
                : Loc("settling_prompt");
        }
        else if (state.LastResult is >= 0 and <= 36)
        {
            var colorText = state.LastResult == 0
                ? Loc("color_green")
                : DawnStarRouletteRules.IsRed(state.LastResult)
                    ? Loc("color_red")
                    : Loc("color_black");
            _resultLabel.Text = LocFormat("result_banner", state.LastResult, colorText);
        }
        else
        {
            _resultLabel.Text = Loc("select_hint");
        }
        _resultLabel.AddThemeColorOverride("font_color",
            state.LastResult >= 0 || state.Phase != DawnStarRouletteRules.PhaseBetting ? GoldBright : TextMain);
        _hintLabel.Text = Loc("hints");
    }

    private static Player? GetLocalRunPlayer()
    {
        try
        {
            var runState = RunManager.Instance?.DebugOnlyGetState();
            return runState != null ? LocalContext.GetMe(runState.Players) : null;
        }
        catch
        {
            return null;
        }
    }

    private void UpdateTgwLoanButton(DawnStarRouletteState? state, DawnStarPlayerState? local, bool canAct)
    {
        if (_btnTgwLoan == null) return;
        var player = GetLocalRunPlayer();
        var relic = player?.GetRelic<TgwCard>();
        var ready = canAct && !_loanInProgress && player != null && local != null
                    && player.NetId == local.NetId && TgwLoanService.CanLoan(player);
        _tgwLoanEnabled = ready;
        // 不用 Godot 原生的 Control.TooltipText（灰底纯文本），统一走游戏原版 NHoverTipSet/HoverTip。
        _btnTgwLoan.Disabled = false;
        _btnTgwLoan.TooltipText = string.Empty;
        _tgwHoverTip = BuildTgwHoverTip(player, relic, canAct);
        if (_tgwHoverVisible)
            ShowTgwHoverTip();
        ApplyTgwLoanVisual();
    }

    private HoverTip BuildTgwHoverTip(Player? player, TgwCard? relic, bool canAct)
    {
        string key;
        decimal? amount = null;
        decimal? debt = null;
        if (player == null) key = "tgw_tip_unavailable";
        else if (_loanInProgress) key = "tgw_tip_processing";
        else if (relic != null && relic.Debt > 0)
        {
            key = "tgw_tip_debt";
            debt = relic.Debt;
        }
        else if (relic != null && relic.LastLoanFloor == player.RunState.TotalFloor)
            key = "tgw_tip_used";
        else if (!canAct) key = "tgw_tip_phase";
        else
        {
            key = "tgw_tip_ready";
            var principal = TgwLoanService.PreviewPrincipal(player);
            amount = principal;
            debt = TgwLoanService.GetLoanDebt(principal);
        }

        var title = new LocString("events", "CUTE_SAKIKO_MOD_TOGAWA_GROUP.title");
        var desc = new LocString("events", $"{EventEntry}.ui.{key}");
        if (amount.HasValue) desc.Add("amount", amount.Value);
        if (debt.HasValue) desc.Add("debt", debt.Value);
        return new HoverTip(title, desc);
    }

    private void ShowTgwHoverTip()
    {
        if (_tgwHoverTip == null || _btnTgwLoan == null || !IsInstanceValid(_btnTgwLoan)
            || !_btnTgwLoan.IsVisibleInTree()) return;
        NHoverTipSet.Remove(_btnTgwLoan);
        var tips = new List<IHoverTip> { _tgwHoverTip };
        var tipSet = NHoverTipSet.CreateAndShow(_btnTgwLoan, tips);
        if (tipSet == null) return;
        _tgwHoverVisible = true;
        var viewportRect = GetViewportRect();
        var alignment = _btnTgwLoan.GlobalPosition.X > viewportRect.Size.X * 0.6f
            ? HoverTipAlignment.Left
            : HoverTipAlignment.Right;
        tipSet.SetAlignment(_btnTgwLoan, alignment);
        var pos = tipSet.GlobalPosition;
        if (pos.X < 0) pos.X = 10;
        if (pos.X + tipSet.Size.X > viewportRect.Size.X) pos.X = viewportRect.Size.X - tipSet.Size.X - 10;
        if (pos.Y < 0) pos.Y = 10;
        if (pos.Y + tipSet.Size.Y > viewportRect.Size.Y) pos.Y = viewportRect.Size.Y - tipSet.Size.Y - 10;
        tipSet.GlobalPosition = pos;
    }

    private void HideTgwHoverTip()
    {
        if (_btnTgwLoan != null && IsInstanceValid(_btnTgwLoan))
            NHoverTipSet.Remove(_btnTgwLoan);
        _tgwHoverVisible = false;
    }

    private void ApplyTgwLoanVisual()
    {
        if (_btnTgwLoan == null) return;
        _btnTgwLoan.Modulate = _tgwLoanEnabled && !_loanInProgress
            ? Colors.White
            : new Color(0.42f, 0.45f, 0.5f, 0.85f);
    }

    private void OnTgwLoanHover()
    {
        if (_tgwLoanEnabled && !_loanInProgress)
            _btnTgwLoan.Modulate = new Color(1.14f, 1.14f, 1.14f, 1f);
        ShowTgwHoverTip();
    }

    private void OnTgwLoanUnhover()
    {
        HideTgwHoverTip();
        ApplyTgwLoanVisual();
    }

    private async void OnTgwLoanPressed()
    {
        if (_loanInProgress || !_tgwLoanEnabled) return;
        var state = DawnStarRouletteSession.CurrentState;
        var local = LocalPlayer(state);
        var me = GetLocalRunPlayer();
        if (state == null || local == null || me == null || me.NetId != local.NetId) return;
        if (state.SessionEnded || state.Phase != DawnStarRouletteRules.PhaseBetting
            || local.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        if (!TgwLoanService.CanLoan(me))
        {
            UpdateTgwLoanButton(state, local, true);
            return;
        }

        _loanInProgress = true;
        UpdateTgwLoanButton(state, local, true);
        try
        {
            var result = await TgwLoanService.TryTakeLoanAsync(me);
            if (result == null)
            {
                _statusOverride = Loc("tgw_loan_failed");
                return;
            }
            var loan = result.Value;
            _statusOverride = LocFormat("tgw_loan_success", loan.Principal, loan.Debt);
            DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
            {
                Kind = DawnStarRouletteRules.ActionBorrow,
                Principal = loan.Principal
            });
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStar] TGW loan failed: {ex.Message}");
            _statusOverride = Loc("tgw_loan_failed");
        }
        finally
        {
            _loanInProgress = false;
            var latest = DawnStarRouletteSession.CurrentState;
            RefreshControls(latest, LocalPlayer(latest));
        }
    }

    private void OnBetSelected(string betId)
    {
        _selectedBetId = betId;
        _board.SelectedBetId = betId;
        _statusOverride = string.Empty;
        var state = DawnStarRouletteSession.CurrentState;
        RefreshControls(state, LocalPlayer(state));
        _board.QueueRedraw();
    }

    private void OnPlaceChip(int denom)
    {
        var currentState = DawnStarRouletteSession.CurrentState;
        var currentLocal = LocalPlayer(currentState);
        if (string.IsNullOrEmpty(_selectedBetId))
        {
            _statusOverride = Loc("need_bet");
            RefreshControls(currentState, currentLocal);
            return;
        }
        if (currentLocal != null
            && ((denom == DawnStarRouletteRules.SmallChip && currentLocal.HandSmall == 0
                 && currentLocal.Cash < DawnStarRouletteRules.SmallChip)
                || (denom == DawnStarRouletteRules.BigChip && currentLocal.HandBig == 0
                    && currentLocal.Cash < DawnStarRouletteRules.BigChip)))
        {
            _statusOverride = Loc("not_enough_cash");
            RefreshControls(currentState, currentLocal);
            return;
        }
        _statusOverride = string.Empty;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionPlace,
            Denom = denom,
            BetId = _selectedBetId
        });
    }

    private void OnAllIn()
    {
        var currentState = DawnStarRouletteSession.CurrentState;
        var currentLocal = LocalPlayer(currentState);
        if (string.IsNullOrEmpty(_selectedBetId))
        {
            _statusOverride = Loc("need_bet");
            RefreshControls(currentState, currentLocal);
            return;
        }
        if (currentLocal != null && currentLocal.HandSmall == 0 && currentLocal.HandBig == 0
            && currentLocal.Cash < DawnStarRouletteRules.SmallChip)
        {
            _statusOverride = Loc("not_enough_cash");
            RefreshControls(currentState, currentLocal);
            return;
        }
        _statusOverride = string.Empty;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionAllIn,
            BetId = _selectedBetId
        });
    }

    private void OnReset()
    {
        _statusOverride = string.Empty;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionReset
        });
    }

    private void OnVoteSpin()
    {
        _statusOverride = string.Empty;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionVoteSpin
        });
    }

    private void OnVoteLeave()
    {
        _statusOverride = string.Empty;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionVoteLeave
        });
    }

    private void OnSpinAnimationFinished()
    {
        var state = DawnStarRouletteSession.CurrentState;
        RefreshControls(state, LocalPlayer(state));
        TryPlayRewardEffect(state);
    }

    private void OnSpinStarted()
    {
        AudioManager.PlaySound(AudioManager.ResolveAudioPath("dawn_star_spin.wav"), 1f);
    }

    /// <summary>旋转动画停稳后，本地玩家若有奖励筹码：播放筹码飞行特效与获得金币音效（每次旋转一次）。</summary>
    private void TryPlayRewardEffect(DawnStarRouletteState? state)
    {
        if (state == null || state.SessionEnded || state.Phase != DawnStarRouletteRules.PhaseBetting) return;
        if (_board.IsSpinAnimating) return;
        if (state.LastSpinId <= 0 || state.LastSpinId == _lastRewardEffectSpinId) return;
        var local = LocalPlayer(state);
        if (local == null) return;
        _lastRewardEffectSpinId = state.LastSpinId;
        if (local.LastSpinReward <= 0) return;
        var color = new Color(local.ColorR, local.ColorG, local.ColorB);
        _board.PlayRewardEffect(local.LastSpinReward, color, new Vector2(1616f, 128f));
        ShowRewardPopup(local.LastSpinReward);
        var sfx = local.LastSpinReward >= 100
            ? "event:/sfx/ui/gold/gold_3"
            : local.LastSpinReward > 30
                ? "event:/sfx/ui/gold/gold_2"
                : "event:/sfx/ui/gold/gold_1";
        SfxCmd.Play(sfx);
    }

    private void ShowRewardPopup(int reward)
    {
        if (_rewardPopup != null && IsInstanceValid(_rewardPopup))
            _rewardPopup.QueueFree();
        var popup = new Label
        {
            Text = LocFormat("reward_popup", reward),
            Position = new Vector2(1480, 98),
            Size = new Vector2(300, 44),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
            Modulate = new Color(1, 1, 1, 0)
        };
        popup.AddThemeFontSizeOverride("font_size", 30);
        popup.AddThemeColorOverride("font_color", GoldBright);
        popup.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        popup.AddThemeConstantOverride("outline_size", 5);
        _stage.AddChild(popup);
        _rewardPopup = popup;
        var tween = popup.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(popup, "modulate:a", 1.0, 0.12);
        tween.TweenProperty(popup, "position:y", 70.0, 0.7)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.Chain().TweenProperty(popup, "modulate:a", 0.0, 0.3);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(popup)) popup.QueueFree();
        }));
    }

    private void HideExitModal()
    {
        _modalOpen = false;
        if (IsInstanceValid(_modalBackdrop)) _modalBackdrop.Visible = false;
        if (IsInstanceValid(_modalPanel)) _modalPanel.Visible = false;
    }

    private void RefreshExitModal(DawnStarRouletteState state, DawnStarPlayerState local)
    {
        var chipsValue = HeldChipValue(local);
        var available = local.Cash + chipsValue;
        var canExchange = available >= local.Debt;
        _btnExitExchange.Disabled = !canExchange;
        if (canExchange)
        {
            var net = available - local.Debt;
            _exitExchangeDesc.Text = local.Debt > 0
                ? LocFormat("exit_exchange_desc_with_debt", net, local.Debt)
                : LocFormat("exit_exchange_desc", chipsValue);
        }
        else
        {
            _exitExchangeDesc.Text = Loc("exit_exchange_locked");
        }
        _exitExchangeDesc.AddThemeColorOverride("default_color", canExchange ? Mint : TextDim);

        var chance = DawnStarRouletteRules.EscapeChancePercent(local.Debt);
        var damage = DawnStarRouletteRules.EscapeDamagePercent(local.Debt);
        _exitEscapeDesc.Text = LocFormat("escape_desc", chance, damage);
    }

    private void OnExitExchangePressed()
    {
        var state = DawnStarRouletteSession.CurrentState;
        var local = LocalPlayer(state);
        if (state == null || local == null) return;
        if (state.SessionEnded || state.Phase != DawnStarRouletteRules.PhaseSettling
            || local.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        if (local.Cash + HeldChipValue(local) < local.Debt) return;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionExitExchange
        });
    }

    private void OnExitEscapePressed()
    {
        var state = DawnStarRouletteSession.CurrentState;
        var local = LocalPlayer(state);
        if (state == null || local == null) return;
        if (state.SessionEnded || state.Phase != DawnStarRouletteRules.PhaseSettling
            || local.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        DawnStarRouletteSession.SendAction(new DawnStarRouletteAction
        {
            Kind = DawnStarRouletteRules.ActionExitEscape
        });
    }
}
