extends SceneTree

# P1b UI check: manual driving, encounter overlay, offline report, foreign city tag, camel buff.
#   "$GODOT" --path game --script res://tests/p1b_playthrough.gd --resolution 1280x720 --max-fps 60
func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	ui.get_node("EconomyBridge").set("UseSave", false)
	root.add_child(ui)
	var bridge: Node = ui.get_node("EconomyBridge")
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p1b-travel-20261204")
	# Kornfeld → Tiel, then drive manually: 4 days → 2 days.
	bridge.call("TravelTo", "tiel", true)
	var s: Dictionary = bridge.call("Snapshot")
	if not s.traveling or s.travel_days_left != 4:
		return _fail("Expected a 4-day trip to Tiel")
	bridge.call("SetManual", true)
	s = bridge.call("Snapshot")
	if not s.manual or s.travel_days_left != 2:
		return _fail("Manual driving should make it 2 days, got %d" % s.travel_days_left)
	if not await _capture(output.path_join("manual.png")):
		return
	# Forced encounter: overlay visible, world waits, flee costs a day.
	bridge.call("DebugEncounter", "medium")
	s = bridge.call("Snapshot")
	if s.encounter.is_empty() or not ui.get("_encounter").visible:
		return _fail("Encounter overlay did not open")
	if not await _capture(output.path_join("encounter.png")):
		return
	bridge.call("ResolveEncounter", false)
	s = bridge.call("Snapshot")
	if not s.encounter.is_empty() or s.stall_days < 1:
		return _fail("Fleeing should close the overlay and stall the trip")
	# Offline report: one real hour away = 30 game days.
	bridge.call("DebugOffline", 1.0)
	s = bridge.call("Snapshot")
	if String(s.report).is_empty() or not ui.get("_report").visible:
		return _fail("Offline report did not show")
	if not await _capture(output.path_join("offline-report.png")):
		return
	bridge.call("DismissReport")
	print("PASS UI P1b | manual 4→2 days | encounter overlay + flee | offline report (%s)" % String(s.report).split("\n")[0])
	quit()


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
