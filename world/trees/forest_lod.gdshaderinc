// Shared by the tree shaders: per-tree hand-over between the near model and the impostor.
// Each tree switches at its own distance (within 9%) by a dither, so no ring of trees pops at once.
uniform float lod_switch = 480.0;   // model -> impostor distance (m)
uniform float lod_margin = 40.0;

float tree_hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

// 1 = model fully shown, 0 = impostor fully shown.
float model_weight(vec3 origin, vec3 cam) {
	float d = distance(origin, cam) * (0.91 + 0.18 * tree_hash(origin.xz));
	return 1.0 - smoothstep(lod_switch - lod_margin, lod_switch + lod_margin, d);
}

float dither(vec2 fragcoord) {
	return fract(52.9829189 * fract(dot(fragcoord, vec2(0.06711056, 0.00583715))));
}

// --- Wind sway, ported from Up the River's tree_wind() (assets/trees/shaders/forest_common.gdshaderinc).
// Drag goes with the square of the wind speed; gusts roll across the forest; vertex colours from
// treegen carry branch weight (g), phase (b) and leaf flutter (a). Wind comes from world/Wind.cs.
uniform vec2 wind_dir = vec2(0.94, 0.33);
uniform float wind_speed = 7.5;
uniform float tree_height = 12.0;

float wind_gust(vec3 origin, float t) {
	return 0.55 + 0.45 * sin(t * 0.37 + origin.x * 0.013 + origin.z * 0.009) * sin(t * 0.13 + origin.z * 0.021);
}

// Whole-tree sway at height fraction h (0 foot .. 1 top), world metres, unscaled tree.
vec3 wind_sway(vec3 origin, float t, float h) {
	vec3 wind = vec3(normalize(wind_dir).x, 0.0, normalize(wind_dir).y);
	float gust = wind_gust(origin, t);
	float push = 0.0002 * wind_speed * wind_speed;
	float stir = clamp(0.1 + wind_speed / 6.0, 0.1, 2.6);
	return wind * h * h * tree_height * (push * (0.75 + 0.5 * gust) + 0.004 * stir * gust * sin(t * 0.9 + origin.x * 0.2 + origin.z * 0.13));
}

// Model-space offset for a model vertex (trunk, branches, leaves).
vec3 tree_wind(vec3 v, vec4 color, mat4 model, float t) {
	vec3 origin = model[3].xyz;
	float s = length(model[0].xyz);
	mat3 basis = mat3(model) / s;
	float gust = wind_gust(origin, t);
	float stir = clamp(0.1 + wind_speed / 6.0, 0.1, 2.6);
	vec3 sway = wind_sway(origin, t, clamp(v.y / tree_height, 0.0, 1.0));
	float branch = color.g * 0.13 * stir * gust * sin(t * 1.9 + color.b * 6.283 + origin.x);
	float flutter = color.a * 0.035 * stir * gust * sin(t * 7.3 + color.b * 41.0 + v.x * 3.1 + v.y * 2.3);
	vec3 world = sway + vec3(branch * 0.8, branch * 0.5 + flutter, branch * 0.6);
	return world * basis;      // transpose of a rotation: world to local (sway already in tree metres)
}
