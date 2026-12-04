extends Control

signal travel_requested(city: String)

const POSITIONS := {
	"tiel": Vector2(0.50, 0.49), "eisenburg": Vector2(0.50, 0.14),
	"kornfeld": Vector2(0.45, 0.84), "salzbrueck": Vector2(0.82, 0.58),
	"grenzstadt": Vector2(0.17, 0.40),
}
const BUTTON_SIZE := Vector2(160, 40)
const INK := Color("e9efec")
const ACCENT := Color("afd7a5")
const JOURNEY_COLOR := Color("edce8c")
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
		var observed: String = city.age if city.prices == "—" else "%s\n%s" % [city.age, city.prices]
		var route: String = _state.previews.get(city.id, "")
		if destination:
			route = _state.journey_text
		button.tooltip_text = observed if route.is_empty() else "%s\n%s" % [route, observed]
	_refresh_status()
	_layout_map()


func _choose(city: String) -> void:
	if _state.traveling:
		_feedback = "이동 중에는 목적지를 바꿀 수 없습니다."
	elif city == _state.city_id:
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
		_status.text = "%s  |  %d일 남음" % [_state.journey_text, _state.travel_days_left]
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
		var a := _point(leg.a)
		var b := _point(leg.b)
		_canvas.draw_line(a, b, ACCENT if i < _state.leg_index else JOURNEY_COLOR, 5, true)
		if i == _state.leg_index:
			var progress := float(_state.leg_days_elapsed) / float(leg.days)
			var marker := a.lerp(b, progress)
			_canvas.draw_line(a, marker, ACCENT, 5, true)
			_canvas.draw_circle(marker, 9, JOURNEY_COLOR, true, -1, true)


func _label(parent: Node, text: String, font_size: int, color: Color) -> Label:
	var item := Label.new()
	item.text = text
	item.add_theme_font_size_override("font_size", font_size)
	item.add_theme_color_override("font_color", color)
	parent.add_child(item)
	return item
