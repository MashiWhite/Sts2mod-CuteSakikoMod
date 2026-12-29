using System;
using System.Collections.Generic;
using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.Others.Telemetry;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.DawnStar;

/// <summary>
///     黎明之星轮盘遥测（host 端唯一的写入点，每个玩家席位各一份结果）。
///     - dawnstar.session_started：每个席位进入轮盘时（用于参与人数 / 未结束局对照）。
///     - dawnstar.bet_resolved：每次旋转结算后，每个玩家 × 下注位置一条（实际下注额 / 中奖 / 净收益）。
///     - dawnstar.player_finished：全员选完离开方式后，每个席位一条（获利率 / 借债 / 欠款 / 梭哈等汇总）。
///     全部是幂等的现场快照：重置掉的筹码、未开转就离开的筹码不计入 bet_resolved（它们没有输赢）。
/// </summary>
internal static class DawnStarTelemetry
{
    private const string EventId = CuteSakikoModTelemetry.DawnStarEventId;

    private sealed class TrackedPlayer
    {
        public string CharacterId = "";
        public string CharacterName = "";
        public int SeatIndex;
        public int Floor;
        public int StartingGold;
        public int StartingDebt;
        public int BorrowCount;
        public int BorrowPrincipalTotal;
        public int BorrowDebtAdded;
        public bool Borrowed;
        public int AllInCount;
        public bool AllInThisRound;
        public int ResetCount;
        public int BetPositions;
        public int WinningPositions;
        public int WonRounds;
        public int WageredTotal;
        public int PayoutTotal;
        public readonly HashSet<int> BetRounds = new();
        public readonly HashSet<int> AllInRounds = new();
    }

    private sealed class ExitSnapshot
    {
        public int FinalGold;
        public int DebtAtEnd;
        public string Outcome = "none";
        public int EscapeChance;
        public int EscapeDamagePercent;
    }

    private static bool _active;
    private static string _sessionId = "";
    private static int _playerCount;
    private static readonly Dictionary<ulong, TrackedPlayer> Tracked = new();
    private static readonly Dictionary<ulong, ExitSnapshot> Exits = new();

    public static void BeginSession(IRunState runState, DawnStarRouletteState state)
    {
        try
        {
            Tracked.Clear();
            Exits.Clear();
            _active = true;
            _sessionId = Guid.NewGuid().ToString("N");
            _playerCount = state.Players.Count;
            var seat = 0;
            foreach (var p in state.Players)
            {
                seat++;
                var runPlayer = runState.Players.FirstOrDefault(x => x.NetId == p.NetId);
                var characterId = runPlayer?.Character?.Id.Entry ?? "";
                var characterName = runPlayer?.Character?.Title.GetFormattedText() ?? p.Name;
                var floor = runPlayer != null ? CuteSakikoModTelemetry.GetCurrentFloor(runPlayer) : 0;
                Tracked[p.NetId] = new TrackedPlayer
                {
                    CharacterId = characterId,
                    CharacterName = characterName,
                    SeatIndex = seat,
                    Floor = floor,
                    StartingGold = p.StartingGold,
                    StartingDebt = p.Debt
                };
                CuteSakikoModTelemetry.CaptureDawnStarSessionStarted(
                    _sessionId, floor, seat, _playerCount, characterId, characterName, p.StartingGold, p.Debt);
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] begin failed: {ex.Message}");
        }
    }

