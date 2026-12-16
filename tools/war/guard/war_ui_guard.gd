extends SceneTree
## Disposable QA tree only: --script res://war_ui_guard.gd --resolution 1280x720 -- --out D:/.../new-dir

const SIZE := Vector2i(1280, 720)
const SHOTS := ["rally.png", "tension-city.png", "tension-inn.png"]
const STAGES := ["막 시작됐대요", "한창이래요", "끝나간대요"]
var _out: String
var _ui: Control
var _bridge: Node
var _facilities: HBoxContainer
var _ledger: Label
var _tag: Label


func _initialize() -> void:
	_run.call_deferred()


func _fail(message: String) -> void:
	push_error("FAIL W2 UI: " + message)
	quit(1)


func _settle() -> void:
	for frame in 3:
		await process_frame


func _shown(item: Control) -> bool:
	return item != null and item.is_visible_in_tree() and item.size.x > 0 and item.size.y > 0 \
		and root.get_visible_rect().encloses(item.get_global_rect())


func _fits(label: Label, text: String) -> bool:
	var font := label.get_theme_font("font")
	var width := font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, label.get_theme_font_size("font_size")).x
	var padding := label.get_theme_stylebox("normal").get_minimum_size().x
	return _shown(label) and label.get_line_count() == 1 and width <= label.size.x - padding


func _city(tension: bool) -> bool:
	var heading: Label = _ui.get("_heading")
	if not _shown(heading) or heading.text != "코른펠트" or not _shown(_tag): return false
	if not tension: return not _tag.text.contains("전운")
	var gap := _tag.global_position.x - heading.get_global_rect().end.x
	return gap >= 0 and gap <= 12 and _tag.text.begins_with("[전운]") and _tag.text.count("전운") == 1 \
		and _fits(_tag, "[전운]") and _tag.tooltip_text == _tag.text


func _clean() -> bool:
	var state: Dictionary = _ui.get("_state")
	return _facilities.get_node_or_null("InnRumor") == null and state.get("inn_rumor", "") == "" \
		and _ledger.text == state.log and not _ledger.text.contains("전운") and not _ledger.text.contains("병사를 모")


func _drink() -> bool:
	# Changed rebuilds the facilities row. Find the current button and hit its actual screen position.
	var buttons := _facilities.find_children("*", "Button", true, false).filter(func(b): return b.text.begins_with("여관에서"))
	if buttons.size() != 1: return false
	var button: Button = buttons[0]
	if not _shown(button) or button.disabled: return false
	var before: Dictionary = _ui.get("_state")
	var pos := button.get_global_rect().get_center()
	var motion := InputEventMouseMotion.new()
	motion.position = pos
	motion.global_position = pos
	root.push_input(motion, true)
	await process_frame
	if root.gui_get_hovered_control() != button: return false
	for down in [true, false]:
		var event := InputEventMouseButton.new()
		event.button_index = MOUSE_BUTTON_LEFT
		event.position = pos
		event.global_position = pos
		event.pressed = down
		root.push_input(event, true)
		await process_frame
	await _settle()
	var after: Dictionary = _ui.get("_state")
	return float(before.rumor_fee) > 0 and is_equal_approx(before.cash - after.cash, float(before.rumor_fee))


func _hear(kind: String, stage: int) -> bool:
	var drinks: int = _bridge.call("WarUiDrinks", kind, stage)
	if drinks <= 0 or not _clean(): return false
	for i in drinks:
		var previous := _ledger.text
		if not await _drink(): return false
		if i + 1 < drinks:
			if not _clean(): return false
			continue
		var line := _facilities.get_node_or_null("InnRumor") as Label
		var state: Dictionary = _ui.get("_state")
		if not _shown(line) or not _fits(line, line.text) or line.text != state.get("inn_rumor", ""): return false
		if _ledger.text != previous or state.log != previous or not _ledger.is_visible_in_tree(): return false
		if kind == "rally":
			if line.text != "티엘 제국에서 식량이 넉넉해져 병사를 모은대요.": return false
		elif line.text not in ["티엘 제국과 아퀴타니아 사이에 전운이 %s." % STAGES[stage],
				"아퀴타니아와 티엘 제국 사이에 전운이 %s." % STAGES[stage]]:
			return false
		print("PASS W2 paid inn / one line / unchanged log: ", line.text)
	return true


