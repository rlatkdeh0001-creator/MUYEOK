extends SceneTree
## --path game --script res://map3d/terrain_check.gd --resolution 1280x720 --disable-vsync

const OUT := "../artifacts/map3d-terrain-20261212/"
const STYLES := ["engraving", "natural", "realms"]
const VIEWS := ["world", "tiel"]
const FRAMES := 90


func _initialize() -> void:
	call_deferred("_play")


func _fail(reason: String) -> void:
	push_error(reason)
	quit(1)


func _settle() -> void:
	for i in 10:
		await RenderingServer.frame_post_draw


func _calls(view: SubViewport) -> int:
	return view.get_render_info(Viewport.RENDER_INFO_TYPE_VISIBLE, Viewport.RENDER_INFO_DRAW_CALLS_IN_FRAME)


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	bridge.call("SetSpeed", 0)
	var map: Control = ui.get("_map")
	map.show()
	await _settle()
	var land: Node3D = map.get("_terrain")
	if not land or map.get("map_style") != 1:
		return _fail("Default terrain / style not found")
	var view: SubViewport = map.get("_viewport")
	var props: Node3D = land.get_node("Props")
	var total := 0
	var batches := props.get_child_count()
	if batches < 3 or batches > 12:
		return _fail("Unexpected prop batch count")
	for group: MultiMeshInstance3D in props.get_children():
		if group.multimesh.instance_count < 2 or group.multimesh.mesh.get_surface_count() != 1:
			return _fail("Expected one reusable mesh surface per group")
		total += group.multimesh.instance_count
	var source: Array = JSON.parse_string(FileAccess.get_file_as_string("res://map3d/terrain/props.json"))
	if total != source.size():
		return _fail("Missing prop transforms")
	var cities: Dictionary = map.get("_city_points")
	for p: Vector3 in cities.values():
		if absf(p.y - 0.15) > 0.0001:
			return _fail("City off flat ground")
	for marker: Node3D in map.get("_caravans").values():
		var pos := marker.position
		if absf(pos.y - float(land.call("height_at", pos.x, pos.z))) > 0.0001:
			return _fail("Caravan off ground")
	var dir := ProjectSettings.globalize_path("res://").path_join(OUT).simplify_path()
	DirAccess.make_dir_recursive_absolute(dir)
	var shown := root.get_texture().get_image()
	map.set("show_regions", false)
	await _settle()
	if shown.get_data() == root.get_texture().get_image().get_data():
		return _fail("Region switch had no effect")
	map.set("show_regions", true)
	var world_count := 0
	for style in STYLES.size():
		map.set("map_style", style + 1)
		for shot in VIEWS:
			var wide: bool = shot == "world"
			map.set("_focus", Vector3(25, 0, 38) if wide else cities.tiel)
			map.set("_distance", 1100.0 if wide else 315.0)
			map.call("_place_camera")
			await _settle()
			var count := 0
			for group: MultiMeshInstance3D in props.get_children():
				count += group.multimesh.visible_instance_count
			if wide:
				world_count = count
			elif count != total or count <= world_count:
				return _fail("Distance LOD did not reduce instances")
			props.hide()
			await _settle()
			var without := _calls(view)
			props.show()
			await _settle()
			var begin := Time.get_ticks_usec()
			var calls := 0
			for i in FRAMES:
				await RenderingServer.frame_post_draw
				calls += _calls(view)
			var fps := 1000000.0 * FRAMES / (Time.get_ticks_usec() - begin)
			var average := float(calls) / FRAMES
			var path := dir.path_join("%d_%s_%s.png" % [style + 1, STYLES[style], shot])
			var image := root.get_texture().get_image()
			if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
				return _fail("Could not save " + path)
			print("MAP3D %s %s FPS=%.2f draw=%.2f without=%d delta=%.2f batches=%d visible=%d total=%d" % [STYLES[style], shot, fps, average, without, average-without, batches, count, total])
			if without < 1 or average <= without or average > without + batches:
				return _fail("MultiMesh draw delta outside one call per visible batch")
	# 시안 촬영 뒤 실제 버튼 히트 영역으로 클릭을 보낸다. 직접 pressed를 호출하지 않는다.
	var buttons: Dictionary = map.get("_cities")
	var tiel: Button = buttons.tiel
	var center := tiel.get_global_rect().get_center()
	for down in [true, false]:
		var event := InputEventMouseButton.new()
		event.position = center
		event.global_position = center
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = down
		root.push_input(event, true)
		await process_frame
	var snapshot: Dictionary = bridge.call("Snapshot")
	if not snapshot.traveling or snapshot.destination != "tiel":
		return _fail("Tiel hit target did not start travel")
	print("PASS MAP3D six views, overlay, terrain placement, shared meshes, distance LOD and click")
	quit()
