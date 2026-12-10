// Heat marks on ship parts (ships/damage, spec docs/specs/part_damage_design_spec.md section 3), drawn as a
// material overlay over the part's own material. Every source is in ship space: blasts scorch at once (soot near,
// brown, faint yellowing far out); fires grow their marks over time and reach further UP than sideways (soot
// tongues), then burn the paint off. Steel: dark mill scale, rust bloom and thin heat-tint bands. Aluminium:
// chalky white oxide. Composite: black-brown char with pale fibre. Dull orange glow only on metal in the fire.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, shadows_disabled;

#define MAXS 8
uniform mat4 world_to_ship;
uniform int count = 0;
uniform int material = 0;           // 0 steel, 1 aluminium, 2 composite
uniform vec4 src_pos[MAXS];         // xyz ship space, w reach (m)
uniform vec4 src_heat[MAXS];        // x blast scorch 0..1, y fire growth 0..1, z burn-off 0..1, w glow 0..1
uniform float up_stretch = 2.2;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;

varying vec3 sp;
varying vec3 sn;

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	sp = (world_to_ship * vec4(wp, 1.0)).xyz;
	sn = normalize(mat3(world_to_ship) * (mat3(MODEL_MATRIX) * NORMAL));
}

float nz(vec2 uv) { return texture(noise_tex, uv).r; }

void fragment() {
	// world-space noise without a seam on vertical walls: two planar lookups blended by the normal
	float wx = abs(sn.x), wz = abs(sn.z), wy = abs(sn.y);
	float n1 = (nz(sp.zy * 0.11) * wx + nz(sp.xy * 0.11) * wz + nz(sp.xz * 0.11) * wy) / max(wx + wy + wz, 1e-3);
	float n2 = (nz(sp.zy * 0.43 + 0.3) * wx + nz(sp.xy * 0.43 + 0.3) * wz + nz(sp.xz * 0.43 + 0.3) * wy) / max(wx + wy + wz, 1e-3);
	// vertical streaks (soot runs up, rust runs down): stretched along Y
	float sv = nz(vec2((sp.x + sp.z) * 0.9, sp.y * 0.07));

	float soot = 0.0, brown = 0.0, yellow = 0.0, burnt = 0.0, tintI = 0.0, glow = 0.0;
	for (int i = 0; i < MAXS; i++) {
		if (i >= count) break;
		vec3 d = sp - src_pos[i].xyz;
		float reach = max(src_pos[i].w, 0.01);
		vec4 h = src_heat[i];
		// surfaces turned away from the source get less (open-air shadowing, roughly)
		vec3 dn = normalize(d + vec3(0.0, 1e-3, 0.0));
		float facing = clamp(dot(sn, -dn) * 0.6 + 0.55, 0.15, 1.0);
		// blast: a sphere, a little taller than wide
		float eb = length(d * vec3(1.0, 0.8, 1.0)) / reach;
		eb += (n1 - 0.5) * 0.35 + (n2 - 0.5) * 0.12;
		float ib = h.x * clamp(1.0 - eb, 0.0, 1.0) * facing;
		// fire: reaches further up than sideways, less below; fingers from the streak noise
		float upY = d.y > 0.0 ? d.y / up_stretch : d.y * 1.6;
		float ef = length(vec3(d.x, upY, d.z)) / (reach * max(h.y, 0.05));
		ef += (n1 - 0.5) * 0.3 + (sv - 0.5) * 0.45 * clamp(d.y / 3.0, 0.0, 1.0);
		float i_f = step(0.001, h.y) * clamp(1.0 - ef, 0.0, 1.0) * facing;
		float I = max(ib, i_f);
		soot = max(soot, smoothstep(0.55, 0.75, I));
		brown = max(brown, smoothstep(0.3, 0.5, I));
		yellow = max(yellow, smoothstep(0.05, 0.25, I));
		// paint burnt off close in, only from fires that have burnt a while
		burnt = max(burnt, h.z * smoothstep(0.62, 0.82, i_f + (n2 - 0.5) * 0.15));
		// thin tint bands where the fire's heat fell off (steel)
		tintI = max(tintI, h.z * smoothstep(0.35, 0.5, i_f) * (1.0 - smoothstep(0.55, 0.7, i_f)));
		glow = max(glow, h.w * smoothstep(0.8, 0.95, i_f));
	}
	if (yellow <= 0.001) discard;

	vec3 cYellow = vec3(0.30, 0.27, 0.19);
	vec3 cBrown = vec3(0.12, 0.065, 0.03);
	vec3 cSoot = vec3(0.012, 0.011, 0.010) * (0.7 + 0.6 * n2);
	vec3 col = cYellow;
	float a = yellow * 0.22;
	col = mix(col, cBrown, brown); a = mix(a, 0.75, brown);
	col = mix(col, cSoot, soot); a = mix(a, 0.95, soot);
	float rough = mix(0.85, 0.95, soot);
	float metal = 0.0;
	vec3 em = vec3(0.0);
	if (material == 0) {
		// steel: dark mill scale with rust bloom running down, pale ash flecks
		float rust = smoothstep(0.45, 0.75, n2 * 0.6 + (1.0 - sv) * 0.5);
		vec3 bare = mix(vec3(0.07, 0.065, 0.06), vec3(0.24, 0.1, 0.04), rust * 0.8);
		bare = mix(bare, vec3(0.45, 0.43, 0.4), smoothstep(0.8, 0.9, n1) * 0.5);
		col = mix(col, bare, burnt); a = mix(a, 1.0, burnt);
		rough = mix(rough, 0.7, burnt); metal = burnt * 0.5;
		// heat tint: blue-purple to straw, subtle
		float band = fract(tintI * 2.5 + n2 * 0.3);
		vec3 tint = mix(vec3(0.12, 0.13, 0.25), vec3(0.42, 0.33, 0.14), band);
		col = mix(col, tint, tintI * 0.45 * (1.0 - soot));
		em = vec3(0.6, 0.12, 0.03) * glow * (0.75 + 0.25 * n2) * 2.0;
	} else if (material == 1) {
		// aluminium: chalk-white / pale grey oxide where the paint burnt (no glow: the light is the fire's)
		vec3 ox = mix(vec3(0.62, 0.62, 0.6), vec3(0.78, 0.77, 0.74), n2);
		col = mix(col, ox, burnt * (0.75 + 0.25 * n1)); a = mix(a, 1.0, burnt);
		rough = mix(rough, 0.8, burnt); metal = burnt * 0.25;
	} else {
		// composite: black-brown char, pale fibre showing in patches
		vec3 ch = mix(vec3(0.03, 0.02, 0.012), vec3(0.08, 0.05, 0.03), n2);
		ch = mix(ch, vec3(0.5, 0.47, 0.4), smoothstep(0.78, 0.9, n1) * 0.6);
		col = mix(col, ch, burnt); a = mix(a, 1.0, burnt);
		rough = mix(rough, 0.92, burnt);
	}
	ALBEDO = col;
	ROUGHNESS = rough;
	METALLIC = metal;
	EMISSION = em;
	ALPHA = clamp(a, 0.0, 1.0);
}
