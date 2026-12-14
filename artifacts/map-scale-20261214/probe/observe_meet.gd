extends "res://tests/p2c_map3d.gd"

func _fail(message: String) -> void:
	var bridge := root.find_child("EconomyBridge", true, false)
	if bridge:
		var s: Dictionary = bridge.call("Snapshot")
		print("OBS before failure day=", s.day, " place=", s.place, " speed=", s.speed, " encounter=", not s.encounter.is_empty(), " meet=", not s.meet.is_empty(), " remaining days=", s.travel_days_left)
	super._fail(message)
