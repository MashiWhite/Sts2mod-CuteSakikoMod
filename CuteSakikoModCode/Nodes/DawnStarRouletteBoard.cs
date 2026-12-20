using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Systems.DawnStar;
using Godot;

namespace CuteSakikoMod.CuteSakikoModCode.Nodes;

/// <summary>
///     黎明之星轮盘赌的赌桌与轮盘自绘控件（1920×1080 设计坐标，由父级 stage 统一缩放）。
///     低刺激配色：深蓝灰底、暗酒红/炭黑/墨绿、暖金文字与高亮框。
/// </summary>
public partial class DawnStarRouletteBoard : Control
{
    private const float DesignWidth = 1920f;
    private const float DesignHeight = 1080f;
    private const float WheelX = 642f;
    private const float WheelY = 286f;
    private const float WheelRim = 226f;
    private const float WheelSectorR = 211f;
    private const float WheelHubR = 136f;
    private const float ChipDiameter = 42f;
    private const float BallOrbitR = 217.5f;
    private const float BallPocketR = 196f;
    private const float SpinOrbitSeconds = 2.75f;
    private const float SpinDropSeconds = 0.65f;
    private const float BallOrbitTurns = 7f;

    private const float X0 = 100f;
    private const float Y0 = 630f;
    private const float ZeroW = 58f;
    private const float NumW = 80f;
    private const float ColW = 66f;
    private const float RowH = 72f;
    private const float DozenH = 48f;
    private const float EvenH = 48f;

    private static readonly Color BgPanel = new("#101a28");
    private static readonly Color BgPanelBorder = new("#2c4059");
    private static readonly Color TableBg = new("#0b131f");
    private static readonly Color TableBorder = new("#756044");
    private static readonly Color CellRed = new("#7c2d42");
    private static readonly Color CellRedHover = new("#963950");
    private static readonly Color CellBlack = new("#172130");
    private static readonly Color CellBlackHover = new("#223148");
    private static readonly Color CellGreen = new("#1b634f");
    private static readonly Color CellGreenHover = new("#247960");
    private static readonly Color CellNeutral = new("#203047");
    private static readonly Color CellNeutralHover = new("#2b4260");
    private static readonly Color TextMain = new("#f3e8d2");
    private static readonly Color TextDim = new("#b8c2cf");
    private static readonly Color Gold = new("#d7b26a");
    private static readonly Color GoldBright = new("#ffe29a");
    private static readonly Color PanelDark = new("#0c1420");

    private readonly struct Cell
    {
        public readonly string Id;
        public readonly Rect2 Rect;
        public readonly Color Normal;
        public readonly Color Hover;
        public readonly string Kind;
        public readonly int Number;

        public Cell(string id, Rect2 rect, Color normal, Color hover, string kind, int number = -1)
        {
            Id = id;
            Rect = rect;
            Normal = normal;
            Hover = hover;
            Kind = kind;
            Number = number;
        }
    }

    private readonly List<Cell> _cells = new();
    private readonly Dictionary<string, Cell> _cellsById = new();
    private readonly Dictionary<ulong, Texture2D> _tintedRings = new();

    private Texture2D? _baseTex;
    private Texture2D? _ringTex;
    private Texture2D? _whiteRingTex;
    private Texture2D? _digit5Tex;
    private Texture2D? _digit50Tex;

    private double _spinStartMsec;
    private float _spinStartAngle;
    private float _spinEndAngle;
    private bool _animatingSpin;
    private int _lastSeenSpin;
    private int _animationSpinId;
    private float _wheelAngle;
    private bool _texturesTried;
    private float _ballAngle = -Mathf.Pi / 2f;
    private float _ballRadius = BallOrbitR;
    private float _dropProgress;

    private struct RewardParticle
    {
        public Vector2 Start;
        public Vector2 C1;
        public Vector2 C2;
        public Vector2 End;
        public float Delay;
        public float Duration;
        public int Value;
        public Color Color;
    }

