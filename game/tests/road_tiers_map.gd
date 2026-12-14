extends "res://tests/exp2_map.gd"
## Default: capture all three alternatives in one paused scene. -- --out=variants2 for a fresh set.
## -- --bench ONLY under bench_lock, with --disable-vsync. -- --dry-run [--compare] never samples FPS.

const R1_DIR := "../artifacts/road-tiers-20261215/"
const WEST := ["tiel|westheim", "torburg|westheim", "lamarche|torburg"]
const STEPS := ["none", "dirt", "gravel", "paved", "imperial"]
const EXAMPLES := {"lindenau|ostheim": "none", "tiel|nordheim": "dirt", "tiel|westheim": "gravel",
	"tiel|mittelfeld": "paved", "tiel|ostheim": "imperial"}
var _bridge: Node
var _map: Control
var _initial := {}
var _survey := {}
var _dry := false


func _pair(a: String, b: String) -> String:
	return a + "|" + b if a < b else b + "|" + a


func _matches(expected: Dictionary) -> bool:
	var snapshot: Dictionary = _bridge.call("Snapshot")
	if snapshot.day != 0 or snapshot.speed != 0 or snapshot.traveling or not _map.visible or _map.get("map_style") != 3:
		return false
	for rows: Array in [_bridge.call("MapData").roads, snapshot.roads, _map.get("_road_list")]:
		var seen := {}
		for row: Dictionary in rows:
			var key := _pair(row.a, row.b)
			if seen.has(key) or expected.get(key) != row.tier:
				print("Unexpected road: ", key, " ", row.tier, " expected ", expected.get(key))
				return false
			seen[key] = true
		if seen.size() != expected.size():
			return false
	return _map.get("_spans").size() == 36 and _map.get("_road_meshes").size() == 67


func _start_network() -> bool:
	var path := ProjectSettings.globalize_path("res://").path_join("../balance-data/p0_economy.json").simplify_path()
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(path))
	for row: Array in data.routes_km:
		_survey[_pair(row[0], row[1])] = true
	for row: Dictionary in data.travel.links:
		var key := _pair(row.a, row.b)
		_initial[key] = ("gravel" if key in WEST else "dirt") if _survey.has(key) else "none"
	for key: String in WEST:
		if not _survey.has(key): return false
	return data.routes_km.size() == 36 and data.travel.links.size() == 67 and _survey.size() == 36 and _initial.size() == 67 and _matches(_initial)


func _raise_to(target: Dictionary) -> bool:
	for key: String in target:
		var ends := key.split("|")
		for i in range(STEPS.find(_initial[key]), STEPS.find(target[key])):
			if not _bridge.call("DebugRoadTier", ends[0], ends[1], 1):
				return false
	for i in 3: await process_frame
	return _matches(target)


func _ready_frames() -> void:
	if _dry:
		for i in 4: await process_frame
	else:
		await _settle()


func _position_map(focus: Vector3, distance: float) -> void:
	_map.set("_focus", focus)
	_map.set("_distance", distance)
	_map.call("_place_camera")
	await _ready_frames()


func _compare() -> bool:
	var km: float = _map.get("_km")
	var poses := {"opening": [_map.get("_focus"), _map.get("_distance")],
		"tiel": [_map.get("_city_points").tiel, 315.0 * km], "farthest": [Vector3(25, 0, 38) * km, 1100.0 * km]}
	var target := _initial.duplicate()
	for key: String in _survey:
		target[key] = "imperial"
	for phase: String in ["start", "imperial36"]:
		if phase == "imperial36" and not await _raise_to(target):
			return false
		for pose: String in poses:
			await _position_map(poses[pose][0], poses[pose][1])
			var label := phase + "_" + pose
			if not _layout(_map, label, pose == "opening"):
				return false
			if not _dry:
				if _calls(_map.get("_viewport")) <= 0: return false
				await _measure(_map, label)
		if not _matches(_initial if phase == "start" else target):
			return false
	return true


