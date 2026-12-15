extends "res://map3d/views_check.gd"
## W1: test-only starts. Two actual pairs, no map-based simulation writes or fabricated enemies.
const WAR_DIR := "../artifacts/war-w1-20261214/"
const EMPIRE := "tiel_empire"
const WEST := "aquitania"
const SOUTH := "morkia"


func _tap(point: Vector2) -> void:
	for down in [true, false]:
		var event := InputEventMouseButton.new()
		event.position = point
		event.global_position = point
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = down
		root.push_input(event, true)
		await process_frame


func _ground_click(map: Control, realm: String) -> bool:
	for y in range(155, 604, 17):
		for x in range(95, 1195, 19):
			var screen := Vector2(x, y)
			if map.call("_realm_under", screen) != realm:
				continue
			var free := true
			for button: Button in map.get("_cities").values():
				if button.visible and button.get_global_rect().grow(8).has_point(screen):
					free = false
			if free and not map.get_node("ViewModes").get_global_rect().has_point(screen):
				print("GROUND ", screen, " -> ", realm)
				await _tap(screen)
				return map.get("_selected_realm") == realm
	return false


func _record(map: Control, bridge: Node, realm: String, targets: PackedStringArray, filename: String) -> bool:
	await _settle()
	var data: Dictionary = bridge.call("MapRelations", realm)
	if data.enemies != targets or not data.allies.is_empty() or map.get("_selected_realm") != realm:
		return false
	var view: SubViewport = map.get("_viewport")
	var start := Time.get_ticks_usec()
	var calls := 0
	for i in FRAMES:
		await RenderingServer.frame_post_draw
		calls += _calls(view)
	var fps := 1000000.0 * FRAMES / (Time.get_ticks_usec() - start)
	var shot := root.get_texture().get_image()
	var path := ProjectSettings.globalize_path("res://").path_join(WAR_DIR + filename + ".png").simplify_path()
	if shot.get_size() != Vector2i(1280, 720) or shot.save_png(path) != OK or calls == 0:
		return false
	var samples := {}
	var red := {}
	for country in [EMPIRE, WEST, SOUTH]:
		samples[country] = 0
		red[country] = 0
	# Classify actual rendered pixels by country, away from the two HUD strips.
	for y in range(120, 620, 5):
		for x in range(160, 1120, 5):
			var country: String = map.call("_realm_under", Vector2(x, y))
			if not samples.has(country):
				continue
			samples[country] += 1
			var c := shot.get_pixel(x, y)
			if c.r > 0.55 and c.r > c.g * 1.75 and c.r > c.b * 1.65:
				red[country] += 1
	print("W1 %s selected=%s enemies=%s allies=%s FPS=%.2f draw=%.2f samples=%s red=%s" % [filename, realm, targets, data.allies, fps, float(calls) / FRAMES, samples, red])
	for country: String in samples:
		if samples[country] < 50:
			return false
		var share: float = float(red[country]) / float(samples[country])
		if (targets.has(country) and share < 0.35) or (not targets.has(country) and share > 0.03):
			return false
	return true


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	bridge.call("SetSpeed", 0)
	var map: Control = ui.get("_map")
	var dir := ProjectSettings.globalize_path("res://").path_join(WAR_DIR).simplify_path()
	if DirAccess.make_dir_recursive_absolute(dir) != OK:
		return _fail("Cannot create W1 output directory")
	await _key(KEY_3)
	await _key(KEY_M)
	await _settle()
	var dock := map.get_node("ViewModes") as BoxContainer
	if not bridge.has_method("MapRelations") or not dock.get_child(0).button_pressed or dock.get_child(2).disabled:
		return _fail("W1 bridge or enabled diplomacy missing")
	for i in PLACEMENTS.size():
		map.set("view_position", i)
		await _settle()
		if not _layout_ok(map, dock, i) or not _check_labels(map, PLACEMENTS[i], true):
			return _fail("View controls overlap labels")
		await _click(dock.get_child(1))
		if map.get("map_style") != 2 or not dock.get_child(1).button_pressed:
			return _fail("Terrain button")
		await _click(dock.get_child(2))
		if not dock.get_child(2).button_pressed or not map.get("_selected_realm").is_empty():
			return _fail("Diplomacy button")
		await _key(KEY_1)
		if map.get("map_style") != 3 or not dock.get_child(0).button_pressed:
			return _fail("Political shortcut")
	map.set("view_position", 0)
	await _key(KEY_3)
	await _click(map.get("_cities").tiel)
	if map.get("_selected_realm") != EMPIRE or not bridge.call("MapRelations", EMPIRE).enemies.is_empty():
		return _fail("Peaceful selection")
	if bridge.call("DebugStartTension", WEST, SOUTH) or not bridge.call("DebugStartTension", EMPIRE, WEST) or not bridge.call("DebugStartTension", SOUTH, EMPIRE):
		return _fail("Neighbour start gate")
	if bridge.call("MapRelations", EMPIRE).enemies != PackedStringArray([WEST, SOUTH]):
		return _fail("Tension enemies")
	bridge.call("DebugCash", 100000000.0)
	bridge.call("DebugOffline", 3.0)
	bridge.call("DismissReport")
	await _settle()
	if bridge.call("WarPhaseBetween", EMPIRE, WEST) != "War" or bridge.call("WarPhaseBetween", EMPIRE, SOUTH) != "War" or bridge.call("Snapshot").day != 90:
		return _fail("Expected two actual wars on day 90")
	if not await _ground_click(map, "") or not await _ground_click(map, EMPIRE):
		return _fail("Empty ground deselection or country ground selection")
	if not await _record(map, bridge, EMPIRE, PackedStringArray([WEST, SOUTH]), "empire"):
		return _fail("Empire selection and rendered enemies")
	await _click(map.get("_cities").lamarche)
	if not await _record(map, bridge, WEST, PackedStringArray([EMPIRE]), "aquitania"):
		return _fail("Aquitania selection and rendered enemy")
	if bridge.call("Snapshot").traveling:
		return _fail("Selection started travel")
	bridge.call("DebugOffline", 12.0)
	bridge.call("DismissReport")
	await _settle()
	if bridge.call("WarPhaseBetween", WEST, EMPIRE) != "Postwar" or not bridge.call("MapRelations", WEST).enemies.is_empty() or map.get("_relations").enemies.size() != 0:
		return _fail("Rebuilding did not clear active enemies")
	await _key(KEY_2)
	await _click(map.get("_cities").tiel)
	if not bridge.call("Snapshot").traveling or bridge.call("Snapshot").destination != "tiel":
		return _fail("Terrain travel")
	print("PASS UI W1: 3 layouts, 1/2/3, ground, city, empty, actual day 90 wars, enemies red only, day 450 clear, travel")
	quit()
