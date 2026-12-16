extends Control

const INK := Color("e9efec")
const MUTED := Color("a8bcb8")
const ACCENT := Color("afd7a5")
const BUY := true
const SELL := false
const MapView = preload("res://map3d/map_view.gd")
const AutoRoutePanel = preload("res://auto_route_panel.gd")
const ROAD_NAMES := {"none": "길 없음", "dirt": "흙길", "gravel": "자갈길", "paved": "포장도로", "imperial": "제국길"}

@onready var bridge: Node = $EconomyBridge
var selected := "grain"
var _state: Dictionary
var _heading: Label
var _summary: Label
var _party: Label
var _rivals: Label
var _facilities: HBoxContainer
var _auto_panel: AutoRoutePanel
var _auto_button: Button
var _auto_book_button: Button
var _auto_notice: PanelContainer
var _stable: PanelContainer
var _stable_rows: VBoxContainer
var _stable_result: Label
var _stable_controls: Dictionary = {}
var _detail: Label
var _reason: Label
var _ledger: Label
var _log_scroll: ScrollContainer
var _memory: VBoxContainer
var _routes: HBoxContainer
var _grid: GridContainer
var _time_buttons: Dictionary = {}
var _good_buttons: Dictionary = {}
var _order_buttons: Dictionary = {}
var _move_buttons: Dictionary = {}
var _market_cells: Dictionary = {}
var _market_layout: MarginContainer
var _map: MapView
var _was_traveling := false
var _buff: Label
var _tag: Label
var _manual: Button
var _pause_close: Button
var _encounter: PanelContainer
var _encounter_text: Label
var _fight: Button
var _flee: Button
var _report: PanelContainer
var _report_text: Label
var _report_scroll: ScrollContainer
var _rival_book: PanelContainer
var _rival_book_text: Label
var _rival_book_button: Button
var _meet: PanelContainer
var _meet_title: Label
var _meet_text: Label
var _meet_left: Label
var _meet_buttons: Array[Button] = []
var _meet_ok: Button
# P2d-1: 상행 원칙 window, general store, potion choice, food sold at a loss (user decisions 2026-12-10)
var _policy: PanelContainer
var _policy_button: Button
var _policy_rows_box: VBoxContainer
var _policy_rows: Dictionary = {}   # row id -> {"prev", "value", "next"}
var _store: PanelContainer
var _store_button: Button
var _store_rows_box: VBoxContainer
var _store_rows: Dictionary = {}    # potion id -> {"owned", "buy"}
var _potion: Button
var _loss: PanelContainer
var _loss_text: Label
var _loss_yes: Button
var _loss_no: Button
var _loss_good := ""
var _loss_units := 0


func _ready() -> void:
	_build()
	# 3D map (user decision 2026-12-10): on the road the map is the main screen, in town the market is.
	_map = MapView.new()
	_map.preview_route = func(city: String) -> String: return bridge.call("RoutePreview", city)
	_map.map_data = func() -> Dictionary: return bridge.call("MapData")
	_map.map_state = func() -> Dictionary: return bridge.call("MapState")
	if bridge.has_method("MapRelations"):
		_map.map_relations = func(realm: String) -> Dictionary: return bridge.call("MapRelations", realm)
	add_child(_map)
	move_child(_map, _market_layout.get_index() + 1) # under the overlays (encounters, meetings, reports)
	_map.travel_requested.connect(_travel_to)
	_map.road_refresh_requested.connect(_refresh)
	_map.speed_requested.connect(func(speed: int) -> void: bridge.call("SetSpeed", speed))
	_map.manual_requested.connect(func() -> void: bridge.call("SetManual", not _state.manual))
	_map.policy_requested.connect(_toggle_policy)
	_map.auto_route_requested.connect(_open_auto_route.bind(false))
	_map.visibility_changed.connect(func() -> void: _market_layout.visible = not _map.visible)
	bridge.connect("Changed", _refresh)
	_refresh()


func _input(event: InputEvent) -> void:
	if not event is InputEventKey or not event.pressed or event.echo:
		return
	if event.keycode == KEY_F9:
		bridge.call("SetSpeed", 60)
		get_viewport().set_input_as_handled()
	elif event.keycode == KEY_F8:
		bridge.call("DebugEncounter", "medium")
		get_viewport().set_input_as_handled()
	elif event.keycode == KEY_F10:
		bridge.call("DebugOffline", 1.0)
		get_viewport().set_input_as_handled()
	elif event.keycode == KEY_F7:
		bridge.call("DebugRivalAhead", 30.0)
		get_viewport().set_input_as_handled()
	elif event.keycode == KEY_M:
		if _map.visible:
			_map.close_map()
		else:
			_map.show()
		get_viewport().set_input_as_handled()
	elif event.keycode == KEY_ESCAPE and _map.visible:
		_map.close_map()
		get_viewport().set_input_as_handled()


