shader_type spatial;
// Water spray sprites (GPU particles). Lit by hand so a flat card reads as a lump of water:
// a rounded normal across the sprite gives a sun side and a sky-tinted shadow side, thin parts go
// translucent and glow when backlit. Soft where it meets water or hull, faded near the camera.
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform sampler2D atlas : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform bool velocity_aligned = false; // stretch along the particle's Y axis (set to its velocity)
uniform float frame_first = 0.0;       // atlas frames: 0-1 clumps, 2-3 mist
uniform float opacity = 1.0;
instance uniform float shown = 1.0;       // fog of war: how much of the ship is drawn (set by ShipVision)
uniform float roundness = 0.85;         // how strongly the sprite is shaded as a lump
uniform vec3 sun_direction = vec3(0.4, 0.6, 0.3); // towards the sun
uniform vec3 sun_color : source_color = vec3(1.0, 0.95, 0.86);
uniform float sun_energy = 1.25;
uniform vec3 sky_ambient : source_color = vec3(0.55, 0.66, 0.8);
uniform float ambient_energy = 1.0;
uniform float soft_distance = 2.5;
uniform float near_fade_start = 3.0;
uniform float near_fade_end = 9.0;

uniform float min_angle = 0.004;      // radians (~5 px at 1080p, 45 deg FOV)
uniform float far_opacity_boost = 0.6; // extra opacity at RTS distance

varying float v_frame;
varying float v_dist;

void vertex() {
	mat4 world;
	vec3 pos = MODEL_MATRIX[3].xyz;
	vec3 sx = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	vec3 to_cam = normalize(INV_VIEW_MATRIX[3].xyz - pos);
	// Far away, keep each sprite at least ~min_angle wide on screen (aspect kept) so spray from
	// fewer, distant particles merges into a readable shape instead of single-pixel specks.
	float cam_dist = length(INV_VIEW_MATRIX[3].xyz - pos);
	sx *= max(1.0, cam_dist * min_angle / max(sx.x, 1e-3));
	v_dist = cam_dist;
	if (velocity_aligned) {
		vec3 y = normalize(MODEL_MATRIX[1].xyz);
		vec3 x = cross(y, to_cam);
		x = length(x) > 1e-4 ? normalize(x) : normalize(INV_VIEW_MATRIX[0].xyz);
		vec3 z = cross(x, y);
		world = mat4(vec4(x * sx.x, 0.0), vec4(y * sx.y, 0.0), vec4(z * sx.z, 0.0), vec4(pos, 1.0));
	} else {
		float a = INSTANCE_CUSTOM.x; // particle rotation
		vec3 cx = normalize(INV_VIEW_MATRIX[0].xyz), cy = normalize(INV_VIEW_MATRIX[1].xyz);
		vec3 x = cx * cos(a) + cy * sin(a);
		vec3 y = -cx * sin(a) + cy * cos(a);
		world = mat4(vec4(x * sx.x, 0.0), vec4(y * sx.x, 0.0), vec4(normalize(INV_VIEW_MATRIX[2].xyz) * sx.x, 0.0), vec4(pos, 1.0));
	}
	MODELVIEW_MATRIX = VIEW_MATRIX * world;
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	// Frame from the particle's anim offset (INSTANCE_CUSTOM.z), restricted to this material's pair.
	v_frame = frame_first + min(floor(INSTANCE_CUSTOM.z * 2.0), 1.0);
}

void fragment() {
	vec2 cell = vec2(mod(v_frame, 2.0), floor(v_frame / 2.0));
	vec4 tex = texture(atlas, (UV + cell) * 0.5);
	float alpha = tex.a * COLOR.a * opacity * (1.0 + far_opacity_boost * smoothstep(400.0, 1500.0, v_dist));

	// Rounded normal across the card, in view space, then world.
	vec2 c = UV * 2.0 - 1.0;
	vec3 nv = normalize(vec3(c.x * roundness, -c.y * roundness, 1.0));
	vec3 n = normalize((INV_VIEW_MATRIX * vec4(nv, 0.0)).xyz);
	vec3 l = normalize(sun_direction);
	vec3 v = normalize((INV_VIEW_MATRIX * vec4(-VERTEX, 0.0)).xyz);

	float wrap = clamp((dot(n, l) + 0.5) / 1.5, 0.0, 1.0);
	float sky = clamp(n.y * 0.5 + 0.6, 0.2, 1.0);
	// Thin spray lets light through: backlit glow scaled by how thin this texel is.
	float thin = 1.0 - clamp(tex.a * 1.4, 0.0, 1.0);
	float back = pow(clamp(dot(v, -l), 0.0, 1.0), 4.0) * (0.35 + 0.65 * thin);
	vec3 light = sun_color * sun_energy * (wrap * 1.0 + back * 0.8) + sky_ambient * ambient_energy * sky;
	ALBEDO = vec3(0.93) * light;

	// Soft contact with water and hull.
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	sv.xyz /= sv.w;
	float soft = clamp((VERTEX.z - sv.z) / soft_distance, 0.0, 1.0);
	float near = smoothstep(near_fade_start, near_fade_end, -VERTEX.z);
	// squared: many puffs overlap, so a plain share would leave the clump far more solid than the half-faded ship
	ALPHA = clamp(alpha * soft * near, 0.0, 1.0) * shown * shown;
}
