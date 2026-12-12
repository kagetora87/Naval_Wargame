shader_type spatial;
render_mode world_vertex_coords;
// Landmass shading. Geometry: CDLOD nodes (TerrainLod.cs) displaced by the heightmap with
// continuous vertex morphing. Surface: Poly Haven CC0 layers (texture arrays, see TerrainTextures.cs)
// placed by slope, height, flow, deposition, distance to sea and road masks, height-blended so
// transitions are ragged like real ground. Cliffs are triplanar. See docs/terrain-spec.md.

#define L_CLIFF 0
#define L_SCREE 1
#define L_GRASS 2
#define L_DRY 3
#define L_DIRT 4
#define L_SAND 5
#define L_WET 6
#define NLAYERS 7

uniform sampler2D height_tex : filter_linear_mipmap, repeat_disable;
uniform sampler2D normal_tex : filter_linear_mipmap, repeat_disable;   // xz normal, flow, deposit
uniform sampler2D mask_tex : filter_linear_mipmap, repeat_disable;     // road, flat, forest, cliff
uniform sampler2D paint_tex : filter_linear, repeat_disable;           // editor paint: grass, dirt, sand, rock
uniform sampler2D paint_dry_tex : filter_linear, repeat_disable;       // editor paint: dry meadow
uniform sampler2D macro_noise : filter_linear_mipmap, repeat_enable;
uniform sampler2DArray layer_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray layer_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray layer_packed : filter_linear_mipmap_anisotropic, repeat_enable; // rough, ao, height
uniform vec4 terrain_rect;
uniform float texel_world = 8.0;
uniform vec2 morph_ranges[16];
uniform float grid_n = 32.0;
uniform vec3 lod_camera;
uniform int debug_view = 0;
uniform int editor_overlay = 0; // 0 = off, 1 = elevation contours + vehicle slope passability

// Real-world tile size (m) of each layer, and a colour grade measured from each texture's mean
// toward the reference palette (docs/terrain-spec.md): TINT keeps the scan's own colour variation,
// TARGET * luminance replaces the hue (grass and dirt scans are brown leaf litter / orange soil).
const float TILE[NLAYERS] = float[](9.0, 3.2, 3.0, 3.0, 3.0, 26.0, 4.0);
const vec3 TINT[NLAYERS] = vec3[](
	vec3(1.0, 1.0, 1.0),
	vec3(1.0, 1.0, 1.0),
	vec3(1.0, 1.0, 1.0),
	vec3(1.0, 1.0, 1.0),
	vec3(1.0, 1.0, 1.0),
	vec3(1.0, 1.0, 1.0),
	vec3(1.0, 1.0, 1.0)
);
const float MEANLUM[NLAYERS] = float[](0.0356, 0.1734, 0.2401, 0.2443, 0.2966, 0.2438, 0.1514);
const vec3 TARGET[NLAYERS] = vec3[](
	vec3(0.2159, 0.2016, 0.1714),
	vec3(0.3050, 0.2789, 0.2307),
	vec3(0.1070, 0.1683, 0.0343),
	vec3(0.2542, 0.2159, 0.0762),
	vec3(0.1812, 0.1221, 0.0685),
	vec3(0.5520, 0.4678, 0.3050),
	vec3(0.0762, 0.0802, 0.0578)
);

vec3 grade(int i, vec3 raw) {
	return raw * TINT[i];
}

varying vec3 v_world;
varying float v_morph;
varying vec3 v_nrm;
varying float v_rock;
varying float v_disp;

vec2 terrain_uv(vec2 xz) {
	return (xz - terrain_rect.xy) / terrain_rect.zw;
}

