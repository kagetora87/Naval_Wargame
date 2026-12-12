shader_type sky;
// Photographic Pacific maritime sky with:
//   - Fair-weather 3D normal-mapped trade-wind cumulus (2-layer height parallax)
//   - High-altitude mare's-tail cirrus veil
//   - Heavy brooding storm stratocumulus/nimbostratus deck (driven by `storminess`)
//   - Towering cylindrical horizon-ring Cumulonimbus thunderhead columns (3D normal-lit)
// No TIME use so the radiance map is only rebuilt when the sun or weather changes (0 ms runtime cost).

uniform vec3 zenith_color : source_color = vec3(0.20, 0.42, 0.78);
uniform vec3 horizon_color : source_color = vec3(0.66, 0.79, 0.90);
uniform vec3 ground_color : source_color = vec3(0.34, 0.43, 0.52);
uniform sampler2D cloud_noise : filter_linear_mipmap, repeat_enable;
uniform sampler2D cumulus_normal : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D cirrus_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D storm_density : filter_linear_mipmap, repeat_enable;
uniform sampler2D storm_normal : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D cumulonimbus_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D cumulonimbus_normal : hint_normal, filter_linear_mipmap, repeat_disable;
uniform float cloud_cover = 0.5;
uniform float storminess : hint_range(0.0, 1.0) = 0.0;
uniform float cumulonimbus_amount : hint_range(0.0, 1.0) = 0.65;

const float PI_VAL = 3.14159265;

// Sample one towering cumulonimbus thunderhead placed on the distant horizon ring.
void sample_cb_cell(
	float az, float elev, vec3 d, vec3 sun_dir, vec3 sun_tint, float sun_lum,
	vec3 hor_col, float storm, float cb_amt,
	float center_az, float half_w, float height_rad, float tile_idx, bool flip_u, float presence_floor,
	inout vec3 col
) {
	float vis = smoothstep(presence_floor, presence_floor + 0.35, cb_amt);
	if (vis <= 0.001) return;

	// Shortest signed angular delta in [-PI, PI]
	float da = mod(az - center_az + PI_VAL, 2.0 * PI_VAL) - PI_VAL;
	if (abs(da) > half_w) return;

	float u_local = (da / half_w) * 0.5 + 0.5;
	if (flip_u) u_local = 1.0 - u_local;
	float v_local = 1.0 - (elev + 0.006) / height_rad;
	if (v_local < 0.0 || v_local > 1.0) return;

	vec2 tile_uv = vec2(tile_idx * 0.5 + u_local * 0.5, v_local);
	vec4 cb = texture(cumulonimbus_tex, tile_uv);
	float a = cb.a * vis;
	if (a <= 0.002) return;

	vec3 n_ts = texture(cumulonimbus_normal, tile_uv).rgb * 2.0 - 1.0;
	if (flip_u) n_ts.x = -n_ts.x;

	// Billboard tangent frame facing inward toward the camera at center_az
	vec3 fwd   = -normalize(vec3(sin(center_az), 0.0, -cos(center_az)));
	vec3 right = vec3(cos(center_az), 0.0, sin(center_az));
	vec3 up    = vec3(0.0, 1.0, 0.0);
	vec3 wn = normalize(right * n_ts.x * 1.35 + up * n_ts.y * 1.25 + fwd * max(n_ts.z, 0.22));

	float ndl = dot(wn, sun_dir);
	float sd = dot(d, sun_dir);

	// Preserve NB3's photographic internal cauliflower depth + brooding flat rain base
	float internal_lum = cb.r;
	float height_t = clamp(1.0 - v_local, 0.0, 1.0); // 0 = rain base, 1 = anvil crown
	float direct = smoothstep(-0.35, 0.80, ndl);
	float silver = pow(max(sd, 0.0), 6.0) * (1.0 - a * 0.55) * 0.38 * (1.0 - storm * 0.65);

	vec3 fair_shadow = mix(hor_col * 0.62, vec3(0.32, 0.39, 0.50), 0.60);
	vec3 fair_lit    = mix(vec3(0.95, 0.95, 0.93), vec3(1.04, 0.99, 0.91), pow(max(sd, 0.0), 3.0)) * sun_tint;
	vec3 storm_shadow = vec3(0.15, 0.19, 0.24);
	vec3 storm_lit    = vec3(0.56, 0.60, 0.66) * sun_tint;

	vec3 shadow_c = mix(fair_shadow, storm_shadow, storm);
	vec3 lit_c    = mix(fair_lit, storm_lit, storm);

	// Combine 3D normal lighting with NB3's photographic luminance & darker rain-curtain base
	float shade = clamp(internal_lum * mix(0.45, 1.18, direct) * mix(0.65, 1.08, height_t), 0.0, 1.0);
	vec3 cb_col = mix(shadow_c, lit_c, shade) * mix(sun_lum, 0.90, storm) + vec3(1.0, 0.96, 0.88) * silver;

	// Distant Pacific marine aerial perspective (crisp towering silhouette, misty rain base at sea level)
	float dist_haze = mix(0.18, 0.12, storm);
	float base_mist = 1.0 - smoothstep(0.0, 0.038, elev);
	cb_col = mix(cb_col, hor_col * 0.96, clamp(dist_haze + base_mist * 0.48, 0.0, 0.82));

	// Soft cut right at the sea horizon so rain shafts dissolve naturally into sea mist
	float hor_cut = smoothstep(-0.002, 0.012, elev);
	col = mix(col, cb_col, clamp(a * hor_cut * mix(0.92, 0.97, storm), 0.0, 0.97));
}