func _examples_in_frame() -> bool:
	var camera: Camera3D = _map.get("_camera")
	var area: Rect2 = _map.call("_usable_area")
	for key: String in EXAMPLES:
		var ends := key.split("|")
		for id: String in ends:
			if not _map.get("_cities")[id].is_visible_in_tree():
				print("Hidden example endpoint: ", id)
				return false
		var point: Vector3 = _map.call("_along", ends[0], ends[1], 0.5)
		var center := camera.unproject_position(point)
		if not area.has_point(center): return false
		print("EXAMPLE ", EXAMPLES[key], " ", key, " center=", center)
	return true


func _variants(folder: String) -> bool:
	var expected := _initial.duplicate()
	for key: String in EXAMPLES:
		var ids := key.split("|")
		expected[_pair(ids[0], ids[1])] = EXAMPLES[key]
	if not await _raise_to(expected): return false
	await _position_map(Vector3(0, 0, 40), 195.0 * float(_map.get("_km")))
	if not _examples_in_frame(): return false
	var camera: Camera3D = _map.get("_camera")
	var pose := camera.global_transform
	var images: Array[Image] = []
	var paths: Array[String] = []
	for i in 3:
		var path := folder.path_join("road_tiers_%d.png" % (i + 1))
		if not _dry and FileAccess.file_exists(path):
			print("Refusing to replace ", path, "; choose --out=<new name>")
			return false
		paths.append(path)
		_map.set("_road_style", i)
		for road: Dictionary in _map.get("_road_list"):
			_map.call("_paint_road", road)
		await _ready_frames()
		if not _matches(expected) or camera.global_transform != pose or not _layout(_map, "style%d" % (i+1), false):
			return false
		if not _dry:
			await RenderingServer.frame_post_draw
			var image := root.get_texture().get_image()
			if image.get_size() != Vector2i(1280, 720): return false
			for earlier in images:
				if earlier.get_data() == image.get_data(): return false
			images.append(image)
	if _dry: return true
	if DirAccess.make_dir_recursive_absolute(folder) != OK: return false
	for i in images.size():
		if images[i].save_png(paths[i]) != OK: return false
		print("CAPTURE ", paths[i], " ", images[i].get_size(), " pose=", pose)
	return images.size() == 3


func _play() -> void:
	var args := OS.get_cmdline_user_args()
	_dry = "--dry-run" in args
	var bench := "--bench" in args
	var compare := "--compare" in args
	var out := "variants"
	for arg in args:
		if arg.begins_with("--out="): out = arg.trim_prefix("--out=")
	if not out.is_valid_filename() or out in [".", ".."] or (bench and _dry) or (compare and not _dry):
		return _fail("Invalid output name or mode")
	if not _dry and DisplayServer.get_name() == "headless":
		return _fail("Use --dry-run for untimed headless validation")
	if (bench or (compare and DisplayServer.get_name() != "headless")) and (DisplayServer.window_get_vsync_mode() != DisplayServer.VSYNC_DISABLED or Engine.max_fps != 0):
		return _fail("Bench requires --disable-vsync and no frame cap")
	var ui: Control = load("res://main.tscn").instantiate()
	_bridge = ui.get_node("EconomyBridge")
	_bridge.set("UseSave", false)
	if _bridge.get("UseSave") != false or not _bridge.has_method("DebugRoadTier"):
		return _fail("Requires the R1 debug bridge with saving disabled")
	root.add_child(ui)
	_bridge.call("SetSpeed", 0)
	await process_frame
	_map = ui.get("_map")
	await _key(KEY_M)
	await _ready_frames()
	if not _start_network() or not _layout(_map, "start", true):
		return _fail("Expected 31 none, 33 dirt, 3 western gravel roads on the paused political map")
	if bench or compare:
		if bench:
			print("GPU=", RenderingServer.get_video_adapter_name(), " renderer=", RenderingServer.get_current_rendering_method(),
				" size=", _map.get("_viewport").size, " vsync=off speed=0 style=", _map.get("_road_style") + 1)
		if not await _compare(): return _fail("Matched opening / Tiel / farthest comparison failed")
		print("PASS R1 start vs 36 imperial, 31 unchanged crossings: ", "dry run" if _dry else "bench")
	else:
		var folder := ProjectSettings.globalize_path("res://").path_join(R1_DIR).path_join(out).simplify_path()
		if not await _variants(folder): return _fail("Three-view comparison failed")
		print("PASS R1 three road styles, five tiers, same paused camera: ", "dry run" if _dry else "captures")
	quit()
