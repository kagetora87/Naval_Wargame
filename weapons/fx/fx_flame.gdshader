shader_type spatial;
// Rocket flame on a cone mesh along local -Z... +Z (base at z=0, tip at z=1 after scaling): additive,
// unshaded. Scrolling noise breaks the edge and flickers the length; a white-hot core shades to yellow and
// orange toward the edge and tip, with faint shock diamonds near the nozzle. Fresnel fades the silhouette
// so the cone never shows a hard outline.
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

uniform sampler2D noise : filter_linear_mipmap, repeat_enable;
uniform float intensity = 8.0;
uniform float throttle = 1.0;         // 0 = out, 1 = full burn
uniform vec3 core_color : source_color = vec3(1.0, 0.95, 0.85);
uniform vec3 mid_color : source_color = vec3(1.0, 0.55, 0.1);
uniform vec3 edge_color : source_color = vec3(1.0, 0.2, 0.02);
uniform float diamonds = 1.0;
uniform float scroll = 9.0;

varying float v_len;   // 0 at the nozzle .. 1 at the tip
varying vec3 v_n;

void vertex() {
	v_len = clamp(VERTEX.z, 0.0, 1.0);
	v_n = NORMAL;
}

void fragment() {
	vec3 vdir = normalize(-VERTEX);
	float facing = abs(dot(normalize(NORMAL), vdir));
	float rim = pow(facing, 1.55);

	// Dual-octave supersonic exhaust streaks scrolling along the plume axis
	vec2 uv = vec2(UV.x * 2.4, v_len * 0.95 - TIME * scroll * 0.32);
	float n1 = texture(noise, uv).r;
	float n2 = texture(noise, uv * vec2(1.85, 0.72) + vec2(0.41, -TIME * 1.45)).r;
	float streaks = mix(n1, n2, 0.45);
	float fine = smoothstep(0.18, 0.88, n1 * 0.65 + n2 * 0.35);

	// Turbulent flickering flame tongue cutoff at tail
	float len_cut = 1.0 - smoothstep(0.42 + 0.42 * throttle * (0.72 + 0.56 * n2), 1.0, v_len + (streaks - 0.5) * 0.42);
	float core = smoothstep(0.52, 1.0, facing) * (1.0 - smoothstep(0.0, 0.50, v_len));

	// Hot supersonic shear-layer filaments stay brighter than surrounding cool sheath
	vec3 col = mix(edge_color, mid_color, smoothstep(0.08, 0.72, rim * (1.0 - v_len * 0.85) + fine * 0.28));
	col = mix(col, core_color, clamp(core + fine * 0.22 * (1.0 - v_len), 0.0, 1.0));

	// Crisp Mach shock-diamond standing nodes near the rocket nozzle
	float shock_wave = pow(max(0.0, sin(v_len * 44.0 - 0.6)), 3.0);
	float shock_env = (1.0 - smoothstep(0.05, 0.46, v_len)) * smoothstep(0.0, 0.04, v_len) * pow(facing, 1.4);
	float dia = 1.0 + diamonds * 0.65 * shock_wave * shock_env;
	col = mix(col, core_color * 1.15, clamp(diamonds * 0.55 * shock_wave * shock_env, 0.0, 0.85));

	float a = rim * len_cut * (0.42 + 0.88 * fine) * throttle * dia;
	ALBEDO = col * intensity * a;
	ALPHA = 1.0;
}
