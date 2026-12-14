using CuteSakikoMod.CuteSakikoModCode.Powers.Basic;
using CuteSakikoMod.CuteSakikoModCode.Systems;
using CuteSakikoMod.CuteSakikoModCode.Systems.Memory;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     水中倒影的假面：
///     每场战斗开始时随机确定身份（0=丰川祥子，1=Oblivionis，2=……我就是我）。
///     身份 0：每回合获得 1 张回忆，且回忆牌打出后费用不再增长；
///     身份 1：每回合获得 1 点额外能量；
///     身份 2：每回合获得 5 层压力，且自己每层压力额外提高 5% 受到的伤害。
/// </summary>
public sealed class WaterMask : CuteSakikoEventRelic
{
    public const int SakikoIdentity = 0;
    public const int OblivionisIdentity = 1;
    public const int MyselfIdentity = 2;

    private int _currentIdentity;

    public override RelicRarity Rarity => RelicRarity.Event;

    /// <summary>当前身份：0=丰川祥子，1=Oblivionis，2=……我就是我。</summary>
    public int CurrentIdentity => _currentIdentity;

    /// <summary>身份 0 激活时，回忆牌打出后费用不增长。</summary>
    public bool PreventsMemoryCostGrowth => IsMutable && _currentIdentity == SakikoIdentity;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get { yield return new DynamicVar("Identity", 0m); }
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips
    {
        get
        {
            var title = new LocString("relics", "CUTE_SAKIKO_MOD_RELIC_WATER_MASK.hover_title");
            var desc = new LocString("relics", "CUTE_SAKIKO_MOD_RELIC_WATER_MASK.hover_desc");
            yield return new HoverTip(title, desc);
        }
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (!IsMutable || player != Owner) return;
        // 每场战斗第一回合、开局手牌抽完后抽取身份并立即生效。
        // 不在 BeforeCombatStart 里抽：那个钩子如果不进战斗面板流程就看不到身份变化；
        // 挂在每场第一回合 AfterPlayerTurnStart，保证每场都重抽且与效果同一时点。
        if (player.PlayerCombatState?.TurnNumber == 1)
            SetIdentity(player.RunState.Rng.CombatCardSelection.NextInt(3));

        switch (_currentIdentity)
        {
            case SakikoIdentity:
                await MemoryCmd.Recall(choiceContext, player, false, 1, false, false, null, true);
                break;
            case OblivionisIdentity:
                await PlayerCmd.GainEnergy(1m, player);
                break;
            case MyselfIdentity:
                if (player.Creature == null) return;
                await PressureCmd.Apply(choiceContext, player.Creature, 5m, player.Creature, null);
                break;
        }

        Flash();
    }

#if CSK_GAME_108_OR_NEWER
    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
#else
    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
#endif
    {
        if (!IsMutable || _currentIdentity != MyselfIdentity) return 0m;

        var owner = Owner;
        if (owner?.Creature == null || target != owner.Creature) return 0m;

        var pressure = owner.Creature.GetPower<PressurePower>();
        if (pressure == null) return 0m;

        return amount * (pressure.Amount * 0.05m);
    }

    private void SetIdentity(int identity)
    {
        _currentIdentity = identity;
        if (DynamicVars.TryGetValue("Identity", out var identityVar))
            identityVar.BaseValue = identity;
        InvokeDisplayAmountChanged();
    }
}
