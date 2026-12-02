shader_type spatial;
global uniform float sky_water_light;
render_mode cull_disabled, skip_vertex_transform, specular_disabled;

// Hemi-octahedral impostor: a camera-facing quad showing four neighbouring frames of an 8 x 8 atlas
// rendered from the LOD0 model by tools/treegen.py. Frames are picked in the tree's own space, so
// each instance's yaw is honoured.

#include "res://shaders/river_common.gdshaderinc"
#include "res://shaders/forest_common.gdshaderinc"

uniform sampler2D imp_a : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D imp_n : filter_linear_mipmap, repeat_disable;
uniform vec3 imp_centre = vec3(0.0, 6.0, 0.0);
uniform float imp_radius = 8.0;

const float GRID = 8.0;

varying flat vec2 frame_base;
varying flat vec2 frame_mix;
varying flat vec3 tint;
varying mat3 world_basis;

vec2 frame_uv(vec2 uv, vec2 offset) {
	return (frame_base + offset + uv) / GRID;
}

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float s = length(MODEL_MATRIX[0].xyz);
	mat3 rot = mat3(MODEL_MATRIX) / s;
	vec3 centre = origin + rot * imp_centre * s;
	vec3 view = CAMERA_POSITION_WORLD - centre;
	if (CAMERA_POSITION_WORLD.y < river_water_level(CAMERA_POSITION_WORLD.x)) {
		view.y = abs(view.y);             // the mirror camera sits below the water and sees the same side
	}
	view = normalize(view);
	vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), view));
	// Upright from anywhere near level, so the foot of the trunk stays on its spot on the ground.
	vec3 up = normalize(mix(vec3(0.0, 1.0, 0.0), cross(view, right), smoothstep(0.25, 0.6, abs(view.y))));
	// Hung from the foot, not the middle: however the quad tilts, the trunk's foot stays on its spot.
	float above = (centre.y - origin.y) * sqrt(max(1.0 - view.y * view.y, 0.0));
	vec3 world = vec3(centre.x, origin.y, centre.z) + up * above + (right * VERTEX.x + up * VERTEX.y) * imp_radius * 2.0 * s;
	vec2 lw = lod_weights(origin, CAMERA_POSITION_WORLD);
	lod_in = lw.x;
	lod_out = lw.y;
	if (lw.x <= 0.0 || lw.y <= 0.0) {
		world = vec3(0.0);
	}
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	NORMAL = (VIEW_MATRIX * vec4(view, 0.0)).xyz;

	// World view direction to the generator's axes (z up), then to a frame.
	vec3 l = view * rot;
	vec3 d = vec3(l.x, -l.z, max(l.y, 0.0));
	vec2 o = d.xy / (abs(d.x) + abs(d.y) + d.z + 1e-5);
	vec2 g = vec2(o.x + o.y, o.x - o.y) * 0.5 + 0.5;
	g = clamp(g * GRID - 0.5, 0.0, GRID - 1.001);
	frame_base = floor(g);
	frame_mix = fract(g);
	world_basis = rot;
	tint = mix(vec3(1.06, 1.0, 0.82), vec3(0.88, 1.0, 1.04), INSTANCE_CUSTOM.r);
}

void fragment() {
	if (lod_hidden(FRAGCOORD.xy, lod_in, lod_out, TIME)) {
		discard;
	}
	float wx = frame_mix.x, wy = frame_mix.y;
	vec4 a00 = texture(imp_a, frame_uv(UV, vec2(0.0, 0.0)));
	vec4 a10 = texture(imp_a, frame_uv(UV, vec2(1.0, 0.0)));
	vec4 a01 = texture(imp_a, frame_uv(UV, vec2(0.0, 1.0)));
	vec4 a11 = texture(imp_a, frame_uv(UV, vec2(1.0, 1.0)));
	vec4 c = mix(mix(a00, a10, wx), mix(a01, a11, wx), wy);
	// Coverage falls away down the mips, and a trunk is the first thing to go: keep it. The moving
	// threshold turns the crown's edge into a soft fringe, like the loose cards of the near models.
	float keep = mix(1.0, 0.33, smoothstep(0.5, 3.5, textureQueryLod(imp_a, frame_uv(UV, vec2(0.0))).x));
	if (c.a < keep * mix(0.3, 0.42, lod_noise(FRAGCOORD.xy, TIME))) {
		discard;
	}
	vec3 n = texture(imp_n, frame_uv(UV, vec2(step(0.5, wx), step(0.5, wy)))).xyz * 2.0 - 1.0;     // the nearest frame is enough for a far crown
	vec3 local = vec3(n.x, n.z, -n.y);        // generator axes to y up
	// Lit as tree_leaf.gdshader lights its cards, so the two sides of the handover agree.
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(world_basis * local + vec3(0.0, 0.7, 0.0)), 0.0)).xyz);
	// Self-shade: a crown is darker low down and in its ragged edge, where it's in its own and its neighbours' shade. Without it a
	// hillside of impostors reads as one flat pale felt; with it the lit tops stand out over darker gaps, as a real forest does from afar.
	float h = clamp(1.0 - UV.y, 0.0, 1.0);
	float shade = mix(0.58, 1.04, smoothstep(0.12, 0.8, h)) * mix(0.72, 1.0, smoothstep(0.45, 0.95, c.a));
	vec3 skin = min(c.rgb, vec3(0.8)) * shade;
	ALBEDO = skin * tint;
	ROUGHNESS = 0.8;
	EMISSION = skin * tint * 0.05 * sky_water_light;
	BACKLIGHT = skin * vec3(0.8, 1.0, 0.5) * 0.2;
}
