extends "res://map3d/terrain_check.gd"
## 추가 지시 1: 시작 배율·티엘·덮개 끔과 최대 축소에서 HUD/우선순위 검증.

const DIR := "../artifacts/map3d-terrain-20261212/regions/"


func _check_labels(map: Control, name: String, all_visible: bool) -> bool:
	var panels: Array[Rect2] = []
	for child in map.get_children():
		if child is PanelContainer:
			panels.append(child.get_global_rect())
	if panels.size() != 2:
		return false
	var boxes: Array[Rect2] = []
	var names: Array[String] = []
	var frame := map.get_global_rect()
	var count := PackedInt32Array()
	var good := true
	var bounds := Rect2()
	for group: Array in [map.get("_cities").values(), map.get("_tags").values(), map.get("_spans")]:
		var visible_count := 0
		for item: Control in group:
			if not item.is_visible_in_tree():
				continue
			var rect := item.get_global_rect()
			var text := str(item.get("text"))
			if not frame.encloses(rect) or rect.intersects(panels[0]) or rect.intersects(panels[1]):
				print("CLIP ", name, " ", text, " ", rect)
				good = false
			for i in boxes.size():
				if rect.intersects(boxes[i]):
					print("OVERLAP ", name, " ", text, " / ", names[i])
					good = false
			if count.is_empty():
				bounds = rect if visible_count == 0 else bounds.merge(rect)
			boxes.append(rect)
			names.append(text)
			visible_count += 1
		count.append(visible_count)
	var fill := bounds.size.y / (panels[1].position.y - panels[0].end.y)
	print("LABELS ", name, " cities/tags/km=", count, " height_share=", snappedf(fill, 0.001), " distance=", map.get("_distance"), " HUD=", panels)
	if name == "farthest" and (count[0] != 12 or count[1] != 2 or count[2] >= 20):
		print("Priority failure at farthest: ", count)
		return false
	if all_visible and (count != PackedInt32Array([12, 2, 20]) or fill < 0.85):
		return false
	return good and map.get("_cities").tiel.is_visible_in_tree()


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
	var view: SubViewport = map.get("_viewport")
	var land: Node3D = map.get("_terrain")
	var props: Node3D = land.get_node("Props")
	var city_points: Dictionary = map.get("_city_points")
	for p: Vector3 in city_points.values():
		if absf(p.y - 0.15) > 0.0001:
			return _fail("City off flat ground")
	for marker: Node3D in map.get("_caravans").values():
		var pos := marker.position
		if absf(pos.y - float(land.call("height_at", pos.x, pos.z))) > 0.0001:
			return _fail("Caravan off ground")
	var start: Vector3 = map.get("_focus")
	var distance: float = map.get("_distance")
	var ready: bool = map.get("map_style") == 3 and map.get("show_regions")
	print("STYLE ", map.get("map_style"), " start=", start)
	var total := 0
	for group: MultiMeshInstance3D in props.get_children():
		if group.multimesh.instance_count < 2 or group.multimesh.mesh.get_surface_count() != 1:
			return _fail("Invalid shared mesh")
		total += group.multimesh.instance_count
	var source: Array = JSON.parse_string(FileAccess.get_file_as_string("res://map3d/terrain/props.json"))
	if source.size() != total or props.get_child_count() != 6:
		return _fail("Invalid prop totals")
	var dir := ProjectSettings.globalize_path("res://").path_join(DIR).simplify_path()
	DirAccess.make_dir_recursive_absolute(dir)
	var near_count := 0
	var on: Image
	for shot: String in ["overview", "farthest", "tiel", "regions_off"]:
		if shot == "farthest":
			map.set("_focus", Vector3(25, 0, 38))
			map.set("_distance", 1100.0)
		elif shot == "tiel":
			map.set("_focus", city_points.tiel)
			map.set("_distance", 315.0)
		elif shot == "regions_off":
			map.set("_focus", start)
			map.set("_distance", distance)
			map.set("show_regions", false)
		map.call("_place_camera")
		await _settle()
		var overview := shot == "overview" or shot == "regions_off"
		if not _check_labels(map, shot, overview):
			ready = false
		var count := 0
		for group: MultiMeshInstance3D in props.get_children():
			count += group.multimesh.visible_instance_count
		if shot == "overview":
			near_count = count
		if shot == "farthest":
			if count >= near_count:
				return _fail("Missing distance LOD")
			if not land.has_node("OpenSea"):
				print("Missing sea extension")
				ready = false
			else:
				var sea: MeshInstance3D = land.get_node("OpenSea")
				var rim := sea.get_aabb()
				for corner: Vector2 in [Vector2.ZERO, Vector2(map.size.x, 0), Vector2(0, map.size.y), map.size]:
					var ground: Vector3 = map.call("_ground_at", corner)
					if not rim.grow(1.0).has_point(ground):
						return _fail("Camera sees the outer edge of the sea")
				print("SEA covers all corners at farthest zoom, visible instances=", count)
			continue
		if count != total:
			return _fail("Unexpected nearby props")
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
		print("MAP3D %s FPS=%.2f draw=%.2f without=%d delta=%.2f batches=%d visible=%d total=%d" % [shot, fps, average, without, average-without, props.get_child_count(), count, total])
		if without < 1 or average <= without or average > without + props.get_child_count():
			return _fail("Unexpected MultiMesh draw count")
		var image := root.get_texture().get_image()
		if shot == "overview":
			on = image
		if shot == "regions_off" and on.get_data() == image.get_data():
			return _fail("Overlay did not change")
		if image.get_size() != Vector2i(1280, 720) or image.save_png(dir.path_join(shot + ".png")) != OK:
			return _fail("Capture failed: " + shot)
	if not ready:
		return _fail("Style, sea or label layout regression")
	map.set("show_regions", true)
	await _settle()
	var tiel: Button = map.get("_cities").tiel
	for down in [true, false]:
		var event := InputEventMouseButton.new()
		event.position = tiel.get_global_rect().get_center()
		event.global_position = event.position
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = down
		root.push_input(event, true)
		await process_frame
	var snapshot: Dictionary = bridge.call("Snapshot")
	if not snapshot.traveling or snapshot.destination != "tiel":
		return _fail("Tiel hit target did not start travel")
	print("PASS MAP3D default 3, city fit, HUD, label priority, borders on/off, LOD, batching and click")
	quit()
