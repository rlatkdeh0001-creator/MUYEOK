extends Control
## The 3D route map. Terrain is visual only and never modifies travel distances.
## 1 unit = 1 km, +X east, +Z south. Cities and caravans are scenes under res://map3d/: a Blender model replaces the
## "Model" node of a scene (pivot at the bottom centre, 1 unit = 1 km) without touching this script.
## Rival caravans are always shown (user decision 2026-12-10). Names and buttons are 2D labels pinned over the 3D points.

signal travel_requested(city: String)
signal speed_requested(speed: int)
signal manual_requested
signal policy_requested
signal auto_route_requested
signal road_refresh_requested

const CityScene := preload("res://map3d/city_marker.tscn")
const CaravanScene := preload("res://map3d/caravan_marker.tscn")
const TerrainScene := preload("res://map3d/terrain.tscn")
const Terrain := preload("res://map3d/terrain.gd")
const OCEANS := [Color("0d1926"), Color("14405c"), Color("0d1926")]
const INK := Color("e9efec")
const MUTED := Color("a8bcb8")
const ACCENT := Color("afd7a5")
const JOURNEY_COLOR := Color("edce8c")
const PLAYER_COLOR := Color("f2d27a")
const RIVAL_COLOR := Color("e0675a")
const BACKDROP := Color("101c1a")
const ROAD_COLORS := {"normal": Color("7f9786"), "mountain": Color("a3846a"), "desert": Color("d9bf86")}
const RoadRibbon := preload("res://map3d/road_ribbon.gd")
const PITCH_DEG := 52.0
const POLITICAL := 3  # 기존 시안 번호. 단축키 번호와 다르다.
const NATURAL := 2
const DIPLOMACY := 4
const TRAVEL_HINT := "점선: 길 없음  ·  실선: 흙길 → 자갈길 → 포장도로 → 제국길  |  도시 클릭: 빠른 경로로 출발·목적지 변경  ·  올리기: 경로와 시세  ·  끌기: 이동  ·  휠: 확대/축소"
const RELATIONS_HINT := "나라·도시 클릭: 기준국 선택  ·  빈 땅: 선택 해제  ·  금색 테두리: 선택국  ·  빨강: 적  ·  파랑: 동맹  ·  나머지: 지형색"

var _terrain: Terrain
var _km := 1.0  # 시안 한 칸의 월드 거리. 입력 좌표와 실제 이동 거리는 이미 km다.
var _environment: Environment
@export_enum("판화풍:1", "자연색:2", "나라색 강조:3") var map_style: int = 3:
	set(value):
		map_style = clampi(value, 1, 3)
		_apply_style()
@export var show_regions := true:
	set(value):
		show_regions = value
		_apply_style()

var _view_dock: BoxContainer
var _political_button: Button
var _terrain_button: Button
var _diplomacy_button: Button
var _hint: Label
var _view := POLITICAL
var _selected_realm := ""
var _realms := {}
var _relations := {}
var _down_at := Vector2.ZERO
var _dragged := false
var map_relations: Callable
@export_enum("왼쪽 위", "오른쪽 가운데", "오른쪽 아래") var view_position := 0:
	set(value):
		view_position = clampi(value, 0, 2)
		if _view_dock:
			_view_dock.vertical = view_position == 1
			_position_views()

var _auto_button: Button
var preview_route: Callable
var map_data: Callable
var map_state: Callable
var _state: Dictionary = {}
var _live: Dictionary = {}
var _cities: Dictionary = {}        # id -> Button (clickable name tag over the city)
var _city_points: Dictionary = {}   # id -> Vector3
var _roads: Dictionary = {}         # "a|b" (both directions) -> {points, cum, total}
var _road_meshes: Dictionary = {}   # "a|b" (data order) -> MeshInstance3D
var _road_list: Array = []
var _road_revision := -1
var _road_style := 0 # 시안 1(가늘게) · RoadRibbon.STYLES는 0부터 시작
var _road_cursor := Vector2.ZERO
var _span_roads: Array[Dictionary] = []
var _spans: Array[Label] = []
var _span_shares: Array[float] = []  # where along its road each km label sits (kept apart from the others)
var _caravans: Dictionary = {}      # "me" or rival id -> Node3D
var _tags: Dictionary = {}          # "me" or rival id -> Label
var _viewport: SubViewport
var _camera: Camera3D
var _world: Node3D
var _journey: MeshInstance3D
var _labels: Control
var _top_hud: PanelContainer
var _bottom_hud: PanelContainer
var _framed := false
var _status: Label
var _summary: Label
var _manual: Button
var _speed_buttons: Dictionary = {}
var _feedback := ""
var _focus := Vector3(-5, 0, 12)
var _distance := 560.0
var _drag_from = null
var _built := false
var _meet_focus := false


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var container := SubViewportContainer.new()
	container.stretch = true
	container.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(container)
	container.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_viewport = SubViewport.new()
	_viewport.own_world_3d = true
	_viewport.msaa_3d = Viewport.MSAA_4X
	container.add_child(_viewport)
	_world = Node3D.new()
	_viewport.add_child(_world)
	var env := Environment.new()
	_environment = env
	env.background_mode = Environment.BG_COLOR
	env.background_color = OCEANS[map_style - 1]
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("c9d6cf")
	env.ambient_light_energy = 0.55
	var world_env := WorldEnvironment.new()
	world_env.environment = env
	_world.add_child(world_env)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-58, -35, 0)
	sun.light_energy = 0.9
	_world.add_child(sun)
	_camera = Camera3D.new()
	_camera.fov = 38
	_camera.near = 10.0  # km: keeps the depth precise enough for flat layers a few hundred metres apart
	_camera.far = 4000
	_world.add_child(_camera)
	_place_camera()
	_labels = Control.new()
	_labels.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(_labels)
	_labels.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_build_hud()
	_build_views()
	hide()


