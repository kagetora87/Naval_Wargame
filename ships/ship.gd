class_name Ship
extends Node3D
## Placeholder warship for the ocean prototype: procedural hull, steady course, buoyancy from the
## ocean readback, and a recorded trail for the wake system. Real hulls will come from Blender.

@export var length := 150.0
@export var beam := 20.0
@export var draft := 7.0
@export var speed := 11.0          # m/s (~21 kn)
@export var heading_deg := 0.0     # 0 = -Z (north), clockwise
@export var hull_color := Color(0.36, 0.38, 0.41)

var ocean: Ocean
var islands: Islands
var trail: Array = []              # [{p: Vector3, side: Vector3, t: float}], newest first
var _time := 0.0
var _last_drop := Vector3.INF
var _heave := 0.0
var _pitch := 0.0
var _roll := 0.0
var _visual: Node3D

const TRAIL_SPACING := 6.0
const TRAIL_LIFETIME := 100.0


func _ready() -> void:
	_visual = Node3D.new()
	add_child(_visual)
	_build_visual()
	rotation.y = -deg_to_rad(heading_deg)


func forward() -> Vector3:
	return -global_transform.basis.z


func prewarm(seconds: float) -> void:
	var fwd := forward()
	var side := fwd.cross(Vector3.UP).normalized()
	var t := -seconds
	while t < 0.0:
		var p := global_position + fwd * (t * speed) - fwd * length * 0.45
		trail.push_front({"p": Vector3(p.x, 0.0, p.z), "side": side, "t": t})
		t += TRAIL_SPACING / speed
	_last_drop = trail[0].p


func _process(delta: float) -> void:
	_time += delta
	_steer(delta)
	global_position += forward() * speed * delta
	global_position.y = 0.0
	_update_trail()
	_update_buoyancy(delta)


func _steer(delta: float) -> void:
	if islands == null:
		return
	var ahead := global_position + forward() * 700.0
	if islands.height_at(Vector2(ahead.x, ahead.z)) > -6.0:
		rotation.y += delta * 0.08


func _update_trail() -> void:
	var stern := global_position - forward() * length * 0.45
	stern.y = 0.0
	if _last_drop == Vector3.INF or stern.distance_to(_last_drop) >= TRAIL_SPACING:
		trail.push_front({"p": stern, "side": forward().cross(Vector3.UP).normalized(), "t": _time})
		_last_drop = stern
	while trail.size() > 2 and _time - trail[-1].t > TRAIL_LIFETIME:
		trail.pop_back()


func _update_buoyancy(delta: float) -> void:
	if ocean == null:
		return
	var f := forward()
	var s := f.cross(Vector3.UP).normalized()
	var p := global_position
	var bow := ocean.height_at(Vector2(p.x, p.z) + Vector2(f.x, f.z) * length * 0.35)
	var stern := ocean.height_at(Vector2(p.x, p.z) - Vector2(f.x, f.z) * length * 0.35)
	var port := ocean.height_at(Vector2(p.x, p.z) - Vector2(s.x, s.z) * beam * 0.45)
	var stbd := ocean.height_at(Vector2(p.x, p.z) + Vector2(s.x, s.z) * beam * 0.45)
	var heave := (bow + stern + port + stbd) * 0.25
	# A large hull averages the waves: damp the response.
	var k := 1.0 - exp(-delta * 1.5)
	_heave = lerpf(_heave, heave * 0.8, k)
	_pitch = lerpf(_pitch, atan2(bow - stern, length * 0.7) * 0.7, k)
	_roll = lerpf(_roll, atan2(stbd - port, beam * 0.9) * 0.35 + sin(_time * 0.55) * 0.01, k)
	_visual.position.y = _heave
	_visual.rotation = Vector3(_pitch, 0.0, _roll)


# --- placeholder geometry -------------------------------------------------------------------

func _half_beam(t: float) -> float:
	var bow_taper := 1.0 - pow(maxf(t - 0.5, 0.0) / 0.5, 1.7)
	var stern_cut := 0.86 + 0.14 * smoothstep(0.0, 0.25, t)
	return beam * 0.5 * bow_taper * stern_cut


