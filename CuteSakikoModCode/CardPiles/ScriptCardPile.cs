using System.Reflection;
using HarmonyLib;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using CuteSakikoMod.CuteSakikoModCode.Pools;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.CardPiles;
using STS2RitsuLib.CardPiles.Nodes;
using STS2RitsuLib.Content;

namespace CuteSakikoMod.CuteSakikoModCode.CardPiles;

/// <summary>
///     剧本牌堆：顶部栏（牌堆之后），只放角色卡；Mortis 初始遗物「多言」整局保存角色 id。
///     开局 5 条从 RoleCatalog 随机；每个战斗从遗物数据重建。
/// </summary>
public sealed class ScriptCardPile
{
    private static readonly Dictionary<Player, ModCardPile> _cachedByPlayer = new();

    /// <summary>顶栏上的剧本堆按钮，用于回合开始扮演预览的飞回动画。</summary>
    public static NModCardPileButton? Button { get; private set; }
    private static readonly HashSet<ModCardPile> _populatingPiles = new();

    private static readonly Lazy<Func<PileType, Player?, ModCardPile?>> _resolveFunc = new(() =>
    {
        var storageType = typeof(ModCardPileRegistry).Assembly.GetType("STS2RitsuLib.CardPiles.ModCardPileStorage");
        if (storageType == null)
            throw new InvalidOperationException("Cannot find ModCardPileStorage type.");
        var method = storageType.GetMethod("Resolve", BindingFlags.Public | BindingFlags.Static);
        if (method == null)
            throw new InvalidOperationException("Cannot find Resolve method.");
        return (Func<PileType, Player?, ModCardPile?>)Delegate.CreateDelegate(
            typeof(Func<PileType, Player?, ModCardPile?>), method);
    });

    public static void Register(string modId)
    {
        var registry = ModCardPileRegistry.For(modId);
        registry.RegisterOwned("Script", new ModCardPileSpec
        {
            // 跨战斗保留（和牌组一样挂在 Player 上），战斗外也能从顶栏打开。
            Scope = ModCardPileScope.RunPersistent,
            Style = ModCardPileUiStyle.TopBarDeck,
            Anchor = new ModCardPileAnchor(ModCardPileAnchorKind.TopBarAfterDeck),
            IconPath = "res://CuteSakikoMod/images/ui/cardpiles/script_pile_icon.png",
            VisibleWhen = ctx => ctx.Player != null && RoleStorage.HasRoles(ctx.Player)
        });
    }

    public static ModCardPile? Get(Player player)
    {
        if (player == null) return null;
        if (_cachedByPlayer.TryGetValue(player, out var cached) && cached != null)
            return cached;

        var id = ModContentRegistry.GetQualifiedCardPileId(Entry.ModId, "Script");
        if (!ModCardPileRegistry.TryGet(id, out var definition)) return null;

        ModCardPile? pile;
        try
        {
            pile = _resolveFunc.Value.Invoke(definition.PileType, player);
        }
        catch (Exception ex)
        {
            Log.Error($"[ScriptCardPile] Failed to resolve pile: {ex.Message}");
            return null;
        }

        if (pile != null) _cachedByPlayer[player] = pile;
        return pile;
    }

    public static async Task EnsureInitializedAsync(Player player)
    {
        var pile = Get(player);
        if (pile == null) return;
        if (pile.Cards.Count > 0) return;
        await PopulateAsync(player, pile);
    }