// Cubic B-spline height sample from 4 bilinear taps: smooth at 2 m cells over 8 m texels.
float height_at(vec2 xz, float mip) {
	vec2 size = vec2(textureSize(height_tex, 0)) / exp2(floor(mip));
	vec2 uv = terrain_uv(xz) * size - 0.5;
	vec2 iuv = floor(uv);
	vec2 f = uv - iuv;
	vec2 omf = 1.0 - f;
	vec2 b0 = omf * omf * omf / 6.0;
	vec2 b1 = (4.0 - 6.0 * f * f + 3.0 * f * f * f) / 6.0;
	vec2 b2 = (1.0 + 3.0 * f + 3.0 * f * f - 3.0 * f * f * f) / 6.0;
	vec2 b3 = f * f * f / 6.0;
	vec2 g0 = b0 + b1, g1 = b2 + b3;
	vec2 h0 = (b1 / g0) - 1.0 + iuv + 0.5;
	vec2 h1 = (b3 / g1) + 1.0 + iuv + 0.5;
	float m = floor(mip);
	float s00 = textureLod(height_tex, vec2(h0.x, h0.y) / size, m).r;
	float s10 = textureLod(height_tex, vec2(h1.x, h0.y) / size, m).r;
	float s01 = textureLod(height_tex, vec2(h0.x, h1.y) / size, m).r;
	float s11 = textureLod(height_tex, vec2(h1.x, h1.y) / size, m).r;
	return mix(mix(s00, s10, g1.x / (g0.x + g1.x)), mix(s01, s11, g1.x / (g0.x + g1.x)), g1.y / (g0.y + g1.y));
}

float height_cont(vec2 xz, float dist) {
	// Mip from distance (continuous, identical for neighbouring LOD nodes: no seams).
	float mip = clamp(log2(max(dist, 1.0) / 1100.0), 0.0, 6.0);
	float a = height_at(xz, floor(mip));
	float b = height_at(xz, floor(mip) + 1.0);
	return mix(a, b, fract(mip));
}

// --- rock relief --------------------------------------------------------------------------------
// The 8 m heightmap can't hold cliff detail (a 100 m face spans a few texels), so steep ground is
// displaced in the vertex shader: outward along the downhill direction by layered 3D noise
// (stretched horizontally, so it reads as bedding ledges and fractured blocks), with the normal
// rebuilt from the displaced neighbours. Fades out with distance (continuous, so no LOD seams).