func _build_visual() -> void:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var stations := 40
	var ring := 10
	var rings: Array = []
	for i in stations + 1:
		var t := float(i) / stations
		var z := lerpf(length * 0.5, -length * 0.5, t)  # stern at +Z, bow at -Z
		var hb := maxf(_half_beam(t), 0.15)
		var deck := 5.5 + 3.0 * smoothstep(0.6, 1.0, t)
		var keel := -draft * (1.0 - 0.6 * smoothstep(0.85, 1.0, t)) * (0.75 + 0.25 * smoothstep(0.0, 0.2, t))
		var pts: Array = []
		for j in ring + 1:
			var a := float(j) / ring  # 0 = deck edge, 1 = keel
			var y := lerpf(deck, keel, a)
			var depth_frac := clampf(-y / maxf(-keel, 0.1), 0.0, 1.0)
			var w := hb * (1.0 - 0.75 * pow(depth_frac, 2.2)) * (1.0 + 0.06 * (1.0 - a))
			pts.append(Vector3(w, y, z))
		rings.append(pts)
	for i in stations:
		for j in ring:
			for sgn in [1.0, -1.0]:
				var a: Vector3 = rings[i][j] * Vector3(sgn, 1, 1)
				var b: Vector3 = rings[i + 1][j] * Vector3(sgn, 1, 1)
				var c: Vector3 = rings[i][j + 1] * Vector3(sgn, 1, 1)
				var d: Vector3 = rings[i + 1][j + 1] * Vector3(sgn, 1, 1)
				if sgn > 0:
					st.add_vertex(a); st.add_vertex(b); st.add_vertex(d)
					st.add_vertex(a); st.add_vertex(d); st.add_vertex(c)
				else:
					st.add_vertex(a); st.add_vertex(d); st.add_vertex(b)
					st.add_vertex(a); st.add_vertex(c); st.add_vertex(d)
	# Deck and transom.
	for i in stations:
		var a: Vector3 = rings[i][0]
		var b: Vector3 = rings[i + 1][0]
		var am := a * Vector3(-1, 1, 1)
		var bm := b * Vector3(-1, 1, 1)
		st.add_vertex(a); st.add_vertex(am); st.add_vertex(bm)
		st.add_vertex(a); st.add_vertex(bm); st.add_vertex(b)
	for j in ring:
		var a: Vector3 = rings[0][j]
		var c: Vector3 = rings[0][j + 1]
		st.add_vertex(a); st.add_vertex(c); st.add_vertex(c * Vector3(-1, 1, 1))
		st.add_vertex(a); st.add_vertex(c * Vector3(-1, 1, 1)); st.add_vertex(a * Vector3(-1, 1, 1))
	st.generate_normals()
	var hull := MeshInstance3D.new()
	hull.mesh = st.commit()
	var mat := StandardMaterial3D.new()
	mat.albedo_color = hull_color
	mat.roughness = 0.7
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	hull.material_override = mat
	_visual.add_child(hull)

	var deck_mat := StandardMaterial3D.new()
	deck_mat.albedo_color = hull_color.darkened(0.12)
	deck_mat.roughness = 0.8
	deck_mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	# Stealth-style superstructure blocks and mast (placeholders).
	_add_block(Vector3(0, 9.5, -8), Vector3(beam * 0.62, 8.0, length * 0.22), deck_mat, 0.75)
	_add_block(Vector3(0, 15.5, -14), Vector3(beam * 0.45, 5.0, length * 0.1), deck_mat, 0.7)
	_add_block(Vector3(0, 9.0, 30), Vector3(beam * 0.55, 6.0, length * 0.16), deck_mat, 0.8)
	_add_block(Vector3(0, 22.0, -10), Vector3(2.5, 14.0, 3.0), deck_mat, 0.4)
	_add_block(Vector3(0, 7.2, -48), Vector3(4.0, 3.0, 6.0), deck_mat, 0.8)


func _add_block(center: Vector3, size: Vector3, mat: Material, top_scale: float) -> void:
	# Tapered box: sloped sides like modern low-RCS superstructures.
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var h := size * 0.5
	var b := [Vector3(-h.x, -h.y, -h.z), Vector3(h.x, -h.y, -h.z), Vector3(h.x, -h.y, h.z), Vector3(-h.x, -h.y, h.z)]
	var t := []
	for v: Vector3 in b:
		t.append(Vector3(v.x * top_scale, h.y, v.z * lerpf(1.0, top_scale, 0.5)))
	for i in 4:
		var j := (i + 1) % 4
		st.add_vertex(b[i]); st.add_vertex(t[i]); st.add_vertex(t[j])
		st.add_vertex(b[i]); st.add_vertex(t[j]); st.add_vertex(b[j])
	st.add_vertex(t[0]); st.add_vertex(t[3]); st.add_vertex(t[2])
	st.add_vertex(t[0]); st.add_vertex(t[2]); st.add_vertex(t[1])
	st.generate_normals()
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	mi.material_override = mat
	mi.position = center
	_visual.add_child(mi)
