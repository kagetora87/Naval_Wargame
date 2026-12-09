shader_type spatial;
// Six-way-lit smoke billboard playing a simulated flipbook (tools/fx/smoke6/smoke6.py):
//   smoke6_a: R = lit from the right, G = from the top, B = from the front (camera side), A = opacity
//   smoke6_b: R = lit from the left,  G = from the bottom, B = from behind, A = flame glow
// Each light mixes the six maps by where it sits relative to the card, so lobes shade and self-shadow like a real
// volume (dark undersides, glowing rims against the sun, flame lighting the smoke from inside), instead of a
// flat card with a painted normal. 64 frames play over the particle's life with frame blending.
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled;

uniform sampler2D map_a : filter_linear_mipmap, repeat_disable;
uniform sampler2D map_b : filter_linear_mipmap, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform float play_hold = 1.0;        // >1 holds the early (fast-changing) frames longer
uniform float light_gain = 1.1;       // the baked maps top out near 1; real sunlight on smoke reads brighter
uniform float ambient_lift = 0.35;    // sky light: the average of the six maps, so shadowed lobes are not black
uniform vec3 emission_color : source_color = vec3(1.0, 0.45, 0.12);
uniform float emission = 0.0;         // flame glow at birth
uniform float emission_decay = 0.5;   // s
uniform float soft_distance = 2.0;
uniform float near_fade = 2.0;
uniform float min_angle = 0.0025;
uniform float density = 1.0;
uniform float far_boost = 1.0;
uniform float far_start = 300.0;
uniform float far_end = 1500.0;

varying float v_age;
varying float v_life;
varying float v_rot;
varying vec3 v_pos;   // lit-from right, top, front
varying vec3 v_neg;   // lit-from left, bottom, back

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
}

vec2 cell_uv(float k, vec2 uv) {
	return (uv + vec2(mod(k, 8.0), floor(k / 8.0))) / 8.0;
}

void fragment() {
	float t = clamp(v_age / max(v_life, 0.01), 0.0, 1.0);
	float fk = pow(t, play_hold) * 63.0;
	float k0 = floor(fk), w = fk - k0;
	vec2 u0 = cell_uv(k0, UV), u1 = cell_uv(min(k0 + 1.0, 63.0), UV);
	vec4 a = mix(texture(map_a, u0), texture(map_a, u1), w);
	vec4 b = mix(texture(map_b, u0), texture(map_b, u1), w);
	v_pos = a.rgb;
	v_neg = b.rgb;
	ALBEDO = COLOR.rgb * 0.8;   // same overall tone as the old atlas smoke (its crease shade averaged ~0.8)
	ROUGHNESS = 1.0;
	NORMAL = vec3(0.0, 0.0, 1.0);   // faces the camera: sky light arrives evenly; the maps do the shaping
	// sky/ambient: Godot adds ambient * ALBEDO; scale it by how much light the puff lets in on average
	AO = clamp(ambient_lift * (a.r + a.g + a.b + b.r + b.g + b.b) / 3.0 + 0.15, 0.0, 1.0);
	AO_LIGHT_AFFECT = 0.0;
	float e = emission * exp(-v_age / max(emission_decay, 0.01)) * b.a;
	EMISSION = emission_color * e * 1.2 * b.a * b.a * b.a;   // only the hot cores glow (b15/b16: whole puffs went flat orange)
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	sv.xyz /= sv.w;
	float soft = clamp((VERTEX.z - sv.z) / soft_distance, 0.0, 1.0);
	float near = smoothstep(near_fade * 0.5, near_fade * 2.0, -VERTEX.z);
	float far_k = mix(1.0, far_boost, smoothstep(far_start, far_end, -VERTEX.z));
	ALPHA = clamp(a.a * COLOR.a * density * far_k, 0.0, 1.0) * soft * near;
}

void light() {
	// light direction in card space: card x/y are the view x/y rolled by the particle's spin, z points at the camera
	vec3 l = LIGHT;
	float ca = cos(v_rot), sa = sin(v_rot);
	vec3 lc = vec3(l.x * ca + l.y * sa, -l.x * sa + l.y * ca, l.z);
	vec3 p = max(lc, vec3(0.0)), n = max(-lc, vec3(0.0));
	float lit = dot(p * p, v_pos) + dot(n * n, v_neg);   // squared weights sum to 1 for any direction
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * lit * light_gain / PI;   // LIGHT_COLOR carries energy x PI
}
