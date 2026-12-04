using System.Text;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>把 RoleEffects 拼成玩家看到的效果文案；L3 内置表与动态解析共用同一套措辞。</summary>
public static class RoleEffectText
{
    private static readonly string[] HighlightWords =
    [
        "格挡", "力量", "敏捷", "荆棘", "易伤", "脆弱", "虚弱", "缩小"
    ];

    public static string Build(RoleEffects effects)
    {
        var sb = new StringBuilder();
        var e = effects;

        if (e.Damage > 0)
            sb.Append($"造成 {e.Damage} 点伤害").Append(e.Hits > 1 ? $" {e.Hits} 次" : "").Append("。");

        if (e.Block > 0) sb.Append($"获得 {e.Block} 点格挡。");

        var temporary = false;
        if (e.Strength > 0)
        {
            sb.Append($"获得 {e.Strength} 点力量。");
            temporary = true;
        }

        if (e.Dexterity > 0)
        {
            sb.Append($"获得 {e.Dexterity} 点敏捷。");
            temporary = true;
        }

        if (e.Thorns > 0)
        {
            sb.Append($"获得 {e.Thorns} 点荆棘。");
            temporary = true;
        }

        if (temporary && e.TemporaryBuffs) sb.Append("扮演结束时失去。");

        var debuffed = false;
        if (e.Vulnerable > 0) { sb.Append($"给予所有敌人 {e.Vulnerable} 层易伤。"); debuffed = true; }
        if (e.Frail > 0) { sb.Append($"给予所有敌人 {e.Frail} 层脆弱。"); debuffed = true; }
        if (e.Weak > 0) { sb.Append($"给予所有敌人 {e.Weak} 层虚弱。"); debuffed = true; }
        if (e.Shrink > 0) { sb.Append($"给予所有敌人 {e.Shrink} 层缩小。"); debuffed = true; }
        if (debuffed) sb.Append("扮演结束时失去。");
        if (e.HealAmount > 0) sb.Append($"回复 {e.HealAmount} 点生命。");
        if (e.HealPercent) sb.Append("回复 10% 已损失生命。");

        return sb.ToString();
    }

    /// <summary>显示时统一给状态词染 gold；写死的 L3 文本和动态生成文本都走这里。可重复调用。</summary>
    public static string Goldify(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        foreach (var word in HighlightWords)
        {
            var wrapped = $"[gold]{word}[/gold]";
            text = text.Replace(wrapped, word).Replace(word, wrapped);
        }
        return text;
    }
}
