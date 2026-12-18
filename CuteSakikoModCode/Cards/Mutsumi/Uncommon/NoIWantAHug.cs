using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     不嘛我要抱抱（莫提斯蓝卡）：1c 攻击，造成 3 点伤害 2 次；
///     然后将抽牌堆内 1 张牌移到弃牌堆底。升级后造成 3 次伤害。
/// </summary>
public class NoIWantAHug() : CuteMutsumiCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(3m, ValueProp.Move),
        AttackHitCountVar.Create(2)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Target == null) return;

        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target)
            .WithHitCount(DynamicVars["Repeat"].IntValue)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(choiceContext);

        // 战斗已结束（例如击杀最后一名敌人）时不再打开抽牌堆选牌界面。
        if (CombatState == null || Owner == null || CombatManager.Instance.IsOverOrEnding) return;

        var drawPile = PileType.Draw.GetPile(Owner);
        if (drawPile == null || drawPile.Cards.Count == 0) return;

        // 排序展示，避免暴露抽牌堆真实顺序。
        var candidates = drawPile.Cards
            .OrderBy(c => c.Rarity)
            .ThenBy(c => c.Id)
            .ToList();

        var prefs = new CardSelectorPrefs(
            new LocString("cards", "CUTE_SAKIKO_MOD_CARD_NO_I_WANT_A_HUG.selectPrompt"),
            1);

        var selected = (await CardSelectCmd.FromSimpleGrid(
            choiceContext,
            candidates,
            Owner,
            prefs)).FirstOrDefault();

        if (selected == null || !drawPile.Cards.Contains(selected)) return;

        await CardPileCmd.Add(selected, PileType.Discard, CardPilePosition.Bottom, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["Repeat"].UpgradeValueBy(1m);
    }
}
