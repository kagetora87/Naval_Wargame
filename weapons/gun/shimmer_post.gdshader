// Heat shimmer over the finished picture (ShimmerPost): where the strength map is lit, the image behind is read
// a few pixels to the side, the offset boiling with two layers of noise. No colour of its own.
shader_type canvas_item;
render_mode unshaded, blend_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D map_tex : filter_linear, repeat_disable;
uniform sampler2D noise_tex : filter_linear, repeat_enable;
uniform float offset_px = 3.0;     // refraction offset at full strength, in pixels
uniform float boil = 2.5;          // how fast the pattern churns
uniform float debug_show = 0.0;    // 1: show the strength map instead (test runs)

void fragment() {
	// the map comes out of a 3D viewport sRGB-encoded; undo that so the strength falls off as it was written
	float s = pow(texture(map_tex, SCREEN_UV).r, 2.2);
	if (s < 0.003) discard;
	vec2 px = FRAGCOORD.xy;
	vec2 n = texture(noise_tex, px / 90.0 + vec2(-TIME * boil * 0.11, TIME * 0.07)).rg
	       + texture(noise_tex, px / 37.0 + vec2(TIME * boil * 0.17, -TIME * 0.05)).gr * 0.6;
	n = (n / 1.6 - 0.5) * 2.0;
	vec2 uv = SCREEN_UV + n * 4.0 * offset_px * s * SCREEN_PIXEL_SIZE;
	vec3 c = textureLod(screen_tex, clamp(uv, vec2(0.001), vec2(0.999)), 0.0).rgb;
	COLOR = vec4(mix(c, vec3(s, 0.0, 1.0 - s), debug_show), 1.0);
}
