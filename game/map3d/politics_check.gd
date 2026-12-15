extends "res://map3d/diplomacy_check.gd"
## 추가 지시 3: 실제 전쟁 두 건과 데이터의 시작 동맹을 사용한다. 성능 측정은 별도 실행.
const NORTH := "north_duchy"
const SKA := "ska"
const SHOTS := "../artifacts/map-scale-20261214/politics/"


func _pose(map: Control, focus: Vector3, distance: float) -> void:
	map.set("_focus", focus)
	map.set("_distance", distance)
	map.call("_place_camera")
	await _settle()


func _shot(name: String) -> bool:
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	var folder := ProjectSettings.globalize_path("res://").path_join(SHOTS).simplify_path()
	if DirAccess.make_dir_recursive_absolute(folder) != OK:
		return false
	print("CAPTURE ", name, " ", image.get_size())
	return image.get_size() == Vector2i(1280, 720) and image.save_png(folder.path_join(name + ".png")) == OK


func _check_pixels(map: Control, political: bool) -> bool:
	var image := root.get_texture().get_image()
	var samples := {}
	var matches := {}
	var wrong := {}
	for realm in [EMPIRE, WEST, SOUTH, NORTH, SKA]:
		samples[realm] = 0
		matches[realm] = 0
		wrong[realm] = 0
	for y in range(138, 628, 4):
		for x in range(60, 1220, 4):
			var realm: String = map.call("_realm_under", Vector2(x, y))
			if not samples.has(realm):
				continue
			var c := image.get_pixel(x, y)
			samples[realm] += 1
			if political:
				if (realm == EMPIRE and c.r > 0.78 and c.g > 0.76 and c.b > 0.7 and c.r >= c.b) or (realm == WEST and c.b > c.r * 1.17 and c.r > c.g * 1.15) or (realm == SKA and c.b > 0.72 and c.g > c.r * 1.2 and c.b > c.g):
					matches[realm] += 1
			else:
				var red := c.r > 0.55 and c.r > c.g * 1.75 and c.r > c.b * 1.65
				var blue := c.b > 0.60 and c.b > c.r * 1.7 and c.b > c.g * 1.55
				if (red and realm in [WEST, SOUTH]) or (blue and realm == NORTH):
					matches[realm] += 1
				elif red or blue:
					wrong[realm] += 1
	print("PIXELS political=", political, " samples=", samples, " matches=", matches, " wrong=", wrong)
	var expected := [EMPIRE, WEST, SKA] if political else [WEST, SOUTH, NORTH]
	for realm: String in samples:
		if samples[realm] < 50 or wrong[realm] > 0.03 * samples[realm]:
			return false
		if expected.has(realm) and matches[realm] < 0.35 * samples[realm]:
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
	await _key(KEY_M)
	await _settle()
	if not _check_labels(map, "start", true):
		return _fail("Initial labels")
	var km: float = map.get("_city_points").kornfeld.z / 90.0
	var distant := Vector3(20, 0, 45) * km
	await _pose(map, distant, 1050 * km)
	if map.get("map_style") != 3 or not _check_labels(map, "world", false) or not _check_pixels(map, true):
		return _fail("Political colours or label contrast layout")
	if not await _shot("political_world"):
		return _fail("Political world")
	await _pose(map, map.get("_city_points").tiel, 315 * km)
	if not _check_labels(map, "tiel", false) or not await _shot("political_tiel"):
		return _fail("Tiel layout")
	var terrain: Node = map.get("_terrain")
	if terrain.call("realm_at", Vector3(-182, 0, -82) * km) != WEST or terrain.call("realm_at", Vector3(-300, 0, -120) * km) != "":
		return _fail("Near western land and remaining wilderness")
	await _pose(map, Vector3(-175, 0, -37) * km, 345 * km)
	if not await _shot("aquitania_wild"):
		return _fail("Western land")
	await _key(KEY_2)
	await _settle()
	if map.get("map_style") != 2 or bridge.call("MapRelations", NORTH).allies != PackedStringArray([EMPIRE]) or bridge.call("MapRelations", EMPIRE).allies != PackedStringArray([NORTH]):
		return _fail("Terrain or initial alliance mismatch")
	await _pose(map, Vector3(0, 0, 13) * km, 745 * km)
	await _key(KEY_3)
	if not await _ground_click(map, NORTH) or map.get("_relations").name != "북부 공국":
		return _fail("Cityless country cannot be selected")
	if not bridge.call("DebugStartTension", EMPIRE, WEST) or not bridge.call("DebugStartTension", SOUTH, EMPIRE):
		return _fail("Two wars")
	bridge.call("DebugCash", 100000000.0)
	bridge.call("DebugOffline", 3.0)
	bridge.call("DismissReport")
	await _settle()
	await _click(map.get("_cities").tiel)
	await _settle()
	var data: Dictionary = map.get("_relations")
	print("DIPLOMACY: ", data, " day=", bridge.call("Snapshot").day)
	if bridge.call("Snapshot").day != 90 or bridge.call("WarPhaseBetween", EMPIRE, WEST) != "War" or bridge.call("WarPhaseBetween", EMPIRE, SOUTH) != "War":
		return _fail("Expected two actual wars")
	if data.enemies != PackedStringArray([WEST, SOUTH]) or data.allies != PackedStringArray([NORTH]) or not _check_pixels(map, false):
		return _fail("Expected red enemies and a blue northern ally")
	if not await _shot("diplomacy_empire"):
		return _fail("Diplomacy capture")
	await _click(map.get("_cities").lamarche)
	await _settle()
	if not map.get("_relations").allies.is_empty() or bridge.call("Snapshot").traveling:
		return _fail("Unexpected alliance or travel on changing selection")
	print("PASS UI politics: world, Tiel, monster land, two enemies and a cityless ally")
	quit()
