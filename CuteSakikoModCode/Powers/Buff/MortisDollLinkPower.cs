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

    public override decimal ModifyHpLostAfterOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || amount <= 0) return amount;

        var player = Owner.Player;
        var doll = player?.PlayerCombatState?.GetPet<MortisDoll>();
        if (doll == null || !doll.IsAlive) return amount;

        // 玩偶吃同一笔未格挡伤害；玩家伤害不转移、不减免。
        _ = DamageCompat.Damage(
            new ThrowingPlayerChoiceContext(),
            doll,
            amount,
            ValueProp.Unpowered,
            null,
            null,
            null);

        MortisDollUI.Refresh(player);

        return amount;
    }
}