    private readonly List<RewardParticle> _rewardParticles = new();
    private double _rewardStartMsec;
    private bool _rewardEffectActive;
    private int _rewardTotal;

    public DawnStarRouletteState? State { get; private set; }
    public string SelectedBetId { get; set; } = string.Empty;
    public System.Action<string>? BetSelected;
    public System.Action? SpinAnimationFinished;
    public System.Action? SpinStarted;
    public System.Func<string, string> Localize { get; set; } = key => key;

    public bool IsSpinAnimating => _animatingSpin;

    public override void _Ready()
    {
        Position = Vector2.Zero;
        Size = new Vector2(DesignWidth, DesignHeight);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        FocusMode = FocusModeEnum.None;
        SetProcess(false);
        BuildCells();
    }

    public void ApplyState(DawnStarRouletteState? state)
    {
        var newSpin = state != null
                      && state.LastSpinId > 0
                      && state.LastSpinId != _lastSeenSpin
                      && state.LastSpinId != _animationSpinId;
        State = state;
        if (state == null)
        {
            _animatingSpin = false;
            _rewardEffectActive = false;
            _rewardParticles.Clear();
            _lastSeenSpin = 0;
            _ballAngle = -Mathf.Pi / 2f;
            _ballRadius = BallOrbitR;
            _dropProgress = 0f;
            UpdateProcessing();
            QueueRedraw();
            return;
        }

        if (newSpin)
        {
            _lastSeenSpin = state.LastSpinId;
            if (state.Phase == DawnStarRouletteRules.PhaseSpinning)
                BeginSpinAnimation(state.LastSpinId, state.LastResult);
            else
                SnapWheelToResult(state.LastResult);
        }
        else if (!_animatingSpin && state.LastResult >= 0 && state.LastSpinId > 0 && _lastSeenSpin == 0)
        {
            _lastSeenSpin = state.LastSpinId;
            SnapWheelToResult(state.LastResult);
        }
        UpdateProcessing();
        QueueRedraw();
    }

    private void UpdateProcessing()
    {
        SetProcess(_animatingSpin || _rewardEffectActive);
    }

    private void SnapWheelToResult(int result)
    {
        var idx = DawnStarRouletteRules.WheelIndex(result);
        var step = Mathf.Tau / DawnStarRouletteRules.WheelOrder.Length;
        _wheelAngle = -(idx + 0.5f) * step;
        _animatingSpin = false;
        _ballAngle = -Mathf.Pi / 2f;
        _ballRadius = BallPocketR;
        _dropProgress = 1f;
        UpdateProcessing();
    }

    private void BeginSpinAnimation(int spinId, int result)
    {
        _rewardEffectActive = false;
        _rewardParticles.Clear();
        var idx = DawnStarRouletteRules.WheelIndex(result);
        var step = Mathf.Tau / DawnStarRouletteRules.WheelOrder.Length;
        var targetNorm = -(idx + 0.5f) * step;
        var curNorm = Mathf.PosMod(_wheelAngle, Mathf.Tau);
        var delta = Mathf.PosMod(targetNorm - curNorm, Mathf.Tau) + Mathf.Tau * 6f;
        _spinStartAngle = _wheelAngle;
        _spinEndAngle = _wheelAngle + delta;
        _spinStartMsec = Time.GetTicksMsec();
        _ballAngle = -Mathf.Pi / 2f;
        _ballRadius = BallOrbitR;
        _dropProgress = 0f;
        _animatingSpin = true;
        _animationSpinId = spinId;
        UpdateProcessing();
        SpinStarted?.Invoke();
    }

