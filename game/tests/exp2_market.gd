extends "res://map3d/views_check.gd"
## Real mouse events: pick a slow crossing even when the automatic route prefers roads.

func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	await process_frame
	bridge.call("TravelTo", "mittelfeld", true)
	bridge.call("DebugOffline", 1.0)
	bridge.call("DismissReport")
	bridge.call("DebugCalm")
	for i in 4: await process_frame
	var state: Dictionary = bridge.call("Snapshot")
	var buttons: Dictionary = ui.get("_move_buttons")
	if state.city_id != "mittelfeld" or state.traveling or buttons.size() != 6 or state.routes.size() != buttons.size():
		return _fail("Unexpected direct routes at Mittelfeld")
	var scroll: ScrollContainer = ui.get("_routes").get_parent()
	# Control rects use the logical viewport; the headless window itself can be 64x64.
	var bounds := root.get_visible_rect()
	if bounds.size != Vector2(1280, 720) or not bounds.encloses(ui.get_global_rect()) or not bounds.encloses(scroll.get_global_rect()):
		return _fail("Route selector outside window: " + str(scroll.get_global_rect()))
	for road: Dictionary in state.routes:
		if not buttons.has(road.id):
			return _fail("Missing route button: " + road.id)
		var button: Button = buttons[road.id]
		scroll.ensure_control_visible(button)
		await process_frame
		var surface := "길 없음" if road.tier == "none" else "흙길"
		if not button.is_visible_in_tree() or not scroll.get_global_rect().encloses(button.get_global_rect()) or not button.text.contains(surface):
			return _fail("Clipped route or wrong tier: " + button.text + str(button.get_global_rect()))
	var choice: Button = buttons.ostheim
	scroll.ensure_control_visible(choice)
	await process_frame
	await _click(choice)
	state = bridge.call("Snapshot")
	if state.destination != "ostheim" or state.journey_legs.size() != 1 or state.journey_legs[0].tier != "none":
		return _fail("Direct click failed: " + str(state.journey_legs))
	print("PASS EXP2 market: all 6 adjacent routes reachable; real click takes direct unbuilt Mittelfeld-Ostheim")
	quit()
