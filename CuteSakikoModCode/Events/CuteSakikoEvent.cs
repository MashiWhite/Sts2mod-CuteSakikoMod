using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Others.Config;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

/// <summary>
///     所有自定义普通事件的抽象基类，受设置中的三层开关控制：
///     总开关 EnableCustomEvents → 分类子开关（按 NeedsModCharacter 分两组）→ 事件自身条件。
///     子类必须重写 NeedsModCharacter 声明自己属于哪一类，并可重写 IsAllowedInternal 追加额外生成条件。
/// </summary>
public abstract class CuteSakikoEvent : ModEventTemplate
{
    private const string ResultSkipOptionKey = "CUTE_SAKIKO_MOD_EVENT_RESULT_SKIP";

    private List<string>? _pagedKeys;
    private int _pagedIndex;
    private Func<Task>? _pagedDone;
    private bool _pagedFinal;
    private bool _pagedAllowSkip;

    /// <summary>
    ///     本事件是否需要 mod 角色才能解锁全部选项。
    ///     true  → 受“需要 mod 角色的事件”开关控制（如沙滩、情感二重奏、错位）。
    ///     false → 受“普通事件”开关控制（如金狗、炒虾、暗巷影猫）。
    ///     ★ 故意声明为 abstract：新事件必须显式表态，漏写会直接编译失败，
    ///       不会像“继承错基类”那样静默按错误开关生成。
    /// </summary>
    protected abstract bool NeedsModCharacter { get; }

    /// <summary>
    ///     本事件的锁定选项是否「刚需多人才能解锁」——即解锁条件要求
    ///     **至少两名玩家**（当前=两名特定 mod 角色；日后做更多角色/更多玩家数时，
    ///     凡"单人无论如何凑不齐解锁条件"的事件都算这一类）。
    ///     true  → 受「多人事件」三态设置控制：关闭=不出现 / 仅多人=只在多人跑局出现（默认）/
    ///             开启=单人也出现（锁定项照常显示锁定态）。
    ///     false → 不是多人刚需事件（缺一个角色单人也能解锁），不受该设置影响（默认）。
    ///     判定与 IsAllowedInternal 一样禁止调用 RNG（生成期反复调用）。
    /// </summary>
    protected virtual bool RequiresMultiplayerToUnlock => false;

    public sealed override bool IsAllowed(IRunState runState)
    {
        if (!ModConfig.EnableCustomEvents)
            return false;

        var typeEnabled = NeedsModCharacter
            ? ModConfig.EnableCharacterLockedEvents
            : ModConfig.EnablePlainEvents;
        if (!typeEnabled)
            return false;

        // ★ 多人事件三态（2026-11-03 用户定义）：关闭=从不出现；仅多人=单人模式不生成；
        //   开启=单人也出现。多人跑局下恒出现（三态只约束单人）。
        //   判定用 runState 而非 RunManager.Instance：生成期各端必须用同一输入。
        if (RequiresMultiplayerToUnlock && !IsMultiplayerRun(runState))
        {
            var mode = ModConfig.MultiplayerEventMode;
            if (mode == MultiplayerEventMode.Off || mode == MultiplayerEventMode.MultiplayerOnly)
                return false;
        }

        return IsAllowedInternal(runState);
    }

    /// <summary>单人=false / 多人=true。只看玩家数：多人跑局 Players 恒 ≥ 2，且各端一致。</summary>
    private static bool IsMultiplayerRun(IRunState runState)
        => runState?.Players != null && runState.Players.Count >= 2;

