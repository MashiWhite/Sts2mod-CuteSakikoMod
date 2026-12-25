using System.Buffers.Binary;
using System.Text;
using CuteSakikoMod.CuteSakikoModCode.Relics.Rana.Starter;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Networking.ManagedActions;

namespace CuteSakikoMod.CuteSakikoModCode.Systems;

/// <summary>
///     本体所有右键遗物的联机保险。
///     RitsuLib 默认右键链路把 ModModelIdentityRegistry 的 identity token 写进 payload，再在对端按 token 找模型；
///     同种子重开 / 快速 SL 后身份表可能重排（B-57），默认回调就会静默跳过，只有一端生效。
///     这里绕开身份表：payload 只带发起者 NetId 与稳定的 ModelId，两端各自从该玩家的遗物里按 ModelId 取目标，
///     再走该遗物自己的 CanExecuteRightClick / OnRightClick，保留原有全部效果与检查。
///     MatchaParfait 已由优先级更高的 ParfaitRightClickSync（1000）专用同步接管，本 handler 跳过它，
///     其它所有本程序集的 IModRightClickableRelic（当前 8 个，含 TgwCard 还款）统一走本保险，不用逐个类型登记。
/// </summary>
public sealed class RightClickSafetySync : IModRightClickHandler
{
    private const string ModuleId = "CuteSakikoMod";
    private const string CombatActionKey = "relic_right_click_combat";
    private const string NonCombatActionKey = "relic_right_click_noncombat";

    private static readonly RitsuLibManagedNetActionDescriptor<RightClickSyncMessage> CombatDescriptor =
        new(ModuleId, CombatActionKey, Serialize, Deserialize, ExecuteAsync, GameActionType.CombatPlayPhaseOnly);

    private static readonly RitsuLibManagedNetActionDescriptor<RightClickSyncMessage> NonCombatDescriptor =
        new(ModuleId, NonCombatActionKey, Serialize, Deserialize, ExecuteAsync, GameActionType.NonCombat);

    // 低于 ParfaitRightClickSync（1000）；高于 RitsuLib 默认模型右键 handler，确保所有本体右键都走保险。
    public int Priority => 900;

    public static void Init()
    {
        RitsuLibManagedNetActions.Register(CombatDescriptor);
        RitsuLibManagedNetActions.Register(NonCombatDescriptor);
        ModRightClickRegistry.Register(new RightClickSafetySync());
    }

    public bool TryHandle(ModRightClickContext context)
    {
        if (context.Model is MatchaParfait) return false;
        if (context.Model is not IModRightClickableRelic rightClickable) return false;
        if (context.Model.GetType().Assembly != typeof(RightClickSafetySync).Assembly) return false;

        try
        {
            if (!rightClickable.CanHandleRightClickLocal(context)) return false;
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[右键保险] 本地预检异常: model={context.Model.Id} error={ex.Message}");
            return false;
        }

        var runManager = RunManager.Instance;
        if (runManager == null) return false;

        // 与 RitsuLib 默认链路一致：仅在战斗玩家可操作阶段或非战斗阶段发队列动作；
        // 回合结束/敌方行动等阶段不接管，避免把不能入队的右键硬塞进原版队列。
        RitsuLibManagedNetActionDescriptor<RightClickSyncMessage>? descriptor =
            runManager.ActionQueueSynchronizer.CombatState switch
            {
                ActionSynchronizerCombatState.PlayPhase => CombatDescriptor,
                ActionSynchronizerCombatState.NotInCombat => NonCombatDescriptor,
                _ => null
            };
        if (descriptor == null) return false;

        var message = new RightClickSyncMessage(context.Player.NetId, context.Model.Id.ToString());
        var requested = RitsuLibManagedNetActions.Request(runManager, descriptor, message, context.Player.NetId);
        if (!requested)
        {
            Entry.Logger.Warn(
                $"[右键保险] 请求入队失败: owner={context.Player.NetId} model={message.ModelId} state={runManager.ActionQueueSynchronizer.CombatState}");
        }
        return requested;
    }