func _build_hud() -> void:
	var top := _panel()
	_top_hud = top
	add_child(top)
	top.set_anchors_and_offsets_preset(Control.PRESET_TOP_WIDE)
	top.offset_left = 16
	top.offset_right = -16
	top.offset_top = 12
	var lines := VBoxContainer.new()
	lines.add_theme_constant_override("separation", 4)
	top.add_child(lines)
	var bar := HBoxContainer.new()
	bar.add_theme_constant_override("separation", 8)
	lines.add_child(bar)
	_label(bar, "지도  ·  티엘 제국 교역로", 20, ACCENT)
	var spacer := Control.new()
	spacer.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	bar.add_child(spacer)
	for speed in [0, 1, 3, 5]:
		var button := _button(bar, "일시정지" if speed == 0 else "×%d" % speed, 64)
		button.pressed.connect(func() -> void: speed_requested.emit(speed))
		_speed_buttons[speed] = button
	_manual = _button(bar, "", 176)
	_manual.pressed.connect(func() -> void: manual_requested.emit())
	# 상행 원칙 (user decision 2026-12-10): reachable on the road too.
	_button(bar, "상행 원칙", 96).pressed.connect(func() -> void: policy_requested.emit())
	_auto_button = _button(bar, "교역 노선", 96)
	_auto_button.pressed.connect(func() -> void: auto_route_requested.emit())
	var close := _button(bar, "시장 화면  [ M ]", 150)
	close.pressed.connect(close_map)
	# Date, cash, cargo and potions get a line of their own (P2d-1: the buttons left too little room beside them).
	_summary = _label(lines, "", 15, MUTED)
	_summary.clip_text = true
	var bottom := _panel()
	_bottom_hud = bottom
	add_child(bottom)
	bottom.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_WIDE)
	bottom.offset_left = 16
	bottom.offset_right = -16
	bottom.offset_bottom = -12
	bottom.grow_vertical = Control.GROW_DIRECTION_BEGIN
	var column := VBoxContainer.new()
	bottom.add_child(column)
	_status = _label(column, "", 17, ACCENT)
	_hint = _label(column, TRAVEL_HINT, 13, MUTED)


func _build_views() -> void:
	_view_dock = BoxContainer.new()
	_view_dock.name = "ViewModes"
	_view_dock.vertical = view_position == 1
	_view_dock.add_theme_constant_override("separation", 3)
	add_child(_view_dock)
	_political_button = _view_button("1  정치")
	_terrain_button = _view_button("2  지형")
	_diplomacy_button = _view_button("3  외교")
	_diplomacy_button.disabled = not map_relations.is_valid()
	_diplomacy_button.pressed.connect(_select_view.bind(DIPLOMACY))
	_political_button.pressed.connect(_select_view.bind(POLITICAL))
	_terrain_button.pressed.connect(_select_view.bind(NATURAL))
	_view_dock.minimum_size_changed.connect(_position_views)
	_top_hud.item_rect_changed.connect(_position_views)
	_bottom_hud.item_rect_changed.connect(_position_views)
	_position_views()
	_apply_style()


func _view_button(caption: String) -> Button:
	var button := _button(_view_dock, caption, 76)
	button.toggle_mode = true
	var colors := {"normal": "162b29", "hover": "304a42", "pressed": "afd7a5", "hover_pressed": "c5e5b8", "disabled": "1d2c2b"}
	for state: String in colors:
		var style := StyleBoxFlat.new()
		style.bg_color = Color(colors[state])
		style.set_corner_radius_all(5)
		button.add_theme_stylebox_override(state, style)
	button.add_theme_color_override("font_color", INK)
	button.add_theme_color_override("font_pressed_color", BACKDROP)
	button.add_theme_color_override("font_hover_pressed_color", BACKDROP)
	button.add_theme_color_override("font_disabled_color", Color("81938e"))
	return button


