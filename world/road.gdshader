shader_type spatial;
render_mode world_vertex_coords, depth_draw_opaque, cull_disabled;
// Road ribbons (Roads.cs). Asphalt: 7 m carriageway, 1 m gravel shoulders, faded white dashed
// centre line and solid edge lines. Track: dirt with two wheel ruts and a grassy centre strip.
// Each vertex is pulled toward the camera along its view ray (no change on screen) so coarse
// terrain LODs never swallow the road; beyond ~4 km the ribbon fades into the terrain's road mask.

uniform sampler2DArray layer_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray layer_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray layer_packed : filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool is_track = false;

varying vec3 v_world;

void vertex() {
	vec3 to_cam = CAMERA_POSITION_WORLD - VERTEX;
	float d = length(to_cam);
	VERTEX += to_cam / d * min(0.3 + d * 0.004, d * 0.5);
	v_world = VERTEX;
}

void fragment() {
	float across = UV.x;               // 0..1
	float along = UV.y * 10.0;         // metres
	float dist = length(v_world - CAMERA_POSITION_WORLD);
	vec3 col;
	vec3 n;
	vec3 pk;
	float edge;
	if (!is_track) {
		float wm = across * 9.0;        // metres from left edge
		vec2 uv = vec2(wm, along) / 3.0;
		vec3 asph = texture(layer_albedo, vec3(uv, 7.0)).rgb * vec3(0.95, 0.95, 1.0);
		vec3 grav = texture(layer_albedo, vec3(uv * 1.3, 1.0)).rgb;
		n = texture(layer_normal, vec3(uv, 7.0)).rgb;
		pk = texture(layer_packed, vec3(uv, 7.0)).rgb;
		float shoulder = 1.0 - smoothstep(0.85, 1.15, wm) + smoothstep(7.85, 8.15, wm);
		col = mix(asph, grav, clamp(shoulder, 0.0, 1.0));
		// Markings: dashed centre (3 m on, 9 m off), solid edge lines, worn.
		float wear = texture(layer_packed, vec3(uv * 0.7 + 0.3, 7.0)).b;
		float centre = (1.0 - smoothstep(0.05, 0.08, abs(wm - 4.5))) * step(fract(along / 12.0), 0.25);
		float edges = (1.0 - smoothstep(0.05, 0.08, abs(wm - 1.25))) + (1.0 - smoothstep(0.05, 0.08, abs(wm - 7.75)));
		float mark = clamp(centre + edges, 0.0, 1.0) * smoothstep(0.25, 0.55, wear) * (1.0 - smoothstep(150.0, 700.0, dist));
		col = mix(col, vec3(0.78, 0.78, 0.74), mark * 0.85);
		edge = smoothstep(0.0, 0.05, across) * smoothstep(1.0, 0.95, across);
	} else {
		float wm = across * 4.0;
		vec2 uv = vec2(wm, along) / 3.0;
		col = texture(layer_albedo, vec3(uv, 4.0)).rgb * vec3(0.5, 0.54, 0.56); // dirt_floor graded to grey-brown
		n = texture(layer_normal, vec3(uv, 4.0)).rgb;
		pk = texture(layer_packed, vec3(uv, 4.0)).rgb;
		vec3 grass = texture(layer_albedo, vec3(uv, 2.0)).rgb * vec3(0.34, 0.73, 0.33);
		float strip = 1.0 - smoothstep(0.25, 0.5, abs(wm - 2.0));
		col = mix(col, grass, strip * 0.6);
		float rut = (1.0 - smoothstep(0.15, 0.35, abs(abs(wm - 2.0) - 0.85)));
		col *= 1.0 - rut * 0.15;
		float ragged = texture(layer_packed, vec3(uv * 0.5, 4.0)).b;
		edge = smoothstep(0.0, 0.2 + ragged * 0.1, across) * smoothstep(1.0, 0.8 - ragged * 0.1, across);
	}
	ALBEDO = col;
	ROUGHNESS = pk.r;
	AO = pk.g;
	NORMAL_MAP = n;
	ALPHA = edge * (1.0 - smoothstep(2500.0, 4500.0, dist));
}