    public override void _Process(double delta)
    {
        var now = Time.GetTicksMsec();
        var redraw = false;
        var spinFinishedNow = false;

        if (_animatingSpin)
        {
            var elapsed = (now - _spinStartMsec) / 1000.0;
            if (elapsed < SpinOrbitSeconds)
            {
                var t = Mathf.Clamp((float)(elapsed / SpinOrbitSeconds), 0f, 1f);
                var eased = 1f - Mathf.Pow(1f - t, 3f);
                _wheelAngle = Mathf.Lerp(_spinStartAngle, _spinEndAngle, eased);
                // 小球在外边框上逆着轮盘方向滚动。
                _ballAngle = -Mathf.Pi / 2f - Mathf.Tau * BallOrbitTurns * eased;
                _ballRadius = BallOrbitR;
                _dropProgress = 0f;
            }
            else
            {
                _wheelAngle = _spinEndAngle;
                _ballAngle = -Mathf.Pi / 2f;
                var p = Mathf.Clamp((float)((elapsed - SpinOrbitSeconds) / SpinDropSeconds), 0f, 1f);
                var eased = 1f - Mathf.Pow(1f - p, 3f);
                _dropProgress = p;
                _ballRadius = Mathf.Lerp(BallOrbitR, BallPocketR, eased);
                if (p >= 1f)
                {
                    _ballRadius = BallPocketR;
                    _animatingSpin = false;
                    spinFinishedNow = true;
                }
            }
            redraw = true;
        }

        if (spinFinishedNow)
            SpinAnimationFinished?.Invoke();

        if (_rewardEffectActive)
        {
            var age = (now - _rewardStartMsec) / 1000.0;
            if (age > 1.8)
                _rewardEffectActive = false;
            else
                redraw = true;
        }

        if (redraw) QueueRedraw();
        SetProcess(_animatingSpin || _rewardEffectActive);
    }

    /// <summary>获得奖励筹码时：筹码从轮盘中心沿弧线飞向右侧信息框，并显示 +N 筹码浮动提示。</summary>
    public void PlayRewardEffect(int rewardValue, Color ownerColor, Vector2? target = null)
    {
        if (rewardValue <= 0) return;
        _rewardParticles.Clear();
        _rewardStartMsec = Time.GetTicksMsec();
        _rewardTotal = rewardValue;
        _rewardEffectActive = true;

        var values = new List<int>();
        var bigCount = rewardValue / DawnStarRouletteRules.BigChip;
        var remainder = rewardValue % DawnStarRouletteRules.BigChip;
        var smallCount = remainder / DawnStarRouletteRules.SmallChip;
        for (var i = 0; i < Math.Min(bigCount, 4); i++) values.Add(DawnStarRouletteRules.BigChip);
        for (var i = 0; i < Math.Min(smallCount, 6); i++) values.Add(DawnStarRouletteRules.SmallChip);
        if (values.Count == 0) values.Add(DawnStarRouletteRules.SmallChip);

        var rng = new Random(((rewardValue * 31) ^ (int)(Time.GetTicksMsec() & 0x7fffffffUL)) & 0x7fffffff);
        var endBase = target ?? new Vector2(1620f, 124f);
        for (var i = 0; i < values.Count; i++)
        {
            var start = new Vector2(
                WheelX + (float)(rng.NextDouble() * 120 - 60),
                WheelY + (float)(rng.NextDouble() * 100 - 50));
            var end = endBase + new Vector2(
                (float)(rng.NextDouble() * 150 - 75),
                (float)(rng.NextDouble() * 22 - 11));
            var c1 = start + new Vector2(
                (float)(rng.NextDouble() * 200 - 100),
                -140f + (float)(rng.NextDouble() * 50 - 25));
            var c2 = end + new Vector2(
                -190f + (float)(rng.NextDouble() * 60 - 30),
                150f + (float)(rng.NextDouble() * 50 - 25));
            _rewardParticles.Add(new RewardParticle
            {
                Start = start,
                C1 = c1,
                C2 = c2,
                End = end,
                Delay = i * 0.055f,
                Duration = 0.78f,
                Value = values[i],
                Color = ownerColor
            });
        }
        SetProcess(true);
        QueueRedraw();
    }

