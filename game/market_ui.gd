extends Control

const INK := Color("e9efec")
const MUTED := Color("a8bcb8")
const ACCENT := Color("afd7a5")
const BUY := true
const SELL := false
const RouteMap = preload("res://route_map.gd")

@onready var bridge: Node = $EconomyBridge
var selected := "grain"
var _state: Dictionary
var _heading: Label
var _summary: Label
var _party: Label
var _facilities: HBoxContainer
var _detail: Label
var _reason: Label
var _ledger: Label
var _memory: VBoxContainer
var _routes: HBoxContainer
var _grid: GridContainer
var _time_buttons: Dictionary = {}
var _good_buttons: Dictionary = {}
var _order_buttons: Dictionary = {}
var _move_buttons: Dictionary = {}
var _market_cells: Dictionary = {}
var _market_layout: MarginContainer
var _map: RouteMap


func _ready() -> void:
	_build()
	_map = RouteMap.new()
	_map.preview_route = func(city: String) -> String: return bridge.call("RoutePreview", city)
	add_child(_map)
	_map.travel_requested.connect(_travel_to)
	_map.visibility_changed.connect(func() -> void: _market_layout.visible = not _map.visible)
	bridge.connect("Changed", _refresh)
	_refresh()


func _input(event: InputEvent) -> void:
	if not event is InputEventKey or not event.pressed or event.echo:
		return
	if event.keycode == KEY_F9:
		bridge.call("SetSpeed", 60)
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
	var body := _column(margin, 12)
	_label(body, "MUYEOK  /  P1a 보급·재정·운송 코어", 16, ACCENT)
	var top := _row(body, 8)
	_heading = _label(top, "", 34)
	_heading.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	for speed in [0, 1, 3, 5]:
		var text := "일시정지" if speed == 0 else "×%d" % speed
		var button := _button(top, text, 84, 38)
		button.pressed.connect(func() -> void: bridge.call("SetSpeed", speed))
		_time_buttons[speed] = button
	_button(top, "지도 [M]", 96, 38).pressed.connect(_map_show)
	_summary = _label(body, "", 19, MUTED)
	_party = _label(body, "", 15, MUTED)

	var main := _row(body, 14)
	var market := _panel(main, 740)
	market.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var board := _column(market, 8)
	_label(board, "현지 시장  ·  품목을 선택해 거래", 20, ACCENT)
	_grid = GridContainer.new()
	_grid.columns = 7
	_grid.add_theme_constant_override("h_separation", 9)
	_grid.add_theme_constant_override("v_separation", 4)
	board.add_child(_grid)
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
			button.pressed.connect(func() -> void: bridge.call("ExecuteTrade", selected, buy, qty))
			_order_buttons[_order_key(buy, qty)] = button
	_label(orders, "예상 총액 · 개당 평균 체결가", 14, MUTED)
	_reason = _label(orders, "", 14, MUTED)
	_reason.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_reason.custom_minimum_size.y = 54

	var travel := _row(body, 8)
	_label(travel, "교역로", 18, ACCENT)
	_routes = _row(travel, 8)
	var shop := _row(body, 8)
	_label(shop, "시설", 18, ACCENT)
	_facilities = _row(shop, 8)
	_facilities.custom_minimum_size.y = 32

	var bottom := _row(body, 14)
	var mem_panel := _panel(bottom, 740)
	mem_panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var memory_panel := _column(mem_panel, 4)
	_label(memory_panel, "다른 도시 시세  ·  마지막으로 본 값만 표시", 18, ACCENT)
	var scroll := ScrollContainer.new()
	scroll.custom_minimum_size.y = 96
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	memory_panel.add_child(scroll)
	_memory = _column(scroll, 4)
	_memory.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var log_panel := _column(_panel(bottom, 446), 4)
	_label(log_panel, "거래·이동 기록", 18, ACCENT)
	_ledger = _label(log_panel, "", 15, MUTED)


func _refresh() -> void:
	_state = bridge.call("Snapshot")
	_heading.text = _state.place
	_summary.text = "%s    |    소지금 %s    |    적재 %d / %d    |    %s" % [
		_state.date, _state.cash_text, _state.cargo, _state.capacity, _state.finance]
	_party.text = _state.party
	_party.add_theme_color_override("font_color", Color("f0b37e") if _state.finance_alert else MUTED)
	for child in _facilities.get_children():
		_facilities.remove_child(child)
		child.queue_free()
	if _state.offers.is_empty():
		_label(_facilities, "이 도시에는 마구간·공방이 없습니다." if not _state.traveling else "이동 중", 14, MUTED)
	for offer: Dictionary in _state.offers:
		var b := _button(_facilities, offer.label, 0, 32)
		b.add_theme_font_size_override("font_size", 13)
		b.disabled = not offer.allowed
		b.tooltip_text = offer.reason
		var kind: String = offer.kind
		var oid: String = offer.id
		b.pressed.connect(func() -> void: bridge.call("Purchase", kind, oid))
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
		if not good.listed and good.quantity > 0 and not _state.traveling:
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
			var button := _button(_routes, "%s · %d일" % [route.name, route.days], 147, 36)
			button.pressed.connect(_travel_to.bind(id, true))
			_move_buttons[id] = button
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
	_ledger.text = _state.log
	_map.update_state(_state)


func _select(id: String) -> void:
	selected = id
	for key in _good_buttons:
		_good_buttons[key].disabled = key == selected
	for good: Dictionary in _state.goods:
		if good.id == selected:
			_detail.text = "%s   |   시세 %s   |   보유 %d개" % [good.name, good.price, good.quantity]
			break
	if selected.is_empty():
		_detail.text = "거래할 시장이 없습니다."
	var reasons := PackedStringArray()
	for buy in [BUY, SELL]:
		for qty in [1, 10, 0]:
			var q: Dictionary = bridge.call("Preview", selected, buy, qty)
			var button: Button = _order_buttons[_order_key(buy, qty)]
			var action := "구매" if buy else "판매"
			var amount := "%d개" % qty if qty > 0 else "최대"
			if qty == 0 and q.allowed:
				amount = "최대 %d개" % q.units
			button.text = "%s %s\n%s" % [action, amount, "%s · %s" % [q.total, q.average] if q.allowed else "—"]
			button.disabled = not q.allowed
			button.tooltip_text = "예상 총액 %s / 평균 단가 %s" % [q.total, q.average] if q.allowed else q.reason
			if not q.allowed and q.reason not in reasons:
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
