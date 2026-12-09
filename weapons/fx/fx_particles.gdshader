shader_type particles;
// One process shader for every missile/explosion particle (smoke, fire, sparks, embers, spray).
// World-space particles. Velocity relaxes toward the wind plus a buoyant rise with time constant `tau`,
// plus gravity, plus a gentle swirl; size grows from size_start to size_end; alpha fades in and out.
// CUSTOM: x = rotation (rad), y = age (s), z = atlas frame / variant, w = life (s).
// Trails: the CPU sets emitter_delta (this frame's emitter movement) so spawn points spread along the
// whole segment, and emitter_velocity (inherited by `inherit`).
render_mode disable_velocity;

uniform vec3 emit_box = vec3(0.2);            // half extents in emitter space (sphere if emit_sphere)
uniform bool emit_sphere = true;
uniform vec3 direction = vec3(0.0, 1.0, 0.0); // emitter space
uniform float spread = 30.0;                   // degrees
uniform float speed_min = 1.0;
uniform float speed_max = 2.0;
uniform float inherit = 0.0;
uniform vec3 emitter_velocity = vec3(0.0);
uniform vec3 emitter_delta = vec3(0.0);
uniform float life_min = 2.0;
uniform float life_max = 3.0;
uniform float tau = 1.5;                       // drag time constant (s); large = ballistic
uniform vec3 gravity = vec3(0.0);
uniform vec3 wind = vec3(0.0);                 // air velocity the smoke relaxes toward
uniform float rise_start = 0.0;                // buoyant rise speed at birth (m/s)
uniform float rise_end = 0.0;                  // ... and at end of life
uniform float swirl = 0.0;                     // turbulent wander speed (m/s)
uniform float turb = 0.0;                      // shared large-eddy velocity (m/s): bends and bulges a column as a whole
uniform float turb_scale = 12.0;               // eddy size (m)
uniform float entrain = 0.0;                   // sideways spread (m/s) growing with age: a plume widens as it climbs
uniform float size_start = 1.0;
uniform float size_end = 4.0;
uniform float size_rand = 0.3;                 // +-fraction
uniform float growth_pow = 2.0;                // >1 grows fast early, then slows
uniform float fade_in = 0.1;                   // s
uniform float fade_out = 0.4;                  // fraction of life
uniform float opacity = 1.0;
uniform vec3 color_start : source_color = vec3(0.7);
uniform vec3 color_end : source_color = vec3(0.7);
uniform float frames = 16.0;                   // atlas frames to pick from (random)
uniform float spin = 0.3;                      // rad/s max
uniform bool align_velocity = false;           // sparks: Y axis along velocity, stretched
uniform float stretch = 0.03;                  // s of motion per unit of length
uniform float floor_y = -1000.0;               // kill below (water surface for debris spray)
uniform float radial = 0.0;                    // extra horizontal speed outward from the emitter centre (base surge rings)

float hash(uint n) {
	n = (n << 13u) ^ n;
	n = n * (n * n * 15731u + 789221u) + 1376312589u;
	return float(n & 0x7fffffffu) / float(0x7fffffff);
}

void start() {
	uint s = RANDOM_SEED + uint(INDEX) * 7919u;
	float r1 = hash(s), r2 = hash(s + 1u), r3 = hash(s + 2u), r4 = hash(s + 3u), r5 = hash(s + 4u), r6 = hash(s + 5u), r7 = hash(s + 6u);
	vec3 p;
	if (emit_sphere) {
		vec3 d = normalize(vec3(r1, r2, r3) * 2.0 - 1.0 + 1e-4);
		p = d * pow(r4, 0.333) * emit_box.x;
	} else {
		p = (vec3(r1, r2, r3) * 2.0 - 1.0) * emit_box;
	}
	vec3 pos = (EMISSION_TRANSFORM * vec4(p, 1.0)).xyz - emitter_delta * r5;
	// direction within a cone of `spread` degrees around `direction`
	vec3 dir = normalize(mat3(EMISSION_TRANSFORM) * direction);
	vec3 t = normalize(abs(dir.y) < 0.95 ? cross(dir, vec3(0, 1, 0)) : cross(dir, vec3(1, 0, 0)));
	vec3 b = cross(dir, t);
	float ang = radians(spread) * sqrt(r6);
	float phi = r7 * 6.2831853;
	vec3 vd = normalize(dir * cos(ang) + (t * cos(phi) + b * sin(phi)) * sin(ang));
	float spd = mix(speed_min, speed_max, hash(s + 7u));
	VELOCITY = vd * spd + emitter_velocity * inherit;
	if (radial != 0.0) {
		vec3 h = mat3(EMISSION_TRANSFORM) * vec3(p.x, 0.0, p.z);
		h.y = 0.0;
		VELOCITY += (length(h) > 1e-3 ? normalize(h) : vec3(1.0, 0.0, 0.0)) * radial * mix(0.75, 1.0, hash(s + 17u));
	}
	CUSTOM.x = hash(s + 8u) * 6.2831853;
	CUSTOM.y = 0.0;
	CUSTOM.z = floor(hash(s + 9u) * frames);
	CUSTOM.w = mix(life_min, life_max, hash(s + 10u));
	float sz = size_start * (1.0 + (hash(s + 11u) * 2.0 - 1.0) * size_rand);
	TRANSFORM = mat4(vec4(sz, 0, 0, 0), vec4(0, sz, 0, 0), vec4(0, 0, sz, 0), vec4(pos, 1.0));
	COLOR = vec4(color_start, 0.0);
}

