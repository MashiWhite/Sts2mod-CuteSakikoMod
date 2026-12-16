using System.Reflection;
using CuteSakikoMod.CuteSakikoModCode.Cards.Rana.Status;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Combat.Ui.ExtraCornerAmountLabels;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Interop.AutoRegistration;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Rana.Starter;

[RegisterTouchOfOrobasRefinement(typeof(BigMatchaParfait))]
public class MatchaParfait : CuteRanaRelic, IModRightClickableRelic,
    IRelicExtraIconAmountLabelSpecsProvider, IRelicExtraIconAmountLabelsChangeSource
{
    private static readonly string[] ParfaitSfxFiles =
    {
        "rana1.mp3", "rana2.mp3", "rana3.mp3", "rana4.mp3", "rana5.mp3",
        "rana6.mp3", "rana7.mp3", "rana8.mp3", "rana9.mp3"
    };

    private static readonly Random _rand = new();

    // 暂存被替换遗物的杯数，供触神升级后的新遗物继承
    private int _charges;
    private int _currentTurnCount;
    private int _drawAmount = 1;
    private int _energyGain = 1;
    private int _totalConsumedThisCombat;

    public MatchaParfait()
    {
        Charges = GetInitialCharges();
    }

    protected static int? PendingTransferCharges { get; set; }

    [SavedProperty]
    public int TotalConsumedThisCombat
    {
        get => _totalConsumedThisCombat;
        set
        {
            if (_totalConsumedThisCombat == value) return;
            _totalConsumedThisCombat = value;
            InvokeDisplayAmountChanged();
        }
    }

    [SavedProperty]
    public int CurrentTurnCount
    {
        get => _currentTurnCount;
        set
        {
            if (_currentTurnCount == value) return;
            _currentTurnCount = value;
            RelicExtraIconAmountLabelsInvalidated?.Invoke();
            InvokeDisplayAmountChanged();
        }
    }

    [SavedProperty]
    public int Charges
    {
        get => _charges;
        set
        {
            if (_charges == value) return;
            _charges = value;
            InvokeDisplayAmountChanged();
        }
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get { yield return HoverTipFactory.FromCard<BrainFreeze>(); }
    }

    public int DrawAmount
    {
        get => _drawAmount;
        set
        {
            _drawAmount = value;
            if (DynamicVars.TryGetValue("Cards", out var dv)) dv.BaseValue = value;
        }
    }

    public int EnergyGain
    {
        get => _energyGain;
        set
        {
            _energyGain = value;
            if (DynamicVars.TryGetValue("Energy", out var dv)) dv.BaseValue = value;
        }
    }

    public override RelicRarity Rarity => RelicRarity.Starter;
    public override bool ShowCounter => true;
    public override int DisplayAmount => Charges;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(DrawAmount),
        new EnergyVar(EnergyGain)
    };

    public bool CanHandleRightClickLocal(ModRightClickContext context)
    {
        if (Owner?.Creature?.CombatState == null) return false;
        if (Owner.Creature.CombatState.CurrentSide != CombatSide.Player) return false;
        return Charges > 0;
    }

    public Task OnRightClick(ModRightClickExecutionContext context)
        => ExecuteRightClickEffect(context.Player, context.PlayerChoiceContext);

    /// <summary>
    ///     右键食用芭菲的实际效果。既供 RitsuLib 默认右键回调使用，也供本 mod 自己的联机同步动作使用。
    /// </summary>
    public async Task ExecuteRightClickEffect(Player player, PlayerChoiceContext? choiceContext)
    {
        try
        {
            Entry.Logger.Info("[芭菲] 效果开始");
            await CardPileCmd.Draw(choiceContext, DrawAmount, player);
            await PlayerCmd.GainEnergy(EnergyGain, player);
            await RemoveCharges(this, 1, choiceContext, true);
            Entry.Logger.Info("[芭菲] 效果完成");
        }
        catch (Exception ex)
        {
            Entry.Logger.Error($"[芭菲] 效果异常: {ex}");
        }
    }

    public event Action? RelicExtraIconAmountLabelsInvalidated;

    public IReadOnlyList<ExtraIconAmountLabelSpec> GetRelicExtraIconAmountLabelSpecs()
    {
        return new[]
        {
            ExtraIconAmountLabelSpec.Plain(ExtraIconAmountLabelCorner.TopRight, CurrentTurnCount.ToString())
        };
    }

    protected virtual int GetInitialCharges()
    {
        return 6;
    }

    public event Action<Player, int, PlayerChoiceContext?>? ChargesRemoved;

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && Owner != null)
        {
            CurrentTurnCount = 0;
            if (combatState.RoundNumber == 1)
                TotalConsumedThisCombat = 0;
        }

        RelicExtraIconAmountLabelsInvalidated?.Invoke();
        InvokeDisplayAmountChanged();
        await Task.CompletedTask;
    }

    // ★ 新增：被移除时暂存杯数
    public override Task AfterRemoved()
    {
        PendingTransferCharges = Charges;
        return Task.CompletedTask;
    }

    private async Task OnParfaitConsumedInstanceAsync(int amount, PlayerChoiceContext? choiceContext)
    {
        for (var i = 0; i < amount; i++)
        {
            // 播放随机音效
            var sfx = AudioManager.ResolveAudioPath(ParfaitSfxFiles[_rand.Next(ParfaitSfxFiles.Length)]);
            AudioManager.PlaySound(sfx);

            CurrentTurnCount++;
            Entry.Logger.Info($"[芭菲] 当前回合计数={CurrentTurnCount}");

            if (CurrentTurnCount >= 4)
            {
                if (choiceContext != null)
                {
                    // 海克斯符文"忘却之味"可抑制头疼
                    if (!ShouldSuppressBrainFreeze(Owner))
                    {
                        var combatState = Owner.Creature.CombatState;
                        if (combatState != null)
                        {
                            var brainFreeze = combatState.CreateCard<BrainFreeze>(Owner);
                            var result = await CardPileCmd.AddGeneratedCardToCombat(
                                brainFreeze, PileType.Draw, Owner, CardPilePosition.Random);
                            CardCmd.PreviewCardPileAdd(result);
                            Entry.Logger.Info("[芭菲] 添加吃到头疼并预览");
                        }
                        else
                        {
                            Entry.Logger.Warn("[芭菲] combatState 为 null，无法添加 BrainFreeze");
                        }
                    }
                    else
                    {
                        Entry.Logger.Info("[芭菲] 头疼被海克斯符文抑制");
                    }
                }
                else
                {
                    Entry.Logger.Warn("[芭菲] choiceContext 为 null，无法添加 BrainFreeze");
                }

                CurrentTurnCount = 0;
                // 不 break，继续处理剩余杯数
            }
        }
    }

    /// <summary>
    ///     扩展点：外部模组（海克斯符文）可设置此委托来抑制"吃到头疼"。
    ///     参数为持有者玩家，返回 true 表示本杯不塞头疼。
    /// </summary>
    public static Func<Player, bool>? BrainFreezeSuppressor { get; set; }

    private static bool ShouldSuppressBrainFreeze(Player player)
        => BrainFreezeSuppressor?.Invoke(player) == true;

    /// <summary>
    ///     食用芭菲的统一入口：扣杯 + 触发所有「吃杯时」监听。
    ///     新增监听就在这里挂，**不要在卡牌里直接调 RemoveCharges**（会绕过全部钩子）。
    /// </summary>
    public static async Task SimulateParfaitEaten(
        Player player,
        int amount,
        PlayerChoiceContext? choiceContext)
    {
        var relic = player.Relics.OfType<MatchaParfait>().FirstOrDefault();
        if (relic != null)
        {
            relic.TotalConsumedThisCombat += amount;
            relic.ChargesRemoved?.Invoke(player, amount, choiceContext);
            await relic.OnParfaitConsumedInstanceAsync(amount, choiceContext);

            if (player.Creature.HasPower<WantBothPower>()) await ApplyWantBothEffect(player, amount, choiceContext);
            await WantMoreParfaitPower.OnParfaitConsumedAsync(choiceContext, player, null);
            await ParfaitDeliveryNekoPower.OnParfaitConsumedAsync(choiceContext, player, amount);
        }
        else
        {
            if (player.Creature.HasPower<WantBothPower>()) await ApplyWantBothEffect(player, amount, choiceContext);
            await WantMoreParfaitPower.OnParfaitConsumedAsync(choiceContext, player, null);
            await ParfaitDeliveryNekoPower.OnParfaitConsumedAsync(choiceContext, player, amount);
        }
    }

    public static void AddCharges(MatchaParfait relic, int amount)
    {
        if (relic == null) return;
        relic.Charges += amount;
    }

    public static async Task RemoveCharges(
        MatchaParfait relic,
        int amount,
        PlayerChoiceContext? choiceContext = null,
        bool ignoreTreat = false)
    {
        if (relic == null) return;

        var hasTreat = relic.Owner.Creature.HasPower<ParfaitTreatPower>();

        if (hasTreat && !ignoreTreat)
        {
            Entry.Logger.Info($"[芭菲] 有人请客，不扣除杯数，但计数{amount}次");
            relic.TotalConsumedThisCombat += amount;
            relic.ChargesRemoved?.Invoke(relic.Owner, amount, choiceContext);
            await relic.OnParfaitConsumedInstanceAsync(amount, choiceContext);

            if (relic.Owner.Creature.HasPower<WantBothPower>())
                await ApplyWantBothEffect(relic.Owner, amount, choiceContext);
            // ⚠️ 食用监听必须与 SimulateParfaitEaten 保持一致，否则「右键遗物吃杯」这条路
            //    会漏掉「我还要吃」「送芭菲的猫」等所有挂在食用入口上的效果。
            await WantMoreParfaitPower.OnParfaitConsumedAsync(choiceContext, relic.Owner, null);
            await ParfaitDeliveryNekoPower.OnParfaitConsumedAsync(choiceContext, relic.Owner, amount);
            return;
        }

        var old = relic.Charges;
        relic.Charges = Math.Max(0, relic.Charges - amount);
        var removed = old - relic.Charges;
        if (removed > 0)
        {
            relic.TotalConsumedThisCombat += removed;
            relic.ChargesRemoved?.Invoke(relic.Owner, removed, choiceContext);
            await relic.OnParfaitConsumedInstanceAsync(removed, choiceContext);

            if (relic.Owner.Creature.HasPower<WantBothPower>())
                await ApplyWantBothEffect(relic.Owner, removed, choiceContext);
            await WantMoreParfaitPower.OnParfaitConsumedAsync(choiceContext, relic.Owner, null);
            await ParfaitDeliveryNekoPower.OnParfaitConsumedAsync(choiceContext, relic.Owner, removed);
        }
    }

    private static async Task ApplyWantBothEffect(
        Player player,
        int amount,
        PlayerChoiceContext? choiceContext)
    {
        var wantBothPower = player.Creature.GetPower<WantBothPower>();
        var layers = wantBothPower?.Amount ?? 0;
        if (layers <= 0) return;

        var totalRewards = amount * layers; // 每杯每层一次奖励
        for (var i = 0; i < totalRewards; i++)
        {
            await PlayerCmd.GainEnergy(1, player);
            if (choiceContext != null)
                await CardPileCmd.Draw(choiceContext, 1, player);
        }
    }

    public override Task AfterRoomEntered(AbstractRoom room)
    {
        if (room is RestSiteRoom) Charges += 5;
        return Task.CompletedTask;
    }
}