    public static async Task PopulateAsync(Player player, ModCardPile pile)
    {
        lock (_populatingPiles)
        {
            if (!_populatingPiles.Add(pile)) return;
        }

        try
        {
            var roleIds = RoleStorage.GetRoles(player);
            if (roleIds.Count == 0) return;
            var targetPool = ModelDb.AllCardPools
                .OfType<CuteSakikoTokenCardPool>()
                .FirstOrDefault();
            var template = targetPool?.AllCards.OfType<RoleCard>().FirstOrDefault();
            if (template == null)
            {
                Log.Error("[ScriptCardPile] Cannot find RoleCard template! Aborting population.");
                return;
            }

            foreach (var c in pile.Cards.ToList())
                pile.RemoveInternal(c, true);

            var seen = new HashSet<string>();
            foreach (var roleId in roleIds)
            {
                if (!seen.Add(roleId)) continue;
                // 本场战斗被暂时移除的角色不补回（否则回合开始时重新填充会把它们带回来）。
                if (RoleStorage.IsRemovedForCombat(player, roleId)) continue;
                var card = player.RunState.CreateCard(template, player);
                if (card is RoleCard role) role.SyncRole(roleId);
                ApplyUpgrade(card, RoleStorage.IsRoleUpgraded(player, roleId));
                pile.AddInternal(card);
            }

            pile.InvokeCardAddFinished();
            await RolePortraitRenderer.EnsureForRoles(player);
        }
        finally
        {
            lock (_populatingPiles)
            {
                _populatingPiles.Remove(pile);
            }
        }
    }

    /// <summary>
    ///     移除一张角色卡。默认通知扮演系统做回退（正在扮演的角色牌消失 → 立刻失去扮演效果）；
    ///     战斗结束清理临时角色时传 <paramref name="notifyRoleSystem" /> = false。
    /// </summary>
    public static void RemoveRoleCard(Player player, string roleId, bool notifyRoleSystem = true)
    {
        var pile = Get(player);
        if (pile == null) return;
        var removed = false;
        foreach (var card in pile.Cards.OfType<RoleCard>().Where(c => c.RoleId == roleId).ToList())
        {
            pile.RemoveInternal(card, true);
            removed = true;
        }
        pile.InvokeCardAddFinished();
        if (removed && notifyRoleSystem)
            _ = RoleActivation.OnRoleCardRemoved(player, roleId);
    }
    public static void Clear()
    {
        _cachedByPlayer.Clear();
        lock (_populatingPiles)
        {
            _populatingPiles.Clear();
        }
    }

    /// <summary>解析器观察到新角色时，往剧本堆补一张角色卡。</summary>
    public static void AddRoleCard(Player player, string roleId, bool upgraded = false)
    {
        var pile = Get(player);
        if (pile == null) return;
        if (RoleStorage.IsRemovedForCombat(player, roleId)) return;

        var existing = pile.Cards.OfType<RoleCard>().FirstOrDefault(c => c.RoleId == roleId);
        if (existing != null)
        {
            // 已经有一张在堆里：升级请求只把现有卡升级，不重复加卡。
            ApplyUpgrade(existing, upgraded);
            if (upgraded) RolePortraitRenderer.RefreshRoleCards(player);
            return;
        }

        var targetPool = ModelDb.AllCardPools
            .OfType<CuteSakikoTokenCardPool>()
            .FirstOrDefault();
        var template = targetPool?.AllCards.OfType<RoleCard>().FirstOrDefault();
        if (template == null) return;

        var card = player.RunState.CreateCard(template, player);
        if (card is RoleCard role) role.SyncRole(roleId);
        ApplyUpgrade(card, upgraded);
        pile.AddInternal(card);
        pile.InvokeCardAddFinished();
        _ = RolePortraitRenderer.EnsureForRoles(player);
    }

    /// <summary>角色卡升级：升级后刷新描述（升级版效果文案由 RoleDef.EffectTextUpgraded 提供）。</summary>
    private static void ApplyUpgrade(CardModel card, bool upgraded)
    {
        if (!upgraded || card.IsUpgraded || !card.IsUpgradable) return;
        card.UpgradeInternal();
        card.FinalizeUpgradeInternal();
        if (card is RoleCard role) role.RefreshRoleText();
    }
    [HarmonyPatch(typeof(NModCardPileButton), nameof(NModCardPileButton.Initialize))]
    private static class ButtonInitializePatch
    {
        public static void Postfix(NModCardPileButton __instance, Player player)
        {
            if (__instance.Definition?.Id.EndsWith("_CARDPILE_SCRIPT") == true)
                Button = __instance;
        }
    }
}
