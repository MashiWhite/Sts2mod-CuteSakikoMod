using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Others;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     为啥说坏心眼的话（Mortis 白卡）：0c 技能。获得 3 点格挡；
///     每回合开始时，若敌人的意图为攻击，自动打出这张牌。升级后 5 点格挡。
/// </summary>
public class WhySayMeanThings() : CuteMutsumiCard(0, CardType.Skill, CardRarity.Common, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(3m, ValueProp.Move)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.Static(StaticHoverTip.Block)
    ];

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (Owner?.Creature == null) return;
        if (side != Owner.Creature.Side) return;
        if (Pile == null || Pile.Type is PileType.Play or PileType.Exhaust) return;

        var attacking = combatState.Enemies
            .Where(e => e.IsAlive && e.Monster?.NextMove != null)
            .Any(e => e.Monster!.NextMove!.Intents.Any(i => i is AttackIntent));
        if (!attacking) return;

        await CardCmd.AutoPlay(new ThrowingPlayerChoiceContext(), this, null);
        await base.AfterSideTurnStart(side, participants, combatState);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
    }
}