func _unhandled_key_input(event: InputEvent) -> void:
	if not OS.is_debug_build() or not event is InputEventKey or not event.pressed or event.echo:
		return
	if event.ctrl_pressed or event.alt_pressed or event.meta_pressed or not bridge.has_method("DebugRoadTier"):
		return
	var step: int
	match event.keycode:
		KEY_PLUS, KEY_EQUAL, KEY_KP_ADD: step = 1
		KEY_MINUS, KEY_KP_SUBTRACT: step = -1
		_: return
	var hovered := get_viewport().gui_get_hovered_control()
	var from: String = _state.city_id
	var to = _move_buttons.find_key(hovered)
	if _map.visible and hovered == _map:
		var road := _map.debug_road_at_cursor()
		if road.is_empty():
			return
		from = road.a
		to = road.b
	elif to == null or _map.visible:
		return
	get_viewport().set_input_as_handled()
	var before := _state
	if bridge.call("DebugRoadTier", from, to, step) and is_same(before, _state):
		_refresh() # Also support a bridge that only invalidates MapState, without Changed.


func _map_show() -> void:
	_map.show()


func _travel_to(city: String, direct_only: bool = false) -> void:
	bridge.call("TravelTo", city, direct_only)


func _build() -> void:
	var background := ColorRect.new()
	background.color = Color("152321")
	background.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	add_child(background)
	var margin := MarginContainer.new()
	margin.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for side in ["left", "right", "top", "bottom"]:
		margin.add_theme_constant_override("margin_" + side, 28 if side in ["left", "right"] else 20)
	add_child(margin)
	_market_layout = margin
	var body := _column(margin, 6)
	var title := _row(body, 14)
	# Top-left buff badge (user decision 2026-12-04): camels say only "fast in the desert".
	_buff = _label(title, "", 16, Color("f2d27a"))
	_buff.tooltip_text = "사막에서 빠르다"
	_buff.mouse_filter = Control.MOUSE_FILTER_STOP
	_label(title, "MUYEOK  /  확장 1단계", 16, ACCENT)
	var top := _row(body, 8)
	_heading = _label(top, "", 30)
	_tag = _label(top, "", 16, Color("f2d27a"))
	_tag.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	# Big cities list many need tabs: trim the line and show the whole text on hover.
	_tag.clip_text = true
	_tag.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	_tag.custom_minimum_size.x = 200
	_tag.mouse_filter = Control.MOUSE_FILTER_STOP
	for speed in [0, 1, 3, 5]:
		var text := "일시정지" if speed == 0 else "×%d" % speed
		var button := _button(top, text, 66, 38)
		button.pressed.connect(func() -> void: bridge.call("SetSpeed", speed))
		_time_buttons[speed] = button
	# 상행 원칙 (user decision 2026-12-10, GROWTH 1.1): one default policy, opened by a button.
	_policy_button = _button(top, "상행 원칙", 92, 38)
	_policy_button.add_theme_font_size_override("font_size", 14)
	_policy_button.pressed.connect(_toggle_policy)
	_button(top, "지도 [M]", 84, 38).pressed.connect(_map_show)
	_pause_close = _button(top, "", 124, 38)
	_pause_close.add_theme_font_size_override("font_size", 13)
	_pause_close.pressed.connect(func() -> void: bridge.call("TogglePauseOnClose"))
	var fresh := _button(top, "새 게임", 64, 38)
	fresh.add_theme_font_size_override("font_size", 13)
	fresh.pressed.connect(func() -> void: bridge.call("NewGame"))
	_summary = _label(body, "", 19, MUTED)
	# The potions carried are shown here too; a long line (debt) is trimmed instead of widening the screen.
	_summary.clip_text = true
	_summary.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	_summary.mouse_filter = Control.MOUSE_FILTER_STOP
	_party = _label(body, "", 15, MUTED)
	var rival_row := _row(body, 10)
	_rivals = _label(rival_row, "", 15, Color("e39a8f"))
	# The rival's books (user decision 2026-12-10: what a rival does must leave a record).
	_rival_book_button = _button(rival_row, "라이벌 장부", 96, 26)
	_rival_book_button.add_theme_font_size_override("font_size", 12)
	_rival_book_button.pressed.connect(_toggle_rival_book)
	_auto_button = _button(rival_row, "교역 노선", 84, 26)
	_auto_button.pressed.connect(_open_auto_route.bind(false))
	_auto_book_button = _button(rival_row, "노선 장부", 84, 26)
	_auto_book_button.pressed.connect(_open_auto_route.bind(true))

	var main := _row(body, 14)
	var market := _panel(main, 740)
	market.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var board := _column(market, 8)
	_label(board, "현지 시장  ·  품목을 선택해 거래", 20, ACCENT)
	_grid = GridContainer.new()
	_grid.columns = 7
	_grid.add_theme_constant_override("h_separation", 9)
	_grid.add_theme_constant_override("v_separation", 4)
	# P1d: big cities list many goods, so the board scrolls.
	var goods_scroll := ScrollContainer.new()
	goods_scroll.custom_minimum_size.y = 200
	goods_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	goods_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	board.add_child(goods_scroll)
	goods_scroll.add_child(_grid)
	var widths := [126, 94, 51, 146, 46, 91, 98]
	var headers := ["품목", "분류", "재고", "시세", "보유", "평균 매입가", "유통기한"]
	for i in headers.size():
		_label(_grid, headers[i], 15, MUTED).custom_minimum_size.x = widths[i]

	var orders := _column(_panel(main, 446), 7)
	_label(orders, "거래 주문", 20, ACCENT)
	_detail = _label(orders, "", 16)
	for buy in [BUY, SELL]:
		var choices := _row(orders, 6)
		for qty in [1, 10, 0]:
			var button := _button(choices, "", 130, 52)
			button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			button.pressed.connect(func() -> void: _order(buy, qty))
			_order_buttons[_order_key(buy, qty)] = button
	_label(orders, "예상 총액 · 개당 평균 체결가", 14, MUTED)
	_reason = _label(orders, "", 14, MUTED)
	_reason.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_reason.custom_minimum_size.y = 54

	var travel := _row(body, 8)
	_label(travel, "교역로", 18, ACCENT)
	var route_scroll := ScrollContainer.new()
	route_scroll.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	route_scroll.vertical_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	route_scroll.custom_minimum_size.y = 52
	travel.add_child(route_scroll)
	_routes = _row(route_scroll, 6)
	_routes.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_manual = _button(travel, "", 190, 36)
	_manual.pressed.connect(func() -> void: bridge.call("SetManual", not _state.manual))
	var shop := _row(body, 8)
	_label(shop, "시설", 18, ACCENT)
	# General store (user decision 2026-12-10, MONSTERS 4): the player's own; potions against monsters.
	_store_button = _button(shop, "잡화점 (마물 퇴치 포션)", 0, 32)
	_store_button.add_theme_font_size_override("font_size", 13)
	_store_button.pressed.connect(_toggle_store)
	_facilities = _row(shop, 8)
	_facilities.custom_minimum_size.y = 32

	var bottom := _row(body, 14)
	var mem_panel := _panel(bottom, 700)
	mem_panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var memory_panel := _column(mem_panel, 4)
	_label(memory_panel, "다른 도시 시세  ·  마지막으로 본 값만 표시", 18, ACCENT)
	var scroll := ScrollContainer.new()
	scroll.custom_minimum_size.y = 78
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	memory_panel.add_child(scroll)
	_memory = _column(scroll, 4)
	_memory.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	# Leave space for both city names, a five-digit day and an inn hint on one line.
	var log_panel := _column(_panel(bottom, 496), 4)
	_label(log_panel, "거래·이동 기록", 18, ACCENT)
	_log_scroll = ScrollContainer.new()
	_log_scroll.custom_minimum_size.y = 78
	_log_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	log_panel.add_child(_log_scroll)
	_ledger = _label(_log_scroll, "", 15, MUTED)
	_ledger.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_ledger.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_build_overlays()


