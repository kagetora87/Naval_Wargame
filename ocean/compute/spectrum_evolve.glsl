#[compute]
#version 450
// Advances the spectrum to time t and packs the 8 real fields we need into 4 complex FFT inputs:
//   0: Dx + i Dz          (horizontal displacement)
//   1: Dy + i dDy/dx      (height, height slope x)
//   2: dDy/dz + i dDx/dx  (height slope z, jacobian term)
//   3: dDz/dz + i dDx/dz  (jacobian terms)

layout(local_size_x = 16, local_size_y = 16, local_size_z = 1) in;

layout(rgba32f, set = 0, binding = 0) uniform readonly image2DArray h0_img;
layout(std430, set = 0, binding = 1) buffer FFTData { vec2 data[]; };

layout(push_constant, std430) uniform Params {
	vec4 tile_sizes;
	float time;
	int size;
	float depth;
	float pad;
} p;

const float PI = 3.14159265358979;
const float G = 9.81;

vec2 cmul(vec2 a, vec2 b) { return vec2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x); }
vec2 mul_i(vec2 a) { return vec2(-a.y, a.x); }

void main() {
	ivec3 id = ivec3(gl_GlobalInvocationID);
	int N = p.size;
	if (id.x >= N || id.y >= N) return;
	int c = id.z;
	float L = p.tile_sizes[c];
	vec2 k = vec2(id.xy - ivec2(N / 2)) * (2.0 * PI / L);
	float kl = max(length(k), 1e-6);
	float w = sqrt(G * kl * tanh(min(kl * p.depth, 20.0)));

	vec4 h0 = imageLoad(h0_img, ivec3(id.xy, c));
	float ph = w * p.time;
	vec2 e = vec2(cos(ph), sin(ph));
	vec2 h = cmul(h0.xy, e) + cmul(h0.zw, vec2(e.x, -e.y));

	vec2 ih = mul_i(h);
	vec2 dx = ih * (k.x / kl);
	vec2 dz = ih * (k.y / kl);
	vec2 dydx = ih * k.x;
	vec2 dydz = ih * k.y;
	vec2 dxdx = -h * (k.x * k.x / kl);
	vec2 dzdz = -h * (k.y * k.y / kl);
	vec2 dxdz = -h * (k.x * k.y / kl);

	int NN = N * N;
	int base = (c * 4) * NN + id.y * N + id.x;
	data[base]          = dx + mul_i(dz);
	data[base + NN]     = h + mul_i(dydx);
	data[base + 2 * NN] = dydz + mul_i(dxdx);
	data[base + 3 * NN] = dzdz + mul_i(dxdz);
}
