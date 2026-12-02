shader_type spatial;
// Placeholder terrain shading for the ocean prototype: rock by slope, scrub on flats, sand at the
// waterline, pale seabed below. Real texture sets come with the landmass milestone.

uniform sampler2D height_tex : filter_linear, repeat_disable;
uniform sampler2D detail_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 terrain_rect;
uniform float texel_world = 15.6;

varying vec3 v_world;
varying float v_slope;

float h_at(vec2 uv) {
	return textureLod(height_tex, uv, 0.0).r;
}

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec2 uv = (wp.xz - terrain_rect.xy) / terrain_rect.zw;
	float t = 1.0 / float(textureSize(height_tex, 0).x);
	float h = h_at(uv);
	float hx = h_at(uv + vec2(t, 0.0)) - h_at(uv - vec2(t, 0.0));
	float hz = h_at(uv + vec2(0.0, t)) - h_at(uv - vec2(0.0, t));
	vec3 n = normalize(vec3(-hx, 2.0 * texel_world, -hz));
	VERTEX.y = h;
	NORMAL = n;
	v_world = vec3(wp.x, h, wp.z);
	v_slope = 1.0 - n.y;
}

void fragment() {
	vec3 wp = v_world;
	float d1 = texture(detail_tex, wp.xz / 37.0).r;
	float d2 = texture(detail_tex, wp.xz / 9.0).r;
	float d3 = texture(detail_tex, vec2(wp.x + wp.z, wp.y * 3.0) / 41.0).r; // strata on cliffs
	float detail = d1 * 0.6 + d2 * 0.4;

	vec3 rock = mix(vec3(0.14, 0.13, 0.12), vec3(0.33, 0.29, 0.25), d3 * 0.7 + detail * 0.3);
	vec3 scrub = mix(vec3(0.11, 0.16, 0.06), vec3(0.27, 0.31, 0.12), detail);
	vec3 sand = mix(vec3(0.64, 0.57, 0.43), vec3(0.78, 0.71, 0.55), d2);
	vec3 seabed = mix(vec3(0.52, 0.50, 0.40), vec3(0.66, 0.62, 0.48), detail);

	float slope = v_slope + (detail - 0.5) * 0.12;
	vec3 col = mix(scrub, rock, smoothstep(0.05, 0.16, slope));
	col = mix(col, rock * 0.85 + 0.1, smoothstep(170.0, 260.0, wp.y + detail * 60.0));
	float beach = (1.0 - smoothstep(1.5, 4.5, wp.y + detail * 2.0)) * (1.0 - smoothstep(0.1, 0.35, slope));
	col = mix(col, sand, beach);
	col = mix(col, seabed, 1.0 - smoothstep(-1.5, 0.5, wp.y));
	// Wet band just above the waterline.
	col *= mix(1.0, 0.7, (1.0 - smoothstep(0.0, 1.8, wp.y)) * smoothstep(-0.5, 0.0, wp.y));

	ALBEDO = col;
	ROUGHNESS = mix(0.92, 0.75, beach);
	vec3 bump = vec3(d2 - 0.5, 0.0, d1 - 0.5) * 0.6;
	NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(bump, 0.0)).xyz * 0.5);
}
