extends RefCounted
## R1 시안. Vector2(테두리를 포함한 전체 폭, 한쪽 테두리 폭). 단위는 지도의 시안 한 칸.
## 등급에 따라 지형색을 바꾸지 않는다. 색은 MeshInstance의 재질에서만 정한다.
const STYLES := [
	{"none": Vector2(1.0, 0), "dirt": Vector2(1.8, 0), "gravel": Vector2(2.8, 0.25),
		"paved": Vector2(3.8, 0.50), "imperial": Vector2(5.2, 0.95)},
	{"none": Vector2(1.25, 0), "dirt": Vector2(2.4, 0), "gravel": Vector2(3.6, 0.40),
		"paved": Vector2(5.0, 0.75), "imperial": Vector2(6.8, 1.40)},
	{"none": Vector2(1.5, 0), "dirt": Vector2(2.8, 0), "gravel": Vector2(4.4, 0.60),
		"paved": Vector2(6.4, 1.00), "imperial": Vector2(8.6, 1.80)},
]
const RIM := Color(0.32, 0.32, 0.32)
const EPS := 0.0001  # 월드 좌표의 float32 반올림 오차 (km)


## 한 메시 안에서 좌우 테두리와 노면을 잇는다. 겹친 면의 깊이 충돌 없이 굽이에서도 이어진다.
static func build(points: PackedVector3Array, widths: Vector2, double_rim: bool, terrain: Node3D) -> Mesh:
	var half_width := widths.x * 0.5
	var edge := widths.y
	var offsets := [-half_width, half_width]
	if edge > 0:
		var inner := half_width - edge
		offsets = [-half_width, -inner, inner, half_width]
		if double_rim:
			offsets = [-half_width, -inner - edge * 0.40, -inner - edge * 0.20, -inner,
				inner, inner + edge * 0.20, inner + edge * 0.40, half_width]
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	# MapView가 이동용으로 끼워 넣은 직선 표본은 이음매가 아니다. 굽이의 안쪽
	# 모서리가 바로 옆 표본을 지나도, 실제 두 굽이 사이의 띠는 접히지 않는다.
	var line := _corners(points)
	var previous := PackedVector2Array()
	for i in line.size():
		var p := line[i]
		var before := line[maxi(i - 1, 0)].direction_to(p).orthogonal()
		var after := p.direction_to(line[mini(i + 1, line.size() - 1)]).orthogonal()
		var side := (before + after).normalized()
		side /= maxf(0.7, side.dot(after if i + 1 < line.size() else before))
		var row := PackedVector2Array()
		for offset: float in offsets:
			row.append(p + side * offset)
		if i > 0:
			for j in range(1, row.size()):
				st.set_color(RIM if edge > 0 and j % 2 == 1 else Color.WHITE)
				var band := PackedVector2Array([previous[j-1], row[j-1], row[j], previous[j]])
				_band(st, band, terrain)
		previous = row
	st.index()
	return st.commit()


static func _corners(points: PackedVector3Array) -> PackedVector2Array:
	var line := PackedVector2Array()
	for v in points:
		var p := Vector2(v.x, v.z)
		if line.size() >= 2:
			var nearest := Geometry2D.get_closest_point_to_segment(line[-1], line[-2], p)
			if nearest.distance_to(line[-1]) < EPS:
				line[-1] = p
				continue
		line.append(p)
	return line


## terrain.gd의 각 셀은 x+z가 일정한 대각선으로 갈린다. 같은 세 방향으로
## 띠를 자르면 각 볼록 조각이 지면 삼각형 하나 안에 있어 내부도 같은 높이 차를 유지한다.
static func _band(st: SurfaceTool, band: PackedVector2Array, terrain: Node3D) -> void:
	var km: float = terrain.km_per_unit
	var origin := Vector2(terrain._origin) * km
	var step: float = terrain.STEP * km
	var pieces: Array[PackedVector2Array] = [band]
	for axis: Vector2 in [Vector2.RIGHT, Vector2.DOWN, Vector2.ONE]:
		var slices: Array[PackedVector2Array] = []
		for polygon in pieces:
			_slice(polygon, axis, axis.dot(origin), step, slices)
		pieces = slices
	for polygon in pieces:
		var vertices := PackedVector3Array()
		for p in polygon:
			vertices.append(Vector3(p.x, terrain.height_at(p.x, p.y) + 0.14 * km, p.y))
		for i in range(2, vertices.size()):
			st.add_vertex(vertices[0])
			st.add_vertex(vertices[i - 1])
			st.add_vertex(vertices[i])


## 격자선과 만날 때마다 한쪽을 완성하고 남은 쪽만 다시 자른다. 꼭짓점 순서는 그대로 둔다.
static func _slice(polygon: PackedVector2Array, axis: Vector2, origin: float, step: float,
		out: Array[PackedVector2Array]) -> void:
	var low := INF
	var high := -INF
	for p in polygon:
		var at := axis.dot(p)
		low = minf(low, at)
		high = maxf(high, at)
	var cut := origin + (floorf((low + EPS - origin) / step) + 1.0) * step
	while cut < high - EPS:
		var left := PackedVector2Array()
		var right := PackedVector2Array()
		var a := polygon[-1]
		var da := axis.dot(a) - cut
		for b in polygon:
			var db := axis.dot(b) - cut
			if (da < -EPS and db > EPS) or (db < -EPS and da > EPS):
				# 양쪽 띠에서 공유하는 변은 같은 방향으로 보간해 이음새까지 일치시킨다.
				var cross := a.lerp(b, da / (da - db)) if da < 0 else b.lerp(a, db / (db - da))
				left.append(cross)
				right.append(cross)
			if db <= EPS:
				left.append(b)
			if db >= -EPS:
				right.append(b)
			a = b
			da = db
		out.append(left)
		polygon = right
		cut += step
	out.append(polygon)
