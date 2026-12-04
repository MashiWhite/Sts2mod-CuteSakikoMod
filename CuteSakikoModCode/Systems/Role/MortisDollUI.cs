using System.Collections.Generic;
using CuteSakikoMod.CuteSakikoModCode.Monsters.Normal;
using CuteSakikoMod.CuteSakikoModCode.Powers.Buff;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     Mortis 玩偶的简洁界面：每个玩家/每只玩偶各一份，只显示名字、意图摘要与 HP。
///     不贴卡图、不贴角色卡描述。
/// </summary>
public static class MortisDollUI
{
    private sealed class Panel
    {
        public Control Root = null!;
        public Label Title = null!;
        public Label Hp = null!;
    }

    private static readonly Dictionary<Creature, Panel> Panels = new();

    public static void Attach(Player player) => Ensure(player);

    public static void Refresh(Player player) => Ensure(player);

    public static void Remove()
    {
        foreach (var panel in Panels.Values)
            panel.Root.QueueFree();
        Panels.Clear();
    }

    /// <summary>只移除某只玩偶的面板（玩偶死亡/角色 power 移除时用）。</summary>
    public static void RemovePanel(Creature? doll)
    {
        if (doll == null) return;
        if (Panels.Remove(doll, out var panel))
            panel.Root.QueueFree();
    }

    private static void Ensure(Player player)
    {
        var doll = player?.PlayerCombatState?.GetPet<MortisDoll>();
        if (doll == null || !doll.IsAlive)
        {
            RemovePanel(doll);
            return;
        }

        var room = NCombatRoom.Instance;
        if (room == null) return;
        var node = room.GetCreatureNode(doll);
        if (node == null) return;

        if (!Panels.TryGetValue(doll, out var panel))
        {
            panel = new Panel
            {
                Root = new Control
                {
                    TopLevel = true,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    ZIndex = 100
                }
            };
            room.AddChild(panel.Root);

            var box = new VBoxContainer();
            panel.Root.AddChild(box);

            panel.Title = new Label
            {
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(160, 0)
            };
            panel.Title.AddThemeFontSizeOverride("font_size", 13);
            box.AddChild(panel.Title);

            panel.Hp = new Label();
            panel.Hp.AddThemeFontSizeOverride("font_size", 13);
            box.AddChild(panel.Hp);

            Panels[doll] = panel;
        }

        panel.Root.GlobalPosition = node.GlobalPosition + new Vector2(-80, -110);

        var roleId = doll.GetPower<MortisDollRolePower>()?.RoleId ?? "";
        panel.Title.Text = $"莫提斯人偶\n{IntentText(roleId)}";
        panel.Hp.Text = $"HP {doll.CurrentHp}/{doll.MaxHp}";
    }

    /// <summary>把玩偶当前承载的角色效果压成一行意图，替代原先的卡图+整段描述。</summary>
    private static string IntentText(string roleId)
    {
        var role = RoleCatalog.Get(roleId);
        if (role == null) return "意图：无";

        var e = role.EffectData;
        if (e.Damage > 0)
            return e.Hits > 1 ? $"意图：攻击 {e.Damage}×{e.Hits}" : $"意图：攻击 {e.Damage}";
        if (e.Block > 0) return $"意图：防御 {e.Block}";
        if (e.Vulnerable > 0 || e.Frail > 0 || e.Weak > 0 || e.Shrink > 0) return "意图：削弱";
        if (e.Strength > 0 || e.Dexterity > 0 || e.Thorns > 0) return "意图：强化";
        if (e.HealAmount > 0 || e.HealPercent) return "意图：回复";
        return "意图：无";
    }
}
