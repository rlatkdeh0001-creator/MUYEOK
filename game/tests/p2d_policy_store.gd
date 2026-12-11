extends SceneTree

# P2d-1 UI check (user decisions 2026-12-10): the 상행 원칙 window, the general store, the potion choice in an encounter
# and the question before selling food at a loss.
#   "$GODOT" --path game --script res://tests/p2d_policy_store.gd --resolution 1280x720 --max-fps 60
const OUT := "../artifacts/p2d-auto-trade-20261210/"


func _initialize() -> void:
	call_deferred("_play")


func _fail(message: String) -> void:
	push_error(message)
	print("FAIL UI p2d: ", message)
	quit(1)


func _shot(file: String) -> bool:
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path("res://").path_join(OUT + file)
	var image := root.get_texture().get_image()
	if image.get_size() != Vector2i(1280, 720) or image.save_png(path) != OK:
		_fail("Could not save %s (%s)" % [file, image.get_size()])
		return false
	return true


func _row(state: Dictionary, id: String) -> Dictionary:
	for row: Dictionary in state.policy:
		if row.id == id:
			return row
	return {}


func _potion(state: Dictionary, id: String) -> Dictionary:
	for potion: Dictionary in state.potions:
		if potion.id == id:
			return potion
	return {}


func _held(state: Dictionary, good: String) -> int:
	for item: Dictionary in state.goods:
		if item.id == good:
			return item.quantity
	return 0


