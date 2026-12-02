#[compute]
#version 450
// In-place inverse FFT of one row (or column) per workgroup, radix-2 in shared memory.
// Dispatch: (1, N, layers). N must equal the local size (256).

layout(local_size_x = 256, local_size_y = 1, local_size_z = 1) in;

layout(std430, set = 0, binding = 0) buffer FFTData { vec2 data[]; };

layout(push_constant, std430) uniform Params {
	int vertical;
	int size;
	int log2n;
	int pad;
} p;

const float PI = 3.14159265358979;
shared vec2 buf[2][256];

void main() {
	uint N = uint(p.size);
	uint i = gl_LocalInvocationID.x;
	uint line = gl_WorkGroupID.y;
	uint layer = gl_WorkGroupID.z;
	uint base = layer * N * N;
	uint idx = p.vertical == 0 ? base + line * N + i : base + i * N + line;

	uint rev = bitfieldReverse(i) >> (32u - uint(p.log2n));
	buf[0][rev] = data[idx];
	barrier();

	uint src = 0u;
	for (int s = 0; s < p.log2n; s++) {
		uint m = 1u << uint(s);
		uint k = i & (2u * m - 1u);
		uint b0 = i - k;
		uint j = k & (m - 1u);
		vec2 a = buf[src][b0 + j];
		vec2 b = buf[src][b0 + j + m];
		float ang = PI * float(j) / float(m);
		vec2 w = vec2(cos(ang), sin(ang));
		vec2 wb = vec2(w.x * b.x - w.y * b.y, w.x * b.y + w.y * b.x);
		buf[1u - src][i] = (k < m) ? a + wb : a - wb;
		src = 1u - src;
		barrier();
	}
	data[idx] = buf[src][i];
}
