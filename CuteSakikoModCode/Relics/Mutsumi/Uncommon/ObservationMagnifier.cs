using System.Linq;
using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Mutsumi.Uncommon;

/// <summary>
///     观察放大镜（Mortis 流派 · 非凡）：每场战斗第一回合开始时，临时观察一名随机敌人的一个意图。
///     只写本场 <see cref="ObservationStorage" />，不写 <see cref="RunObservationStorage" />；
///     战斗结束随 ObservationStorage 清空；观察到的角色也是临时的，只在本场战斗进剧本堆，战斗结束移除。
/// </summary>
public class ObservationMagnifier : CuteMutsumiRelic, IMutsumiArchetypeRelic
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;

    public MutsumiArchetype Archetype => MutsumiArchetype.Mortis;

    public override RelicAssetProfile AssetProfile => this.RelicAssetProfile();

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (Owner == null) return;
        if (side != Owner.Creature.Side || combatState.RoundNumber != 1) return;

        // 先把初始 5 条补齐并铺进剧本堆；否则先观察到 1 条会把“空则随机 5”顶掉，
        // 而且 AddRoleCard 往空堆里只加 1 张后 EnsureInitializedAsync 会提前返回。
        RoleStorage.EnsureRoles(Owner, 5);
        await ScriptCardPile.EnsureInitializedAsync(Owner);

        var enemies = combatState.Enemies.Where(e => e.Monster != null).ToList();
        if (enemies.Count == 0) return;

        var enemy = Owner.RunState.Rng.UpFront.NextItem(enemies);
        if (enemy?.Monster == null) return;

        ObservationStorage.Observe(Owner, enemy.Monster, 1);
        RoleMoveObserver.ObserveNow(Owner, enemy.Monster, true);
        Flash();
    }
}
