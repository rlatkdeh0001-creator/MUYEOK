extends SceneTree

func _initialize() -> void:
	call_deferred("_check")

func _check() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	await process_frame
	var data: Dictionary = bridge.call("MapData")
	var snapshot: Dictionary = bridge.call("Snapshot")
	var counts := {"none": 0, "dirt": 0}
	var network := {}
	for road: Dictionary in data.roads:
		if not counts.has(road.get("tier")):
			return _fail("Unknown or missing tier")
		network[road.a + "|" + road.b] = road.tier
		counts[road.tier] += 1
	if counts.dirt != 36 or counts.none != 31 or data.roads.size() != snapshot.roads.size():
		return _fail("Road network missing from bridge")
	for road: Dictionary in snapshot.roads:
		var key: String = road.a + "|" + road.b
		if network.get(key) != road.tier or not network.erase(key):
			return _fail("Missing, inconsistent or duplicate snapshot tier: " + key)
		var speed := 12.5 if road.tier == "none" else 25.0
		if road.days != ceili(float(road.km) / speed - 1e-9):
			return _fail("Incorrect initial ETA for " + road.a + " -> " + road.b)
	var map: Control = ui.get("_map")
	map.show()
	for i in 4: await process_frame
	if map.get("_roads").size() != data.roads.size() * 2 or map.get("_spans").size() != counts.dirt:
		return _fail("The map must retain all travel paths but only label built roads")
	for road: Dictionary in data.roads:
		var mesh: MeshInstance3D = map.get("_road_meshes")[road.a + "|" + road.b]
		if not mesh.mesh or (road.tier == "none" and mesh.mesh.surface_get_array_len(0) < 12):
			return _fail("Missing dotted crossing mesh")
		if road.tier == "none":
			var vertices: PackedVector3Array = mesh.mesh.surface_get_arrays(0)[Mesh.ARRAY_VERTEX]
			var end := (vertices[1] + vertices[2]) / 2
			var start := (vertices[6] + vertices[11]) / 2
			if start.distance_to(end) < 1.0:
				return _fail("No gap between offroad dashes")
	print("PASS EXP2 tier bridge and map: ", counts, " with correct ETA and separate offroad geometry")
	quit()

func _fail(reason: String) -> void:
	push_error(reason)
	quit(1)
