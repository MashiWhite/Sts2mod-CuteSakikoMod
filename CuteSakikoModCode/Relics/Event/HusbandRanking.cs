using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace CuteSakikoMod.CuteSakikoModCode.Relics.Event;

/// <summary>
///     最想当老公的榜单：
///     每场战斗第一回合开始时（开局手牌抽完后），额外抽 3 张牌，然后升级当前全部手牌（含刚抽到的 3 张）。
/// </summary>
public sealed class HusbandRanking : CuteSakikoEventRelic
{
    private const decimal ExtraDraw = 3m;

    private bool _triggeredThisCombat;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override async Task BeforeCombatStart()
    {
        await base.BeforeCombatStart();
        _triggeredThisCombat = false;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (!IsMutable || player != Owner || _triggeredThisCombat) return;
        if (Owner?.PlayerCombatState?.TurnNumber != 1) return;

        _triggeredThisCombat = true;

        // SetupPlayerTurn 在调用 Hook.AfterPlayerTurnStart 之前已经抽完开局手牌；
        // 这里先额外抽 3 张，再升级抽完后的全部手牌（包括这 3 张）。
        await CardPileCmd.Draw(choiceContext, ExtraDraw, player);
        if (player.PlayerCombatState == null) return;

        foreach (var card in PileType.Hand.GetPile(player).Cards
                     .Where(card => card.IsUpgradable && !card.IsUpgraded)
                     .ToList())
        {
            CardCmd.Upgrade(card);
        }

        Flash();
    }
}
