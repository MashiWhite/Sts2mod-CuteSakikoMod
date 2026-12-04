using System.Collections;
using System.Reflection;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mod.Event;
using CuteSakikoMod.CuteSakikoModCode.Singletons;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Combat.Ui.ExtraCornerAmountLabels;

using CuteSakikoMod.CuteSakikoModCode.Systems;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

public sealed class LastRetrogradePower : CuteSakikoModPower,
    IPowerExtraIconAmountLabelsProvider,
    IPowerExtraIconAmountLabelsChangeSource
{
    private int _hpBoostApplied;
    private bool _subscribed;
    private readonly Dictionary<ulong, PlayerCountdown> _countdowns = new();

    private sealed class PlayerCountdown
    {
        public int Weight;
        public int Countdown;
    }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            yield return new DynamicVar("ExtraMaxHp", 0);
            yield return new DynamicVar("FlybackPlayCount", 0);
            yield return new DynamicVar("ReloadCount", 0);
            yield return new DynamicVar("Countdown", 0);
        }
    }

    public event Action? PowerExtraIconAmountLabelsInvalidated;

    public IReadOnlyList<ExtraIconAmountLabelSlot> GetPowerExtraIconAmountLabelSlots()
    {
        return new[]
        {
            new ExtraIconAmountLabelSlot
            {
                Corner = ExtraIconAmountLabelCorner.BottomLeft,
                Text = GetLocalCountdownText()
            }
        };
    }

    public override async Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        await base.AfterApplied(applier, cardSource);
        var manager = FlybackManager.Instance;
        if (manager != null)
        {
            manager.OnFlybackDataChanged -= OnFlybackDataChanged;
            manager.OnFlybackDataChanged += OnFlybackDataChanged;
            _subscribed = true;
        }

        UpdateDynamicInfo();
        await ApplyMaxHpBoost();
    }

    public override async Task AfterRemoved(Creature oldOwner)
    {
        if (_subscribed)
        {
            var manager = FlybackManager.Instance;
            if (manager != null) manager.OnFlybackDataChanged -= OnFlybackDataChanged;
            _subscribed = false;
        }

        if (_hpBoostApplied > 0 && oldOwner != null)
            oldOwner.SetMaxHpInternal(oldOwner.MaxHp - _hpBoostApplied);
        await base.AfterRemoved(oldOwner);
    }

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            var limit = GetLimit();
            foreach (var player in combatState.Players)
            {
                var state = GetState(player);
                state.Weight = 0;
                state.Countdown = limit;
            }
            DynamicVars["Countdown"].BaseValue = limit;
            InvalidateLabels();
        }
        else if (side == CombatSide.Enemy)
        {
            await ApplyMaxHpBoost();
        }
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var player = cardPlay.Card.Owner;
        if (player == null) return;

        var weight = cardPlay.Card is Flyback ? 5 : 1;
        var state = GetState(player);
        state.Weight += weight;

        var limit = GetLimit();
        state.Countdown = Math.Max(0, limit - state.Weight);
        DynamicVars["Countdown"].BaseValue = state.Countdown;
        InvalidateLabels();

        if (state.Weight < limit) return;

        // 各自到达上限就只结束该玩家的回合，不再统一结束所有人。
        state.Weight = 0;
        state.Countdown = limit;
        DynamicVars["Countdown"].BaseValue = limit;
        InvalidateLabels();

        await WaitForAllChoices();
        PlayerCmd.EndTurn(player, false);
    }

    // ★ 等待所有进行中的玩家选择完成
    private async Task WaitForAllChoices()
    {
        var sync = RunManager.Instance?.PlayerChoiceSynchronizer;
        if (sync == null) return;

        // 通过反射获取私有字段 _pendingChoices，判断是否还有等待中的选择
        var field = sync.GetType().GetField("_pendingChoices", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null) return;

        while (true)
        {
            var pending = field.GetValue(sync) as IEnumerable;
            if (pending == null) break;

            // 如果集合中没有元素，则退出循环
            var hasAny = false;
            foreach (var _ in pending)
            {
                hasAny = true;
                break;
            }

            if (!hasAny) break;

            await Cmd.Wait(0.1f);
        }
    }

    private int GetLimit() => StarAnonScaling.CardLimit(FlybackManager.GetReloadCount());

    private PlayerCountdown GetState(Player player)
    {
        var key = player.NetId;
        if (!_countdowns.TryGetValue(key, out var state))
        {
            state = new PlayerCountdown { Countdown = GetLimit() };
            _countdowns[key] = state;
        }
        return state;
    }

    private Player? GetLocalPlayer()
    {
        var players = Owner?.CombatState?.Players;
        return players == null ? null : LocalContext.GetMe(players);
    }

    private int GetLocalCountdownValue(PlayerCountdown fallback)
    {
        var me = GetLocalPlayer();
        return me == null ? fallback.Countdown : GetState(me).Countdown;
    }
    private string GetLocalCountdownText()
    {
        var players = Owner?.CombatState?.Players;
        var me = players == null ? null : LocalContext.GetMe(players);
        if (me == null) return $"-/{GetLimit()}";
        var state = GetState(me);
        return $"{state.Weight}/{GetLimit()}";
    }

    private void InvalidateLabels()
    {
        PowerExtraIconAmountLabelsInvalidated?.Invoke();
        InvokeDisplayAmountChanged();
    }

    private void OnFlybackDataChanged(int playCount, int reloadCount)
    {
        UpdateDynamicInfo(playCount, reloadCount);
        _ = ApplyMaxHpBoost();
    }

    private void UpdateDynamicInfo(int? playCount = null, int? reloadCount = null)
    {
        DynamicVars["FlybackPlayCount"].BaseValue = playCount ?? FlybackManager.Instance?.TotalPlayCount ?? 0;
        DynamicVars["ReloadCount"].BaseValue = reloadCount ?? FlybackManager.GetReloadCount();
    }

    private async Task ApplyMaxHpBoost()
    {
        var newBoost = CalculateHpBoost();
        var oldBoost = _hpBoostApplied;
        if (newBoost == oldBoost) return;
        if (oldBoost > 0) Owner.SetMaxHpInternal(Owner.MaxHp - oldBoost);
        if (newBoost > 0) Owner.SetMaxHpInternal(Owner.MaxHp + newBoost);
        var increase = newBoost - oldBoost;
        if (increase > 0 && Owner != null) await CreatureCmd.Heal(Owner, increase);
        _hpBoostApplied = newBoost;
        DynamicVars["ExtraMaxHp"].BaseValue = newBoost;
    }

    private int CalculateHpBoost()
    {
        var playCount = FlybackManager.Instance?.TotalPlayCount ?? 0;
        var reloads = FlybackManager.GetReloadCount();
        return StarAnonScaling.HpBoost(playCount, reloads);
    }

    public async Task RefreshHpBoost()
    {
        await ApplyMaxHpBoost();
    }
}