using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.CardPiles;
using CuteSakikoMod.CuteSakikoModCode.Cards.Mutsumi.Role;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using CuteSakikoMod.CuteSakikoModCode.Patches;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     游戏内动态卡面：把怪物模型 CreateVisuals() 放进 SubViewport 渲成 ImageTexture 缓存。
///     渲染后自动裁掉透明边、缩放居中，并铺上 500×380 的 role_art_bg 底色（不拉伸底图）。
/// </summary>
public static class RolePortraitRenderer
{
    private const string BackgroundPath = "res://CuteSakikoMod/images/cards/roles/role_art_bg.png";
    private const int RenderSize = 512;
    private const int CanvasWidth = 500;
    private const int CanvasHeight = 380;
    private const float FitWidth = 450f;
    private const float FitHeight = 330f;

    private static readonly Dictionary<string, Texture2D> Cache = new();
    private static Image? _background;
    private static Texture2D? _fallback;

    public static bool TryGet(string roleId, out Texture2D texture) =>
        Cache.TryGetValue(roleId, out texture!);

    private static readonly Dictionary<Player, double> _lastRequest = new();

    /// <summary>卡牌界面出现时按需补渲染（战斗外也能用），2 秒内不重复触发。</summary>
    public static void RequestRender(Player? player)
    {
        if (player == null) return;
        var now = Time.GetTicksMsec() / 1000.0;
        if (_lastRequest.TryGetValue(player, out var last) && now - last < 2.0) return;
        _lastRequest[player] = now;
        _ = EnsureForRoles(player);
    }
    /// <summary>只把这一张角色卡面渲染好（preview 前调用，最多等几帧）。</summary>
    public static async Task PrepareRole(string roleId)
    {
        if (string.IsNullOrEmpty(roleId) || Cache.ContainsKey(roleId)) return;
        var role = RoleCatalog.Get(roleId);
        if (role == null) return;
        // Token 角色用静态卡面，没有怪物模型可渲染。
        if (role.Kind == RoleKind.Token) return;
        try
        {
            await RenderRole(role);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RolePortrait] prepare {roleId} failed: {ex.Message}");
        }
    }
    public static async Task EnsureForRoles(Player player, int maxAttempts = 5)
    {
        // 读档/开局瞬间角色数据或场景可能还没就绪：默认最多重试 5 次，每次间隔 1 秒。
        for (var attempt = 0; attempt < Math.Max(1, maxAttempts); attempt++)
        {
            var roleIds = RoleStorage.GetRoles(player);
            foreach (var roleId in roleIds)
            {
                if (Cache.ContainsKey(roleId)) continue;
                var role = RoleCatalog.Get(roleId);
                if (role == null) continue;
                // Token 角色用静态卡面，跳过动态渲染，避免 5 次重试等待。
                if (role.Kind == RoleKind.Token) continue;

                try
                {
                    await RenderRole(role);
                }
                catch (Exception ex)
                {
                    Log.Warn($"[RolePortrait] render {role.RoleId} failed: {ex.Message}");
                }
            }

            var missing = RoleStorage.GetRoles(player)
                .Where(id => !Cache.ContainsKey(id))
                .Where(id => RoleCatalog.Get(id)?.Kind != RoleKind.Token)
                .ToList();
            if (missing.Count == 0) break;

            Node? host = (Node?)NCombatRoom.Instance ?? (Node?)NGame.Instance;
            if (host == null || !GodotObject.IsInstanceValid(host)) break;
            var tree = host.GetTree();
            if (tree == null) break;

            await host.ToSignal(tree.CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        }

        RefreshRoleCards(player);
    }

    private static async Task RenderRole(RoleDef role)
    {
        // 战斗外也要能渲染（开局剧本堆就显示怪物卡面），没有战斗房间时挂到 NGame 上。
        Node? host = (Node?)NCombatRoom.Instance ?? (Node?)NGame.Instance;
        if (host == null) return;

        var viewport = new SubViewport
        {
            Size = new Vector2I(RenderSize, RenderSize),
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        host.AddChild(viewport);

        try
        {
            var camera = new Camera2D { Position = new Vector2(0, -80) };
            viewport.AddChild(camera);
            camera.MakeCurrent();

            var first = CreateVisuals(role.MonsterName);
            if (first == null) return; // 找不到模型：不缓存空图，让静态卡面兜底
            viewport.AddChild(first);

            if (role.IsSummon && !string.IsNullOrEmpty(role.SecondMonsterName))
            {
                var second = CreateVisuals(role.SecondMonsterName);
                if (second != null)
                {
                    second.Position = new Vector2(150, 0);
                    viewport.AddChild(second);
                }
            }

            var tree = viewport.GetTree();
            await viewport.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            await viewport.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            await viewport.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            var image = viewport.GetTexture()?.GetImage();
            if (image == null) return;

            var composed = ComposeCardArt(image);
            if (composed != null) Cache[role.RoleId] = ImageTexture.CreateFromImage(composed);
        }
        finally
        {
            viewport.QueueFree();
        }
    }

    /// <summary>裁掉透明边 → 等比缩放到 450×330 内 → 居中贴到 500×380 底色画布（底色原尺寸不拉伸）。</summary>
    private static Image? ComposeCardArt(Image rendered)
    {
        var used = rendered.GetUsedRect();
        if (used.Size.X <= 0 || used.Size.Y <= 0) return null;

        var cropped = rendered.GetRegion(used);
        var scale = Math.Min(FitWidth / used.Size.X, FitHeight / used.Size.Y);
        scale = Math.Min(scale, 6f); // 极小图不要放得糊成块

        var width = Math.Max(1, (int)Math.Round(used.Size.X * scale));
        var height = Math.Max(1, (int)Math.Round(used.Size.Y * scale));
        if (width != cropped.GetWidth() || height != cropped.GetHeight())
            cropped.Resize(width, height, Image.Interpolation.Bilinear);
        cropped.Convert(Image.Format.Rgba8); // BlendRect 要求与画布同格式

        var canvas = MakeBackgroundCanvas()
                     ?? Image.CreateEmpty(CanvasWidth, CanvasHeight, false, Image.Format.Rgba8);

        var dst = new Vector2I((CanvasWidth - width) / 2, (CanvasHeight - height) / 2);
        canvas.BlendRect(cropped, new Rect2I(0, 0, width, height), dst);
        return canvas;
    }

    private static Image? MakeBackgroundCanvas()
    {
        try
        {
            if (_background == null)
            {
                _background = GD.Load<Texture2D>(BackgroundPath)?.GetImage();
            }

            if (_background == null) return null;

            // 原图 500×380，按原尺寸用；尺寸不符才做最小缩放。
            var canvas = _background.Duplicate() as Image ?? _background;
            if (canvas.GetWidth() != CanvasWidth || canvas.GetHeight() != CanvasHeight)
                canvas.Resize(CanvasWidth, CanvasHeight, Image.Interpolation.Bilinear);
            canvas.Convert(Image.Format.Rgba8);
            return canvas;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RolePortrait] background failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>图鉴静态兜底：base_role.png 等比 cover 到带底色的 500×380 画布，缓存一份。</summary>
    public static Texture2D? GetFallbackTexture()
    {
        if (_fallback != null) return _fallback;
        try
        {
            var texture = GD.Load<Texture2D>("res://CuteSakikoMod/images/cards/roles/base_role.png");
            var image = texture?.GetImage();
            if (image == null) return null;

            var canvas = MakeBackgroundCanvas();
            if (canvas == null) return null;

            var source = image.Duplicate() as Image ?? image;
            var scale = Math.Max((float)CanvasWidth / source.GetWidth(), (float)CanvasHeight / source.GetHeight());
            var width = (int)Math.Ceiling(source.GetWidth() * scale);
            var height = (int)Math.Ceiling(source.GetHeight() * scale);
            source.Resize(width, height, Image.Interpolation.Bilinear);

            var region = source.GetRegion(new Rect2I((width - CanvasWidth) / 2, (height - CanvasHeight) / 2,
                CanvasWidth, CanvasHeight));
            region.Convert(Image.Format.Rgba8); // BlendRect 要求与画布同格式
            canvas.BlendRect(region, new Rect2I(0, 0, CanvasWidth, CanvasHeight), Vector2I.Zero);
            _fallback = ImageTexture.CreateFromImage(canvas);
            return _fallback;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RolePortrait] fallback failed: {ex.Message}");
            return null;
        }
    }

    private static NCreatureVisuals? CreateVisuals(string monsterName)
    {
        var monster = RoleCatalog.FindMonster(monsterName);
        if (monster == null)
        {
            Log.Warn($"[RolePortrait] monster not found: {monsterName}");
            return null;
        }

        try
        {
            return monster.CreateVisuals();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RolePortrait] CreateVisuals({monsterName}) failed: {ex.Message}");
            return null;
        }
    }

    public static void RefreshRoleCards(Player player)
    {
        var pile = ScriptCardPile.Get(player);
        if (pile == null) return;

        // 牌堆界面/图鉴里的卡不在战斗桌上，FindOnTable 找不到，直接扫场景里的 NCard。
        Node? host = (Node?)NCombatRoom.Instance ?? (Node?)NGame.Instance;
        var tree = host?.GetTree();
        if (tree == null) return;

        foreach (var node in tree.Root.FindChildren("*", "NCard", true, false))
        {
            if (node is not NCard card) continue;
            if (card.Model is not RoleCard role || !role.IsMutable) continue;
            card.UpdateVisuals(pile.Type, CardPreviewMode.Normal);
            RoleCardGlowPatch.Apply(card);
        }

        // 卡多时后面建出来的卡可能没赶上 UpdateVisuals，再统一补一次泛光。
        RoleCardGlowPatch.RefreshAll();
    }
}
