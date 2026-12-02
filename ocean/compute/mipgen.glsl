#[compute]
#version 450
// 2x2 box downsample of one mip level of an rgba16f texture array into the next.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(rgba16f, set = 0, binding = 0) uniform readonly image2DArray src_img;
layout(rgba16f, set = 0, binding = 1) uniform writeonly image2DArray dst_img;

layout(push_constant, std430) uniform Params {
	int dst_size;
	int pad0;
	int pad1;
	int pad2;
} p;

void main() {
	ivec3 id = ivec3(gl_GlobalInvocationID);
	if (id.x >= p.dst_size || id.y >= p.dst_size) return;
	ivec2 s = id.xy * 2;
	vec4 v = imageLoad(src_img, ivec3(s, id.z))
		+ imageLoad(src_img, ivec3(s + ivec2(1, 0), id.z))
		+ imageLoad(src_img, ivec3(s + ivec2(0, 1), id.z))
		+ imageLoad(src_img, ivec3(s + ivec2(1, 1), id.z));
	imageStore(dst_img, ivec3(id.xy, id.z), v * 0.25);
}
