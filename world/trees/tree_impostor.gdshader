shader_type spatial;
render_mode cull_disabled, skip_vertex_transform, specular_disabled;
// Hemi-octahedral impostor (8 x 8 atlas rendered from the LOD0 model by Up the River's treegen):
// a camera-facing quad blending four neighbouring frames, honouring each tree's yaw, hung from the
// trunk foot so it stays planted. Fades in where the near model fades out (forest_lod.gdshaderinc).
#include "res://world/trees/forest_lod.gdshaderinc"

uniform sampler2D imp_a : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D imp_n : filter_linear_mipmap, repeat_disable;
uniform vec3 imp_centre = vec3(0.0, 6.0, 0.0);
uniform float imp_radius = 8.0;
uniform vec3 leaf_tone = vec3(1.0);

const float GRID = 8.0;

varying flat vec2 frame_base;
varying flat vec2 frame_mix;
varying flat vec3 tint;
varying flat float iw;
varying mat3 world_basis;

vec2 frame_uv(vec2 uv, vec2 offset) {
	return (frame_base + offset + uv) / GRID;
}

void vertex() {
	if (INSTANCE_CUSTOM.g > 0.5) {
		iw = 0.0;
		VERTEX = vec3(0.0);
		NORMAL = vec3(0.0, 1.0, 0.0);
		frame_base = vec2(0.0);
		frame_mix = vec2(0.0);
		world_basis = mat3(1.0);
		tint = vec3(1.0);
	} else {
		vec3 origin = MODEL_MATRIX[3].xyz;
		float s = length(MODEL_MATRIX[0].xyz);
		mat3 rot = mat3(MODEL_MATRIX) / s;
		vec3 centre = origin + rot * imp_centre * s;
		vec3 view = normalize(CAMERA_POSITION_WORLD - centre);
		vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), view));
		vec3 up = normalize(mix(vec3(0.0, 1.0, 0.0), cross(view, right), smoothstep(0.25, 0.6, abs(view.y))));
		float above = (centre.y - origin.y) * sqrt(max(1.0 - view.y * view.y, 0.0));
		vec3 world = vec3(centre.x, origin.y, centre.z) + up * above + (right * VERTEX.x + up * VERTEX.y) * imp_radius * 2.0 * s;
		// Same sway as the models: the quad's top follows the tip, its foot stays planted.
		float tq = clamp(VERTEX.y + 0.5, 0.0, 1.0);
		world += wind_sway(origin, TIME, tq) * s;
		iw = 1.0 - model_weight(origin, CAMERA_POSITION_WORLD);
		if (iw <= 0.0) world = vec3(0.0);
		VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
		NORMAL = (VIEW_MATRIX * vec4(view, 0.0)).xyz;
		vec3 l = view * rot;
		vec3 d = vec3(l.x, -l.z, max(l.y, 0.0));
		vec2 o = d.xy / (abs(d.x) + abs(d.y) + d.z + 1e-5);
		vec2 g = vec2(o.x + o.y, o.x - o.y) * 0.5 + 0.5;
		g = clamp(g * GRID - 0.5, 0.0, GRID - 1.001);
		frame_base = floor(g);
		frame_mix = fract(g);
		world_basis = rot;
		tint = mix(vec3(1.06, 1.0, 0.82), vec3(0.88, 1.0, 1.04), INSTANCE_CUSTOM.r) * leaf_tone;
	}
}

void fragment() {
	if (dither(FRAGCOORD.xy) >= iw) discard;
	float wx = frame_mix.x, wy = frame_mix.y;
	vec4 a00 = texture(imp_a, frame_uv(UV, vec2(0.0, 0.0)));
	vec4 a10 = texture(imp_a, frame_uv(UV, vec2(1.0, 0.0)));
	vec4 a01 = texture(imp_a, frame_uv(UV, vec2(0.0, 1.0)));
	vec4 a11 = texture(imp_a, frame_uv(UV, vec2(1.0, 1.0)));
	vec4 c = mix(mix(a00, a10, wx), mix(a01, a11, wx), wy);
	float keep = mix(1.0, 0.33, smoothstep(0.5, 3.5, textureQueryLod(imp_a, frame_uv(UV, vec2(0.0))).x));
	if (c.a < keep * 0.36) discard;
	vec3 n = texture(imp_n, frame_uv(UV, vec2(step(0.5, wx), step(0.5, wy)))).xyz * 2.0 - 1.0;
	vec3 local = vec3(n.x, n.z, -n.y);
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(world_basis * local + vec3(0.0, 0.7, 0.0)), 0.0)).xyz);
	float h = clamp(1.0 - UV.y, 0.0, 1.0);
	float shade = mix(0.58, 1.04, smoothstep(0.12, 0.8, h)) * mix(0.72, 1.0, smoothstep(0.45, 0.95, c.a));
	vec3 skin = min(c.rgb, vec3(0.8)) * shade;
	ALBEDO = skin * tint;
	ROUGHNESS = 0.8;
	BACKLIGHT = skin * vec3(0.8, 1.0, 0.5) * 0.2;
}
