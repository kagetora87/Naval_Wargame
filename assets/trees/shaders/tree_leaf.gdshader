shader_type spatial;
global uniform float sky_water_light;
render_mode cull_disabled, specular_disabled;

// Alpha-cut leaf cards. Normals come from the crown shell, so foliage shades as a soft mass
// rather than a pile of planes. INSTANCE_CUSTOM: r = tint, g = height of the model in metres.

#include "res://shaders/river_common.gdshaderinc"
#include "res://shaders/forest_common.gdshaderinc"

uniform sampler2D leaf_a : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D leaf_n : filter_linear_mipmap_anisotropic, repeat_disable;

varying vec3 tint;
varying float ao;
varying float above_base;
varying float prune;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	vec2 lw = lod_weights(origin, CAMERA_POSITION_WORLD);
	lod_in = lw.x;
	lod_out = lw.y;
	if (lw.x <= 0.0 || lw.y <= 0.0) {
		VERTEX = vec3(0.0);
	} else {
		float s = length(MODEL_MATRIX[0].xyz);
		VERTEX += tree_wind(VERTEX, COLOR, origin, mat3(MODEL_MATRIX) / s, INSTANCE_CUSTOM.g);
		// Self-pruned lower crowns (Takeru, 2026-11-14: "trees with the foliage right at the ground level" read as sunk):
		// in a closed stand the lowest branches die off, so no foliage below 12-20% of the tree's height, at least 1.4 m.
		above_base = (mat3(MODEL_MATRIX) * VERTEX).y;
		float h = INSTANCE_CUSTOM.g * s;
		prune = clamp(h * mix(0.12, 0.2, fract(sin(dot(origin.xz, vec2(7.13, 3.71))) * 9137.5)), 1.4, 4.5);
	}
	NORMAL = normalize(NORMAL + vec3(0.0, 0.7, 0.0));      // undersides still see the sky, or shade goes black
	ao = COLOR.r;
	tint = mix(vec3(1.06, 1.0, 0.82), vec3(0.88, 1.0, 1.04), INSTANCE_CUSTOM.r) * mix(0.9, 1.08, fract(INSTANCE_CUSTOM.r * 7.3));
}

void fragment() {
	if (lod_hidden(FRAGCOORD.xy, lod_in, lod_out, TIME)) {
		discard;
	}
	if (above_base < prune) {
		discard;
	}
	vec4 c = texture(leaf_a, UV);
	// Coverage falls away down the mips: a lower threshold keeps distant crowns from going thin.
	float lod = textureQueryLod(leaf_a, UV).x;
	if (c.a < mix(0.5, 0.3, clamp(lod / 5.0, 0.0, 1.0))) {
		discard;
	}
	vec4 nr = texture(leaf_n, UV);
	ALBEDO = c.rgb * tint * mix(0.82, 1.0, ao);
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;     // both faces of a card share the shell normal
	NORMAL_MAP = vec3(nr.xy, 1.0);
	NORMAL_MAP_DEPTH = 0.6;
	ROUGHNESS = max(nr.z, 0.62);
	AO = ao;
	AO_LIGHT_AFFECT = 0.25;        // the critic, gate 4: spruce read near-black up close
	EMISSION = c.rgb * tint * (nr.w * 0.22 + 0.12) * sky_water_light;           // sky through the leaf: undersides never go to black
	BACKLIGHT = c.rgb * vec3(0.8, 1.0, 0.5) * nr.w * 0.42;
}
