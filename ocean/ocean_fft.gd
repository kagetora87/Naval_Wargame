class_name OceanFFT
extends RefCounted
## GPU FFT ocean simulation (Tessendorf). Runs on the main RenderingDevice so the results can be
## sampled directly by the ocean material through Texture2DArrayRD, with no copies.
##
## Per frame: evolve spectrum -> 2D inverse FFT (rows, then columns) -> assemble displacement,
## derivatives and Jacobian foam -> build mipmaps. Cost is independent of ship count.

const SIZE := 256
const LOG2_SIZE := 8
const CASCADES := 3
const MIP_LEVELS := 9  # 256 -> 1
# RenderingDevice::TEXTURE_SLICE_2D_ARRAY is not exposed to scripts; the engine accepts its value.
const SLICE_2D_ARRAY := 3

# Cascade tile sizes in metres. Non-commensurate so the tiling of one hides the others.
var tile_sizes := Vector4(733.0, 151.0, 31.0, 1.0)
var choppiness := Vector4(1.0, 1.05, 1.1, 1.0)

var wind_speed := 7.5
var wind_direction := Vector2(1.0, 0.35).normalized()
var fetch_km := 300.0
var swell := 0.35
var amplitude := 1.0
var water_depth := 200.0
var foam_bias := 0.8
var foam_gain := 2.2
var foam_decay := 0.35
var seed := 7

var displacement_texture := Texture2DArrayRD.new()
var derivative_texture := Texture2DArrayRD.new()

var _rd: RenderingDevice
var _h0_tex: RID
var _disp_tex: RID
var _deriv_tex: RID
var _fft_buffer: RID
var _shaders := {}
var _pipelines := {}
var _sets := {}
var _mip_sets: Array = []
var _owned: Array[RID] = []
var _time := 0.0
var _initialized := false
var _spectrum_dirty := true

# CPU copy of the two largest cascades' displacement for buoyancy queries.
var _readback := [PackedByteArray(), PackedByteArray()]
var _readback_pending := [false, false]


func initialize() -> void:
	RenderingServer.call_on_render_thread(_init_rd)


func update(delta: float) -> void:
	_time += delta
	var t := _time
	RenderingServer.call_on_render_thread(_simulate.bind(t, delta))


func request_readback() -> void:
	RenderingServer.call_on_render_thread(_request_readback_rt)


func mark_spectrum_dirty() -> void:
	_spectrum_dirty = true


## Approximate surface height at a world XZ position from the CPU readback (largest two cascades).
func sample_height(world_xz: Vector2) -> float:
	var h := 0.0
	for c in 2:
		var bytes: PackedByteArray = _readback[c]
		if bytes.size() < SIZE * SIZE * 8:
			continue
		h += _bilinear_y(bytes, world_xz / tile_sizes[c])
	return h


func _bilinear_y(bytes: PackedByteArray, uv: Vector2) -> float:
	var fx := uv.x * SIZE - 0.5
	var fy := uv.y * SIZE - 0.5
	var x0 := floori(fx)
	var y0 := floori(fy)
	var tx := fx - x0
	var ty := fy - y0
	var a := _texel_y(bytes, x0, y0)
	var b := _texel_y(bytes, x0 + 1, y0)
	var c := _texel_y(bytes, x0, y0 + 1)
	var d := _texel_y(bytes, x0 + 1, y0 + 1)
	return lerpf(lerpf(a, b, tx), lerpf(c, d, tx), ty)


func _texel_y(bytes: PackedByteArray, x: int, y: int) -> float:
	x = posmod(x, SIZE)
	y = posmod(y, SIZE)
	return bytes.decode_half((y * SIZE + x) * 8 + 2)


# --- render thread -------------------------------------------------------------------------

func _load_shader(name: String) -> void:
	var file: RDShaderFile = load("res://ocean/compute/%s.glsl" % name)
	var spirv := file.get_spirv()
	if spirv.compile_error_compute != "":
		push_error("Ocean shader %s: %s" % [name, spirv.compile_error_compute])
	var shader := _rd.shader_create_from_spirv(spirv, name)
	_shaders[name] = shader
	_pipelines[name] = _rd.compute_pipeline_create(shader)
	_owned.append(shader)


