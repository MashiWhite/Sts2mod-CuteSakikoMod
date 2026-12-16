using System;
using System.Collections.Generic;
using System.Reflection;
using CuteSakikoMod.CuteSakikoModCode.Events.Ancient;
using CuteSakikoMod.CuteSakikoModCode.Others.Config;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Patches;

/// <summary>
///     Ancient Configs Plus（ACP）兼容：
///     ACP 在 ActModel.GenerateRooms 的 Postfix 重选先古，候选池只枚举 BaseLib 的 CustomAncientModel
///     （外加原版先古与 ActSpecificAncients），看不到 RitsuLib 的 ModAncientEventTemplate /
///     [RegisterActAncient(typeof(Hive))] 注册的 AnotherSelf。
///     检测到 ACP 已加载时，给它的两处私有静态方法打 Postfix：
///       · GetAncientsForSlot(2) 末尾补上 AnotherSelf（让候选池与 ACP 配置 UI 都看得到）；
///       · ParseWeights(2) 缺省补 AnotherSelf:1（已有配置值保留，玩家设 0 仍视为禁用）。
///     ACP 未加载时完全不动；它的方法签名变了就只 Warn 并跳过，不影响本体启动。
/// </summary>
internal static class AncientConfigsPlusCompat
{
    private const string ConfigTypeName = "AncientConfigsPlus.AncientConfigsPlusCode.AncientConfigsPlusConfig";
    private const string HarmonyId = "com.cutesakiko.ancientconfigsplus";
    private const int HiveSlot = 2;

    private static readonly object Gate = new();
    private static bool _hooked;
    private static bool _applied;
    private static bool _warnedMalformed;

    public static void Init()
    {
        lock (Gate)
        {
            if (!_hooked)
            {
                _hooked = true;
                // 我们可能比 ACP 先初始化：它稍后装进来时再试一次。
                AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
                {
                    if (string.Equals(args.LoadedAssembly.GetName().Name, "AncientConfigsPlus",
                            StringComparison.Ordinal))
                        TryApply(args.LoadedAssembly);
                };
            }
        }
        TryApply();
    }

    public static void TryApply(Assembly? hint = null)
    {
        if (_applied) return;
        lock (Gate)
        {
            if (_applied) return;

            Type? configType = null;
            try
            {
                if (hint != null) configType = hint.GetType(ConfigTypeName, false);
                if (configType == null)
                {
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        configType = assembly.GetType(ConfigTypeName, false);
                        if (configType != null) break;
                    }
                }
                if (configType == null) return;

                var getAncients = AccessTools.Method(configType, "GetAncientsForSlot");
                var parseWeights = AccessTools.Method(configType, "ParseWeights");
                if (getAncients == null || parseWeights == null)
                {
                    if (!_warnedMalformed)
                    {
                        _warnedMalformed = true;
                        Entry.Logger.Warn(
                            "[Compat] Ancient Configs Plus detected but GetAncientsForSlot/ParseWeights not found; compatibility hook skipped.");
                    }
                    return;
                }

                var harmony = new Harmony(HarmonyId);
                harmony.Patch(getAncients,
                    postfix: new HarmonyMethod(typeof(AncientConfigsPlusCompat), nameof(GetAncientsForSlotPostfix)));
                harmony.Patch(parseWeights,
                    postfix: new HarmonyMethod(typeof(AncientConfigsPlusCompat), nameof(ParseWeightsPostfix)));
                _applied = true;
                Entry.Logger.Info("[Compat] Ancient Configs Plus detected: AnotherSelf added to the Act 2 ancient pool.");
            }
            catch (Exception ex)
            {
                if (!_warnedMalformed)
                {
                    _warnedMalformed = true;
                    Entry.Logger.Warn($"[Compat] Ancient Configs Plus hook failed: {ex}");
                }
            }
        }
    }

    /// <summary>ACP 候选池 Postfix：Act 2（Hive）末尾补 AnotherSelf；配置在此处读，实时跟随本体的自定义先古开关。</summary>
    private static void GetAncientsForSlotPostfix(int __0, ref List<AncientEventModel> __result)
    {
        // __0 = ACP 的 slot 参数（1=第一幕、2=第二幕/Hive、3=第三幕）；按位置注入，不依赖 ACP 的形参名。
        if (__0 != HiveSlot || !ModConfig.EnableCustomAncients) return;
        if (__result == null) __result = new List<AncientEventModel>();
        var ancient = ModelDb.AncientEvent<AnotherSelf>();
        if (!__result.Contains(ancient)) __result.Add(ancient);
    }

    /// <summary>
    ///     ACP 权重 Postfix：Act 2 已有正权重但缺 AnotherSelf 的键时按默认权重 1 补上（显式 0 不覆盖）。
    ///     原字典没有任何正权重时不碰：ACP 会用 GetDefaultWeights（其池已含 AnotherSelf）或均匀回退；
    ///     这里提前加键会让它误判"已有配置"，把其它先古全按权重 0 剔掉。
    /// </summary>
    private static void ParseWeightsPostfix(int __0, ref Dictionary<string, int> __result)
    {
        if (__0 != HiveSlot || !ModConfig.EnableCustomAncients) return;
        if (__result == null) return;
        var hasPositiveWeight = false;
        foreach (var weight in __result.Values)
        {
            if (weight <= 0) continue;
            hasPositiveWeight = true;
            break;
        }
        if (!hasPositiveWeight) return;
        if (!__result.ContainsKey(nameof(AnotherSelf)))
            __result[nameof(AnotherSelf)] = 1;
    }
}
