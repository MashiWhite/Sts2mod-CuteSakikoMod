using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Archetypes;
using CuteSakikoMod.CuteSakikoModCode.Character.Mujica;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using HarmonyLib;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace CuteSakikoMod.CuteSakikoModCode.Patches.Mutsumi;

/// <summary>
///     睦的流派卡池过滤骨架：不换 CardPool 对象，只在奖励生成时给
///     <see cref="CardCreationOptions.CardPoolFilter" /> 叠一层「通用卡 + 当前流派卡」。
///     覆盖战斗奖励、商店、事件奖励（它们最终都走 CardFactory.CreateForReward）。
/// </summary>
[HarmonyPatch(typeof(CardFactory), nameof(CardFactory.CreateForReward),
    [typeof(Player), typeof(int), typeof(CardCreationOptions)])]
public static class MutsumiArchetypeRewardPatch
{
    // 个别卡牌奖励（如「交给你了」故意只给另一面流派）不走当前流派过滤；
    // 用 WeakTable 标记 options 实例：CardReward 内部 Options/RerollOptions 复用同一实例，reroll 也不会失效。
    private static readonly ConditionalWeakTable<CardCreationOptions, object> BypassOptions = new();

    internal static void MarkRewardFilterBypass(CardCreationOptions options)
    {
        BypassOptions.AddOrUpdate(options, new object());
    }

    private static void Prefix(Player player, CardCreationOptions options)
    {
        if (player?.Character is not CuteMutsumi) return;
        if (BypassOptions.TryGetValue(options, out _)) return;

        var choice = MutsumiArchetypeChoice.Get(player);
        var previous = options.CardPoolFilter;
        Func<CardModel, bool> filter = card => (previous?.Invoke(card) ?? true) && IsAllowed(card, choice);
#if CSK_GAME_111_OR_NEWER
        options.WithFilter(filter);
#else
        options.WithCardPools(options.CardPools, filter);
#endif
    }

    private static bool IsAllowed(CardModel card, MutsumiArchetype choice)
    {
        return card is not IMutsumiArchetypeCard tagged || tagged.Archetype == choice;
    }
}