func _position_views() -> void:
	var area := _usable_area()
	_view_dock.reset_size()
	var far := area.end - _view_dock.size
	match view_position:
		0: _view_dock.position = Vector2(_top_hud.position.x, area.position.y)
		1: _view_dock.position = Vector2(far.x - 8, (area.position.y + far.y) * 0.5).round()
		2: _view_dock.position = Vector2(far.x - 8, far.y)


func _select_view(style: int) -> void:
	if style == DIPLOMACY and not map_relations.is_valid():
		return
	_view = style
	_hint.text = RELATIONS_HINT if style == DIPLOMACY else TRAVEL_HINT
	_feedback = ""
	_select_realm("")
	map_style = NATURAL if style == DIPLOMACY else style


func _select_realm(realm: String) -> void:
	_selected_realm = realm
	_relations = {} if realm.is_empty() else map_relations.call(realm)
	if _terrain:
		_terrain.set_relations(_view == DIPLOMACY, realm, _relations)
	_refresh_status()


func _unhandled_key_input(event: InputEvent) -> void:
	if not is_visible_in_tree() or not event is InputEventKey or not event.pressed or event.echo:
		return
	if event.get_modifiers_mask() != 0:
		return
	match event.keycode:
		KEY_1: _select_view(POLITICAL)
		KEY_2: _select_view(NATURAL)
		KEY_3: _select_view(DIPLOMACY)
		_: return
	get_viewport().set_input_as_handled()


func close_map() -> void:
	_feedback = ""
	_refresh_status()
	hide()


func update_state(state: Dictionary) -> void:
	_state = state
	if _view == DIPLOMACY and not _selected_realm.is_empty():
		_select_realm(_selected_realm)
	_manual.disabled = _state.auto_running
	_manual.tooltip_text = "직접 몰려면 먼저 교역 노선을 멈추세요." if _state.auto_running else ""
	_auto_button.visible = _state.auto_unlocked
	_auto_button.text = "노선 운행 중" if _state.auto_running else "교역 노선"
	_build_world()
	_sync_roads()
	for city: Dictionary in _state.memory:
		if not _cities.has(city.id):
			continue
		var button: Button = _cities[city.id]
		var current: bool = city.id == _state.city_id
		var destination: bool = city.id == _state.destination
		var tag := ""
		if current:
			tag = "출발 · " if _state.traveling else "현재 · "
		elif destination:
			tag = "목적 · "
		var caption: String = tag + city.city
		if button.text != caption:
			button.text = caption
			button.reset_size()
		button.add_theme_color_override("font_color", ACCENT if current or destination else INK)
		_set_tooltip(button, city, _state.previews.get(city.id, ""))
	for road: Dictionary in _road_list:
		var nearby: bool = not _state.traveling and (road.a == _state.city_id or road.b == _state.city_id)
		var mesh: MeshInstance3D = _road_meshes[road.a + "|" + road.b]
		var color := _road_color(road)
		(mesh.material_override as StandardMaterial3D).albedo_color = color.lightened(0.25) if nearby else color
	for speed in _speed_buttons:
		_speed_buttons[speed].disabled = speed == _state.speed
	_manual.visible = _state.traveling
	_manual.text = "직접 몰기 중 (×2) · 끄기" if _state.manual else "직접 몰기 (2배 빠름)"
	_summary.text = "%s    |    소지금 %s    |    적재 %d / %d    |    %s" % [_state.date, _state.cash_text, _state.cargo, _state.capacity,
		_state.get("potions_text", "")]
	_refresh_status()


func _process(_delta: float) -> void:
	if not visible or not _built or not map_state.is_valid():
		return
	if not _framed:
		_fit_cities()
	_live = map_state.call()
	var revision: int = _live.get("road_revision", -1)
	if revision != _road_revision:
		_road_revision = revision
		road_refresh_requested.emit()
	_place_caravan("me", _live.me, PLAYER_COLOR, "나 (말 %d)" % _live.me.animals, 0, false)
	var meeting := false
	var index := 0
	for rival: Dictionary in _live.rivals:
		index += 1
		if rival.bankrupt:
			if _caravans.has(rival.id):
				_caravans[rival.id].visible = false
				_tags[rival.id].visible = false
			continue
		var name_text := "%s (말 %d)" % [rival.name, rival.animals]
		_place_caravan(rival.id, rival, RIVAL_COLOR, ("! " + name_text) if rival.meeting else name_text, index, rival.meeting)
		meeting = meeting or rival.meeting
	# A meeting brings the camera to the player (left of centre: the meeting window sits on the right).
	if meeting and not _meet_focus:
		_focus = _spot_point(_live.me) + Vector3(40, 0, 0) * _km
		_distance = minf(_distance, 170.0 * _km)
		_place_camera()
	_meet_focus = meeting
	_draw_journey()
	_pin_labels()


