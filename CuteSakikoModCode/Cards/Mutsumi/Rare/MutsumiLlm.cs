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
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Keywords;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Rare;

/// <summary>
///     若叶睦语言大模型（莫提斯金卡）：2c 能力。
///     从 3 张随机若叶睦人格（RoleCatalog.TokenRoles，动态池）中选 1 张加入剧本堆，并立即开始扮演；
///     升级后加入升级版角色牌。人格池不硬编码，后续新增 Token 角色会自动进入候选。
/// </summary>
public class MutsumiLlm() : CuteMutsumiCard(2, CardType.Power, CardRarity.Rare, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(3)];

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

        // 只从 Token 角色（专属人格）里抽；未来新增的 Token 角色自动进入，不硬编码。
        var all = RoleCatalog.TokenRoles.ToList();
        if (all.Count == 0) return;

        var known = RoleStorage.GetRoles(Owner);
        var unknown = all.Where(r => !known.Contains(r.RoleId)).ToList();

        // 全部人格已拥有：普通版不产生任何效果；升级版改为升级已有角色牌并立即扮演。
        var upgradingExisting = unknown.Count == 0;
        if (upgradingExisting && !IsUpgraded) return;

        var offerCount = DynamicVars.Cards.IntValue;
        var pool = upgradingExisting ? all : unknown;
        var rng = Owner.RunState.Rng.CombatCardSelection;
        var picks = pool.OrderBy(_ => rng.NextInt(1_000_000)).Take(offerCount).ToList();
        if (picks.Count == 0) return;

        var options = new List<CardModel>();
        foreach (var role in picks)
        {
            var option = combatState.CreateCard<RoleCard>(Owner);
            option.SyncRole(role.RoleId);

            // 新人格：升级版预览升级后的角色牌；已有人格：按现有升级状态显示，选中后再升级。
            var previewUpgraded = upgradingExisting
                ? RoleStorage.IsRoleUpgraded(Owner, role.RoleId)
                : IsUpgraded;
            if (previewUpgraded)
            {
                option.UpgradeInternal();
                option.FinalizeUpgradeInternal();
                option.RefreshRoleText();
            }

            options.Add(option);
        }

        var prefs = new CardSelectorPrefs(
            new LocString("cards", "CUTE_SAKIKO_MOD_CARD_MUTSUMI_LLM.selectPrompt"),
            1);

        var selected = await CardSelectCmd.FromSimpleGrid(choiceContext, options, Owner, prefs);
        var picked = selected.FirstOrDefault() as RoleCard;
        var roleId = picked?.RoleId ?? "";

        foreach (var option in options)
            combatState.RemoveCard(option);

        if (string.IsNullOrEmpty(roleId)) return;

        // 全新人格按卡牌升级状态加入；全部已拥有时，升级版把选中的人格牌升级。
        RoleStorage.GrantTokenRole(Owner, roleId, upgradingExisting || IsUpgraded);
        await RoleActivation.ActNow(Owner, roleId);
    }
}