func _build_overlays() -> void:
	# Built first so the encounter, report and meeting windows draw above them.
	_policy = _overlay()
	var pbox := _column(_policy, 12)
	_label(pbox, "상행 원칙", 24, ACCENT)
	_label(pbox, "기본 원칙  ·  좌우 화살표로 바꿉니다", 14, MUTED)
	_policy_rows_box = _column(pbox, 10)
	var pnote := _label(pbox, "오프라인일 때 마물을 만나면 이 원칙대로 합니다. 피하게 되면 덮는 포션 중 가장 싼 것을 씁니다. 라이벌 행상은 오프라인이거나 선택창에서 고르지 않고 지나치면 이 원칙대로 합니다. 화면을 보고 있으면 마물은 지금처럼 직접 고르고, 누른 버튼이 원칙보다 먼저입니다.", 14, MUTED)
	pnote.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	pnote.custom_minimum_size.x = 600
	_button(pbox, "닫기", 600, 40).pressed.connect(_toggle_policy)
	_store = _overlay()
	var sbox := _column(_store, 12)
	_label(sbox, "잡화점  ·  마물 퇴치 포션", 24, ACCENT)
	_store_rows_box = _column(sbox, 8)
	var snote := _label(sbox, "마물을 만났을 때 1개를 내고 피합니다. 짐도 날짜도 잃지 않습니다. 센 포션은 약한 마물에도 씁니다. 우리 상단만 쓰고, 오프라인에서도 상행 원칙대로 피하게 될 때 씁니다. 짐칸을 차지하지 않고 되팔 수 없습니다.", 14, MUTED)
	snote.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	snote.custom_minimum_size.x = 700
	_button(sbox, "닫기", 700, 40).pressed.connect(_toggle_store)
	_stable = _overlay()
	var stable_box := _column(_stable, 10)
	_label(stable_box, "마구간·마차 공방", 24, ACCENT)
	_stable_rows = _column(stable_box, 8)
	_stable_result = _label(stable_box, "", 15, MUTED)
	_stable_result.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_button(stable_box, "닫기", 650, 40).pressed.connect(func() -> void: _stable.hide())
	_auto_panel = AutoRoutePanel.new()
	_auto_panel.bridge = bridge
	add_child(_auto_panel)
	_auto_notice = _overlay()
	var notify := _column(_auto_notice, 12)
	_label(notify, "자동 교역이 열렸어요", 23, ACCENT)
	_label(notify, "교역 노선에서 정류지와 교역 방식을 설정할 수 있습니다.", 16)
	_button(notify, "확인", 450, 38).pressed.connect(_dismiss_auto_notice)
	# Food sold below what it cost (user decision 2026-12-10): the market asks once (draft).
	_loss = _overlay()
	var lbox := _column(_loss, 12)
	_label(lbox, "손해를 보고 팔까요?", 24, Color("f0b37e"))
	_loss_text = _label(lbox, "", 17)
	var answers := _row(lbox, 10)
	_loss_yes = _button(answers, "예, 손해를 보고 팝니다", 255, 44)
	_loss_yes.pressed.connect(_confirm_loss.bind(true))
	_loss_no = _button(answers, "아니오", 255, 44)
	_loss_no.pressed.connect(_confirm_loss.bind(false))
	_encounter = _overlay()
	var box := _column(_encounter, 12)
	_label(box, "마물 조우", 24, Color("f0b37e"))
	_encounter_text = _label(box, "", 17)
	_fight = _button(box, "", 520, 46)
	_fight.pressed.connect(func() -> void: bridge.call("ResolveEncounter", true))
	_flee = _button(box, "", 520, 46)
	_flee.pressed.connect(func() -> void: bridge.call("ResolveEncounter", false))
	# Shown only when a potion covers this monster (user decision 2026-12-10, MONSTERS 4).
	_potion = _button(box, "", 520, 46)
	_potion.pressed.connect(func() -> void: bridge.call("FleeWithPotion"))
	_report = _overlay()
	var rbox := _column(_report, 12)
	_label(rbox, "부재중 보고서", 24, ACCENT)
	_report_scroll = ScrollContainer.new()
	_report_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	rbox.add_child(_report_scroll)
	_report_text = _label(_report_scroll, "", 17)
	_report_text.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_report_text.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_button(rbox, "확인", 520, 42).pressed.connect(func() -> void: bridge.call("DismissReport"))
	# Meeting a rival caravan (user decision 2026-12-10): rob, take its news or let it pass; no choice lets it pass.
	_meet = _overlay()
	_meet.set_anchors_and_offsets_preset(Control.PRESET_CENTER_RIGHT)
	_meet.grow_horizontal = Control.GROW_DIRECTION_BEGIN
	_meet.offset_right = -24
	var mbox := _column(_meet, 9)
	_meet_title = _label(mbox, "", 22, Color("e39a8f"))
	_meet_text = _label(mbox, "", 15)
	_meet_text.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_meet_text.custom_minimum_size.x = 470
	for i in 3:
		var b := _button(mbox, "", 470, 40)
		b.add_theme_font_size_override("font_size", 15)
		b.pressed.connect(func() -> void: bridge.call("ResolveMeet", String(b.get_meta("choice", "pass"))))
		_meet_buttons.append(b)
	_meet_left = _label(mbox, "", 13, MUTED)
	_meet_left.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_meet_left.custom_minimum_size.x = 470
	_meet_ok = _button(mbox, "확인", 470, 38)
	_meet_ok.pressed.connect(func() -> void: bridge.call("DismissMeet"))
	_rival_book = _overlay()
	var bbox := _column(_rival_book, 10)
	_label(bbox, "라이벌 장부", 22, Color("e39a8f"))
	_rival_book_text = _label(bbox, "", 13)
	_button(bbox, "닫기", 520, 38).pressed.connect(_toggle_rival_book)


