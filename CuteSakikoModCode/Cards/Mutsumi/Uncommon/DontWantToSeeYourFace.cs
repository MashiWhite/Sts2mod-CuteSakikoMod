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

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     我不想看到你的脸（莫卡·Mortis 蓝卡）：1c 能力。
///     选择 1 张剧本堆内的角色牌，在本场战斗中暂时移除；升级后固有。
///     若移除的正是本回合正在扮演的角色，扮演系统立刻回退：
///     收掉该角色给的临时 Buff / 敌人 Debuff（召唤类连玩偶一起撤掉），
///     本回合不再自动扮演下一个角色，下一次回合开始才重新切换。
/// </summary>
public class DontWantToSeeYourFace()
    : CuteMutsumiCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self), IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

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
        if (combatState == null || Owner?.Creature == null) return;

        var pile = ScriptCardPile.Get(Owner);
        var roleIds = pile?.Cards.OfType<RoleCard>()
            .Select(c => c.RoleId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct()
            .ToList();
        if (roleIds == null || roleIds.Count == 0) return;

        // 用临时角色卡当作选择项：剧本堆里的实例不移动，选完再按 RoleId 移除真正的卡。
        var options = new List<CardModel>();
        foreach (var roleId in roleIds)
        {
            var option = combatState.CreateCard<RoleCard>(Owner);
            option.SyncRole(roleId);
            options.Add(option);
        }

        var prefs = new CardSelectorPrefs(
            new LocString("cards", "CUTE_SAKIKO_MOD_CARD_DONT_WANT_TO_SEE_YOUR_FACE.selectPrompt"), 1);

        var selected = await CardSelectCmd.FromSimpleGrid(choiceContext, options, Owner, prefs);
        var pickedRoleId = (selected.FirstOrDefault() as RoleCard)?.RoleId ?? "";

        foreach (var option in options)
            combatState.RemoveCard(option);

        if (string.IsNullOrEmpty(pickedRoleId)) return;

        // 先记录「本场战斗不再出现」，再移除卡牌；随后同步等待扮演回退结算。
        RoleStorage.AddRemovedForCombat(Owner, pickedRoleId);
        ScriptCardPile.RemoveRoleCard(Owner, pickedRoleId, false);
        await RoleActivation.OnRoleCardRemoved(Owner, pickedRoleId, choiceContext);
    }

    protected override void OnUpgrade()
    {
        // 升级后固有：战斗开始时必定在手牌。
        AddKeyword(CardKeyword.Innate);
    }
}
