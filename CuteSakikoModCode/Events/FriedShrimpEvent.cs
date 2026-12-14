using System;
using CuteSakikoMod.CuteSakikoModCode.Encounters.Event;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event.Doll;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class FriedShrimpEvent : CuteSakikoEvent
{
    private IHoverTip[]? _dollHoverTips;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/fried_shrimp.png"
    );

    public override bool IsShared => true;

    /// <summary>无角色门槛（仅有章节门槛），归“普通事件”。</summary>
    protected override bool NeedsModCharacter => false;

    protected override bool IsAllowedInternal(IRunState runState)
    {
        return runState.CurrentActIndex >= 1;
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        _dollHoverTips ??= HoverTipFactory.FromRelic<TianSuLuoDoll>()
            .Concat(HoverTipFactory.FromRelic<TianXiangLuoDoll>())
            .Concat(HoverTipFactory.FromRelic<AraluoDoll>())
            .ToArray();
        var healAmount = Owner?.Creature == null ? 0m : Math.Floor(Owner.Creature.MaxHp * 0.3m);

        return new List<EventOption>
        {
            new(this, CrossBush, InitialOptionKey("CROSS_BUSH"), _dollHoverTips),
            new(this, Detour, InitialOptionKey("DETOUR")),
            OptionWithVars("INITIAL", "REST_HERE", RestHere, d => d.Add("Heal", healAmount))
        };
    }

    private Task CrossBush()
    {
        // ★ 把奖励交给战斗同步器统一管理
        var extraRewards = new List<Reward>
        {
            new RelicReward(ModelDb.Relic<TianSuLuoDoll>().ToMutable(), Owner!),
            new RelicReward(ModelDb.Relic<TianXiangLuoDoll>().ToMutable(), Owner!),
            new RelicReward(ModelDb.Relic<AraluoDoll>().ToMutable(), Owner!)
        };

        EnterCombatWithoutExitingEvent<LuoEncounterCrossBush>(
            extraRewards,
            true
        );
        return Task.CompletedTask;
    }

    private async Task RestHere()
    {
        var healAmount = Math.Floor(Owner!.Creature.MaxHp * 0.3m);
        await CreatureCmd.Heal(Owner.Creature, healAmount);

        EnterCombatWithoutExitingEvent<LuoEncounterRestHere>(
            Array.Empty<Reward>(),
            true
        );
    }

    private async Task Detour()
    {
        await DamageCompat.Damage(
            new ThrowingPlayerChoiceContext(),
            Owner!.Creature,
            8m,
            ValueProp.Unblockable | ValueProp.Unpowered,
            null,
            null
        );

        // ⚠️ 兼容 DirectConnectIP 离线托管（2026-11-08）：托管玩家的远程选择固定返回
        //    Index 类型，FromDeckForRemoval 会抛异常卡死事件 → 对托管玩家跳过选牌。
        //    未装该 mod 时恒 false，行为完全不变。
        if (!IsTakenOverByDirectConnect(Owner))
        {
            var selected = await CardSelectCmd.FromDeckForRemoval(
                Owner,
                new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, 1)
            );
            var card = selected.FirstOrDefault();
            if (card != null) await CardPileCmd.RemoveFromDeck(card);
        }

        SetEventFinished(PageDescription("DETOUR_DESC"));
    }

    public override Task Resume(AbstractRoom room)
    {
        if (room is not CombatRoom combatRoom)
            return Task.CompletedTask;

        if (combatRoom.Encounter is LuoEncounterCrossBush)
            // ★ 奖励已由 extraRewards 统一发放，这里只负责结束事件
            SetEventFinished(PageDescription("CROSS_BUSH_WIN"));
        else if (combatRoom.Encounter is LuoEncounterRestHere) SetEventFinished(PageDescription("REST_HERE_WIN"));

        return Task.CompletedTask;
    }

    private LocString PageDescription(string pageKey)
    {
        return L10NLookup($"{Id.Entry}.pages.{pageKey}.description");
    }
}
