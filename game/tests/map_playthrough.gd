extends SceneTree


func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	root.add_child(ui)
	await process_frame
	var bridge: Node = ui.get_node("EconomyBridge")
	var goods: Dictionary = ui.get("_good_buttons")
	var orders: Dictionary = ui.get("_order_buttons")
	var speeds: Dictionary = ui.get("_time_buttons")
	var map: Control = ui.get("_map")
	var cities: Dictionary = map.get("_cities")
	if goods.monster.visible or goods.cloth.visible or not goods.iron.visible:
		_fail("Kornfeld rows do not match the market")
		return
	_click(goods.iron)
	_click(orders["true:1"])
	if bridge.call("Snapshot").cargo != 1:
		_fail("Could not buy iron for the unlisted cargo check")
		return
	_click(speeds[60])
	_key(KEY_M)
	await process_frame
	if not map.visible or cities.size() != 5:
		_fail("M did not open a map with five cities: visible=%s cities=%d input=%s" % [map.visible, cities.size(), ui.is_processing_input()])
		return
	_click(cities.eisenburg)
	var status: Label = map.get("_status")
	if bridge.call("Snapshot").traveling or not status.text.contains("직접 연결된 길이 없음"):
		_fail("Disconnected city incorrectly started travel or omitted the explanation")
		return
	_key(KEY_M)
	if map.visible:
		_fail("M did not close the map")
		return
	_key(KEY_M)
	if status.text.contains("직접 연결된 길이 없음"):
		_fail("Reopening the map retained feedback from a dismissed click")
		return
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p0.1-feedback-20261204")
	if not await _capture(output.path_join("map.png")):
		return
	var before: Dictionary = bridge.call("Snapshot")
	_click(cities.tiel)
	var depart: Dictionary = bridge.call("Snapshot")
	if not depart.traveling or depart.destination != "tiel" or depart.travel_days_left != 4:
		_fail("Connected map click did not start the four-day trip")
		return
	var deadline := Time.get_ticks_msec() + 20000
	var saw_progress := false
	while bridge.call("Snapshot").traveling and Time.get_ticks_msec() < deadline:
		var snapshot: Dictionary = bridge.call("Snapshot")
		if snapshot.travel_days_left < 4 and status.text.contains("일 남음"):
			saw_progress = true
		await process_frame
	var arrived: Dictionary = bridge.call("Snapshot")
	if not saw_progress or arrived.traveling or arrived.city_id != "tiel" or arrived.day - before.day != 4:
		_fail("Travel progress or arrival did not match the selected route")
		return
	_key(KEY_ESCAPE)
	await process_frame
	if map.visible or not goods.iron.visible or not goods.cloth.visible or not goods.monster.visible:
		_fail("ESC did not restore the Tiel market with carried iron")
		return
	var cells: Dictionary = ui.get("_market_cells")
	if cells.iron[2].text != "이 도시에서는 거래 불가" or not orders["false:1"].disabled:
		_fail("Unlisted iron cargo is not marked and blocked")
		return
	if not cities.kornfeld.tooltip_text.contains("4일 전"):
		_fail("The map tooltip did not retain Kornfeld's observed age")
		return
	_click(speeds[0])
	if not await _capture(output.path_join("arrival.png")):
		return
	print("PASS UI M/Esc, disconnected city feedback, map click Kornfeld → Tiel (4 days), progress/last-seen tooltip, unlisted iron cargo")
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


func _capture(path: String) -> bool:
	await process_frame
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
		_fail("Cannot save 1280×720 screenshot: " + path)
		return false
	return true


func _fail(message: String) -> void:
	push_error(message)
	quit(1)
