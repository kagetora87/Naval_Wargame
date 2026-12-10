shader_type spatial;
// Ocean surface: FFT cascades for displacement + normals, Jacobian crest foam, shoreline foam,
// ship wakes, depth-based absorption with refraction of the seabed, and crest subsurface scattering.
// Sky reflection and sun specular come from Godot's PBR lighting (radiance + Fresnel).

render_mode world_vertex_coords, blend_mix, depth_draw_always, cull_back, diffuse_lambert, specular_schlick_ggx;

uniform sampler2DArray disp_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray deriv_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 tile_sizes = vec4(733.0, 151.0, 31.0, 1.0);
uniform float fft_size = 256.0;

// Terrain / shoreline data, world aligned.
uniform sampler2D terrain_height : filter_linear, repeat_disable;
uniform sampler2D shore_distance : filter_linear, repeat_disable;
uniform vec4 terrain_rect = vec4(-4000.0, -4000.0, 8000.0, 8000.0); // x, z, size x, size z
uniform float sea_level = 0.0;
// Dry volumes (well decks open to the sea): up to 8 boxes, each as 3 rows of the world -> unit-box affine
// transform (Ocean.cs, from WaterMask_* empties in ship models). The surface is not drawn inside them.
uniform int dry_count = 0;
uniform vec4 dry_rows[24];

// Ship wakes rendered top-down into a viewport around the camera.
uniform sampler2D wake_tex : filter_linear, repeat_disable;
uniform vec4 wake_rect = vec4(-1000.0, -1000.0, 2000.0, 2000.0);
uniform float hump_scale = 6.0; // metres per unit of wake B (WakeSystem.HumpScale)
// Fine wake of small planing craft (WakeSystem fine layer): same channels, a few cm per texel near the focus.
uniform sampler2D wake_fine_tex : filter_linear, repeat_disable;
uniform vec4 wake_fine_rect = vec4(0.0); // size 0 = no fine wake
uniform float fine_hump_scale = 1.5;      // metres per unit of fine B (WakeSystem.FineHumpScale)

uniform sampler2D foam_pattern : filter_linear_mipmap, repeat_enable;
uniform sampler2D wake_noise : filter_linear_mipmap, repeat_enable; // smooth blobs for wake foam islands
uniform sampler2D detail_normal : filter_linear_mipmap_anisotropic, repeat_enable, hint_normal;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;

group_uniforms look;
uniform vec3 deep_color : source_color = vec3(0.016, 0.095, 0.19);
uniform vec3 scatter_color : source_color = vec3(0.02, 0.42, 0.48);
uniform vec3 shallow_tint : source_color = vec3(0.12, 0.62, 0.62);
uniform vec3 absorption = vec3(0.42, 0.075, 0.055);   // per metre
uniform vec3 foam_color : source_color = vec3(0.92, 0.95, 0.96);
uniform float sss_strength = 1.4;
uniform float refraction_strength = 0.05;
uniform float roughness_near = 0.045;
uniform float roughness_far = 0.12;
uniform float crest_foam_amount = 1.0;
uniform float shore_foam_amount = 1.0;
uniform float wake_foam_amount = 1.0;
uniform float shore_wave_attenuation = 14.0; // depth (m) over which waves shrink toward shore
group_uniforms;

// Debug view: 0 = normal, 1 = raw wake texture (R foam, G churn), 2 = final foam mask.
uniform int debug_view = 0;
uniform int bathymetry_overlay = 0; // 0 = off, 1 = naval draft/depth hydrographic bands

uniform vec3 sun_direction = vec3(0.4, 0.6, 0.3); // towards the sun
uniform vec3 sun_color : source_color = vec3(1.0, 0.95, 0.85);

varying vec3 v_world_flat;
varying vec2 v_shift;   // sideways (choppy) displacement of this vertex: the fine wake is looked up where the water is drawn
varying float v_spacing;
varying float v_height;

uniform float ripple_strength = 2.5;
uniform bool wake_detail = true; // test toggle: wake warp, ripple normals and island breakup

float srgb_to_lin(float c) {
	return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);
}

vec2 terrain_uv(vec2 xz) {
	return (xz - terrain_rect.xy) / terrain_rect.zw;
}

float seabed_height(vec2 xz) {
	vec2 uv = terrain_uv(xz);
	if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) {
		return -65.0;
	}
	return textureLod(terrain_height, uv, 0.0).r;
}

