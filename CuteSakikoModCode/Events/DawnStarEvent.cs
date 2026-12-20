using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Compat;
using CuteSakikoMod.CuteSakikoModCode.Nodes;
using CuteSakikoMod.CuteSakikoModCode.Relics.Event;
using CuteSakikoMod.CuteSakikoModCode.Systems.DawnStar;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Events;

[RegisterSharedEvent]
public sealed class DawnStarEvent : CuteSakikoEvent
{
    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: "res://CuteSakikoMod/images/events/dawn_star.png"
    );

    /// <summary>联机共享事件：整队投票选出同一初始选项。</summary>
    public override bool IsShared => true;

    protected override bool NeedsModCharacter => false;

    protected override bool IsAllowedInternal(IRunState runState) => true;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        return new List<EventOption>
        {
            new EventOption(this, PlayRoulette, InitialOptionKey("PLAY_ROULETTE")),
            new EventOption(this, SnatchChips, InitialOptionKey("SNATCH_CHIPS")).ThatDoesDamage(8m)
        };
    }

    private async Task PlayRoulette()
    {
        var owner = Owner!;
        DawnStarRouletteScreen.OpenIfNeeded();
        await DawnStarRouletteSession.EnsureSessionAsync(owner.RunState);

        var info = DawnStarRouletteSession.GetPlayer(owner.NetId);
        DawnStarRouletteScreen.CloseIfOpen();

        if (info == null)
        {
            // 理论上不应发生；兜底避免卡死。
            SetEventFinished(PageDescription("ESCAPE_SAFE"));
            return;
        }

        if (info.Outcome == DawnStarRouletteRules.OutcomeExchange)
        {
            // 先清 TgwCard 欠款再按最终金币调账，避免 GainGold 被旧欠款的收益惩罚二次打折。
            TgwLoanService.RepayFromRoulette(owner);
            await PlayerCmd.SetGold(info.Cash + info.Payout, owner);
            SetEventFinished(PageDescription("EXCHANGE_LEAVE"));
            return;
        }

        if (info.Outcome == DawnStarRouletteRules.OutcomeEscapeSafe)
        {
            await PlayerCmd.SetGold(0, owner);
            SetEventFinished(PageDescription("ESCAPE_SAFE"));
            return;
        }

        if (info.Outcome == DawnStarRouletteRules.OutcomeEscapeCaught)
        {
            await PlayerCmd.SetGold(0, owner);
            var pct = info.EscapeDamagePercent;
            if (pct > 0 && owner.Creature != null)
            {
                // 按“当前 HP”的百分比扣血，并严格夹到至少剩 1 HP（不会致死）。
                // 直接 SetCurrentHp 避免额外增伤/易伤导致溢出到 0；始终保留 1 点生命。
                var currentHp = owner.Creature.CurrentHp;
                if (currentHp > 1)
                {
                    var rawDamage = (int)Math.Ceiling(currentHp * pct / 100m);
                    var damage = Math.Min(rawDamage, currentHp - 1);
                    if (damage > 0)
                    {
                        var nextHp = Math.Max(1, currentHp - damage);
                        await CreatureCmd.SetCurrentHp(owner.Creature, nextHp);
                    }
                }
            }
            SetEventFinished(PageDescription("ESCAPE_CAUGHT"));
            return;
        }

        SetEventFinished(PageDescription("ESCAPE_SAFE"));
    }

    private async Task SnatchChips()
    {
        var owner = Owner!;
        await DamageCompat.Damage(
            new ThrowingPlayerChoiceContext(),
            owner.Creature,
            8m,
            ValueProp.Unblockable | ValueProp.Unpowered,
            null,
            null
        );
        await PlayerCmd.GainGold(50, owner);
        SetEventFinished(PageDescription("SNATCH_RESULT"));
    }

}