    public static void RecordBorrow(ulong netId, int principal)
    {
        try
        {
            if (!_active || !Tracked.TryGetValue(netId, out var player)) return;
            player.Borrowed = true;
            player.BorrowCount++;
            player.BorrowPrincipalTotal += principal;
            player.BorrowDebtAdded += TgwLoanService.GetLoanDebt(principal);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] borrow failed: {ex.Message}");
        }
    }

    public static void RecordAllIn(ulong netId)
    {
        try
        {
            if (!_active || !Tracked.TryGetValue(netId, out var player)) return;
            player.AllInCount++;
            player.AllInThisRound = true;
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] all-in failed: {ex.Message}");
        }
    }

    public static void RecordReset(ulong netId)
    {
        try
        {
            if (!_active || !Tracked.TryGetValue(netId, out var player)) return;
            player.ResetCount++;
            // 梭哈后再重置：该次 all-in 已发生（计入梭哈次数），但本轮桌面筹码撤回，不再有 all-in 下注。
            player.AllInThisRound = false;
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] reset failed: {ex.Message}");
        }
    }

    /// <summary>一次旋转结算完成后、清桌之前调用：把桌面每个玩家×位置的真实下注落成遥测。</summary>
    public static void RecordSpinResolved(DawnStarRouletteState state)
    {
        try
        {
            if (!_active) return;
            var roundId = state.RoundId + 1;
            var spinId = state.LastSpinId;
            var result = state.LastResult;
            var roundNet = new Dictionary<ulong, int>();
            var roundHasBet = new HashSet<ulong>();

            foreach (var group in state.Chips.GroupBy(c => new { c.OwnerNetId, c.BetId }))
            {
                var amount = group.Sum(c => c.Value);
                if (amount <= 0) continue;
                if (!Tracked.TryGetValue(group.Key.OwnerNetId, out var player)) continue;
                var multiplier = DawnStarRouletteRules.GetPayoutMultiplier(group.Key.BetId, result);
                var payout = amount * multiplier;
                var net = payout - amount;
                var won = multiplier > 0;

                player.BetPositions++;
                if (won) player.WinningPositions++;
                player.WageredTotal += amount;
                player.PayoutTotal += payout;
                player.BetRounds.Add(roundId);
                roundHasBet.Add(group.Key.OwnerNetId);
                roundNet[group.Key.OwnerNetId] = roundNet.GetValueOrDefault(group.Key.OwnerNetId) + net;

                CuteSakikoModTelemetry.CaptureDawnStarBetResolved(new DawnStarBetTelemetry
                {
                    SessionId = _sessionId,
                    RoundId = roundId,
                    SpinId = spinId,
                    Floor = player.Floor,
                    SeatIndex = player.SeatIndex,
                    PlayerCount = _playerCount,
                    CharacterId = player.CharacterId,
                    CharacterName = player.CharacterName,
                    BetId = group.Key.BetId,
                    Amount = amount,
                    ChipCount = group.Count(),
                    AllInRound = player.AllInThisRound,
                    Result = result,
                    Multiplier = multiplier,
                    Payout = payout,
                    Net = net,
                    Won = won
                });
            }

            foreach (var netId in roundHasBet)
            {
                if (!Tracked.TryGetValue(netId, out var player)) continue;
                if (roundNet.GetValueOrDefault(netId) > 0) player.WonRounds++;
                if (player.AllInThisRound) player.AllInRounds.Add(roundId);
                player.AllInThisRound = false;
            }
            foreach (var player in Tracked.Values)
                player.AllInThisRound = false;
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] spin failed: {ex.Message}");
        }
    }

    public static void RecordExitChoice(DawnStarPlayerState player)
    {
        try
        {
            if (!_active || !Tracked.ContainsKey(player.NetId)) return;
            var outcome = player.Outcome switch
            {
                DawnStarRouletteRules.OutcomeExchange => "exchange",
                DawnStarRouletteRules.OutcomeEscapeSafe => "escape_safe",
                DawnStarRouletteRules.OutcomeEscapeCaught => "escape_caught",
                _ => "none"
            };
            var finalGold = player.Outcome == DawnStarRouletteRules.OutcomeExchange
                ? player.Cash + player.Payout
                : 0;
            Exits[player.NetId] = new ExitSnapshot
            {
                FinalGold = finalGold,
                DebtAtEnd = player.Debt,
                Outcome = outcome,
                EscapeChance = player.EscapeChance,
                EscapeDamagePercent = player.EscapeDamagePercent
            };
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] exit failed: {ex.Message}");
        }
    }

    public static void FinishSession(DawnStarRouletteState state)
    {
        try
        {
            if (!_active) return;
            foreach (var p in state.Players)
            {
                if (!Tracked.TryGetValue(p.NetId, out var player)) continue;
                var exit = Exits.GetValueOrDefault(p.NetId);
                if (exit == null)
                {
                    var outcome = p.Outcome switch
                    {
                        DawnStarRouletteRules.OutcomeExchange => "exchange",
                        DawnStarRouletteRules.OutcomeEscapeSafe => "escape_safe",
                        DawnStarRouletteRules.OutcomeEscapeCaught => "escape_caught",
                        _ => "none"
                    };
                    exit = new ExitSnapshot
                    {
                        FinalGold = p.Outcome == DawnStarRouletteRules.OutcomeExchange ? p.Cash + p.Payout : 0,
                        DebtAtEnd = p.Debt,
                        Outcome = outcome,
                        EscapeChance = p.EscapeChance,
                        EscapeDamagePercent = p.EscapeDamagePercent
                    };
                }
                var netGold = exit.FinalGold - player.StartingGold;
                CuteSakikoModTelemetry.CaptureDawnStarPlayerFinished(new DawnStarPlayerFinishedTelemetry
                {
                    SessionId = _sessionId,
                    Floor = player.Floor,
                    SeatIndex = player.SeatIndex,
                    PlayerCount = _playerCount,
                    CharacterId = player.CharacterId,
                    CharacterName = player.CharacterName,
                    Outcome = exit.Outcome,
                    StartingGold = player.StartingGold,
                    FinalGold = exit.FinalGold,
                    NetGold = netGold,
                    Profit = exit.FinalGold > player.StartingGold,
                    StartingDebt = player.StartingDebt,
                    DebtAtEnd = exit.DebtAtEnd,
                    Borrowed = player.Borrowed,
                    BorrowCount = player.BorrowCount,
                    BorrowPrincipalTotal = player.BorrowPrincipalTotal,
                    BorrowDebtAdded = player.BorrowDebtAdded,
                    AllIn = player.AllInCount > 0,
                    AllInCount = player.AllInCount,
                    AllInRounds = player.AllInRounds.Count,
                    ResetCount = player.ResetCount,
                    RoundsPlayed = state.RoundId,
                    BetRounds = player.BetRounds.Count,
                    BetPositions = player.BetPositions,
                    WinningPositions = player.WinningPositions,
                    WonRounds = player.WonRounds,
                    WageredTotal = player.WageredTotal,
                    PayoutTotal = player.PayoutTotal,
                    GamblingNet = player.PayoutTotal - player.WageredTotal,
                    EscapeChance = exit.EscapeChance,
                    EscapeDamagePercent = exit.EscapeDamagePercent
                });
            }
            _active = false;
            Tracked.Clear();
            Exits.Clear();
            _sessionId = "";
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[DawnStarTelemetry] finish failed: {ex.Message}");
        }
    }
}