func _make_array_texture(format: int, mips: int) -> RID:
	var tf := RDTextureFormat.new()
	tf.texture_type = RenderingDevice.TEXTURE_TYPE_2D_ARRAY
	tf.format = format
	tf.width = SIZE
	tf.height = SIZE
	tf.array_layers = CASCADES
	tf.mipmaps = mips
	tf.usage_bits = (RenderingDevice.TEXTURE_USAGE_STORAGE_BIT
		| RenderingDevice.TEXTURE_USAGE_SAMPLING_BIT
		| RenderingDevice.TEXTURE_USAGE_CAN_UPDATE_BIT
		| RenderingDevice.TEXTURE_USAGE_CAN_COPY_FROM_BIT
		| RenderingDevice.TEXTURE_USAGE_CAN_COPY_TO_BIT)
	var tex := _rd.texture_create(tf, RDTextureView.new())
	_owned.append(tex)
	_rd.texture_clear(tex, Color(0, 0, 0, 0), 0, mips, 0, CASCADES)
	return tex


func _image_uniform(binding: int, tex: RID) -> RDUniform:
	var u := RDUniform.new()
	u.uniform_type = RenderingDevice.UNIFORM_TYPE_IMAGE
	u.binding = binding
	u.add_id(tex)
	return u


func _buffer_uniform(binding: int, buf: RID) -> RDUniform:
	var u := RDUniform.new()
	u.uniform_type = RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER
	u.binding = binding
	u.add_id(buf)
	return u


func _init_rd() -> void:
	_rd = RenderingServer.get_rendering_device()
	if _rd == null:
		push_error("OceanFFT needs the Forward+ or Mobile renderer (RenderingDevice).")
		return
	for n in ["spectrum_init", "spectrum_evolve", "fft", "assemble", "mipgen"]:
		_load_shader(n)

	_h0_tex = _make_array_texture(RenderingDevice.DATA_FORMAT_R32G32B32A32_SFLOAT, 1)
	_disp_tex = _make_array_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT, MIP_LEVELS)
	_deriv_tex = _make_array_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT, MIP_LEVELS)

	var buf_bytes := SIZE * SIZE * 4 * CASCADES * 8
	var zeros := PackedByteArray()
	zeros.resize(buf_bytes)
	_fft_buffer = _rd.storage_buffer_create(buf_bytes, zeros)
	_owned.append(_fft_buffer)

	# Mip 0 views for storage writes (storage images must bind a single mip).
	var disp_m0 := _rd.texture_create_shared_from_slice(RDTextureView.new(), _disp_tex, 0, 0, 1, SLICE_2D_ARRAY)
	var deriv_m0 := _rd.texture_create_shared_from_slice(RDTextureView.new(), _deriv_tex, 0, 0, 1, SLICE_2D_ARRAY)
	_owned.append_array([disp_m0, deriv_m0])

	_sets["spectrum_init"] = _rd.uniform_set_create([_image_uniform(0, _h0_tex)], _shaders["spectrum_init"], 0)
	_sets["spectrum_evolve"] = _rd.uniform_set_create([_image_uniform(0, _h0_tex), _buffer_uniform(1, _fft_buffer)], _shaders["spectrum_evolve"], 0)
	_sets["fft"] = _rd.uniform_set_create([_buffer_uniform(0, _fft_buffer)], _shaders["fft"], 0)
	_sets["assemble"] = _rd.uniform_set_create([_buffer_uniform(0, _fft_buffer), _image_uniform(1, disp_m0), _image_uniform(2, deriv_m0)], _shaders["assemble"], 0)

	for tex in [_disp_tex, _deriv_tex]:
		var prev_view := _rd.texture_create_shared_from_slice(RDTextureView.new(), tex, 0, 0, 1, SLICE_2D_ARRAY)
		_owned.append(prev_view)
		for mip in range(1, MIP_LEVELS):
			var view := _rd.texture_create_shared_from_slice(RDTextureView.new(), tex, 0, mip, 1, SLICE_2D_ARRAY)
			_owned.append(view)
			var us := _rd.uniform_set_create([_image_uniform(0, prev_view), _image_uniform(1, view)], _shaders["mipgen"], 0)
			_mip_sets.append([us, SIZE >> mip])
			prev_view = view

	displacement_texture.texture_rd_rid = _disp_tex
	derivative_texture.texture_rd_rid = _deriv_tex
	_initialized = true


func _push(floats: Array, ints_at: Dictionary = {}) -> PackedByteArray:
	var bytes := PackedByteArray()
	bytes.resize(floats.size() * 4)
	for i in floats.size():
		if ints_at.has(i):
			bytes.encode_s32(i * 4, int(floats[i]))
		else:
			bytes.encode_float(i * 4, float(floats[i]))
	return bytes


func _spread_norm(spread_pow: float) -> float:
	# Normalise cos(theta/2)^pow over [-pi, pi] numerically.
	var sum := 0.0
	var steps := 512
	for i in steps:
		var th := -PI + (i + 0.5) * TAU / steps
		sum += pow(absf(cos(th * 0.5)), spread_pow)
	return 1.0 / (sum * TAU / steps)