    /// <summary>
    ///     该玩家当前是否被 DirectConnectIP（第三方直连 mod）的"离线托管"接管。
    ///
    ///     背景（2026-11-08 修复多人卡死）：DirectConnectIP 的
    ///     AutoPassRemoteChoiceForGhostsPatch 对托管玩家的所有远程选择
    ///     一律回 `PlayerChoiceResult.FromIndex(0)`（硬编码 Index 类型）。
    ///     于是事件里任何"从牌组选牌"（CardSelectCmd.FromDeck*）都会在
    ///     CardSelectCmd 内部 `WaitForRemoteChoice(...).AsDeckCards()` 抛
    ///     InvalidOperationException → 事件状态机卡死。
    ///
    ///     兼容方式：反射调用它的公开判定 API，**对托管玩家跳过选牌**。
    ///     ⚠️ 完全松耦合：
    ///       · 未安装该 mod → Type.GetType 返回 null（不抛异常）→ 恒 false
    ///       · 该 mod 改版删了方法 → GetMethod 返回 null → 恒 false
    ///       · 任何异常都被 catch → 恒 false
    ///     恒 false 意味着走原本的正常路径，**对没装该 mod 的玩家零影响**。
    /// </summary>
    protected static bool IsTakenOverByDirectConnect(Player? player)
    {
        if (player == null) return false;
        try
        {
            var type = Type.GetType(
                "DirectConnectIP.Patches.Network.OfflineTakeoverCore, DirectConnectIP");
            if (type == null) return false;

            var method = type.GetMethod(
                "IsGhost",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (method == null) return false;

            return method.Invoke(null, new object[] { player.NetId }) is true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    ///     子类可重写此方法，添加除全局开关外的自定义出现条件。
    ///     ⚠️ 禁止在此方法内调用任何 RNG（state.Rng.*）：本方法会在生成期被反复调用，
    ///     一旦消耗随机数，配置不同的客户端之间随机序列就会分歧，破坏联机一致性。
    ///     默认返回 true。
    /// </summary>
    protected virtual bool IsAllowedInternal(IRunState runState)
    {
        return true;
    }

    /// <summary>
    ///     生成一个带动态描述变量的选项。描述里的 {Heal} / {HpLoss} / {MaxHpLoss}
    ///     由 addVars 写入实际数值，避免让玩家自己拿百分比算血量。
    /// </summary>
    protected EventOption OptionWithVars(
        string page,
        string option,
        Func<Task>? onChosen,
        Action<LocString>? addVars = null,
        params IHoverTip[] hoverTips)
    {
        var title = L10NLookup($"{Id.Entry}.pages.{page}.options.{option}.title");
        var description = L10NLookup($"{Id.Entry}.pages.{page}.options.{option}.description");
        addVars?.Invoke(description);
        var textKey = page == "INITIAL" ? InitialOptionKey(option) : ModOptionKey(page, option);
        return new EventOption(this, onChosen, title, description, textKey, hoverTips);
    }

    /// <summary>
    ///     生成一个带遗物悬浮提示的选项，保留事件自己的对话标题/效果描述。
    ///     与 EventOption.FromRelic 等价，但不会把标题/描述替换成遗物名。
    /// </summary>
    protected EventOption RelicOptionWithCustomText<T>(
        string page,
        string option,
        Func<Task>? onChosen,
        params IHoverTip[] extraHoverTips) where T : RelicModel
    {
        var relic = ModelDb.Relic<T>().ToMutable();
        relic.Owner = Owner;
        var title = L10NLookup($"{Id.Entry}.pages.{page}.options.{option}.title");
        var description = L10NLookup($"{Id.Entry}.pages.{page}.options.{option}.description");
        var hoverTips = HoverTipFactory.FromRelic(relic).Concat(extraHoverTips).ToArray();
        var textKey = page == "INITIAL" ? InitialOptionKey(option) : ModOptionKey(page, option);
        return new EventOption(this, onChosen, title, description, textKey, hoverTips)
            .WithRelic(relic);
    }

    /// <summary>
    ///     自动分页：读取 BASE__1、BASE__2…（不存在则退回 BASE），
    ///     每页只带 CONTINUE，最后一页点完调用 onDone。
    /// </summary>
    protected Task ShowPagedPage(string basePageKey, Func<Task> onDone, bool allowSkip = false)
    {
        _pagedKeys = CollectChunkKeys(basePageKey, includeBaseFirst: false);
        _pagedIndex = 0;
        _pagedDone = onDone;
        _pagedFinal = false;
        _pagedAllowSkip = allowSkip;
        return ShowCurrentPagedChunk();
    }

    /// <summary>
    ///     自动分页的终点页：前面的 chunk 用 CONTINUE，最后一页直接 SetEventFinished。
    /// </summary>
    protected Task ShowPagedFinal(string basePageKey)
    {
        var keys = CollectChunkKeys(basePageKey, includeBaseFirst: false);
        if (keys.Count == 1 && keys[0] == basePageKey)
        {
            SetEventFinished(LookupPage(keys[0]));
            return Task.CompletedTask;
        }
        _pagedKeys = keys;
        _pagedIndex = 0;
        _pagedDone = null;
        _pagedFinal = true;
        _pagedAllowSkip = false;
        if (keys.Count == 1)
        {
            SetEventFinished(LookupPage(keys[0]));
            _pagedKeys = null;
            return Task.CompletedTask;
        }
        return ShowCurrentPagedChunk();
    }

    /// <summary>
    ///     初始页自动分页：INITIAL 本身是第 1 页，额外读取 INITIAL__2、INITIAL__3…
    /// </summary>
    protected IReadOnlyList<EventOption> BeginPagedInitialOptions(string basePageKey, Func<Task> onDone)
    {
        _pagedKeys = CollectChunkKeys(basePageKey, includeBaseFirst: true);
        _pagedIndex = 0;
        _pagedDone = onDone;
        _pagedFinal = false;
        _pagedAllowSkip = false;
        return new List<EventOption>
        {
            new(this, AdvancePagedChunk, InitialOptionKey("CONTINUE"))
        };
    }

    private List<string> CollectChunkKeys(string basePageKey, bool includeBaseFirst)
    {
        var keys = new List<string>();
        if (includeBaseFirst)
        {
            keys.Add(basePageKey);
            for (var i = 2; ; i++)
            {
                var key = $"{basePageKey}__{i}";
                if (!LocString.Exists("events", $"{Id.Entry}.pages.{key}.description")) break;
                keys.Add(key);
            }
        }
        else
        {
            for (var i = 1; ; i++)
            {
                var key = $"{basePageKey}__{i}";
                if (!LocString.Exists("events", $"{Id.Entry}.pages.{key}.description")) break;
                keys.Add(key);
            }
            if (keys.Count == 0) keys.Add(basePageKey);
        }
        return keys;
    }

    private LocString LookupPage(string pageKey)
        => L10NLookup($"{Id.Entry}.pages.{pageKey}.description");

    private Task ShowCurrentPagedChunk()
    {
        var key = _pagedKeys![_pagedIndex];
        var options = new List<EventOption>
        {
            new(this, AdvancePagedChunk, ModOptionKey(key, "CONTINUE"))
        };

        // 选项后的结局分页也允许跳过：直接退出事件，不展示剩余页面。
        if (_pagedFinal && _pagedIndex < _pagedKeys.Count - 1)
            options.Add(new(this, SkipPagedFinal, ResultSkipOptionKey));
        else if (!_pagedFinal && _pagedAllowSkip && _pagedIndex < _pagedKeys.Count - 1)
            options.Add(new(this, SkipPagedOutcome, ResultSkipOptionKey));

        SetEventState(LookupPage(key), options);
        return Task.CompletedTask;
    }

    private Task SkipPagedFinal()
    {
        if (!_pagedFinal || _pagedKeys == null || _pagedKeys.Count == 0)
            return Task.CompletedTask;

        return ExitEventImmediately();
    }

    /// <summary>奖励/选项后的普通分页（ShowPagedPage）直接退出事件。</summary>
    private Task SkipPagedOutcome()
    {
        if (_pagedFinal || !_pagedAllowSkip) return Task.CompletedTask;

        return ExitEventImmediately();
    }

    /// <summary>
    ///     结局跳过：直接结束当前事件并回到地图，不再展示剩余的结局分页。
    ///     SetEventFinished 后调用 NEventRoom.Proceed（延迟一帧，等这次选项回调/同步收尾）。
    /// </summary>
    private Task ExitEventImmediately()
    {
        _pagedKeys = null;
        _pagedDone = null;
        _pagedIndex = 0;
        _pagedFinal = false;
        _pagedAllowSkip = false;
        SetEventFinished(new LocString("events", ResultSkipOptionKey + ".description"));
        // 多人：选项回调会对所有玩家的 EventModel 副本在各端执行；只有本地玩家自己的事件完成才应关闭
        // 本地事件界面/回地图。否则 A 点「跳过剧情（立即退出）」时，B 的客户端也会执行到这条回调，
        // NEventRoom.Proceed() 会把 B 的事件界面直接顶掉（像是 B 自动跳过/弹出到地图）。
        if (LocalContext.IsMe(Owner))
            Callable.From(() => NEventRoom.Proceed()).CallDeferred();
        return Task.CompletedTask;
    }

    private async Task AdvancePagedChunk()
    {
        _pagedIndex++;
        if (_pagedKeys == null)
        {
            if (_pagedDone != null) await _pagedDone();
            return;
        }

        if (_pagedFinal)
        {
            if (_pagedIndex < _pagedKeys.Count - 1)
            {
                await ShowCurrentPagedChunk();
                return;
            }
            var lastKey = _pagedKeys[_pagedIndex];
            _pagedKeys = null;
            _pagedFinal = false;
            _pagedAllowSkip = false;
            SetEventFinished(LookupPage(lastKey));
            return;
        }

        if (_pagedIndex < _pagedKeys.Count)
        {
            await ShowCurrentPagedChunk();
            return;
        }

        var done = _pagedDone;
        _pagedKeys = null;
        _pagedDone = null;
        _pagedAllowSkip = false;
        if (done != null) await done();
    }
}
