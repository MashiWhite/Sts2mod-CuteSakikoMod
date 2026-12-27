using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Singletons;

/// <summary>
///     睦的扮演系统：玩家回合开始钩子的正式接入点。
///     原来是在 Hook.AfterSideTurnStart 的 Harmony Prefix 里 fire-and-forget（不 await）启动 EnsureForTurn，
///     导致效果脱离 ActionQueue 与校验和时序（两端 Energy/手牌/敌方状态分歧，抽到需要选牌的牌时
///     ThrowingPlayerChoiceContext 抛 NotImplementedException）。改为标准 HookedSingletonModel：
///     Hook.AfterPlayerTurnStart 会 await 本方法，并使用队列支持的 PlayerChoiceContext。
/// </summary>
[RegisterSingleton]
public sealed class RoleActivationManager : HookedSingletonModel
{
    public RoleActivationManager() : base(HookType.Combat)
    {
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        await RoleActivation.EnsureForTurn(player, player.Creature?.CombatState, choiceContext);
    }
}