func _toggle_rival_book() -> void:
	_rival_book.visible = not _rival_book.visible
	_refresh()


func _toggle_policy() -> void:
	_policy.visible = not _policy.visible
	_refresh()


func _toggle_store() -> void:
	_store.visible = not _store.visible
	_refresh()


func _open_auto_route(book: bool) -> void:
	if not _state.auto_unlocked:
		return
	_policy.hide()
	_store.hide()
	_stable.hide()
	_auto_panel.open_panel(book)


func _dismiss_auto_notice() -> void:
	bridge.call("DismissAutoTradeNotice")
	_auto_notice.hide()


func _open_stable() -> void:
	_store.hide()
	_stable_result.text = "일괄 구매는 입력한 수만큼, 맞춤은 보유 수가 목표보다 적을 때만 삽니다."
	_refresh_stable()
	_stable.show()


func _refresh_stable() -> void:
	var keys: Array[String] = []
	for offer: Dictionary in _state.offers:
		keys.append(offer.id)
	if keys != _stable_controls.keys():
		for child in _stable_rows.get_children():
			_stable_rows.remove_child(child)
			child.queue_free()
		_stable_controls.clear()
		for offer: Dictionary in _state.offers:
			var row := _row(_stable_rows, 8)
			var caption := _label(row, "", 14)
			caption.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			caption.custom_minimum_size.x = 322
			var amount := SpinBox.new()
			amount.custom_minimum_size.x = 80
			amount.min_value = 0
			amount.max_value = 2147483647 # Signed integer argument accepted by the bridge.
			amount.value = 1
			row.add_child(amount)
			var buy := _button(row, "입력 수량 구매", 116, 36)
			var target := _button(row, "입력 수량까지 맞춤", 150, 36)
			buy.pressed.connect(_purchase_batch.bind(offer.kind, offer.id, amount, false))
			target.pressed.connect(_purchase_batch.bind(offer.kind, offer.id, amount, true))
			_stable_controls[offer.id] = {"caption": caption, "amount": amount, "buy": buy, "target": target}
	for offer: Dictionary in _state.offers:
		var controls: Dictionary = _stable_controls[offer.id]
		controls.caption.text = "%s  ·  보유 %d%s" % [offer.label, offer.owned, "대" if offer.kind == "wagon" else "마리"]
		for button: Button in [controls.buy, controls.target]:
			button.disabled = not offer.allowed
			button.tooltip_text = offer.reason


