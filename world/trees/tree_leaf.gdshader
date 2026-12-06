shader_type spatial;
render_mode cull_disabled, specular_disabled;
// Alpha-cut leaf cards of the near tree models (from Up the River's treegen). Normals lean to the
// crown shell so foliage shades as a soft mass. INSTANCE_CUSTOM.r = tint.
#include "res://world/trees/forest_lod.gdshaderinc"

uniform sampler2D leaf_a : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D leaf_n : filter_linear_mipmap_anisotropic, repeat_disable;
uniform vec3 leaf_tone = vec3(1.0);

varying flat float mw;
varying vec3 tint;
varying float ao;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	if (INSTANCE_CUSTOM.g > 0.5) {
		mw = 0.0;
		VERTEX = vec3(0.0);
		ao = 1.0;
		tint = vec3(1.0);
	} else {
		mw = model_weight(origin, CAMERA_POSITION_WORLD);
		if (mw <= 0.0) VERTEX = vec3(0.0);
		NORMAL = normalize(NORMAL + vec3(0.0, 0.7, 0.0));
		VERTEX += tree_wind(VERTEX, COLOR, MODEL_MATRIX, TIME);
		ao = COLOR.r;
		tint = mix(vec3(1.06, 1.0, 0.82), vec3(0.88, 1.0, 1.04), INSTANCE_CUSTOM.r) * leaf_tone;
	}
}

void fragment() {
	if (dither(FRAGCOORD.xy) >= mw) discard;
	vec4 c = texture(leaf_a, UV);
	float lod = textureQueryLod(leaf_a, UV).x;
	if (c.a < mix(0.5, 0.3, clamp(lod / 5.0, 0.0, 1.0))) discard;
	vec4 nr = texture(leaf_n, UV);
	ALBEDO = c.rgb * tint * mix(0.82, 1.0, ao);
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
	NORMAL_MAP = vec3(nr.xy, 1.0);
	NORMAL_MAP_DEPTH = 0.6;
	ROUGHNESS = max(nr.z, 0.62);
	AO = ao;
	AO_LIGHT_AFFECT = 0.25;
	BACKLIGHT = c.rgb * vec3(0.8, 1.0, 0.5) * nr.w * 0.42;
}
