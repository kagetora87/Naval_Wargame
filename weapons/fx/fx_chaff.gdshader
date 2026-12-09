shader_type spatial;
// Chaff fibre glints: each particle is a clump of aluminised glass fibres tumbling in the air. A thin cylinder
// throws a specular flash only while its axis is square to the half-vector between the sun and the eye, so as
// the fibres tumble each one blinks for a fraction of a second and then goes dark: the twinkle of a real cloud.
// Additive, drawn as a needle sprite (assets/effects/chaff_glint.png, 2x2) laid along the fibre's screen
// direction. fog_disabled for the same reason as fx_spark (pale squares round far additive cards).
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled, fog_disabled;

// no mipmaps: a glint is often 2 px on screen, and the averaged mips of a thin needle are near black
uniform sampler2D glint_tex : source_color, filter_linear, repeat_disable;
uniform vec3 sun_dir = vec3(0.4, 0.6, 0.3);     // world direction toward the sun
uniform vec3 sun_color : source_color = vec3(1.0, 0.97, 0.9);
uniform float intensity = 28.0;
uniform float sharpness = 0.11;                  // width of the glint (cosine); smaller = shorter blinks
uniform float tumble_min = 1.5;                  // rad/s
uniform float tumble_max = 5.0;
uniform float ambient = 0.03;                    // dull sheen when no fibre is glinting (overcast floor)
uniform float min_angle = 0.0024;                // smallest angular size (rad): ~1.5 px wide at 1080p
uniform float far_boost = 1.0;                   // brighter and larger far away, full at far_end
uniform float far_start = 300.0;
uniform float far_end = 1500.0;
// past keep_dist every glint is already drawn at min_angle size, so their overlap grows with distance squared and
// a far cloud adds up to one solid white star; thin them out by (keep_dist / dist)^2 to hold the on-screen density
uniform float keep_dist = 650.0;
uniform float keep_min = 0.02;

varying float v_glint;
varying flat float v_frame;

float h1(float n) { return fract(sin(n * 12.9898 + 4.1414) * 43758.5453); }

void vertex() {
	vec3 pos = MODEL_MATRIX[3].xyz;
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	vec3 to_cam = normalize(cam - pos);
	float dist = length(cam - pos);
	float seed = float(INSTANCE_ID) * 0.6180339 + INSTANCE_CUSTOM.x;
	float age = INSTANCE_CUSTOM.y;
	// tumbling fibre axis
	float w1 = mix(tumble_min, tumble_max, h1(seed + 1.0)) * (h1(seed + 2.0) < 0.5 ? -1.0 : 1.0);
	float w2 = mix(tumble_min, tumble_max, h1(seed + 3.0)) * 0.6;
	float th = h1(seed + 4.0) * 6.2831853 + w2 * age;
	float ph = h1(seed + 5.0) * 6.2831853 + w1 * age;
	vec3 axis = vec3(sin(th) * cos(ph), cos(th), sin(th) * sin(ph));
	vec3 hv = normalize(normalize(sun_dir) + to_cam);
	float c = dot(axis, hv) / sharpness;
	float far_k = mix(1.0, far_boost, smoothstep(far_start, far_end, dist));
	v_glint = (exp(-c * c) + ambient) * far_k;
	v_frame = floor(h1(seed + 6.0) * 4.0);
	// needle along the fibre's direction on screen
	float sx = max(length(MODEL_MATRIX[0].xyz), dist * min_angle * far_k);
	float keep = clamp(keep_dist * keep_dist / max(dist * dist, 1.0), keep_min, 1.0);
	if (h1(seed + 7.0) > keep) sx = 0.0;
	vec3 y = axis - to_cam * dot(axis, to_cam);
	y = length(y) > 1e-3 ? normalize(y) : normalize(INV_VIEW_MATRIX[1].xyz);
	vec3 x = normalize(cross(y, to_cam));
	mat4 world = mat4(vec4(x * sx, 0.0), vec4(y * sx * 2.5, 0.0), vec4(to_cam, 0.0), vec4(pos, 1.0));
	MODELVIEW_MATRIX = VIEW_MATRIX * world;
}

void fragment() {
	vec2 cell = vec2(mod(v_frame, 2.0), floor(v_frame / 2.0));
	float i = texture(glint_tex, (UV + cell) * 0.5).r;
	ALBEDO = sun_color * i * intensity * v_glint * COLOR.a;
	ALPHA = 1.0;
}