func _purchase_batch(kind: String, id: String, amount: SpinBox, match_target: bool) -> void:
	amount.apply()
	_stable_result.text = bridge.call("PurchaseBatch", kind, id, int(amount.value), match_target)


func _build_policy_rows() -> void:
	for row: Dictionary in _state.policy:
		var id: String = row.id
		var line := _row(_policy_rows_box, 8)
		_label(line, row.name, 17).custom_minimum_size.x = 230
		var prev := _button(line, "<", 46, 40)
		prev.pressed.connect(func() -> void: bridge.call("CyclePolicy", id, -1))
		var value := _label(line, "", 18, Color("f2d27a"))
		value.custom_minimum_size.x = 220
		value.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		var next := _button(line, ">", 46, 40)
		next.pressed.connect(func() -> void: bridge.call("CyclePolicy", id, 1))
		_policy_rows[id] = {"prev": prev, "value": value, "next": next}


func _build_store_rows() -> void:
	for potion: Dictionary in _state.potions:
		var id: String = potion.id
		var line := _row(_store_rows_box, 10)
		_label(line, potion.name, 17).custom_minimum_size.x = 200
		_label(line, "피하는 마물: " + String(potion.covers), 14, MUTED).custom_minimum_size.x = 290
		_label(line, "%s원" % potion.price, 17).custom_minimum_size.x = 60
		var owned := _label(line, "", 17, Color("f2d27a"))
		owned.custom_minimum_size.x = 80
		var buy := _button(line, "사기", 70, 36)
		buy.pressed.connect(func() -> void: bridge.call("BuyPotion", id))
		_store_rows[id] = {"owned": owned, "buy": buy}


