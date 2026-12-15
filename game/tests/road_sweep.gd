extends "res://tests/road_bends.gd"
## Supplemental mesh scan, offscreen only, not a timed benchmark.
const Ribbon := preload("res://map3d/road_ribbon.gd")

func _play() -> void:
	var ui: Control = load("res://main.tscn").instantiate()
	var bridge := ui.get_node("EconomyBridge")
	bridge.set("UseSave", false)
	root.add_child(ui)
	bridge.call("SetSpeed", 0)
	for i in 4: await process_frame
	await _key(KEY_M)
	for i in 4: await process_frame
	var map: Control = ui.get("_map")
	var terrain: Node3D = map.get("_terrain")
	var roads: Array = map.get("_road_list")
	var failures := 0
	var combos := 0
	for tier: String in ["dirt", "gravel", "paved", "imperial"]:
		for style in 3:
			var min_height := INF
			var inverted := 0
			var worst := ""
			var count := 0
			for link: Dictionary in roads:
				var key: String = link.a + "|" + link.b
				var w: Vector2 = Ribbon.STYLES[style][tier] * float(map.get("_km"))
				var mesh := Ribbon.build(map.get("_roads")[key].points, w, tier == "imperial", terrain)
				var verts := mesh.get_faces()
				if verts.is_empty(): return _fail("empty mesh " + key)
				var folded := 0
				for i in range(0, verts.size(), 3):
					var a := verts[i]
					var b := verts[i+1]
					var c := verts[i+2]
					if (b-a).cross(c-a).y <= 0.0: folded += 1
					for p: Vector3 in [a,b,c,(a+b)*0.5,(b+c)*0.5,(c+a)*0.5,(a+b+c)/3.0,a*0.6+b*0.2+c*0.2,a*0.2+b*0.6+c*0.2,a*0.2+b*0.2+c*0.6]:
						var h: float = p.y - terrain.height_at(p.x,p.z)
						if h < min_height:
							min_height = h
							worst = key + " " + str(p)
				if folded: print("FOLD ", key, " count=", folded)
				inverted += folded
				count += 1
			print("tier=",tier," style=",style+1," pairs=",count," reversed=",inverted," min_clearance=",min_height," worst=",worst)
			if count != 67 or inverted != 0 or min_height <= 0.0: failures += 1
			combos += count
			await process_frame
	if failures: return _fail("Invalid ribbon geometry in %d groups" % failures)
	print("PASS R1 ribbon sweep: ", combos, " grade/style/link combinations; 10 samples per triangle")
	quit()
