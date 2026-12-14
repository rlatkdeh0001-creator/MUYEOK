extends "res://tests/road_privacy.gd"
## Headless by default. -- --capture writes rendered QA frames to a fresh evidence folder.
const PAIR := "미텔펠트–오스트하임"
const ORDER := ["none", "dirt", "gravel", "paved", "imperial"]
var _names := {}


func _snap(name: String) -> void:
	if not OS.get_cmdline_user_args().has("--capture"): return
	await RenderingServer.frame_post_draw
	var file := ProjectSettings.globalize_path("res://../artifacts/road-tiers-20261215/r3/" + name + ".png")
	if FileAccess.file_exists(file) or root.get_texture().get_image().save_png(file) != OK:
		return _fail("Cannot write new capture: " + file)


func _lines(text: String) -> Array[String]:
	var rows: Array[String] = []
	for row in text.split("\n"):
		if row.contains(" 개통: ") or row.contains(" 승급: "): rows.append(row)
	return rows


func _expected(a: Array, b: Array) -> Array[String]:
	var titles: Array[String] = []
	for i in a.size():
		var pair := str(_names[a[i].a]) + "–" + str(_names[a[i].b])
		for idx in range(ORDER.find(a[i].tier) + 1, ORDER.find(b[i].tier) + 1):
			titles.append(("개통: " if idx == 1 else "승급: ") + pair + " · " + NAMES[ORDER[idx]])
	titles.sort()
	return titles


