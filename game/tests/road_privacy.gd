extends "res://tests/road_tiers_ui.gd"
## Run with a throwaway world. Check the bridge payloads, not only currently visible controls.

func _private(value: Variant) -> bool:
	if value is Dictionary:
		for key in value:
			var field := str(key).to_snake_case()
			if field in ["road_progress", "road_gauge", "road_gauges", "gauges", "passages", "traffic", "progression", "road_xp", "open_passages", "npc_points", "road_threshold"] or _private(value[key]):
				return true
	elif value is Array:
		for item in value:
			if _private(item): return true
	elif value is String:
		for term in ["길 게이지", "도로 게이지", "도로 경험치", "길 경험치", "통행 횟수", "길 점수", "승급 문턱"]:
			if value.contains(term): return true
	return false


func _public_view(ui: Control, bridge: Node) -> bool:
	var snapshot: Dictionary = bridge.call("Snapshot")
	var data: Dictionary = bridge.call("MapData")
	var state: Dictionary = bridge.call("MapState")
	if _private([snapshot, data, state]) or snapshot.road_revision != data.road_revision or data.road_revision != state.road_revision:
		return false
	if snapshot.roads.size() != 67 or data.roads.size() != 67: return false
	for i in 67:
		var road: Dictionary = data.roads[i]
		var row: Dictionary = snapshot.roads[i]
		if road.size() != 6 or not road.has_all(["a", "b", "km", "kind", "tier", "points"]): return false
		if row.size() != 5 or not row.has_all(["a", "b", "km", "days", "tier"]): return false
		if road.a != row.a or road.b != row.b or road.tier != row.tier: return false
	for city: Dictionary in data.cities:
		if city.size() != 7 or not city.has_all(["id", "name", "x", "z", "capital", "realm", "color"]): return false
	for node in ui.find_children("*", "Control", true, false):
		if _private(node.tooltip_text): return false
		if (node is Label or node is Button or node is RichTextLabel) and _private(node.text): return false
	return true


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	if bridge.get("UseSave") != false: return _fail("Unsafe save setting")
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	bridge.call("DebugCash", 1000000.0)
	for i in 4: await process_frame
	if not _public_view(ui, bridge): return _fail("Unexpected road fields in starting UI")
	var before: Array = bridge.call("MapData").roads
	bridge.call("DebugOffline", 60.0)
	for i in 4: await process_frame
	var snapshot: Dictionary = bridge.call("Snapshot")
	if snapshot.day != 1800 or snapshot.road_revision <= 0: return _fail("No natural upgrade after 1800 days")
	if not _public_view(ui, bridge): return _fail("Private fields in report or market")
	bridge.call("DismissReport")
	await process_frame
	await _key(KEY_M)
	for i in 4: await process_frame
	var map: Control = ui.get("_map")
	if not map.is_visible_in_tree() or not _public_view(ui, bridge): return _fail("Private fields or stale map")
	var changed := 0
	for i in 67:
		var road: Dictionary = snapshot.roads[i]
		if road.tier != before[i].tier:
			changed += 1
			var key := str(road.a) + "|" + str(road.b)
			if not map.get("_road_meshes").has(key) or map.get("_roads")[key].link.tier != road.tier:
				return _fail("Missing or stale upgraded mesh " + key)
	if changed == 0: return _fail("No visible tier differences")
	print("PASS R2 privacy: Snapshot, MapData, MapState, market, offline report, map controls and tooltips; changed pairs=", changed)
	quit(0)
