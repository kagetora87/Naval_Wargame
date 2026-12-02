class_name Islands
extends Node3D
## Procedural placeholder islands (rocky cliffs, some beaches, low mountains) for the ocean prototype.
## Produces the heightmap and shore-distance field that the ocean shader uses for shoreline foam,
## wave attenuation and water colour. The landmass milestone will replace the generator.

@export var world_size := 8000.0
@export var resolution := 512
@export var seed := 21

var height_image: Image
var shore_image: Image
var height_texture: ImageTexture
var shore_texture: ImageTexture
var heights := PackedFloat32Array()

# Island centres in normalised [0,1] map space: x, z, radius.
const ISLANDS := [
	Vector3(0.64, 0.30, 0.085),
	Vector3(0.74, 0.42, 0.05),
	Vector3(0.30, 0.24, 0.06),
	Vector3(0.84, 0.22, 0.035),
	Vector3(0.40, 0.72, 0.07),
	Vector3(0.18, 0.56, 0.03),
]


func rect() -> Vector4:
	return Vector4(-world_size * 0.5, -world_size * 0.5, world_size, world_size)


func generate() -> void:
	var n := resolution
	var base := FastNoiseLite.new()
	base.seed = seed
	base.frequency = 0.012
	base.fractal_octaves = 5
	var warp := FastNoiseLite.new()
	warp.seed = seed + 1
	warp.frequency = 0.006
	var ridge := FastNoiseLite.new()
	ridge.seed = seed + 2
	ridge.frequency = 0.01
	ridge.fractal_type = FastNoiseLite.FRACTAL_RIDGED
	ridge.fractal_octaves = 5
	var cliffs := FastNoiseLite.new()
	cliffs.seed = seed + 3
	cliffs.frequency = 0.008

	var img_base := base.get_image(n, n, false, false, false)
	var img_warp := warp.get_image(n, n, false, false, false)
	var img_ridge := ridge.get_image(n, n, false, false, false)
	var img_cliff := cliffs.get_image(n, n, false, false, false)

	heights.resize(n * n)
	for z in n:
		for x in n:
			var u := (x + 0.5) / n
			var v := (z + 0.5) / n
			var w := img_warp.get_pixel(x, z).r * 2.0 - 1.0
			var mask := -10.0
			for isl: Vector3 in ISLANDS:
				var d := Vector2(u - isl.x, v - isl.y).length() / isl.z
				d += w * 0.7
				mask = maxf(mask, 1.0 - d)
			var b := img_base.get_pixel(x, z).r * 2.0 - 1.0
			var land := mask + b * 0.42 - 0.1
			var h: float
			if land > 0.0:
				var r := img_ridge.get_pixel(x, z).r
				var cliff_amt := smoothstep(0.3, 0.6, img_cliff.get_pixel(x, z).r)
				var cliff_h := lerpf(2.5, 38.0, cliff_amt)
				h = smoothstep(0.0, lerpf(0.08, 0.025, cliff_amt), land) * cliff_h
				# Ridged noise carves the interior into ridges and valleys instead of cones.
				h += pow(land, 1.05) * 300.0 * (0.15 + 0.85 * r * r)
			else:
				h = -minf(65.0, 1.5 + pow(-land, 0.75) * 220.0)
			heights[z * n + x] = h

	height_image = Image.create_from_data(n, n, false, Image.FORMAT_RF, heights.to_byte_array())
	height_texture = ImageTexture.create_from_image(height_image)
	_build_shore_distance()


func _build_shore_distance() -> void:
	# Two-pass chamfer distance transform (metres to nearest land), good enough for foam bands.
	var n := resolution
	var px := world_size / n
	var big := 1e6
	var d := PackedFloat32Array()
	d.resize(n * n)
	for i in n * n:
		d[i] = 0.0 if heights[i] > 0.0 else big
	var a := 1.0
	var b := 1.4142
	for z in n:
		for x in n:
			var i := z * n + x
			var v := d[i]
			if v == 0.0:
				continue
			if x > 0: v = minf(v, d[i - 1] + a)
			if z > 0:
				v = minf(v, d[i - n] + a)
				if x > 0: v = minf(v, d[i - n - 1] + b)
				if x < n - 1: v = minf(v, d[i - n + 1] + b)
			d[i] = v
	for z in range(n - 1, -1, -1):
		for x in range(n - 1, -1, -1):
			var i := z * n + x
			var v := d[i]
			if v == 0.0:
				continue
			if x < n - 1: v = minf(v, d[i + 1] + a)
			if z < n - 1:
				v = minf(v, d[i + n] + a)
				if x < n - 1: v = minf(v, d[i + n + 1] + b)
				if x > 0: v = minf(v, d[i + n - 1] + b)
			d[i] = v
	for i in n * n:
		d[i] = minf(d[i] * px, 10000.0)
	shore_image = Image.create_from_data(n, n, false, Image.FORMAT_RF, d.to_byte_array())
	shore_texture = ImageTexture.create_from_image(shore_image)


func build_mesh() -> void:
	var plane := PlaneMesh.new()
	plane.size = Vector2(world_size, world_size)
	plane.subdivide_width = resolution - 1
	plane.subdivide_depth = resolution - 1
	var mi := MeshInstance3D.new()
	mi.mesh = plane
	var mat := ShaderMaterial.new()
	mat.shader = preload("res://world/terrain.gdshader")
	mat.set_shader_parameter("height_tex", height_texture)
	mat.set_shader_parameter("terrain_rect", rect())
	mat.set_shader_parameter("texel_world", world_size / resolution)
	var noise := FastNoiseLite.new()
	noise.frequency = 0.03
	noise.fractal_octaves = 5
	var detail := NoiseTexture2D.new()
	detail.width = 512
	detail.height = 512
	detail.seamless = true
	detail.noise = noise
	detail.generate_mipmaps = true
	mat.set_shader_parameter("detail_tex", detail)
	mi.material_override = mat
	mi.custom_aabb = AABB(Vector3(-world_size, -100, -world_size), Vector3(world_size * 2, 700, world_size * 2))
	add_child(mi)


## Nearest coastline point (water within ~40 m of land) to a world position, for framing shots.
func coast_near(world_xz: Vector2) -> Vector2:
	var r := rect()
	var best := world_xz
	var best_d := INF
	var px := world_size / resolution
	for z in range(0, resolution, 2):
		for x in range(0, resolution, 2):
			var sd := shore_image.get_pixel(x, z).r
			if sd < px or sd > px * 3.0:
				continue
			var p := Vector2(r.x + (x + 0.5) * px, r.y + (z + 0.5) * px)
			var d := p.distance_squared_to(world_xz)
			if d < best_d:
				best_d = d
				best = p
	return best


## Terrain height at a world position (nearest texel), for placing things.
func height_at(world_xz: Vector2) -> float:
	var r := rect()
	var u := clampi(int((world_xz.x - r.x) / r.z * resolution), 0, resolution - 1)
	var v := clampi(int((world_xz.y - r.y) / r.w * resolution), 0, resolution - 1)
	return heights[v * resolution + u]
