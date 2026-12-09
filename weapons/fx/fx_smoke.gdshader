shader_type spatial;
// Lit smoke billboard. The atlas (assets/effects/smoke_atlas.png, tools/fx/fxgen.py) holds cauliflower puffs
// with a baked normal (RG) and crease shade (B), so the sun and nearby lights (rocket flame, fires) light each
// lobe with a bright and a shadow side. `emission` adds flame under-lighting that fades with age.
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert_wrap, specular_disabled;

uniform sampler2D atlas : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform float atlas_grid = 4.0;
uniform float roundness = 0.45;       // blend toward a sphere normal over the whole card
uniform vec3 emission_color : source_color = vec3(1.0, 0.45, 0.12);
uniform float emission = 0.0;         // at birth
uniform float emission_decay = 0.5;   // s
uniform float emission_core = 0.0;    // emission only in the thick middle (fire inside smoke)
uniform float translucency = 0.35;
uniform float soft_distance = 2.0;
uniform float near_fade = 2.0;
uniform float min_angle = 0.0025;     // keep at least this angular size (RTS distance readability)
uniform float density = 1.0;
uniform float far_boost = 1.0;        // extra opacity far away (readability from RTS height), full at far_end
uniform float far_start = 300.0;
uniform float far_end = 1500.0;
// self-lit silver for thin veils (chaff haze): a floor so the shadow side never goes darker than a cool grey,
// plus forward scattering that brightens and warms the veil when the camera looks toward the sun. 0 = off.
uniform float glow_floor = 0.0;
uniform float scatter = 0.0;
uniform float scatter_pow = 4.0;
uniform vec3 sun_dir = vec3(0.4, 0.6, 0.3);
uniform vec3 scatter_color : source_color = vec3(1.0, 0.95, 0.85);

varying float v_age;
varying float v_rot;
varying flat float v_frame;

void vertex() {
	vec3 pos = MODEL_MATRIX[3].xyz;
	float sx = length(MODEL_MATRIX[0].xyz);
	float cam_dist = length(INV_VIEW_MATRIX[3].xyz - pos);
	sx = max(sx, cam_dist * min_angle);
	float a = INSTANCE_CUSTOM.x;
	vec3 cx = normalize(INV_VIEW_MATRIX[0].xyz), cy = normalize(INV_VIEW_MATRIX[1].xyz);
	vec3 x = cx * cos(a) + cy * sin(a);
	vec3 y = -cx * sin(a) + cy * cos(a);
	mat4 world = mat4(vec4(x * sx, 0.0), vec4(y * sx, 0.0), vec4(normalize(INV_VIEW_MATRIX[2].xyz) * sx, 0.0), vec4(pos, 1.0));
	MODELVIEW_MATRIX = VIEW_MATRIX * world;
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	v_age = INSTANCE_CUSTOM.y;
	v_rot = a;
	v_frame = INSTANCE_CUSTOM.z;
}

void fragment() {
	float f = mod(round(v_frame), atlas_grid * atlas_grid);
	vec2 cell = vec2(mod(f, atlas_grid), floor(f / atlas_grid));
	vec4 tex = texture(atlas, (UV + cell) / atlas_grid);
	vec2 nxy = tex.rg * 2.0 - 1.0;
	nxy.y = -nxy.y;
	// card-space normal, then rotate by the particle's roll into view space (card x/y follow the roll)
	vec2 c = UV * 2.0 - 1.0;
	vec3 nc = normalize(mix(vec3(nxy, sqrt(max(1.0 - dot(nxy, nxy), 0.0))), normalize(vec3(c.x, -c.y, 1.2)), roundness));
	float ca = cos(v_rot), sa = sin(v_rot);
	vec3 nv = vec3(nc.x * ca - nc.y * sa, nc.x * sa + nc.y * ca, nc.z);
	NORMAL = normalize(nv);
	ALBEDO = COLOR.rgb * (0.55 + 0.45 * tex.b);
	ROUGHNESS = 1.0;
	BACKLIGHT = ALBEDO * translucency;
	float e = emission * exp(-v_age / max(emission_decay, 0.01));
	e *= mix(1.0, smoothstep(0.35, 0.95, tex.a) * tex.b, emission_core);
	EMISSION = emission_color * e;
	if (glow_floor + scatter > 0.0) {
		vec3 lv = normalize((VIEW_MATRIX * vec4(sun_dir, 0.0)).xyz);
		float fwd = pow(max(dot(-VIEW, lv), 0.0), scatter_pow);
		EMISSION += ALBEDO * glow_floor + COLOR.rgb * scatter_color * scatter * fwd;
	}
	float scene_depth = texture(depth_tex, SCREEN_UV).r;
	vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	sv.xyz /= sv.w;
	float soft = clamp((VERTEX.z - sv.z) / soft_distance, 0.0, 1.0);
	float near = smoothstep(near_fade * 0.5, near_fade * 2.0, -VERTEX.z);
	float far_k = mix(1.0, far_boost, smoothstep(far_start, far_end, -VERTEX.z));
	ALPHA = clamp(tex.a * COLOR.a * density * far_k, 0.0, 1.0) * soft * near;
}
