using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Singletons;

/// <summary>战斗结束时清掉剧本堆缓存；角色 id 存在「多言」遗物里，下一场重建。</summary>
[RegisterSingleton]
public sealed class ScriptCardPileManager : HookedSingletonModel
{
    public ScriptCardPileManager() : base(HookType.Combat)
    {
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
            foreach (var enemy in combatState.Enemies)
                if (enemy.Monster != null)
                    MonsterIntentParser.ParseAll(enemy.Monster);
        return Task.CompletedTask;
    }

    public override async Task BeforeCombatStart()
    {
        // 战斗开始前先把角色卡面渲染好，回合开始的 preview 就不会看到空卡面。
        try
        {
            var runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null) return;
            foreach (var player in runState.Players)
                if (player != null && RoleStorage.HasRoles(player))
                    await RolePortraitRenderer.EnsureForRoles(player, 1);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RolePortrait] BeforeCombatStart warmup failed: {ex.Message}");
        }
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        // 临时观察到的角色只在本场战斗存在：移除对应的角色卡并清掉临时表。
        var runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState != null)
            foreach (var player in runState.Players)
                foreach (var roleId in RoleStorage.TakeTemporaryRoles(player))
                    ScriptCardPile.RemoveRoleCard(player, roleId);
        RoleStorage.ClearTemporary();

        ScriptCardPile.Clear();
        MortisDollUI.Remove();
        ObservationStorage.Clear();
        MonsterIntentParser.Clear();
        RoleEffectReader.Clear();
        RoleActivation.Clear();
        return Task.CompletedTask;
    }
}
