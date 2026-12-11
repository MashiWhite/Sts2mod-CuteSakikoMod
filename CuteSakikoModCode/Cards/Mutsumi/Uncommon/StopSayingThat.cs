using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     别再说了！！！（睦通用蓝卡）：3c 技能，消耗。
///     获得 2 层言刃，结束你的回合，并击晕 1 回合；
///     升级后获得 4 层言刃。
/// </summary>
public class StopSayingThat() : CuteMutsumiCard(3, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new PowerVar<WordBladePower>(2m)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromPower<WordBladePower>()];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var target = cardPlay.Target;
        if (target == null || !target.IsAlive) return;

        await PowerCmd.Apply<WordBladePower>(
            choiceContext,
            Owner.Creature,
            DynamicVars["WordBladePower"].IntValue,
            Owner.Creature,
            this);

        // 先登记眩晕，再结束回合；否则进入敌方回合后可能来不及跳过。
        await CreatureCmd.Stun(target);

        PlayerCmd.EndTurn(Owner, canBackOut: false);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["WordBladePower"].UpgradeValueBy(2m);
    }
}