func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge: Node = ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	await process_frame
	# The game's national events are random; with none on, the ordinary food rule applies (no event exception).
	bridge.call("DebugCalm")
	var s: Dictionary = bridge.call("Snapshot")

	# 1) 상행 원칙: start values, the window, the arrows (wrapping at the ends is a draft).
	if _row(s, "loss").value != "avoid" or _row(s, "monster").value != "always_flee" or _row(s, "rival").value != "ignore":
		return _fail("Start values should be 손실 회피 · 무조건 회피 · 무시: %s" % s.policy_text)
	var policy_button: Button = ui.get("_policy_button")
	policy_button.pressed.emit()
	var policy: PanelContainer = ui.get("_policy")
	var rows: Dictionary = ui.get("_policy_rows")
	if not policy.visible or rows.size() != 3:
		return _fail("The 상행 원칙 button should open a window with 3 rows (visible %s, rows %d)" % [policy.visible, rows.size()])
	rows.monster.next.pressed.emit()
	rows.loss.prev.pressed.emit()
	rows.rival.next.pressed.emit()
	s = bridge.call("Snapshot")
	if _row(s, "monster").value != "fight_if_likely" or _row(s, "loss").value != "allow" or _row(s, "rival").value != "share_ok":
		return _fail("Arrows should give 가능하다면 공격 · 손실 허용 · 정보 공유는 허락: %s" % s.policy_text)
	if rows.monster.value.text != "가능하다면 공격" or rows.loss.value.text != "손실 허용" or rows.rival.value.text != "정보 공유는 허락":
		return _fail("The window should show the new values: %s / %s / %s" % [rows.loss.value.text, rows.monster.value.text, rows.rival.value.text])
	if not await _shot("policy.png"):
		return
	policy_button.pressed.emit()
	if policy.visible:
		return _fail("Pressing 상행 원칙 again should close the window")

	# 2) General store: buy a medium potion — money only, no cargo space; the top line counts it.
	var cash0: float = s.cash
	var cargo0: int = s.cargo
	var store_button: Button = ui.get("_store_button")
	if not store_button.visible:
		return _fail("The general store should be open in a city")
	store_button.pressed.emit()
	var store: PanelContainer = ui.get("_store")
	var shelf: Dictionary = ui.get("_store_rows")
	if not store.visible or shelf.size() != 3:
		return _fail("The store window should list 3 potions (visible %s, rows %d)" % [store.visible, shelf.size()])
	shelf.medium.buy.pressed.emit()
	s = bridge.call("Snapshot")
	var medium := _potion(s, "medium")
	if medium.owned != 1 or absf(float(s.cash) - (cash0 - float(medium.price))) > 0.001 or s.cargo != cargo0:
		return _fail("A medium potion: owned 1, cash −%s, cargo unchanged (cash %.2f → %.2f, cargo %d → %d)" % [medium.price, cash0, s.cash, cargo0, s.cargo])
	if shelf.medium.owned.text != "가진 수 1" or not String(s.potions_text).contains("중1") or not String(ui.get("_summary").text).contains("포션 소0·중1·대0"):
		return _fail("The store and the top line should count 1 medium potion: %s / %s" % [shelf.medium.owned.text, s.potions_text])
	if not await _shot("store.png"):
		return
	store_button.pressed.emit()

	# Grain from Kornfeld for the food-loss question later (bought with no national event on).
	bridge.call("DebugCalm")
	ui.call("_select", "grain")
	var orders: Dictionary = ui.get("_order_buttons")
	orders["true:10"].pressed.emit()
	s = bridge.call("Snapshot")
	if _held(s, "grain") != 10:
		return _fail("Buying 10 grain failed (%d)" % _held(s, "grain"))

	# 3) On the road a medium monster: the potion choice shows the potion and how many are left; using it costs nothing else.
	bridge.call("TravelTo", "tiel", true)
	bridge.call("DebugEncounter", "medium")
	s = bridge.call("Snapshot")
	var potion_button: Button = ui.get("_potion")
	if s.encounter.is_empty() or not ui.get("_encounter").visible or not potion_button.visible:
		return _fail("The encounter window should offer the potion (encounter %s, button %s)" % [not s.encounter.is_empty(), potion_button.visible])
	if not potion_button.text.begins_with("포션 쓰고 피하기 (중형용 · 남은 1개)"):
		return _fail("Potion button text: %s" % potion_button.text)
	if not await _shot("encounter_potion.png"):
		return
	var potion_text := potion_button.text
	var top_line := String(ui.get("_map").get("_summary").text)
	if not top_line.contains("포션 소0·중1·대0"):
		return _fail("The map's top line should count the medium potion too: %s" % top_line)
	var cargo_before: int = s.cargo
	potion_button.pressed.emit()
	s = bridge.call("Snapshot")
	if not s.encounter.is_empty() or _potion(s, "medium").owned != 0 or s.cargo != cargo_before or s.stall_days != 0:
		return _fail("The potion should end the encounter with no goods or day lost (cargo %d → %d, stall %d)" % [cargo_before, s.cargo, s.stall_days])
	if not String(s.log).contains("중형 마물 퇴치 포션을 써서"):
		return _fail("The log should say the potion was used: %s" % s.log)

	# 4) In Tiel grain from Kornfeld sells below its cost once other merchants flood the market: the market asks first.
	bridge.call("DebugOffline", 0.25)
	bridge.call("DismissReport")
	bridge.call("DebugCalm")
	s = bridge.call("Snapshot")
	var grain: int = _held(s, "grain")
	if s.city_id != "tiel" or s.traveling or grain <= 0:
		return _fail("Should be in Tiel with grain left (city %s, grain %d)" % [s.city_id, grain])
	bridge.call("DebugGlut", "grain", 2000000)
	ui.call("_select", "grain")
	var sell_max: Button = orders["false:0"]
	if sell_max.disabled or not sell_max.text.begins_with("손해 판매"):
		return _fail("Selling grain below its cost should be offered as a sale at a loss: %s" % sell_max.text)
	sell_max.pressed.emit()
	var loss: PanelContainer = ui.get("_loss")
	var question: String = ui.get("_loss_text").text
	if not loss.visible or not question.contains("산 값보다 싸게") or not question.contains("손해"):
		return _fail("The question \"손해를 보고 팔까요?\" should open: %s" % question)
	if not await _shot("food_loss_confirm.png"):
		return
	ui.get("_loss_no").pressed.emit()
	s = bridge.call("Snapshot")
	if loss.visible or _held(s, "grain") != grain:
		return _fail("아니오 should sell nothing (grain %d → %d)" % [grain, _held(s, "grain")])
	sell_max.pressed.emit()
	ui.get("_loss_yes").pressed.emit()
	s = bridge.call("Snapshot")
	if loss.visible or _held(s, "grain") != 0 or not String(s.log).contains("손해를 보고 판매"):
		return _fail("예 should sell the grain at a loss (left %d): %s" % [_held(s, "grain"), s.log])
	var sold_line := ""
	for line in String(s.log).split("\n"):
		if line.contains("손해를 보고 판매"):
			sold_line = line
	print("PASS UI p2d policy/store | 상행 원칙 arrows → %s | medium potion bought (map line \"%s\") | encounter → \"%s\" used, no goods or day lost | Tiel glut: \"손해를 보고 팔까요?\" 아니오 kept %d grain, 예 → %s" % [
		s.policy_text, top_line, potion_text, grain, sold_line])
	quit()
