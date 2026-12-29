using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.NetMessage;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.DawnStar;

public sealed class DawnStarChipState
{
    public int Id { get; set; }
    public ulong OwnerNetId { get; set; }
    public int Value { get; set; }
    public string BetId { get; set; } = string.Empty;
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
}

public sealed class DawnStarPlayerState
{
    public ulong NetId { get; set; }
    public string Name { get; set; } = string.Empty;
    public float ColorR { get; set; } = 1f;
    public float ColorG { get; set; } = 1f;
    public float ColorB { get; set; } = 1f;
    public int StartingGold { get; set; }
    public int Cash { get; set; }
    public int Debt { get; set; }
    public int HandSmall { get; set; }
    public int HandBig { get; set; }
    public int LastSpinReward { get; set; }
    public bool VotedSpin { get; set; }
    public bool VotedLeave { get; set; }
    public int ExitChoice { get; set; }
    public int Outcome { get; set; }
    public int Payout { get; set; }
    public int EscapeChance { get; set; }
    public int EscapeDamagePercent { get; set; }
}

public sealed class DawnStarRouletteState
{
    public int SnapshotId { get; set; }
    public int RoundId { get; set; }
    public int Phase { get; set; } = DawnStarRouletteRules.PhaseBetting;
    public int LastResult { get; set; } = -1;
    public int LastSpinId { get; set; }
    public bool SessionEnded { get; set; }
    public List<DawnStarPlayerState> Players { get; set; } = new();
    public List<DawnStarChipState> Chips { get; set; } = new();
    public int NextChipId { get; set; } = 1;
}

public sealed class DawnStarRouletteAction
{
    public int Kind { get; set; }
    public int Denom { get; set; }
    public string BetId { get; set; } = string.Empty;
    public int Principal { get; set; }
}

/// <summary>
///     黎明之星·黑红轮盘赌的联机状态机。房主权威；客户端只发操作请求、接收完整快照。
///     筹码只在离开游戏结算时兑换为金币；牌桌上的现金为局内账本，欠款只来自 TGW 商店贷款。
/// </summary>
public static class DawnStarRouletteSession
{
    private static INetGameService? _net;
    private static INetGameService? _registeredNet;
    private static Random _hostRng = new();
    private static DawnStarRouletteState? _state;
    private static TaskCompletionSource<bool>? _sessionTcs;
    private static bool _sessionActive;
    private static Dictionary<ulong, PlayerRoundBase>? _roundBase;

    public static event Action? StateChanged;

    public static DawnStarRouletteState? CurrentState => _state;

    public static bool IsHost => _net == null || _net.Type is NetGameType.Singleplayer or NetGameType.Host;

    public static ulong LocalNetId
    {
        get
        {
            if (_net != null) return _net.NetId;
            try
            {
                var state = RunManager.Instance?.DebugOnlyGetState();
                return state?.Players.FirstOrDefault()?.NetId ?? 0;
            }
            catch
            {
                return 0;
            }
        }
    }

    /// <summary>由 Entry 在 RunStarted 调用：重置本局状态并注册消息处理器。</summary>
    public static void Init(INetGameService? net)
    {
        _net = net;
        _state = null;
        _sessionTcs = null;
        _sessionActive = false;
        _roundBase = null;
        if (net != null && !ReferenceEquals(_registeredNet, net))
        {
            _registeredNet = net;
            net.RegisterMessageHandler(
                new MessageHandlerDelegate<DawnStarRouletteActionMessage>(OnActionMessage));
            net.RegisterMessageHandler(
                new MessageHandlerDelegate<DawnStarRouletteStateMessage>(OnStateMessage));
        }
    }

    public static DawnStarPlayerState? GetPlayer(ulong netId)
        => _state?.Players.FirstOrDefault(p => p.NetId == netId);

    public static Task EnsureSessionAsync(IRunState runState)
    {
        if (_sessionTcs == null)
        {
            _sessionTcs = new TaskCompletionSource<bool>();
            _sessionActive = true;
            if (IsHost)
                StartHostSession(runState);
            else if (_state?.SessionEnded == true)
                _sessionTcs.TrySetResult(true);
        }
        else if (_sessionTcs.Task.IsCompleted)
        {
            // 同一局内再次进入轮盘赌（或上一局事件结束后又出现）：开启全新会话。
            _sessionTcs = new TaskCompletionSource<bool>();
            _sessionActive = true;
            _state = null;
            _roundBase = null;
            if (IsHost)
                StartHostSession(runState);
        }
        return _sessionTcs.Task;
    }

