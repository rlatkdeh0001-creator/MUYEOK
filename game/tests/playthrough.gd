extends SceneTree

# Run with the windowed Godot executable after building the .NET project.
func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	ui.get_node("EconomyBridge").set("UseSave", false)
	root.add_child(ui)
	var bridge: Node = ui.get_node("EconomyBridge")
	var initial: Dictionary = bridge.call("Snapshot")
	if initial.city_id != "kornfeld" or initial.cash != 300.0:
		_fail("Unexpected initial city or cash")
		return
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p0-econ-sim-20261204")
	if not await _capture(output.path_join("market.png")):
		return
	var orders: Dictionary = ui.get("_order_buttons")
	var speeds: Dictionary = ui.get("_time_buttons")
	var moves: Dictionary = ui.get("_move_buttons")
	if not _press(orders["true:10"]): return
	var purchased: Dictionary = bridge.call("Snapshot")
	if purchased.cargo != 10 or purchased.cash >= initial.cash:
		_fail("Buying 10 grain did not change cash/cargo")
		return
	if not _press(speeds[60]) or not _press(moves["tiel"]): return
	if not orders["true:10"].disabled or not orders["false:10"].disabled:
		_fail("Trade buttons must be disabled during travel")
		return
	var deadline := Time.get_ticks_msec() + 20000
	while bridge.call("Snapshot").traveling and Time.get_ticks_msec() < deadline:
		await process_frame
	var arrived: Dictionary = bridge.call("Snapshot")
	if arrived.traveling or arrived.city_id != "tiel" or arrived.day - purchased.day != 4:
		_fail("Arrival did not occur after four game days")
		return
	var remembered := false
	for entry: Dictionary in arrived.memory:
		if entry.city == "코른펠트":
			remembered = entry.age.contains("4일 전") and entry.prices != "—"
	if not remembered:
		_fail("Departure market snapshot was not frozen in transit")
		return
	if not _press(speeds[0]) or not _press(orders["false:10"]): return
	var sold: Dictionary = bridge.call("Snapshot")
	if sold.cargo != 0 or sold.cash <= initial.cash:
		_fail("Selling 10 grain did not clear cargo and earn a profit")
		return
	if not await _capture(output.path_join("after-sale.png")):
		return
	print("PASS UI Kornfeld → Tiel | 10 grain | day %d → %d | %.2f → %.2f → %.2f | profit +%.2f" % [
		purchased.day + 1, sold.day + 1, initial.cash, purchased.cash, sold.cash, sold.cash - initial.cash])
	quit()


func _press(button: Button) -> bool:
	if button.disabled:
		_fail("Expected enabled button: " + button.text)
		return false
	button.pressed.emit()
	return true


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
