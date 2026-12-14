extends "res://map3d/regions_check.gd"
## 추가 지시 2: 외교는 자리만 둔다. 실제 마우스와 키 입력으로 두 보기를 검사한다.

const VIEWS_DIR := "../artifacts/map3d-terrain-20261212/views/"
const PLACEMENTS := ["a_upper_left", "b_right_center", "c_lower_right"]


func _key(code: Key) -> void:
	for down in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.pressed = down
		root.push_input(event, true)
		await process_frame


func _click(button: Button) -> void:
	for down in [true, false]:
		var event := InputEventMouseButton.new()
		event.position = button.get_global_rect().get_center()
		event.global_position = event.position
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = down
		root.push_input(event, true)
		await process_frame


func _layout_ok(map: Control, dock: BoxContainer, position: int) -> bool:
	var rect := dock.get_global_rect()
	var frame := map.get_global_rect()
	if not frame.encloses(rect) or not rect.has_area() or dock.vertical != (position == 1):
		return false
	var center := frame.get_center()
	if position == 0 and (rect.end.x >= center.x or rect.end.y >= center.y):
		return false
	if position == 1 and (rect.position.x <= center.x or not rect.has_point(Vector2(rect.get_center().x, center.y))):
		return false
	if position == 2 and (rect.position.x <= center.x or rect.position.y <= center.y):
		return false
	for panel in map.get_children():
		if panel is PanelContainer and panel.get_global_rect().intersects(rect):
			return false
	for group: Array in [map.get("_cities").values(), map.get("_tags").values(), map.get("_spans")]:
		for label: Control in group:
			if label.is_visible_in_tree() and rect.intersects(label.get_global_rect()):
				return false
	var used: Array[Rect2] = []
	for button: Button in dock.get_children():
		var box := button.get_global_rect()
		if not button.is_visible_in_tree() or not rect.encloses(box):
			return false
		for other in used:
			if box.intersects(other):
				return false
		used.append(box)
	print("PLACEMENT ", PLACEMENTS[position], " ", rect)
	return true


func _capture(map: Control, filename: String) -> bool:
	var view: SubViewport = map.get("_viewport")
	await _settle()
	var begin := Time.get_ticks_usec()
	var calls := 0
	for i in FRAMES:
		await RenderingServer.frame_post_draw
		calls += _calls(view)
	var fps := 1000000.0 * FRAMES / (Time.get_ticks_usec() - begin)
	var image := root.get_texture().get_image()
	var path := ProjectSettings.globalize_path("res://").path_join(VIEWS_DIR + filename + ".png").simplify_path()
	print("VIEW %s FPS=%.2f draw=%.2f" % [filename, fps, float(calls) / FRAMES])
	return calls > 0 and image.get_size() == Vector2i(1280, 720) and image.save_png(path) == OK


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	bridge.call("SetSpeed", 0)
	var map: Control = ui.get("_map")
	await _key(KEY_2)
	if map.visible or map.get("map_style") != 3:
		return _fail("Hidden map consumed a shortcut")
	await _key(KEY_M)
	await _settle()
	var dock := map.get_node_or_null("ViewModes") as BoxContainer
	if not dock or dock.get_child_count() != 3:
		return _fail("Missing political / terrain / reserved diplomacy controls")
	var political := dock.get_child(0) as Button
	var terrain := dock.get_child(1) as Button
	var diplomacy := dock.get_child(2) as Button
	if not political.text.contains("정치") or not terrain.text.contains("지형") or not diplomacy.text.contains("외교"):
		return _fail("Wrong view captions")
	var focus: Vector3 = map.get("_focus")
	var distance: float = map.get("_distance")
	var dir := ProjectSettings.globalize_path("res://").path_join(VIEWS_DIR).simplify_path()
	if DirAccess.make_dir_recursive_absolute(dir) != OK:
		return _fail("Cannot create capture directory")
	for pos in PLACEMENTS.size():
		map.set("view_position", pos)
		await _settle()
		if not _layout_ok(map, dock, pos) or not _check_labels(map, PLACEMENTS[pos], true):
			return _fail("View controls overlap HUD or map labels")
		if not diplomacy.disabled or not political.button_pressed or terrain.button_pressed or map.get("map_style") != 3:
			return _fail("Expected political with diplomacy disabled")
		if not await _capture(map, PLACEMENTS[pos] + "_political"):
			return _fail("Political capture failed")
		var before := root.get_texture().get_image().get_region(Rect2i(300, 110, 680, 500))
		await _click(terrain)
		if map.get("map_style") != 2 or not terrain.button_pressed or political.button_pressed:
			return _fail("Terrain mouse switch failed")
		if not await _capture(map, PLACEMENTS[pos] + "_terrain"):
			return _fail("Terrain capture failed")
		var after := root.get_texture().get_image().get_region(Rect2i(300, 110, 680, 500))
		if before.get_data() == after.get_data():
			return _fail("Only the buttons changed, not the map")
		await _click(diplomacy)
		await _key(KEY_3)
		if map.get("map_style") != 2 or not terrain.button_pressed:
			return _fail("Reserved diplomacy changed the view")
		await _click(political)
		if map.get("map_style") != 3 or not political.button_pressed:
			return _fail("Political mouse switch failed")
		await _key(KEY_2)
		if map.get("map_style") != 2 or not terrain.button_pressed:
			return _fail("Terrain shortcut failed")
		await _key(KEY_1)
		if map.get("map_style") != 3 or not political.button_pressed:
			return _fail("Political shortcut failed")
		if map.get("_focus") != focus or map.get("_distance") != distance or bridge.call("Snapshot").traveling:
			return _fail("View selection moved the camera or started travel")
	await _key(KEY_2)
	await _click(map.get("_cities").tiel)
	var state: Dictionary = bridge.call("Snapshot")
	if not state.traveling or state.destination != "tiel":
		return _fail("Tiel travel in terrain view failed")
	print("PASS UI map views: political default, buttons, keys, diplomacy inactive, 3 layouts, camera and Tiel travel")
	quit()
