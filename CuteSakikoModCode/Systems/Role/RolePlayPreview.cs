using System;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     回合开始自动扮演的角色卡预览：屏幕中央出现 0.15 秒，然后缩小并飞回顶栏剧本堆按钮。
/// </summary>
public static class RolePlayPreview
{
    public static async Task Play(Player player, string roleId)
    {
        try
        {
            var pile = ScriptCardPile.Get(player);
            var roleCard = pile?.Cards.OfType<RoleCard>().FirstOrDefault(c => c.RoleId == roleId);
            var button = ScriptCardPile.Button;
            if (roleCard == null || button == null || !GodotObject.IsInstanceValid(button)) return;

            // 先等这一张的动态卡面渲染好，避免 preview 播出时还是 base_role。
            await RolePortraitRenderer.PrepareRole(roleId);

            Node? host = (Node?)NCombatRoom.Instance ?? (Node?)NGame.Instance;
            if (host == null || !GodotObject.IsInstanceValid(host)) return;

            var card = NCard.Create(roleCard);
            if (card == null) return;

            card.MouseFilter = Control.MouseFilterEnum.Ignore;
            card.ZIndex = 400;
            host.AddChild(card);
            // 新建的 NCard 不会自己刷新标题/描述，必须手动 UpdateVisuals，否则停在场景默认的 Broken Card。
            card.UpdateVisuals(pile.Type, CardPreviewMode.Normal);

            var viewport = card.GetViewportRect();
            card.PivotOffset = card.Size / 2;
            card.Scale = Vector2.One * 1.15f;
            card.GlobalPosition = viewport.Size / 2 - card.Size * 0.5f;

            var tree = card.GetTree();
            if (tree == null)
            {
                card.QueueFree();
                return;
            }

            // 0.7 秒预览
            await card.ToSignal(tree.CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
            if (!GodotObject.IsInstanceValid(card)) return;

            var target = button.GetGlobalRect().GetCenter();
            var finalSize = card.Size * 0.25f;
            var tween = card.CreateTween();
            tween.TweenProperty(card, "global_position", target - finalSize / 2, 0.55)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            tween.Parallel().TweenProperty(card, "scale", new Vector2(0.25f, 0.25f), 0.55);
            tween.Parallel().TweenProperty(card, "modulate:a", 0f, 0.55);
            await card.ToSignal(tween, Tween.SignalName.Finished);
            if (GodotObject.IsInstanceValid(card)) card.QueueFree();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RolePlayPreview] {ex.GetType().Name}: {ex.Message}");
        }
    }
}