# Selling food below what it cost asks once before selling (user decision 2026-12-10; the question is a draft).
func _order(buy: bool, qty: int) -> void:
	if not buy:
		var q: Dictionary = bridge.call("Preview", selected, buy, qty)
		if q.get("loss", false):
			_ask_loss(selected, qty, q)
			return
	bridge.call("ExecuteTrade", selected, buy, qty)


func _ask_loss(good: String, qty: int, q: Dictionary) -> void:
	_loss_good = good
	_loss_units = qty
	var good_name := good
	for item: Dictionary in _state.goods:
		if item.id == good:
			good_name = item.name
	_loss_text.text = "%s %d개를 산 값보다 싸게 팝니다.\n받을 돈 %s (평균 %s)\n산 값 %s (평균 %s)  →  손해 %s" % [
		good_name, q.units, q.total, q.average, q.cost, q.cost_average, q.loss_amount]
	_loss.visible = true


func _confirm_loss(yes: bool) -> void:
	_loss.visible = false
	if yes:
		bridge.call("ExecuteLossSale", _loss_good, _loss_units)
	else:
		_refresh()


func _overlay() -> PanelContainer:
	var panel := PanelContainer.new()
	var style := StyleBoxFlat.new()
	style.bg_color = Color("1d302d")
	style.border_color = Color("f0b37e")
	style.set_border_width_all(2)
	style.set_corner_radius_all(10)
	style.set_content_margin_all(22)
	panel.add_theme_stylebox_override("panel", style)
	panel.set_anchors_and_offsets_preset(Control.PRESET_CENTER)
	panel.grow_horizontal = Control.GROW_DIRECTION_BOTH
	panel.grow_vertical = Control.GROW_DIRECTION_BOTH
	panel.visible = false
	add_child(panel)
	return panel


