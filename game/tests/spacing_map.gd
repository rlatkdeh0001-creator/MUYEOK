extends "res://tests/exp2_map.gd"
## --resolution 1280x720 -- --out=before (or after): two actual frames, no timing.


const SPACING_DIR := "../artifacts/city-spacing-150-20261215/"
const SIZE := Vector2i(1280, 720)
# 733b52c opening and Tiel poses in world km (R1 start_opening / start_tiel).
# Neither the auto-fit bounds nor the new Tiel coordinates may move these cameras.
const POSES := {
	"overview": {"focus": Vector3(-58.75, 0, 58.52371), "distance": 2062.240},
	"tiel": {"focus": Vector3(0, 0.5625, 0), "distance": 1181.250},
}


func _paused_map(bridge: Node, map: Control) -> bool:
	var state: Dictionary = bridge.call("Snapshot")
	return (bridge.get("UseSave") == false and state.day == 0 and state.speed == 0
		and not state.traveling and state.city_id == "kornfeld" and map.is_visible_in_tree()
		and map.get("map_style") == 3 and map.get("_political_button").button_pressed
		and map.get("show_regions") and map.get("_road_style") == 0
		and root.size == SIZE and map.get("_viewport").size == SIZE)


func _names(bridge: Node, map: Control) -> bool:
	var buttons: Dictionary = map.get("_cities")
	var seen := {}
	for town: Dictionary in bridge.call("MapData").cities:
		var caption: String = ("현재 · " if town.id == "kornfeld" else "") + town.name
		if seen.has(town.id) or not buttons.has(town.id) or buttons[town.id].text != caption:
			print("Unexpected city label: ", town.id, " expected ", caption)
			return false
		seen[town.id] = town.name
	print("CITIES ", seen)
	return seen.size() == 28 and buttons.size() == 28 and seen.has("tiel")


func _play() -> void:
	var folder := ""
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--out="):
			var tag := arg.trim_prefix("--out=")
			if not tag.is_valid_filename() or tag in [".", ".."]:
				return _fail("Expected --out=<new folder name>")
			folder = ProjectSettings.globalize_path("res://").path_join(SPACING_DIR).path_join(tag).simplify_path()
		else:
			return _fail("Unknown option: " + arg)
	if DisplayServer.get_name() == "headless" or folder.is_empty():
		return _fail("Requires rendering and --out=<name>")
	var paths := {}
	for label: String in POSES:
		paths[label] = folder.path_join("political_" + label + ".png")
		if FileAccess.file_exists(paths[label]):
			return _fail("Refusing to replace " + paths[label])
	if DirAccess.make_dir_recursive_absolute(folder) != OK:
		return _fail("Cannot create " + folder)

	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	if bridge.get("UseSave") != false or not bridge.has_method("SetSpeed"):
		ui.free()
		return _fail("Build Muyeok.csproj first; saving must be disabled before _Ready")
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	await process_frame
	var map: Control = ui.get("_map")
	await _key(KEY_M)
	root.gui_disable_input = true
	await _settle()
	if not _paused_map(bridge, map) or not map.get("_framed") or not _names(bridge, map):
		return _fail("Expected paused 1280x720 political map and 28 city names")

	if not _layout(map, "initial", true):
		return _fail("Expected all cities and both caravan captions at initial fit")
	var camera: Camera3D = map.get("_camera")
	for label: String in POSES:
		map.set("_focus", POSES[label].focus)
		map.set("_distance", POSES[label].distance)
		map.call("_place_camera")
		var pose := camera.global_transform
		await _settle()
		if not _layout(map, label, label == "overview") or not map.get("_cities").tiel.is_visible_in_tree():
			return _fail("Political map layout: " + label)
		print("POSE ", label, " focus=", map.get("_focus"), " distance=", map.get("_distance"), " fov=", camera.fov, " transform=", pose)

		if camera.global_transform != pose or not _paused_map(bridge, map):
			return _fail("Camera or paused state changed: " + label)
		var image := root.get_texture().get_image()
		if image.get_size() != SIZE or image.save_png(paths[label]) != OK:
			return _fail("Capture failed: " + label)
		print("CAPTURE ", paths[label], " ", image.get_size())
	print("PASS spacing map: political overview + Tiel, day=0 speed=0 captures=", paths.size())
	quit()
