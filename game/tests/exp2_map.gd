extends "res://map3d/scale_perf.gd"
## Picture mode by default. Pass -- --bench only under the shared timing lock.
const EXP2_DIR := "../artifacts/exp2-empire-24-20261214/"


func _layout(map: Control, label: String, all_cities: bool) -> bool:
	var boxes: Array[Rect2] = [map.get_node("ViewModes").get_global_rect()]
	var cities: Dictionary = map.get("_cities")
	var missing: Array = []
	for city in cities:
		if not cities[city].is_visible_in_tree():
			missing.append(city)
	var counts := []
	for group in [cities.values(), map.get("_tags").values(), map.get("_spans")]:
		var count := 0
		for item: Control in group:
			if not item.is_visible_in_tree():
				continue
			var box := item.get_global_rect()
			if not map.get_global_rect().encloses(box) or not box.has_area():
				return false
			for other in boxes:
				if other.intersects(box):
					print("OVERLAP ", label, " ", item.text, " ", box, " ", other)
					return false
			for panel in map.get_children():
				if panel is PanelContainer and panel.get_global_rect().intersects(box):
					return false
			boxes.append(box)
			count += 1
		counts.append(count)
	print("LAYOUT ", label, " cities/caravans/distances=", counts, " hidden=", missing)
	return cities.size() == 28 and counts[0] > 0 and (not all_cities or (missing.is_empty() and counts[1] == 2))


func _picture(label: String) -> bool:
	var folder := ProjectSettings.globalize_path("res://").path_join(EXP2_DIR).simplify_path()
	if DirAccess.make_dir_recursive_absolute(folder) != OK:
		return false
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	var path := folder.path_join(label + ".png")
	print("CAPTURE ", label, " ", image.get_size())
	return not FileAccess.file_exists(path) and image.get_size() == Vector2i(1280, 720) and image.save_png(path) == OK


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	await process_frame
	var map: Control = ui.get("_map")
	await _key(KEY_M)
	await _settle()
	var points: Dictionary = map.get("_city_points")
	var opening_focus: Vector3 = map.get("_focus")
	var opening_distance: float = map.get("_distance")
	var km: float = points.kornfeld.z / 90.0
	var bench := "--bench" in OS.get_cmdline_user_args()
	if not map.visible or map.get("map_style") != 3 or points.size() != 28:
		return _fail("Expected the paused political map")
	for town: Dictionary in bridge.call("MapData").cities:
		if not points.has(town.id) or not map.get("_cities").has(town.id):
			return _fail("Missing town: " + town.id)
	var poses := ["opening", "tiel", "farthest" if bench else "offroad"]
	for label: String in poses:
		if label == "tiel":
			map.set("_focus", points.tiel)
			map.set("_distance", 315.0 * km)
		elif label == "farthest":
			map.set("_focus", Vector3(25, 0, 38) * km)
			map.set("_distance", 1100.0 * km)
		elif label == "offroad":
			map.set("_focus", (points.ostheim + points.mittelfeld) * 0.5)
			map.set("_distance", 150.0 * km)
		if label != "opening":
			map.call("_place_camera")
			await _settle()
		var fits := _layout(map, label, label == "opening")
		if bench:
			if fits:
				await _measure(map, label)
		elif not await _picture("political_" + label):
			return _fail("Cannot save: " + label)
		if not fits:
			return _fail("Layout: " + label)
		if label == "offroad":
			for id in ["ostheim", "mittelfeld"]:
				if not map.get("_cities")[id].is_visible_in_tree():
					return _fail("Hidden offroad endpoint: " + id)
	if bridge.call("Snapshot").day != 0:
		return _fail("Clock advanced")
	if not bench:
		map.set("_focus", opening_focus)
		map.set("_distance", opening_distance)
		map.call("_place_camera")
		await _settle()
		await _click(map.get("_cities").frostheim)
		if bridge.call("Snapshot").destination != "frostheim":
			return _fail("Repositioned city does not accept a real mouse click")
		print("PASS opening click: frostheim")
	print("PASS EXP2 paused map ", "bench" if bench else "captures")
	quit()
