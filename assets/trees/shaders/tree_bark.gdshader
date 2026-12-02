shader_type spatial;
render_mode cull_back, specular_schlick_ggx;

// Trunks and branches. UV is in metres of bark. INSTANCE_CUSTOM: r = tint, g = model height,
// ba = ground gradient in model axes, which shears the root plate onto the slope.
// COLOR.a = how far this point of a branch's fillet has gone over to its parent's bark, whose
// coordinates are in UV2: bark runs through the join with no seam at the hem.

#include "res://shaders/river_common.gdshaderinc"
#include "res://shaders/forest_common.gdshaderinc"

uniform sampler2D bark_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D bark_n : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float bark_tone = 1.0;
uniform float bark_far = 1.0;     // tone past 130 m: pale birch stems otherwise stand out as bare poles

varying float ao;
varying float tone;
varying float base_y;
varying float join;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	vec2 lw = lod_weights(origin, CAMERA_POSITION_WORLD);
	lod_in = lw.x;
	lod_out = lw.y;
	base_y = VERTEX.y;
	if (lw.x <= 0.0 || lw.y <= 0.0) {
		VERTEX = vec3(0.0);
	} else {
		VERTEX.y += (1.0 - smoothstep(0.15, 1.8, VERTEX.y)) * dot(INSTANCE_CUSTOM.ba, VERTEX.xz);
		float s = length(MODEL_MATRIX[0].xyz);
		VERTEX += tree_wind(VERTEX, vec4(COLOR.rgb, 0.0), origin, mat3(MODEL_MATRIX) / s, INSTANCE_CUSTOM.g);
	}
	ao = COLOR.r;
	join = COLOR.a;
	float range = forest_force_distance >= 0.0 ? forest_force_distance : distance(origin.xz, forest_camera.xz);
	tone = mix(0.86, 1.1, INSTANCE_CUSTOM.r) * mix(1.0, bark_far, smoothstep(30.0, 130.0, range));
}

void fragment() {
	if (lod_hidden(FRAGCOORD.xy, lod_in, lod_out, TIME)) {
		discard;
	}
	vec4 nr = texture(bark_n, UV);
	vec3 skin = texture(bark_a, UV).rgb;
	if (join > 0.003) {
		nr = mix(nr, texture(bark_n, UV2), join);
		skin = mix(skin, texture(bark_a, UV2).rgb, join);
	}
	vec3 bark = skin * tone * bark_tone * mix(0.7, 1.0, ao);
	// Soil splashed up the bottom of the trunk, broken by the bark's own relief, so the root line
	// meets the ground as a blend rather than a cut edge.
	float soil = 1.0 - smoothstep(0.05, 0.55, base_y + (nr.x + nr.y - 1.0) * 0.45);
	ALBEDO = mix(bark, vec3(0.13, 0.10, 0.075), soil * 0.85);
	NORMAL_MAP = vec3(nr.xy, 1.0);
	NORMAL_MAP_DEPTH = 1.3;
	ROUGHNESS = nr.z;
	SPECULAR = 0.35;
	AO = nr.w * ao;
	AO_LIGHT_AFFECT = 0.5;
}
