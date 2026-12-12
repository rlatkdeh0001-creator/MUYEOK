extends PanelContainer

var bridge: Node
var _data: Dictionary
var _selected := 0
var _title: Label
var _mode: Label
var _message: Label
var _city: OptionButton
var _stops: ItemList
var _goods: VBoxContainer
var _book_text: Label
var _book_scroll: ScrollContainer
var _edit: VBoxContainer
var _run: Button
var _tools: Array[Button] = []
var _show_book := false
var _context := ""
var priority_rows: Dictionary = {}


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_CENTER)
	grow_horizontal = Control.GROW_DIRECTION_BOTH
	grow_vertical = Control.GROW_DIRECTION_BOTH
	custom_minimum_size = Vector2(870, 620)
	var style := StyleBoxFlat.new()
	style.bg_color = Color("192a28")
	style.border_color = Color("afd7a5")
	style.set_border_width_all(2)
	style.set_corner_radius_all(8)
	style.set_content_margin_all(18)
	add_theme_stylebox_override("panel", style)
	var body := VBoxContainer.new()
	body.add_theme_constant_override("separation", 8)
	add_child(body)
	var top := HBoxContainer.new()
	body.add_child(top)
	_title = _label(top, "자동 교역 노선", 22)
	_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_button(top, "닫기", hide)
	_edit = VBoxContainer.new()
	_edit.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(_edit)
	var modebar := HBoxContainer.new()
	_edit.add_child(modebar)
	_tools.append(_button(modebar, "<", _cycle_mode.bind(-1)))
	_mode = _label(modebar, "", 17)
	_mode.custom_minimum_size.x = 120
	_mode.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_tools.append(_button(modebar, ">", _cycle_mode.bind(1)))
	var middle := HBoxContainer.new()
	middle.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_edit.add_child(middle)
	var stops_box := VBoxContainer.new()
	stops_box.custom_minimum_size.x = 266
	middle.add_child(stops_box)
	_label(stops_box, "정류지 · 마지막에서 처음으로 돌아갑니다", 14)
	_stops = ItemList.new()
	_stops.custom_minimum_size.y = 220
	_stops.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_stops.item_selected.connect(_select_stop)
	stops_box.add_child(_stops)
	var addbar := HBoxContainer.new()
	stops_box.add_child(addbar)
	_city = OptionButton.new()
	addbar.add_child(_city)
	_city.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_tools.append(_button(addbar, "추가", _add_city))
	var reorder := HBoxContainer.new()
	stops_box.add_child(reorder)
	_tools.append(_button(reorder, "위로", _edit_stop.bind("up")))
	_tools.append(_button(reorder, "아래로", _edit_stop.bind("down")))
	_tools.append(_button(reorder, "빼기", _edit_stop.bind("remove")))
	var scroll := ScrollContainer.new()
	scroll.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	middle.add_child(scroll)
	_goods = VBoxContainer.new()
	_goods.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(_goods)
	_book_scroll = ScrollContainer.new()
	_book_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_book_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	body.add_child(_book_scroll)
	_book_text = _label(_book_scroll, "", 16)
	_book_text.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_book_text.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	var actions := HBoxContainer.new()
	body.add_child(actions)
	_run = _button(actions, "노선 시작", _toggle_route)
	_button(actions, "노선 장부 / 편집", _toggle_book)
	_message = _label(body, "", 15)
	_message.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	hide()


func open_panel(book: bool = false) -> void:
	_show_book = book
	_message.text = ""
	_context = ""
	show()
	refresh_route()


func refresh_route() -> void:
	if not visible: return
	_data = bridge.call("AutoRouteData")
	if _data.is_empty(): return
	_title.text = "노선 장부" if _show_book else "자동 교역 노선"
	_edit.visible = not _show_book
	_book_scroll.visible = _show_book
	for item: Button in _tools:
		item.disabled = _data.running
	_city.disabled = _data.running
	_run.text = "노선 멈춤" if _data.running else "노선 시작"
	_run.disabled = not _data.running and (_data.traveling or _data.stops.size() < _data.min_stops)
	if _show_book:
		_book_text.text = bridge.call("AutoBookText")
		return
	if _city.item_count == 0:
		for city: Dictionary in _data.cities:
			_city.add_item(city.name)
			_city.set_item_metadata(_city.item_count - 1, city.id)
	for mode: Dictionary in _data.modes:
		if mode.id == _data.mode: _mode.text = mode.name
	_selected = clampi(_selected, 0, maxi(0, _data.stops.size() - 1))
	_stops.clear()
	for i in _data.stops.size():
		var cursor: String = " ▶" if _data.running and i == _data.cursor else ""
		_stops.add_item("%d. %s%s" % [i + 1, _data.stops[i].name, cursor])
	if not _data.stops.is_empty():
		_stops.select(_selected)
		_stops.ensure_current_is_visible()
	var next_context := str([_selected, _data.mode, _data.running, _data.stops])
	if _context != next_context:
		_context = next_context
		_rebuild_goods()