# ── building ────────────────────────────────────────────────────────────
func _apply_style() -> void:
	if _political_button and _terrain_button:
		_political_button.set_pressed_no_signal(_view == POLITICAL)
		_terrain_button.set_pressed_no_signal(_view == NATURAL)
		_diplomacy_button.set_pressed_no_signal(_view == DIPLOMACY)
	if _environment:
		_environment.background_color = OCEANS[map_style - 1]
	if _terrain:
		_terrain.set_appearance(map_style, show_regions)


func _build_world() -> void:
	if _built or not map_data.is_valid():
		return
	var data: Dictionary = map_data.call()
	if data.cities.is_empty():
		return
	_built = true
	_terrain = TerrainScene.instantiate()
	_world.add_child(_terrain)
	_km = _terrain.km_per_unit
	_camera.near *= _km
	_camera.far *= _km
	_focus *= _km
	_distance *= _km
	_place_camera()
	_apply_style()
	for city: Dictionary in data.cities:
		var point := Vector3(city.x, _terrain.height_at(city.x, city.z), city.z)
		_city_points[city.id] = point
		_realms[city.id] = city.get("realm", "")
		var marker: Node3D = CityScene.instantiate()
		marker.position = point
		if city.capital:
			marker.scale = Vector3(1.45, 1.6, 1.45)
		marker.scale *= _km
		_world.add_child(marker)
		var button := Button.new()
		button.text = city.name
		button.add_theme_font_size_override("font_size", 15)
		# Leave the font intact, but make space for close north-south neighbours.
		for state in ["normal", "hover", "pressed", "hover_pressed", "disabled"]:
			var style: StyleBox = button.get_theme_stylebox(state).duplicate()
			style.content_margin_top = 2
			style.content_margin_bottom = 2
			button.add_theme_stylebox_override(state, style)
		button.pressed.connect(_choose.bind(city.id))
		button.mouse_entered.connect(_refresh_hover.bind(button, city.id))
		_labels.add_child(button)
		_cities[city.id] = button
	for road: Dictionary in data.roads:
		var points := PackedVector3Array()
		for p: Vector2 in road.points:
			if not points.is_empty():
				# Every tier follows the same relief, including crossings promoted before loading.
				var start := Vector2(points[-1].x, points[-1].z)
				var steps := ceili(start.distance_to(p) / _km)
				for j in range(1, steps):
					var at := start.lerp(p, float(j) / steps)
					points.append(Vector3(at.x, _terrain.height_at(at.x, at.y), at.y))
			points.append(Vector3(p.x, _terrain.height_at(p.x, p.y), p.y))
		_remember_road(road.a, road.b, points)
		_roads[road.a + "|" + road.b].link = road
		_roads[road.b + "|" + road.a].link = road
		_road_list.append(road)
		var mesh := MeshInstance3D.new()
		var surface := _flat(_road_color(road))
		surface.vertex_color_use_as_albedo = true
		mesh.material_override = surface
		_world.add_child(mesh)
		_road_meshes[road.a + "|" + road.b] = mesh
		_paint_road(road)
		if road.tier != "none":
			_add_span(road)
	if map_state.is_valid():
		_road_revision = map_state.call().get("road_revision", -1)
	_journey = MeshInstance3D.new()
	_journey.material_override = _flat(JOURNEY_COLOR)
	_world.add_child(_journey)


func _paint_road(road: Dictionary) -> void:
	var key: String = road.a + "|" + road.b
	var widths: Vector2 = RoadRibbon.STYLES[_road_style][road.tier] * _km
	var mesh: MeshInstance3D = _road_meshes[key]
	mesh.mesh = _dashes(road, widths.x) if road.tier == "none" else RoadRibbon.build(
		_roads[key].points, widths, road.tier == "imperial", _terrain)


func _add_span(road: Dictionary) -> void:
	var span := _label(_labels, String.num(road.km, 1) + "km", 13, INK)
	span.mouse_filter = Control.MOUSE_FILTER_IGNORE
	span.add_theme_color_override("font_outline_color", BACKDROP)
	span.add_theme_constant_override("outline_size", 6)
	_span_shares.append(_free_share(road.a, road.b))
	_span_roads.append(road)
	_spans.append(span)