float shore_dist(vec2 xz) {
	vec2 uv = terrain_uv(xz);
	if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) {
		return 10000.0;
	}
	return textureLod(shore_distance, uv, 0.0).r;
}

void vertex() {
	vec3 wp = VERTEX;
	float scale = length(MODEL_MATRIX[0].xyz);
	v_spacing = max(UV2.x, UV2.y) * scale;
	float depth = sea_level - seabed_height(wp.xz);
	float atten = smoothstep(0.0, shore_wave_attenuation, depth);
	atten = mix(0.15, 1.0, atten) * step(0.0, depth + 1.0);

	vec3 disp = vec3(0.0);
	for (int c = 0; c < 3; c++) {
		float L = tile_sizes[c];
		float texel = L / fft_size;
		float w = 1.0 - smoothstep(L / 14.0, L / 5.0, v_spacing);
		if (w > 0.0) {
			float lod = max(log2(v_spacing / texel), 0.0);
			disp += textureLod(disp_tex, vec3(wp.xz / L, float(c)), lod).xyz * w;
		}
	}
	disp *= atten;
	// Stern hump behind fast ships: the wake texture's B channel holds height / hump_scale.
	vec2 wuv = (wp.xz - wake_rect.xy) / wake_rect.zw;
	if (all(greaterThan(wuv, vec2(0.0))) && all(lessThan(wuv, vec2(1.0)))) {
		// The wake viewport stores sRGB-encoded values; decode back to the linear height written.
		disp.y += srgb_to_lin(textureLod(wake_tex, wuv, 0.0).b) * hump_scale;
	}
	if (wake_fine_rect.z > 0.0) {
		vec2 fuv = (wp.xz + disp.xz - wake_fine_rect.xy) / wake_fine_rect.zw;
		if (all(greaterThan(fuv, vec2(0.0))) && all(lessThan(fuv, vec2(1.0)))) {
			disp.y += srgb_to_lin(textureLod(wake_fine_tex, fuv, 0.0).b) * fine_hump_scale;
		}
	}
	v_world_flat = wp;
	v_shift = disp.xz;
	v_height = disp.y;
	VERTEX = wp + disp;
}

