extends SceneTree

const EXPECTED_ROUTE := "코른펠트 → 티엘 → 아이젠부르크 · 10일"


func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	root.add_child(ui)
	await process_frame
	var bridge: Node = ui.get_node("EconomyBridge")
	var direct: Dictionary = ui.get("_move_buttons")
	if not direct.has("tiel") or direct.has("eisenburg"):
		_fail("Direct buttons do not match Kornfeld's neighbors")
		return
	_click(ui.get("_time_buttons")[60])
	_key(KEY_M)
	await process_frame
	var map: Control = ui.get("_map")
	var cities: Dictionary = map.get("_cities")
	if not map.visible or not cities.eisenburg.tooltip_text.begins_with(EXPECTED_ROUTE):
		_fail("Eisenburg tooltip is missing the ten-day shortest route")
		return
	var start: Dictionary = bridge.call("Snapshot")
	_click(cities.eisenburg)
	var depart: Dictionary = bridge.call("Snapshot")
	if not depart.traveling or depart.destination != "eisenburg" or depart.journey_legs.size() != 2 or depart.journey_text != EXPECTED_ROUTE:
		_fail("Map click did not start the full shortest route")
		return
	var deadline := Time.get_ticks_msec() + 35000
	var captured := false
	while Time.get_ticks_msec() < deadline:
		var now: Dictionary = ui.get("_state")
		if not now.traveling:
			break
		if not captured and now.leg_index == 1 and now.leg_days_elapsed == 2:
			var status: Label = map.get("_status")
			if not status.text.contains(EXPECTED_ROUTE) or not status.text.contains("4일 남음"):
				_fail("Map does not show the route and live remaining days")
				return
			if not cities.tiel.tooltip_text.contains("2일 전") or bridge.call("Preview", "grain", true, 1).allowed:
				_fail("Tiel pass-through memory is missing or trading is enabled")
				return
			var path := ProjectSettings.globalize_path("res://").path_join("../artifacts/p0.1-feedback-20261204/route.png")
			await RenderingServer.frame_post_draw
			var image := root.get_texture().get_image()
			if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
				_fail("Cannot save the 1280×720 route screenshot")
				return
			captured = true
		await process_frame
	var arrived: Dictionary = bridge.call("Snapshot")
	if not captured or arrived.traveling or arrived.city_id != "eisenburg" or arrived.day - start.day != 10:
		_fail("Screenshot or ten-day arrival failed")
		return
	if not cities.tiel.tooltip_text.contains("6일 전"):
		_fail("Tiel price memory was not frozen at the pass-through time")
		return
	_key(KEY_ESCAPE)
	if map.visible or not direct.has("tiel") or direct.has("kornfeld"):
		_fail("Direct route buttons were not restored on arrival")
		return
	print("PASS UI shortest route: Kornfeld → Tiel → Eisenburg (10 days), live route/progress, Tiel prices frozen on day 4, direct buttons unchanged")
	quit()


func _key(code: Key) -> void:
	var event := InputEventKey.new()
	event.keycode = code
	event.pressed = true
	root.push_input(event)


func _click(button: Button) -> void:
	var event := InputEventMouseButton.new()
	event.position = button.get_global_rect().get_center()
	event.button_index = MOUSE_BUTTON_LEFT
	event.pressed = true
	root.push_input(event)
	var release := event.duplicate() as InputEventMouseButton
	release.pressed = false
	root.push_input(release)


func _fail(message: String) -> void:
	push_error(message)
	quit(1)
