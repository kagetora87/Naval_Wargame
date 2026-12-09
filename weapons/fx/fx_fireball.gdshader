shader_type spatial;
// Explosion billboard playing the 8x8 fire flipbook (assets/effects/fire_flipbook.png): R = temperature,
// GB = normal, A = density. Temperature maps to a blackbody ramp (white -> yellow -> orange -> deep red) as
// emission; the cooled part is lit black-brown soot. Frames blend so the 64 frames play smoothly.
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert_wrap, specular_disabled;

uniform sampler2D flipbook : filter_linear_mipmap, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform float play_time = 2.6;        // seconds for the 64 frames (per particle, scaled by its life)
uniform float heat = 9.0;             // emission strength at temperature 1
uniform float heat_bias = 0.0;        // shifts the whole ball hotter/cooler
uniform vec3 soot_color : source_color = vec3(0.07, 0.06, 0.055);
uniform float soft_distance = 3.0;
uniform float min_angle = 0.003;
// young puffs burn hotter toward their middle (white-yellow core grading to orange lobes, as in a real fireball);
// the cooled, crusted end of the flipbook fades out into the smoke instead of hanging as a dark cracked ball
uniform float core_boost = 0.85;      // extra temperature at the sprite centre at birth
uniform float core_time = 0.55;       // fraction of life over which that boost dies away
uniform float flame_hold = 1.5;       // >1 holds the hot early flipbook frames longer (the 64 frames cool fast)
uniform float cool_fade = 0.45;       // last fraction of life over which the puff fades out

varying float v_age;
varying float v_life;
varying float v_rot;
varying float v_var;

void vertex() {
	vec3 pos = MODEL_MATRIX[3].xyz;
	float sx = length(MODEL_MATRIX[0].xyz);
	sx = max(sx, length(INV_VIEW_MATRIX[3].xyz - pos) * min_angle);
	float a = INSTANCE_CUSTOM.x;
	vec3 cx = normalize(INV_VIEW_MATRIX[0].xyz), cy = normalize(INV_VIEW_MATRIX[1].xyz);
	vec3 x = cx * cos(a) + cy * sin(a);
	vec3 y = -cx * sin(a) + cy * cos(a);
	mat4 world = mat4(vec4(x * sx, 0.0), vec4(y * sx, 0.0), vec4(normalize(INV_VIEW_MATRIX[2].xyz) * sx, 0.0), vec4(pos, 1.0));
	MODELVIEW_MATRIX = VIEW_MATRIX * world;
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	v_age = INSTANCE_CUSTOM.y;
	v_life = INSTANCE_CUSTOM.w;
	v_rot = a;
	v_var = fract(INSTANCE_CUSTOM.z * 0.37 + INSTANCE_CUSTOM.x * 0.159) - 0.5;   // per-puff heat variation: no two lobes the same flat tone
}

vec4 frame(float k, vec2 uv) {
	vec2 cell = vec2(mod(k, 8.0), floor(k / 8.0));
	return texture(flipbook, (uv + cell) / 8.0);
}

vec3 blackbody(float t) {
	// 0 = dull red, 1 = white
	// pre-saturated: the AgX tonemapper desaturates bright orange toward salmon, so the mid tones lean red
	vec3 c = mix(vec3(0.45, 0.03, 0.0), vec3(1.0, 0.18, 0.01), smoothstep(0.0, 0.35, t));
	c = mix(c, vec3(1.0, 0.45, 0.05), smoothstep(0.3, 0.65, t));
	c = mix(c, vec3(1.0, 0.85, 0.55), smoothstep(0.7, 1.0, t));
	return c;
}

void fragment() {
	float x = clamp(v_age / max(v_life, 0.01), 0.0, 1.0);
	float fk = pow(x, flame_hold) * 63.0;
	float k0 = floor(fk);
	vec4 a = frame(k0, UV);
	vec4 b = frame(min(k0 + 1.0, 63.0), UV);
	vec4 tex = mix(a, b, fk - k0);
	vec2 nxy = tex.gb * 2.0 - 1.0;
	nxy.y = -nxy.y;
	vec3 nc = normalize(vec3(nxy, sqrt(max(1.0 - dot(nxy, nxy), 0.0))));
	float ca = cos(v_rot), sa = sin(v_rot);
	NORMAL = normalize(vec3(nc.x * ca - nc.y * sa, nc.x * sa + nc.y * ca, nc.z));
	vec2 c = UV * 2.0 - 1.0;
	float centre = clamp(1.0 - length(c) * 1.15, 0.0, 1.0);
	float young = 1.0 - smoothstep(0.0, core_time, x);
	float t = clamp(tex.r + heat_bias + v_var * 0.3 + core_boost * young * centre * smoothstep(0.02, 0.2, tex.a), 0.0, 1.0);
	// cool parts are soot: below ~0.3 the flame dies to black with only thin glowing cracks, never a dull red blob
	t *= smoothstep(0.28, 0.42, t);
	float hot = smoothstep(0.3, 0.5, t);
	ALBEDO = soot_color * COLOR.rgb * (1.0 - hot);
	ROUGHNESS = 1.0;
	// mid temperatures stay moderate (saturated orange), the hottest cores go far past the glow threshold
	EMISSION = blackbody(t) * heat * (0.95 * t * t * t + 3.0 * pow(t, 6.0));   // t^3: cooling flame dims to dark ember, not a bright flat red
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	sv.xyz /= sv.w;
	float soft = clamp((VERTEX.z - sv.z) / soft_distance, 0.0, 1.0);
	ALPHA = clamp(tex.a * COLOR.a, 0.0, 1.0) * soft * (1.0 - smoothstep(1.0 - cool_fade, 1.0, x));
}
