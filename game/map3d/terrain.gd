extends Node3D
## 정점은 +X 동쪽, +Z 남쪽. 모든 조각이 경계의 같은 r16 표본을 읽는다.

const ROOT := "res://map3d/terrain/"
const LAND := preload("res://map3d/terrain.gdshader")
const STEP := 2  # 로컬 격자 2칸(4표본). 월드 간격은 STEP × km_per_unit.
const FAR_HEIGHT := 600.0
const PROP_COLORS := [
	{"tree": "a1b984", "peak": "dfcfaa", "rock": "c8ab79"},
	{"tree": "30704a", "peak": "a6846a", "rock": "916838"},
	{"tree": "658772", "peak": "e3dcc8", "rock": "907665"},
]

@export var tree_models: Array[Mesh] = []
@export var peak_models: Array[Mesh] = []
@export var rock_models: Array[Mesh] = []

var km_per_unit: float
var _origin: Vector2i
var _size: Vector2i
var _density: int
var _chunk: int
var _bytes: PackedByteArray
var _material := ShaderMaterial.new()
var _tints: Dictionary = {}
var _countries: Image
var _realm_ids := {}
var _relations := Image.create(256, 1, false, Image.FORMAT_RGB8)
var _relation_texture: ImageTexture


func _ready() -> void:
	var layout: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(ROOT + "layout.json"))
	# R16과 셰이더는 시안의 정수 격자를 유지한다. Node3D 변환은 한 번만 적용한다.
	km_per_unit = layout.scale
	scale = Vector3.ONE * km_per_unit
	_origin = Vector2i(roundi(layout.origin[0] / km_per_unit), roundi(layout.origin[1] / km_per_unit))
	_size = Vector2i(int(layout.samples[0]), int(layout.samples[1]))
	_density = roundi(layout.density * km_per_unit)
	_chunk = roundi(layout.chunk / km_per_unit)
	_bytes = FileAccess.get_file_as_bytes(ROOT + "heights.r16")
	assert(_bytes.size() == _size.x * _size.y * 2)
	_material.shader = LAND
	_material.set_shader_parameter("origin_km", Vector2(_origin))
	_material.set_shader_parameter("density", float(_density))
	_material.set_shader_parameter("biomes", _mask("biomes.png"))
	var mask := _mask("borders.png")
	_material.set_shader_parameter("borders", mask)
	_countries = mask.get_image()
	for key: String in layout.realms:
		_realm_ids[int(key)] = layout.realms[key]
	_relation_texture = ImageTexture.create_from_image(_relations)
	_material.set_shader_parameter("relations", _relation_texture)
	var palette := Image.create(256, 1, false, Image.FORMAT_RGB8)
	var political := Image.create(256, 1, false, Image.FORMAT_RGB8)
	for key: String in layout.colors:
		var base := Color.from_string(layout.colors[key], Color.MAGENTA)
		palette.set_pixel(int(key), 0, base)
		# 기존 정치 잉크 변환은 별도 지정색이 없는 나라에만 적용한다.
		var ink := (base * 1.7 + Color(0.03, 0.03, 0.03)).clamp()
		if layout.political_colors.has(key):
			ink = Color.from_string(layout.political_colors[key], Color.MAGENTA)
		political.set_pixel(int(key), 0, ink)
	_material.set_shader_parameter("country_colors", ImageTexture.create_from_image(palette))
	_material.set_shader_parameter("political_colors", ImageTexture.create_from_image(political))
	_build_land()
	_build_props()
	set_appearance(3, true)


func _mask(filename: String) -> ImageTexture:
	# ID 텍스처에는 색 공간 변환·압축·밉맵을 적용하지 않는다.
	var image := Image.new()
	var error := image.load_png_from_buffer(FileAccess.get_file_as_bytes(ROOT + filename))
	assert(error == OK and image.get_size() == _size)
	return ImageTexture.create_from_image(image)


