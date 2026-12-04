using System.Threading.Tasks;
using Godot;

namespace CuteSakikoMod.CuteSakikoModCode.Tools;

/// <summary>
/// 工具场景：窗口模式（非 headless）加载本 mod 5 只一层怪，渲染成卡面 PNG。
/// 运行：
/// Godot_v4.5.1-stable_mono_win64_console.exe --path &lt;mod project&gt;
///   --log-file E:/SLJT2/.build-check/godot_role_render.log
///   res://tools/render_role_portraits.tscn
/// 输出：E:/SLJT2/.build-check/role_portraits/&lt;key&gt;.png
/// </summary>
public partial class RenderRolePortraits : Node
{
    private const string OutDir = "E:/SLJT2/.build-check/role_portraits";

    private static readonly (string Key, string Scene)[] Scenes =
    [
        ("anonwang", "res://CuteSakikoMod/scenes/monster/anonwang.tscn"),
        ("araluo", "res://CuteSakikoMod/scenes/monster/luo/araluo.tscn"),
        ("tiansuluo", "res://CuteSakikoMod/scenes/monster/luo/tiansuluo.tscn"),
        ("tianxiangluo", "res://CuteSakikoMod/scenes/monster/luo/tianxiangluo.tscn"),
        ("xiaoyin", "res://CuteSakikoMod/scenes/monster/xiaoyin.tscn"),
    ];

    public override async void _Ready()
    {
        DirAccess.MakeDirRecursiveAbsolute(OutDir);

        foreach (var (key, scenePath) in Scenes)
            await RenderOne(key, scenePath);

        GetTree().Quit();
    }

    private async Task RenderOne(string key, string scenePath)
    {
        var packed = GD.Load<PackedScene>(scenePath);
        if (packed == null)
        {
            GD.PushError($"missing scene: {scenePath}");
            return;
        }

        var viewport = new SubViewport
        {
            Size = new Vector2I(512, 512),
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        AddChild(viewport);

        var instance = packed.Instantiate();
        viewport.AddChild(instance);

        var camera = new Camera2D
        {
            Position = new Vector2(0, -80),
            Enabled = true
        };
        viewport.AddChild(camera);
        camera.MakeCurrent();

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var image = viewport.GetTexture()?.GetImage();
        if (image != null)
            image.SavePng($"{OutDir}/{key}.png");

        viewport.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