    public static void SendAction(DawnStarRouletteAction action)
    {
        if (!_sessionActive || _state == null || _state.SessionEnded) return;
        if (IsHost)
        {
            HostApplyAction(LocalNetId, action);
            return;
        }
        _net?.SendMessage(new DawnStarRouletteActionMessage
        {
            Payload = JsonSerializer.Serialize(action)
        });
    }

    private static void StartHostSession(IRunState runState)
    {
        if (_state != null) return;
        _hostRng = new Random(unchecked((int)(DateTime.UtcNow.Ticks ^ (long)LocalNetId)));
        var st = new DawnStarRouletteState();
        foreach (var player in runState.Players)
        {
            var name = player.Character.Title.GetFormattedText();
            try
            {
                if (_net != null)
                {
                    var platformName = PlatformUtil.GetPlayerNameRaw(_net.Platform, player.NetId);
                    if (!string.IsNullOrWhiteSpace(platformName)) name = platformName;
                }
            }
            catch
            {
                // 保留角色标题作为昵称回退
            }

            var color = player.Character.MapDrawingColor;
            st.Players.Add(new DawnStarPlayerState
            {
                NetId = player.NetId,
                Name = name,
                ColorR = color.R,
                ColorG = color.G,
                ColorB = color.B,
                StartingGold = player.Gold,
                Cash = player.Gold,
                Debt = player.GetRelic<TgwCard>()?.Debt ?? 0
            });
        }
        _state = st;
        _roundBase = CaptureBase(st);
        DawnStarTelemetry.BeginSession(runState, st);
        BroadcastState();
    }

    private static void BroadcastState()
    {
        if (_state == null) return;
        _state.SnapshotId++;
        if (_net != null && _net.Type == NetGameType.Host)
        {
            _net.SendMessage(new DawnStarRouletteStateMessage
            {
                Payload = JsonSerializer.Serialize(_state)
            });
        }
        StateChanged?.Invoke();
    }