float hash3(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float vnoise3(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash3(i), hash3(i + vec3(1, 0, 0)), f.x), mix(hash3(i + vec3(0, 1, 0)), hash3(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash3(i + vec3(0, 0, 1)), hash3(i + vec3(1, 0, 1)), f.x), mix(hash3(i + vec3(0, 1, 1)), hash3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

float rock_noise(vec3 p) {
	// Bedding ledges with ragged edges: the layer coordinate is warped by finer noise and the step
	// threshold wanders, so ledge lips break into chipped, uneven runs instead of smooth blobs.
	float w = vnoise3(p / 4.5 + 2.2) - 0.5;
	float a = vnoise3(vec3(p.x / 26.0, p.y / 5.5 + w * 0.6, p.z / 26.0));
	float b = vnoise3(p / 11.0 + 7.1);                                // blocks
	float c = vnoise3(p / 4.0 + 3.3);                                 // fracture
	float ledges = smoothstep(0.47, 0.53, a + (c - 0.5) * 0.16);
	return ledges * 0.55 + b * 0.3 + c * 0.15 - 0.5;
}

const float ROCK_AMP = 2.4;

// Fine rock detail for the fragment shader (metres): thin bedding ledges plus blocky joints.
float rock_fine(vec3 p) {
	// Same idea at 2 m bedding: warp by ~1 m noise, ragged threshold from 0.5 m chips, so ledge
	// lips are irregular and broken rather than rounded.
	float w = vnoise3(p / 1.1 + 8.3) - 0.5;
	float a = vnoise3(vec3(p.x / 9.0, p.y / 2.1 + w * 0.7, p.z / 9.0));
	float b = vnoise3(p / 3.3 + 1.7);
	float c = vnoise3(vec3(p.x / 1.4, p.y / 4.0, p.z / 1.4) + 5.2);
	float chip = vnoise3(p / 0.55 + 3.9) - 0.5;
	return smoothstep(0.47, 0.53, a + chip * 0.14 + (c - 0.5) * 0.1) * 0.5 + smoothstep(0.4, 0.6, b) * 0.3 + c * 0.2 - 0.5;
}

vec3 surf(vec2 xz, float d, out float disp_n, out float rock_w) {
	float h = height_cont(xz, d);
	vec2 nn = textureLod(normal_tex, terrain_uv(xz), 0.0).xy * 2.0 - 1.0;
	float sl = length(nn);
	float roadm = textureLod(mask_tex, terrain_uv(xz), 0.0).r;
	float slope_w = smoothstep(0.55, 0.85, sl) * (1.0 - smoothstep(1800.0, 3500.0, d)) * (1.0 - smoothstep(0.02, 0.25, roadm));
	float amp = ROCK_AMP * slope_w;
	vec3 p = vec3(xz.x, h, xz.y);
	disp_n = 0.0;
	rock_w = slope_w;
	if (amp > 0.01) {
		float r = rock_noise(p);
		disp_n = r;
		vec2 hn = nn / max(sl, 1e-3);
		p.xz += hn * r * amp * 0.65;
		p.y += r * amp * 0.35;
	}
	return p;
}

void vertex() {
	int lod = int(INSTANCE_CUSTOM.x + 0.5);
	float cell = INSTANCE_CUSTOM.y;
	vec3 wp = VERTEX;
	float h0 = textureLod(height_tex, terrain_uv(wp.xz), 0.0).r;
	float d = distance(lod_camera, vec3(wp.x, h0, wp.z));
	vec2 mr = morph_ranges[lod];
	float k = clamp((d - mr.x) / (mr.y - mr.x), 0.0, 1.0);
	vec2 f = fract(UV * 0.5) * 2.0;
	wp.xz -= f * cell * k;
	float dn, rw;
	vec3 p = surf(wp.xz, d, dn, rw);
	v_rock = 0.0;
	v_nrm = vec3(0.0, 1.0, 0.0);
	if (rw > 0.01) {
		float e = max(cell, 2.0);
		float t, trw;
		vec3 px = surf(wp.xz + vec2(e, 0.0), d, t, trw) - surf(wp.xz - vec2(e, 0.0), d, t, trw);
		vec3 pz = surf(wp.xz + vec2(0.0, e), d, t, trw) - surf(wp.xz - vec2(0.0, e), d, t, trw);
		vec3 cn = cross(pz, px);
		float cl = length(cn);
		if (cl > 1e-4) {
			cn /= cl;
			if (cn.y < 0.08) cn = normalize(vec3(cn.x, 0.08, cn.z));
			v_nrm = cn;
			v_rock = rw;
		}
	}
	v_disp = dn;
	VERTEX = p;
	v_world = VERTEX;
	v_morph = float(lod) + k;
}

// --- texturing --------------------------------------------------------------------------------

vec2 rot(vec2 p, float a) {
	float c = cos(a), s = sin(a);
	return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

// Two-scale sample (hides tiling); returns albedo, tangent-space normal xy, packed.
void sample_top(int i, vec2 xz, float far_mix, float far_k, out vec3 alb, out vec2 nrm, out vec3 pk) {
	vec2 uv1 = xz / TILE[i];
	vec2 uv2 = rot(xz, 0.65) / (TILE[i] * 4.7) + 0.37;
	vec3 a1 = texture(layer_albedo, vec3(uv1, float(i))).rgb;
	vec3 a2 = texture(layer_albedo, vec3(uv2, float(i))).rgb;
	vec3 n1 = texture(layer_normal, vec3(uv1, float(i))).rgb;
	vec3 p1 = texture(layer_packed, vec3(uv1, float(i))).rgb;
	vec3 p2 = texture(layer_packed, vec3(uv2, float(i))).rgb;
	float m = mix(0.5, 0.8, far_mix);
	alb = grade(i, mix(a1, a2, m));
	nrm = (n1.xy * 2.0 - 1.0) * mix(0.6, 0.4, far_mix);
	if (i == L_GRASS || i == L_DRY) {
		vec3 mean = grade(i, textureLod(layer_albedo, vec3(uv1, float(i)), 9.0).rgb);
		alb = mix(alb, mean, 0.3 * clamp(far_k, 0.0, 1.0));
		// The scan's 3 m normal map also reads as a ripple from RTS height: keep it only up close.
		nrm *= mix(1.0, 0.75, clamp(far_k, 0.0, 1.0));
	}
	pk = mix(p1, p2, m);
}

// Triplanar sample for cliff faces. Returns albedo, world-space normal offset, packed.
void sample_tri(int i, vec3 wp, vec3 n, out vec3 alb, out vec3 nofs, out vec3 pk) {
	vec3 bw = pow(abs(n), vec3(4.0));
	bw /= dot(bw, vec3(1.0));
	float t = TILE[i];
	vec2 ux = vec2(wp.z, wp.y * 1.6) / t;    // stretched vertically: reads as bedding
	vec2 uy = wp.xz / t;
	vec2 uz = vec2(wp.x, wp.y * 1.6) / t;
	vec3 ax = texture(layer_albedo, vec3(ux, float(i))).rgb;
	vec3 ay = texture(layer_albedo, vec3(uy, float(i))).rgb;
	vec3 az = texture(layer_albedo, vec3(uz, float(i))).rgb;
	vec3 ax2 = texture(layer_albedo, vec3(rot(ux, 0.9) * 0.27 + 0.3, float(i))).rgb;
	vec3 az2 = texture(layer_albedo, vec3(rot(uz, 2.3) * 0.27 + 0.7, float(i))).rgb;
	vec2 nx = texture(layer_normal, vec3(ux, float(i))).xy * 2.0 - 1.0;
	vec2 ny = texture(layer_normal, vec3(uy, float(i))).xy * 2.0 - 1.0;
	vec2 nz = texture(layer_normal, vec3(uz, float(i))).xy * 2.0 - 1.0;
	vec3 px = texture(layer_packed, vec3(ux, float(i))).rgb;
	vec3 py = texture(layer_packed, vec3(uy, float(i))).rgb;
	vec3 pz = texture(layer_packed, vec3(uz, float(i))).rgb;
	alb = grade(i, mix(ax, ax2, 0.6) * bw.x + ay * bw.y + mix(az, az2, 0.6) * bw.z);
	// Whiteout-style: tangent normal offsets mapped onto each projection plane.
	nofs = vec3(0.0, nx.y, nx.x) * bw.x
		+ vec3(ny.x, 0.0, ny.y) * bw.y
		+ vec3(nz.x, nz.y, 0.0) * bw.z;
	pk = px * bw.x + py * bw.y + pz * bw.z;
}

void fragment() {
	vec3 wp = v_world;
	vec2 tuv = terrain_uv(wp.xz);
	vec4 nd = texture(normal_tex, tuv);
	vec4 mk = texture(mask_tex, tuv);
	vec3 N = vec3(nd.x * 2.0 - 1.0, 0.0, nd.y * 2.0 - 1.0);
	N.y = sqrt(max(1.0 - dot(N.xz, N.xz), 0.02));
	N = normalize(mix(N, normalize(v_nrm), v_rock));
	float flow = nd.z, dep = nd.w;
	float road = mk.r, flat_m = mk.g, forest = mk.b, cliffc = mk.a;
	float dist = length(wp - CAMERA_POSITION_WORLD);
	float far_mix = smoothstep(250.0, 2500.0, dist);

	// Macro variation (breaks up repetition at every zoom).
	float m1 = texture(macro_noise, wp.xz / 1900.0).r;
	float m2 = texture(macro_noise, wp.xz / 310.0 + 0.5).r;
	float m3 = texture(macro_noise, wp.xz / 47.0 + 0.2).r;
	float macro = m1 * 0.5 + m2 * 0.35 + m3 * 0.15;

	float slope = 1.0 - N.y;              // 0 flat, 0.234 = 40 deg, 0.5 = 60 deg
	float h = wp.y;
	float noise_s = (m2 - 0.5) * 0.08 + (m3 - 0.5) * 0.05;
	float s = slope + noise_s;

	// --- layer weights ---
	float w[NLAYERS];
	float cliff_w = smoothstep(0.2, 0.3, s) * (1.0 - smoothstep(0.05, 0.4, road)) * (1.0 - smoothstep(0.02, 0.3, flat_m));
	float scree_w = smoothstep(0.11, 0.19, s + (m3 - 0.5) * 0.06) * (1.0 - cliff_w * 0.7) * (0.75 + dep * 1.8) * (1.0 - smoothstep(0.02, 0.3, flat_m)) + smoothstep(380.0, 650.0, h) * 0.5;
	float veg = 1.0 - cliff_w;
	float dry_w = veg * smoothstep(0.1, 0.2, s) * smoothstep(0.45, 0.65, m2) * (1.0 - smoothstep(0.5, 0.75, flow)) * 0.6;
	dry_w = max(dry_w, veg * smoothstep(0.62, 0.8, macro + (h > 420.0 ? 0.25 : 0.0)) * 0.7);
	// Small dry and bare patches close up (break the grass carpet).
	float pz = texture(macro_noise, rot(wp.xz, 1.3) / 23.0 + 0.61).r;
	dry_w = max(dry_w, veg * smoothstep(0.52, 0.62, pz) * 0.75 * (1.0 - far_mix));
	float grass_w = veg * (1.0 - smoothstep(0.14, 0.22, s)) * (0.9 + flow * 0.8 + flat_m * 0.4) * (1.0 - smoothstep(350.0, 600.0, h) * 0.6);
	float dirt_w = veg * (smoothstep(0.55, 0.85, flow) * 0.9 + smoothstep(0.5, 0.85, road + (m3 - 0.5) * 0.35) * 1.4 + forest * 0.35 + smoothstep(0.7, 0.85, m3 * 0.5 + m2 * 0.5) * 0.5 + smoothstep(0.62, 0.7, pz) * 0.6 * (1.0 - far_mix));
	float beach_zone = (1.0 - smoothstep(3.5, 6.5, h + (m3 - 0.5) * 3.0)) * (1.0 - smoothstep(0.1, 0.2, s)) * (1.0 - cliffc * 0.85);
	float sand_w = beach_zone * 2.5 + (h < -0.6 ? (1.0 - smoothstep(0.1, 0.2, s)) * 1.2 : 0.0);
	float wet_band = (1.0 - smoothstep(1.0, 4.5, h + (m3 - 0.5) * 2.0)) * smoothstep(-6.0, -0.5, h);
	float wet_w = wet_band * (1.0 - beach_zone * 0.9) * 2.0 + (h < -0.6 ? smoothstep(0.08, 0.2, s) * 1.5 : 0.0);
	w[L_CLIFF] = cliff_w;
	w[L_SCREE] = scree_w;
	w[L_GRASS] = grass_w;
	w[L_DRY] = dry_w;
	w[L_DIRT] = dirt_w;
	w[L_SAND] = sand_w;
	w[L_WET] = wet_w;

	// Editor terrain texture-paint splat overrides (zero-cost when unpainted)
	vec4 pt = texture(paint_tex, tuv);
	float p_dry = texture(paint_dry_tex, tuv).r;
	float p_sum = pt.r + pt.g + pt.b + pt.a + p_dry;
	if (p_sum > 0.005) {
		float pm = clamp(p_sum, 0.0, 1.0);
		float inv_p = 1.0 / max(p_sum, 1e-4);
		w[L_GRASS] = mix(w[L_GRASS], pt.r * inv_p * 2.2, pm);
		w[L_DIRT]  = mix(w[L_DIRT],  pt.g * inv_p * 2.2, pm);
		w[L_SAND]  = mix(w[L_SAND],  pt.b * inv_p * 2.2, pm);
		w[L_CLIFF] = mix(w[L_CLIFF], pt.a * inv_p * 2.2, pm);
		w[L_DRY]   = mix(w[L_DRY],   p_dry * inv_p * 2.2, pm);
		w[L_SCREE] *= (1.0 - pm);
		w[L_WET]   *= (1.0 - pm);
		cliff_w = mix(cliff_w, pt.a * inv_p, pm);
	}

	// --- sample and height-blend ---
	vec3 alb[NLAYERS];
	vec3 nofs[NLAYERS];
	vec3 pk[NLAYERS];
	float hmax = -10.0;
	for (int i = 0; i < NLAYERS; i++) {
		alb[i] = vec3(0.0); nofs[i] = vec3(0.0); pk[i] = vec3(1.0, 1.0, 0.5);
		if (w[i] < 0.01) continue;
		if (i == L_CLIFF || i == L_WET) {
			sample_tri(i, wp, N, alb[i], nofs[i], pk[i]);
		} else {
			vec2 tn;
			sample_top(i, wp.xz, far_mix, smoothstep(60.0, 260.0, dist), alb[i], tn, pk[i]);
			nofs[i] = vec3(tn.x, 0.0, tn.y);
		}
		hmax = max(hmax, w[i] + pk[i].b * 0.6);
	}
	float sum = 0.0;
	float bw[NLAYERS];
	for (int i = 0; i < NLAYERS; i++) {
		bw[i] = w[i] < 0.01 ? 0.0 : max(w[i] + pk[i].b * 0.6 - hmax + 0.25, 0.0);
		sum += bw[i];
	}
	vec3 col = vec3(0.0);
	vec3 no = vec3(0.0);
	vec3 p = vec3(0.0);
	for (int i = 0; i < NLAYERS; i++) {
		float k = bw[i] / max(sum, 1e-4);
		col += alb[i] * k;
		no += nofs[i] * k;
		p += pk[i] * k;
	}
	if (sum < 1e-4) { col = vec3(0.3, 0.32, 0.22); p = vec3(0.9, 1.0, 0.5); }

	// Macro variation at several scales so grass never reads as one flat colour: lush dark patches,
	// paler dry patches and a fine mottle, like the reference's meadows seen from above.
	float pa = texture(macro_noise, wp.xz / 95.0 + 0.13).r;
	float pb = (texture(macro_noise, rot(wp.xz, 0.7) / 137.0 + 0.71).r + texture(macro_noise, rot(wp.xz, 2.1) / 61.0 + 0.33).r) * 0.5;
	float vegw = 1.0 - cliff_w;
	vec3 lush = vec3(0.72, 0.9, 0.62), pale = vec3(1.18, 1.1, 0.86);
	col *= mix(vec3(1.0), mix(lush, pale, smoothstep(0.3, 0.72, pa * 0.6 + m2 * 0.4 - flow * 0.25)), vegw * 0.8);
	col *= mix(0.9, 1.06, pb) * mix(0.86, 1.1, macro);
	col = mix(col, col * vec3(0.62, 0.72, 0.55), forest * 0.75);
	// Rock: deep crevices, lit ledges, ochre iron staining, grey-green lichen, darker spray zone near the sea.
	float rk = cliff_w;
	col *= mix(1.0, mix(0.42, 1.18, smoothstep(0.1, 0.9, v_disp + 0.5)), rk * v_rock);
	float stain = vnoise3(vec3(wp.x / 35.0, wp.y / 90.0, wp.z / 35.0));
	col = mix(col, col * vec3(1.18, 0.98, 0.74), smoothstep(0.55, 0.8, stain) * rk * 0.8);
	float lichen = vnoise3(wp / 13.0 + 4.0);
	col = mix(col, col * vec3(0.86, 0.95, 0.8), smoothstep(0.6, 0.8, lichen) * rk * 0.7);
	col *= mix(1.0, 0.72, (1.0 - smoothstep(2.0, 14.0, h)) * rk);
	// Gully darkening from flow.
	col *= 1.0 - smoothstep(0.6, 0.95, flow) * 0.18 * (1.0 - cliff_w);

	// Wet band: darker and glossier just above and below the waterline.
	float wet = (1.0 - smoothstep(0.2, 1.6, h + (m3 - 0.5) * 0.8)) ;
	col *= mix(1.0, 0.62, wet);
	float rough = mix(p.r, 0.25, wet * 0.8);
	// Thin algae line on rock at the waterline.
	col = mix(col, vec3(0.2, 0.22, 0.15), smoothstep(0.9, 0.0, abs(h - 0.15)) * (1.0 - beach_zone) * 0.5);

	// Far view: roads read as a thin pale line from the road mask (the ribbons fade out).
	col = mix(col, vec3(0.34, 0.33, 0.31), smoothstep(0.55, 0.85, road) * smoothstep(2500.0, 4500.0, dist) * 0.8);

	// Beyond the impostor range forests stay as dark soft canopy patches.
	col = mix(col, vec3(0.07, 0.1, 0.05), smoothstep(0.35, 0.8, forest) * smoothstep(12000.0, 16000.0, dist) * 0.85);

	// Lumpy ground: hummocks (macro noise at /300, ~50 m) and tussocks (/9, close only). The noise
	// texture's base feature is ~1/6 of the divisor, so /40 made 6 m bumps that read as a ripple.
	vec2 e2 = vec2(0.02, 0.0);
	float b0 = texture(macro_noise, wp.xz / 300.0 + 0.4).r, b1 = texture(macro_noise, wp.xz / 9.0 + 0.9).r;
	vec3 bump = vec3(texture(macro_noise, wp.xz / 300.0 + 0.4 + e2.xy).r - b0, 0.0, texture(macro_noise, wp.xz / 300.0 + 0.4 + e2.yx).r - b0) * 1.0
		+ vec3(texture(macro_noise, wp.xz / 9.0 + 0.9 + e2.xy).r - b1, 0.0, texture(macro_noise, wp.xz / 9.0 + 0.9 + e2.yx).r - b1) * 0.8 * (1.0 - smoothstep(80.0, 240.0, dist));
	// The 9 m tussock bump read as a repeating ripple across meadows at RTS distance (debug views 3-5:
	// lighting only), so it stays only right under the camera and the 40 m hummocks are gentler.
	// Rough meadow: tufts and bare spots at 1-4 m from three rotated, differently scaled lookups, so
	// no single regular pattern can line up into a ripple (one /40 lookup did, measured round q1).
	vec2 q1 = rot(wp.xz, 0.4) / 17.0, q2 = rot(wp.xz, 1.9) / 11.0 + 0.3, q3 = rot(wp.xz, 3.0) / 26.0 + 0.6;
	float t0 = texture(macro_noise, q1).r + texture(macro_noise, q2).r + texture(macro_noise, q3).r;
	vec3 tuft = vec3(texture(macro_noise, q1 + e2.xy).r + texture(macro_noise, q2 + e2.xy).r + texture(macro_noise, q3 + e2.xy).r - t0, 0.0,
		texture(macro_noise, q1 + e2.yx).r + texture(macro_noise, q2 + e2.yx).r + texture(macro_noise, q3 + e2.yx).r - t0);
	float meadow = vegw * (1.0 - smoothstep(350.0, 900.0, dist));
	bump += tuft * 0.9 * meadow;
	col *= mix(1.0, mix(0.8, 1.14, smoothstep(1.1, 1.9, t0)), meadow);
	no -= bump * vegw * (1.0 - far_mix * 0.7);
	vec3 Nw = normalize(N + no * mix(0.9, 0.35, far_mix));
	// Fine rock relief per pixel (below the vertex grid): bedding ledges every ~2 m, blocky fracture.
	float rnear = rk * (1.0 - smoothstep(350.0, 900.0, dist));
	if (rnear > 0.01) {
		float r0 = rock_fine(wp);
		vec3 g = vec3(rock_fine(wp + vec3(0.25, 0.0, 0.0)) - r0, rock_fine(wp + vec3(0.0, 0.25, 0.0)) - r0, rock_fine(wp + vec3(0.0, 0.0, 0.25)) - r0) / 0.25;
		g -= N * dot(g, N);
		Nw = normalize(Nw - g * 0.9 * rnear);
		col *= mix(1.0, mix(0.55, 1.12, smoothstep(-0.3, 0.3, r0)), rnear);
	}
	if (debug_view == 1) col = vec3(slope * 2.0, flow, dep);
	if (debug_view == 2) col = vec3(fract(v_morph), floor(v_morph) / 10.0, 0.0);
	// 3: no normal detail (geometry normal only); 4: grey albedo (lighting only); 5: colour only (unlit).
	if (debug_view == 3) Nw = N;
	if (debug_view == 4) col = vec3(0.25);

	// Editor Topographic Contour & Vehicle Slope Passability Overlay (editor_overlay == 1)
	if (editor_overlay == 1 && h > 0.0) {
		float slope_deg = degrees(acos(clamp(N.y, 0.0, 1.0)));
		vec3 pass_col = slope_deg < 18.0
			? vec3(0.14, 0.72, 0.28)
			: (slope_deg < 32.0 ? vec3(0.88, 0.68, 0.14) : vec3(0.85, 0.18, 0.16));
		col = mix(col, pass_col, 0.34);

		// Anti-aliased 20 m minor contours and 100 m major index contours
		float fw = max(fwidth(h), 0.15);
		float c20 = abs(fract(h / 20.0 + 0.5) - 0.5) * 20.0;
		float c100 = abs(fract(h / 100.0 + 0.5) - 0.5) * 100.0;
		float minor_line = 1.0 - smoothstep(fw * 0.7, fw * 1.8, c20);
		float major_line = 1.0 - smoothstep(fw * 1.1, fw * 2.6, c100);
		col = mix(col, vec3(0.95, 0.98, 0.92), minor_line * 0.42);
		col = mix(col, vec3(1.0, 0.85, 0.28), major_line * 0.85);
	}

	// Wet tidal shoreline gloss band (0..2.6 m above sea level): dampens beach sand & basalt and catches surf reflections
	float shore_noise = (b1 - 0.5) * 0.9;
	float shore_wet = (1.0 - smoothstep(0.15, 2.5 + shore_noise, h)) * (1.0 - smoothstep(-0.3, 0.05, -h));
	col *= mix(1.0, 0.74, shore_wet);
	rough = mix(rough, 0.09, shore_wet);

	ALBEDO = col;
	if (debug_view == 5) { ALBEDO = vec3(0.0); EMISSION = col * 0.9; }
	ROUGHNESS = clamp(rough, 0.05, 1.0);
	AO = mix(1.0, p.g, 0.8);
	AO_LIGHT_AFFECT = 0.25;
	SPECULAR = mix(0.4, 0.82, shore_wet);
	CLEARCOAT = shore_wet * 0.85;
	CLEARCOAT_ROUGHNESS = 0.05;
	NORMAL = normalize((VIEW_MATRIX * vec4(Nw, 0.0)).xyz);
}