    private void BuildCells()
    {
        _cells.Clear();
        _cellsById.Clear();

        AddCell("num:0",
            new Rect2(X0, Y0, ZeroW, RowH * 3f),
            CellGreen, CellGreenHover, "number", 0);

        var numX = X0 + ZeroW;
        for (var c = 0; c < 12; c++)
        {
            var top = 3 * (c + 1);
            var middle = 3 * c + 2;
            var bottom = 3 * c + 1;
            AddNumberCell(top, new Rect2(numX + c * NumW, Y0, NumW, RowH));
            AddNumberCell(middle, new Rect2(numX + c * NumW, Y0 + RowH, NumW, RowH));
            AddNumberCell(bottom, new Rect2(numX + c * NumW, Y0 + RowH * 2f, NumW, RowH));
        }

        var colX = numX + 12 * NumW;
        for (var r = 0; r < 3; r++)
            AddCell("col" + r,
                new Rect2(colX, Y0 + r * RowH, ColW, RowH),
                CellNeutral, CellNeutralHover, "column");

        var dozenW = 12 * NumW / 3f;
        for (var i = 0; i < 3; i++)
            AddCell("dozen" + i,
                new Rect2(numX + i * dozenW, Y0 + RowH * 3f, dozenW, DozenH),
                CellNeutral, CellNeutralHover, "dozen" + i);

        var evenW = 12 * NumW / 6f;
        var evenIds = new[] { "low", "even", "red", "black", "odd", "high" };
        for (var i = 0; i < evenIds.Length; i++)
        {
            var id = evenIds[i];
            var col = id == "red" ? CellRed : id == "black" ? CellBlack : CellNeutral;
            var hover = id == "red" ? CellRedHover : id == "black" ? CellBlackHover : CellNeutralHover;
            AddCell(id,
                new Rect2(numX + i * evenW, Y0 + RowH * 3f + DozenH, evenW, EvenH),
                col, hover, "outside");
        }
    }

    private void AddNumberCell(int number, Rect2 rect)
    {
        var red = DawnStarRouletteRules.IsRed(number);
        AddCell(DawnStarRouletteRules.NumberBetId(number), rect,
            red ? CellRed : CellBlack,
            red ? CellRedHover : CellBlackHover,
            "number", number);
    }

    private void AddCell(string id, Rect2 rect, Color normal, Color hover, string kind, int number = -1)
    {
        var cell = new Cell(id, rect, normal, hover, kind, number);
        _cells.Add(cell);
        _cellsById[id] = cell;
    }

