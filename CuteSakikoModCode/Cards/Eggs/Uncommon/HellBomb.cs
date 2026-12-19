using CuteSakikoMod.CuteSakikoModCode.Cards.Eggs.Other;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Singletons;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Eggs.Uncommon;

public class HellBomb() : CuteSakikoModEggCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.AnyAlly)
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CutesakiKeywords.Remove.GetModCardKeyword()];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get { yield return HoverTipFactory.FromCard<HellBombOn>(IsUpgraded); }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Target == null) return;
        var targetPlayer = cardPlay.Target.Player;
        if (targetPlayer == null) return;

        var bomb = CombatState.CreateCard<HellBombOn>(targetPlayer);
        if (IsUpgraded) CardCmd.Upgrade(bomb);

        await CardPileCmd.AddGeneratedCardToCombat(bomb, PileType.Hand, Owner);

        // 永久移除牌组本体和战斗副本，由 CardRemovalManager 统一处理。
        await CardRemovalManager.Instance.RemoveOnPlayAsync(this);
    }

    protected override void OnUpgrade()
    {
        // 升级仅影响生成的炸弹
    }
}