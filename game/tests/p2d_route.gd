extends SceneTree

const OUT := "../artifacts/p2d-auto-trade-20261210/"

func _initialize() -> void:
	call_deferred("_play")

func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	bridge.call("SetSpeed", 0)
	var button: Button = ui.get("_auto_button")
	if button.visible: return _fail("Route button must be hidden until unlock")
	bridge.call("DebugHorses", 17)
	bridge.call("DebugCash", 10500.0)
	var facilities: Control = ui.get("_facilities")
	for node in facilities.get_children():
		if node is Button and node.text == "마구간·마차 공방": node.pressed.emit()
	var stable: Control = ui.get("_stable")
	if not stable.visible: return _fail("Stable did not open")
	var controls: Dictionary = ui.get("_stable_controls")
	await process_frame
	controls.normal.amount.get_line_edit().text = "18"
	controls.normal.target.pressed.emit()
	var notice: PanelContainer = ui.get("_auto_notice")
	if not notice.visible or not button.visible: return _fail("Buying the 18th horse must unlock the route and show a notice: " + String(ui.get("_stable_result").text))
	if not await _shot("route_unlock.png"): return
	ui.call("_dismiss_auto_notice")
	if notice.visible: return _fail("Unlock notice remained visible")
	button.pressed.emit()
	var panel: Control = ui.get("_auto_panel")
	var cities: OptionButton = panel.get("_city")
	for id in ["kornfeld", "tiel", "salzbrueck"]:
		for i in cities.item_count:
			if cities.get_item_metadata(i) == id:
				cities.select(i)
				panel.call("_add_city")
	if panel.get("_stops").item_count != 3: return _fail("Could not add all three stops")
	panel.call("_select_stop", 0)
	await process_frame
	var rows: Dictionary = panel.get("priority_rows")
	rows.grain.pressed.emit()
	if rows.grain.text != "곡물 · 높음": return _fail("Left-click path did not raise grain priority")
	var right := InputEventMouseButton.new()
	right.button_index = MOUSE_BUTTON_RIGHT
	right.pressed = true
	rows.grain.gui_input.emit(right)
	if not rows.grain.text.ends_with("일반"): return _fail("Right-click path did not lower grain priority")
	rows.grain.pressed.emit()
	if not await _shot("route_editor.png"): return
	panel.get("_run").pressed.emit()
	var state: Dictionary = bridge.call("Snapshot")
	var map: Control = ui.get("_map")
	if not state.auto_running or not map.visible or panel.visible or state.destination != "tiel":
		return _fail("Route did not start on the map towards Tiel")
	if not await _shot("route_running.png"): return
	bridge.call("DebugOffline", 1.1)
	bridge.call("DismissReport")
	ui.call("_open_auto_route", true)
	var book: Label = panel.get("_book_text")
	if not panel.visible or book.text.begins_with("완료 0바퀴") or not book.text.contains("순손익"):
		return _fail("Offline progress did not fill the lap book: " + book.text)
	if not await _shot("route_ledger.png"): return
	panel.get("_run").pressed.emit()
	if bridge.call("Snapshot").auto_running: return _fail("Route stop button did not stop automation")
	print("PASS UI p2d_route: batch unlock, three stops, both priority clicks, route map, offline lap book, stop")
	quit()

func _shot(name: String) -> bool:
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path("res://").path_join(OUT + name)
	var image := root.get_texture().get_image()
	if image == null or image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
		_fail("Could not save 1280×720 screenshot: " + name)
		return false
	return true

func _fail(message: String) -> void:
	push_error(message)
	quit(1)
