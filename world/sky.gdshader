shader_type sky;
// Bright stylised-realistic day sky with soft cumulus, sun disc and horizon haze.
// No TIME use so the radiance map is only rebuilt when the sun moves.

uniform vec3 zenith_color : source_color = vec3(0.20, 0.42, 0.78);
uniform vec3 horizon_color : source_color = vec3(0.66, 0.79, 0.90);
uniform vec3 ground_color : source_color = vec3(0.34, 0.43, 0.52);
uniform sampler2D cloud_noise : filter_linear_mipmap, repeat_enable;
uniform float cloud_cover = 0.5;

void sky() {
	vec3 d = EYEDIR;
	float y = d.y;
	vec3 col = mix(horizon_color, zenith_color, pow(clamp(y, 0.0, 1.0), 0.45));
	if (y < 0.0) {
		col = mix(horizon_color * 0.95, ground_color, clamp(-y * 3.0, 0.0, 1.0));
	}
	float sd = dot(d, LIGHT0_DIRECTION);
	vec3 sun = LIGHT0_COLOR * LIGHT0_ENERGY;
	col += sun * (smoothstep(0.99955, 0.99975, sd) * 25.0 + pow(max(sd, 0.0), 300.0) * 1.2 + pow(max(sd, 0.0), 8.0) * 0.12);

	if (y > 0.0) {
		vec2 uv = d.xz / (y + 0.12);
		float n = texture(cloud_noise, uv * 0.11).r * 0.65 + texture(cloud_noise, uv * 0.37 + 0.3).r * 0.35;
		float dens = smoothstep(1.0 - cloud_cover, 1.0 - cloud_cover + 0.28, n);
		dens *= smoothstep(0.0, 0.12, y) * (1.0 - smoothstep(0.55, 0.95, y) * 0.6);
		float lit = 0.82 + 0.25 * pow(max(sd, 0.0), 4.0);
		vec3 cloud = mix(vec3(0.70, 0.74, 0.80), vec3(1.0), smoothstep(0.3, 0.9, n)) * lit;
		col = mix(col, cloud * max(sun.r, 1.0), dens * 0.9);
	}
	COLOR = col;
}