## Snapshot supplies live tiers even when the market covers the map. Never rebuild the world or camera.
func _sync_roads() -> void:
	if not _built:
		return
	var changed := false
	for entry: Dictionary in _state.roads:
		var road: Dictionary = _roads[entry.a + "|" + entry.b].link
		if road.tier == entry.tier:
			continue
		changed = true
		if entry.tier == "none":
			var index := _span_roads.find(road)
			_spans[index].hide()
			_spans[index].queue_free()
			_spans.remove_at(index)
			_span_roads.remove_at(index)
			_span_shares.remove_at(index)
		elif road.tier == "none":
			_add_span(road)
		road.tier = entry.tier
		_paint_road(road)
	if changed and map_state.is_valid():
		_road_revision = map_state.call().get("road_revision", -1)


## The first spot at least 35 draft units from earlier distance labels.
func _free_share(a: String, b: String) -> float:
	for share in [0.5, 0.35, 0.65, 0.25, 0.75]:
		var point := _along(a, b, share)
		var free := true
		for i in _span_shares.size():
			var road: Dictionary = _span_roads[i]
			if point.distance_to(_along(road.a, road.b, _span_shares[i])) < 35.0 * _km:
				free = false
		if free:
			return share
	return 0.5


func _remember_road(a: String, b: String, points: PackedVector3Array) -> void:
	var cum := PackedFloat32Array([0.0])
	for i in range(1, points.size()):
		cum.append(cum[i - 1] + points[i - 1].distance_to(points[i]))
	_roads[a + "|" + b] = {"points": points, "cum": cum, "total": cum[cum.size() - 1]}
	var back := points.duplicate()
	back.reverse()
	var cum_back := PackedFloat32Array([0.0])
	for i in range(1, back.size()):
		cum_back.append(cum_back[i - 1] + back[i - 1].distance_to(back[i]))
	_roads[b + "|" + a] = {"points": back, "cum": cum_back, "total": cum_back[cum_back.size() - 1]}


## A point on the road from a to b at the given share of the way (the drawn road may be shorter than its km).
func _along(a: String, b: String, share: float) -> Vector3:
	var road: Dictionary = _roads.get(a + "|" + b, {})
	if road.is_empty():
		return _city_points.get(a, Vector3.ZERO)
	var target: float = clampf(share, 0.0, 1.0) * road.total
	var points: PackedVector3Array = road.points
	var cum: PackedFloat32Array = road.cum
	var i := clampi(cum.bsearch(target), 1, points.size() - 1)
	var span := maxf(cum[i] - cum[i - 1], 0.0001)
	return points[i - 1].lerp(points[i], (target - cum[i - 1]) / span)


func _path(a: String, b: String, from_share: float) -> PackedVector3Array:
	var road: Dictionary = _roads.get(a + "|" + b, {})
	var out := PackedVector3Array()
	if road.is_empty():
		return out
	out.append(_along(a, b, from_share))
	var points: PackedVector3Array = road.points
	var cum: PackedFloat32Array = road.cum
	for i in range(1, points.size()):
		if cum[i] > from_share * road.total:
			out.append(points[i])
	return out


func _road_color(road: Dictionary) -> Color:
	return ROAD_COLORS.get(road.kind, ROAD_COLORS.normal)


func _dashes(road: Dictionary, width: float) -> Mesh:
	var length: float = _roads[road.a + "|" + road.b].total
	var count := maxi(2, roundi(length / (5.0 * _km)))
	var points := PackedVector3Array()
	for i in count:
		points.append(_along(road.a, road.b, (i + 0.28) / count))
		points.append(_along(road.a, road.b, (i + 0.72) / count))
	return _ribbon(points, width, 0.38 * _km, true)


func _ribbon(points: PackedVector3Array, width: float, height: float, dashed := false) -> Mesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in range(1, points.size(), 2 if dashed else 1):
		var p0 := points[i - 1]
		var p1 := points[i]
		var dir := (p1 - p0)
		dir.y = 0
		if dir.length() < 0.001:
			continue
		dir = dir.normalized()
		var side := Vector3(-dir.z, 0, dir.x) * width * 0.5
		var lift := Vector3(0, height, 0)
		# Extend each piece by half a width so bends have no gaps.
		var extension := Vector3.ZERO if dashed else dir * width * 0.5
		var a := p0 - extension + lift
		var b := p1 + extension + lift
		for v in [a - side, b - side, b + side, a - side, b + side, a + side]:
			st.set_normal(Vector3.UP)
			st.add_vertex(v)
	return st.commit()


func _flat(color: Color) -> StandardMaterial3D:
	var material := StandardMaterial3D.new()
	material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	material.cull_mode = BaseMaterial3D.CULL_DISABLED
	material.albedo_color = color
	return material


# ── each frame ──────────────────────────────────────────────────────────
func _spot_point(spot: Dictionary) -> Vector3:
	if spot.has("city"):
		return _city_points.get(spot.city, Vector3.ZERO)
	var road_km: float = maxf(float(spot.road_km), 0.001)
	return _along(spot.a, spot.b, float(spot.km) / road_km)


