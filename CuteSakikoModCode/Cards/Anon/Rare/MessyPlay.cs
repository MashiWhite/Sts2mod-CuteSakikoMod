using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Anon.Rare;

public class MessyPlay() : CuteAnonCard(2, CardType.Power, CardRarity.Rare, TargetType.Self)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CutesakiKeywords.NoNote.GetModCardKeyword()];


    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            yield return new PowerVar<MessyPlayPower>(1m); // 未升级每次额外1个音符
            yield return new DynamicVar("Threshold", 3);
        }
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get { yield return HoverTipFactory.FromPower<MessyPlayPower>(); }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        TriggerBanter();

        var existing = Owner.Creature.GetPower<MessyPlayPower>();
        var amount = DynamicVars["MessyPlayPower"].IntValue;

        if (existing != null)
        {
            // 已存在能力：增加层数（额外音符数），并更新阈值（如果升级版则缩短间隔）
            existing.UpdateThreshold(DynamicVars["Threshold"].IntValue);
            await PowerCmd.ModifyAmount(choiceContext, existing, amount, Owner.Creature, this);
        }
        else
        {
            // 首次施加
            await PowerCmd.Apply<MessyPlayPower>(choiceContext, Owner.Creature, amount, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade()
    {
        // 卡面的 Threshold 与 OnPlay 已有能力分支共用此变量：3 → 2。
        // 首次施加时 MessyPlayPower.AfterApplied 仍按 cardSource.IsUpgraded 取 2。
        DynamicVars["Threshold"].UpgradeValueBy(-1m);
    }
}
