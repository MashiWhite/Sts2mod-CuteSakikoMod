using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using STS2RitsuLib.Keywords;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Uncommon;

/// <summary>
///     不存在的剧本（Mortis 蓝卡）：2c 能力。将 1 张随机角色牌临时加入剧本堆（本场战斗有效）。
///     基础版与升级版都从所有怪物的所有意图里抽选；升级后 1c。
/// </summary>
public class NonexistentScript() : CuteMutsumiCard(2, CardType.Power, CardRarity.Uncommon, TargetType.Self),
    IMutsumiArchetypeCard
{
    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromKeyword(CutesakiKeywords.Role.GetModCardKeyword())
    ];
    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 基础版与升级版都从所有怪物的所有意图里抽选；升级只减费用。
        LearnFromEveryMonster();
        await Task.CompletedTask;
    }

    private void LearnFromEveryMonster()
    {
        var known = RoleStorage.GetRoles(Owner);
        var pool = RoleCatalog.RandomPool.Where(r => !known.Contains(r.RoleId)).ToList();
        if (pool.Count == 0) return;

        var pick = Owner.RunState.Rng.UpFront.NextItem(pool);
        if (pick == null) return;

        if (RoleStorage.AddTemporaryRole(Owner, pick.RoleId))
        {
            ScriptCardPile.AddRoleCard(Owner, pick.RoleId);
            RoleActivation.OnRoleGranted(Owner);
        }
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
    }
}
