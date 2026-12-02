#[compute]
#version 450
// Unpacks the FFT results into displacement / derivative texture arrays and accumulates crest foam
// from the Jacobian of the horizontal displacement (folding = breaking crest).

layout(local_size_x = 16, local_size_y = 16, local_size_z = 1) in;

layout(std430, set = 0, binding = 0) readonly buffer FFTData { vec2 data[]; };
layout(rgba16f, set = 0, binding = 1) uniform image2DArray disp_img;           // dx, dy, dz, foam
layout(rgba16f, set = 0, binding = 2) uniform writeonly image2DArray deriv_img; // dh/dx, dh/dz, dDx/dx, dDz/dz

layout(push_constant, std430) uniform Params {
	vec4 choppiness;    // per cascade
	float foam_bias;    // jacobian threshold below which foam is generated
	float foam_gain;
	float foam_decay;   // per second
	float dt;
	int size;
	float pad0;
	float pad1;
	float pad2;
} p;

void main() {
	ivec3 id = ivec3(gl_GlobalInvocationID);
	int N = p.size;
	if (id.x >= N || id.y >= N) return;
	int c = id.z;
	int NN = N * N;
	int base = (c * 4) * NN + id.y * N + id.x;
	float sgn = ((id.x + id.y) & 1) == 0 ? 1.0 : -1.0;
	vec2 A = data[base] * sgn;
	vec2 B = data[base + NN] * sgn;
	vec2 C = data[base + 2 * NN] * sgn;
	vec2 D = data[base + 3 * NN] * sgn;
	float lambda = p.choppiness[c];

	vec3 disp = vec3(A.x * lambda, B.x, A.y * lambda);
	float dhdx = B.y;
	float dhdz = C.x;
	float dxdx = C.y * lambda;
	float dzdz = D.x * lambda;
	float dxdz = D.y * lambda;
	float jac = (1.0 + dxdx) * (1.0 + dzdz) - dxdz * dxdz;

	float prev = imageLoad(disp_img, ivec3(id.xy, c)).w;
	float fresh = clamp((p.foam_bias - jac) * p.foam_gain, 0.0, 1.0);
	float foam = max(prev - p.foam_decay * p.dt, fresh);
	foam = max(foam, 0.0);

	imageStore(disp_img, ivec3(id.xy, c), vec4(disp, foam));
	imageStore(deriv_img, ivec3(id.xy, c), vec4(dhdx, dhdz, dxdx, dzdz));
}