func _place_caravan(id: String, spot: Dictionary, color: Color, text: String, index: int, meeting: bool) -> void:
	if not _caravans.has(id):
		var node: Node3D = CaravanScene.instantiate()
		var material := StandardMaterial3D.new()
		material.albedo_color = color
		(node.get_node("Model") as MeshInstance3D).material_override = material
		_world.add_child(node)
		_caravans[id] = node
		var tag := _label(_labels, "", 13, color)
		tag.mouse_filter = Control.MOUSE_FILTER_IGNORE
		tag.add_theme_color_override("font_outline_color", BACKDROP)
		tag.add_theme_constant_override("outline_size", 6)
		_tags[id] = tag
	var node3: Node3D = _caravans[id]
	node3.visible = true
	var point := _spot_point(spot)
	var in_town: bool = spot.has("city")
	if in_town:
		# Waiting in town: stand beside the city (player to the east, rivals to the west).
		point += (Vector3(11, 0, 8) if id == "me" else Vector3(-11 - 8 * (index - 1), 0, 8)) * _km
	point.y = _terrain.height_at(point.x, point.z)
	node3.position = point
	node3.set_meta("in_town", in_town)
	node3.scale = Vector3.ONE * _km * (1.35 if meeting else 1.0)
	var tag: Label = _tags[id]
	if tag.text != text:
		tag.text = text
		tag.reset_size()
	tag.add_theme_color_override("font_color", Color("ffe08a") if meeting else color)


func _draw_journey() -> void:
	var legs: Array = _live.legs
	if legs.is_empty() or not _live.me.has("a"):
		_journey.mesh = null
		return
	var points := PackedVector3Array()
	var current: int = _live.leg_index
	for i in range(current, legs.size()):
		var leg: Dictionary = legs[i]
		var from_km: float = float(_live.me.km) if i == current else float(leg.start)
		var part := _path(leg.a, leg.b, from_km / maxf(float(leg.road_km), 0.001))
		if not points.is_empty() and not part.is_empty():
			part.remove_at(0)
		points.append_array(part)
	var width: float = RoadRibbon.STYLES[_road_style].imperial.x + 0.8
	_journey.mesh = _ribbon(points, width * _km, 0.55 * _km) if points.size() >= 2 else null


func _usable_area() -> Rect2:
	var top := _top_hud.get_rect().end.y
	var bottom := _bottom_hud.get_rect().position.y
	return Rect2(0, top, _labels.size.x, maxf(0.0, bottom - top)).grow(-8.0)


## Reserve space in order: city buttons, caravan captions, road distances.
func _pin_labels() -> void:
	var occupied: Array[Rect2] = [_view_dock.get_rect().grow(5)]
	var screen := _usable_area()
	for id in _cities:
		var button: Button = _cities[id]
		var point: Vector3 = _city_points[id] + Vector3(0, 10, 0) * _km
		var placed := false
		var shift := button.size.x * 0.45
		# North and south neighbours can have overlapping horizontal rows at the fitted zoom.
		var row := button.size.y + 4.0
		for offset in [Vector2(0, -12), Vector2(0, -15), Vector2(0, -9), Vector2(shift, -12), Vector2(-shift, -12),
				Vector2(0, row - 12), Vector2(shift, row - 12), Vector2(-shift, row - 12),
				Vector2(0, -row - 12), Vector2(shift, -row - 12), Vector2(-shift, -row - 12),
				Vector2(button.size.x * 0.65, 2), Vector2(-button.size.x * 0.65, 2)]:
			if _reserve(button, point, offset, screen, occupied):
				placed = true
				break
		button.visible = placed
	for id in _caravans:
		var caravan: Node3D = _caravans[id]
		var tag: Label = _tags[id]
		if not caravan.visible:
			tag.hide()
			continue
		var below: bool = id == "me" or caravan.get_meta("in_town", false)
		var anchor := caravan.position + (Vector3.ZERO if below else Vector3(0, 9, 0) * _km)
		tag.visible = false
		# At the northern pass both label rows can be full. Try the outer flanks last.
		for fraction in [0.0, -0.35, 0.35, -0.65, 0.65, -0.85, 0.85]:
			for dy in [16 if below else -4, 0, 32, -16, -32, 48]:
				if _reserve(tag, anchor, Vector2(fraction * tag.size.x, dy), screen, occupied):
					tag.visible = true
					break
			if tag.visible:
				break
	for i in _spans.size():
		var road: Dictionary = _span_roads[i]
		var label := _spans[i]
		var placed := false
		for share in [_span_shares[i], 0.5, 0.4, 0.6, 0.3, 0.7, 0.2, 0.8]:
			var a := _camera.unproject_position(_along(road.a, road.b, share - 0.05))
			var b := _camera.unproject_position(_along(road.a, road.b, share + 0.05))
			var side := (b - a).orthogonal().normalized()
			if side.y > 0:
				side = -side
			var point := _along(road.a, road.b, share)
			for offset in [13.0, -13.0, 23.0, -23.0, 32.0, -32.0]:
				if _reserve(label, point, side * offset, screen, occupied):
					placed = true
					break
			if placed:
				break
		label.visible = placed