void fragment() {
	vec2 xz = v_world_flat.xz;
	vec3 cam = CAMERA_POSITION_WORLD;
	vec3 world_pos = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	for (int i = 0; i < dry_count; i++) {
		vec4 wp4 = vec4(world_pos, 1.0);
		vec3 q = vec3(dot(dry_rows[i * 3], wp4), dot(dry_rows[i * 3 + 1], wp4), dot(dry_rows[i * 3 + 2], wp4));
		if (all(lessThan(abs(q), vec3(1.0)))) {
			discard;
		}
	}
	float dist = length(world_pos - cam);

	float depth_here = sea_level - seabed_height(xz);
	float atten = mix(0.15, 1.0, smoothstep(0.0, shore_wave_attenuation, depth_here));

	// --- normals and crest foam from the cascades
	float dhdx = 0.0, dhdz = 0.0, dxdx = 0.0, dzdz = 0.0, foam_crest = 0.0;
	for (int c = 0; c < 3; c++) {
		float L = tile_sizes[c];
		vec3 uvw = vec3(xz / L, float(c));
		vec4 d = texture(deriv_tex, uvw);
		vec4 dp = texture(disp_tex, uvw);
		dhdx += d.x; dhdz += d.y; dxdx += d.z; dzdz += d.w;
		foam_crest += dp.w * (c == 0 ? 0.5 : (c == 1 ? 0.85 : 0.35));
	}
	dhdx *= atten; dhdz *= atten; dxdx *= atten; dzdz *= atten;
	vec3 n = normalize(vec3(-dhdx / max(1.0 + dxdx, 0.2), 1.0, -dhdz / max(1.0 + dzdz, 0.2)));

	// Fine capillary detail, faded with distance.
	float detail_fade = 1.0 - smoothstep(60.0, 900.0, dist);
	if (detail_fade > 0.0) {
		vec2 t = vec2(TIME * 0.021, TIME * 0.013);
		vec3 dn1 = texture(detail_normal, xz / 6.3 + t).xyz * 2.0 - 1.0;
		vec3 dn2 = texture(detail_normal, xz / 3.7 - t.yx * 1.3).xyz * 2.0 - 1.0;
		vec2 dn = (dn1.xy + dn2.xy) * 0.12 * detail_fade;
		n = normalize(n + vec3(dn.x, 0.0, dn.y));
	}

	vec3 view_dir = normalize(cam - world_pos);

	// --- foam: crest + shoreline + wakes, broken up by a foam pattern
	// Warp the lookup by a few metres with low-frequency noise (moved by the waves' own normals), so
	// wake edges come out ragged and wandering instead of ruled straight.
	vec2 warp = (vec2(texture(foam_pattern, xz / 97.0).r, texture(foam_pattern, xz / 61.0 + 0.37).r) - 0.5) * 9.0
		+ (vec2(texture(foam_pattern, xz / 23.0 + 0.71).r, texture(foam_pattern, xz / 19.0).r) - 0.5) * 3.0
		+ n.xz * 4.0;
	vec2 wake_uv = (xz + (wake_detail ? warp : vec2(0.0)) - wake_rect.xy) / wake_rect.zw;
	float wake_in = step(0.0, wake_uv.x) * step(wake_uv.x, 1.0) * step(0.0, wake_uv.y) * step(wake_uv.y, 1.0);
	vec4 wake = texture(wake_tex, wake_uv) * wake_in;
	// Slick: smoothed water in a wide band around the wake (low G). Damp the small ripples there,
	// before the wake's own ripple crests are added below.
	float churn = srgb_to_lin(wake.g);
	float slick = smoothstep(0.02, 0.08, churn) * wake_in;
	// Fine wake (small craft): only a small warp, or the metre-wide lines would be torn apart.
	vec4 fwake = vec4(0.0);
	float fine_in = 0.0;
	vec2 fine_uv = vec2(0.0);
	if (wake_fine_rect.z > 0.0) {
		vec2 fwarp = wake_detail ? n.xz * 0.3 + (vec2(texture(foam_pattern, xz / 13.0).r, texture(foam_pattern, xz / 11.0 + 0.37).r) - 0.5) * 0.7 : vec2(0.0);
		fine_uv = (xz + v_shift + fwarp - wake_fine_rect.xy) / wake_fine_rect.zw;
		vec2 fe = min(fine_uv, 1.0 - fine_uv);
		fine_in = smoothstep(0.0, 0.04, min(fe.x, fe.y));
		fwake = texture(wake_fine_tex, fine_uv) * fine_in;
	}
	float fchurn = srgb_to_lin(fwake.g);
	slick = max(slick, smoothstep(0.02, 0.08, fchurn) * fine_in);
	n = normalize(mix(n, normalize(vec3(n.x * 0.45, 1.0, n.z * 0.45)), slick * 0.7));
	// Wake height (B: hump, bow-wave crest, diverging-wave ripples) tilts the normal so it lights as waves.
	if (wake_detail) {
		vec2 px = 1.0 / vec2(textureSize(wake_tex, 0));
		float hx = srgb_to_lin(texture(wake_tex, wake_uv + vec2(px.x, 0.0)).b) - srgb_to_lin(texture(wake_tex, wake_uv - vec2(px.x, 0.0)).b);
		float hz = srgb_to_lin(texture(wake_tex, wake_uv + vec2(0.0, px.y)).b) - srgb_to_lin(texture(wake_tex, wake_uv - vec2(0.0, px.y)).b);
		vec2 slope = vec2(hx, hz) * hump_scale / (2.0 * px * wake_rect.zw);
		n = normalize(n + vec3(-slope.x, 0.0, -slope.y) * wake_in * ripple_strength);
		if (fine_in > 0.0) {
			vec2 fpx = 1.0 / vec2(textureSize(wake_fine_tex, 0));
			float fhx = srgb_to_lin(texture(wake_fine_tex, fine_uv + vec2(fpx.x, 0.0)).b) - srgb_to_lin(texture(wake_fine_tex, fine_uv - vec2(fpx.x, 0.0)).b);
			float fhz = srgb_to_lin(texture(wake_fine_tex, fine_uv + vec2(0.0, fpx.y)).b) - srgb_to_lin(texture(wake_fine_tex, fine_uv - vec2(0.0, fpx.y)).b);
			vec2 fslope = vec2(fhx, fhz) * fine_hump_scale / (2.0 * fpx * wake_fine_rect.zw);
			n = normalize(n + vec3(-fslope.x, 0.0, -fslope.y) * fine_in * ripple_strength * 0.6);
		}
	}
	// Churned water is lumpy: vary its strength (never down to a gap) at a few tens of metres.
	wake.r *= mix(0.4, 1.0, smoothstep(0.25, 0.75, texture(foam_pattern, xz / 31.0 + n.xz * 0.2).r));

	float sd = shore_dist(xz);
	float shore_band = sin(sd * 0.21 - TIME * 1.15 + texture(foam_pattern, xz / 230.0).r * 6.0) * 0.5 + 0.5;
	float shore_zone = 1.0 - smoothstep(4.0, 70.0, sd);
	float foam_shore = (pow(shore_band, 6.0) * shore_zone + (1.0 - smoothstep(0.0, 9.0, sd))) * shore_foam_amount;

	// Depth-buffer contact foam where the water meets rocks and hulls.
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 scene_ndc = vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	vec4 scene_view = INV_PROJECTION_MATRIX * scene_ndc;
	scene_view.xyz /= scene_view.w;
	float thickness = max(length(scene_view.xyz) - length(VERTEX), 0.0);
	float contact = 1.0 - smoothstep(0.0, 1.6, thickness);

	float foam_mask = clamp(foam_crest * crest_foam_amount, 0.0, 1.5)
		+ foam_shore + contact * 0.7;
	float pattern = texture(foam_pattern, xz / 21.0 + n.xz * 0.15).r * 0.6 + texture(foam_pattern, xz / 5.3).r * 0.4;
	float foam = smoothstep(1.0 - foam_mask, 1.0 - foam_mask + 0.5, pattern) * clamp(foam_mask * 1.5, 0.0, 1.0);
	// Wake foam is broken up by a fine (metre-scale) pattern, so as it ages it thins into sparser
	// speckle along the whole line instead of the coarse pattern cutting it into separate patches.
	float wake_r = wake.r * wake_foam_amount;
	// Islands: coarse blobs (~17 m) times fine grain (2-5 m) at non-integer scale ratios. The threshold
	// rises as the wake ages (lower R), so old wake breaks into lacy islands instead of fading to a haze.
	// Smooth simplex blobs (not the cellular foam pattern, whose high values are thin ridges that
	// threshold into flakes), with the cellular grain only roughening the island edges.
	float blobs = texture(wake_noise, xz / 210.0 + n.xz * 0.03).r * 0.7 + texture(wake_noise, xz / 61.0).r * 0.3;
	float grain = smoothstep(0.1, 0.5, texture(foam_pattern, xz / 4.7 + n.xz * 0.1).r);
	float lace = smoothstep(0.3, 0.7, blobs) * 0.8 + grain * 0.2;
	// Coverage tops out near 85% so water shows through fresh wake; edges stay lacy; opacity also fades.
	float thr = 1.0 - wake_r * 0.85;
	foam = max(foam, smoothstep(thr, thr + 0.25, lace) * clamp(wake_r * 2.5, 0.0, 1.0));
	foam = max(foam, smoothstep(0.2, 0.7, churn * (0.55 + pattern))); // churned centre of the wake
	// Fine wake foam: streaky metre-scale grain; aerated (G) white is near-opaque, aged R thins into streaks.
	float fr = fwake.r * wake_foam_amount;   // authored linear, like the main wake's R (the sRGB decode crushed mid-age slick to nothing)
	if (fr + fchurn > 0.001) {
		float fgrain = texture(foam_pattern, xz / 1.9 + n.xz * 0.05).r * 0.6 + texture(foam_pattern, xz / 0.71).r * 0.4;
		float fthr = 1.0 - fr * 0.9;
		// soft milky sheet under the grain, and a wide threshold so the grain reads as streaky lace, not hard flakes
		foam = max(foam, smoothstep(fthr - 0.1, fthr + 0.35, fgrain) * clamp(fr * 2.5, 0.0, 1.0));
		foam = max(foam, fr * 0.4);
		// churn stays broken by the grain (about 75% cover at most) so fresh slick is not one flat white band
		foam = max(foam, smoothstep(0.3, 0.62, fchurn * (0.25 + fgrain * 1.1)) * (0.7 + 0.3 * fgrain));
	}
	foam = clamp(foam, 0.0, 1.0);

	// Wake turbulence roughens the surface.
	n = normalize(n + vec3(texture(foam_pattern, xz / 3.0 + TIME * 0.05).r - 0.5, 0.0, texture(foam_pattern, xz / 3.0 - TIME * 0.04).g - 0.5) * (wake.r + fr) * 0.8);

	// --- water body: absorption with refraction of whatever is below (seabed, hull)
	float col_depth = min(max(depth_here, 0.0) / max(view_dir.y, 0.25), thickness);
	vec3 transmittance = exp(-absorption * col_depth);
	vec2 refr_uv = SCREEN_UV + n.xz * refraction_strength * clamp(col_depth / 6.0, 0.0, 1.0);
	float refr_depth = texture(depth_tex, refr_uv).r;
	vec4 rv = INV_PROJECTION_MATRIX * vec4(refr_uv * 2.0 - 1.0, refr_depth, 1.0);
	rv.xyz /= rv.w;
	if (length(rv.xyz) < length(VERTEX)) {
		refr_uv = SCREEN_UV; // do not refract things above the water
	}
	vec3 below = textureLod(screen_tex, refr_uv, 0.0).rgb;

	float shallow = exp(-max(depth_here, 0.0) / 9.0);
	vec3 body = mix(deep_color, shallow_tint, shallow * 0.55);
	float sun_up = clamp(sun_direction.y, 0.05, 1.0);

	// Subsurface scattering through crests facing away from the sun.
	float sss_view = pow(clamp(dot(view_dir, -normalize(vec3(sun_direction.x, 0.0, sun_direction.z))) * 0.5 + 0.5, 0.0, 1.0), 3.0);
	float crest = clamp(v_height * 0.35 + 0.15, 0.0, 1.0);
	float sss = sss_strength * crest * (sss_view * 0.7 + 0.3) * (1.0 - clamp(n.y, 0.0, 1.0) + 0.15) * atten;

	// Far ocean: mips flatten the normals, so widen the highlight instead of losing it.
	float far = smoothstep(150.0, 6000.0, dist);

	vec3 albedo_water = body * (1.0 - transmittance) ;
	ALBEDO = mix(albedo_water, foam_color, foam);
	vec3 emission = below * transmittance * (1.0 - foam);
	emission += scatter_color * sss * sun_color * sun_up * (1.0 - foam) * 0.35;
	EMISSION = emission;
	// Specular anti-aliasing: mips average away normal detail, so push the lost slope variance
	// into roughness. Keeps a broad sun sheen at distance instead of pixel glitter.
	float rough = mix(roughness_near, roughness_far, smoothstep(30.0, 900.0, dist));
	rough = mix(rough, roughness_far * 1.6, far);
	rough += length(fwidth(n)) * 0.35;
	rough *= 1.0 - 0.35 * slick; // slicks are glossier
	ROUGHNESS = mix(clamp(rough, 0.0, 0.4), 0.85, foam);
	METALLIC = 0.0;
	SPECULAR = mix(0.5, 0.15, foam);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	ALPHA = clamp(thickness / 0.35, 0.0, 1.0);
	if (debug_view == 1) { ALBEDO = vec3(0.0); EMISSION = vec3(wake.r, wake.g, 0.08); ROUGHNESS = 1.0; SPECULAR = 0.0; }
	if (debug_view == 2) { ALBEDO = vec3(0.0); EMISSION = vec3(foam); ROUGHNESS = 1.0; SPECULAR = 0.0; }

	// Editor Bathymetry / Naval Draft Depth Overlay (shoals < 5m, amphib 5-12m, DDG 12-25m, sub/deep > 25m)
	if (bathymetry_overlay == 1) {
		float d = max(depth_here, 0.0);
		vec3 band = d < 5.0
			? vec3(0.90, 0.24, 0.18)
			: (d < 12.0 ? vec3(0.92, 0.72, 0.18)
			: (d < 25.0 ? vec3(0.14, 0.78, 0.88) : vec3(0.08, 0.28, 0.62)));
		float fw = max(fwidth(d), 0.12);
		float l5 = 1.0 - smoothstep(fw * 0.8, fw * 2.0, abs(d - 5.0));
		float l12 = 1.0 - smoothstep(fw * 0.8, fw * 2.0, abs(d - 12.0));
		float l25 = 1.0 - smoothstep(fw * 0.8, fw * 2.0, abs(d - 25.0));
		float l50 = 1.0 - smoothstep(fw * 0.8, fw * 2.0, abs(d - 50.0));
		float line = clamp(max(max(l5, l12), max(l25, l50)), 0.0, 1.0);
		vec3 bathy = mix(band, vec3(1.0, 1.0, 1.0), line * 0.85);
		ALBEDO = mix(ALBEDO, bathy, 0.55);
		EMISSION = mix(EMISSION, bathy * 0.45, 0.55);
	}
}
