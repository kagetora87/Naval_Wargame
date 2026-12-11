// Heat marks on ship parts (ships/damage, spec docs/specs/part_damage_design_spec.md section 3), drawn as a
// material overlay over the part's own material. Every source is in ship space: blasts scorch at once (soot near,
// brown, faint yellowing far out); fires grow their marks over time and reach further UP than sideways (soot
// tongues), then burn the paint off. Steel: dark mill scale, rust bloom and thin heat-tint bands. Aluminium:
// chalky white oxide. Composite: black-brown char with pale fibre. Dull orange glow only on metal in the fire.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, shadows_disabled;
// never over a hull opening: the hole cut marks its pixels with a stencil ref 1..8 (weapons/damage/HoleShaders.cs);
// hx2 drew the marks straight over the hole's cavity
stencil_mode read, compare_equal, 0;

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
// the noise's fine octaves stripped: stretched along Y they became rows of short dashes ("rain", hx6)
float nzs(vec2 uv) { return textureLod(noise_tex, uv, 3.0).r; }

void fragment() {
	// world-space noise without a seam on vertical walls: two planar lookups blended by the normal
	float wx = abs(sn.x), wz = abs(sn.z), wy = abs(sn.y);
	float n1 = (nz(sp.zy * 0.11) * wx + nz(sp.xy * 0.11) * wz + nz(sp.xz * 0.11) * wy) / max(wx + wy + wz, 1e-3);
	float n2 = (nzs(sp.zy * 0.43 + 0.3) * wx + nzs(sp.xy * 0.43 + 0.3) * wz + nzs(sp.xz * 0.43 + 0.3) * wy) / max(wx + wy + wz, 1e-3);
	// vertical streaks (soot runs up, rust runs down): stretched along Y
	// broad tongues about 1-2 m wide (at 2.2 per m the noise tile repeated every half metre: fine diagonal "rain" on
	// the Zumwalt's sloped face)
	// the across-the-wall coordinate is z on a side wall and x on an end wall (x + z slanted the streaks on the Zumwalt's
	// tumblehome face, where x changes with height: hx7 "rain")
	float sv = (nzs(vec2(sp.z * 0.45, sp.y * 0.06)) * wx + nzs(vec2(sp.x * 0.45 + 0.5, sp.y * 0.06)) * wz + nzs(sp.xz * 0.2) * wy) / max(wx + wy + wz, 1e-3);

	float soot = 0.0, scorch = 0.0, yellow = 0.0, burnt = 0.0, tintI = 0.0, glow = 0.0, late = 0.0;
	for (int i = 0; i < MAXS; i++) {
		if (i >= count) break;
		vec3 d = sp - src_pos[i].xyz;
		float reach = max(src_pos[i].w, 0.01);
		vec4 h = src_heat[i];
		// surfaces turned away get a little less; kept soft so marks run on across part and face edges (hx1: a
		// strong facing term cut the marks off along every edge)
		vec3 dn = normalize(d + vec3(0.0, 1e-3, 0.0));
		float facing = clamp(0.8 + 0.3 * dot(sn, -dn), 0.55, 1.0);
		// hot gas rises: both marks reach further up than sideways and much less below
		float above = clamp(d.y / reach, 0.0, 1.0);
		// soot streaks running up from the source: vertical noise bites into the edge, more the higher it gets
		float streak = (sv - 0.5) * 0.3 * above;
		float edge = (n2 - 0.5) * 0.12 + (n1 - 0.5) * 0.06 + streak;
		float upB = d.y > 0.0 ? d.y / 1.5 : d.y * 2.5;
		float eb = length(vec3(d.x, upB, d.z)) / reach + edge;
		float ib = h.x * clamp(1.0 - eb, 0.0, 1.0) * facing;
		float upY = d.y > 0.0 ? d.y / up_stretch : d.y * 3.0;
		float ef = length(vec3(d.x, upY, d.z)) / (reach * max(h.y, 0.05)) + edge * 1.3;
		float i_f = step(0.001, h.y) * clamp(1.0 - ef, 0.0, 1.0) * facing;
		float I = max(ib, i_f);
		// one continuous ramp, darkest at the source: faint yellowing, blistered paint, then soot
		yellow = max(yellow, smoothstep(0.02, 0.2, I));
		scorch = max(scorch, smoothstep(0.15, 0.5, I));
		soot = max(soot, smoothstep(0.28, 0.8, I));
		// paint burnt off close in, only from fires that have burnt a while
		burnt = max(burnt, h.z * smoothstep(0.4, 0.75, i_f));
		late = max(late, h.z);
		// thin tint bands where the fire's heat fell off (steel)
		tintI = max(tintI, h.z * smoothstep(0.3, 0.45, i_f) * (1.0 - smoothstep(0.5, 0.65, i_f)));
		glow = max(glow, h.w * smoothstep(0.78, 0.95, i_f));
	}
	if (yellow <= 0.001) discard;

	// scorched paint per material: steel's grey paint browns and blisters; aluminium's paint greys (it is thin and
	// the metal under it wicks the heat away); composite resin chars dark brown at once
	vec3 cYellow = vec3(0.31, 0.3, 0.27);
	vec3 cScorch = material == 2 ? vec3(0.07, 0.048, 0.034) : material == 1 ? vec3(0.17, 0.17, 0.165) : vec3(0.13, 0.12, 0.11);
	// composite resin chars rather than sooting: the dark zone is brown-black (hx3: read as plain grey soot)
	vec3 cSoot = (material == 2 ? vec3(0.04, 0.024, 0.014) : vec3(0.018, 0.017, 0.016)) * (0.8 + 0.4 * n2);
	vec3 col = cYellow;
	float a = yellow * 0.12;
	col = mix(col, cScorch, scorch); a = mix(a, 0.65, scorch);
	// soot is a deposit: a gradient that thickens toward the source, never a hard plate
	col = mix(col, cSoot, soot * 0.95); a = mix(a, 0.97, soot);
	float rough = mix(0.8, 0.97, soot);
	float metal = 0.0;
	vec3 em = vec3(0.0);
	if (material == 0) {
		// steel: dark mill scale; rust only blooms late, running down from the bare patch
		float rust = smoothstep(0.5, 0.8, n2 * 0.6 + (1.0 - sv) * 0.5) * smoothstep(0.5, 1.0, late);
		// bare plate where the paint burnt away: blue-grey mill scale, clearly lighter than the soot round it (in hx2
		// near-black scale vanished into the soot), pale ash flecks, rust only late
		// (hx3: brighter, shinier scale read as white paint chips in the sun)
		vec3 bare = mix(vec3(0.12, 0.122, 0.13), vec3(0.08, 0.08, 0.085), n2);
		bare = mix(bare, vec3(0.26, 0.12, 0.05), rust * 0.8);
		col = mix(col, bare, burnt); a = mix(a, 1.0, burnt);
		rough = mix(rough, mix(0.72, 0.88, rust), burnt); metal = burnt * (0.3 - 0.25 * rust);
		// heat tint: blue-purple to straw, subtle
		float band = fract(tintI * 2.5 + n2 * 0.3);
		vec3 tint = mix(vec3(0.12, 0.13, 0.25), vec3(0.42, 0.33, 0.14), band);
		col = mix(col, tint, tintI * 0.45 * (1.0 - soot));
		em = vec3(0.6, 0.12, 0.03) * glow * (0.75 + 0.25 * n2) * 2.0;
	} else if (material == 1) {
		// aluminium: chalk-white / pale grey oxide where the paint burnt, with soot only round its rim
		// dull and flat (hx4: brighter oxide streaked by the soot noise read as a waterfall, bright even in shadow)
		vec3 ox = mix(vec3(0.33, 0.33, 0.325), vec3(0.42, 0.415, 0.405), n1);
		float b = smoothstep(0.0, 0.6, burnt);
		col = mix(col, ox, b * 0.9); a = mix(a, 1.0, b);
		rough = mix(rough, 0.97, b); metal = 0.0;
	} else {
		// composite: black-brown char with blistered resin; pale glass fibre shows where it burnt through
		vec3 ch = mix(vec3(0.045, 0.028, 0.016), vec3(0.1, 0.062, 0.035), n2);
		// fibre in patches where the char flaked off (a banded pattern read as ripple lines, hx4)
		float fib = smoothstep(0.62, 0.74, n2) * smoothstep(0.55, 0.8, n1);
		ch = mix(ch, vec3(0.55, 0.52, 0.44), fib * 0.55);
		col = mix(col, ch, burnt); a = mix(a, 1.0, burnt);
		rough = mix(rough, 0.92, burnt);
	}
	ALBEDO = col;
	ROUGHNESS = rough;
	METALLIC = metal;
	EMISSION = em;
	ALPHA = clamp(a, 0.0, 1.0);
}
