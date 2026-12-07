shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;
// Near trunk-root Contact AO + low-cost non-dynamic baked RTS canopy ground shadow.
// Uses distance-scaled view-space depth bias so shadows stay cleanly above CDLOD terrain
// from close-up to 3500 m RTS altitude. Hidden instantly when INSTANCE_CUSTOM.g > 0.5.
#include "res://world/trees/forest_lod.gdshaderinc"

uniform vec2 shadow_offset = vec2(0.28, 0.22); // baked sun-projected canopy shadow offset in UV space

varying flat float v_near_ao;
varying flat float v_rts_sh;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	if (INSTANCE_CUSTOM.g > 0.5) {
		v_near_ao = 0.0;
		v_rts_sh = 0.0;
		VERTEX = vec3(0.0);
	} else {
		float d = distance(origin, CAMERA_POSITION_WORLD);
		v_near_ao = 1.0 - smoothstep(280.0, 560.0, d);
		// Fade baked RTS shadow in smoothly as camera pulls up (55..180 m) and out at horizon (2200..3500 m)
		v_rts_sh = smoothstep(55.0, 180.0, d) * (1.0 - smoothstep(2200.0, 3500.0, d));
		if (v_near_ao <= 0.005 && v_rts_sh <= 0.005) {
			VERTEX = vec3(0.0);
		}
	}
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	float dist = length(view_pos.xyz);
	float bias = clamp(dist * 0.009, 0.16, 3.2);
	view_pos.xyz += normalize(-view_pos.xyz) * bias;
	POSITION = PROJECTION_MATRIX * view_pos;
}

void fragment() {
	if (v_near_ao <= 0.005 && v_rts_sh <= 0.005) discard;
	vec2 p = UV * 2.0 - 1.0;

	// 1. Tight near-field trunk root Contact AO (centered on trunk at p = 0)
	float r_root = length(p) * 2.1;
	float root_core = 1.0 - smoothstep(0.0, 0.44, r_root);
	float canopy_halo = 1.0 - smoothstep(0.10, 1.0, r_root);
	float near_a = (root_core * 0.68 + canopy_halo * 0.36) * v_near_ao;

	// 2. Low-cost baked directional RTS ground shadow (softly offset along sun vector)
	vec2 ps = (p - shadow_offset) * vec2(1.02, 1.22);
	float r_sh = length(ps);
	float rts_a = (1.0 - smoothstep(0.05, 0.88, r_sh)) * 0.64 * v_rts_sh;

	float a = clamp(max(near_a, rts_a) + min(near_a, rts_a) * 0.25, 0.0, 0.82);
	if (a < 0.01) discard;
	ALBEDO = vec3(0.01, 0.018, 0.01);
	ALPHA = a;
}
