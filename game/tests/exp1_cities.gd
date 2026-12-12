extends SceneTree

const OUT := "../artifacts/exp1-cities-20261211/"
const IDS := ["tiel", "kornfeld", "eisenburg", "salzbrueck", "weidenfeld", "holzhafen", "schneefeld", "sandburg", "lamarche", "montroche", "beaumarche", "tamast"]

func _initialize() -> void:
	call_deferred("_play")

func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	bridge.call("SetSpeed", 0)
	var market: Dictionary = ui.get("_good_buttons")
	if not market.has("barley") or not market.barley.is_visible_in_tree():
		return _fail("Kornfeld market must show barley")
	market.barley.pressed.emit()
	var scroll: ScrollContainer = ui.get("_grid").get_parent()
	scroll.ensure_control_visible(market.barley)
	await process_frame
	var viewport_rect := Rect2(Vector2.ZERO, Vector2(1280, 720))
	if not viewport_rect.encloses(ui.get("_market_layout").get_global_rect()):
		return _fail("Market controls exceed the viewport with the expanded set of roads")
	if not scroll.get_global_rect().encloses(market.barley.get_global_rect()):
		return _fail("The captured market must show the new barley row")
	if not await _shot("market.png"): return
	var map: Control = ui.get("_map")
	map.show()
	for i in 4: await process_frame
	var cities: Dictionary = map.get("_cities")
	var km: Array = map.get("_spans")
	if cities.size() != IDS.size() or km.size() != 20 or not IDS.all(func(id): return cities.has(id)):
		return _fail("Expected all 12 city buttons and 20 distance labels")
	var placed: Array[Control] = []
	placed.assign(cities.values())
	placed.append_array(km)
	var screen := Rect2(Vector2.ZERO, Vector2(1280, 720))
	for i in placed.size():
		var name_a: String = placed[i].text
		var a: Rect2 = placed[i].get_global_rect()
		if not placed[i].is_visible_in_tree() or not screen.encloses(a):
			return _fail("Map label does not fit: " + name_a)
		for j in i:
			if a.intersects(placed[j].get_global_rect()):
				return _fail("Map labels overlap: %s / %s" % [name_a, placed[j].text])
	if not await _shot("map.png"): return
	map.hide()
	bridge.call("DebugHorses", 17)
	bridge.call("DebugCash", 10500.0)
	bridge.call("Purchase", "horse", "normal")
	ui.call("_dismiss_auto_notice")
	ui.call("_open_auto_route", false)
	var panel: Control = ui.get("_auto_panel")
	var options: OptionButton = panel.get("_city")
	if not panel.visible or options.item_count != IDS.size():
		return _fail("Route editor must offer all 12 cities")
	var remaining := IDS.duplicate()
	for i in options.item_count:
		if not remaining.has(options.get_item_metadata(i)):
			return _fail("Unexpected route city")
		remaining.erase(options.get_item_metadata(i))
		options.select(i)
		panel.call("_add_city")
	if panel.get("_stops").item_count != IDS.size():
		return _fail("Every option must be usable as a stop")
	if not await _shot("route.png"): return
	print("PASS UI exp1: 12 map labels and 20 km markers do not overlap; every city is selectable; barley shown")
	quit()

func _shot(name: String) -> bool:
	await process_frame
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path("res://").path_join(OUT + name)
	var image := root.get_texture().get_image()
	if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
		_fail("Could not save 1280×720 image: " + name)
		return false
	return true

func _fail(message: String) -> void:
	push_error(message)
	quit(1)
