extends SceneTree

func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	root.add_child(ui)
	await process_frame
	var bridge: Node = ui.get_node("EconomyBridge")
	var speeds: Dictionary = ui.get("_time_buttons")
	if speeds.keys() != [0, 1, 3, 5]:
		_fail("Expected only pause and 1/3/5 speed controls")
		return
	for speed in [3, 5, 1]:
		_click(speeds[speed])
		if bridge.call("Snapshot").speed != speed:
			_fail("Speed button did not apply the selected multiplier")
			return
	_key(KEY_M)
	_key(KEY_F9)
	await process_frame
	if bridge.call("Snapshot").speed != 60:
		_fail("F9 did not activate hidden debug speed")
		return
	var map: Control = ui.get("_map")
	var cities: Dictionary = map.get("_cities")
	_click(cities.eisenburg)
	var deadline := Time.get_ticks_msec() + 35000
	while Time.get_ticks_msec() < deadline:
		var state: Dictionary = ui.get("_state")
		if state.traveling and state.leg_index == 1 and state.leg_days_elapsed >= 2:
			break
		await process_frame
	var before: Dictionary = bridge.call("Snapshot")
	if before.destination != "eisenburg" or before.day != 6:
		_fail("Did not reach the second leg after six days")
		return
	bridge.call("SetSpeed", 0)
	var move := InputEventMouseMotion.new()
	move.position = cities.tiel.get_global_rect().get_center()
	root.push_input(move)
	if not cities.tiel.tooltip_text.begins_with("현재 위치 → 티엘 · 2"):
		_fail("Tiel tooltip did not show the recomputed route/time")
		return
	_click(cities.tiel)
	var after: Dictionary = bridge.call("Snapshot")
	if after.destination != "tiel" or after.journey_legs.size() != 1 or after.journey_legs[0].a != "eisenburg" or absf(after.journey_legs[0].days - 2.0) > 0.1:
		_fail("Reroute did not turn back near the two-day point")
		return
	move.position = Vector2(20, 20)
	root.push_input(move)
	await process_frame
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	var path := ProjectSettings.globalize_path("res://").path_join("../artifacts/p0.1-feedback-20261204/reroute.png")
	if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
		_fail("Cannot write 1280×720 reroute screenshot")
		return
	_key(KEY_F9)
	while bridge.call("Snapshot").traveling and Time.get_ticks_msec() < deadline:
		await process_frame
	var arrived: Dictionary = bridge.call("Snapshot")
	if arrived.traveling or arrived.city_id != "tiel" or arrived.day != 8:
		_fail("Did not return to Tiel on day eight")
		return
	print("PASS UI speed buttons and F9, hover/click reroute from second leg, Tiel arrival on day 8")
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
