extends SceneTree

# P1a UI check: party/finance line, facility buttons, credit purchase lock, buying a horse.
# Run with the windowed Godot executable after building the .NET project:
#   "$GODOT" --path game --script res://tests/p1a_playthrough.gd --resolution 1280x720 --max-fps 60
func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	ui.get_node("EconomyBridge").set("UseSave", false)
	root.add_child(ui)
	var bridge: Node = ui.get_node("EconomyBridge")
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p1a-core-20261204")
	var s: Dictionary = bridge.call("Snapshot")
	if s.capacity != 20 or s.offers.is_empty():
		_fail("Expected capacity 20 and Kornfeld facilities")
		return
	# Buy beer on credit: cash goes negative, facility purchases lock.
	# Starting cash is 500 since 2026-12-04, enough for 20 beer, so this check starts from 300 as before.
	bridge.call("DebugCash", 300.0)
	var orders: Dictionary = ui.get("_order_buttons")
	ui.call("_select", "beer")
	if not _press(orders["true:0"]): return
	s = bridge.call("Snapshot")
	if s.cash >= 0.0 or s.cargo != 20:
		_fail("Credit purchase did not fill 20 beer into negative cash")
		return
	for offer: Dictionary in s.offers:
		if offer.allowed:
			_fail("Facility purchase must be locked while negative")
			return
	if not await _capture(output.path_join("credit.png")):
		return
	# Sell back to recover, then buy a second horse.
	if not _press(orders["false:0"]): return
	s = bridge.call("Snapshot")
	print("after sell-back cash %.2f" % s.cash)
	if s.cash < 0.0:
		_fail("Sell-back should restore positive cash")
		return
	var horse_allowed := false
	for offer: Dictionary in s.offers:
		if offer.id == "normal":
			horse_allowed = offer.allowed
	if horse_allowed:
		_fail("About 265 cash must not afford a 500 horse")
		return
	if not await _capture(output.path_join("market.png")):
		return
	print("PASS UI P1a | capacity 20 | credit lock | horse unaffordable at %.2f" % s.cash)
	quit()


func _press(button: Button) -> bool:
	if button.disabled:
		_fail("Expected enabled button: " + button.text)
		return false
	button.pressed.emit()
	return true


func _capture(path: String) -> bool:
	await process_frame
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
