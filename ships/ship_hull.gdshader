shader_type spatial;
// AAA Maritime Warship Hull & Superstructure Shader:
//  - Preserves all glTF PBR maps (albedo, normal, ORM, UV2 baked AO)
//  - Steel-plate "oil-canning" frame-to-frame normal undulation (breaks up flat hull walls)
//  - Dynamic world-height wet waterline & sea-spray gloss band (0..4.5 m above ocean)
//  - Semi-gloss marine silicone-alkyd clearcoat & crisp Fresnel grazing sheen

render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec4 albedo_color : source_color = vec4(1.0);
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_albedo_tex = false;

uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_normal_tex = false;
uniform float normal_scale = 1.0;

uniform sampler2D orm_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_orm_tex = false;
uniform float base_roughness = 0.50;
uniform float base_metallic = 0.0;

uniform sampler2D ao_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_ao_tex = false;
uniform float ao_light_affect = 0.55;

uniform sampler2D grime_tex : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform bool has_grime_tex = false;

uniform vec2 uv1_scale = vec2(1.0, 1.0);
uniform vec2 uv1_offset = vec2(0.0, 0.0);

// Hull-specific physical sheen parameters
uniform float is_hull = 1.0;             // 1.0 = outer hull plating, 0.0 = painted superstructure
uniform float oil_can_strength = 0.032;  // subtle realistic vertical rib-to-rib steel plate undulation
uniform float wet_height = 3.8;          // base height (m) of sea-spray wet zone above waterline
uniform float wet_spread = 1.7;          // vertical blend feather (m)

varying vec3 v_local_pos;
varying vec3 v_world_pos;
varying vec3 v_world_nrm;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void vertex() {
	v_local_pos = VERTEX;
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_nrm = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	vec2 uv = UV * uv1_scale + uv1_offset;

	// 1. Base glTF PBR channels
	vec3 alb = albedo_color.rgb;
	if (has_albedo_tex) {
		alb *= texture(albedo_tex, uv).rgb;
	}
	if (has_grime_tex) {
		vec4 gr = texture(grime_tex, UV2);
		alb = mix(alb, gr.rgb, gr.a);
	}

	float rough = base_roughness;
	float metal = base_metallic;
	if (has_orm_tex) {
		vec3 orm = texture(orm_tex, uv).rgb;
		rough = orm.g;
		metal = orm.b;
	}

	// Tighten dry marine silicone-alkyd paint roughness so hulls visibly catch sun & sky sheen
	float dry_rough = mix(clamp(rough * 0.65, 0.24, 0.46), clamp(rough * 0.46, 0.16, 0.30), is_hull);

	// 2. Dynamic World-Height Wet Waterline & Sea-Spray Band (strongest on hull sides near ocean)
	float side_facing = 1.0 - abs(v_world_nrm.y); // 1 on vertical/flared hull sides, 0 on flat horizontal decks
	float spray_var = vnoise(vec2(v_local_pos.z * 0.14, v_local_pos.x * 0.25)) * 1.5
	                + vnoise(vec2(v_local_pos.z * 0.65, v_local_pos.y * 0.55)) * 0.75;
	float local_wet_h = wet_height + (spray_var - 0.85) * 1.4;
	float wet_band = 1.0 - smoothstep(local_wet_h - wet_spread, local_wet_h + wet_spread * 0.55, v_world_pos.y);
	// Wet streak drips running down above the main waterline
	float drips = smoothstep(0.56, 0.88, vnoise(vec2(v_local_pos.z * 1.9, v_local_pos.y * 0.20)))
	            * (1.0 - smoothstep(local_wet_h, local_wet_h + 3.2, v_world_pos.y)) * 0.55;
	float wet = clamp((wet_band + drips) * side_facing * mix(0.20, 1.0, is_hull), 0.0, 1.0);

	// Wet painted steel darkens & turns mirror-glossy
	alb *= mix(1.0, 0.64, wet);
	float final_rough = mix(dry_rough, 0.05, wet);

	// 3. Authentic Naval Steel "Oil-Canning" (subtle vertical frame-to-frame rib undulation + broad plate warp)
	// Real warships show faint vertical rib creases (~1.6 m frame spacing) and broad organic steel-plate flex —
	// never a quilted square waffle!
	float pi = 3.14159265;
	float frame_z = v_local_pos.z / 1.65;
	float rib_var = 0.55 + 0.75 * vnoise(vec2(floor(frame_z) * 0.73, floor(v_local_pos.y / 3.2) * 1.1));
	float du_rib = cos(fract(frame_z) * pi) * rib_var;
	// Broad organic hull-plate warp (6-10 m scale) so highlights sweep smoothly across the hull
	float warp_x = (vnoise(vec2(v_local_pos.z * 0.18, v_local_pos.y * 0.22)) - 0.5) * 1.6;
	float warp_y = (vnoise(vec2(v_local_pos.z * 0.15 + 17.3, v_local_pos.y * 0.28)) - 0.5) * 1.1;
	float du = du_rib * 0.65 + warp_x * 0.65;
	float dv = warp_y * 0.55;
	// Subtle vertical water-film trickle ripples inside splash zone
	float film = (vnoise(vec2(v_local_pos.z * 3.8, v_local_pos.y * 1.8)) - 0.5) * 0.45 * wet;

	float oc_amt = oil_can_strength * side_facing * mix(0.22, 1.0, is_hull);

	// 4. Combine glTF Normal Map + Oil-Canning Plate Normal Perturbation
	vec3 n_ts = vec3(0.0, 0.0, 1.0);
	if (has_normal_tex) {
		n_ts = texture(normal_tex, uv).rgb * 2.0 - 1.0;
		n_ts.xy *= normal_scale;
		n_ts.z = sqrt(max(1.0 - dot(n_ts.xy, n_ts.xy), 0.01));
	}
	n_ts.x += (du + film) * oc_amt * 2.2;
	n_ts.y += (dv + film * 0.5) * oc_amt * 1.4;
	n_ts = normalize(n_ts);
	NORMAL_MAP = n_ts * 0.5 + 0.5;
	NORMAL_MAP_DEPTH = 1.0;

	// 5. Final PBR outputs
	ALBEDO = alb;
	ROUGHNESS = final_rough;
	METALLIC = max(metal, mix(0.06, 0.16, is_hull));
	SPECULAR = mix(0.68, 0.85, wet);

	// Crisp semi-gloss marine enamel clearcoat (mirror-wet sheen near waterline)
	CLEARCOAT = mix(mix(0.48, 0.88, is_hull), 1.0, wet);
	CLEARCOAT_ROUGHNESS = mix(mix(0.18, 0.09, is_hull), 0.03, wet);

	// Subtle Fresnel sky & sunlit sea-glint shimmer across hull flare & wet lower hull
	float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fresnel = pow(1.0 - ndv, 3.2);
	float plate_glint = clamp(0.5 + 0.35 * du + 0.25 * dv, 0.0, 1.0);
	vec3 sky_sheen = vec3(0.56, 0.70, 0.86) * fresnel * mix(0.05, 0.16, is_hull) * mix(0.82, 1.22, plate_glint);
	vec3 wet_glint = vec3(0.70, 0.82, 0.96) * fresnel * wet * (0.20 + 0.22 * plate_glint);
	EMISSION = (sky_sheen + wet_glint) * (1.0 - final_rough * 0.55);

	if (has_ao_tex) {
		AO = texture(ao_tex, UV2).r;
		AO_LIGHT_AFFECT = ao_light_affect;
	}
}
