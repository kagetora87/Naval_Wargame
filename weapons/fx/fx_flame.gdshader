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
uniform vec3 mid_color : source_color = vec3(1.0, 0.7, 0.25);
uniform vec3 edge_color : source_color = vec3(1.0, 0.32, 0.06);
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
	float rim = pow(facing, 1.6);
	vec2 uv = vec2(UV.x * 2.0, v_len * 1.2 - TIME * scroll * 0.25);
	float n = texture(noise, uv).r;
	float n2 = texture(noise, uv * vec2(1.7, 0.6) + vec2(0.37, -TIME * 1.3)).r;
	float len_cut = 1.0 - smoothstep(0.45 + 0.4 * throttle * (0.8 + 0.4 * n2), 1.0, v_len + (n - 0.5) * 0.35);
	float core = smoothstep(0.55, 1.0, facing) * (1.0 - smoothstep(0.0, 0.45, v_len));
	vec3 col = mix(edge_color, mid_color, smoothstep(0.1, 0.7, rim * (1.0 - v_len)));
	col = mix(col, core_color, core);
	float dia = 1.0 + diamonds * 0.35 * smoothstep(0.6, 1.0, sin(v_len * 40.0)) * (1.0 - smoothstep(0.1, 0.3, v_len)) * facing;
	float a = rim * len_cut * (0.6 + 0.6 * n) * throttle * dia;
	ALBEDO = col * intensity * a;
	ALPHA = 1.0;
}
