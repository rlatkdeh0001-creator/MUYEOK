extends SceneTree

# Screenshot of the route map with Tamast (P1b).
func _initialize() -> void:
	call_deferred("_play")


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	ui.get_node("EconomyBridge").set("UseSave", false)
	root.add_child(ui)
	ui.get("_map").show()
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var output := ProjectSettings.globalize_path("res://").path_join("../artifacts/p1b-travel-20261204/map.png")
	root.get_texture().get_image().save_png(output)
	print("PASS UI map screenshot")
	quit()
