using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;
#if !STS2_AT_LEAST_0_114_0
using MegaCrit.Sts2.Core.ValueProps;
#endif

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     瓶底的一口「果汁？」：
///     每场战斗第一回合开始时，获得 1 点能量、1 点敏捷、1 点力量；
///     每场战斗结束时，失去 2 点生命值（战后不致死，至少保留 1 点生命）。
/// </summary>
public sealed class JuiceBottom : CuteSakikoEventRelic
{
    private bool _triggeredThisCombat;

    public override RelicRarity Rarity => RelicRarity.Event;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            yield return new EnergyVar(1);
            yield return new DynamicVar("DexterityPower", 1m);
            yield return new DynamicVar("StrengthPower", 1m);
        }
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get
        {
            yield return HoverTipFactory.ForEnergy(this);
            yield return HoverTipFactory.FromPower<DexterityPower>();
            yield return HoverTipFactory.FromPower<StrengthPower>();
        }
    }

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        _triggeredThisCombat = false;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (!IsMutable || player != Owner || _triggeredThisCombat) return;
        if (player.PlayerCombatState?.TurnNumber != 1) return;
        if (player.Creature == null) return;

        _triggeredThisCombat = true;

        await PlayerCmd.GainEnergy(DynamicVars.Energy.BaseValue, player);
        await PowerCmd.Apply<DexterityPower>(
            choiceContext, player.Creature, DynamicVars["DexterityPower"].BaseValue, player.Creature, null);
        await PowerCmd.Apply<StrengthPower>(
            choiceContext, player.Creature, DynamicVars["StrengthPower"].BaseValue, player.Creature, null);

        Flash();
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        if (!IsMutable) return Task.CompletedTask;

        var creature = Owner?.Creature;
        if (creature == null || creature.CurrentHp <= 0) return Task.CompletedTask;

        // 保护性边界（Lead 已确认）：AfterCombatEnd 时 CombatManager.IsInProgress 已为 false，
        // 若直接扣到 0 不会走死亡流程，会留下 0 HP 的悬挂状态；因此最多扣到 1 点生命。
        var loss = Math.Min(2m, creature.CurrentHp - 1m);
        if (loss <= 0m) return Task.CompletedTask;

#if STS2_AT_LEAST_0_114_0
        creature.LoseHpInternal(loss);
#else
        // 0.107～0.113 的 LoseHpInternal 仍要求 ValueProp；直接扣血用 Unpowered。
        creature.LoseHpInternal(loss, ValueProp.Unpowered);
#endif
        Flash();
        return Task.CompletedTask;
    }
}
