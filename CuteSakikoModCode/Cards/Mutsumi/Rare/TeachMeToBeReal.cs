using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Singletons;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     教我变成“本物”（莫提斯多人金卡）：3c 能力，不可升级。
///     只能指定一名其他玩家的队友；获得其当前在战斗中持有的初始遗物
///     （Relics 中 Rarity == Starter 的那一件，含精炼后的初始遗物）；
///     随后将本牌从牌组与战斗中永久移除（「移除」关键词）。
/// </summary>
public class TeachMeToBeReal() : CuteMutsumiCard(3, CardType.Power, CardRarity.Rare, TargetType.AnyAlly),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    public override CardMultiplayerConstraint MultiplayerConstraint =>
        CardMultiplayerConstraint.MultiplayerOnly;

    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CutesakiKeywords.Remove.GetModCardKeyword()];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner == null) return;
        var targetPlayer = cardPlay.Target?.Player;
        if (targetPlayer == null || targetPlayer == Owner || cardPlay.Target != targetPlayer.Creature)
            return;

        var starterRelic = targetPlayer.Relics.FirstOrDefault(relic => relic.Rarity == RelicRarity.Starter);
        if (starterRelic != null)
        {
            var canonical = ModelDb.GetById<RelicModel>(starterRelic.Id);
            await RelicCmd.Obtain(canonical.ToMutable(), Owner);
        }

        await CardRemovalManager.Instance.RemoveOnPlayAsync(this);
    }
}
