shader_type spatial;
render_mode cull_disabled, depth_draw_opaque;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float roughness_val : hint_range(0.0, 1.0) = 0.88;
uniform float metallic_val : hint_range(0.0, 1.0) = 0.02;
uniform float depth_bias_m = 0.35;

void vertex() {
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 delta = CAMERA_POSITION_WORLD - world_pos;
	float dist = length(delta);
	if (dist > 0.1) {
		vec3 to_cam = delta / dist;
		float bias = min(depth_bias_m, dist * 0.010);
		vec3 local_dir = (inverse(MODEL_MATRIX) * vec4(to_cam, 0.0)).xyz;
		VERTEX += local_dir * bias;
	}
}

void fragment() {
	vec4 tex = texture(albedo_tex, UV);
	ALBEDO = tex.rgb;
	ROUGHNESS = roughness_val;
	METALLIC = metallic_val;
}
