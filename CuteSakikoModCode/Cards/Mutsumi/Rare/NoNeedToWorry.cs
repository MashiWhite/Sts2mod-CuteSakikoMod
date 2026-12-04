using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Singletons;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     不用再担心了（莫提斯多人金卡）：不显示费用、无法打出；升级后获得虚无。
///     战斗内任意牌堆都生效；当队友受到致命伤害时，阻止其死亡，
///     恢复其 50% 最大生命值，并把你的牌组复制进其抽牌堆；
///     随后抽 5 张牌、获得 3 点能量，并从你的牌组中永久移除此牌。
/// </summary>
public class NoNeedToWorry()
    : CuteMutsumiCard(-1, CardType.Skill, CardRarity.Rare, TargetType.Self), IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    public override CardMultiplayerConstraint MultiplayerConstraint =>
        CardMultiplayerConstraint.MultiplayerOnly;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Unplayable, CutesakiKeywords.Remove.GetModCardKeyword()];

    public override bool ShouldDie(Creature creature)
    {
        return CanTriggerFor(creature) ? false : base.ShouldDie(creature);
    }

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (!CanTriggerFor(creature))
        {
            await base.AfterPreventingDeath(creature);
            return;
        }

        var targetPlayer = creature.Player;
        var targetCombatState = targetPlayer?.Creature?.CombatState;
        if (targetPlayer == null || targetCombatState == null) return;

        // 先把当前牌组拍快照；随后移除本牌，避免把本牌也复制给队友。
        var deckSnapshot = Owner.Deck.Cards
            .Where(card => card.Id != Id)
            .ToList();

        await CardRemovalManager.Instance.RemoveOnLethalTriggerAsync(this);

        await CreatureCmd.Heal(creature, Math.Max(1m, creature.MaxHp * 0.5m));

        foreach (var source in deckSnapshot)
        {
            var canonical = ModelDb.GetById<CardModel>(source.Id);
            if (canonical == null) continue;

            var copy = targetCombatState.CreateCard(canonical, targetPlayer);
            var upgradeCount = Math.Min(source.CurrentUpgradeLevel, copy.MaxUpgradeLevel);
            for (var i = 0; i < upgradeCount; i++)
                copy.UpgradeInternal();
            copy.FinalizeUpgradeInternal();

            if (source.Enchantment != null)
            {
                var enchantment = (EnchantmentModel)source.Enchantment.MutableClone();
                if (enchantment.CanEnchant(copy))
                    copy.EnchantInternal(enchantment, enchantment.Amount);
            }

            await CardPileCmd.AddGeneratedCardToCombat(
                copy,
                PileType.Draw,
                targetPlayer,
                CardPilePosition.Random);
        }

        // 不写在卡面上的复活补偿：让被救的队友立刻有牌可打。
        var context = new HookPlayerChoiceContext(
            targetPlayer,
            targetPlayer.NetId,
            GameActionType.Combat);
        var drawTask = CardPileCmd.Draw(context, 5, targetPlayer);
        await context.AssignTaskAndWaitForPauseOrCompletion(drawTask);
        await PlayerCmd.GainEnergy(3, targetPlayer);
    }

    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Ethereal);
    }

    private bool CanTriggerFor(Creature creature)
    {
        if (Owner == null) return false;
        if (Owner.RunState.Players.Count <= 1) return false;
        if (creature.Player == null || creature.Player == Owner) return false;
        return CombatState != null && CombatState.ContainsCard(this);
    }
}
