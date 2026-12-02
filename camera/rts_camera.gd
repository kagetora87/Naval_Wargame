class_name RTSCamera
extends Node3D
## Strategy camera: orbit a focus point on the sea surface. Pitch flattens as you zoom in so close
## views look across the water and far views look down, from deck level to strategic altitude.
## Controls: WASD / arrows pan, mouse wheel zoom, Q/E or middle-drag rotate, Shift = faster.

@export var min_distance := 40.0
@export var max_distance := 60000.0
@export var pan_speed := 0.9         # screen-relative, scales with distance
@export var zoom_step := 1.15

var focus := Vector3.ZERO
var yaw := 0.0
var distance := 600.0
var pitch_override := NAN
var camera := Camera3D.new()

var _target_distance := 600.0
var _dragging := false


func _ready() -> void:
	camera.fov = 45.0
	camera.near = 0.5
	camera.far = 200000.0
	camera.cull_mask = 0xFFFFF & ~(1 << (WakeSystem.WAKE_LAYER - 1))
	add_child(camera)
	_target_distance = distance
	_apply()


func set_view(p_focus: Vector3, p_yaw_deg: float, p_distance: float, p_pitch_deg: float = NAN) -> void:
	focus = p_focus
	yaw = deg_to_rad(p_yaw_deg)
	distance = p_distance
	_target_distance = p_distance
	pitch_override = p_pitch_deg
	_apply()


func pitch_for(d: float) -> float:
	var t := clampf(inverse_lerp(log(min_distance), log(20000.0), log(d)), 0.0, 1.0)
	return lerpf(-12.0, -72.0, pow(t, 0.8))


func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_WHEEL_UP:
			_target_distance = maxf(min_distance, _target_distance / zoom_step)
			pitch_override = NAN
		elif mb.pressed and mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			_target_distance = minf(max_distance, _target_distance * zoom_step)
			pitch_override = NAN
		elif mb.button_index == MOUSE_BUTTON_MIDDLE:
			_dragging = mb.pressed
	elif event is InputEventMouseMotion and _dragging:
		yaw -= (event as InputEventMouseMotion).relative.x * 0.005


func _process(delta: float) -> void:
	var move := Vector2.ZERO
	if Input.is_key_pressed(KEY_W) or Input.is_key_pressed(KEY_UP): move.y -= 1
	if Input.is_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN): move.y += 1
	if Input.is_key_pressed(KEY_A) or Input.is_key_pressed(KEY_LEFT): move.x -= 1
	if Input.is_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT): move.x += 1
	if Input.is_key_pressed(KEY_Q): yaw += delta * 1.2
	if Input.is_key_pressed(KEY_E): yaw -= delta * 1.2
	var fast := 3.0 if Input.is_key_pressed(KEY_SHIFT) else 1.0
	if move != Vector2.ZERO:
		var v := move.normalized().rotated(-yaw) * distance * pan_speed * fast * delta
		focus += Vector3(v.x, 0.0, v.y)
	distance = lerpf(distance, _target_distance, 1.0 - exp(-delta * 10.0))
	_apply()


func _apply() -> void:
	var pitch := deg_to_rad(pitch_override if not is_nan(pitch_override) else pitch_for(distance))
	var dir := Vector3(0, 0, 1).rotated(Vector3.RIGHT, pitch).rotated(Vector3.UP, yaw)
	camera.global_position = focus + dir * distance
	camera.look_at(focus, Vector3.UP)
