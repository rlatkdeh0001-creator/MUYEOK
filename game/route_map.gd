extends Control

signal travel_requested(city: String)

const POSITIONS := {
	"tiel": Vector2(0.50, 0.49), "eisenburg": Vector2(0.50, 0.14),
	"kornfeld": Vector2(0.45, 0.84), "salzbrueck": Vector2(0.82, 0.58),
	"grenzstadt": Vector2(0.17, 0.40), "tamast": Vector2(0.60, 0.97),
}
const BUTTON_SIZE := Vector2(160, 40)
const INK := Color("e9efec")
const ACCENT := Color("afd7a5")
const JOURNEY_COLOR := Color("edce8c")
var preview_route: Callable
var _state: Dictionary = {}
var _cities: Dictionary = {}
var _spans: Array[Label] = []
var _status: Label
var _canvas: Control
var _feedback := ""


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var backdrop := ColorRect.new()
	backdrop.color = Color("101c1a")
	backdrop.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(backdrop)
	backdrop.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var layout := VBoxContainer.new()
	layout.add_theme_constant_override("separation", 12)
	add_child(layout)
	layout.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	layout.offset_left = 32
	layout.offset_right = -32
	layout.offset_top = 24
	layout.offset_bottom = -22
	var bar := HBoxContainer.new()
	layout.add_child(bar)
	_label(bar, "MUYEOK  /  티엘 제국 교역로", 27, ACCENT).size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var close := Button.new()
	close.text = "닫기  [ M / ESC ]"
	bar.add_child(close)
	close.pressed.connect(close_map)
	_canvas = Control.new()
	_canvas.size_flags_vertical = Control.SIZE_EXPAND_FILL
	layout.add_child(_canvas)
	_canvas.resized.connect(_layout_map)
	_canvas.draw.connect(_draw_map)
	_status = _label(layout, "", 18, ACCENT)
	_label(layout, "도시 클릭: 최단 경로로 출발  ·  마우스 올리기: 경로와 마지막 시세", 15, INK)
	hide()


func close_map() -> void:
	_feedback = ""
	_refresh_status()
	hide()


func update_state(state: Dictionary) -> void:
	_state = state
	if _cities.is_empty():
		for city: Dictionary in _state.memory:
			var button := Button.new()
			button.size = BUTTON_SIZE
			button.add_theme_font_size_override("font_size", 17)
			button.pressed.connect(_choose.bind(city.id))
			button.mouse_entered.connect(_refresh_hover.bind(button, city.id))
			_canvas.add_child(button)
			_cities[city.id] = button
		for road: Dictionary in _state.roads:
			var span := _label(_canvas, "%d일" % road.days, 16, INK)
			span.mouse_filter = Control.MOUSE_FILTER_IGNORE
			span.add_theme_color_override("font_outline_color", Color("101c1a"))
			span.add_theme_constant_override("outline_size", 8)
			_spans.append(span)
	for city: Dictionary in _state.memory:
		var button: Button = _cities[city.id]
		var current: bool = city.id == _state.city_id
		var destination: bool = city.id == _state.destination
		var tag := ""
		if current:
			tag = "출발 · " if _state.traveling else "현재 · "
		elif destination:
			tag = "목적 · "
		button.text = tag + city.city
		button.add_theme_color_override("font_color", ACCENT if current or destination else INK)
		_set_tooltip(button, city, _state.previews.get(city.id, ""))
	_refresh_status()
	_layout_map()


func _set_tooltip(button: Button, city: Dictionary, route: String) -> void:
	var observed: String = city.age if city.prices == "—" else "%s\n%s" % [city.age, city.prices]
	button.tooltip_text = observed if route.is_empty() else "%s\n%s" % [route, observed]


func _refresh_hover(button: Button, id: String) -> void:
	if not preview_route.is_valid(): return
	for city: Dictionary in _state.memory:
		if city.id == id:
			_set_tooltip(button, city, preview_route.call(id))
			return


func _choose(city: String) -> void:
	if _state.traveling and city == _state.destination:
		_feedback = "현재 목적지입니다."
	elif not _state.traveling and city == _state.city_id:
		_feedback = "이미 이 도시에 있습니다."
	elif _state.previews.has(city):
		_feedback = ""
		travel_requested.emit(city)
		return
	else:
		_feedback = "도달할 수 있는 길이 없음"
	_refresh_status()


func _refresh_status() -> void:
	_status.text = _state.place
	if _state.traveling:
		_status.text = "%s  |  %s일 남음" % [_state.journey_text, _state.remaining_text]
	if not _feedback.is_empty():
		_status.text += "    |    " + _feedback


func _point(city: String) -> Vector2:
	return POSITIONS[city] * _canvas.size


func _layout_map() -> void:
	if _state.is_empty(): return
	for id in _cities:
		_cities[id].position = _point(id) - BUTTON_SIZE / 2
	for i in _spans.size():
		var road: Dictionary = _state.roads[i]
		var a := _point(road.a)
		var b := _point(road.b)
		_spans[i].position = (a + b - _spans[i].size) / 2 + (b - a).orthogonal().normalized() * 15
	_canvas.queue_redraw()


func _draw_map() -> void:
	if _state.is_empty(): return
	for road: Dictionary in _state.roads:
		var a := _point(road.a)
		var b := _point(road.b)
		var nearby: bool = road.a == _state.city_id or road.b == _state.city_id
		_canvas.draw_line(a, b, Color("718d77") if nearby else Color("405753"), 2, true)
	var legs: Array = _state.journey_legs
	for i in legs.size():
		var leg: Dictionary = legs[i]
		var b := _point(leg.b)
		var a := _point(leg.a).lerp(b, leg.start)
		_canvas.draw_line(a, b, ACCENT if i < _state.leg_index else JOURNEY_COLOR, 5, true)
		if i == _state.leg_index:
			var marker := a.lerp(b, _state.leg_progress)
			_canvas.draw_line(a, marker, ACCENT, 5, true)
			_canvas.draw_circle(marker, 9, JOURNEY_COLOR, true, -1, true)


func _label(parent: Node, text: String, font_size: int, color: Color) -> Label:
	var item := Label.new()
	item.text = text
	item.add_theme_font_size_override("font_size", font_size)
	item.add_theme_color_override("font_color", color)
	parent.add_child(item)
	return item
