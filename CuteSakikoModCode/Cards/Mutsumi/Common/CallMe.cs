using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Others;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     叫我吗（Mortis 白卡）：0c 攻击，造成 6 点伤害；每场战斗开始时自动打出这张牌。
///     升级后造成 9 点伤害。
/// </summary>
public class CallMe() : CuteMutsumiCard(0, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    private bool _autoPlayed;

    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(6m, ValueProp.Move)
    ];

    public override async Task AfterCardEnteredCombat(CardModel card)
    {
        if (card == this)
            _autoPlayed = false;
        await base.AfterCardEnteredCombat(card);
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (_autoPlayed || Owner?.Creature == null) return;
        if (side != Owner.Creature.Side || combatState.RoundNumber != 1) return;
        if (Pile == null || Pile.Type is PileType.Play or PileType.Exhaust) return;

        var targets = combatState.Enemies.Where(e => !e.IsDead).ToList();
        if (targets.Count == 0) return;

        _autoPlayed = true;
        var target = Owner.RunState.Rng.CombatTargets.NextItem(targets);
        if (target == null) return;

        await CardCmd.AutoPlay(new ThrowingPlayerChoiceContext(), this, target);
        await base.AfterSideTurnStart(side, participants, combatState);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Target == null) return;

        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
