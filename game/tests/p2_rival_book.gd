extends SceneTree

# P2b: the rival's books (user decision 2026-12-10: a rival trades like a person and what it does leaves a record).
# Two months pass offline, then the "라이벌 장부" window opens and lists the rival's trades.
func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	ui.get_node("EconomyBridge").set("UseSave", false)
	root.add_child(ui)
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.call("DebugOffline", 2.0)
	bridge.call("DismissReport")
	var button: Button = ui.get("_rival_book_button")
	if not button.visible:
		push_error("The rival's books button must show while there is a rival")
		quit(1)
		return
	button.emit_signal("pressed")
	var panel: PanelContainer = ui.get("_rival_book")
	var text: String = ui.get("_rival_book_text").text
	if not panel.visible or not text.contains("최근 기록") or not text.contains("매입") or not text.contains("출발"):
		push_error("The rival's books must list its buying and departures: " + text.left(300))
		quit(1)
		return
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p2b-rival-books-20261210/rival_book.png")
	root.get_texture().get_image().save_png(output)
	print("PASS UI P2b | rival books open | %d lines | %s" % [text.split("\n").size(), text.split("\n")[0]])
	quit()
