shader_type spatial;
render_mode cull_back;
// Trunks and branches of the near tree models. UV is in metres of bark.
#include "res://world/trees/forest_lod.gdshaderinc"

uniform sampler2D bark_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D bark_n : filter_linear_mipmap_anisotropic, repeat_enable;

varying flat float mw;
varying float ao;
varying float base_y;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	if (INSTANCE_CUSTOM.g > 0.5) {
		mw = 0.0;
		VERTEX = vec3(0.0);
		ao = 1.0;
		base_y = 0.0;
	} else {
		mw = model_weight(origin, CAMERA_POSITION_WORLD);
		if (mw <= 0.0) VERTEX = vec3(0.0);
		ao = COLOR.r;
		base_y = VERTEX.y;
		VERTEX += tree_wind(VERTEX, COLOR, MODEL_MATRIX, TIME);
	}
}

void fragment() {
	if (dither(FRAGCOORD.xy) >= mw) discard;
	vec4 nr = texture(bark_n, UV);
	vec3 bark = texture(bark_a, UV).rgb * mix(0.7, 1.0, ao);
	float soil = 1.0 - smoothstep(0.05, 0.55, base_y + (nr.x + nr.y - 1.0) * 0.45);
	ALBEDO = mix(bark, vec3(0.13, 0.10, 0.075), soil * 0.85);
	NORMAL_MAP = vec3(nr.xy, 1.0);
	NORMAL_MAP_DEPTH = 1.3;
	ROUGHNESS = nr.z;
	SPECULAR = 0.35;
	AO = nr.w * ao;
	AO_LIGHT_AFFECT = 0.5;
}
