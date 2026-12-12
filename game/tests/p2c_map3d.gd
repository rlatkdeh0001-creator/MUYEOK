extends SceneTree

# P2c: the 3D map and meeting a rival caravan on the road (user decisions 2026-12-10).
const OUT := "../artifacts/p2c-map3d-rival-meet-20261210/"


func _initialize() -> void:
	call_deferred("_play")


func _fail(message: String) -> void:
	push_error(message)
	print("FAIL UI p2c: ", message)
	quit(1)


func _shot(file: String) -> void:
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path("res://").path_join(OUT + file)
	var image := root.get_texture().get_image()
	if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
		_fail("Could not save %s (%s)" % [file, image.get_size()])


func _choice(buttons: Array, id: String) -> Button:
	for b: Button in buttons:
		if b.visible and String(b.get_meta("choice", "")) == id:
			return b
	return null


func _wait_for(bridge: Node, key: String, want_empty: bool, frames: int) -> Dictionary:
	var s: Dictionary = bridge.call("Snapshot")
	for i in frames:
		await process_frame
		s = bridge.call("Snapshot")
		var value = s[key]
		var empty: bool = (value as Dictionary).is_empty() if value is Dictionary else String(value).is_empty()
		if empty == want_empty:
			break
	return s


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	var map: Control = ui.get("_map")
	map.show()
	for i in 4:
		await process_frame
	# Every city is pinned on screen over its cube; the rival caravan is shown too (user decision 2026-12-10).
	var cities: Dictionary = map.get("_cities")
	if cities.size() != 12:
		return _fail("The 3D map should pin 12 cities, got %d" % cities.size())
	var screen := Rect2(Vector2.ZERO, Vector2(1280, 720))
	for id in cities:
		var tag: Button = cities[id]
		if not tag.visible or not screen.has_point(tag.position + tag.size / 2):
			return _fail("%s name tag is off screen (%s)" % [id, tag.position])
	var caravans: Dictionary = map.get("_caravans")
	if not caravans.has("me") or not caravans.has("hartmann") or not caravans.hartmann.visible:
		return _fail("The player's and the rival's caravans should be on the map: %s" % [caravans.keys()])
	await _shot("map_idle.png")

	# Clicking a city on the map sets out; on the road the map stays the main screen.
	cities.tiel.pressed.emit()
	await process_frame
	var s: Dictionary = bridge.call("Snapshot")
	if not s.traveling or s.destination != "tiel" or not map.visible:
		return _fail("Clicking Tiel should start the trip with the map shown (traveling=%s, map=%s)" % [s.traveling, map.visible])

	# A rival caravan 30 km ahead, coming the other way: they meet and the choice window opens at ×1.
	bridge.call("DebugRivalAhead", 30.0)
	bridge.call("SetSpeed", 60)
	s = await _wait_for(bridge, "meet", false, 900)
	if s.meet.is_empty():
		return _fail("No meeting with the rival caravan")
	if s.speed != 1:
		return _fail("Meeting a rival should drop the speed to ×1 (got ×%d)" % s.speed)
	var popup: PanelContainer = ui.get("_meet")
	var buttons: Array = ui.get("_meet_buttons")
	var rob := _choice(buttons, "rob")
	var share := _choice(buttons, "share")
	if not popup.visible or rob == null or not rob.text.begins_with("털기") or share == null or _choice(buttons, "pass") == null:
		return _fail("The meeting window should offer rob, share and pass")
	# Fresh start: the rival would learn Kornfeld and give Eisenburg, so it offers to share (user decision 2026-12-10).
	if not String(s.meet.text).contains("나누자고") or not share.text.contains("받아들이기"):
		return _fail("The rival should offer to share news: %s / %s" % [s.meet.text, share.text])
	bridge.call("SetSpeed", 0)
	await process_frame
	await process_frame
	var tags: Dictionary = map.get("_tags")
	if not String(tags.hartmann.text).begins_with("!"):
		return _fail("The rival met should be marked on the map: %s" % tags.hartmann.text)
	await _shot("meet.png")

	# Take up the offer: both learn what the other saw; the window reports it; closing it goes back to the road.
	share.pressed.emit()
	await process_frame
	s = bridge.call("Snapshot")
	if not s.meet.is_empty() or not String(s.meet_result).contains("시세를 나눴습니다"):
		return _fail("Sharing news should close the choice and report it: %s" % s.meet_result)
	await _shot("meet_info.png")
	ui.get("_meet_ok").pressed.emit()
	await process_frame
	if popup.visible:
		return _fail("확인 should close the meeting window")

	# Meet again and make no choice: once they are out of reach the rival has been let pass.
	bridge.call("DebugRivalAhead", 20.0)
	bridge.call("SetSpeed", 60)
	s = await _wait_for(bridge, "meet", false, 900)
	if s.meet.is_empty():
		return _fail("No second meeting")
	bridge.call("SetSpeed", 60)
	s = await _wait_for(bridge, "meet", true, 900)
	if not s.meet.is_empty() or not String(s.meet_result).contains("그냥 지나쳤습니다"):
		return _fail("Without a choice the rival should be let pass: %s" % s.meet_result)
	var passed_text := String(s.meet_result)
	ui.get("_meet_ok").pressed.emit()

	# Arriving in Tiel brings the market back.
	bridge.call("SetSpeed", 60)
	for i in 2400:
		await process_frame
		s = bridge.call("Snapshot")
		if not s.traveling:
			break
	if s.traveling or map.visible or not ui.get("_market_layout").visible:
		return _fail("Arriving should close the map and show the market (traveling=%s, map=%s)" % [s.traveling, map.visible])
	await _shot("arrived_market.png")
	var book: String = bridge.call("RivalBook")
	if not book.contains("플레이어 상단과 마주침") or not book.contains("시세를 나눔"):
		return _fail("The rival's books should record the meetings")
	print("PASS UI p2c 3D map: 12 cities pinned, both caravans shown, click-to-travel, rival met at ×1 with rob/share/pass, rival's offer taken up → news shared, no choice → \"%s\", arrival shows the market, rival books record it." % passed_text)
	quit()
