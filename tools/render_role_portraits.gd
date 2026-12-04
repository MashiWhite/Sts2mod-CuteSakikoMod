extends SceneTree

# 运行：
#   Godot --headless --path <mod project> --script res://tools/render_role_portraits.gd
# 输出到 E:/SLJT2/.build-check/role_portraits/，再手动拷到
# CuteSakikoMod/images/cards/roles/<portrait_key>.png。
# 本脚本先渲本 mod 的 5 只一层怪；基础游戏 37 只需要在游戏资源环境里补场景路径。

const OUT_DIR := "E:/SLJT2/.build-check/role_portraits/"
const SCENES := {
	"anonwang": "res://CuteSakikoMod/scenes/monster/anonwang.tscn",
	"araluo": "res://CuteSakikoMod/scenes/monster/luo/araluo.tscn",
	"tiansuluo": "res://CuteSakikoMod/scenes/monster/luo/tiansuluo.tscn",
	"tianxiangluo": "res://CuteSakikoMod/scenes/monster/luo/tianxiangluo.tscn",
	"xiaoyin": "res://CuteSakikoMod/scenes/monster/xiaoyin.tscn",
}

func _initialize() -> void:
	DirAccess.make_dir_recursive_absolute(OUT_DIR)
	for key in SCENES:
		await _render(key, SCENES[key])
	quit()

func _render(key: String, path: String) -> void:
	var packed := load(path) as PackedScene
	if packed == null:
		push_error("missing scene: " + path)
		return

	var vp := SubViewport.new()
	vp.size = Vector2i(512, 512)
	vp.transparent_bg = true
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(vp)

	var inst := packed.instantiate()
	vp.add_child(inst)

	var cam := Camera2D.new()
	cam.position = Vector2(0, -80)
	vp.add_child(cam)

	await process_frame
	await process_frame
	await process_frame

	var img := vp.get_texture().get_image()
	if img != null:
		img.save_png(OUT_DIR + key + ".png")

	vp.queue_free()
	await process_frame
