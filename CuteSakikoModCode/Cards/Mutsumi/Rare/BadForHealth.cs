using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     对健康不好（Mortis 金卡）：1c 技能，消耗。
///     将自身除虚弱外随机一种负面效果替换为 2 倍层数的虚弱；升级后改为等量虚弱。
/// </summary>
public class BadForHealth() : CuteMutsumiCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<WeakPower>()
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var debuffs = Owner.Creature.Powers
            .Where(p => p.Amount > 0 && p.TypeForCurrentAmount == PowerType.Debuff && p is not WeakPower)
            .ToList();
        if (debuffs.Count == 0) return;

        var chosen = debuffs[Owner.RunState.Rng.CombatCardSelection.NextInt(debuffs.Count)];
        var stacks = chosen.Amount;
        await PowerCmd.Remove(chosen);

        var weakStacks = IsUpgraded ? stacks : stacks * 2;
        if (weakStacks > 0)
            await PowerCmd.Apply<WeakPower>(choiceContext, Owner.Creature, weakStacks, Owner.Creature, this);
    }
}
