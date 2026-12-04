// Heat shimmer over the finished picture (ShimmerPost draws each trail as a 2D strip): the image behind is read a
// few pixels to the side, the offset boiling with two layers of noise. No colour of its own.
// UV.x runs across the strip (0..1), UV.y is the point's age as a share of its life (0 = head, 1 = gone),
// COLOR.a fades the whole trail with camera distance.
shader_type canvas_item;
render_mode unshaded, blend_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D noise_tex : filter_linear, repeat_enable;
uniform float offset_px = 3.0;     // refraction offset at full strength, in pixels
uniform float boil = 2.5;          // how fast the pattern churns
uniform float debug_show = 0.0;    // 1: paint the strength instead (test runs)

varying float fade;

void vertex() {
	fade = COLOR.a;
}

void fragment() {
	float across = UV.x * 2.0 - 1.0;
	float edge = 1.0 - smoothstep(0.35, 1.0, abs(across));
	float life = 1.0 - UV.y;
	float s = clamp(edge * life * life * fade, 0.0, 1.0);
	vec2 px = FRAGCOORD.xy;
	vec2 n = texture(noise_tex, px / 230.0 + vec2(-TIME * boil * 0.11, TIME * 0.07)).rg
	       + texture(noise_tex, px / 95.0 + vec2(TIME * boil * 0.17, -TIME * 0.05)).gr * 0.6;
	n = (n / 1.6 - 0.5) * 2.0;
	vec2 uv = SCREEN_UV + n * 4.0 * offset_px * s * SCREEN_PIXEL_SIZE;
	vec3 c = textureLod(screen_tex, clamp(uv, vec2(0.001), vec2(0.999)), 0.0).rgb;
	COLOR = vec4(mix(c, vec3(s, 0.0, 1.0 - s), debug_show), 1.0);
}
