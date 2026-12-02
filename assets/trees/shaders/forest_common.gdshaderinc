// Shared by every forest shader: per-tree LOD dither and wind. See scripts/River/Forest.cs.
// forest_camera trails the real camera, so small back-and-forth moves change no tree's fade.
// Each LOD's MultiMesh holds a superset of the trees it draws. The exact per-tree choice happens
// here, from the distance to the game camera, so the two sides of a swap dither into each other.

global uniform vec3 forest_camera;
global uniform vec2 wind_blow;
global uniform float forest_force_distance;   // negative in play; the QA tools set it to pin every tree to one LOD
global uniform float forest_thin;             // 0 in play. A comparison switch: this share of trees is left out, the same ones at every range

uniform float lod_begin = 0.0;
uniform float lod_end = 40.0;
uniform float lod_margin = 5.0;       // half width of the crossfade in at lod_begin
uniform float lod_end_margin = 5.0;   // and out at lod_end
uniform bool lod_mirror = false;      // drawn in the water's mirror pass from zero range

varying float lod_in;
varying float lod_out;

// x fades this LOD in, y fades it out. Either at zero: the tree is outside this LOD's range and the
// caller collapses the vertex.
vec2 lod_weights(vec3 origin, vec3 camera_world) {
	// Thinning for the comparison (Takeru, 2026-11-11): a tree is in or out by a hash of its own spot, so near model and far
	// picture agree and nothing pops. Trees within 45 m of the water stay, so the shoreline keeps its edge.
	if (forest_thin > 0.0 && fract(sin(dot(floor(origin.xz * 4.0), vec2(41.3, 289.1))) * 43758.5453) < forest_thin
			&& river_bank_distance(origin.x, origin.z) > 45.0) {
		return vec2(0.0);
	}
	float d = forest_force_distance;
	if (d < 0.0) {
		// Each tree changes at its own distance, within 9%, so no ring of trees turns over together.
		d = distance(origin.xz, forest_camera.xz) * (0.91 + 0.18 * fract(sin(dot(origin.xz, vec2(12.9898, 78.233))) * 43758.5453));
	}
	float fade_in = lod_begin > 0.0 ? smoothstep(lod_begin - lod_margin, lod_begin + lod_margin, d) : 1.0;
	float fade_out = 1.0 - smoothstep(lod_end - lod_end_margin, lod_end + lod_end_margin, d);
	if (lod_mirror && camera_world.y < river_water_level(camera_world.x)) {
		fade_in = 1.0;
	}
	return vec2(fade_in, fade_out);
}

// A pattern that moves every frame, so FSR 2 averages it into a fade instead of a halftone.
float lod_noise(vec2 fragcoord, float time) {
	vec2 f = fragcoord + 5.588238 * mod(floor(time * 60.0), 16.0);
	return fract(52.9829189 * fract(dot(f, vec2(0.06711056, 0.00583715))));
}

bool lod_hidden(vec2 fragcoord, float fade_in, float fade_out, float time) {
	float n = lod_noise(fragcoord, time);
	return n >= fade_in || n < 1.0 - fade_out;
}

// Local-space offset. COLOR: g bend weight, b branch phase, a leaf flutter.
vec3 tree_wind(vec3 v, vec4 color, vec3 origin, mat3 basis, float height) {
	float t = river_time;
	float gust = 0.55 + 0.45 * sin(t * 0.37 + origin.x * 0.013 + origin.z * 0.009) * sin(t * 0.13 + origin.z * 0.021);
	// Drag on a crown goes with the square of the wind: a tree leans well over in a gale and barely stirs in a breeze.
	float speed = length(wind_blow);
	vec3 wind = speed > 0.01 ? vec3(wind_blow.x, 0.0, wind_blow.y) / speed : vec3(0.9, 0.0, 0.43);
	float h = clamp(v.y / height, 0.0, 1.0);
	float push = 0.0002 * speed * speed;
	float stir = clamp(0.1 + speed / 6.0, 0.1, 2.6);
	float sway = h * h * height * (push * (0.75 + 0.5 * gust) + 0.004 * stir * gust * sin(t * 0.9 + origin.x * 0.2 + origin.z * 0.13));
	float branch = color.g * 0.13 * stir * gust * sin(t * 1.9 + color.b * 6.283 + origin.x);
	float flutter = color.a * 0.035 * stir * gust * sin(t * 7.3 + color.b * 41.0 + v.x * 3.1 + v.y * 2.3);
	vec3 world = wind * sway + vec3(branch * 0.8, branch * 0.5 + flutter, branch * 0.6);
	return world * basis;      // transpose of a rotation: world to local
}
