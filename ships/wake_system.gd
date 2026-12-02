class_name WakeSystem
extends Node3D
## Renders every ship's wake top-down into one texture around the camera focus. The ocean shader
## samples it as foam (R = foam, G = churned centre). One draw per ship, so cost scales gently with
## fleet size and is independent of the ocean resolution.

const WAKE_LAYER := 20
const KELVIN_TAN := 0.3536  # tan(19.47 deg)

@export var texture_size := 1024
@export var ocean: Ocean

var ships: Array[Ship] = []
var focus := Vector3.ZERO
var coverage := 2000.0

var _viewport := SubViewport.new()
var _cam := Camera3D.new()
var _meshes := {}
var _mat := ShaderMaterial.new()


func _ready() -> void:
	_viewport.size = Vector2i(texture_size, texture_size)
	_viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	_viewport.transparent_bg = false
	_viewport.msaa_3d = Viewport.MSAA_DISABLED
	_viewport.positional_shadow_atlas_size = 0
	add_child(_viewport)

	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color.BLACK
	env.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	env.ambient_light_source = Environment.AMBIENT_SOURCE_DISABLED
	_cam.environment = env
	_cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	_cam.cull_mask = 1 << (WAKE_LAYER - 1)
	_cam.near = 1.0
	_cam.far = 2000.0
	_cam.rotation = Vector3(-PI * 0.5, 0.0, 0.0)
	_viewport.add_child(_cam)

	var sh := Shader.new()
	sh.code = """
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;
void fragment() {
	ALBEDO = COLOR.rgb;
}
"""
	_mat.shader = sh
	if ocean:
		ocean.material.set_shader_parameter("wake_tex", _viewport.get_texture())


func add_ship(ship: Ship) -> void:
	ships.append(ship)
	var mi := MeshInstance3D.new()
	mi.mesh = ImmediateMesh.new()
	mi.layers = 1 << (WAKE_LAYER - 1)
	mi.material_override = _mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.custom_aabb = AABB(Vector3(-1e5, -10, -1e5), Vector3(2e5, 20, 2e5))
	mi.top_level = true
	add_child(mi)
	_meshes[ship] = mi


func _process(_delta: float) -> void:
	var texel := coverage / texture_size
	var center := Vector3(snappedf(focus.x, texel), 500.0, snappedf(focus.z, texel))
	_cam.size = coverage
	_cam.global_position = center
	if ocean:
		ocean.material.set_shader_parameter("wake_rect", Vector4(center.x - coverage * 0.5, center.z - coverage * 0.5, coverage, coverage))
	for ship in ships:
		_rebuild(ship)


func _rebuild(ship: Ship) -> void:
	var im: ImmediateMesh = _meshes[ship].mesh
	im.clear_surfaces()
	var trail := ship.trail
	if trail.size() < 2:
		return
	var now := ship._time
	var stern_to_bow := ship.length * 0.9
	im.surface_begin(Mesh.PRIMITIVE_TRIANGLES)
	# Connect the newest trail point to the live stern position so the wake never detaches.
	var pts: Array = [{"p": ship.global_position - ship.forward() * ship.length * 0.45, "side": ship.forward().cross(Vector3.UP).normalized(), "t": now}]
	pts.append_array(trail)
	for i in pts.size() - 1:
		var a: Dictionary = pts[i]
		var b: Dictionary = pts[i + 1]
		var age_a: float = now - a.t
		var age_b: float = now - b.t
		# Turbulent centre strip.
		var wa := ship.beam * 0.42 + age_a * 0.55
		var wb := ship.beam * 0.42 + age_b * 0.55
		var ca := Color(0.8 * exp(-age_a / 40.0), exp(-age_a / 9.0), 0.0)
		var cb := Color(0.8 * exp(-age_b / 40.0), exp(-age_b / 9.0), 0.0)
		_strip(im, a.p, a.side, 0.0, wa, ca, b.p, b.side, 0.0, wb, cb)
		# Kelvin arms.
		var da: float = age_a * ship.speed + stern_to_bow
		var db: float = age_b * ship.speed + stern_to_bow
		var arm_a := Color(0.65 * exp(-age_a / 30.0), 0.0, 0.0)
		var arm_b := Color(0.65 * exp(-age_b / 30.0), 0.0, 0.0)
		for sgn in [-1.0, 1.0]:
			_strip(im, a.p, a.side, sgn * da * KELVIN_TAN, 4.0 + da * 0.05, arm_a,
				b.p, b.side, sgn * db * KELVIN_TAN, 4.0 + db * 0.05, arm_b)
	# Bow wave: two foam wedges peeling off the bow along the hull.
	var f := ship.forward()
	var s := f.cross(Vector3.UP).normalized()
	var bow := ship.global_position + f * ship.length * 0.5
	bow.y = 0.0
	for sgn in [-1.0, 1.0]:
		var mid: Vector3 = bow - f * ship.length * 0.3 + s * sgn * (ship.beam * 0.5 + 3.0)
		var aft: Vector3 = bow - f * stern_to_bow + s * sgn * (ship.beam * 0.5 + stern_to_bow * KELVIN_TAN * 0.6)
		_strip(im, bow, s, 0.0, 2.0, Color(1.0, 0.6, 0.0), mid, s, 0.0, 4.5, Color(0.9, 0.3, 0.0))
		_strip(im, mid, s, 0.0, 4.5, Color(0.9, 0.3, 0.0), aft, s, 0.0, 6.0, Color(0.5, 0.0, 0.0))
	im.surface_end()


## One soft-edged segment: 3 vertices across (edge, centre, edge) with zero intensity at the edges.
func _strip(im: ImmediateMesh, pa: Vector3, sa: Vector3, oa: float, wa: float, ca: Color,
		pb: Vector3, sb: Vector3, ob: float, wb: float, cb: Color) -> void:
	var a0 := pa + sa * (oa - wa)
	var a1 := pa + sa * oa
	var a2 := pa + sa * (oa + wa)
	var b0 := pb + sb * (ob - wb)
	var b1 := pb + sb * ob
	var b2 := pb + sb * (ob + wb)
	var z := Color(0, 0, 0)
	_tri(im, a0, z, a1, ca, b1, cb)
	_tri(im, a0, z, b1, cb, b0, z)
	_tri(im, a1, ca, a2, z, b2, z)
	_tri(im, a1, ca, b2, z, b1, cb)


func _tri(im: ImmediateMesh, p0: Vector3, c0: Color, p1: Vector3, c1: Color, p2: Vector3, c2: Color) -> void:
	im.surface_set_color(c0); im.surface_add_vertex(p0)
	im.surface_set_color(c1); im.surface_add_vertex(p1)
	im.surface_set_color(c2); im.surface_add_vertex(p2)
