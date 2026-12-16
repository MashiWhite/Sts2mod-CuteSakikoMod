using CuteSakikoMod.CuteSakikoModCode.Relics.Rana.Starter;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Networking.ManagedActions;

namespace CuteSakikoMod.CuteSakikoModCode.Systems;

/// <summary>
///     抹茶芭菲的联机右键同步。
///     RitsuLib 默认的 IModRightClickableRelic 路径靠 ModModelIdentityRegistry 的 identity token 找目标；
///     玩家日志（2026-12-16）显示同一个 RitsuLibManagedGameAction 在客户端执行了 OnRightClick 并产生效果，
///     host 执行却没有进入本 mod 的回调，造成只有客户端抽牌/加能量/扣杯、两端状态分歧。
///     这里改走本 mod 自己的 managed action：只带 owner NetId，两端按 MatchaParfait 类型从该玩家遗物中取目标，
///     不再依赖 identity token；动作仍进入原版行动队列，由两端按相同顺序执行。
/// </summary>
public sealed class ParfaitRightClickSync : IModRightClickHandler
{
    private const string ModuleId = "CuteSakikoMod";
    private const string ActionKey = "parfait_right_click";

    private static readonly RitsuLibManagedNetActionDescriptor<ParfaitRightClickMessage> Descriptor =
        new(ModuleId, ActionKey, Serialize, Deserialize, ExecuteAsync, GameActionType.CombatPlayPhaseOnly);

    // 高于 RitsuLib 内置的接口右键处理器（优先级 0），避免再走默认的 identity-token 路径。
    public int Priority => 1000;

    public static void Init()
    {
        RitsuLibManagedNetActions.Register(Descriptor);
        ModRightClickRegistry.Register(new ParfaitRightClickSync());
    }

    public bool TryHandle(ModRightClickContext context)
    {
        if (context.Model is not MatchaParfait parfait) return false;
        if (!parfait.CanHandleRightClickLocal(context)) return false;

        var runManager = RunManager.Instance;
        if (runManager == null) return false;
        if (runManager.ActionQueueSynchronizer.CombatState != ActionSynchronizerCombatState.PlayPhase)
            return false;

        return RitsuLibManagedNetActions.Request(
            runManager, Descriptor, new(context.Player.NetId), context.Player.NetId);
    }

    private static byte[] Serialize(ParfaitRightClickMessage message)
    {
        return BitConverter.GetBytes(message.OwnerNetId);
    }

    private static ParfaitRightClickMessage Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != sizeof(ulong))
            throw new InvalidOperationException($"Invalid parfait right-click payload length: {bytes.Length}.");
        return new(BitConverter.ToUInt64(bytes));
    }

    private static async Task ExecuteAsync(RitsuLibManagedNetActionContext<ParfaitRightClickMessage> context)
    {
        var player = context.Player;
        if (context.Message.OwnerNetId != player.NetId)
        {
            Entry.Logger.Warn(
                $"[芭菲] 同步右键 owner 不匹配: message={context.Message.OwnerNetId} action={player.NetId}");
            return;
        }

        var parfait = player.Relics.OfType<MatchaParfait>().FirstOrDefault();
        if (parfait == null)
        {
            Entry.Logger.Warn($"[芭菲] 同步右键找不到 MatchaParfait: owner={player.NetId}");
            return;
        }

        var combatState = player.Creature?.CombatState;
        if (combatState == null || combatState.CurrentSide != CombatSide.Player || parfait.Charges <= 0)
            return;

        await parfait.ExecuteRightClickEffect(player, context.PlayerChoiceContext);
    }
}

public readonly record struct ParfaitRightClickMessage(ulong OwnerNetId);
