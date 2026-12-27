using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Powers.Debuff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     救我，我要死了（Mortis 白卡）：0c 技能。获得 6 点格挡；下回合失去 1 点能量。
///     回合结束时若自身没有格挡，自动打出此牌。升级后移除下回合失去 1 点能量的效果（格挡仍为 6）。
/// </summary>
public class HelpMeImDying() : CuteMutsumiCard(0, CardType.Skill, CardRarity.Common, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(6m, ValueProp.Move)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block)];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        if (!IsUpgraded)
            await PowerCmd.Apply<NextTurnEnergyLossPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
    }

    /// <summary>
    ///     回合结束（弃牌阶段之前）：若此牌仍在手牌且自己没有格挡，自动打出。
    ///     原版在 Hook.BeforeFlush 时手牌尚未被弃；AfterSideTurnEnd 时普通牌已经进弃牌堆，来不及自动打出。
    /// </summary>
    public override async Task BeforeFlush(PlayerChoiceContext choiceContext, Player player)
    {
        var owner = Owner;
        if (owner?.Creature == null || player != owner) return;
        if (Pile?.Type != PileType.Hand) return;
        if (owner.Creature.Block > 0) return;

        await CardCmd.AutoPlay(choiceContext, this, null);
    }
}