func _rebuild_goods() -> void:
	for child in _goods.get_children():
		_goods.remove_child(child)
		child.queue_free()
	priority_rows.clear()
	if _data.stops.is_empty():
		_label(_goods, "정류지를 추가하면 품목을 설정할 수 있습니다.", 15)
		return
	var stop: Dictionary = _data.stops[_selected]
	if _data.mode == "manual":
		_label(_goods, "수동 주문 · 매입 0은 안 삼 · 매출 −1은 전부, 0은 안 팖", 15)
		for good: Dictionary in _data.goods:
			_manual_row(stop, good)
		return
	_label(_goods, "살 품목 우선순위 · 왼쪽 클릭 올림 / 오른쪽 클릭 내림", 15)
	for good: Dictionary in _data.goods:
		if not bridge.call("AutoCanBuy", stop.city, good.id): continue
		var level := String(stop.priority.get(good.id, _data.default_priority))
		var label := level
		for priority: Dictionary in _data.priorities:
			if priority.id == level: label = priority.name
		var button := _button(_goods, "%s · %s" % [good.name, label], _priority.bind(good.id, 1))
		button.alignment = HORIZONTAL_ALIGNMENT_LEFT
		button.gui_input.connect(_priority_input.bind(button, good.id))
		button.disabled = _data.running
		priority_rows[good.id] = button


func _manual_row(stop: Dictionary, good: Dictionary) -> void:
	var row := HBoxContainer.new()
	_goods.add_child(row)
	_label(row, good.name, 15).size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var order: Dictionary = stop.orders.get(good.id, {})
	var buy := _quantity(row, 0, order.get("buy", 0), "매입 ")
	var sell := _quantity(row, -1, order.get("sell", 0), "매출 ")
	buy.editable = not _data.running and bridge.call("AutoCanBuy", stop.city, good.id)
	sell.editable = not _data.running
	var apply := _button(row, "저장", _save_order.bind(good.id, buy, sell))
	apply.disabled = _data.running


func _quantity(row: Control, min_amount: int, initial: int, prefix: String) -> SpinBox:
	var amount := SpinBox.new()
	amount.min_value = min_amount
	amount.max_value = 2147483647
	amount.prefix = prefix
	amount.value = initial
	amount.custom_minimum_size.x = 127
	row.add_child(amount)
	return amount


func _save_order(good: String, buy: SpinBox, sell: SpinBox) -> void:
	buy.apply()
	sell.apply()
	bridge.call("AutoEditOrder", _selected, good, int(buy.value), int(sell.value))
	refresh_route()


func _select_stop(index: int) -> void:
	_selected = index
	refresh_route()


func _add_city() -> void:
	if _city.selected < 0: return
	if bridge.call("AutoEditStops", "add", -1, _city.get_item_metadata(_city.selected)):
		_selected = _data.stops.size()
		refresh_route()


func _edit_stop(action: String) -> void:
	if bridge.call("AutoEditStops", action, _selected, ""):
		if action == "up": _selected -= 1
		if action == "down": _selected += 1
		refresh_route()


func _cycle_mode(direction: int) -> void:
	if bridge.call("AutoEditMode", direction): refresh_route()


func _priority_input(event: InputEvent, button: Button, good: String) -> void:
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_RIGHT and event.pressed and not button.disabled:
		button.accept_event()
		_priority(good, -1)


func _priority(good: String, direction: int) -> void:
	if bridge.call("AutoEditPriority", _selected, good, direction): refresh_route()


func _toggle_route() -> void:
	var was_running: bool = _data.running
	if bridge.call("ToggleAutoRoute"):
		_message.text = ""
		if not was_running: hide()
		refresh_route()
	else:
		_message.text = "서로 다른 도시를 포함한 연결 가능한 정류지가 필요합니다."


func _toggle_book() -> void:
	_show_book = not _show_book
	refresh_route()


func _button(parent: Node, text: String, action: Callable) -> Button:
	var button := Button.new()
	button.text = text
	button.custom_minimum_size.y = 30
	parent.add_child(button)
	button.pressed.connect(action)
	return button


func _label(parent: Node, text: String, font_size: int) -> Label:
	var label := Label.new()
	label.text = text
	label.add_theme_font_size_override("font_size", font_size)
	parent.add_child(label)
	return label
