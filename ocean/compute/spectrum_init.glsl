#[compute]
#version 450
// Builds the initial wave spectrum h0(k) for one cascade (Tessendorf 2001, JONSWAP + cos^2s spreading).
// Output texel: xy = h0(k), zw = conj(h0(-k)).

layout(local_size_x = 16, local_size_y = 16, local_size_z = 1) in;

layout(rgba32f, set = 0, binding = 0) uniform writeonly image2DArray h0_img;

layout(push_constant, std430) uniform Params {
	vec2 wind_dir;      // normalized
	float wind_speed;   // m/s at 10 m
	float fetch_km;     // fetch length in km
	float tile_size;    // cascade tile size in metres
	float k_min;        // band limits so cascades do not double count energy
	float k_max;
	float swell;        // 0..1, narrows the directional spread
	float spread_norm;  // normalisation of the spreading function (computed on CPU)
	float spread_pow;   // 2s exponent of cos(theta/2)
	float amplitude;    // art-direction multiplier
	float small_cut;    // metres, suppresses capillary waves
	int cascade;
	int size;
	int seed;
	float depth;        // water depth for dispersion (large = deep water)
} p;

const float PI = 3.14159265358979;
const float G = 9.81;

uint hash_u(uint x) {
	x ^= x >> 16; x *= 0x7feb352du;
	x ^= x >> 15; x *= 0x846ca68bu;
	x ^= x >> 16;
	return x;
}

float rnd(uvec3 v) {
	return float(hash_u(v.x ^ hash_u(v.y ^ hash_u(v.z)))) / 4294967296.0;
}

vec2 gauss(ivec2 id) {
	uvec3 base = uvec3(uint(id.x + 4096), uint(id.y + 4096), uint(p.seed * 31 + p.cascade * 7919));
	float u1 = max(rnd(base), 1e-7);
	float u2 = rnd(base + uvec3(0u, 0u, 104729u));
	float r = sqrt(-2.0 * log(u1));
	return vec2(r * cos(2.0 * PI * u2), r * sin(2.0 * PI * u2));
}

float omega_of(float k) {
	return sqrt(G * k * tanh(min(k * p.depth, 20.0)));
}

float domega_dk(float k) {
	float th = tanh(min(k * p.depth, 20.0));
	float w = sqrt(G * k * th);
	float ch = cosh(min(k * p.depth, 20.0));
	return G * (th + k * p.depth / (ch * ch)) / (2.0 * w);
}

float jonswap(float w) {
	float U = max(p.wind_speed, 0.5);
	float F = p.fetch_km * 1000.0;
	float alpha = 0.076 * pow(U * U / (F * G), 0.22);
	float wp = 22.0 * pow(G * G / (U * F), 1.0 / 3.0);
	float gamma = 3.3;
	float sigma = w <= wp ? 0.07 : 0.09;
	float r = exp(-(w - wp) * (w - wp) / (2.0 * sigma * sigma * wp * wp));
	return alpha * G * G / pow(w, 5.0) * exp(-1.25 * pow(wp / w, 4.0)) * pow(gamma, r);
}

vec2 h0_at(ivec2 idx) {
	vec2 n = vec2(idx - ivec2(p.size / 2));
	vec2 k = n * (2.0 * PI / p.tile_size);
	float kl = length(k);
	if (kl < 1e-6 || kl < p.k_min || kl >= p.k_max) {
		return vec2(0.0);
	}
	float w = omega_of(kl);
	float theta = atan(k.y, k.x) - atan(p.wind_dir.y, p.wind_dir.x);
	float spread = p.spread_norm * pow(abs(cos(theta * 0.5)), p.spread_pow);
	float dk = 2.0 * PI / p.tile_size;
	float S = jonswap(w) * spread * domega_dk(kl) / kl;
	S *= exp(-kl * kl * p.small_cut * p.small_cut);
	float amp = sqrt(2.0 * S * dk * dk) * p.amplitude;
	return gauss(idx) * amp * 0.70710678;
}

void main() {
	ivec2 id = ivec2(gl_GlobalInvocationID.xy);
	if (id.x >= p.size || id.y >= p.size) return;
	vec2 h = h0_at(id);
	ivec2 mid = (ivec2(p.size) - id) % p.size;
	vec2 hm = h0_at(mid);
	imageStore(h0_img, ivec3(id, p.cascade), vec4(h, hm.x, -hm.y));
}