func _reserve(item: Control, point: Vector3, offset: Vector2, screen: Rect2, occupied: Array[Rect2]) -> bool:
	if _camera.is_position_behind(point):
		return false
	var pos := (_camera.unproject_position(point) + offset - item.size / 2).round()
	var rect := Rect2(pos, item.size)
	if not screen.encloses(rect):
		return false
	for other in occupied:
		if other.intersects(rect):
			return false
	item.position = pos
	# 행상·거리에는 글자 외곽선도 있다. 도시 버튼끼리는 여백만 둔다.
	occupied.append(rect.grow(3 if item is Button else 5))
	return true


# ── camera ──────────────────────────────────────────────────────────────
## Fit the initial view once, after the HUD is laid out. Ground rays account for
## the perspective difference between the north and south edges of the map.
func _fit_cities() -> void:
	var first: Vector3 = _city_points.values().front()
	var bounds := Rect2(Vector2(first.x, first.z), Vector2.ZERO)
	var label_size := Vector2.ZERO
	for id in _city_points:
		var p: Vector3 = _city_points[id]
		bounds = bounds.expand(Vector2(p.x, p.z))
		var button: Button = _cities[id]
		label_size = label_size.max(button.get_combined_minimum_size())
	# The northern ridge needs a second name row above the city markers.
	var area := _usable_area().grow_individual(-label_size.x, -2.0 * label_size.y - 26.0, -label_size.x, -36.0)
	if not area.has_area() or _viewport.size.y < 2:
		return
	var north := _ground_at(area.position) - _focus
	var south := _ground_at(area.end) - _focus
	var scale_z := bounds.size.y / (south.z - north.z)
	var scale_x := bounds.size.x / (2.0 * absf(south.x))
	var distance := clampf(_distance * maxf(scale_z, scale_x), 140.0 * _km, 1100.0 * _km)
	var center := bounds.get_center()
	_focus = Vector3(center.x, 0, center.y - (north.z + south.z) * 0.5 * distance / _distance)
	_distance = distance
	_place_camera()
	_framed = true


func _place_camera() -> void:
	var pitch := deg_to_rad(PITCH_DEG)
	_camera.position = _focus + Vector3(0, sin(pitch), cos(pitch)) * _distance
	_camera.look_at(_focus, Vector3.UP)
	if _terrain:
		_terrain.set_camera_height(_camera.position.y)


func _ground_at(screen: Vector2) -> Vector3:
	var origin := _camera.project_ray_origin(screen)
	var dir := _camera.project_ray_normal(screen)
	if absf(dir.y) < 0.0001:
		return _focus
	return origin + dir * (-origin.y / dir.y)


func _realm_under(screen: Vector2) -> String:
	var origin := _camera.project_ray_origin(screen)
	var ray := _camera.project_ray_normal(screen)
	if absf(ray.y) < 0.0001:
		return ""
	var point := _ground_at(screen)
	# 나라 경계와 같은 실제 지면 높이로 광선 교점을 보정한다.
	for i in 3:
		point = origin + ray * ((_terrain.height_at(point.x, point.z) - origin.y) / ray.y)
	return _terrain.realm_at(point)


## Hit-test only on the debug keystroke, never every frame.
func debug_road_at_cursor() -> Dictionary:
	if not OS.is_debug_build() or _view == DIPLOMACY or not _usable_area().has_point(_road_cursor):
		return {}
	var found := _debug_road_surface_at_cursor()
	if not found.is_empty():
		return found
	# Keep the 10 px tolerance for narrow roads and gaps between dashes.
	var closest := 10.0
	for key: String in _road_meshes:
		var instance: MeshInstance3D = _road_meshes[key]
		if not instance.is_visible_in_tree() or instance.mesh == null:
			continue
		var points: PackedVector3Array = _roads[key].points
		var start := Vector2.INF
		for point in points:
			if _camera.is_position_behind(point):
				start = Vector2.INF
				continue
			var end := _camera.unproject_position(point)
			if start.is_finite():
				var near := Geometry2D.get_closest_point_to_segment(_road_cursor, start, end)
				var distance := _road_cursor.distance_to(near)
				if distance < closest:
					found = _roads[key].link
					closest = distance
			start = end
	return found


