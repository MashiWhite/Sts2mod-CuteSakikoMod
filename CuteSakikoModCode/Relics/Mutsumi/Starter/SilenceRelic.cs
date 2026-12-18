using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using STS2RitsuLib.Interop.AutoRegistration;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Mutsumi.Starter;

/// <summary>
///     缄默（黄瓜睦初始遗物）：每回合最多一次，若本回合没有打出任何攻击牌，
///     在己方回合结束时获得 3 层「言刃」。
/// </summary>
[RegisterTouchOfOrobasRefinement(typeof(SheathedWords))]
public class SilenceRelic : CuteMutsumiRelic
{
    private bool _playedAttackThisTurn;

    public override RelicRarity Rarity => RelicRarity.Starter;

    protected virtual int WordBladeOnSilence => 3;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<WordBladePower>()];

    /// <summary>按「打出攻击牌」置位，不依赖该牌是否实际产生 AttackCommand。</summary>
    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner == null || cardPlay?.Card == null) return Task.CompletedTask;
        if (cardPlay.Card.Owner == Owner && cardPlay.Card.Type == CardType.Attack)
            _playedAttackThisTurn = true;
        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (Owner == null) return;
        if (side != Owner.Creature.Side) return;

        var shouldGrant = !_playedAttackThisTurn;
        _playedAttackThisTurn = false;

        if (!shouldGrant) return;
        if (!participants.Contains(Owner.Creature)) return;

        await PowerCmd.Apply<WordBladePower>(choiceContext, Owner.Creature, WordBladeOnSilence, Owner.Creature, null);
        Flash();
    }
}
