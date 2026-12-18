using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using STS2RitsuLib.Interop.AutoRegistration;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Mutsumi.Starter;

/// <summary>多言（Mortis 初始遗物）：每打出一张攻击牌，获得 1 层「言刃」。</summary>
[RegisterTouchOfOrobasRefinement(typeof(BarbedChatter))]
public class TalkativeRelic : CuteMutsumiRelic
{
    public override RelicRarity Rarity => RelicRarity.Starter;

    protected virtual int WordBladePerAttack => 1;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<WordBladePower>()];

    /// <summary>
    ///     按「打出攻击牌」触发（CardType.Attack），不是等到产生 AttackCommand / 造成伤害才触发。
    ///     因而没有实际攻击指令的攻击牌也照常计数；同一张牌的重放每次打出各计一次。
    ///     在 AfterCardPlayed 发放，不会立刻被本张牌的攻击消耗，留给下一张攻击牌。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner == null || cardPlay?.Card == null) return;
        if (cardPlay.Card.Owner != Owner) return;
        if (cardPlay.Card.Type != CardType.Attack) return;

        await PowerCmd.Apply<WordBladePower>(choiceContext, Owner.Creature, WordBladePerAttack, Owner.Creature, null);
        Flash();
    }
}
