using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     写着「不◯◯就出不去」的门牌：
///     每场战斗第一次回合开始时，等概率获得随机药水 / 1 能量 / 抽 1 张牌。
/// </summary>
public sealed class DoorSign : CuteSakikoEventRelic
{
    private bool _combatRewardGiven;

    public override RelicRarity Rarity => RelicRarity.Event;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get { yield return new EnergyVar(1); }
    }

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        _combatRewardGiven = false;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || _combatRewardGiven) return;
        _combatRewardGiven = true;

        if (Owner?.RunState == null) return;
        var roll = Owner.RunState.Rng.CombatCardSelection.NextInt(3);

        switch (roll)
        {
            case 0:
            {
                var potion = PotionFactory
                    .CreateRandomPotionInCombat(Owner, Owner.RunState.Rng.CombatPotionGeneration)
                    .ToMutable();
                // 药水栏满时 TryToProcure 失败，不获得、不额外处理。
                await PotionCmd.TryToProcure(potion, Owner);
                break;
            }
            case 1:
                await PlayerCmd.GainEnergy(1m, Owner);
                break;
            default:
                await CardPileCmd.Draw(choiceContext, 1, Owner);
                break;
        }

        Flash();
    }
}