func realm_at(point: Vector3) -> String:
	var local := Vector2(point.x, point.z) / km_per_unit
	var sample_at := Vector2i(((local - Vector2(_origin)) * _density).round())
	if not Rect2i(Vector2i.ZERO, _size).has_point(sample_at):
		return ""
	return _realm_ids.get(_countries.get_pixelv(sample_at).r8, "")


func set_relations(enabled: bool, selected: String, data: Dictionary) -> void:
	_material.set_shader_parameter("diplomacy", enabled)
	if not enabled:
		return
	_relations.fill(Color.BLACK)
	if not selected.is_empty():
		for id: int in _realm_ids:
			var realm: String = _realm_ids[id]
			if realm == selected:
				_relations.set_pixel(id, 0, Color.GREEN)
			elif data.enemies.has(realm):
				_relations.set_pixel(id, 0, Color.RED)
			elif data.allies.has(realm):
				_relations.set_pixel(id, 0, Color.BLUE)
	_relation_texture.update(_relations)


func _sample(x: int, z: int) -> float:
	var index := ((z - _origin.y) * _size.x + x - _origin.x) * _density
	return _bytes.decode_u16(index * 2) / 10000.0 - 0.5


func height_at(x: float, z: float) -> float:
	return _local_height(x / km_per_unit, z / km_per_unit) * km_per_unit


func _local_height(x: float, z: float) -> float:
	# 그려진 두 삼각형의 대각선을 기준으로 보간한다. 산비탈의 소품도 지면에 선다.
	var x0 := floori((x - _origin.x) / STEP) * STEP + _origin.x
	var z0 := floori((z - _origin.y) / STEP) * STEP + _origin.y
	if x0 < _origin.x or z0 < _origin.y or (x0+STEP-_origin.x)*_density >= _size.x or (z0+STEP-_origin.y)*_density >= _size.y:
		return -0.5
	var u := (x - x0) / STEP
	var v := (z - z0) / STEP
	var b := _sample(x0 + STEP, z0)
	var c := _sample(x0, z0 + STEP)
	if u + v <= 1.0:
		return _sample(x0, z0) * (1.0-u-v) + b*u + c*v
	return _sample(x0 + STEP, z0 + STEP) * (u+v-1.0) + b*(1.0-v) + c*(1.0-u)


func _build_land() -> void:
	var side := floori(float(_chunk) / STEP) + 1
	var indices := PackedInt32Array()
	for j in range(side - 1):
		for i in range(side - 1):
			var a := j * side + i
			indices.append_array(PackedInt32Array([a, a+1, a+side, a+1, a+side+1, a+side]))
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_INDEX] = indices
	var extent := (_size - Vector2i.ONE) / _density
	_build_sea(Vector2(_origin), Vector2(_origin + extent))
	for z in range(_origin.y, _origin.y + extent.y, _chunk):
		for x in range(_origin.x, _origin.x + extent.x, _chunk):
			var vertices := PackedVector3Array()
			vertices.resize(side * side)
			for j in side:
				for i in side:
					var px: int = x + i * STEP
					var pz: int = z + j * STEP
					vertices[j * side + i] = Vector3(px, _sample(px, pz), pz)
			arrays[Mesh.ARRAY_VERTEX] = vertices
			var mesh := ArrayMesh.new()
			mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
			var piece := MeshInstance3D.new()
			piece.mesh = mesh
			piece.material_override = _material
			piece.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			$Chunks.add_child(piece)


