using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     自闭（莫提斯/Mortis 蓝卡）：0c 技能。
///     获得 9 点格挡，并将 1 张费用为 1、带有消耗的复制品加入弃牌堆。
///     复制品打出后仍会继续生成下一张复制品；升级后获得 11 点格挡。
/// </summary>
public class ShutIn() : CuteMutsumiCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(9m, ValueProp.Move)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block)];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);

        var combatState = Owner.Creature?.CombatState;
        if (combatState == null) return;

        // 复制当前状态（升级等），再单独改成 1 费 + 消耗。
        var copy = CreateClone();
        combatState.AddCard(copy, Owner);
        copy.EnergyCost.SetThisCombat(1);
        copy.AddKeyword(CardKeyword.Exhaust);

        await CardPileCmd.AddGeneratedCardToCombat(copy, PileType.Discard, Owner);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
    }
}