func _matches(rows: Array[String], expected: Array[String], end_day: int) -> bool:
	var titles: Array[String] = []
	var previous := 0
	for row in rows:
		if not row.begins_with("[") or not row.contains("일차] "): return false
		var day := int(row.trim_prefix("[").get_slice("일차] ", 0)) - 1
		if day < previous or day > end_day or not row.begins_with("[%d일차] " % (day + 1)): return false
		if row.contains(" 승급: ") and (day == 0 or day % 30 != 0): return false
		previous = day
		titles.append(row.get_slice("일차] ", 1))
	titles.sort()
	return titles == expected


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	if bridge.get("UseSave") != false: return _fail("Save guard")
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	bridge.call("DebugCash", 1000000.0)
	for city in bridge.call("MapData").cities: _names[city.id] = city.name
	var start: Dictionary = bridge.call("Snapshot")
	bridge.call("DebugOffline", 720.0)
	for i in 6: await process_frame
	var s: Dictionary = bridge.call("Snapshot")
	var expected := _expected(start.roads, s.roads)
	var changes := _lines(s.report)
	print("60-year UI run: actual tier steps=", expected.size(), " report=", changes.size(), " log=", _lines(s.log).size())
	if s.day != 21600 or expected.size() <= 4 or not _matches(changes, expected, s.day) or _lines(s.log) != changes:
		return _fail("Expected every offline change exactly once in both views")
	var report: PanelContainer = ui.get("_report")
	var label: Label = ui.get("_report_text")
	var scroll := label.get_parent() as ScrollContainer
	if scroll == null or not report.visible or not root.get_visible_rect().encloses(report.get_global_rect()) or label.text != s.report:
		return _fail("Report clipped or missing")
	if not _public_view(ui, bridge): return _fail("Private fields exposed")
	await _snap("report")
	scroll.scroll_vertical = int(scroll.get_v_scroll_bar().max_value)
	await process_frame
	if scroll.scroll_vertical <= 0 or label.get_global_rect().end.y > scroll.get_global_rect().end.y + 1:
		return _fail("Last line of report inaccessible")
	await _click(report.find_children("*", "Button", true, false)[0])
	for i in 4: await process_frame
	var ledger: Label = ui.get("_ledger")
	var book := ledger.get_parent() as ScrollContainer
	if report.visible or ledger.text != s.log or book == null or book.scroll_vertical <= 0 or not root.get_visible_rect().encloses(book.get_global_rect()):
		return _fail("Dismiss or log scroll failed")
	if ledger.get_global_rect().end.y > book.get_global_rect().end.y + 1:
		return _fail("Last ledger row is below the visible region")
	await _snap("log")
	bridge.call("DebugOffline", 0.0)
	s = bridge.call("Snapshot")
	if not _lines(s.report).is_empty() or _lines(s.log) != changes: return _fail("Repeated old changes")
	print("PASS R3 60 years: exact pair/tier rows, scroll to last, dismiss, no repeat or gauge")
	# Exercise the live clock separately: no offline report or extra overlay on promotion.
	bridge.call("NewGame")
	bridge.call("DebugCash", 1000000.0)
	bridge.call("SetSpeed", 1)
	start = bridge.call("Snapshot")
	bridge.call("_process", 1800.0 * 120.0)
	bridge.call("SetSpeed", 0)
	for frame in 4: await process_frame
	s = bridge.call("Snapshot")
	expected = _expected(start.roads, s.roads)
	if s.day != 1800 or expected.is_empty() or not _matches(_lines(s.log), expected, s.day) or report.visible or not s.report.is_empty():
		return _fail("Live change missing, duplicated, or created an absence report")
	for node in ui.get_children():
		if node is PanelContainer and node.visible and node.get_anchors_preset() == Control.PRESET_CENTER:
			return _fail("Unexpected popup: " + str(node))
	print("PASS R3 live: ", expected.size(), " changes, one line each, no popup or offline report")
	bridge.call("NewGame")
	bridge.call("SetSpeed", 0)
	bridge.call("DebugCash", 1000000.0)
	bridge.call("TravelTo", "mittelfeld", true)
	bridge.call("DebugOffline", 2.0)
	bridge.call("DismissReport")
	var hint_day := -1
	for i in range(1, 31):
		var dest := "ostheim" if i % 2 else "mittelfeld"
		bridge.call("TravelTo", dest, true)
		bridge.call("DebugOffline", 3.0)
		s = bridge.call("Snapshot")
		if s.traveling or s.city_id != dest: return _fail("Crossing not completed " + str(i))
		var opened := "개통: " + PAIR + " · 흙길"
		if String(s.log).count(opened) != int(i == 30) or String(s.report).count(opened) != int(i == 30):
			return _fail("Missing, early or repeated opening " + str(i))
		if i == 30:
			var opening_day := -1
			for row in _lines(s.report):
				if row.contains(opened): opening_day = int(row.trim_prefix("[").get_slice("일차]", 0)) - 1
			if hint_day < 0 or hint_day >= opening_day or opening_day > s.day: return _fail("Opening did not follow hint")
			print("PASS R3 opening: rumor before change, days ", hint_day, " < ", opening_day, "; ", _lines(s.report))
			for frame in 4: await process_frame
			await _snap("opening")
		bridge.call("DismissReport")
		if i != 22: continue
		bridge.call("DebugCalm")
		var facilities: Container = ui.get("_facilities")
		for n in 12:
			for frame in 2: await process_frame
			var buttons := facilities.find_children("*", "Button", true, false).filter(func(b): return b.text.begins_with("여관에서"))
			if buttons.size() != 1: return _fail("Inn button unavailable")
			await _click(buttons[0])
			s = bridge.call("Snapshot")
			var last := String(s.log).split("\n")[-1]
			if not last.contains(PAIR): continue
			if not last.contains("여관") or not last.contains("흙길") or _private(last) or not _public_view(ui, bridge):
				return _fail("Invalid inn clue: " + last)
			if last != "[%d일차] 여관: %s에 흙길이 난대요." % [s.day + 1, PAIR]:
				return _fail("Wrong date or private values in the road hint: " + last)
			hint_day = s.day
			print("PASS R3 mouse inn: ", last)
			for frame in 3: await process_frame
			var font := ledger.get_theme_font("font")
			for sample: String in [last, "[21601일차] 여관: 아이젠부르크–프로스트하임에 제국길이 난대요.",
					"[21601일차] 승급: 아이젠부르크–프로스트하임 · 포장도로"]:
				var width := font.get_string_size(sample, HORIZONTAL_ALIGNMENT_LEFT, -1, ledger.get_theme_font_size("font_size")).x
				if width > ledger.size.x:
					return _fail("Road entry wraps: %s (%s > %s)" % [sample, width, ledger.size.x])
			print("PASS R3 one-line ledger: actual hint and long names, available width=", ledger.size.x)
			await _snap("rumor")
			break
		if hint_day < 0: return _fail("No local opening hint after crossing 22")
	quit()
