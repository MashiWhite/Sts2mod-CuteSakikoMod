using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Enchantments;
using CuteSakikoMod.CuteSakikoModCode.Potions.Saki.Common;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class JuiceEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/juice.png"
    );

    public override bool IsShared => false;

    protected override bool NeedsModCharacter => true;

    protected override bool RequiresMultiplayerToUnlock => true;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = new List<EventOption>(BeginPagedInitialOptions("INITIAL", GoSecond))
        {
            new(this, GoSecond, InitialOptionKey("SKIP_STORY"))
        };
        return options;
    }

    private Task GoSecond()
    {
        var options = new List<EventOption>
        {
            new(this, CleanUp, ModOptionKey("SECOND", "CLEANUP"),
                HoverTipFactory.FromPotion<AsahiBeer>()),
            new(this, Perform, ModOptionKey("SECOND", "PERFORM"),
                HoverTipFactory.FromEnchantment<PlayEnchantment>().ToArray()),
            RelicOptionWithCustomText<JuiceBottom>("SECOND", "STONE", SitByStone)
        };

        SetEventState(PageDescription("SECOND"), options);
        return Task.CompletedTask;
    }

    // 选项 1：获得两瓶「朝日啤酒」（药水栏满时按 TryToProcure 失败，不额外处理）。
    private async Task CleanUp()
    {
        if (Owner == null) return;

        await PotionCmd.TryToProcure<AsahiBeer>(Owner);
        await PotionCmd.TryToProcure<AsahiBeer>(Owner);
        await ShowPagedFinal("CLEANUP_DESC");
    }

    // 选项 2：从牌组中选择三张未附魔的牌，附魔「演奏」。
    private async Task Perform()
    {
        if (Owner == null) return;

        const int count = 3;
        var canonicalEnchantment = ModelDb.Enchantment<PlayEnchantment>();
        var deck = PileType.Deck.GetPile(Owner);

        // 与 GuitarEffectsPedalEvent 的既有写法一致：只允许尚未有附魔的牌。
        var eligibleCount = deck.Cards.Count(card => card.Enchantment == null);
        var take = Math.Min(count, eligibleCount);

        if (take > 0)
        {
            var prefs = new CardSelectorPrefs(PageDescription("SELECT_CARD_TITLE"), take, take)
            {
                RequireManualConfirmation = take > 1
            };

            bool Filter(CardModel? card) => card != null && card.Enchantment == null;

            var selected = await CardSelectCmd.FromDeckForEnchantment(
                Owner,
                canonicalEnchantment,
                take,
                Filter,
                prefs);

            foreach (var card in selected)
            {
                var mutableEnchantment = canonicalEnchantment.ToMutable();
                CardCmd.Enchant(mutableEnchantment, card, 1);
            }
        }

        await ShowPagedFinal("PERFORM_DESC");
    }

    // 选项 3：获得事件遗物「瓶底的一口「果汁？」」。
    private async Task SitByStone()
    {
        if (Owner == null) return;
        await RelicCmd.Obtain(ModelDb.Relic<JuiceBottom>().ToMutable(), Owner);
        await ShowPagedFinal("STONE_DESC");
    }

}
