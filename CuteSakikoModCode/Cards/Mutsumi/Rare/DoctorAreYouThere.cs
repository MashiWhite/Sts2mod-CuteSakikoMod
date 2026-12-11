using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     医生你在吗（Mortis 金卡）：2c 技能，消耗。
///     从 3 张随机角色牌中选 1 张加入剧本堆，并立即扮演；升级后 1c。
/// </summary>
public class DoctorAreYouThere() : CuteMutsumiCard(2, CardType.Skill, CardRarity.Rare, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromKeyword(CutesakiKeywords.Role.GetModCardKeyword()),
        new HoverTip(
            new LocString("static_hover_tips", "CUTE_SAKIKO_MOD_CARDPILE_SCRIPT.title"),
            new LocString("static_hover_tips", "CUTE_SAKIKO_MOD_CARDPILE_SCRIPT.description").GetFormattedText())
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var combatState = CombatState;
        if (combatState == null) return;

        var known = RoleStorage.GetRoles(Owner);
        var candidates = RoleCatalog.RandomPool.Where(r => !known.Contains(r.RoleId)).ToList();
        if (candidates.Count == 0) candidates = RoleCatalog.RandomPool.ToList();

        var rng = Owner.RunState.Rng.CombatCardSelection;
        var picks = candidates.OrderBy(_ => rng.NextInt(1_000_000)).Take(3).ToList();
        if (picks.Count == 0) return;

        var options = new List<CardModel>();
        foreach (var role in picks)
        {
            var option = combatState.CreateCard<RoleCard>(Owner);
            option.SyncRole(role.RoleId);
            options.Add(option);
        }

        var prefs = new CardSelectorPrefs(
            new LocString("cards", "CUTE_SAKIKO_MOD_CARD_DOCTOR_ARE_YOU_THERE.selectPrompt"),
            1);

        var selected = await CardSelectCmd.FromSimpleGrid(choiceContext, options, Owner, prefs);
        var picked = selected.FirstOrDefault() as RoleCard;
        var roleId = picked?.RoleId ?? "";

        foreach (var option in options)
            combatState.RemoveCard(option);

        if (string.IsNullOrEmpty(roleId)) return;

        if (RoleStorage.AddRole(Owner, roleId))
        {
            ScriptCardPile.AddRoleCard(Owner, roleId);
            RoleActivation.OnRoleGranted(Owner);
        }

        await RoleActivation.ActNow(Owner, roleId);
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
    }
}
