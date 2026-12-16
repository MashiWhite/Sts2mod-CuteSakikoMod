using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Common;

/// <summary>
///     对的对的不对不对（Mortis 白卡）：1c 攻击。
///     随机触发下列 1 种效果：造成 10 点伤害，或获得 9 点格挡。
///     升级后随机池增加 1 种效果：抽 3 张牌（仍只随机触发 1 种）。
/// </summary>
public class RightRightWrongWrong()
    : CuteMutsumiCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(10m, ValueProp.Move),
        new BlockVar(9m, ValueProp.Move),
        new CardsVar(3)
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.Static(StaticHoverTip.Block)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var target = cardPlay.Target;
        if (target == null) return;

        // 0 = 伤害，1 = 格挡，2 = 抽牌（仅升级后进入随机池）。
        var outcome = Owner.RunState.Rng.CombatCardSelection.NextInt(IsUpgraded ? 3 : 2);
        switch (outcome)
        {
            case 0:
                if (!target.IsAlive) return;
                await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                    .FromCard(this, cardPlay)
                    .Targeting(target)
                    .WithHitFx("vfx/vfx_attack_slash")
                    .Execute(choiceContext);
                break;
            case 1:
                await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
                break;
            default:
                await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
                break;
        }
    }

    protected override void OnUpgrade()
    {
        // 升级只把「抽 3 张牌」加入随机池，不改变伤害、格挡数值。
    }
}
