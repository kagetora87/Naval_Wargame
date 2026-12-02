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
