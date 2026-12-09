extends SceneTree

# P1d screenshot: Tiel (100,000) with many requested goods; buying a consumer-only good is refused.
func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	ui.get_node("EconomyBridge").set("UseSave", false)
	root.add_child(ui)
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.call("TravelTo", "tiel", true)
	bridge.call("DebugOffline", 0.25)
	bridge.call("DismissReport")
	var s: Dictionary = bridge.call("Snapshot")
	if s.city_id != "tiel" or s.traveling:
		push_error("Expected to be in Tiel")
		quit(1)
		return
	var q: Dictionary = bridge.call("Preview", "beer", true, 1)
	if q.allowed:
		push_error("Tiel does not brew beer: buying must be refused")
		quit(1)
		return
	ui.call("_select", "beer")
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p1d-population-20261204/tiel.png")
	root.get_texture().get_image().save_png(output)
	print("PASS UI P1d | Tiel goods %d | beer buy refused: %s" % [s.goods.filter(func(x): return x.listed).size(), q.reason])
	quit()