func _refresh() -> void:
	_state = bridge.call("Snapshot")
	_auto_button.visible = _state.auto_unlocked
	_auto_book_button.visible = _state.auto_unlocked
	_auto_notice.visible = _state.auto_notice
	if _state.auto_unlocked:
		_auto_panel.refresh_route()
	else:
		_auto_panel.hide()
	_heading.text = _state.place
	_tag.text = _state.city_tag
	_tag.tooltip_text = _state.city_tag
	_buff.text = _state.buff
	_pause_close.text = "끌 때: 일시정지" if _state.pause_on_close else "끌 때: 시간 흐름"
	_manual.visible = _state.traveling
	_manual.text = "직접 몰기 중 (×2) · 끄기" if _state.manual else "직접 몰기 (2배 빠름)"
	var enc: Dictionary = _state.encounter
	_encounter.visible = not enc.is_empty()
	if not enc.is_empty():
		_encounter_text.text = "%s 근처에서 %s와 마주쳤습니다.\n전력 %s" % [enc.near, enc.name, enc.power]
		_fight.text = enc.fight
		_flee.text = enc.flee
		_policy.visible = false
	_potion.visible = not String(enc.get("potion", "")).is_empty()
	_potion.text = enc.get("potion", "")
	if _policy_rows.is_empty() and not _state.policy.is_empty():
		_build_policy_rows()
	for row: Dictionary in _state.policy:
		if _policy_rows.has(row.id):
			_policy_rows[row.id].value.text = row.value_name
	_policy_button.tooltip_text = "상행 원칙: " + String(_state.policy_text)
	if _store_rows.is_empty() and not _state.potions.is_empty():
		_build_store_rows()
	for potion: Dictionary in _state.potions:
		if _store_rows.has(potion.id):
			_store_rows[potion.id].owned.text = "가진 수 %d" % potion.owned
			_store_rows[potion.id].buy.disabled = not potion.allowed
			_store_rows[potion.id].buy.tooltip_text = potion.reason
	_store_button.visible = not _state.traveling and not _state.potions.is_empty()
	if _state.traveling:
		_store.visible = false
		_loss.visible = false
	var meet: Dictionary = _state.meet
	var meet_result := String(_state.meet_result)
	_meet.visible = enc.is_empty() and (not meet.is_empty() or not meet_result.is_empty())
	if not meet.is_empty():
		_meet_title.text = "라이벌 행상과 마주쳤습니다!"
		_meet_text.text = meet.text
		_meet_left.text = meet.left
	elif not meet_result.is_empty():
		_meet_title.text = "라이벌 행상"
		_meet_text.text = meet_result
	var choices: Array = meet.get("choices", [])
	for i in _meet_buttons.size():
		var b := _meet_buttons[i]
		b.visible = i < choices.size()
		if b.visible:
			b.text = choices[i].text
			b.set_meta("choice", choices[i].id)
	_meet_left.visible = not meet.is_empty()
	_meet_ok.visible = meet.is_empty()
	# On the road the 3D map is the main screen; arriving in town brings the market back (M switches any time).
	if _state.traveling != _was_traveling:
		_was_traveling = _state.traveling
		if _state.traveling:
			_map.show()
		else:
			_map.close_map()
	_report.visible = enc.is_empty() and not String(_state.report).is_empty()
	if _report_text.text != _state.report:
		_report_text.text = _state.report
		_report_scroll.custom_minimum_size = Vector2(720, mini(400, 32 * (_report_text.text.count("\n") + 1)))
		_report_scroll.scroll_vertical = 0
	_summary.text = "%s    |    소지금 %s    |    적재 %d / %d    |    %s    |    %s" % [
		_state.date, _state.cash_text, _state.cargo, _state.capacity, _state.finance, _state.potions_text]
	_summary.tooltip_text = _summary.text
	_party.text = _state.party
	_rivals.text = _state.rivals
	_rival_book_button.visible = not String(_state.rivals).is_empty()
	if _rival_book.visible:
		_rival_book_text.text = bridge.call("RivalBook")
	_party.add_theme_color_override("font_color", Color("f0b37e") if _state.finance_alert else MUTED)
	for child in _facilities.get_children():
		_facilities.remove_child(child)
		child.queue_free()
	if _state.offers.is_empty():
		_label(_facilities, "이 도시에는 마구간·공방이 없습니다." if not _state.traveling else "이동 중", 14, MUTED)
	if not _state.traveling:
		var inn := _button(_facilities, "여관에서 소문 듣기 (%s)" % _state.rumor_fee, 0, 32)
		inn.add_theme_font_size_override("font_size", 13)
		inn.pressed.connect(func() -> void: bridge.call("HearRumors"))
	if not _state.offers.is_empty():
		var stable_button := _button(_facilities, "마구간·마차 공방", 0, 32)
		stable_button.add_theme_font_size_override("font_size", 13)
		stable_button.pressed.connect(_open_stable)
	elif _stable.visible:
		_stable.hide()
	if _state.has("inn_rumor"):
		var rumor := _label(_facilities, _state.inn_rumor, 15, Color("f2d27a"))
		rumor.name = "InnRumor"
	if _stable.visible:
		_refresh_stable()
	for speed in _time_buttons:
		_time_buttons[speed].disabled = speed == _state.speed
	var available: Array[String] = []
	for good: Dictionary in _state.goods:
		var id: String = good.id
		if not _market_cells.has(id):
			var pick := _button(_grid, good.name, 126, 31)
			pick.pressed.connect(func() -> void: _select(id))
			_good_buttons[id] = pick
			var cells: Array[Label] = []
			for i in 6:
				cells.append(_label(_grid, "", 16))
			_market_cells[id] = cells
		var shown: bool = good.listed or good.quantity > 0
		_good_buttons[id].visible = shown
		if shown:
			available.append(id)
		var price: String = good.price
		if not good.listed and not good.sell_only and good.quantity > 0 and not _state.traveling:
			price = "이 도시에서는 거래 불가"
		var values := [good["class"], good.stock, price, str(good.quantity), good.cost, good.expiry]
		for i in values.size():
			_market_cells[id][i].visible = shown
			_market_cells[id][i].text = values[i]
	if selected not in available:
		selected = available[0] if not available.is_empty() else ""
	_select(selected)

	var route_ids: Array[String] = []
	for route: Dictionary in _state.routes:
		var id: String = route.id
		route_ids.append(id)
		if not _move_buttons.has(id):
			var button := _button(_routes, "", 0, 36)
			button.add_theme_font_size_override("font_size", 13)
			button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			button.pressed.connect(_travel_to.bind(id, true))
			if OS.is_debug_build() and bridge.has_method("DebugRoadTier"):
				button.tooltip_text = "디버그: 이 버튼 위에서 + / − 키로 길 등급 변경"
			_move_buttons[id] = button
		var tier: String = ROAD_NAMES[route.tier]
		_move_buttons[id].text = "%s · %s · %skm · 약 %d일" % [route.name, tier, String.num(route.km, 1), route.days]
	for id in _move_buttons.keys():
		if id not in route_ids:
			_move_buttons[id].queue_free()
			_routes.remove_child(_move_buttons[id])
			_move_buttons.erase(id)
	_routes.custom_minimum_size.y = 36

	for child in _memory.get_children():
		_memory.remove_child(child)
		child.queue_free()
	for entry: Dictionary in _state.memory:
		if not _state.traveling and entry.id == _state.city_id:
			continue
		var line := "%s  ·  %s" % [entry.city, entry.age]
		if entry.prices != "—":
			line += "  |  " + entry.prices
		_label(_memory, line, 14, MUTED).autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	if _ledger.text != _state.log:
		_ledger.text = _state.log
		_follow_log()
	_map.update_state(_state)


