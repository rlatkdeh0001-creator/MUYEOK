extends "res://tests/road_tiers_ui.gd"
## A visible road may be wider than the forgiving centreline target at maximum zoom.

func _on_mesh(camera: Camera3D, pos: Vector2, mesh: Mesh) -> bool:
	var ray := camera.project_ray_normal(pos)
	var origin := camera.project_ray_origin(pos)
	var faces := mesh.get_faces()
	for i in range(0, faces.size(), 3):
		if Geometry3D.ray_intersects_triangle(origin, ray, faces[i], faces[i+1], faces[i+2]) != null:
			return true
	return false


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	for i in 4: await process_frame
	await _key(KEY_M)
	for i in 3:
		if not bridge.call("DebugRoadTier", "tiel", "nordheim", 1): return _fail("Cannot promote to imperial")
	var map: Control = ui.get("_map")
	map.set("_focus", Vector3(8.5, 0.0, -79.5))
	map.set("_distance", 140.0 * float(map.get("_km")))
	map.call("_place_camera")
	for i in 4: await process_frame
	var road: MeshInstance3D = map.get("_road_meshes")["tiel|nordheim"]
	var camera: Camera3D = map.get("_camera")
	var link: Dictionary = map.get("_roads")["tiel|nordheim"].link
	var edge := Vector2(652, 360)
	var empty := Vector2(690, 360)
	for tier: String in ["imperial", "paved"]:
		if link.tier != tier: return _fail("Unexpected tier: " + str(link.tier))
		await _point(empty)
		if root.gui_get_hovered_control() != map or _on_mesh(camera, empty, road.mesh): return _fail("Expected blank ground")
		var revision: int = bridge.call("MapState").road_revision
		await _key(KEY_MINUS)
		if bridge.call("MapState").road_revision != revision: return _fail("Blank ground changed a road")
		await _key(KEY_3)
		await _point(edge)
		await _key(KEY_MINUS)
		if map.get("_view") != 4 or bridge.call("MapState").road_revision != revision: return _fail("Diplomacy changed a road")
		await _key(KEY_1)
		await _point(edge)
		if root.gui_get_hovered_control() != map or not _on_mesh(camera, edge, road.mesh): return _fail("Pointer must hit visible road geometry")
		print(tier, " ray hits surface at ", edge, " hover=map, candidate=", map.call("debug_road_at_cursor").get("tier", "none"))
		await _key(KEY_MINUS)
		if link.tier != ("paved" if tier == "imperial" else "gravel") or bridge.call("MapState").road_revision != revision + 1:
			return _fail("Missed wide road at maximum zoom: " + tier)
	print("PASS R1 pick: projected imperial and paved surfaces, empty ground and diplomacy")
	quit()
