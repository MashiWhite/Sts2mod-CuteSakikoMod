extends Node

# 工具场景（GDScript 版）：窗口模式（非 headless）渲染本 mod 5 只一层怪的卡面。
# 运行：
#   Godot_v4.5.1-stable_mono_win64_console.exe --path <mod project>
#     --log-file E:/SLJT2/.build-check/godot_role_render.log
#     res://tools/render_role_portraits.tscn
# 输出：E:/SLJT2/.build-check/role_portraits/<key>.png

const OUT_DIR := "E:/SLJT2/.build-check/role_portraits/"
const SCENES := {
	"anonwang": "res://CuteSakikoMod/scenes/monster/anonwang.tscn",
	"araluo": "res://CuteSakikoMod/scenes/monster/luo/araluo.tscn",
	"tiansuluo": "res://CuteSakikoMod/scenes/monster/luo/tiansuluo.tscn",
	"tianxiangluo": "res://CuteSakikoMod/scenes/monster/luo/tianxiangluo.tscn",
	"xiaoyin": "res://CuteSakikoMod/scenes/monster/xiaoyin.tscn",
}

func _ready() -> void:
	DirAccess.make_dir_recursive_absolute(OUT_DIR)
	for key in SCENES:
		await _render(key, SCENES[key])
	get_tree().quit()

func _render(key: String, path: String) -> void:
	var packed := load(path) as PackedScene
	if packed == null:
		push_error("missing scene: " + path)
		return

	var vp := SubViewport.new()
	vp.size = Vector2i(512, 512)
	vp.transparent_bg = true
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(vp)

	var inst := packed.instantiate()
	vp.add_child(inst)

	var cam := Camera2D.new()
	cam.position = Vector2(0, -80)
	vp.add_child(cam)
	cam.make_current()

	await get_tree().process_frame
	await get_tree().process_frame
	await get_tree().process_frame

	var img := vp.get_texture().get_image()
	if img != null:
		img.save_png(OUT_DIR + key + ".png")

	vp.queue_free()
	await get_tree().process_frame
