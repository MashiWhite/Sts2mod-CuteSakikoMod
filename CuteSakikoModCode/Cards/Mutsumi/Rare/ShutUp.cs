using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     你给我闭嘴（小睦/Cucumber 金卡）：2c 攻击，消耗；造成 8 点伤害。
///     若目标当前意图包含攻击，击晕目标，并使自身获得其攻击意图总伤害一半层数的言刃（向下取整）。
///     升级后造成 11 点伤害。
/// </summary>
public class ShutUp() : CuteMutsumiCard(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Cucumber;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(8m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<WordBladePower>(),
        StunIntent.GetStaticHoverTip()
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var target = cardPlay.Target;
        if (target == null || !target.IsAlive) return;

        // 在造成伤害/击晕改写下回合意图前，先按当前攻击意图记录条件与原始总伤害。
        var (intendsAttack, halfIntentDamage) = ReadAttackIntent(target);

        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);

        if (!intendsAttack) return;

        if (halfIntentDamage > 0)
        {
            await PowerCmd.Apply<WordBladePower>(
                choiceContext,
                Owner.Creature,
                halfIntentDamage,
                Owner.Creature,
                this);
        }

        if (target.IsAlive)
            await CreatureCmd.Stun(target);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
    }

    private static (bool IntendsAttack, int HalfIntentDamage) ReadAttackIntent(Creature target)
    {
        var intents = target.Monster?.NextMove?.Intents;
        if (intents == null) return (false, 0);

        var intendsAttack = false;
        var totalDamage = 0m;
        foreach (var intent in intents)
        {
            if (intent is not AttackIntent attackIntent) continue;
            intendsAttack = true;
            if (attackIntent.DamageCalc == null) continue;
            totalDamage += attackIntent.DamageCalc() * attackIntent.Repeats;
        }

        if (!intendsAttack) return (false, 0);
        return (true, (int)Math.Floor(Math.Max(0m, totalDamage) / 2m));
    }
}