    private static byte[] Serialize(RightClickSyncMessage message)
    {
        var idBytes = Encoding.UTF8.GetBytes(message.ModelId);
        if (idBytes.Length > ushort.MaxValue)
            throw new InvalidOperationException($"[右键保险] ModelId 过长: {idBytes.Length}");

        var bytes = new byte[sizeof(ulong) + sizeof(ushort) + idBytes.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(0, sizeof(ulong)), message.OwnerNetId);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(sizeof(ulong), sizeof(ushort)), (ushort)idBytes.Length);
        idBytes.CopyTo(bytes.AsSpan(sizeof(ulong) + sizeof(ushort)));
        return bytes;
    }

    private static RightClickSyncMessage Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < sizeof(ulong) + sizeof(ushort))
            throw new InvalidOperationException($"[右键保险] payload 过短: {bytes.Length}");

        var ownerNetId = BinaryPrimitives.ReadUInt64LittleEndian(bytes.Slice(0, sizeof(ulong)));
        var idLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(sizeof(ulong), sizeof(ushort)));
        if (bytes.Length != sizeof(ulong) + sizeof(ushort) + idLength)
            throw new InvalidOperationException($"[右键保险] payload 长度不符: {bytes.Length} / id={idLength}");

        var modelId = Encoding.UTF8.GetString(bytes.Slice(sizeof(ulong) + sizeof(ushort), idLength));
        return new RightClickSyncMessage(ownerNetId, modelId);
    }

    private static async Task ExecuteAsync(RitsuLibManagedNetActionContext<RightClickSyncMessage> context)
    {
        var player = context.Player;
        var message = context.Message;
        if (message.OwnerNetId != player.NetId)
        {
            Entry.Logger.Warn(
                $"[右键保险] owner 不匹配: message={message.OwnerNetId} action={player.NetId} model={message.ModelId}");
            return;
        }

        var model = player.Relics.FirstOrDefault(r =>
            string.Equals(r.Id.ToString(), message.ModelId, StringComparison.Ordinal));
        if (model is not IModRightClickableRelic rightClickable)
        {
            Entry.Logger.Warn(
                $"[右键保险] 找不到可右键目标: owner={player.NetId} model={message.ModelId}");
            return;
        }
        if (model.GetType().Assembly != typeof(RightClickSafetySync).Assembly)
        {
            Entry.Logger.Warn(
                $"[右键保险] 目标不属于本 mod，拒绝执行: owner={player.NetId} model={message.ModelId}");
            return;
        }
        if (model is MatchaParfait)
        {
            Entry.Logger.Warn(
                $"[右键保险] 收到芭菲通用右键（应由专用动作处理），忽略: owner={player.NetId}");
            return;
        }

        // 现有本体右键遗物均不读取 Trigger / GameAction 参数；Player 用动作 owner，保证各端解析同一张遗物。
        var execContext = new ModRightClickExecutionContext(
            player,
            model,
            default,
            context.PlayerChoiceContext,
            context.Action);

        bool canExecute;
        try
        {
            canExecute = rightClickable.CanExecuteRightClick(execContext);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn(
                $"[右键保险] 执行前检查异常: owner={player.NetId} model={message.ModelId} error={ex.Message}");
            return;
        }
        if (!canExecute)
        {
            Entry.Logger.Info(
                $"[右键保险] 目标拒绝执行: owner={player.NetId} model={message.ModelId}");
            return;
        }

        try
        {
            await rightClickable.OnRightClick(execContext);
        }
        catch (Exception ex)
        {
            Entry.Logger.Error(
                $"[右键保险] 右键效果异常: owner={player.NetId} model={message.ModelId} error={ex}");
        }
    }
}

public readonly record struct RightClickSyncMessage(ulong OwnerNetId, string ModelId);
