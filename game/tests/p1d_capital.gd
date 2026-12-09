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
	# Inn rumours (user decision 2026-12-04): pay for a drink, hear what is going on.
	bridge.call("HearRumors")
	var s: Dictionary = bridge.call("Snapshot")
	if not String(s.log).contains("여관: 술 한 잔"):
		push_error("Inn rumours must be heard in Tiel")
		quit(1)
		return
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
	var orders: Dictionary = ui.get("_order_buttons")
	if orders["true:1"].visible or not orders["false:1"].visible:
		push_error("Tiel does not sell beer: buy buttons must be hidden, sell buttons shown")
		quit(1)
		return
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p1d-population-20261204/tiel.png")
	root.get_texture().get_image().save_png(output)
	print("PASS UI P1d | Tiel goods %d | beer: buy buttons hidden, sell shown | %s" % [s.goods.filter(func(x): return x.listed).size(), s.city_tag])
	quit()
