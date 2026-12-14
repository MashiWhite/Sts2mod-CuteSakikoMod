using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using SmartFormat;
using SmartFormat.Core.Extensions;

namespace CuteSakikoMod.CuteSakikoModCode.Localization;

/// <summary>
///     力量图标格式化器：把「力量」这个词换成统一的力量图标，数字仍由 diff()/调用方负责。
///     用法：{StrengthPower:diff()}{StrengthPower:strengthIcon()}
/// </summary>
public sealed class StrengthIconFormatter : IFormatter
{
    private const string Icon = "[img]CuteSakikoMod/images/ui/text/text_strength.png[/img]";

    public string Name
    {
        get => "strengthIcon";
        set => throw new NotImplementedException();
    }

    public bool CanAutoDetect { get; set; }

    public bool TryEvaluateFormat(IFormattingInfo formattingInfo)
    {
        formattingInfo.Write(Icon);
        return true;
    }
}

/// <summary>
///     敏捷图标格式化器：把「敏捷」这个词换成统一的敏捷图标，数字仍由 diff()/调用方负责。
///     用法：{DexterityPower:diff()}{DexterityPower:dexterityIcon()}
/// </summary>
public sealed class DexterityIconFormatter : IFormatter
{
    private const string Icon = "[img]CuteSakikoMod/images/ui/text/text_dexterity.png[/img]";

    public string Name
    {
        get => "dexterityIcon";
        set => throw new NotImplementedException();
    }

    public bool CanAutoDetect { get; set; }

    public bool TryEvaluateFormat(IFormattingInfo formattingInfo)
    {
        formattingInfo.Write(Icon);
        return true;
    }
}

/// <summary>
///     把两个图标 formatter 挂到 LocManager 的 SmartFormatter 上。
///     LocManager 在 mod 加载前已经初始化过，所以 Entry.Init 里要主动调一次 EnsureInitialized；
///     语言切换会重新 LoadLocFormatters，再用 Postfix 补一次。
/// </summary>
internal static class LocManagerIconFormatters
{
    private static readonly ConditionalWeakTable<SmartFormatter, object> Patched = new();

    public static void EnsureInitialized()
    {
        Ensure(Smart.Default);
        try
        {
            var field = AccessTools.Field(typeof(LocManager), "_smartFormatter");
            if (field?.GetValue(null) is SmartFormatter formatter)
                Ensure(formatter);
        }
        catch
        {
            // LocManager 尚未初始化时忽略；LoadLocFormatters 的 Postfix 会再补一次。
        }
    }

    public static void Ensure(SmartFormatter? formatter)
    {
        if (formatter is null) return;
        if (!Patched.TryAdd(formatter, new object())) return;
        formatter.AddExtensions(new IFormatter[]
        {
            new StrengthIconFormatter(),
            new DexterityIconFormatter()
        });
    }
}

[HarmonyPatch(typeof(LocManager), "LoadLocFormatters")]
internal static class LocManagerLoadFormattersPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        LocManagerIconFormatters.EnsureInitialized();
    }
}
