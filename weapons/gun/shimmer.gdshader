// Heat-shimmer trail behind a gun round, drawn into ShimmerPost's strength map (never into the main picture):
// white = full refraction, black = none. Built by ShimmerTrail as a camera-facing strip. UV.x runs across the
// strip (0..1), UV.y is the point's age as a share of its life (0 = head, 1 = gone). COLOR.a fades the whole
// trail with camera distance.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled, fog_disabled;

void fragment() {
	float across = UV.x * 2.0 - 1.0;
	float edge = 1.0 - smoothstep(0.35, 1.0, abs(across));
	float life = 1.0 - UV.y;
	ALBEDO = vec3(clamp(edge * life * life * COLOR.a, 0.0, 1.0));
}