void process() {
	uint s = RANDOM_SEED + uint(INDEX) * 7919u;
	float age = CUSTOM.y + DELTA;
	CUSTOM.y = age;
	float life = max(CUSTOM.w, 0.01);
	float x = clamp(age / life, 0.0, 1.0);
	if (age > life) { ACTIVE = false; }
	vec3 pos = TRANSFORM[3].xyz;
	float rise = mix(rise_start, rise_end, x);
	vec3 target = wind + vec3(0.0, rise, 0.0);
	// swirl: slowly rotating wander unique per particle
	float ph = hash(s + 12u) * 6.2831853 + age * (0.4 + hash(s + 13u) * 0.5);
	target += swirl * vec3(sin(ph), 0.5 * sin(ph * 1.7 + 1.0), cos(ph * 0.8));
	// large eddies: a field in world space and time, so neighbouring puffs move together (meander, lobes)
	// instead of each wandering on its own around one straight centre line
	if (entrain > 0.0) {
		float ea = hash(s + 15u) * 6.2831853;
		target += entrain * sqrt(hash(s + 16u)) * smoothstep(0.0, 0.25, x) * vec3(cos(ea), 0.0, sin(ea));
	}
	if (turb > 0.0) {
		vec3 q = pos / turb_scale;
		float tt = TIME;
		vec3 e1 = vec3(sin(q.y * 1.3 + tt * 0.23 + 1.7 * sin(q.z * 0.9 + tt * 0.13)),
			0.6 * sin(q.x * 1.1 + q.z * 0.8 - tt * 0.17),
			sin(q.y * 1.1 - tt * 0.19 + 1.5 * sin(q.x * 0.7 - tt * 0.11)));
		vec3 q2 = q * 2.3 + 4.1;
		vec3 e2 = vec3(sin(q2.y * 1.2 + q2.z * 0.5 + tt * 0.41), 0.7 * sin(q2.x * 1.3 - tt * 0.37), sin(q2.y * 0.9 - q2.x * 0.6 - tt * 0.43));
		target += turb * (e1 + 0.5 * e2);
	}
	VELOCITY += (target - VELOCITY) * (1.0 - exp(-DELTA / max(tau, 0.001)));
	VELOCITY += gravity * DELTA;
	pos += VELOCITY * DELTA;
	if (pos.y < floor_y) { ACTIVE = false; }
	CUSTOM.x += (hash(s + 14u) * 2.0 - 1.0) * spin * DELTA;
	float base = size_start * (1.0 + (hash(s + 11u) * 2.0 - 1.0) * size_rand);
	float k = 1.0 - pow(1.0 - x, growth_pow);
	float sz = mix(base, size_end * (1.0 + (hash(s + 11u) * 2.0 - 1.0) * size_rand), k);
	if (align_velocity) {
		vec3 v = VELOCITY;
		float vl = length(v);
		vec3 y = vl > 0.01 ? v / vl : vec3(0, 1, 0);
		vec3 xa = normalize(abs(y.y) < 0.95 ? cross(y, vec3(0, 1, 0)) : cross(y, vec3(1, 0, 0)));
		vec3 za = cross(xa, y);
		TRANSFORM = mat4(vec4(xa * sz, 0), vec4(y * (sz + vl * stretch), 0), vec4(za * sz, 0), vec4(pos, 1.0));
	} else {
		TRANSFORM = mat4(vec4(sz, 0, 0, 0), vec4(0, sz, 0, 0), vec4(0, 0, sz, 0), vec4(pos, 1.0));
	}
	float a = clamp(age / max(fade_in, 0.001), 0.0, 1.0) * clamp((1.0 - x) / max(fade_out, 0.001), 0.0, 1.0);
	COLOR = vec4(mix(color_start, color_end, x), a * opacity);
}