func _build_spectrum(cl: int) -> void:
	var spread_pow := lerpf(4.0, 30.0, swell)
	var norm := _spread_norm(spread_pow)
	for c in CASCADES:
		var l: float = tile_sizes[c]
		# Cascade c owns wavelengths from L[c-1]/4 down to L[c]/4 (the last one down to its Nyquist).
		var k_min := 0.0 if c == 0 else TAU / l * 4.0
		var k_max := 1e9 if c == CASCADES - 1 else TAU / tile_sizes[c + 1] * 4.0
		var pc := _push([wind_direction.x, wind_direction.y, wind_speed, fetch_km, l, k_min, k_max,
			swell, norm, spread_pow, amplitude, 0.02, c, SIZE, seed, water_depth], {12: true, 13: true, 14: true})
		_rd.compute_list_bind_compute_pipeline(cl, _pipelines["spectrum_init"])
		_rd.compute_list_bind_uniform_set(cl, _sets["spectrum_init"], 0)
		_rd.compute_list_set_push_constant(cl, pc, pc.size())
		_rd.compute_list_dispatch(cl, SIZE / 16, SIZE / 16, 1)
		_rd.compute_list_add_barrier(cl)


func _simulate(t: float, dt: float) -> void:
	if not _initialized:
		return
	var cl := _rd.compute_list_begin()
	if _spectrum_dirty:
		_build_spectrum(cl)
		_spectrum_dirty = false

	var pe := _push([tile_sizes.x, tile_sizes.y, tile_sizes.z, tile_sizes.w, t, SIZE, water_depth, 0.0], {5: true})
	_rd.compute_list_bind_compute_pipeline(cl, _pipelines["spectrum_evolve"])
	_rd.compute_list_bind_uniform_set(cl, _sets["spectrum_evolve"], 0)
	_rd.compute_list_set_push_constant(cl, pe, pe.size())
	_rd.compute_list_dispatch(cl, SIZE / 16, SIZE / 16, CASCADES)
	_rd.compute_list_add_barrier(cl)

	for vertical in [0, 1]:
		var pf := _push([vertical, SIZE, LOG2_SIZE, 0], {0: true, 1: true, 2: true, 3: true})
		_rd.compute_list_bind_compute_pipeline(cl, _pipelines["fft"])
		_rd.compute_list_bind_uniform_set(cl, _sets["fft"], 0)
		_rd.compute_list_set_push_constant(cl, pf, pf.size())
		_rd.compute_list_dispatch(cl, 1, SIZE, CASCADES * 4)
		_rd.compute_list_add_barrier(cl)

	var pa := _push([choppiness.x, choppiness.y, choppiness.z, choppiness.w,
		foam_bias, foam_gain, foam_decay, dt, SIZE, 0.0, 0.0, 0.0], {8: true})
	_rd.compute_list_bind_compute_pipeline(cl, _pipelines["assemble"])
	_rd.compute_list_bind_uniform_set(cl, _sets["assemble"], 0)
	_rd.compute_list_set_push_constant(cl, pa, pa.size())
	_rd.compute_list_dispatch(cl, SIZE / 16, SIZE / 16, CASCADES)
	_rd.compute_list_add_barrier(cl)

	_rd.compute_list_bind_compute_pipeline(cl, _pipelines["mipgen"])
	for entry in _mip_sets:
		var size: int = entry[1]
		var pm := _push([size, 0, 0, 0], {0: true, 1: true, 2: true, 3: true})
		_rd.compute_list_bind_uniform_set(cl, entry[0], 0)
		_rd.compute_list_set_push_constant(cl, pm, pm.size())
		var groups := maxi(1, ceili(size / 8.0))
		_rd.compute_list_dispatch(cl, groups, groups, CASCADES)
		_rd.compute_list_add_barrier(cl)
	_rd.compute_list_end()


func _request_readback_rt() -> void:
	if not _initialized:
		return
	for c in 2:
		if _readback_pending[c]:
			continue
		_readback_pending[c] = true
		_rd.texture_get_data_async(_disp_tex, c, _on_readback.bind(c))


func _on_readback(data: PackedByteArray, cascade: int) -> void:
	_readback[cascade] = data
	_readback_pending[cascade] = false


func free_resources() -> void:
	if _rd == null:
		return
	var rd := _rd
	var owned := _owned.duplicate()
	_initialized = false
	displacement_texture.texture_rd_rid = RID()
	derivative_texture.texture_rd_rid = RID()
	RenderingServer.call_on_render_thread(func():
		for i in range(owned.size() - 1, -1, -1):
			rd.free_rid(owned[i]))