## At close zoom the road and its rims can extend beyond the centreline tolerance.
func _debug_road_surface_at_cursor() -> Dictionary:
	var origin := _camera.project_ray_origin(_road_cursor)
	var ray := _camera.project_ray_normal(_road_cursor)
	var closest := INF
	var found := {}
	for key: String in _road_meshes:
		var instance: MeshInstance3D = _road_meshes[key]
		if not instance.is_visible_in_tree() or instance.mesh == null:
			continue
		var inverse := instance.global_transform.affine_inverse()
		var local_origin := inverse * origin
		var local_ray := inverse.basis * ray
		if instance.get_aabb().intersects_ray(local_origin, local_ray) == null:
			continue
		var faces := instance.mesh.get_faces()
		for i in range(0, faces.size(), 3):
			var hit = Geometry3D.ray_intersects_triangle(local_origin, local_ray, faces[i], faces[i + 1], faces[i + 2])
			if hit == null:
				continue
			var point := instance.to_global(hit)
			var distance := origin.distance_squared_to(point)
			if distance < closest and _camera.is_position_in_frustum(point):
				found = _roads[key].link
				closest = distance
	return found


func _gui_input(event: InputEvent) -> void:
	if OS.is_debug_build() and event is InputEventMouseMotion:
		_road_cursor = event.position
	if event is InputEventMouseButton:
		if event.button_index == MOUSE_BUTTON_WHEEL_UP and event.pressed:
			_distance = clampf(_distance * 0.88, 140.0 * _km, 1100.0 * _km)
			_place_camera()
		elif event.button_index == MOUSE_BUTTON_WHEEL_DOWN and event.pressed:
			_distance = clampf(_distance * 1.12, 140.0 * _km, 1100.0 * _km)
			_place_camera()
		elif event.button_index == MOUSE_BUTTON_LEFT:
			if event.pressed:
				_down_at = event.position
				_dragged = false
				_drag_from = _ground_at(event.position)
			else:
				if _view == DIPLOMACY and _drag_from != null and not _dragged and _down_at.distance_to(event.position) < 5:
					_select_realm(_realm_under(event.position))
				_drag_from = null
		accept_event()
	elif event is InputEventMouseMotion and _drag_from != null:
		if _view == DIPLOMACY and not _dragged and _down_at.distance_to(event.position) < 5:
			return
		_dragged = true
		var now := _ground_at(event.position)
		var from: Vector3 = _drag_from
		_focus += from - now
		_focus.x = clampf(_focus.x, -260.0 * _km, 250.0 * _km)
		_focus.z = clampf(_focus.z, -260.0 * _km, 280.0 * _km)
		_place_camera()
		accept_event()


# ── choosing a city (same as the 2D map) ───────────────────────────────
func _set_tooltip(button: Button, city: Dictionary, route: String) -> void:
	var observed: String = city.age if city.prices == "—" else "%s\n%s" % [city.age, city.prices]
	button.tooltip_text = observed if route.is_empty() else "%s\n%s" % [route, observed]


func _refresh_hover(button: Button, id: String) -> void:
	if not preview_route.is_valid():
		return
	for city: Dictionary in _state.memory:
		if city.id == id:
			_set_tooltip(button, city, preview_route.call(id))
			return


func _choose(city: String) -> void:
	if _view == DIPLOMACY:
		_select_realm(_realms.get(city, ""))
		return
	if _state.auto_running:
		_feedback = "목적지를 바꾸려면 먼저 교역 노선을 멈추세요."
	elif _state.traveling and city == _state.destination:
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
	if _view == DIPLOMACY:
		_status.text = "외교  ·  기준이 될 나라를 선택하세요" if _selected_realm.is_empty() else "외교  ·  %s 기준    |    적 %d개국    ·    동맹 %d개국" % [_relations.name, _relations.enemies.size(), _relations.allies.size()]
		return
	if _state.is_empty():
		return
	_status.text = _state.place
	if _state.traveling:
		_status.text = "%s  |  %s일 남음" % [_state.journey_text, _state.remaining_text]
	if not _feedback.is_empty():
		_status.text += "    |    " + _feedback


func _panel() -> PanelContainer:
	var panel := PanelContainer.new()
	var style := StyleBoxFlat.new()
	style.bg_color = Color(0.06, 0.11, 0.1, 0.86)
	style.set_corner_radius_all(8)
	style.set_content_margin_all(10)
	panel.add_theme_stylebox_override("panel", style)
	return panel


func _button(parent: Node, text: String, width: int) -> Button:
	var button := Button.new()
	button.text = text
	button.custom_minimum_size = Vector2(width, 34)
	button.add_theme_font_size_override("font_size", 14)
	parent.add_child(button)
	return button


func _label(parent: Node, text: String, font_size: int, color: Color) -> Label:
	var item := Label.new()
	item.text = text
	item.add_theme_font_size_override("font_size", font_size)
	item.add_theme_color_override("font_color", color)
	parent.add_child(item)
	return item
