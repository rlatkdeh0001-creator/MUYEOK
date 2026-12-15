extends "res://map3d/views_check.gd"
## Headless R1: real route button and keyboard input, no player data.

const NAMES := {"none": "길 없음", "dirt": "흙길", "gravel": "자갈길", "paved": "포장도로", "imperial": "제국길"}


func _point(at: Vector2) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = at
	motion.global_position = at
	root.push_input(motion, true)
	await process_frame


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	if bridge.get("UseSave") != false or not bridge.has_method("DebugRoadTier"):
		return _fail("Requires the R1 debug bridge with saving disabled")
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	for i in 4: await process_frame
	var button: Button = ui.get("_move_buttons").mittelfeld
	var scroll: ScrollContainer = button.get_parent().get_parent()
	scroll.ensure_control_visible(button)
	await process_frame
	await _point(button.get_global_rect().get_center())
	if root.gui_get_hovered_control() != button or not button.text.contains("흙길"):
		return _fail("Kornfeld → Mittelfeld button not reachable: " + button.text)
	var revision: int = bridge.call("MapState").road_revision
	await _key(KEY_KP_ADD)
	if bridge.call("MapState").road_revision == revision or not button.text.contains("자갈길"):
		return _fail("+ on hovered direct route did not promote it to gravel: " + button.text)
	for change: Array in [[KEY_PLUS, "paved"], [KEY_EQUAL, "imperial"], [KEY_KP_ADD, "imperial"],
			[KEY_MINUS, "paved"], [KEY_KP_SUBTRACT, "gravel"], [KEY_MINUS, "dirt"], [KEY_MINUS, "none"],
			[KEY_MINUS, "none"], [KEY_KP_ADD, "dirt"]]:
		await _key(change[0])
		var route: Dictionary = ui.get("_state").routes.filter(func(r): return r.id == "mittelfeld").front()
		if route.tier != change[1] or not button.text.contains(NAMES[change[1]]) or not button.text.ends_with("약 %d일" % route.days):
			return _fail("Stale market tier / ETA: " + button.text)
		if not scroll.get_global_rect().encloses(button.get_global_rect()):
			return _fail("Clipped route button: " + button.text)
	print("PASS R1 market keyboard +/-: five names, ETA from bridge and bounds")
	var map: Control = ui.get("_map")
	await _key(KEY_M)
	for i in 4: await process_frame
	var roads: Dictionary = map.get("_road_meshes")
	var unchanged: Mesh = roads["tiel|westheim"].mesh
	var sample: MeshInstance3D = roads["tiel|nordheim"]
	var previous := sample.mesh
	var fill: Color = sample.material_override.albedo_color
	var last_width := 0.0
	var last_edge := 0.0
	for tier: String in NAMES:
		if not bridge.call("DebugRoadTier", "nordheim", "tiel", -1 if tier == "none" else 1):
			return _fail("Bridge rejected " + tier)
		await process_frame
		if sample.mesh == previous or unchanged != roads["tiel|westheim"].mesh or sample.material_override.albedo_color != fill:
			return _fail("Expected only the changed segment to redraw, retaining terrain color: " + tier)
		previous = sample.mesh
		if map.get("_spans").size() != (35 if tier == "none" else 36):
			return _fail("Incorrect distance label count for " + tier)
		var arrays := sample.mesh.surface_get_arrays(0)
		var vertices: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
		var origin: Vector3 = map.get("_city_points").tiel
		var side := Vector3.UP.cross(map.get("_city_points").nordheim - origin).normalized()
		var half_width := 0.0
		var body := 0.0
		for i in vertices.size():
			var offset := absf((vertices[i] - origin).dot(side))
			half_width = maxf(half_width, offset)
			if arrays[Mesh.ARRAY_COLOR] == null or arrays[Mesh.ARRAY_COLOR][i].r > 0.9:
				body = maxf(body, offset)
		var edge := half_width - body
		if half_width <= last_width or body <= 0.0 or (tier in ["gravel", "paved", "imperial"] and edge <= last_edge):
			return _fail("Width / rim not distinguishable: %s %.3f %.3f" % [tier, half_width, edge])
		last_width = half_width
		last_edge = edge
		if tier == "none" and (vertices.size() < 12 or ((vertices[1] + vertices[2]) / 2).distance_to((vertices[6] + vertices[11]) / 2) < 1.0):
			return _fail("Missing gap in dashed crossing")
	print("PASS R1 geometry: gaps, five widths, increasing rims, same fill, label add/remove, unchanged neighbour")
	var crossing: Dictionary = map.get("_roads")["lerchenfeld|wiesental"]
	var saved: PackedVector3Array = crossing.points.duplicate()
	var bends: Array = crossing.link.points.duplicate()
	var mesh: MeshInstance3D = roads["lerchenfeld|wiesental"]
	var dash := mesh.mesh
	# No Changed signal: the next MapState.road_revision alone must invalidate the display.
	bridge.set_block_signals(true)
	var ok: bool = bridge.call("DebugRoadTier", "wiesental", "lerchenfeld", 1)
	bridge.set_block_signals(false)
	for i in 2: await process_frame
	if not ok or mesh.mesh == dash or map.get("_spans").size() != 37 or crossing.points != saved:
		return _fail("Revision-only update lost an offroad bend or a label")
	var promoted: Array = bridge.call("MapData").roads.filter(func(r): return r.a == "lerchenfeld" and r.b == "wiesental")
	if bends.size() < 3 or promoted.size() != 1 or promoted[0].tier != "dirt" or promoted[0].points != bends:
		return _fail("Bridge changed the survey geometry during offroad promotion")
	var camera: Camera3D = map.get("_camera")
	map.set("_focus", map.get("_city_points").tiel)
	map.set("_distance", 190.0 * float(map.get("_km")))
	map.call("_place_camera")
	for i in 3: await process_frame
	var pose := camera.global_transform
	var target: MeshInstance3D = roads["tiel|ostheim"]
	var initial := target.mesh
	await _point(camera.unproject_position(map.call("_along", "tiel", "ostheim", 0.55)))
	await _key(KEY_PLUS)
	if target.mesh == initial or camera.global_transform != pose or map.get("_roads")["ostheim|tiel"].link.tier != "gravel":
		return _fail("+ on map did not target the road under the cursor")
	await _key(KEY_MINUS)
	if map.get("_roads")["tiel|ostheim"].link.tier != "dirt" or bridge.call("Snapshot").traveling:
		return _fail("− on map did not restore the road in place")
	print("PASS R1 revision-only redraw, crossing bends, map pointer +/- without travel or camera movement")
	quit()
