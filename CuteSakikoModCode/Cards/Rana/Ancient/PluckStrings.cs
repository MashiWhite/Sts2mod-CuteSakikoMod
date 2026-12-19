using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Rana.Ancient;

/// <summary>
///     指动琴鸣（乐奈/Rana 先古版「想要莱芜」）：1c 攻击，来莱芜；
///     造成 10 点伤害并获得 10 点格挡；莱芜爽期间伤害与格挡翻倍（20/20）。
///     升级后 15 伤害 / 15 格挡；莱芜爽期间仍翻倍（30/30）。
/// </summary>
public class PluckStrings() : CuteRanaCard(1, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy)
{
    public override bool GainsBlock => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CutesakiKeywords.RanaLive.GetModCardKeyword()];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get
        {
            yield return HoverTipFactory.FromKeyword(CutesakiKeywords.RanaLive.GetModCardKeyword());
            yield return HoverTipFactory.FromPower<RanaLivePower>();
            yield return HoverTipFactory.FromPower<LiveSweetPower>();
        }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new LiveSweetDamageVar(),
        new LiveSweetBlockVar()
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var multiplier = IsLiveSweet(this) ? 2m : 1m;

        if (cardPlay.Target != null)
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue * multiplier)
                .FromCard(this, cardPlay)
                .Targeting(cardPlay.Target)
                .WithHitFx("vfx/vfx_attack_slash")
                .Execute(choiceContext);

        await CreatureCmd.GainBlock(
            Owner.Creature,
            DynamicVars.Block.BaseValue * multiplier,
            ValueProp.Move,
            cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(5m);
        DynamicVars.Block.UpgradeValueBy(5m);
    }

    private static bool IsLiveSweet(CardModel card)
    {
        return card.Owner?.Creature?.HasPower<LiveSweetPower>() == true;
    }

    /// <summary>伤害预览：莱芜爽期间以翻倍后的值参与力量/易伤等修正显示。</summary>
    private sealed class LiveSweetDamageVar() : DamageVar(10m, ValueProp.Move)
    {
        public override void UpdateCardPreview(
            CardModel card,
            CardPreviewMode previewMode,
            Creature? target,
            bool runGlobalHooks)
        {
            var baseValue = BaseValue;
            if (IsLiveSweet(card)) BaseValue = baseValue * 2m;
            try
            {
                base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
            }
            finally
            {
                BaseValue = baseValue;
            }
        }
    }

    /// <summary>格挡预览：莱芜爽期间以翻倍后的值参与敏捷等修正显示。</summary>
    private sealed class LiveSweetBlockVar() : BlockVar(10m, ValueProp.Move)
    {
        public override void UpdateCardPreview(
            CardModel card,
            CardPreviewMode previewMode,
            Creature? target,
            bool runGlobalHooks)
        {
            var baseValue = BaseValue;
            if (IsLiveSweet(card)) BaseValue = baseValue * 2m;
            try
            {
                base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
            }
            finally
            {
                BaseValue = baseValue;
            }
        }
    }
}
