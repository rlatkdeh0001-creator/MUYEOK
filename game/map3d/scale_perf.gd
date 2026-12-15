extends "res://map3d/views_check.gd"
## Compare the same paused opening map and Tiel close-up. Run only under bench_lock.py.


func _measure(map: Control, label: String) -> void:
	await _settle()
	var view: SubViewport = map.get("_viewport")
	var calls := 0
	var start := Time.get_ticks_usec()
	for i in FRAMES:
		await RenderingServer.frame_post_draw
		calls += _calls(view)
	var elapsed := Time.get_ticks_usec() - start
	print("MAP %s frames=%d usec=%d calls=%d fps=%.2f draw=%.2f distance=%.3f focus=%s" % [label, FRAMES, elapsed, calls, 1000000.0 * FRAMES / elapsed, float(calls) / FRAMES, map.get("_distance"), map.get("_focus")])


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	bridge.call("SetSpeed", 0)
	var map: Control = ui.get("_map")
	await _key(KEY_M)
	await _settle()
	if map.get("map_style") != 3 or not _check_labels(map, "opening", true):
		return _fail("Opening view or HUD")
	var scale_km: float = map.get("_city_points").kornfeld.z / 90.0
	await _measure(map, "opening")
	map.set("_focus", map.get("_city_points").tiel)
	map.set("_distance", 315.0 * scale_km)
	map.call("_place_camera")
	await _measure(map, "tiel")
	if not _check_labels(map, "tiel", false):
		return _fail("Tiel view or HUD")
	map.set("_focus", Vector3(25, 0, 38) * scale_km)
	map.set("_distance", 1100.0 * scale_km)
	map.call("_place_camera")
	await _measure(map, "farthest")
	if not _check_labels(map, "farthest", false) or bridge.call("Snapshot").day != 0:
		return _fail("Farthest view or paused clock")
	print("PASS UI comparable paused map samples")
	quit()
