extends Node3D
## Ocean prototype scene: FFT ocean, placeholder islands, a task group of placeholder ships with
## wakes, and the RTS camera. Run with `-- --capture` to take the scripted screenshot set and quit.

const SHIP_SPECS := [
	# position x, z, heading, length, beam, speed
	[-150.0, -260.0, 72.0, 155.0, 20.0, 11.0],   # destroyer
	[-420.0, -60.0, 68.0, 150.0, 20.0, 11.0],
	[60.0, 140.0, 75.0, 135.0, 17.0, 11.5],      # frigates
	[-380.0, 330.0, 70.0, 135.0, 17.0, 11.0],
	[-700.0, 120.0, 71.0, 260.0, 38.0, 10.0],    # big deck
	[-860.0, -260.0, 66.0, 200.0, 30.0, 10.0],   # amphib
	[200.0, -560.0, 80.0, 120.0, 15.0, 12.0],
	[-1050.0, 420.0, 73.0, 120.0, 15.0, 11.0],
]

var ocean: Ocean
var islands: Islands
var wakes: WakeSystem
var rig: RTSCamera
var sun: DirectionalLight3D
var hud: Label
var ships: Array[Ship] = []
var _fps_samples: Array[float] = []


func _ready() -> void:
	_build_environment()
	islands = Islands.new()
	add_child(islands)
	var t0 := Time.get_ticks_msec()
	islands.generate()
	islands.build_mesh()
	print("islands generated in %d ms" % (Time.get_ticks_msec() - t0))

	rig = RTSCamera.new()
	add_child(rig)
	rig.set_view(Vector3(-250, 0, 0), 205.0, 900.0)

	ocean = Ocean.new()
	ocean.camera = rig.camera
	ocean.sun = sun
	add_child(ocean)
	ocean.material.set_shader_parameter("terrain_height", islands.height_texture)
	ocean.material.set_shader_parameter("shore_distance", islands.shore_texture)
	ocean.material.set_shader_parameter("terrain_rect", islands.rect())

	wakes = WakeSystem.new()
	wakes.ocean = ocean
	add_child(wakes)

	for spec in SHIP_SPECS:
		var s := Ship.new()
		s.position = Vector3(spec[0], 0.0, spec[1])
		s.heading_deg = spec[2]
		s.length = spec[3]
		s.beam = spec[4]
		s.speed = spec[5]
		s.ocean = ocean
		s.islands = islands
		add_child(s)
		s.prewarm(80.0)
		wakes.add_ship(s)
		ships.append(s)

	hud = Label.new()
	hud.position = Vector2(16, 12)
	hud.add_theme_color_override("font_color", Color(1, 1, 1, 0.9))
	hud.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.7))
	hud.add_theme_constant_override("outline_size", 4)
	var layer := CanvasLayer.new()
	layer.add_child(hud)
	add_child(layer)

	if "--capture" in OS.get_cmdline_user_args():
		hud.visible = false
		_run_capture.call_deferred()


func _build_environment() -> void:
	var env := Environment.new()
	var sky := Sky.new()
	var sky_mat := ShaderMaterial.new()
	sky_mat.shader = preload("res://world/sky.gdshader")
	var cn := FastNoiseLite.new()
	cn.frequency = 0.012
	cn.fractal_octaves = 5
	var ct := NoiseTexture2D.new()
	ct.width = 512
	ct.height = 512
	ct.seamless = true
	ct.generate_mipmaps = true
	ct.noise = cn
	sky_mat.set_shader_parameter("cloud_noise", ct)
	sky.sky_material = sky_mat
	sky.radiance_size = Sky.RADIANCE_SIZE_256
	env.sky = sky
	env.background_mode = Environment.BG_SKY
	env.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	env.ambient_light_energy = 0.9
	env.reflected_light_source = Environment.REFLECTION_SOURCE_SKY
	env.tonemap_mode = Environment.TONE_MAPPER_AGX
	env.tonemap_exposure = 1.0
	env.glow_enabled = true
	env.glow_intensity = 0.35
	env.glow_bloom = 0.04
	env.glow_hdr_threshold = 1.2
	env.fog_enabled = true
	env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
	env.fog_light_color = Color(0.62, 0.74, 0.86)
	env.fog_density = 0.000028
	env.fog_aerial_perspective = 0.6
	env.fog_sky_affect = 0.0
	env.adjustment_enabled = true
	env.adjustment_saturation = 1.08
	var we := WorldEnvironment.new()
	we.environment = env
	add_child(we)

	sun = DirectionalLight3D.new()
	sun.light_color = Color(1.0, 0.95, 0.86)
	sun.light_energy = 1.25
	sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 4000.0
	sun.rotation_degrees = Vector3(-38.0, -75.0, 0.0)
	add_child(sun)


func _process(delta: float) -> void:
	if not rig:
		return
	wakes.focus = rig.focus
	wakes.coverage = clampf(rig.distance * 3.0, 1500.0, 12000.0)
	_fps_samples.append(Engine.get_frames_per_second())
	if hud and hud.visible:
		hud.text = "FPS %d   altitude %d m   WASD pan · wheel zoom · Q/E or MMB rotate" % [Engine.get_frames_per_second(), int(rig.camera.global_position.y)]


func _wait_seconds(sec: float) -> void:
	await get_tree().create_timer(sec).timeout


func _wait_frames(n: int) -> void:
	for i in n:
		await get_tree().process_frame


func _shot(name: String, focus: Vector3, yaw: float, dist: float, pitch: float = NAN) -> void:
	rig.set_view(focus, yaw, dist, pitch)
	await _wait_frames(8)
	var img := get_viewport().get_texture().get_image()
	var path := "res://captures/%s.png" % name
	img.save_png(path)
	print("captured ", ProjectSettings.globalize_path(path))


func _run_capture() -> void:
	await _wait_frames(30)  # let the foam field and readback settle
	var tag: String = OS.get_cmdline_user_args()[-1] if OS.get_cmdline_user_args().size() > 1 else "r1"
	var fleet := Vector3(-250, 0, 40)
	await _shot("%s_01_fleet_rts" % tag, fleet, -37.0, 1300.0, -30.0)
	var s0 := ships[0]
	var behind := s0.global_position - s0.forward() * 110.0
	await _shot("%s_02_close_wake" % tag, behind, rad_to_deg(atan2(-s0.forward().x, -s0.forward().z)) + 25.0, 220.0, -18.0)
	var coast := islands.coast_near(Vector2(300, -1300))
	await _shot("%s_03_shoreline" % tag, Vector3(coast.x, 0, coast.y), -60.0, 420.0, -28.0)
	await _shot("%s_04_strategic" % tag, Vector3(0, 0, -400), -30.0, 9000.0, -60.0)
	var s2 := ships[2]
	await _shot("%s_05_low_bow" % tag, s2.global_position + s2.forward() * 40.0, rad_to_deg(atan2(s2.forward().x, s2.forward().z)) + 40.0, 320.0, -5.0)
	var avg := 0.0
	for f in _fps_samples:
		avg += f
	print("fps avg %.1f over %d frames (adapter: %s)" % [avg / maxf(_fps_samples.size(), 1), _fps_samples.size(), RenderingServer.get_video_adapter_name()])
	get_tree().quit()
