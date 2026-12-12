"""
AAA Modular Ship Parts & Type 517A/517B VHF Radar Builder
=========================================================
Builds 4 modular AAA assets in D:\\Naval Wargame:
  1. Quick-Acting Watertight Door (WTD)    -> assets/props/watertight_door/watertight_door.gltf
  2. Naval Porthole (Scuttle)              -> assets/props/porthole/porthole.gltf
  3. Type 517A VHF Radar (4-Yagi 2x2)      -> assets/radars/type517a/type517a.gltf
  4. Type 517B VHF Radar (8-Yagi 4x2)      -> assets/radars/type517b/type517b.gltf

Features:
  - DDG-51 Nano Banana 3 calibrated neutral naval haze-grey PBR textures
  - Periodic seamless noise for gunmetal / weathered steel
  - Cycles GPU 3D UV2 AO baking (1024x1024, 32 spp) wired to glTF Material Output.Occlusion
  - Clean LOD0 + Far LOD hierarchy (PROP / RADAR_Base / RADAR_Spin)
  - 4-view orthographic + 3/4 EEVEE verification renders
"""

import bpy
import bmesh
import math
import os
import sys
import numpy as np
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
ASSETS_PROPS = os.path.join(REPO_ROOT, "assets", "props")
ASSETS_RADARS = os.path.join(REPO_ROOT, "assets", "radars")
DDG51_TEX_DIR = os.path.join(REPO_ROOT, "assets", "ships", "ddg51", "textures")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(RENDER_DIR, exist_ok=True)


# ==============================================================================
#  PROCEDURAL PBR & NANO BANANA 3 DDG-51 PAINT TEXTURES
# ==============================================================================

def save_rgba_png(arr_rgba, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w, _ = arr_rgba.shape
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=True)
    img.pixels.foreach_set(arr_rgba[::-1].reshape(-1).astype(np.float32))
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def value_noise_2d(h, w, scale, seed):
    """True periodic tileable 2D value noise (zero UV wrap seams)."""
    rng = np.random.default_rng(seed)
    gh = max(2, int(round(h / scale)))
    gw = max(2, int(round(w / scale)))
    grid = rng.random((gh + 1, gw + 1)).astype(np.float32)
    grid[-1, :] = grid[0, :]
    grid[:, -1] = grid[:, 0]
    y = np.linspace(0, gh, h, endpoint=False)
    x = np.linspace(0, gw, w, endpoint=False)
    yi = np.floor(y).astype(np.int32)
    xi = np.floor(x).astype(np.int32)
    yf = (y - yi)[:, None]
    xf = (x - xi)[None, :]
    u = yf * yf * (3.0 - 2.0 * yf)
    v = xf * xf * (3.0 - 2.0 * xf)
    n00 = grid[yi[:, None], xi[None, :]]
    n10 = grid[yi[:, None] + 1, xi[None, :]]
    n01 = grid[yi[:, None], xi[None, :] + 1]
    n11 = grid[yi[:, None] + 1, xi[None, :] + 1]
    return (n00 * (1 - u) + n10 * u) * (1 - v) + (n01 * (1 - u) + n11 * u) * v


def fbm_2d(h, w, scales, weights, seed_base):
    acc = np.zeros((h, w), dtype=np.float32)
    for idx, (s, wt) in enumerate(zip(scales, weights)):
        acc += wt * value_noise_2d(h, w, s, seed_base + idx * 137)
    return acc / sum(weights)


def height_to_normal(height, strength=2.0):
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    out = np.ones((height.shape[0], height.shape[1], 4), dtype=np.float32)
    out[..., 0] = nx * inv * 0.5 + 0.5
    out[..., 1] = ny * inv * 0.5 + 0.5
    out[..., 2] = nz * inv * 0.5 + 0.5
    return out


