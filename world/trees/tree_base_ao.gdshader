shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;
// Soft radial Contact AO disc under each near tree trunk (MultiMesh per model cell).
// Fades smoothly with model_weight() and hides instantly when INSTANCE_CUSTOM.g > 0.5 (cleared tree).
#include "res://world/trees/forest_lod.gdshaderinc"

uniform float depth_bias_m = 0.08;

varying flat float mw;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	if (INSTANCE_CUSTOM.g > 0.5) {
		mw = 0.0;
		VERTEX = vec3(0.0);
	} else {
		mw = model_weight(origin, CAMERA_POSITION_WORLD);
		if (mw <= 0.0) {
			VERTEX = vec3(0.0);
		}
	}
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	float dist = length(view_pos.xyz);
	float bias = min(depth_bias_m, dist * 0.008);
	view_pos.xyz += normalize(-view_pos.xyz) * bias;
	POSITION = PROJECTION_MATRIX * view_pos;
}

void fragment() {
	if (mw <= 0.01) discard;
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	if (r >= 1.0) discard;
	// Tight dark trunk-root contact ring + softer outer canopy ground darkening
	float root_core = 1.0 - smoothstep(0.0, 0.36, r);
	float canopy_halo = 1.0 - smoothstep(0.12, 1.0, r);
	float a = clamp((root_core * 0.42 + canopy_halo * 0.28) * mw, 0.0, 0.62);
	if (a < 0.01) discard;
	ALBEDO = vec3(0.02, 0.03, 0.015);
	ALPHA = a;
}
