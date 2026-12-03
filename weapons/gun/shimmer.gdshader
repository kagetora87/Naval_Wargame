// Heat-shimmer trail behind a gun round: refracts what is behind it, no colour of its own.
// Built by ShimmerTrail as a camera-facing strip. UV.x runs across the strip (0..1), UV.y is the point's age as a
// share of its life (0 = head, 1 = gone). UV2.x is metres along the flight path, so the wobble pattern stays fixed
// in the air while it boils. COLOR.a fades the whole trail with camera distance.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform float offset_px = 3.0;     // refraction offset at the head, in pixels
uniform float boil = 2.5;          // how fast the pattern churns

void fragment() {
	float across = UV.x * 2.0 - 1.0;
	float edge = 1.0 - smoothstep(0.35, 1.0, abs(across));
	float life = 1.0 - UV.y;
	float strength = edge * life * life * COLOR.a;
	// two layers of noise along the path, churning in opposite directions; the gradient bends the light
	vec2 q = vec2(UV2.x * 0.18, UV.x * 0.6);
	vec2 n = texture(noise_tex, q + vec2(-TIME * boil * 0.11, TIME * 0.07)).rg
	       + texture(noise_tex, q * 2.3 + vec2(TIME * boil * 0.17, -TIME * 0.05)).gr * 0.6;
	n = (n / 1.6 - 0.5) * 2.0;
	// a slight lens across the strip plus the turbulence
	vec2 off = n * 4.0 + vec2(0.0, -across) * 0.6;
	vec2 uv = SCREEN_UV + off * offset_px * strength / VIEWPORT_SIZE;
	ALBEDO = textureLod(screen_tex, clamp(uv, vec2(0.001), vec2(0.999)), 0.0).rgb;
	ALPHA = clamp(strength * 1.5, 0.0, 1.0);
}