void sky() {
	vec3 d = EYEDIR;
	float y = d.y;

	// Shift sky palette from crisp Pacific blue to brooding maritime storm slate
	vec3 zen = mix(zenith_color, vec3(0.15, 0.20, 0.26), storminess);
	vec3 hor = mix(horizon_color, vec3(0.35, 0.41, 0.48), storminess);
	// Deep Pacific navy-blue ocean bounce below the horizon so overhanging hulls reflect rich sea blue
	vec3 sea_deep = mix(vec3(0.05, 0.13, 0.25), vec3(0.07, 0.10, 0.14), storminess);

	vec3 col = mix(hor, zen, pow(clamp(y, 0.0, 1.0), 0.45));
	if (y < 0.0) {
		col = mix(hor * 0.88, sea_deep, pow(clamp(-y * 2.6, 0.0, 1.0), 0.65));
		// Sunlit ocean-glint bounce band reflected onto flared hulls & bridge overhangs
		vec2 d_xz = normalize(d.xz + vec2(1e-5));
		vec2 s_xz = normalize(LIGHT0_DIRECTION.xz + vec2(1e-5));
		float sea_glint = pow(max(dot(d_xz, s_xz), 0.0), 10.0) * smoothstep(-0.60, -0.02, y) * (1.0 - storminess * 0.85);
		col += LIGHT0_COLOR * (0.45 * sea_glint);
	}
	float sd = dot(d, LIGHT0_DIRECTION);
	vec3 sun = LIGHT0_COLOR * LIGHT0_ENERGY;
	vec3 sun_tint = max(LIGHT0_COLOR, vec3(0.85));
	float sun_lum = clamp(max(sun.r, max(sun.g, sun.b)), 0.72, 1.15);

	// Sun disc + atmospheric aureole (diffused behind overcast in storm mode)
	float sun_vis = mix(1.0, 0.10, storminess);
	col += sun * sun_vis * (smoothstep(0.99955, 0.99975, sd) * 25.0 + pow(max(sd, 0.0), 300.0) * 1.2 + pow(max(sd, 0.0), 8.0) * 0.12);

	if (y > -0.005) {
		// 1. High-altitude cirrus veil (fades out under heavy storm overcast)
		if (y > 0.002 && cloud_cover > 0.01 && storminess < 0.95) {
			float t_cir = sqrt(y * y + 0.14) - y;
			vec2 uv_cir = d.xz * t_cir * 6.5 + vec2(0.41, 0.19);
			float cir = texture(cirrus_tex, uv_cir).r;
			float cir_fade = smoothstep(0.01, 0.22, y) * (1.0 - storminess);
			float cir_alpha = cir * 0.36 * cir_fade * clamp(cloud_cover * 1.5, 0.3, 1.0);
			vec3 cir_col = mix(vec3(0.92, 0.95, 0.99), vec3(1.04, 1.00, 0.94), pow(max(sd, 0.0), 3.0)) * sun_tint;
			col = mix(col, cir_col, clamp(cir_alpha, 0.0, 0.65));
		}

		// 2. Curved-earth spherical shell cloud deck: blends fair cumulus -> brooding storm deck
		if (y > 0.002 && cloud_cover > 0.01) {
			float h_base = mix(0.032, 0.022, storminess);
			float h_top  = mix(0.048, 0.038, storminess);
			float t_base = sqrt(y * y + h_base) - y;
			float t_top  = sqrt(y * y + h_top)  - y;
			float scale1 = mix(9.8, 7.6, storminess);
			vec2 uv_base = d.xz * t_base * scale1 + vec2(0.17, 0.31);
			vec2 uv_top  = d.xz * t_top  * scale1 + vec2(0.17, 0.31);

			mat2 rot = mat2(vec2(0.80, -0.60), vec2(0.60, 0.80));
			vec2 uv2 = (rot * (d.xz * t_base)) * mix(5.8, 4.4, storminess) + vec2(0.63, 0.27);
			vec2 sun_off = normalize(LIGHT0_DIRECTION.xz + vec2(1e-4)) * 0.024;

			// Fair-weather cumulus sample
			float fd_base = texture(cloud_noise, uv_base).r;
			float fd_top  = texture(cloud_noise, uv_top).r;
			float fd2     = texture(cloud_noise, uv2).r;
			float fd_sun  = texture(cloud_noise, uv_top + sun_off).r;
			vec3 fn1 = texture(cumulus_normal, uv_top).rgb * 2.0 - 1.0;
			vec3 fn2_raw = texture(cumulus_normal, uv2).rgb * 2.0 - 1.0;

			// Storm stratocumulus/nimbostratus deck sample
			float sd_base = texture(storm_density, uv_base).r;
			float sd_top  = texture(storm_density, uv_top).r;
			float sd2     = texture(storm_density, uv2).r;
			float sd_sun  = texture(storm_density, uv_top + sun_off).r;
			vec3 sn1 = texture(storm_normal, uv_top).rgb * 2.0 - 1.0;
			vec3 sn2_raw = texture(storm_normal, uv2).rgb * 2.0 - 1.0;

			float d_base = mix(fd_base, sd_base, storminess);
			float d_top  = mix(fd_top,  sd_top,  storminess);
			float d2     = mix(fd2,     sd2,     storminess);
			float d_sun  = mix(fd_sun,  sd_sun,  storminess);

			float d1 = max(d_top, d_base * 0.88);
			float crown_mask = smoothstep(-0.10, 0.30, d_top - d_base * 0.75);

			vec3 n1 = normalize(mix(fn1, sn1, storminess));
			vec3 n2_raw = normalize(mix(fn2_raw, sn2_raw, storminess));
			vec2 n2_xy = transpose(rot) * n2_raw.xy;
			vec3 n2 = vec3(n2_xy, n2_raw.z);

			float raw_dens = max(d1, d2 * mix(0.68, 0.85, storminess));
			float cover_bias = (cloud_cover - 0.5) * 0.55;
			float dens = smoothstep(0.10 - cover_bias, 0.76 - cover_bias * 0.5, raw_dens);

			float w2 = smoothstep(0.05, 0.35, d2 * mix(0.68, 0.85, storminess) - d1);
			vec3 n_ts = normalize(mix(n1, n2, w2));

			vec3 cn = normalize(vec3(n_ts.x * 1.35, max(n_ts.z, 0.15) * 0.80, -n_ts.y * 1.35));
			float ndl = dot(cn, LIGHT0_DIRECTION);

			float lobe_lit = smoothstep(-0.40, 0.78, ndl);
			float sun_self_shadow = smoothstep(-0.28, 0.25, d_top - d_sun);
			float vertical_shade = mix(0.42, 1.0, crown_mask);
			float forward_scatter = pow(max(sd, 0.0), 2.5) * mix(0.18, 0.08, storminess);
			float silver_lining = pow(max(sd, 0.0), 7.0) * (1.0 - dens * 0.60) * mix(0.48, 0.14, storminess);

			vec3 fair_shadow  = mix(hor * 0.66, vec3(0.42, 0.52, 0.66), 0.60);
			vec3 fair_lit     = mix(vec3(0.98, 0.98, 0.96), vec3(1.06, 1.01, 0.92), pow(max(sd, 0.0), 3.0)) * sun_tint;
			vec3 storm_shadow = vec3(0.16, 0.20, 0.26);
			vec3 storm_lit    = vec3(0.56, 0.61, 0.68) * sun_tint;

			vec3 shadow_col = mix(fair_shadow, storm_shadow, storminess);
			vec3 lit_col    = mix(fair_lit, storm_lit, storminess);
			float light_mix = clamp((lobe_lit * 0.55 + sun_self_shadow * 0.45) * vertical_shade + forward_scatter, 0.0, 1.0);
			vec3 cloud_col = mix(shadow_col, lit_col, light_mix) * mix(sun_lum, 0.88, storminess) + vec3(1.0, 0.96, 0.88) * silver_lining;

			// Marine atmospheric perspective into horizon haze
			float horizon_fade = smoothstep(0.012, 0.20, y);
			cloud_col = mix(hor * 0.98, cloud_col, mix(0.32, 1.0, horizon_fade));
			float deck_hor_fade = smoothstep(0.008, 0.09, y);
			float alpha = dens * deck_hor_fade * mix(0.94, 0.97, storminess);

			col = mix(col, cloud_col, alpha);
		}

		// 3. Towering Cumulonimbus thunderhead columns on the distant Pacific horizon ring
		// Composited after the upper deck so vertical cauliflower towers & rain shafts loom dramatically above the sea.
		float elev = asin(clamp(y, -1.0, 1.0));
		if (cumulonimbus_amount > 0.01 && elev > -0.005 && elev < 0.38) {
			float az = atan(d.x, -d.z);
			// Cell 1: Monumental anvil column (looms over horizon in ref2_sternquarter)
			sample_cb_cell(az, elev, d, LIGHT0_DIRECTION, sun_tint, sun_lum, hor, storminess, cumulonimbus_amount,
				1.92, 0.38, 0.25, 0.0, false, 0.05, col);
			// Cell 2: Broad multi-cell supercell thunderhead (looms over horizon in ref1_bowquarter)
			sample_cb_cell(az, elev, d, LIGHT0_DIRECTION, sun_tint, sun_lum, hor, storminess, cumulonimbus_amount,
				-0.45, 0.42, 0.22, 1.0, false, 0.15, col);
			// Cell 3: Secondary distant mirrored anvil column (emerges strongly in rain/storm)
			sample_cb_cell(az, elev, d, LIGHT0_DIRECTION, sun_tint, sun_lum, hor, storminess, cumulonimbus_amount,
				0.68, 0.34, 0.22, 0.0, true, 0.45, col);
		}
	}
	COLOR = col;
}
