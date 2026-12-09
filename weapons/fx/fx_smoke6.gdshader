shader_type spatial;
// Six-way-lit smoke billboard playing a simulated flipbook (tools/fx/smoke6/smoke6.py):
//   smoke6_a: R = lit from the right, G = from the top, B = from the front (camera side), A = opacity
//   smoke6_b: R = lit from the left,  G = from the bottom, B = from behind, A = flame glow
// Each light mixes the six maps by where it sits relative to the card, so lobes shade and self-shadow like a real
// volume (dark undersides, glowing rims against the sun, flame lighting the smoke from inside), instead of a
// flat card with a painted normal. The 8x8 atlas holds two simulated puffs (frames 0-31 and 32-63); each particle
// picks one and may mirror it, so neighbouring puffs differ. Frames play over the particle's life with blending.
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled;

uniform sampler2D map_a : filter_linear_mipmap, repeat_disable;
uniform sampler2D map_b : filter_linear_mipmap, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform float play_hold = 0.5;      // <1 runs the early frames fast: the sim's fire stage spans ~0.5 s, not a fifth of a 20 s puff life (b25: charred crust at 2 s)
uniform float light_gain = 1.1;       // the baked maps top out near 1; real sunlight on smoke reads brighter
uniform float ambient_lift = 0.45;    // sky light: the average of the six maps, so shadowed lobes are not black
uniform vec3 emission_color : source_color = vec3(1.0, 0.45, 0.12);
uniform float emission = 0.0;         // flame glow at birth
uniform float emission_decay = 0.5;   // s
uniform float emission_core = 0.0;    // ember glow in the thick middle (as fx_smoke)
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
varying flat float v_variant;   // 0/1: which simulated puff
varying flat float v_mirror;    // 1 = mirrored left-right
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
	float pick = round(INSTANCE_CUSTOM.z);
	v_variant = mod(pick, 2.0);
	v_mirror = mod(floor(pick / 2.0), 2.0);
}

vec2 cell_uv(float k, vec2 uv) {
	return (uv + vec2(mod(k, 8.0), floor(k / 8.0))) / 8.0;
}

void fragment() {
	float t = clamp(v_age / max(v_life, 0.01), 0.0, 1.0);
	float fk = pow(t, play_hold) * 31.0;
	float k0 = floor(fk), w = fk - k0;
	vec2 uv = v_mirror > 0.5 ? vec2(1.0 - UV.x, UV.y) : UV;
	float base = v_variant * 32.0;
	vec2 u0 = cell_uv(base + k0, uv), u1 = cell_uv(base + min(k0 + 1.0, 31.0), uv);
	vec4 a = mix(texture(map_a, u0), texture(map_a, u1), w);
	vec4 b = mix(texture(map_b, u0), texture(map_b, u1), w);
	// mirrored: what was lit from the right is now lit from the left
	v_pos = v_mirror > 0.5 ? vec3(b.r, a.g, a.b) : a.rgb;
	v_neg = v_mirror > 0.5 ? vec3(a.r, b.g, b.b) : b.rgb;
	// crisper, fuller edges: thin smoke is drawn more opaque than the sim says (b18 critic: hairy fur-ball edges)...
	// soft card border applied before the edge remap, or the remap lifts it back to a straight cut (b28: angular
	// straight-edged puffs at 7 s)
	// round, not square: a square fade drew soft diamonds and boxes once the puff filled the card (b29 at 7 s / RTS)
	float border = 1.0 - smoothstep(0.55, 1.0, length(UV * 2.0 - 1.0));
	float ab = a.a * border;
	float body = smoothstep(0.02, 0.45, ab);
	// ...but its light stays what the sim gave it. The thin edges are lit from every side (b22 maps: ~0.82 at alpha
	// 0.2-0.5 vs ~0.6 in the body), and made opaque at full brightness they drew cream rims round every puff.
	// ab, not a.a: with the raw alpha the edge term hit 1.0 where the border faded the body, a lighter ring
	// round every card (b30: visible round outlines at 7 s and RTS)
	float edge = clamp(ab / max(body, 0.001), 0.0, 1.0);
	ALBEDO = COLOR.rgb * vec3(0.76, 0.8, 0.86) * edge;   // cooler soot: under the warm sun alone it read muddy brown (b20/b21)
	ROUGHNESS = 1.0;
	NORMAL = vec3(0.0, 0.0, 1.0);   // faces the camera: sky light arrives evenly; the maps do the shaping
	// sky/ambient: Godot adds ambient * ALBEDO; scale it by how much light the puff lets in on average
	// b18: 0.15 + 0.35*sum/3 left the sky light at ~0.45, so only the warm sun lit the smoke (muddy brown)
	AO = clamp(0.55 + ambient_lift * (a.r + a.g + a.b + b.r + b.g + b.b) / 6.0, 0.0, 1.0);
	AO_LIGHT_AFFECT = 0.0;
	float e = emission * exp(-v_age / max(emission_decay, 0.01)) * b.a;
	// only the hot cores glow, and the hottest go yellow-white (b18 critic: "cooling lava", no bright core)
	float g = b.a;
	vec3 hot = mix(emission_color, vec3(1.0, 0.82, 0.5), smoothstep(0.55, 0.95, g));
	EMISSION = hot * e * (1.2 * g * g * g + 4.0 * pow(g, 6.0));
	// plus the old smoke's ember glow through the thick middle of each puff, so the young column still reads as
	// fire-lit for its first seconds (b27: without it the 1-2 s fireball went plain black; the old smoke has this
	// term, and on such dark smoke even a little emission sets the colour)
	EMISSION += emission_color * emission * exp(-v_age / max(emission_decay, 0.01)) * smoothstep(0.1, 0.7, a.a) * emission_core;   // reaching out to the edges: from 0.35 the rims stayed dark outlines (b28)
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	sv.xyz /= sv.w;
	float soft = clamp((VERTEX.z - sv.z) / soft_distance, 0.0, 1.0);
	float near = smoothstep(near_fade * 0.5, near_fade * 2.0, -VERTEX.z);
	float far_k = mix(1.0, far_boost, smoothstep(far_start, far_end, -VERTEX.z));
	// crisper billow edges: the sim's soft density falloff read as fur balls (b18 critic)
	// the simulated smoke thins as it spreads (late frames); keep the column dense as the old smoke is (b21 T7 see-through)
	float late = mix(1.0, 1.3, smoothstep(0.3, 0.8, t));
	ALPHA = clamp(body * COLOR.a * density * far_k * late, 0.0, 1.0) * soft * near;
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
