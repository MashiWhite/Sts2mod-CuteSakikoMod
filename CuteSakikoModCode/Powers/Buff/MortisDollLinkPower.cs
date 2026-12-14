using CuteSakikoMod.CuteSakikoModCode.Compat;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Normal;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Commands;using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Powers.Buff;

/// <summary>
///     玩家与 Mortis 玩偶的伤害共享：玩家受到的未格挡伤害，玩偶也扣同一笔。
///     不转移玩家伤害（不像 Osty 的 DieForYouPower）。
/// </summary>
public sealed class MortisDollLinkPower : CuteSakikoModPower
{
    public override PowerAssetProfile AssetProfile => this.PowerAssetProfile();

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>记录致死一击的未格挡伤害，供 AfterDeath 补结算。</summary>
    private int _pendingLethalDamage;

    public override decimal ModifyHpLostAfterOstyLate(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource
#if STS2_AT_LEAST_0_115_0
        , DamagePreviewTiming timing
#endif
        )
    {
        if (target != Owner) return amount;

#if STS2_AT_LEAST_0_115_0
        if (timing != DamagePreviewTiming.None) return amount;
#endif

        if (amount <= 0 || Owner.CurrentHp <= 0)
        {
            _pendingLethalDamage = 0;
            return amount;
        }

        // 只有这一击足以致死时才需要补结算；非致死交给 AfterDamageReceived。
        _pendingLethalDamage = amount >= Owner.CurrentHp
            ? (int)Math.Ceiling(amount)
            : 0;

        return amount;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner) return;

        _pendingLethalDamage = 0;

        // UnblockedDamage 只含实际掉血，OverkillDamage 另算；两者相加才是这一笔伤害。
        var sharedDamage = result.UnblockedDamage + result.OverkillDamage;
        if (sharedDamage <= 0) return;

        var player = Owner.Player;
        var doll = player?.PlayerCombatState?.GetPet<MortisDoll>();
        if (doll == null || !doll.IsAlive) return;

        // 玩偶吃同一笔未格挡伤害；玩家伤害不转移、不减免。
        await DamageCompat.Damage(
            choiceContext,
            doll,
            sharedDamage,
            ValueProp.Unpowered,
            null,
            null,
            null);

        MortisDollUI.Refresh(player);
    }

#if STS2_AT_LEAST_0_113_0
    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
#else
    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        bool wasRemovalPrevented,
        float deathAnimLength)
#endif
    {
        if (creature != Owner) return;

        if (wasRemovalPrevented)
        {
            _pendingLethalDamage = 0;
            return;
        }

        var player = Owner.Player;
        var doll = player?.PlayerCombatState?.GetPet<MortisDoll>();

        var sharedDamage = _pendingLethalDamage;
        _pendingLethalDamage = 0;

        if (doll == null || !doll.IsAlive) return;

        // 致死一击也共享；然后无论共享伤害是否打死玩偶，都清掉它，避免死亡玩家的玩偶继续行动。
        if (sharedDamage > 0)
        {
            await DamageCompat.Damage(
                choiceContext,
                doll,
                sharedDamage,
                ValueProp.Unpowered,
                null,
                null,
                null);
        }

        if (doll.IsAlive)
            await CreatureCmd.Kill(doll);

        MortisDollUI.Refresh(player);
    }
}
