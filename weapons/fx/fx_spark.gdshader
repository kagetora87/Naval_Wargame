shader_type spatial;
// Hot sparks, embers and glow points: additive, unshaded, velocity-stretched when the process shader aligns Y
// to the velocity. Brightness cools with age (white -> orange -> dull red).
// fog_disabled: distance fog on an additive quad adds haze over the whole card, which shows as a pale square
// around every far flash.
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled, fog_disabled;

uniform float intensity = 6.0;
uniform float cool_time = 0.8;        // s to cool to dull red
uniform bool aligned = true;
uniform float min_angle = 0.0012;
uniform vec3 hot_color : source_color = vec3(1.0, 0.85, 0.55);
uniform vec3 cold_color : source_color = vec3(0.9, 0.22, 0.03);
uniform float flicker = 0.0;

varying float v_age;
varying float v_seed;

void vertex() {
	vec3 pos = MODEL_MATRIX[3].xyz;
	vec3 to_cam = normalize(INV_VIEW_MATRIX[3].xyz - pos);
	float cam_dist = length(INV_VIEW_MATRIX[3].xyz - pos);
	float sx = max(length(MODEL_MATRIX[0].xyz), cam_dist * min_angle);
	mat4 world;
	if (aligned) {
		vec3 yv = MODEL_MATRIX[1].xyz;
		float sy = max(length(yv), sx);
		vec3 y = normalize(yv);
		vec3 x = cross(y, to_cam);
		x = length(x) > 1e-4 ? normalize(x) : normalize(INV_VIEW_MATRIX[0].xyz);
		world = mat4(vec4(x * sx, 0.0), vec4(y * sy, 0.0), vec4(cross(x, y), 0.0), vec4(pos, 1.0));
	} else {
		world = mat4(vec4(normalize(INV_VIEW_MATRIX[0].xyz) * sx, 0.0), vec4(normalize(INV_VIEW_MATRIX[1].xyz) * sx, 0.0), vec4(normalize(INV_VIEW_MATRIX[2].xyz), 0.0), vec4(pos, 1.0));
	}
	MODELVIEW_MATRIX = VIEW_MATRIX * world;
	v_age = INSTANCE_CUSTOM.y;
	v_seed = INSTANCE_CUSTOM.z;
}

void fragment() {
	vec2 c = UV * 2.0 - 1.0;
	float d = length(c * vec2(1.0, aligned ? 1.0 : 1.0));
	// falls to exactly zero at the quad edge (a plain gaussian leaves a faint square on big flashes)
	float core = max(exp(-d * d * 7.0) - exp(-7.0), 0.0) * (1.0 - smoothstep(0.8, 1.0, d));
	float t = clamp(v_age / cool_time, 0.0, 1.0);
	vec3 col = mix(hot_color, cold_color, t);
	float fl = 1.0 - flicker * 0.5 * (1.0 + sin(TIME * 23.0 + v_seed * 17.0));
	ALBEDO = col * intensity * (1.0 - t * 0.7) * fl * core * COLOR.a;
	ALPHA = 1.0;
}