    private static void OnStateMessage(DawnStarRouletteStateMessage msg, ulong senderId)
    {
        if (IsHost) return;
        try
        {
            var st = JsonSerializer.Deserialize<DawnStarRouletteState>(msg.Payload);
            if (st == null) return;
            _state = st;
            if (st.SessionEnded) _sessionActive = false;
            StateChanged?.Invoke();
            if (st.SessionEnded)
                _sessionTcs?.TrySetResult(true);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStar] state deserialize failed: {ex.Message}");
        }
    }

    private static void OnActionMessage(DawnStarRouletteActionMessage msg, ulong senderId)
    {
        if (!IsHost || !_sessionActive || _state == null || _state.SessionEnded) return;
        if (_state.Players.All(p => p.NetId != senderId)) return;
        try
        {
            var action = JsonSerializer.Deserialize<DawnStarRouletteAction>(msg.Payload);
            if (action != null) HostApplyAction(senderId, action);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStar] action deserialize failed: {ex.Message}");
        }
    }

    private static void HostApplyAction(ulong senderId, DawnStarRouletteAction action)
    {
        if (!IsHost || !_sessionActive || _state == null || _state.SessionEnded) return;
        var player = _state.Players.FirstOrDefault(p => p.NetId == senderId);
        if (player == null) return;

        switch (action.Kind)
        {
            case DawnStarRouletteRules.ActionPlace:
                if (action.Denom is DawnStarRouletteRules.SmallChip or DawnStarRouletteRules.BigChip)
                    HostPlaceChip(player, action.Denom, action.BetId);
                break;
            case DawnStarRouletteRules.ActionAllIn:
                HostAllIn(player, action.BetId);
                break;
            case DawnStarRouletteRules.ActionReset:
                HostReset(senderId);
                break;
            case DawnStarRouletteRules.ActionVoteSpin:
                HostVoteSpin(player);
                break;
            case DawnStarRouletteRules.ActionVoteLeave:
                HostVoteLeave(player);
                break;
            case DawnStarRouletteRules.ActionExitExchange:
                HostChooseExit(player, true);
                break;
            case DawnStarRouletteRules.ActionExitEscape:
                HostChooseExit(player, false);
                break;
            case DawnStarRouletteRules.ActionBorrow:
                HostApplyBorrow(player, action.Principal);
                break;
        }
    }

    private static bool CanBet(DawnStarPlayerState player, string betId)
    {
        return _state != null
               && !_state.SessionEnded
               && _state.Phase == DawnStarRouletteRules.PhaseBetting
               && player.ExitChoice == DawnStarRouletteRules.ExitNone
               && DawnStarRouletteRules.IsValidBetId(betId);
    }

    private static void HostPlaceChip(DawnStarPlayerState player, int denom, string betId)
    {
        if (!CanBet(player, betId)) return;
        var usedHandChip = false;
        if (denom == DawnStarRouletteRules.BigChip && player.HandBig > 0)
        {
            player.HandBig--;
            usedHandChip = true;
        }
        else if (denom == DawnStarRouletteRules.SmallChip && player.HandSmall > 0)
        {
            player.HandSmall--;
            usedHandChip = true;
        }

        if (!usedHandChip)
        {
            if (player.Cash >= denom)
                player.Cash -= denom;
            else
                return; // 现金不足且无手牌筹码：不再自动借欠款，由 TGW 贷款按钮办理。
        }
        AddChip(_state!, null, player.NetId, denom, betId);
        BroadcastState();
    }

    /// <summary>
    ///     客户端已通过 TgwLoanService 办理商店贷款（TgwCard 加真实欠款并发放金币），
    ///     此处在房主状态里把本金计入可下注现金并同步 TgwCard 欠款镜像；不动其他账本。
    /// </summary>
    private static void HostApplyBorrow(DawnStarPlayerState player, int principal)
    {
        if (_state == null || _state.SessionEnded) return;
        if (_state.Phase != DawnStarRouletteRules.PhaseBetting) return;
        if (player.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        if (player.Debt > 0) return; // 欠款未清前不能再次贷款（与 TgwCard.CanLoan 一致）
        if (!TgwLoanService.IsSupportedPrincipal(principal)) return;
        var debt = TgwLoanService.GetLoanDebt(principal);
        player.Cash += principal;
        player.Debt = debt;
        // 贷款本金不属于本轮下注，重置时不能把它退掉。
        if (_roundBase != null && _roundBase.TryGetValue(player.NetId, out var roundBase))
            roundBase.Cash += principal;
        DawnStarTelemetry.RecordBorrow(player.NetId, principal);
        BroadcastState();
    }

    private static void HostAllIn(DawnStarPlayerState player, string betId)
    {
        if (!CanBet(player, betId)) return;
        // All in：先押上手里全部 50/5 筹码，再把可用现金贪心换成 50/5 筹码（余数<5 留现金），不借债。
        var handBig = player.HandBig;
        var handSmall = player.HandSmall;
        var cashBig = player.Cash / DawnStarRouletteRules.BigChip;
        var cashRemainder = player.Cash % DawnStarRouletteRules.BigChip;
        var cashSmall = cashRemainder / DawnStarRouletteRules.SmallChip;
        if (handBig + handSmall + cashBig + cashSmall <= 0) return;

        player.HandBig = 0;
        player.HandSmall = 0;
        var spent = cashBig * DawnStarRouletteRules.BigChip + cashSmall * DawnStarRouletteRules.SmallChip;
        player.Cash -= spent;
        for (var i = 0; i < handBig; i++)
            AddChip(_state!, null, player.NetId, DawnStarRouletteRules.BigChip, betId);
        for (var i = 0; i < handSmall; i++)
            AddChip(_state!, null, player.NetId, DawnStarRouletteRules.SmallChip, betId);
        for (var i = 0; i < cashBig; i++)
            AddChip(_state!, null, player.NetId, DawnStarRouletteRules.BigChip, betId);
        for (var i = 0; i < cashSmall; i++)
            AddChip(_state!, null, player.NetId, DawnStarRouletteRules.SmallChip, betId);
        DawnStarTelemetry.RecordAllIn(player.NetId);
        BroadcastState();
    }

    private static void AddChip(
        DawnStarRouletteState state,
        List<DawnStarChipState>? target,
        ulong ownerNetId,
        int value,
        string betId)
    {
        (target ?? state.Chips).Add(new DawnStarChipState
        {
            Id = state.NextChipId++,
            OwnerNetId = ownerNetId,
            Value = value,
            BetId = betId,
            OffsetX = (float)(_hostRng.NextDouble() * 1.8 - 0.9),
            OffsetY = (float)(_hostRng.NextDouble() * 1.8 - 0.9)
        });
    }

    /// <summary>只回退点击“重置”的玩家自己的本轮下注与筹码，不影响他人，也不清投票。</summary>
    private static void HostReset(ulong senderId)
    {
        if (_state == null || _roundBase == null || _state.SessionEnded) return;
        if (_state.Phase != DawnStarRouletteRules.PhaseBetting) return;
        var player = _state.Players.FirstOrDefault(p => p.NetId == senderId);
        if (player == null || player.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        if (!_roundBase.TryGetValue(player.NetId, out var roundBase)) return;

        player.Cash = roundBase.Cash;
        player.HandSmall = roundBase.HandSmall;
        player.HandBig = roundBase.HandBig;
        _state.Chips.RemoveAll(c => c.OwnerNetId == player.NetId);
        DawnStarTelemetry.RecordReset(senderId);
        BroadcastState();
    }

    /// <summary>开始旋转投票可反复点击：已投则取消；再次点亮时同时取消同玩家的离开票。</summary>
    private static void HostVoteSpin(DawnStarPlayerState player)
    {
        if (_state == null || _state.SessionEnded) return;
        if (_state.Phase != DawnStarRouletteRules.PhaseBetting) return;
        if (player.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        if (player.VotedSpin)
        {
            player.VotedSpin = false;
            BroadcastState();
            return;
        }
        player.VotedSpin = true;
        player.VotedLeave = false;
        if (!TryStartSpinOnHost())
            BroadcastState();
    }

    /// <summary>离开与旋转一样是全员投票；再次点击可取消。所有玩家投离开后进入个人结算阶段。</summary>
    private static void HostVoteLeave(DawnStarPlayerState player)
    {
        if (_state == null || _state.SessionEnded) return;
        if (_state.Phase != DawnStarRouletteRules.PhaseBetting) return;
        if (player.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        if (player.VotedLeave)
        {
            player.VotedLeave = false;
            BroadcastState();
            return;
        }
        player.VotedLeave = true;
        player.VotedSpin = false;
        if (_state.Players.Count > 0 && _state.Players.All(p => p.VotedLeave))
        {
            // 同意离开即视作本轮未开转：把桌面筹码收回各玩家手里，再进入个人离开结算。
            foreach (var chip in _state.Chips)
            {
                var owner = _state.Players.FirstOrDefault(p => p.NetId == chip.OwnerNetId);
                if (owner == null) continue;
                if (chip.Value == DawnStarRouletteRules.BigChip) owner.HandBig++;
                else if (chip.Value == DawnStarRouletteRules.SmallChip) owner.HandSmall++;
            }
            _state.Chips.Clear();
            _state.Phase = DawnStarRouletteRules.PhaseSettling;
            foreach (var p in _state.Players)
            {
                p.VotedSpin = false;
                p.VotedLeave = false;
            }
            BroadcastState();
            return;
        }
        BroadcastState();
    }

    private static bool TryStartSpinOnHost()
    {
        if (_state == null || _state.Phase != DawnStarRouletteRules.PhaseBetting) return false;
        if (_state.Players.Count == 0 || _state.Players.Any(p => !p.VotedSpin)) return false;
        StartSpinOnHost();
        return true;
    }

    private static void StartSpinOnHost()
    {
        var st = _state!;
        var result = _hostRng.Next(37);
        // 旋转播放期间保留桌面筹码与下注预览；结算统一在动画结束的 HostFinishSpin 执行。
        st.LastResult = result;
        st.LastSpinId++;
        st.Phase = DawnStarRouletteRules.PhaseSpinning;
        foreach (var p in st.Players)
        {
            p.VotedSpin = false;
            p.VotedLeave = false;
            p.LastSpinReward = 0;
        }
        var spinId = st.LastSpinId;
        BroadcastState();
        ScheduleFinishSpin(spinId);
    }

    private static void ScheduleFinishSpin(int spinId)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree == null)
        {
            HostFinishSpin(spinId);
            return;
        }
        var timer = tree.CreateTimer(DawnStarRouletteRules.SpinAnimationSeconds);
        timer.Timeout += () => HostFinishSpin(spinId);
    }

    private static void HostFinishSpin(int spinId)
    {
        if (!IsHost || !_sessionActive || _state == null || _state.SessionEnded) return;
        if (_state.Phase != DawnStarRouletteRules.PhaseSpinning || _state.LastSpinId != spinId) return;
        var st = _state;
        foreach (var player in st.Players)
            player.LastSpinReward = 0;
        // 一轮结束：所有桌面筹码清空；中奖筹码按赔率换成 50/5 筹码进入玩家手里，未中筹码消失。
        foreach (var chip in st.Chips)
        {
            var mult = DawnStarRouletteRules.GetPayoutMultiplier(chip.BetId, st.LastResult);
            if (mult <= 0) continue;
            var owner = st.Players.FirstOrDefault(p => p.NetId == chip.OwnerNetId);
            if (owner == null) continue;
            var total = chip.Value * mult;
            AddHandChips(owner, total);
            owner.LastSpinReward += total;
        }
        DawnStarTelemetry.RecordSpinResolved(st);
        st.Chips.Clear();
        st.Phase = DawnStarRouletteRules.PhaseBetting;
        st.RoundId++;
        foreach (var player in st.Players)
        {
            player.VotedSpin = false;
            player.VotedLeave = false;
        }
        _roundBase = CaptureBase(st);
        BroadcastState();
    }

    /// <summary>把筹码面值按 50/5 贪心放进玩家手里（未下注的持有筹码，退出时才兑换）。</summary>
    private static void AddHandChips(DawnStarPlayerState player, int total)
    {
        if (total <= 0) return;
        player.HandBig += total / DawnStarRouletteRules.BigChip;
        player.HandSmall += (total % DawnStarRouletteRules.BigChip) / DawnStarRouletteRules.SmallChip;
    }

    /// <summary>全员同意离开后的个人结算选项：只看当前处于 Settling 阶段；本金币在退出时才写入。</summary>
    private static void HostChooseExit(DawnStarPlayerState player, bool exchange)
    {
        if (_state == null || _state.SessionEnded) return;
        if (_state.Phase != DawnStarRouletteRules.PhaseSettling) return;
        if (player.ExitChoice != DawnStarRouletteRules.ExitNone) return;
        var chipsValue = player.HandBig * DawnStarRouletteRules.BigChip
                         + player.HandSmall * DawnStarRouletteRules.SmallChip;
        if (exchange)
        {
            // 可用资金=未花现金+手牌筹码；足以偿还 TGW 欠款才可「兑换筹码离开」。
            if (player.Cash + chipsValue < player.Debt) return;
            player.ExitChoice = DawnStarRouletteRules.ExitExchange;
            player.Outcome = DawnStarRouletteRules.OutcomeExchange;
            // 结算口径与原规则一致：Payout=筹码面值-欠款，事件端用 Cash+Payout；欠款从可用资金中直接还清。
            player.Payout = chipsValue - player.Debt;
            player.Debt = 0;
        }
        else
        {
            player.ExitChoice = DawnStarRouletteRules.ExitEscape;
            player.EscapeChance = DawnStarRouletteRules.EscapeChancePercent(player.Debt);
            player.EscapeDamagePercent = DawnStarRouletteRules.EscapeDamagePercent(player.Debt);
            var caught = player.EscapeChance > 0 && _hostRng.Next(100) < player.EscapeChance;
            player.Outcome = caught
                ? DawnStarRouletteRules.OutcomeEscapeCaught
                : DawnStarRouletteRules.OutcomeEscapeSafe;
        }
        DawnStarTelemetry.RecordExitChoice(player);
        // 兑换或偷溜后这些持有筹码离手（已折算进 Payout 或随偷溜失去）。
        player.HandBig = 0;
        player.HandSmall = 0;
        if (_state.Players.All(p => p.ExitChoice != DawnStarRouletteRules.ExitNone))
        {
            _state.Phase = DawnStarRouletteRules.PhaseEnded;
            _state.SessionEnded = true;
            _sessionActive = false;
            DawnStarTelemetry.FinishSession(_state);
            BroadcastState();
            _sessionTcs?.TrySetResult(true);
            return;
        }
        BroadcastState();
    }

    private static Dictionary<ulong, PlayerRoundBase> CaptureBase(DawnStarRouletteState state)
    {
        var bases = new Dictionary<ulong, PlayerRoundBase>();
        foreach (var p in state.Players)
        {
            bases[p.NetId] = new PlayerRoundBase
            {
                Cash = p.Cash,
                HandSmall = p.HandSmall,
                HandBig = p.HandBig
            };
        }
        return bases;
    }

    private sealed class PlayerRoundBase
    {
        public int Cash { get; set; }
        public int HandSmall { get; set; }
        public int HandBig { get; set; }
    }
}