## 높이맵 외곽은 전부 바다다. 같은 재질과 높이로 네 변을 카메라 원경 밖까지
## 잇는다. 마스크는 가장자리 표본으로 고정되고 파도는 월드 좌표를 계속 쓴다.
func _build_sea(lo: Vector2, hi: Vector2) -> void:
	var vertices := PackedVector3Array()
	var indices := PackedInt32Array()
	for ring in [Rect2(lo, hi - lo), Rect2(lo, hi - lo).grow(5000.0)]:
		var a: Vector2 = ring.position
		var b: Vector2 = ring.end
		for point: Vector2 in [a, Vector2(b.x, a.y), b, Vector2(a.x, b.y)]:
			vertices.append(Vector3(point.x, -0.5, point.y))
	for i in 4:
		var j := (i + 1) % 4
		indices.append_array(PackedInt32Array([i, i+4, j, j, i+4, j+4]))
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = vertices
	arrays[Mesh.ARRAY_INDEX] = indices
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var ocean := MeshInstance3D.new()
	ocean.name = "OpenSea"
	ocean.mesh = mesh
	ocean.material_override = _material
	ocean.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(ocean)


func _placeholder(kind: String, variant: int) -> Mesh:
	var mesh: PrimitiveMesh
	if kind == "rock":
		var block := BoxMesh.new()
		block.size = Vector3(2.4, 1.7, 1.5) if variant == 0 else Vector3(1.6, 1.2, 2.2)
		mesh = block
	else:
		var cone := CylinderMesh.new()
		cone.top_radius = 0.0
		cone.rings = 0
		cone.radial_segments = 4 if kind == "peak" else 7
		cone.bottom_radius = (3.4 if kind == "peak" else 1.75) * (1.0 + 0.12 * variant)
		cone.height = (7.0 if kind == "peak" else 4.8) * (1.0 - 0.24 * variant)
		mesh = cone
	var tint := StandardMaterial3D.new()
	mesh.material = tint
	_tints[tint] = kind
	return mesh


func _build_props() -> void:
	var positions: Array = JSON.parse_string(FileAccess.get_file_as_string(ROOT + "props.json"))
	var groups := {"tree": [], "peak": [], "rock": []}
	for item: Array in positions:
		groups[item[2]].append(item)
	var models := {"tree": tree_models, "peak": peak_models, "rock": rock_models}
	for kind: String in groups:
		var shapes: Array = models[kind]
		if shapes.is_empty():
			shapes = [_placeholder(kind, 0), _placeholder(kind, 1)]
		assert(shapes.size() <= 4)
		var sites: Array = groups[kind]
		for variant in shapes.size():
			var subset := sites.slice(variant, sites.size(), shapes.size())
			if not subset.is_empty():
				_batch(kind, variant, shapes[variant], subset)


func _batch(kind: String, variant: int, shape: Mesh, sites: Array) -> void:
	var batch := MultiMesh.new()
	batch.transform_format = MultiMesh.TRANSFORM_3D
	batch.mesh = shape
	batch.instance_count = sites.size()
	var foot := shape.get_aabb().position.y
	for i in sites.size():
		var site: Array = sites[i]
		var x := float(site[0]) / km_per_unit
		var z := float(site[1]) / km_per_unit
		var size_factor := float(site[4])
		var basis := Basis(Vector3.UP, float(site[3])).scaled(Vector3.ONE * size_factor)
		var pos := Vector3(x, _local_height(x, z) - foot * size_factor, z)
		batch.set_instance_transform(i, Transform3D(basis, pos))
	var node := MultiMeshInstance3D.new()
	node.name = "%s_%d" % [kind, variant]
	node.multimesh = batch
	node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	$Props.add_child(node)


func set_camera_height(height: float) -> void:
	for node: MultiMeshInstance3D in $Props.get_children():
		var batch := node.multimesh
		batch.visible_instance_count = ceili(batch.instance_count * 0.25) if height >= FAR_HEIGHT * km_per_unit else batch.instance_count


func set_appearance(style: int, regions: bool) -> void:
	_material.set_shader_parameter("map_style", style)
	_material.set_shader_parameter("show_regions", regions)
	for material: StandardMaterial3D in _tints:
		material.albedo_color = Color.from_string(PROP_COLORS[style - 1][_tints[material]], Color.MAGENTA)