def prepare_ddg51_nb3_haze_grey(tex_dir, prefix, target_rgb=(0.60, 0.63, 0.67), seed_base=500):
    """Calibrated DDG-51 Nano Banana 3 neutral naval haze-grey PBR texture set."""
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_paint_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_paint_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_paint_normal.png")

    src_alb = os.path.join(DDG51_TEX_DIR, "ddg51_paint_albedo.png")
    src_orm = os.path.join(DDG51_TEX_DIR, "ddg51_paint_orm.png")
    src_nrm = os.path.join(DDG51_TEX_DIR, "ddg51_paint_normal.png")

    if os.path.exists(src_alb) and os.path.exists(src_orm) and os.path.exists(src_nrm):
        for src, dst, is_alb in ((src_alb, albedo_path, True), (src_orm, orm_path, False), (src_nrm, normal_path, False)):
            img = bpy.data.images.load(src, check_existing=False)
            w, h = img.size
            pix = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[::-1]
            bpy.data.images.remove(img)
            if is_alb:
                mean_rgb = pix[..., :3].mean(axis=(0, 1))
                delta = np.array(target_rgb, dtype=np.float32) - mean_rgb
                # Subtle controlled contrast so naval paint reads crisp & clean (not concrete/marble)
                centered = (pix[..., :3] - mean_rgb) * 0.58 + np.array(target_rgb, dtype=np.float32)
                pix[..., :3] = np.clip(centered, 0.04, 0.96)
            save_rgba_png(pix, dst)
        return albedo_path, orm_path, normal_path

    # Procedural fallback if DDG51 textures are absent
    sz = 512
    f = fbm_2d(sz, sz, [128, 48, 16, 6], [0.40, 0.30, 0.20, 0.10], seed_base)
    alb = np.ones((sz, sz, 4), dtype=np.float32)
    for c in range(3):
        alb[..., c] = np.clip(target_rgb[c] + (f - 0.5) * 0.08, 0.05, 0.95)
    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(0.56 + (f - 0.5) * 0.16, 0.38, 0.78)
    orm[..., 2] = 0.08
    nrm = height_to_normal(f, 1.4)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def generate_gunmetal_pbr(tex_dir, prefix, seed_base=600, base_rgb=(0.24, 0.25, 0.27), metallic=0.72, rough=0.40):
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_gunmetal_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_gunmetal_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_gunmetal_normal.png")
    sz = 512
    f = fbm_2d(sz, sz, [96, 32, 12, 5], [0.35, 0.30, 0.20, 0.15], seed_base)
    alb = np.ones((sz, sz, 4), dtype=np.float32)
    for c in range(3):
        alb[..., c] = np.clip(base_rgb[c] + (f - 0.5) * 0.06, 0.04, 0.90)
    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(rough + (f - 0.5) * 0.14, 0.20, 0.72)
    orm[..., 2] = metallic
    nrm = height_to_normal(f, 1.8)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def make_pbr_mat(name, albedo_path, orm_path, normal_path, normal_strength=0.45):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    uv1 = nt.nodes.new("ShaderNodeUVMap")
    uv1.uv_map = "UVMap"

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(albedo_path, check_existing=False)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(uv1.outputs["UV"], t_alb.inputs["Vector"])
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_orm = nt.nodes.new("ShaderNodeTexImage")
    t_orm.image = bpy.data.images.load(orm_path, check_existing=False)
    t_orm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], t_orm.inputs["Vector"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(normal_path, check_existing=False)
    t_nrm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], t_nrm.inputs["Vector"])
    nrm_node = nt.nodes.new("ShaderNodeNormalMap")
    nrm_node.uv_map = "UVMap"
    nrm_node.inputs["Strength"].default_value = normal_strength
    nt.links.new(t_nrm.outputs["Color"], nrm_node.inputs["Color"])
    nt.links.new(nrm_node.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def make_solid_mat(name, rgb, metallic=0.1, roughness=0.45):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (rgb[0], rgb[1], rgb[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


# ==============================================================================
#  SCENE & BMESH GEOMETRY HELPERS
# ==============================================================================

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def new_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    bpy.context.scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def apply_box_uv(bm, scale=0.45):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x, co.y
            elif ax >= ay:
                u, v = co.y, co.z
            else:
                u, v = co.x, co.z
            loop[uv_layer].uv = (u * scale, v * scale)


def finalize_bmesh_object(name, bm, mat, parent=None, smooth_angle_deg=35.0, uv_scale=0.50):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.uv_layers[0].name = "UVMap"
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if mat:
        obj.data.materials.append(mat)
    if parent:
        obj.parent = parent
    if smooth_angle_deg is not None:
        mod = obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
        mod.split_angle = math.radians(smooth_angle_deg)
        mod.use_edge_angle = True
        mod.use_edge_sharp = False
    return obj


def bm_add_box(bm, center, size, rot_euler=(0, 0, 0), bevel=0.0, bevel_segs=2):
    sx, sy, sz = size
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = res["verts"]
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=bevel_segs, affect='EDGES', clamp_overlap=True)
    return verts


def bm_add_cyl(bm, p0, p1, r0, r1=None, segs=24, cap=True, rot_z_offset=0.0):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-6:
        return []
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4() @ Matrix.Rotation(rot_z_offset, 4, 'Z')
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap, cap_tris=False, segments=segs,
        radius1=r0, radius2=r1, depth=length, matrix=mat
    )
    return res["verts"]


def bm_add_hollow_tube(bm, p0, p1, r_out, r_in, segs=32, back_cap=False):
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    rot = quat.to_matrix()
    ro0, ro1, ri0, ri1 = [], [], [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        dir_r = rot @ Vector((math.cos(a), math.sin(a), 0.0))
        ro0.append(bm.verts.new(v0 + dir_r * r_out))
        ro1.append(bm.verts.new(v1 + dir_r * r_out))
        ri0.append(bm.verts.new(v0 + dir_r * r_in))
        ri1.append(bm.verts.new(v1 + dir_r * r_in))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((ro0[i], ro0[j], ro1[j], ro1[i]))
        bm.faces.new((ri0[j], ri0[i], ri1[i], ri1[j]))
        bm.faces.new((ro1[i], ro1[j], ri1[j], ri1[i]))
        if not back_cap:
            bm.faces.new((ri0[i], ri0[j], ro0[j], ro0[i]))
    if back_cap:
        bm.faces.new(list(reversed(ro0)))
        bm.faces.new(ri0)


def bm_add_uv_sphere(bm, center, radius, segs=20, rings=12, scale=(1, 1, 1)):
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    return bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=radius, matrix=mat)["verts"]


def bm_add_pipe_curve(bm, points, radius, segs=10):
    pts = [Vector(p) for p in points]
    rings = []
    for idx, p in enumerate(pts):
        if idx == 0:
            t = (pts[1] - pts[0]).normalized()
        elif idx == len(pts) - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[idx] - pts[idx - 1]).normalized() + (pts[idx + 1] - pts[idx]).normalized()).normalized()
        up = Vector((0, 0, 1)) if abs(t.z) < 0.92 else Vector((1, 0, 0))
        b1 = t.cross(up).normalized()
        b2 = t.cross(b1).normalized()
        ring = []
        for j in range(segs):
            a = 2.0 * math.pi * j / segs
            ring.append(bm.verts.new(p + (b1 * math.cos(a) + b2 * math.sin(a)) * radius))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(segs):
            j2 = (j + 1) % segs
            bm.faces.new((rings[i][j], rings[i][j2], rings[i + 1][j2], rings[i + 1][j]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def eval_cubic_bezier(p0, p1, p2, p3, n=16):
    v0, v1, v2, v3 = Vector(p0), Vector(p1), Vector(p2), Vector(p3)
    return [((1 - t) ** 3) * v0 + 3 * ((1 - t) ** 2) * t * v1 + 3 * (1 - t) * (t ** 2) * v2 + (t ** 3) * v3
            for t in (i / (n - 1) for i in range(n))]


def rounded_rect_2d(w, h, r, corner_segs=8):
    """CCW 2D points (x, z) for a rounded-corner rectangle centered at (0, h/2)."""
    hw, hh = w * 0.5, h * 0.5
    r = min(r, hw - 1e-4, hh - 1e-4)
    zc = hh
    corners = [
        (hw - r, zc - hh + r, -math.pi * 0.5, 0.0),
        (hw - r, zc + hh - r, 0.0, math.pi * 0.5),
        (-hw + r, zc + hh - r, math.pi * 0.5, math.pi),
        (-hw + r, zc - hh + r, math.pi, math.pi * 1.5),
    ]
    pts = []
    for (cx, cz, a0, a1) in corners:
        for i in range(corner_segs + 1):
            a = a0 + (a1 - a0) * (i / corner_segs)
            pts.append((cx + r * math.cos(a), cz + r * math.sin(a)))
    return pts


def bm_add_rounded_plate_y(bm, w, h, r, y0, y1, z_offset=0.0, corner_segs=8, front_bevel=0.0):
    """Extruded rounded-corner plate along Y from y0 to y1, optionally with beveled front edge."""
    pts = rounded_rect_2d(w, h, r, corner_segs)
    n = len(pts)
    v0 = [bm.verts.new(Vector((x, y0, z + z_offset))) for (x, z) in pts]
    if front_bevel > 0.0:
        pts_in = rounded_rect_2d(w - 2 * front_bevel, h - 2 * front_bevel, max(0.01, r - front_bevel), corner_segs)
        v1 = [bm.verts.new(Vector((x, y1 - front_bevel, z + z_offset + front_bevel))) for (x, z) in pts]
        v2 = [bm.verts.new(Vector((x, y1, z + z_offset + front_bevel))) for (x, z) in pts_in]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((v0[i], v0[j], v1[j], v1[i]))
            bm.faces.new((v1[i], v1[j], v2[j], v2[i]))
        bm.faces.new(list(reversed(v0)))
        bm.faces.new(v2)
    else:
        v1 = [bm.verts.new(Vector((x, y1, z + z_offset))) for (x, z) in pts]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((v0[i], v0[j], v1[j], v1[i]))
        bm.faces.new(list(reversed(v0)))
        bm.faces.new(v1)


def bm_add_rounded_ring_y(bm, w_out, h_out, r_out, w_in, h_in, r_in, y0, y1, z_offset_out=0.0, corner_segs=8):
    """Hollow rounded-corner frame/gasket ring along Y from y0 to y1."""
    pts_o = rounded_rect_2d(w_out, h_out, r_out, corner_segs)
    dz_in = (h_out - h_in) * 0.5
    pts_i = rounded_rect_2d(w_in, h_in, r_in, corner_segs)
    n = len(pts_o)
    vo0 = [bm.verts.new(Vector((x, y0, z + z_offset_out))) for (x, z) in pts_o]
    vo1 = [bm.verts.new(Vector((x, y1, z + z_offset_out))) for (x, z) in pts_o]
    vi0 = [bm.verts.new(Vector((x, y0, z + z_offset_out + dz_in))) for (x, z) in pts_i]
    vi1 = [bm.verts.new(Vector((x, y1, z + z_offset_out + dz_in))) for (x, z) in pts_i]
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((vo0[i], vo0[j], vo1[j], vo1[i]))
        bm.faces.new((vi0[j], vi0[i], vi1[i], vi1[j]))
        bm.faces.new((vo1[i], vo1[j], vi1[j], vi1[i]))
        bm.faces.new((vi0[i], vi0[j], vo0[j], vo0[i]))


# ==============================================================================
#  1. QUICK-ACTING WATERTIGHT DOOR (WTD)
# ==============================================================================

def build_watertight_door():
    print("\n=== Building Quick-Acting Watertight Door (WTD) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_PROPS, "watertight_door")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "wtd", target_rgb=(0.60, 0.63, 0.67), seed_base=2101)
    gm_paths = generate_gunmetal_pbr(tex_dir, "wtd", seed_base=2111, base_rgb=(0.20, 0.21, 0.23), metallic=0.72, rough=0.38)

    mat_paint = make_pbr_mat("WTD_Paint", *paint_paths, normal_strength=0.40)
    mat_gm = make_pbr_mat("WTD_Gunmetal", *gm_paths, normal_strength=0.40)
    mat_steel = make_solid_mat("WTD_Stainless", (0.76, 0.78, 0.80), metallic=0.88, roughness=0.26)
    mat_rubber = make_solid_mat("WTD_Rubber", (0.11, 0.115, 0.125), metallic=0.02, roughness=0.78)

    root = new_empty("PROP")
    main = new_empty("PROP_Main", root)

    bm_paint = bmesh.new()
    bm_stl = bmesh.new()
    bm_gm = bmesh.new()
    bm_rub = bmesh.new()

    # Outer coaming frame (flush back at Y=0.0, projecting to Y=0.048)
    bm_add_rounded_plate_y(bm_paint, 0.86, 1.88, 0.21, 0.0, 0.048, z_offset=0.0, corner_segs=8, front_bevel=0.008)
    # Recessed stepped inner coaming shadow collar (Y=0.045..0.062)
    bm_add_rounded_ring_y(bm_rub, 0.72, 1.74, 0.165, 0.68, 1.70, 0.150, 0.044, 0.066, z_offset_out=0.07, corner_segs=8)
    # Raised watertight door leaf (Y=0.056..0.096, crisp beveled perimeter lip)
    bm_add_rounded_plate_y(bm_paint, 0.69, 1.71, 0.155, 0.056, 0.096, z_offset=0.085, corner_segs=8, front_bevel=0.010)

    # Subtle stamped/welded internal stiffening pads on door face (ref1/ref2!)
    for pz in (0.64, 1.18):
        for px in (-0.075, 0.075):
            bm_add_box(bm_paint, (px, 0.098, pz), (0.11, 0.010, 0.24), bevel=0.003)
    for pz in (0.48, 0.93, 1.38):
        for px in (-0.24, 0.24):
            bm_add_box(bm_paint, (px, 0.098, pz), (0.095, 0.010, 0.18), bevel=0.003)

    # 10 Quick-Acting Perimeter Locking Dogs (3 port, 3 stbd, 2 top angled, 2 bottom angled — ref1/ref2!)
    dogs = [
        # (x_pivot, z_pivot, angle_rad pointing inward toward door leaf)
        (-0.375, 0.48, 0.0),
        (-0.375, 0.93, 0.0),
        (-0.375, 1.38, 0.0),
        (0.375, 0.48, math.pi),
        (0.375, 0.93, math.pi),
        (0.375, 1.38, math.pi),
        (-0.21, 1.77, -math.radians(48.0)),
        (0.21, 1.77, -math.radians(132.0)),
        (-0.21, 0.11, math.radians(48.0)),
        (0.21, 0.11, math.radians(132.0)),
    ]
    for (dx, dz, ang) in dogs:
        # Dark gunmetal cylindrical pivot spindle on outer coaming
        bm_add_cyl(bm_gm, (dx, 0.042, dz), (dx, 0.122, dz), 0.020, 0.019, segs=14)
        bm_add_cyl(bm_gm, (dx, 0.118, dz), (dx, 0.130, dz), 0.024, 0.022, segs=6)
        # Brushed stainless steel clamping cam bar reaching onto door leaf edge
        ux, uz = math.cos(ang), math.sin(ang)
        cx = dx + ux * 0.062
        cz = dz + uz * 0.062
        bm_add_box(bm_stl, (cx, 0.106, cz), (0.125, 0.018, 0.032), rot_euler=(0.0, -ang, 0.0), bevel=0.004)
        # Welded striker ramp wedge on door leaf
        wx = dx + ux * 0.105
        wz = dz + uz * 0.105
        bm_add_box(bm_paint, (wx, 0.097, wz), (0.042, 0.016, 0.048), rot_euler=(0.0, -ang, 0.0), bevel=0.003)

    # 2 Heavy Side Strap Hinges on port edge (X = -0.355, Z = 0.30 & 1.56, ref1/ref2!)
    for hz in (0.30, 1.56):
        # Hinge barrel & pin
        bm_add_cyl(bm_gm, (-0.365, 0.096, hz - 0.045), (-0.365, 0.096, hz + 0.045), 0.015, 0.015, segs=12)
        # Frame bracket & door strap
        bm_add_box(bm_paint, (-0.395, 0.072, hz), (0.065, 0.045, 0.036), bevel=0.004)
        bm_add_box(bm_stl, (-0.310, 0.102, hz), (0.115, 0.016, 0.028), bevel=0.004)

    # Central Quick-Acting Cranked Lever Handle (starboard side, ref1/ref2!)
    # Pivot boss on starboard coaming edge (X=0.35, Z=0.80)
    bm_add_cyl(bm_gm, (0.345, 0.045, 0.80), (0.345, 0.145, 0.80), 0.024, 0.022, segs=16)
    bm_add_cyl(bm_stl, (0.345, 0.135, 0.80), (0.345, 0.165, 0.80), 0.018, 0.018, segs=14)
    # Cranked stainless lever bar sweeping down-left to spherical ball grip
    handle_pts = [
        (0.345, 0.155, 0.80),
        (0.280, 0.155, 0.72),
        (0.215, 0.172, 0.62),
        (0.065, 0.172, 0.44),
    ]
    bm_add_pipe_curve(bm_stl, handle_pts, 0.013, segs=12)
    bm_add_uv_sphere(bm_stl, (0.060, 0.172, 0.434), 0.024, segs=16, rings=10)
    # Small pull grab loop near mid-right door edge
    bm_add_pipe_curve(bm_stl, [(0.24, 0.095, 0.99), (0.24, 0.132, 0.99), (0.18, 0.132, 0.99), (0.18, 0.095, 0.99)], 0.007, segs=8)

    finalize_bmesh_object("PROP_Main_Door", bm_paint, mat_paint, main, smooth_angle_deg=34.0, uv_scale=0.65)
    finalize_bmesh_object("PROP_Main_Dogs", bm_stl, mat_steel, main, smooth_angle_deg=32.0)
    finalize_bmesh_object("PROP_Main_Spindles", bm_gm, mat_gm, main, smooth_angle_deg=32.0, uv_scale=0.65)
    finalize_bmesh_object("PROP_Main_Gasket", bm_rub, mat_rubber, main, smooth_angle_deg=34.0)

    # Far LOD
    bm_far = bmesh.new()
    bm_add_rounded_plate_y(bm_far, 0.86, 1.88, 0.21, 0.0, 0.095, z_offset=0.0, corner_segs=5)
    finalize_bmesh_object("PROP_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "wtd", os.path.join(out_dir, "watertight_door.gltf"),
        radius=2.95, center=(0.0, 0.06, 0.94),
        is_wall_prop=True
    )


# ==============================================================================
#  2. NAVAL PORTHOLE (SCUTTLE)
# ==============================================================================

def build_porthole():
    print("\n=== Building Naval Porthole (Scuttle) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_PROPS, "porthole")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "porthole", target_rgb=(0.60, 0.63, 0.67), seed_base=2201)
    gm_paths = generate_gunmetal_pbr(tex_dir, "porthole", seed_base=2211, base_rgb=(0.24, 0.25, 0.28), metallic=0.78, rough=0.34)

    mat_paint = make_pbr_mat("Porthole_Paint", *paint_paths, normal_strength=0.40)
    mat_gm = make_pbr_mat("Porthole_Gunmetal", *gm_paths, normal_strength=0.35)
    mat_steel = make_solid_mat("Porthole_Steel", (0.76, 0.78, 0.80), metallic=0.88, roughness=0.25)
    mat_rubber = make_solid_mat("Porthole_Rubber", (0.10, 0.105, 0.115), metallic=0.02, roughness=0.80)
    # Deep reflective marine glass (glossy clearcoat + subtle dark navy-teal tint so it catches crisp sky/studio specular!)
    mat_glass = make_solid_mat("Porthole_Glass", (0.04, 0.07, 0.10), metallic=0.22, roughness=0.05)
    bsdf_g = next(n for n in mat_glass.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    if "Coat Weight" in bsdf_g.inputs:
        bsdf_g.inputs["Coat Weight"].default_value = 1.0
        bsdf_g.inputs["Coat Roughness"].default_value = 0.03
    if "IOR" in bsdf_g.inputs:
        bsdf_g.inputs["IOR"].default_value = 1.52

    root = new_empty("PROP")
    main = new_empty("PROP_Main", root)

    bm_paint = bmesh.new()
    bm_stl = bmesh.new()
    bm_gm = bmesh.new()
    bm_rub = bmesh.new()
    bm_glass = bmesh.new()

    # Outer circular bolted flange (64 smooth segments -> ZERO low-poly faceting!)
    bm_add_hollow_tube(bm_paint, (0, 0.0, 0), (0, 0.022, 0), 0.230, 0.138, segs=64, back_cap=False)
    # 8 evenly spaced domed rivets/bolts around flange (R=0.198m, cleanly avoiding left hinge ears!)
    for deg in (25.0, 68.0, 112.0, 148.0, -148.0, -112.0, -68.0, -25.0):
        a = math.radians(deg)
        rx, rz = math.cos(a) * 0.198, math.sin(a) * 0.198
        bm_add_uv_sphere(bm_stl, (rx, 0.021, rz), 0.0115, segs=14, rings=8, scale=(1.0, 0.65, 1.0))

    # Raised stepped cylindrical bezel housing (64 smooth segments + rounded outer torus lip!)
    bm_add_hollow_tube(bm_paint, (0, 0.020, 0), (0, 0.056, 0), 0.168, 0.132, segs=64, back_cap=False)
    bm_add_hollow_tube(bm_paint, (0, 0.054, 0), (0, 0.072, 0), 0.160, 0.136, segs=64, back_cap=False)
    # Dark rubber inner glass seal ring
    bm_add_hollow_tube(bm_rub, (0, 0.034, 0), (0, 0.058, 0), 0.134, 0.126, segs=48, back_cap=False)
    # Deeply recessed dark reflective marine glass pane (Y=0.036) + pitch-black interior backing
    bm_add_cyl(bm_glass, (0, 0.030, 0), (0, 0.038, 0), 0.130, 0.130, segs=48)
    bm_add_cyl(bm_rub, (0, 0.002, 0), (0, 0.022, 0), 0.142, 0.142, segs=48)

    # Left-side cast double-knuckle hinge barrel with smooth rounded shoulders (bevel=0.009!)
    for dz_h in (-0.042, 0.042):
        bm_add_box(bm_paint, (-0.176, 0.042, dz_h), (0.048, 0.044, 0.024), bevel=0.008, bevel_segs=3)
    bm_add_box(bm_paint, (-0.170, 0.052, 0.0), (0.040, 0.038, 0.056), bevel=0.009, bevel_segs=3)
    bm_add_cyl(bm_stl, (-0.188, 0.052, -0.062), (-0.188, 0.052, 0.062), 0.011, 0.011, segs=16)
    for dz_cap in (-0.062, 0.062):
        bm_add_uv_sphere(bm_stl, (-0.188, 0.052, dz_cap), 0.012, segs=12, rings=8)

    # Two right-side cast clamping dog lugs with rounded shoulders + smooth metallic clamping loops (bevel=0.010!)
    for deg in (38.0, -38.0):
        ar = math.radians(deg)
        ca, sa = math.cos(ar), math.sin(ar)
        # Smooth cast clamping shoulder block straddling the bezel lip
        bm_add_box(bm_paint, (ca * 0.165, 0.054, sa * 0.165), (0.054, 0.048, 0.046), rot_euler=(0.0, -ar, 0.0), bevel=0.011, bevel_segs=3)
        # Hinged metallic clamping eye-bolt & rounded wingnut bar
        bm_add_cyl(bm_stl, (ca * 0.172, 0.064, sa * 0.172), (ca * 0.172, 0.090, sa * 0.172), 0.008, 0.008, segs=12)
        bm_add_cyl(bm_stl, (ca * 0.172 - sa * 0.020, 0.088, sa * 0.172 + ca * 0.020),
                   (ca * 0.172 + sa * 0.020, 0.088, sa * 0.172 - ca * 0.020), 0.008, 0.008, segs=12)

    finalize_bmesh_object("PROP_Main_Frame", bm_paint, mat_paint, main, smooth_angle_deg=34.0, uv_scale=1.2)
    finalize_bmesh_object("PROP_Main_Hardware", bm_stl, mat_steel, main, smooth_angle_deg=32.0)
    finalize_bmesh_object("PROP_Main_Gasket", bm_rub, mat_rubber, main, smooth_angle_deg=34.0)
    finalize_bmesh_object("PROP_Main_Glass", bm_glass, mat_glass, main, smooth_angle_deg=36.0)

    # Far LOD
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0.0, 0), (0, 0.065, 0), 0.230, 0.165, segs=16)
    finalize_bmesh_object("PROP_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "porthole", os.path.join(out_dir, "porthole.gltf"),
        radius=0.80, center=(0.0, 0.03, 0.0),
        is_wall_prop=True
    )


# ==============================================================================
#  SHARED YAGI BOOM HELPER FOR TYPE 517A & TYPE 517B
# ==============================================================================

def add_yagi_boom_assembly(bm_gm, bm_stl, bm_rub, x_pos, z_pos, y_back=-1.60, y_front=2.20, n_dipoles=9, dipole_max_w=1.08, dipole_min_w=0.72):
    """Builds a single authentic Type 517 VHF Yagi boom with dipoles, rear corner-reflector cross-dipoles & coax feed."""
    # Main longitudinal tubular Yagi boom (along +Y forward)
    bm_add_cyl(bm_gm, (x_pos, y_back, z_pos), (x_pos, y_front, z_pos), 0.022, 0.018, segs=12)
    # Forward dipole director/driven elements (tapered width from rear to nose for authentic VHF Yagi profile!)
    ys = np.linspace(y_back + 0.36, y_front - 0.10, n_dipoles)
    for idx, yd in enumerate(ys):
        t = idx / max(1, n_dipoles - 1)
        half_w = 0.5 * (dipole_max_w * (1.0 - t) + dipole_min_w * t)
        if idx == 0:
            # Authentic looped FOLDED-DIPOLE driven element at first station forward of rear reflector (ref1/ref2!)
            bm_add_box(bm_gm, (x_pos, yd, z_pos), (0.075, 0.070, 0.068), bevel=0.006)
            bm_add_cyl(bm_stl, (x_pos - half_w, yd - 0.022, z_pos + 0.032), (x_pos + half_w, yd - 0.022, z_pos + 0.032), 0.013, 0.013, segs=8)
            bm_add_cyl(bm_stl, (x_pos - half_w, yd + 0.022, z_pos - 0.032), (x_pos + half_w, yd + 0.022, z_pos - 0.032), 0.013, 0.013, segs=8)
            for s_end in (-1.0, 1.0):
                bm_add_cyl(bm_stl, (x_pos + s_end * half_w, yd - 0.022, z_pos + 0.032),
                           (x_pos + s_end * half_w, yd + 0.022, z_pos - 0.032), 0.013, 0.013, segs=8)
        else:
            # Mounting clamp collar on boom
            bm_add_box(bm_gm, (x_pos, yd, z_pos), (0.048, 0.036, 0.048), bevel=0.004)
            # Horizontal dipole rod (thickened slightly to R=0.011m so silhouette reads cleanly at naval range)
            bm_add_cyl(bm_stl, (x_pos - half_w, yd, z_pos), (x_pos + half_w, yd, z_pos), 0.011, 0.011, segs=8)

    # Rear V/corner-reflector dipole assembly at y_back (iconic Type 517 rear trident silhouette in ref1 & ref2!)
    bm_add_box(bm_gm, (x_pos, y_back + 0.02, z_pos), (0.06, 0.06, 0.06), bevel=0.005)
    # Vertical/angled reflector cross-bar + upper/lower reflector elements
    bm_add_cyl(bm_gm, (x_pos, y_back - 0.04, z_pos - 0.38), (x_pos, y_back - 0.04, z_pos + 0.38), 0.014, 0.014, segs=8)
    for dz_r in (-0.34, 0.0, 0.34):
        rw = 0.58 if dz_r != 0.0 else 0.62
        yr = y_back - 0.05 if dz_r == 0.0 else y_back + 0.06
        bm_add_cyl(bm_stl, (x_pos - rw, yr, z_pos + dz_r), (x_pos + rw, yr, z_pos + dz_r), 0.011, 0.011, segs=8)
    # Twin rear feed stabilizer rods
    bm_add_cyl(bm_gm, (x_pos, y_back + 0.32, z_pos), (x_pos, y_back - 0.04, z_pos + 0.34), 0.009, 0.009, segs=6)
    bm_add_cyl(bm_gm, (x_pos, y_back + 0.32, z_pos), (x_pos, y_back - 0.04, z_pos - 0.34), 0.009, 0.009, segs=6)


# ==============================================================================
#  3. TYPE 517A VHF AIR-SEARCH RADAR (4-YAGI 2x2 ARRAY — REF 1)
# ==============================================================================

def build_type517a():
    print("\n=== Building Type 517A VHF Air-Search Radar (4-Yagi 2x2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_RADARS, "type517a")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "type517a", target_rgb=(0.60, 0.63, 0.67), seed_base=2301)
    # Weathered dark charcoal/gunmetal booms (not pitch black -> clean close-up shading!)
    gm_paths = generate_gunmetal_pbr(tex_dir, "type517a", seed_base=2311, base_rgb=(0.32, 0.34, 0.37), metallic=0.52, rough=0.44)

    mat_paint = make_pbr_mat("T517A_Paint", *paint_paths, normal_strength=0.40)
    mat_gm = make_pbr_mat("T517A_Gunmetal", *gm_paths, normal_strength=0.35)
    mat_stl = make_solid_mat("T517A_Alum", (0.58, 0.61, 0.65), metallic=0.72, roughness=0.34)
    mat_rub = make_solid_mat("T517A_Cable", (0.14, 0.145, 0.155), metallic=0.04, roughness=0.72)

    root = new_empty("RADAR")
    base = new_empty("RADAR_Base", root)
    # Tall masthead pedestal column (Z=0..1.24m) giving generous ~0.85m clearance below lower Yagi reflectors!
    spin = new_empty("RADAR_Spin", root, (0, 0, 1.24))

    # --- Fixed Masthead Base Flange & Tall Cylindrical Pedestal Column (ref1!) ---
    bm_base = bmesh.new()
    bm_base_hw = bmesh.new()
    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.05), 0.30, 0.29, segs=32)
    bm_add_cyl(bm_base, (0, 0, 0.05), (0, 0, 1.20), 0.195, 0.170, segs=32)
    bm_add_cyl(bm_base, (0, 0, 0.62), (0, 0, 0.68), 0.215, 0.215, segs=32)
    bm_add_cyl(bm_base, (0, 0, 1.18), (0, 0, 1.24), 0.220, 0.220, segs=32)
    # Vertical exterior cable conduit along masthead column
    bm_add_cyl(bm_base_hw, (-0.20, -0.04, 0.05), (-0.19, -0.04, 1.18), 0.022, 0.022, segs=10)
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0
        bm_add_cyl(bm_base_hw, (math.cos(a) * 0.250, math.sin(a) * 0.250, 0.05),
                   (math.cos(a) * 0.250, math.sin(a) * 0.250, 0.074), 0.012, 0.012, segs=6)
    finalize_bmesh_object("RADAR_Base_Pedestal", bm_base, mat_paint, base, smooth_angle_deg=34.0, uv_scale=0.55)
    finalize_bmesh_object("RADAR_Base_Bolts", bm_base_hw, mat_gm, base, smooth_angle_deg=32.0)

    # --- Rotating Azimuth Drive Gearbox, Central Cross-Boom & 2x2 Yagi Array ---
    bm_p = bmesh.new()
    bm_gm = bmesh.new()
    bm_stl = bmesh.new()
    bm_rub = bmesh.new()

    # Rotating drive housing & side motor gearbox (ref1!)
    bm_add_cyl(bm_p, (0, 0, 0.0), (0, 0, 0.48), 0.195, 0.175, segs=28)
    bm_add_cyl(bm_p, (0, 0, 0.48), (0, 0, 0.62), 0.155, 0.140, segs=24)
    # Starboard/port rectangular drive motor & junction box
    bm_add_box(bm_p, (-0.23, 0.0, 0.22), (0.24, 0.26, 0.24), bevel=0.014)
    bm_add_box(bm_gm, (-0.35, 0.0, 0.22), (0.03, 0.20, 0.18), bevel=0.006)
    bm_add_box(bm_p, (0.20, 0.0, 0.18), (0.14, 0.18, 0.16), bevel=0.010)

    # Central horizontal tubular cross-boom (Z=0.62 local, spanning X=-2.25..+2.25m, ref1!)
    Z_BOOM = 0.62
    bm_add_cyl(bm_p, (-2.25, 0.0, Z_BOOM), (2.25, 0.0, Z_BOOM), 0.062, 0.062, segs=20)
    # Central saddle clamp yoke
    bm_add_box(bm_p, (0.0, 0.0, Z_BOOM - 0.02), (0.44, 0.22, 0.20), bevel=0.012)
    for sx in (-1.45, -0.58, 0.58, 1.45):
        bm_add_cyl(bm_gm, (sx - 0.06, 0.0, Z_BOOM), (sx + 0.06, 0.0, Z_BOOM), 0.078, 0.078, segs=16)

    # 4 Yagi Booms (2x2: X = ±1.45m, Z_upper = Z_BOOM + 1.05m, Z_lower = Z_BOOM - 0.62m)
    YAGI_POS = [
        (-1.45, Z_BOOM + 1.05),
        (1.45, Z_BOOM + 1.05),
        (-1.45, Z_BOOM - 0.62),
        (1.45, Z_BOOM - 0.62),
    ]
    for (yx, yz) in YAGI_POS:
        add_yagi_boom_assembly(bm_gm, bm_stl, bm_rub, yx, yz, y_back=-1.55, y_front=2.15, n_dipoles=9, dipole_max_w=1.08, dipole_min_w=0.72)

        # X-braced diagonal tubular struts connecting central cross-boom to Yagi boom (ref1!)
        # Forward diagonal strut from cross-boom clamp to forward boom point
        bm_add_cyl(bm_p, (yx, 0.0, Z_BOOM), (yx, 1.05, yz), 0.026, 0.024, segs=10)
        # Rear diagonal strut from cross-boom clamp to rear boom point
        bm_add_cyl(bm_p, (yx, 0.0, Z_BOOM), (yx, -1.05, yz), 0.026, 0.024, segs=10)
        # Inboard lateral diagonal brace from inner cross-boom collar (X=±0.58) out to boom
        in_x = 0.58 if yx > 0 else -0.58
        bm_add_cyl(bm_p, (in_x, 0.0, Z_BOOM), (yx, 0.0, yz), 0.024, 0.022, segs=10)
        # Vertical tie stanchion at Y=0
        bm_add_cyl(bm_p, (yx, 0.0, Z_BOOM), (yx, 0.0, yz), 0.024, 0.022, segs=10)

        # Coaxial feeder cable looping cleanly from rear driven element back to central drive housing
        cable = eval_cubic_bezier(
            (yx, -1.10, yz),
            (yx * 0.72, -0.55, (yz + Z_BOOM) * 0.5),
            (yx * 0.32, -0.18, Z_BOOM - 0.06),
            (yx * 0.10, -0.06, 0.34),
            n=16
        )
        bm_add_pipe_curve(bm_rub, cable, 0.012, segs=8)

    # Outer tip diagonal bracing struts connecting cross-boom tips (±2.15) to upper/lower booms (ref1!)
    for sx_s in (-1.0, 1.0):
        bm_add_cyl(bm_p, (sx_s * 2.15, 0.0, Z_BOOM), (sx_s * 1.45, 0.0, Z_BOOM + 1.05), 0.020, 0.020, segs=8)
        bm_add_cyl(bm_p, (sx_s * 2.15, 0.0, Z_BOOM), (sx_s * 1.45, 0.0, Z_BOOM - 0.62), 0.020, 0.020, segs=8)

    finalize_bmesh_object("RADAR_Spin_Structure", bm_p, mat_paint, spin, smooth_angle_deg=34.0, uv_scale=0.35)
    finalize_bmesh_object("RADAR_Spin_Booms", bm_gm, mat_gm, spin, smooth_angle_deg=32.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Spin_Dipoles", bm_stl, mat_stl, spin, smooth_angle_deg=32.0)
    finalize_bmesh_object("RADAR_Spin_Cables", bm_rub, mat_rub, spin, smooth_angle_deg=34.0)

    # Far LOD
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0.0), (0, 0, 1.86), 0.22, 0.16, segs=8)
    bm_add_box(bm_far, (0, 0.25, 1.98), (3.6, 3.6, 1.8))
    finalize_bmesh_object("RADAR_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "type517a", os.path.join(out_dir, "type517a.gltf"),
        radius=7.6, center=(0.0, 0.25, 1.75),
        is_wall_prop=False
    )


# ==============================================================================
#  4. TYPE 517B VHF ANTI-STEALTH RADAR (8-YAGI 4x2 WIDE ARRAY — REF 2)
# ==============================================================================

def build_type517b():
    print("\n=== Building Type 517B VHF Anti-Stealth Radar (8-Yagi 4x2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_RADARS, "type517b")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "type517b", target_rgb=(0.58, 0.61, 0.65), seed_base=2401)
    # Weathered dark charcoal/gunmetal booms (not pitch black -> clean close-up shading!)
    gm_paths = generate_gunmetal_pbr(tex_dir, "type517b", seed_base=2411, base_rgb=(0.30, 0.32, 0.35), metallic=0.52, rough=0.44)

    mat_paint = make_pbr_mat("T517B_Paint", *paint_paths, normal_strength=0.42)
    mat_gm = make_pbr_mat("T517B_Gunmetal", *gm_paths, normal_strength=0.38)
    mat_stl = make_solid_mat("T517B_Alum", (0.58, 0.61, 0.65), metallic=0.72, roughness=0.34)
    mat_rub = make_solid_mat("T517B_Cable", (0.14, 0.145, 0.155), metallic=0.04, roughness=0.72)

    root = new_empty("RADAR")
    base = new_empty("RADAR_Base", root)
    # Tall masthead column + open lattice section (Z=0..1.48m) giving >1.0m vertical clearance below lower Yagi reflectors!
    spin = new_empty("RADAR_Spin", root, (0, 0, 1.48))

    # --- Fixed Cylindrical Masthead Base + Tall Open-Lattice Pedestal Column (ref2!) ---
    bm_base = bmesh.new()
    bm_base_hw = bmesh.new()
    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.055), 0.36, 0.34, segs=32)
    bm_add_cyl(bm_base, (0, 0, 0.055), (0, 0, 0.56), 0.24, 0.22, segs=32)
    bm_add_cyl(bm_base, (0, 0, 0.54), (0, 0, 0.60), 0.28, 0.28, segs=32)
    # Tall 4-bay open lattice section (Z=0.60..1.48m, matching ref2!)
    for sx in (-0.17, 0.17):
        for sy in (-0.17, 0.17):
            bm_add_box(bm_base, (sx, sy, 1.04), (0.062, 0.062, 0.88), bevel=0.005)
    for hz in (0.76, 0.98, 1.20, 1.44):
        bm_add_box(bm_base, (0, 0, hz), (0.42, 0.42, 0.052), bevel=0.006)
    bm_add_cyl(bm_base_hw, (0, 0, 0.58), (0, 0, 1.46), 0.11, 0.11, segs=18)
    finalize_bmesh_object("RADAR_Base_Pedestal", bm_base, mat_paint, base, smooth_angle_deg=34.0, uv_scale=0.50)
    finalize_bmesh_object("RADAR_Base_Core", bm_base_hw, mat_gm, base, smooth_angle_deg=32.0)

    # --- Rotating Azimuth Drive + TRUE THROUGH-PERFORATED Central Torque Beam + 8 Yagi Booms (4x2) ---
    bm_p = bmesh.new()
    bm_gm = bmesh.new()
    bm_stl = bmesh.new()
    bm_rub = bmesh.new()

    # Rotating drive head & yoke
    bm_add_cyl(bm_p, (0, 0, 0.0), (0, 0, 0.46), 0.23, 0.21, segs=28)
    bm_add_box(bm_p, (0.0, 0.0, 0.46), (0.64, 0.36, 0.22), bevel=0.014)
    for sx_s in (-1.0, 1.0):
        bm_add_cyl(bm_p, (sx_s * 0.20, 0.0, 0.20), (sx_s * 0.85, 0.0, 0.52), 0.035, 0.032, segs=10)

    # Heavy Perforated Rectangular Horizontal Torque Beam with 12 TRUE THROUGH-HOLES (sky visible through web! ref2!)
    Z_BEAM = 0.62
    bm_beam = bmesh.new()
    bm_add_box(bm_beam, (0.0, 0.0, Z_BEAM), (5.80, 0.28, 0.36), bevel=0.012)
    beam_obj = finalize_bmesh_object("RADAR_Spin_TorqueBeam", bm_beam, mat_paint, spin, smooth_angle_deg=None, uv_scale=0.30)

    hole_xs = list(np.linspace(-2.30, -1.25, 4)) + list(np.linspace(-0.54, 0.54, 4)) + list(np.linspace(1.25, 2.30, 4))
    bm_cut = bmesh.new()
    for hx in hole_xs:
        bm_add_cyl(bm_cut, (hx, -0.35, Z_BEAM), (hx, 0.35, Z_BEAM), 0.088, 0.088, segs=20)
    cut_obj = finalize_bmesh_object("_tmp_517b_holes", bm_cut, mat_paint, spin, smooth_angle_deg=None)

    bmod = beam_obj.modifiers.new("CutHoles", 'BOOLEAN')
    bmod.operation = 'DIFFERENCE'
    bmod.object = cut_obj
    bmod.solver = 'EXACT'
    deps = bpy.context.evaluated_depsgraph_get()
    eval_mesh = bpy.data.meshes.new_from_object(beam_obj.evaluated_get(deps))
    beam_obj.modifiers.remove(bmod)
    beam_obj.data = eval_mesh
    bpy.data.objects.remove(cut_obj, do_unlink=True)
    mod_es = beam_obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
    mod_es.split_angle = math.radians(34.0)
    mod_es.use_edge_angle = True

    # Upper & lower reinforcing flange lips along beam
    bm_add_box(bm_p, (0.0, 0.0, Z_BEAM + 0.18), (5.84, 0.32, 0.035), bevel=0.006)
    bm_add_box(bm_p, (0.0, 0.0, Z_BEAM - 0.18), (5.84, 0.32, 0.035), bevel=0.006)

    # 8 Long Parallel Yagi Booms (4 columns x 2 rows — ref2!)
    COLS_X = (-2.65, -0.90, 0.90, 2.65)
    ROWS_Z = (Z_BEAM + 1.25, Z_BEAM - 0.78)
    for yx in COLS_X:
        # Column clamp collar on central torque beam
        bm_add_box(bm_gm, (yx, 0.0, Z_BEAM), (0.14, 0.34, 0.40), bevel=0.008)
        for yz in ROWS_Z:
            add_yagi_boom_assembly(bm_gm, bm_stl, bm_rub, yx, yz, y_back=-1.65, y_front=2.25, n_dipoles=9, dipole_max_w=1.04, dipole_min_w=0.68)

            # V-braced + vertical tubular truss struts from torque beam to Yagi boom (ref2!)
            z_beam_edge = Z_BEAM + (0.18 if yz > Z_BEAM else -0.18)
            bm_add_cyl(bm_p, (yx, 0.0, z_beam_edge), (yx, 1.15, yz), 0.026, 0.022, segs=10)
            bm_add_cyl(bm_p, (yx, 0.0, z_beam_edge), (yx, -1.15, yz), 0.026, 0.022, segs=10)
            bm_add_cyl(bm_p, (yx, 0.0, z_beam_edge), (yx, 0.0, yz), 0.024, 0.022, segs=10)
            # Inboard lateral truss tie to neighboring beam point
            in_dx = -0.55 if yx > 0 else 0.55
            bm_add_cyl(bm_p, (yx + in_dx, 0.0, z_beam_edge), (yx, 0.0, yz), 0.020, 0.018, segs=8)

            # Symmetric coaxial feeder cable routed cleanly from EVERY column's rear driven element to central beam!
            sign_x = 1.0 if yx > 0 else -1.0
            cable = eval_cubic_bezier(
                (yx, -1.25, yz),
                (yx - sign_x * 0.14, -0.78, (yz + Z_BEAM) * 0.5),
                (yx - sign_x * 0.10, -0.32, Z_BEAM + (0.12 if yz > Z_BEAM else -0.12)),
                (yx, -0.14, Z_BEAM),
                n=14
            )
            bm_add_pipe_curve(bm_rub, cable, 0.012, segs=8)

    # Horizontal cross-tie stabilizer rods linking the 4 upper booms & 4 lower booms cleanly (ref2!)
    for yz in ROWS_Z:
        bm_add_cyl(bm_p, (-2.65, 0.0, yz), (2.65, 0.0, yz), 0.020, 0.020, segs=10)

    finalize_bmesh_object("RADAR_Spin_Structure", bm_p, mat_paint, spin, smooth_angle_deg=34.0, uv_scale=0.30)
    finalize_bmesh_object("RADAR_Spin_Booms", bm_gm, mat_gm, spin, smooth_angle_deg=32.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Spin_Dipoles", bm_stl, mat_stl, spin, smooth_angle_deg=32.0)
    finalize_bmesh_object("RADAR_Spin_Cables", bm_rub, mat_rub, spin, smooth_angle_deg=34.0)

    # Far LOD
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0.0), (0, 0, 2.05), 0.28, 0.20, segs=8)
    bm_add_box(bm_far, (0, 0.25, 2.25), (6.0, 3.8, 2.1))
    finalize_bmesh_object("RADAR_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "type517b", os.path.join(out_dir, "type517b.gltf"),
        radius=10.2, center=(0.0, 0.25, 1.95),
        is_wall_prop=False
    )


