shader_type spatial;
// Lit water sprite for explosion columns, underwater eruptions and shell splashes.
// Atlas: assets/effects/water_atlas.png (tools/fx/watergen.py): RG = normal xy, B = thickness, A = coverage
// stored as a ramp (dense core high, torn edges low). What makes it read as water and not smoke:
//  - velocity-aligned cards (axis billboard, tip leading) streak along the flight;
//  - erosion: the coverage threshold rises over each particle's life, so water tears into strings and
//    droplets as it falls instead of fading uniformly or growing into a soft puff;
//  - hard bright edges (steep alpha), translucent thin parts glowing when backlit, cool sky-lit shadow side.
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert_wrap, specular_disabled;

uniform sampler2D atlas : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform float frame_first = 0.0;      // 0 jets, 4 body, 8 drops, 12 mist
uniform bool aligned = false;         // axis billboard along the particle's Y (its velocity)
uniform float erode = 0.6;            // how far the coverage threshold rises by end of life
uniform float edge = 0.18;            // softness of the eroded edge (small = hard bright edges)
uniform float solid = 0.7;            // 1 = coverage above the threshold is fully opaque (jets), 0 = keep the ramp (mist)
uniform float roundness = 0.5;
uniform float translucency = 0.6;
uniform float soft_distance = 1.5;
uniform float near_fade = 2.0;
uniform float min_angle = 0.0025;
uniform float far_boost = 1.6;
uniform float far_start = 300.0;
uniform float far_end = 1500.0;
uniform vec3 shadow_tint : source_color = vec3(0.74, 0.81, 0.86); // thin and shaded water picks up sea/sky blue

varying float v_age;
varying float v_life;
varying flat float v_frame;

void vertex() {
	vec3 pos = MODEL_MATRIX[3].xyz;
	vec3 sx = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	float cam_dist = length(cam - pos);
	float k = max(1.0, cam_dist * min_angle / max(sx.x, 1e-3));
	mat4 world;
	if (aligned) {
		vec3 y = normalize(MODEL_MATRIX[1].xyz);
		vec3 x = cross(y, normalize(cam - pos));
		x = length(x) > 1e-4 ? normalize(x) : normalize(INV_VIEW_MATRIX[0].xyz);
		vec3 z = cross(x, y);
		world = mat4(vec4(x * sx.x * k, 0.0), vec4(y * sx.y * k, 0.0), vec4(z * sx.x * k, 0.0), vec4(pos, 1.0));
	} else {
		float a = INSTANCE_CUSTOM.x;
		vec3 cx = normalize(INV_VIEW_MATRIX[0].xyz), cy = normalize(INV_VIEW_MATRIX[1].xyz);
		vec3 x = cx * cos(a) + cy * sin(a);
		vec3 y = -cx * sin(a) + cy * cos(a);
		world = mat4(vec4(x * sx.x * k, 0.0), vec4(y * sx.x * k, 0.0), vec4(normalize(INV_VIEW_MATRIX[2].xyz) * sx.x * k, 0.0), vec4(pos, 1.0));
	}
	MODELVIEW_MATRIX = VIEW_MATRIX * world;
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	v_age = INSTANCE_CUSTOM.y;
	v_life = max(INSTANCE_CUSTOM.w, 0.01);
	v_frame = frame_first + mod(round(INSTANCE_CUSTOM.z), 4.0);
}

void fragment() {
	vec2 cell = vec2(mod(v_frame, 4.0), floor(v_frame / 4.0));
	vec4 tex = texture(atlas, (UV + cell) * 0.25);
	vec2 nxy = tex.rg * 2.0 - 1.0;
	nxy.y = -nxy.y;
	vec2 c = UV * 2.0 - 1.0;
	vec3 nc = normalize(mix(vec3(nxy, sqrt(max(1.0 - dot(nxy, nxy), 0.0))), normalize(vec3(c.x, -c.y * 0.4, 1.3)), roundness));
	NORMAL = normalize(nc);
	// erosion: the threshold rises with age (squared, so young water stays whole), edges stay crisp
	float x = clamp(v_age / v_life, 0.0, 1.0);
	float thr = erode * x * x;
	float cov = smoothstep(thr, thr + edge, tex.a) * mix(tex.a, 1.0, solid);
	float thick = tex.b;
	ALBEDO = COLOR.rgb * mix(shadow_tint, vec3(1.0), smoothstep(0.0, 0.6, thick));
	ROUGHNESS = 1.0;
	BACKLIGHT = ALBEDO * translucency * (1.0 - 0.6 * thick);
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	sv.xyz /= sv.w;
	float soft = clamp((VERTEX.z - sv.z) / soft_distance, 0.0, 1.0);
	float near = smoothstep(near_fade * 0.5, near_fade * 2.0, -VERTEX.z);
	float far_k = mix(1.0, far_boost, smoothstep(far_start, far_end, -VERTEX.z));
	ALPHA = clamp(cov * COLOR.a * far_k, 0.0, 1.0) * soft * near;
}