func _capture(name: String) -> bool:
	await RenderingServer.frame_post_draw
	if not root.visible or root.mode == Window.MODE_MINIMIZED or not DisplayServer.window_can_draw(): return false
	if not _shown(_facilities) or not _shown(_ui.get("_log_scroll")): return false
	var image := root.get_texture().get_image()
	var path := _out.path_join(name)
	if image.get_size() != SIZE or FileAccess.file_exists(path) or image.save_png(path) != OK: return false
	var saved := Image.load_from_file(path)
	if saved == null or saved.get_size() != SIZE: return false
	print("W2 PNG ", path)
	return true


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or args[0] != "--out" or not args[1].is_absolute_path() or args[1].contains("://"):
		return _fail("expected -- --out <absolute output directory>")
	_out = args[1].simplify_path()
	if DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(_out) != OK:
		return _fail("requires rendered window and writable output directory")
	for name: String in SHOTS:
		if FileAccess.file_exists(_out.path_join(name)): return _fail("existing capture: " + name)
	_ui = load("res://main.tscn").instantiate()
	_bridge = _ui.get_node("EconomyBridge")
	_bridge.set("UseSave", false)
	if _bridge.get("UseSave") != false or not _bridge.has_method("WarUiIsolated") or not _bridge.call("WarUiIsolated"):
		return _fail("missing isolated QA bridge before _Ready")
	root.add_child(_ui)
	_bridge.call("SetSpeed", 0)
	await _settle()
	_facilities = _ui.get("_facilities")
	_ledger = _ui.get("_ledger")
	_tag = _ui.get("_tag")
	if not _city(false) or not _clean() or not await _drink(): return _fail("default inn input")
	if not _clean() or not _ledger.text.contains("여관"): return _fail("default inn log changed")
	if not _bridge.call("WarUiRally"): return _fail("live balance / rally threshold")
	await _settle()
	if not _city(false) or not await _hear("rally", 0): return _fail("paid rally rumor")
	if not await _capture(SHOTS[0]): return _fail(SHOTS[0])
	if not await _drink() or not _clean(): return _fail("old line survived next drink")
	if not _bridge.call("WarUiStartTension"): return _fail("full neighbors did not enter tension")
	await _settle()
	if not _city(true) or not _clean() or not await _capture(SHOTS[1]): return _fail(SHOTS[1])
	for stage in STAGES.size():
		if not _city(true) or not await _hear("tension", stage): return _fail("tension stage " + str(stage))
		if stage == 0:
			# The date alone changed: the same pair is still in the first stage.
			if not _bridge.call("WarUiAdvanceTension", true): return _fail("advance one day")
			await _settle()
			if not _city(true) or not _clean() or not await _hear("tension", stage): return _fail("daily expiry / second drink")
		if stage == 1 and not await _capture(SHOTS[2]): return _fail(SHOTS[2])
		if not _bridge.call("WarUiAdvanceTension", false): return _fail("cannot advance from stage " + str(stage))
		await _settle()
		if not _clean(): return _fail("old line survived date/phase change")
	if _bridge.call("WarPhaseBetween", "tiel_empire", "aquitania") != "War" or not _city(false):
		return _fail("marker survived end of tension")
	if not _bridge.call("WarUiIsolated"): return _fail("save isolation lost")
	print("PASS W2 UI: default inn, rally, city marker, three tension stages, expiry, 3 PNGs at 1280x720")
	quit(0)