# ==============================================================================
#  CYCLES 3D UV2 AO BAKE, GLTF EXPORT & 4-VIEW VERIFICATION RENDERS
# ==============================================================================

def wire_uv2_ao_to_material(mat, ao_img):
    nt = mat.node_tree
    uv1 = None
    for node in list(nt.nodes):
        if node.type == 'TEX_IMAGE' and node.name != "AO_BAKE":
            if uv1 is None:
                uv1 = nt.nodes.new("ShaderNodeUVMap")
                uv1.uv_map = "UVMap"
            if not node.inputs["Vector"].is_linked:
                nt.links.new(uv1.outputs["UV"], node.inputs["Vector"])
        elif node.type == 'NORMAL_MAP':
            node.uv_map = "UVMap"
        elif node.type == 'GROUP' and node.node_tree and node.node_tree.name == "glTF Material Output":
            nt.nodes.remove(node)

    ao_node = nt.nodes.get("AO_BAKE")
    if ao_node is None:
        ao_node = nt.nodes.new("ShaderNodeTexImage")
        ao_node.name = "AO_BAKE"
    ao_node.image = ao_img
    ao_node.image.colorspace_settings.name = 'Non-Color'

    uv2 = nt.nodes.new("ShaderNodeUVMap")
    uv2.uv_map = "UV2"
    nt.links.new(uv2.outputs["UV"], ao_node.inputs["Vector"])

    gltf_grp = bpy.data.node_groups.get("glTF Material Output")
    if gltf_grp is None:
        gltf_grp = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        gltf_grp.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    gnode = nt.nodes.new("ShaderNodeGroup")
    gnode.node_tree = gltf_grp
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(ao_node.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Red"], gnode.inputs["Occlusion"])


def bake_3d_uv2_ao(asset_name, tex_dir, size=1024, samples=32):
    os.makedirs(tex_dir, exist_ok=True)
    ao_path = os.path.join(tex_dir, f"{asset_name}_ao.png")

    lod0_meshes = [
        o for o in bpy.context.scene.objects
        if o.type == 'MESH' and not o.name.endswith("_Far")
    ]
    if not lod0_meshes:
        return None

    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o.name.endswith("_Far"):
            o.hide_render = True
            o.hide_viewport = True

    bpy.ops.object.select_all(action='DESELECT')
    for o in lod0_meshes:
        if not o.data.uv_layers:
            o.data.uv_layers.new(name="UVMap")
        if "UV2" not in o.data.uv_layers:
            o.data.uv_layers.new(name="UV2")
        o.data.uv_layers.active = o.data.uv_layers["UV2"]
        o.select_set(True)
    bpy.context.view_layer.objects.active = lod0_meshes[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.018, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.015, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    ao_img = bpy.data.images.new(f"{asset_name}_ao", width=size, height=size, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'
    ao_img.generated_color = (1.0, 1.0, 1.0, 1.0)

    mats_used = []
    for o in lod0_meshes:
        for slot in o.material_slots:
            if slot.material and slot.material not in mats_used:
                mats_used.append(slot.material)

    for mat in mats_used:
        nt = mat.node_tree
        ao_node = nt.nodes.new("ShaderNodeTexImage")
        ao_node.name = "AO_BAKE"
        ao_node.image = ao_img
        for n in nt.nodes:
            n.select = False
        ao_node.select = True
        nt.nodes.active = ao_node

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    scene.render.bake.use_clear = True
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for dev_type in ('OPTIX', 'CUDA'):
            try:
                prefs.compute_device_type = dev_type
                prefs.get_devices()
                if any(d.type == dev_type for d in prefs.devices):
                    for d in prefs.devices:
                        d.use = (d.type == dev_type)
                    scene.cycles.device = 'GPU'
                    break
            except Exception:
                pass
    except Exception:
        scene.cycles.device = 'CPU'

    bpy.ops.object.bake(type='AO')

    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for mat in mats_used:
        wire_uv2_ao_to_material(mat, ao_img)

    for o in lod0_meshes:
        o.data.uv_layers.active = o.data.uv_layers["UVMap"]
        o.data.uv_layers["UVMap"].active_render = True

    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o.name.endswith("_Far"):
            o.hide_render = False
            o.hide_viewport = False

    print(f"  Baked 3D UV2 AO ({size}x{size}, {samples} spp) -> {ao_path}")
    return ao_img


def preview_multiply_ao_in_eevee(ao_img, factor=0.52):
    if ao_img is None:
        return
    for mat in bpy.data.materials:
        if not mat.use_nodes:
            continue
        nt = mat.node_tree
        bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        ao_node = nt.nodes.get("AO_BAKE")
        if bsdf is None or ao_node is None:
            continue
        bc = bsdf.inputs["Base Color"]
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = factor
        if bc.is_linked:
            src_sock = bc.links[0].from_socket
            nt.links.remove(bc.links[0])
            nt.links.new(src_sock, mix.inputs["A"])
        else:
            mix.inputs["A"].default_value = tuple(bc.default_value)
        nt.links.new(ao_node.outputs["Color"], mix.inputs["B"])
        nt.links.new(mix.outputs["Result"], bc)


def setup_studio_scene():
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 960
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'
    scene.view_settings.exposure = 0.05

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.28, 0.31, 0.36, 1.0)
        bg.inputs["Strength"].default_value = 0.88

    for name, energy, rot, size in [
        ("KeySun", 3.4, (math.radians(50), math.radians(15), math.radians(-35)), 2.0),
        ("FillSun", 1.2, (math.radians(65), math.radians(-10), math.radians(140)), 5.0),
        ("RimSun", 1.5, (math.radians(32), 0.0, math.radians(-150)), 2.5),
    ]:
        ldata = bpy.data.lights.new(name, type='SUN')
        ldata.energy = energy
        ldata.angle = math.radians(size)
        lobj = bpy.data.objects.new(name, ldata)
        lobj.rotation_euler = Euler(rot, 'XYZ')
        scene.collection.objects.link(lobj)

    cam_data = bpy.data.cameras.new("RenderCam")
    cam_obj = bpy.data.objects.new("RenderCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    return cam_obj


def point_camera(cam_obj, loc, target, ortho=False, ortho_scale=3.0, lens=50.0):
    cam_obj.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    cam_obj.data.type = 'ORTHO' if ortho else 'PERSP'
    cam_obj.data.ortho_scale = ortho_scale
    cam_obj.data.lens = lens


def count_tris():
    lod0, far = 0, 0
    deps = bpy.context.evaluated_depsgraph_get()
    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        ev = o.evaluated_get(deps)
        m = ev.to_mesh()
        m.calc_loop_triangles()
        n = len(m.loop_triangles)
        ev.to_mesh_clear()
        if o.name.endswith("_Far"):
            far += n
        else:
            lod0 += n
    return lod0, far


def export_and_render(asset_name, gltf_path, radius, center, is_wall_prop=False):
    tex_dir = os.path.join(os.path.dirname(gltf_path), "textures")
    ao_img = bake_3d_uv2_ao(asset_name, tex_dir, size=1024, samples=32)

    lod0_tris, far_tris = count_tris()
    print(f"  Exporting {gltf_path} — LOD0: {lod0_tris:,} tris | Far LOD: {far_tris:,} tris")

    os.makedirs(os.path.dirname(gltf_path), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=gltf_path,
        export_format='GLTF_SEPARATE',
        export_texture_dir="textures",
        export_yup=True,
        export_apply=True,
        export_normals=True,
        export_tangents=False,
        export_materials='EXPORT',
        export_extras=True,
    )

    preview_multiply_ao_in_eevee(ao_img, factor=0.52)

    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o.name.endswith("_Far"):
            o.hide_render = True
            o.hide_viewport = True

    cam = setup_studio_scene()
    cx, cy, cz = center
    scene = bpy.context.scene

    if is_wall_prop:
        views = [
            (f"{asset_name}_1_front34.png", (cx + radius * 0.58, cy + radius * 0.92, cz + radius * 0.22), False, radius * 1.15, 52.0),
            (f"{asset_name}_2_alt34.png", (cx - radius * 0.62, cy + radius * 0.88, cz + radius * 0.16), False, radius * 1.15, 52.0),
            (f"{asset_name}_3_ortho_side.png", (cx + radius * 1.5, cy, cz), True, radius * 1.25, 50.0),
            (f"{asset_name}_4_ortho_front.png", (cx, cy + radius * 1.5, cz), True, radius * 1.25, 50.0),
        ]
    else:
        views = [
            (f"{asset_name}_1_front34.png", (cx + radius * 0.80, cy + radius * 0.82, cz + radius * 0.38), False, radius * 1.15, 48.0),
            (f"{asset_name}_2_rear34.png", (cx - radius * 0.80, cy - radius * 0.82, cz + radius * 0.36), False, radius * 1.15, 48.0),
            (f"{asset_name}_3_ortho_side.png", (cx + radius * 1.6, cy, cz), True, radius * 1.35, 50.0),
            (f"{asset_name}_4_ortho_front.png", (cx, cy + radius * 1.6, cz), True, radius * 1.35, 50.0),
        ]

    for fname, loc, is_ortho, oscale, lens in views:
        point_camera(cam, loc, center, ortho=is_ortho, ortho_scale=oscale, lens=lens)
        scene.render.filepath = os.path.join(RENDER_DIR, fname)
        bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv
    only = None
    if "--only" in argv:
        idx = argv.index("--only")
        if idx + 1 < len(argv):
            only = argv[idx + 1].lower()

    if only in (None, "wtd", "watertight_door"):
        build_watertight_door()
    if only in (None, "porthole"):
        build_porthole()
    if only in (None, "type517a", "517a"):
        build_type517a()
    if only in (None, "type517b", "517b"):
        build_type517b()

    print("\nALL SHIP PARTS & TYPE 517 RADARS BUILT, AO-BAKED & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
