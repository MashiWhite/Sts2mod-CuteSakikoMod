using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Others;
using CuteSakikoMod.CuteSakikoModCode.Pools;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;
using STS2RitsuLib.Scaffolding.Content;

namespace CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;

/// <summary>
///     角色卡：任务类型 Token；-1 费、不显示费用；只在剧本堆内。
///     标题/描述/卡面按 RoleId 动态；没有具体角色时用「莫提斯的演技」占位。
/// </summary>
[RegisterCard(typeof(CuteSakikoTokenCardPool), Inherit = true)]
public sealed class RoleCard : ModCardTemplate
{
    private const string DefaultTitleKey = "CUTE_SAKIKO_MOD_CARD_ROLE_CARD.defaultTitle";
    private const string DefaultDescriptionKey = "CUTE_SAKIKO_MOD_CARD_ROLE_CARD.defaultDescription";
    private const string FallbackTitle = "莫提斯的演技";
    private const string FallbackDescription = "[red]她的一举一动，都是演技。[/red]";

    public RoleCard() : base(-1, CardType.Quest, CardRarity.Token, TargetType.Self)
    {
    }

    public override CardAssetProfile AssetProfile => this.CardAssetProfile();

    [SavedProperty]
    public string RoleId { get; set; } = "";

    public override string Title
    {
        get
        {
            var title = RoleCatalog.Get(RoleId)?.Title ?? LocOr(DefaultTitleKey, FallbackTitle);
            return IsUpgraded ? title + "+" : title;
        }
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords
    {
        get { yield return CutesakiKeywords.Role.GetModCardKeyword(); }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get { yield return new StringVar("RoleEffect", EffectTextOrDefault(RoleId)); }
    }

    public override string? CustomPortraitPath
    {
        get
        {
            var role = RoleCatalog.Get(RoleId);
            var basePath = "res://CuteSakikoMod/images/cards/roles/base_role.png";
            if (role == null)
                return ResourceLoader.Exists(basePath) ? basePath : CardModel.MissingPortraitPath;

            var key = role.PortraitKey;
            // 召唤意图用 both 合成图；普通意图用 owner 图（同怪物不同意图共用）。
            if (role.IsSummon && !string.IsNullOrEmpty(role.SecondMonsterName))
            {
                var both = $"res://CuteSakikoMod/images/cards/roles/{key}_both.png";
                if (ResourceLoader.Exists(both)) return both;
            }

            var path = $"res://CuteSakikoMod/images/cards/roles/{key}.png";
            if (ResourceLoader.Exists(path)) return path;

            // 用户之后会绘制的基础卡面；没有具体怪物图时也用它。
            return ResourceLoader.Exists(basePath) ? basePath : CardModel.MissingPortraitPath;
        }
    }

    public void SyncRole(string roleId)
    {
        RoleId = roleId;
        if (DynamicVars.TryGetValue("RoleEffect", out var effectVar) && effectVar is StringVar text)
            text.StringValue = EffectTextOrDefault(roleId);
    }

    /// <summary>读档/重载后刷新描述变量（DynamicVars 不随存档恢复）。</summary>
    public void RefreshRoleText()
    {
        if (DynamicVars.TryGetValue("RoleEffect", out var effectVar) && effectVar is StringVar text)
        {
            var expected = EffectTextOrDefault(RoleId);
            if (!string.Equals(text.StringValue, expected, StringComparison.Ordinal))
                text.StringValue = expected;
        }
    }
    private string EffectTextOrDefault(string roleId)
    {
        var role = RoleCatalog.Get(roleId);
        if (role == null)
            return LocOr(DefaultDescriptionKey, FallbackDescription);

        // 召唤类：名字全部运行时取本地化（中文「莫提斯 / 眼牙怪」，英文「Mortis / Eye With Teeth」），
        // 避免写死 Mortis、EyeWithTeeth 或「负面部分跳过」。
        if (role.IsSummon && !string.IsNullOrEmpty(role.SecondMonsterName))
        {
            var template = LocOr(
                "CUTE_SAKIKO_MOD_CARD_ROLE_CARD.summonTemplate",
                "召唤[gold]{0}[/gold]玩偶，复制[gold]{1}[/gold]的意图和能力。");
            var mortis = LocOr("CUTE_SAKIKO_MOD_CARD_ROLE_CARD.mortisName", "莫提斯");
            var target = RoleCatalog.LocalizedMonsterName(role.SecondMonsterName);
            return string.Format(template, mortis, target);
        }

        var text = IsUpgraded && !string.IsNullOrWhiteSpace(role.EffectTextUpgraded)
            ? role.EffectTextUpgraded
            : role.EffectText;
        return RoleEffectText.Goldify(text);
    }

    private static string LocOr(string key, string fallback)
    {
        try
        {
            var text = LocString.GetIfExists("cards", key)?.GetFormattedText();
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }
        catch
        {
            return fallback;
        }
    }

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
        => Task.CompletedTask;
}