    public bool TryGetCellRect(string betId, out Rect2 rect)
    {
        if (_cellsById.TryGetValue(betId, out var cell))
        {
            rect = cell.Rect;
            return true;
        }
        rect = default;
        return false;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion)
        {
            if (!_animatingSpin) QueueRedraw();
            return;
        }
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb)
            return;
        foreach (var cell in _cells)
        {
            if (!cell.Rect.HasPoint(mb.Position)) continue;
            SelectedBetId = cell.Id;
            BetSelected?.Invoke(cell.Id);
            QueueRedraw();
            AcceptEvent();
            return;
        }
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        EnsureTextures();
        DrawPanels(font);
        DrawWheel(font);
        DrawTable(font);
        DrawChips();
        DrawRewardEffect(font);
    }

    private void EnsureTextures()
    {
        if (_texturesTried) return;
        _texturesTried = true;
        _baseTex = SafeLoad("res://CuteSakikoMod/images/ui/dawn_star/chip_base.png");
        _ringTex = SafeLoad("res://CuteSakikoMod/images/ui/dawn_star/chip_ring.png");
        _whiteRingTex = SafeLoad("res://CuteSakikoMod/images/ui/dawn_star/chip_ring_white.png");
        _digit5Tex = SafeLoad("res://CuteSakikoMod/images/ui/dawn_star/chip_digit_5.png");
        _digit50Tex = SafeLoad("res://CuteSakikoMod/images/ui/dawn_star/chip_digit_50.png");
    }

    private static Texture2D? SafeLoad(string path)
    {
        try
        {
            return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        }
        catch
        {
            return null;
        }
    }

    private static StyleBoxFlat MakeBox(Color bg, Color border, int borderWidth = 2, int radius = 18)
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

    private void DrawPanels(Font font)
    {
        DrawStyleBox(MakeBox(BgPanel, BgPanelBorder, 2, 24), new Rect2(36, 20, 1214, 1044));
        DrawStyleBox(MakeBox(PanelDark, BgPanelBorder, 2, 22), new Rect2(1284, 20, 600, 578));
        DrawStyleBox(MakeBox(PanelDark, BgPanelBorder, 2, 22), new Rect2(1284, 610, 600, 454));

        DrawString(font, new Vector2(65, 74),
            Localize("title"), HorizontalAlignment.Left, -1, 30, GoldBright);
        DrawString(font, new Vector2(65, 104),
            Localize("subtitle"), HorizontalAlignment.Left, -1, 17, TextDim);

        // 左面板下缘装饰线
        DrawLine(new Vector2(108, 1018), new Vector2(1180, 1018), new Color(Gold, 0.25f), 1.5f);
        DrawLine(new Vector2(914, 1018), new Vector2(1180, 1018), new Color(Gold, 0.55f), 2f);
    }

    private void DrawWheel(Font font)
    {
        var center = new Vector2(WheelX, WheelY);
        DrawCircle(center + new Vector2(0, 10), WheelRim + 8f, new Color(0, 0, 0, 0.35f));
        DrawCircle(center, WheelRim + 6f, new Color("#1b130d"));
        DrawCircle(center, WheelRim, new Color("#9f7a42"));
        DrawCircle(center, WheelRim - 5f, new Color("#d2ad69"));
        DrawCircle(center, WheelSectorR + 2f, new Color("#101925"));

        var count = DawnStarRouletteRules.WheelOrder.Length;
        var step = Mathf.Tau / count;
        for (var i = 0; i < count; i++)
        {
            var number = DawnStarRouletteRules.WheelOrder[i];
            var a0 = -Mathf.Pi / 2f + i * step + _wheelAngle;
            var a1 = a0 + step;
            var color = number == 0
                ? new Color("#1e7357")
                : DawnStarRouletteRules.IsRed(number)
                    ? new Color("#96374c")
                    : new Color("#1c2636");
            var points = new Vector2[7];
            points[0] = center;
            for (var k = 0; k < 6; k++)
            {
                var a = Mathf.Lerp(a0, a1, k / 5f);
                points[k + 1] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * WheelSectorR;
            }
            DrawColoredPolygon(points, color);

            // 扇区分隔线
            DrawLine(center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * WheelHubR,
                center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * WheelSectorR,
                new Color(1f, 0.91f, 0.71f, 0.28f), 1.4f, true);

            // 数字沿半径朝外摆正
            var mid = a0 + step * 0.5f;
            var pos = center + new Vector2(Mathf.Cos(mid), Mathf.Sin(mid)) * 176f;
            var text = number.ToString();
            var fontSize = 19;
            var sz = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
            DrawSetTransform(pos, mid + Mathf.Pi / 2f);
            DrawString(font, new Vector2(-sz.X * 0.5f, sz.Y * 0.28f), text,
                HorizontalAlignment.Left, -1, fontSize, TextMain);
            DrawSetTransform(Vector2.Zero, 0f);
        }

        // 数字环内外描边
        DrawArc(center, WheelSectorR - 1f, 0, Mathf.Tau, 96, new Color(1f, 0.86f, 0.59f, 0.5f), 2f, true);
        DrawCircle(center, WheelHubR + 4f, new Color("#20170f"));
        DrawCircle(center, WheelHubR, new Color("#c19a58"));
        DrawCircle(center, WheelHubR - 3f, new Color("#0f3b2e"));
        DrawCircle(center, WheelHubR - 13f, new Color("#0b2c23"));
        DrawArc(center, WheelHubR - 20f, 0, Mathf.Tau, 72, new Color(Gold, 0.55f), 1.5f, true);

        // 中央四芒星
        var star = new Vector2[8];
        var starCenter = center + new Vector2(0, -10);
        for (var i = 0; i < 8; i++)
        {
            var a = -Mathf.Pi / 2f + i * Mathf.Pi / 4f;
            var r = i % 2 == 0 ? 34f : 12f;
            star[i] = starCenter + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        DrawColoredPolygon(star, GoldBright);
        DrawCircle(starCenter, 6f, new Color("#fff5d6"));

        DrawCenteredText(font, new Rect2(WheelX - 110, WheelY + 38, 220, 30),
            Localize("hub"), 19, Gold);
        DrawCenteredText(font, new Rect2(WheelX - 130, WheelY + 64, 260, 24),
            Localize("hub_sub"), 12, new Color(TextDim, 0.85f));

        // 白色小球：静止时停在外边框顶部（不会挡数字）；旋转时外边框逆向滚动，最后落入顶部中奖号码格。
        var hasResult = State != null && State.LastSpinId > 0 && State.LastResult >= 0;
        var ballAngle = _animatingSpin ? _ballAngle : -Mathf.Pi / 2f;
        var ballRadius = _animatingSpin ? _ballRadius : (hasResult ? BallPocketR : BallOrbitR);
        var ballPos = center + new Vector2(Mathf.Cos(ballAngle), Mathf.Sin(ballAngle)) * ballRadius;
        if (_animatingSpin && _dropProgress > 0.52f)
        {
            var pulse = Mathf.Clamp((_dropProgress - 0.52f) / 0.48f, 0f, 1f);
            var pocket = center + new Vector2(0, -BallPocketR);
            DrawCircle(pocket, Mathf.Lerp(4f, 17f, pulse), new Color(GoldBright, (1f - pulse) * 0.22f));
            DrawArc(pocket, Mathf.Lerp(4f, 16f, pulse), 0, Mathf.Tau, 32,
                new Color(GoldBright, (1f - pulse) * 0.95f), 2.4f, true);
        }
        DrawCircle(ballPos + new Vector2(1.3f, 2.2f), 7.8f, new Color(0, 0, 0, 0.32f));
        DrawCircle(ballPos, 7.4f, new Color("#201a12"));
        DrawCircle(ballPos, 6.3f, new Color("#fff7e2"));
        DrawCircle(ballPos + new Vector2(-2f, -2f), 1.9f, Colors.White);

        // 顶部金指针（画在小球之上，始终指着最上方一格的落点）
        var pointer = new[]
        {
            new Vector2(WheelX - 12, WheelY - WheelRim - 14f),
            new Vector2(WheelX + 12, WheelY - WheelRim - 14f),
            new Vector2(WheelX, WheelY - WheelRim - 2f)
        };
        DrawColoredPolygon(pointer, GoldBright);
        DrawPolyline(new[] { pointer[0], pointer[2], pointer[1] }, new Color("#6e522b"), 2f, true);
    }

    private void DrawTable(Font font)
    {
        var totalW = ZeroW + 12 * NumW + ColW;
        var totalH = RowH * 3f + DozenH + EvenH;
        DrawStyleBox(MakeBox(TableBg, TableBorder, 2, 14),
            new Rect2(X0 - 10, Y0 - 10, totalW + 20, totalH + 20));

        foreach (var cell in _cells)
        {
            var hovered = cell.Rect.HasPoint(GetLocalMousePosition());
            var bg = hovered ? cell.Hover : cell.Normal;
            DrawRect(cell.Rect.Grow(-1.5f), bg, true);
            DrawRect(cell.Rect.Grow(-1.5f), new Color(1f, 0.91f, 0.75f, 0.10f), false, 1f, true);

            var text = GetCellText(cell);
            var fontSize = cell.Kind == "number"
                ? (cell.Number >= 10 ? 26 : 28)
                : cell.Id == "col0" || cell.Id == "col1" || cell.Id == "col2"
                    ? 17
                    : 21;
            DrawCenteredText(font, cell.Rect, text, fontSize, TextMain);
        }

        // 上一轮中奖选项：只有金边（旋转中不显示）。
        var showResult = State != null && State.LastSpinId > 0 && State.LastResult is >= 0 and <= 36
                         && State.Phase != DawnStarRouletteRules.PhaseSpinning && !_animatingSpin;
        if (showResult)
        {
            foreach (var cell in _cells)
            {
                if (DawnStarRouletteRules.GetPayoutMultiplier(cell.Id, State!.LastResult) <= 0) continue;
                DrawRect(cell.Rect.Grow(-5f), new Color(GoldBright, 0.95f), false, 4.5f, true);
            }
        }

        // 玩家选中区：只有白边，与中奖金边区分；始终绘制在筹码之下。
        if (!string.IsNullOrEmpty(SelectedBetId) && _cellsById.TryGetValue(SelectedBetId, out var selected))
        {
            DrawRect(selected.Rect.Grow(-1.5f), Colors.White, false, 2.5f, true);
        }

        if (showResult)
        {
            var result = State!.LastResult;
            var resultText = string.Format(CultureInfo.InvariantCulture, Localize("result_text"), result,
                DawnStarRouletteRules.IsRed(result)
                    ? Localize("color_red")
                    : result == 0
                        ? Localize("color_green")
                        : Localize("color_black"));
            DrawString(font, new Vector2(X0 + 4, Y0 + totalH + 34),
                resultText, HorizontalAlignment.Left, -1, 19, GoldBright);
        }
    }

    private string GetCellText(Cell cell)
    {
        switch (cell.Kind)
        {
            case "number": return cell.Number.ToString();
            case "column": return "2:1";
            case "dozen0": return "1-12";
            case "dozen1": return "13-24";
            case "dozen2": return "25-36";
            case "outside":
                return Localize("bet_" + cell.Id);
            default: return string.Empty;
        }
    }

    private void DrawChips()
    {
        if (State == null) return;
        foreach (var chip in State.Chips)
        {
            if (!_cellsById.TryGetValue(chip.BetId, out var cell)) continue;
            var owner = State.Players.FirstOrDefault(p => p.NetId == chip.OwnerNetId);
            var color = owner == null
                ? new Color("#d7b26a")
                : new Color(owner.ColorR, owner.ColorG, owner.ColorB);
            var radius = ChipDiameter * 0.5f;
            var marginX = Mathf.Max(0f, cell.Rect.Size.X * 0.5f - radius - 4f);
            var marginY = Mathf.Max(0f, cell.Rect.Size.Y * 0.5f - radius - 4f);
            var pos = cell.Rect.GetCenter()
                      + new Vector2(chip.OffsetX * marginX, chip.OffsetY * marginY);
            DrawChip(pos, chip.Value, color);
        }
    }

    private void DrawChip(Vector2 center, int value, Color ownerColor, float scale = 1f, float alpha = 1f)
    {
        var diameter = ChipDiameter * scale;
        var radius = diameter * 0.5f;
        var rect = new Rect2(center - new Vector2(radius, radius), new Vector2(diameter, diameter));
        var modulate = new Color(1f, 1f, 1f, alpha);

        // 轻柔投影，强化叠放层次
        DrawCircle(center + new Vector2(2.5f, 4f) * scale, radius + 1f, new Color(0, 0, 0, 0.30f * alpha));
        if (_baseTex == null || _ringTex == null || _whiteRingTex == null || _digit5Tex == null || _digit50Tex == null)
        {
            DrawCircle(center, radius, new Color(0.97f, 0.97f, 0.97f, alpha));
            DrawArc(center, radius - 3f * scale, 0, Mathf.Tau, 32, new Color(ownerColor, alpha), 6f * scale, true);
            DrawArc(center, radius - 10f * scale, 0, Mathf.Tau, 32, new Color(1f, 1f, 1f, alpha), 2f, true);
            var text = value == 50 ? "50" : "5";
            var font = GetThemeDefaultFont();
            DrawCenteredText(font, rect, text, (int)Mathf.Lerp(18f, 22f, scale), new Color(0.07f, 0.07f, 0.07f, alpha));
            return;
        }

        // 图层从下到上：白底 → 玩家色环 → 白色环 → 数字
        DrawTextureRect(_baseTex, rect, false, modulate);
        var tinted = GetTintedRing(ownerColor);
        if (tinted != null) DrawTextureRect(tinted, rect, false, modulate);
        DrawTextureRect(_whiteRingTex, rect, false, modulate);
        DrawTextureRect(value == 50 ? _digit50Tex : _digit5Tex, rect, false, modulate);
    }

    private void DrawRewardEffect(Font font)
    {
        if (!_rewardEffectActive) return;
        var elapsed = (Time.GetTicksMsec() - _rewardStartMsec) / 1000.0;
        foreach (var particle in _rewardParticles)
        {
            var t = (float)((elapsed - particle.Delay) / particle.Duration);
            if (t < 0f || t >= 1f) continue;
            var u = 1f - t;
            var pos = u * u * u * particle.Start
                      + 3f * u * u * t * particle.C1
                      + 3f * u * t * t * particle.C2
                      + t * t * t * particle.End;
            var eased = 1f - u * u * u;
            var scale = Mathf.Lerp(1.05f, 0.58f, eased);
            var alpha = t > 0.82f ? Mathf.Clamp((1f - t) / 0.18f, 0f, 1f) : 1f;
            DrawChip(pos, particle.Value, particle.Color, scale, alpha);
        }

    }

    private Texture2D? GetTintedRing(Color ownerColor)
    {
        if (_ringTex == null) return null;
        var key = (ulong)ownerColor.ToRgba32();
        if (_tintedRings.TryGetValue(key, out var cached)) return cached;
        try
        {
            var img = _ringTex.GetImage();
            if (img == null) return null;
            if (img.IsCompressed()) img.Decompress();
            img.Convert(Image.Format.Rgba8);
            var w = img.GetWidth();
            var h = img.GetHeight();
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var src = img.GetPixel(x, y);
                    if (src.A <= 0.001f) continue;
                    // 保留玩家色环的抗锯齿透明度，但把示例亮蓝替换成玩家地图画笔色。
                    var shade = Mathf.Lerp(0.86f, 1.08f, Mathf.Clamp(src.Luminance, 0f, 1f));
                    img.SetPixel(x, y, new Color(
                        Mathf.Clamp(ownerColor.R * shade, 0f, 1f),
                        Mathf.Clamp(ownerColor.G * shade, 0f, 1f),
                        Mathf.Clamp(ownerColor.B * shade, 0f, 1f),
                        src.A));
                }
            }
            var tex = ImageTexture.CreateFromImage(img);
            _tintedRings[key] = tex;
            return tex;
        }
        catch
        {
            return null;
        }
    }

    private void DrawCenteredText(Font font, Rect2 rect, string text, int fontSize, Color color)
    {
        if (string.IsNullOrEmpty(text)) return;
        var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var pos = new Vector2(
            rect.Position.X + (rect.Size.X - size.X) * 0.5f,
            rect.Position.Y + (rect.Size.Y + size.Y) * 0.5f - 3f);
        DrawString(font, pos, text, HorizontalAlignment.Left, -1, fontSize, color);
    }
}
