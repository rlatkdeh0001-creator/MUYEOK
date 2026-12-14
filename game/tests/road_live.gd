extends "res://tests/road_privacy.gd"
## Put the rival immediately before the endpoint, then leave the player in town.
## No frame or day tick may refresh the ledger between arrival and the assertion.
func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	if bridge.get("UseSave") != false: return _fail("Save guard")
	root.add_child(ui)
	bridge.call("SetSpeed", 1)
	if not bridge.call("DebugRoadTier", "kornfeld", "mittelfeld", -1): return _fail("Expected unbuilt test route")
	var ledger: Label = ui.get("_ledger")
	var rev: int = bridge.call("Snapshot").road_revision
	for i in range(1, 31):
		bridge.call("TravelTo", "mittelfeld", true)
		bridge.call("DebugRivalAhead", 0.01)
		bridge.call("TravelTo", "kornfeld", false)
		var before: Dictionary = bridge.call("Snapshot")
		if before.traveling or before.day != 0 or before.road_revision != rev or before.log != ledger.text:
			return _fail("Bad sub-day opening fixture before crossing " + str(i))
		bridge.call("_process", 1.2)
		var after: Dictionary = bridge.call("Snapshot")
		var title := "[1일차] 개통: 미텔펠트–코른펠트 · 흙길"
		if after.day != 0 or after.traveling or after.road_revision != rev + int(i == 30) or String(after.log).count(title) != int(i == 30):
			return _fail("Wrong crossing " + str(i) + ": " + str(after.log))
		if after.log != ledger.text or ui.get("_state").road_revision != after.road_revision:
			return _fail("Stale live ledger or routes after rival arrival %d: snapshot=%s, ledger=%s" % [i, after.log, ledger.text])
		if not after.report.is_empty() or ui.get("_report").visible: return _fail("Unexpected absence report")
	print("PASS R3 rival opening updates the live market and ledger on arrival before the first day tick")
	quit()