func _follow_log() -> void:
	# Wait for the autowrapped label and scrollbar range to settle. Ordinary refreshes
	# leave the player's scroll position alone while they read older entries.
	await get_tree().process_frame
	await get_tree().process_frame
	_log_scroll.scroll_vertical = int(_log_scroll.get_v_scroll_bar().max_value)


func _process(_delta: float) -> void:
	if _meet.visible and _meet_left.visible:
		_meet_left.text = bridge.call("MeetLeft")


func _select(id: String) -> void:
	selected = id
	for key in _good_buttons:
		_good_buttons[key].disabled = key == selected
	var buyable := false
	for good: Dictionary in _state.goods:
		if good.id == selected:
			_detail.text = "%s   |   %s   |   보유 %d개" % [good.name, good.price, good.quantity]
			buyable = good.buyable
			break
	if selected.is_empty():
		_detail.text = "거래할 시장이 없습니다."
	var reasons := PackedStringArray()
	for buy in [BUY, SELL]:
		for qty in [1, 10, 0]:
			var q: Dictionary = bridge.call("Preview", selected, buy, qty)
			var button: Button = _order_buttons[_order_key(buy, qty)]
			# The city does not sell what it does not produce: no buy buttons at all (user feedback 2026-12-04).
			button.visible = buyable or not buy
			if buy and not buyable:
				continue
			var action := "구매" if buy else "판매"
			var amount := "%d개" % qty if qty > 0 else "최대"
			if qty == 0 and q.allowed:
				amount = "최대 %d개" % q.units
			var loss: bool = q.get("loss", false)
			if loss:
				action = "손해 판매"
			button.text = "%s %s\n%s" % [action, amount, "%s · %s" % [q.total, q.average] if q.allowed else "—"]
			button.disabled = not q.allowed
			button.tooltip_text = "예상 총액 %s / 평균 단가 %s" % [q.total, q.average] if q.allowed else q.reason
			if loss:
				button.tooltip_text = q.reason
			if (not q.allowed or loss) and q.reason not in reasons:
				reasons.append(q.reason)
	_reason.text = "\n".join(reasons)


func _order_key(buy: bool, qty: int) -> String:
	return "%s:%d" % [str(buy), qty]


func _panel(parent: Node, width: int) -> PanelContainer:
	var panel := PanelContainer.new()
	panel.custom_minimum_size.x = width
	var style := StyleBoxFlat.new()
	style.bg_color = Color("20312e")
	style.set_corner_radius_all(8)
	for side in [SIDE_LEFT, SIDE_RIGHT, SIDE_TOP, SIDE_BOTTOM]:
		style.set_content_margin(side, 12)
	panel.add_theme_stylebox_override("panel", style)
	parent.add_child(panel)
	return panel


func _column(parent: Node, gap: int) -> VBoxContainer:
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", gap)
	parent.add_child(box)
	return box


func _row(parent: Node, gap: int) -> HBoxContainer:
	var box := HBoxContainer.new()
	box.add_theme_constant_override("separation", gap)
	parent.add_child(box)
	return box


func _label(parent: Node, text: String, font_size: int, color: Color = INK) -> Label:
	var item := Label.new()
	item.text = text
	item.add_theme_font_size_override("font_size", font_size)
	item.add_theme_color_override("font_color", color)
	parent.add_child(item)
	return item


func _button(parent: Node, text: String, width: int, height: int) -> Button:
	var item := Button.new()
	item.text = text
	item.custom_minimum_size = Vector2(width, height)
	item.add_theme_font_size_override("font_size", 15)
	parent.add_child(item)
	return item
