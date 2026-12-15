extends "res://map3d/views_check.gd"
## Exercise the real R1 mesh after promotion. No player save or rendering required.

func _inspect(key: String, mesh: Mesh, terrain: Node3D) -> bool:
	var faces := mesh.get_faces()
	if faces.is_empty(): return false
	var reversed := 0
	var low := INF
	var at := Vector3.ZERO
	for i in range(0, faces.size(), 3):
		var a := faces[i]
		var b := faces[i+1]
		var c := faces[i+2]
		# RoadRibbon winds along the segment then across Vector3.UP.cross(direction).
		if (b-a).cross(c-a).y <= 0.0:
			reversed += 1
		for p: Vector3 in [(a+b)*0.5, (b+c)*0.5, (c+a)*0.5, (a+b+c)/3.0]:
			var clearance: float = p.y - terrain.height_at(p.x, p.z)
			if clearance < low:
				low = clearance
				at = p
	print(key, " reversed=", reversed, " min clearance=", low, " at=", at)
	return reversed == 0 and low > 0.0


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	for i in 4: await process_frame
	await _key(KEY_M)
	for i in 4: await process_frame
	var map: Control = ui.get("_map")
	var examples := {"kaltenbrunn|schneefeld": "paved", "beaumarche|lerchenfeld": "imperial"}
	for key: String in examples:
		var ends := key.split("|")
		for i in (3 if examples[key] == "paved" else 4):
			if not bridge.call("DebugRoadTier", ends[0], ends[1], 1):
				return _fail("Cannot promote " + key)
	for i in 4: await process_frame
	var valid := true
	for key: String in examples:
		if map.get("_roads")[key].link.tier != examples[key]: return _fail("Stale " + key)
		if not _inspect(key, map.get("_road_meshes")[key].mesh, map.get("_terrain")): valid = false
	if not valid: return _fail("Folded or buried promoted ribbon")
	print("PASS R1 promoted bends: winding, edge midpoints and centroid clearance")
	quit()
