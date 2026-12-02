class_name Ocean
extends Node3D
## Ocean surface node. Owns the FFT simulation, a camera-following LOD grid, and the material.
## The grid is one connected mesh (no cracks) whose cell size grows exponentially from the centre,
## snapped to world space so near vertices do not swim. Its base cell size doubles with camera height
## so the same mesh covers close-up to strategic zoom.

@export var camera: Camera3D
@export var sun: DirectionalLight3D
@export var half_cells := 256
@export var growth := 0.022
@export var base_cell := 0.5
@export var horizon_distance := 120000.0

var fft := OceanFFT.new()
var material := ShaderMaterial.new()
var _mesh_instance := MeshInstance3D.new()
var _readback_timer := 0.0


func _ready() -> void:
	material.shader = preload("res://ocean/ocean_surface.gdshader")
	material.render_priority = -1
	_mesh_instance.mesh = _build_grid()
	_mesh_instance.material_override = material
	_mesh_instance.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_mesh_instance.custom_aabb = AABB(Vector3(-1e6, -50, -1e6), Vector3(2e6, 100, 2e6))
	_mesh_instance.top_level = true
	add_child(_mesh_instance)

	fft.initialize()
	material.set_shader_parameter("disp_tex", fft.displacement_texture)
	material.set_shader_parameter("deriv_tex", fft.derivative_texture)
	material.set_shader_parameter("tile_sizes", fft.tile_sizes)
	material.set_shader_parameter("fft_size", float(OceanFFT.SIZE))
	material.set_shader_parameter("foam_pattern", _make_foam_texture())
	material.set_shader_parameter("detail_normal", _make_detail_normal())


func _exit_tree() -> void:
	fft.free_resources()


func _process(delta: float) -> void:
	fft.update(delta)
	_readback_timer -= delta
	if _readback_timer <= 0.0:
		_readback_timer = 0.1
		fft.request_readback()
	if camera:
		_follow_camera()
	if sun:
		material.set_shader_parameter("sun_direction", sun.global_transform.basis.z.normalized())
		material.set_shader_parameter("sun_color", sun.light_color * sun.light_energy)


func _follow_camera() -> void:
	var cam_pos := camera.global_position
	var height := maxf(absf(cam_pos.y), 1.0)
	var level := maxi(0, floori(log(height / 70.0) / log(2.0)))
	var cell := base_cell * pow(2.0, level)
	var snap := cell * 2.0
	var center := Vector3(snappedf(cam_pos.x, snap), 0.0, snappedf(cam_pos.z, snap))
	# Push the grid centre ahead of the camera so the dense area sits where the camera looks.
	var fwd := -camera.global_transform.basis.z
	var flat := Vector2(fwd.x, fwd.z)
	if flat.length() > 0.01 and fwd.y < -0.01:
		var look_dist := minf(height / -fwd.y, height * 4.0)
		var ahead := flat.normalized() * look_dist * 0.6
		center = Vector3(snappedf(cam_pos.x + ahead.x, snap), 0.0, snappedf(cam_pos.z + ahead.y, snap))
	_mesh_instance.global_transform = Transform3D(Basis().scaled(Vector3(cell, 1.0, cell)), center)


## Approximate water height for buoyancy (CPU readback, ~0.1 s latency).
func height_at(world_xz: Vector2) -> float:
	return fft.sample_height(world_xz)


func _coord(i: int) -> float:
	var a := absi(i)
	var v := (exp(growth * a) - 1.0) / growth
	if a >= half_cells:
		v = horizon_distance / base_cell
	return signf(i) * v


func _spacing(i: int) -> float:
	return exp(growth * mini(absi(i), half_cells - 1))


func _build_grid() -> ArrayMesh:
	var n := half_cells * 2 + 1
	var coords := PackedFloat32Array()
	var spacing := PackedFloat32Array()
	coords.resize(n)
	spacing.resize(n)
	for i in n:
		coords[i] = _coord(i - half_cells)
		spacing[i] = _spacing(i - half_cells)
	var verts := PackedVector3Array()
	var uv2 := PackedVector2Array()
	verts.resize(n * n)
	uv2.resize(n * n)
	for z in n:
		for x in n:
			verts[z * n + x] = Vector3(coords[x], 0.0, coords[z])
			uv2[z * n + x] = Vector2(spacing[x], spacing[z])
	var indices := PackedInt32Array()
	indices.resize((n - 1) * (n - 1) * 6)
	var k := 0
	for z in n - 1:
		for x in n - 1:
			var a := z * n + x
			var b := a + 1
			var c := a + n
			var d := c + 1
			# Alternate the diagonal by quadrant for symmetric triangulation.
			if (x < half_cells) == (z < half_cells):
				indices[k] = a; indices[k + 1] = b; indices[k + 2] = d
				indices[k + 3] = a; indices[k + 4] = d; indices[k + 5] = c
			else:
				indices[k] = a; indices[k + 1] = b; indices[k + 2] = c
				indices[k + 3] = b; indices[k + 4] = d; indices[k + 5] = c
			k += 6
	var normals := PackedVector3Array()
	normals.resize(n * n)
	normals.fill(Vector3.UP)
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = verts
	arrays[Mesh.ARRAY_NORMAL] = normals
	arrays[Mesh.ARRAY_TEX_UV2] = uv2
	arrays[Mesh.ARRAY_INDEX] = indices
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	return mesh


func _make_foam_texture() -> NoiseTexture2D:
	var noise := FastNoiseLite.new()
	noise.noise_type = FastNoiseLite.TYPE_CELLULAR
	noise.cellular_distance_function = FastNoiseLite.DISTANCE_EUCLIDEAN
	noise.cellular_return_type = FastNoiseLite.RETURN_DISTANCE2_SUB
	noise.frequency = 0.035
	noise.fractal_type = FastNoiseLite.FRACTAL_FBM
	noise.fractal_octaves = 3
	noise.fractal_gain = 0.45
	noise.seed = 11
	var tex := NoiseTexture2D.new()
	tex.width = 512
	tex.height = 512
	tex.seamless = true
	tex.generate_mipmaps = true
	tex.noise = noise
	return tex


func _make_detail_normal() -> NoiseTexture2D:
	var noise := FastNoiseLite.new()
	noise.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	noise.frequency = 0.02
	noise.fractal_octaves = 4
	noise.seed = 3
	var tex := NoiseTexture2D.new()
	tex.width = 512
	tex.height = 512
	tex.seamless = true
	tex.as_normal_map = true
	tex.bump_strength = 4.0
	tex.generate_mipmaps = true
	tex.noise = noise
	return tex
