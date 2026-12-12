"""
AAA Luyang III (Type 052D) Radars & Sensors Builder
===================================================
Builds 3 modular PLAN naval radars/sensors in D:\\Naval Wargame:
  1. Type 366 ("Band Stand" / Mineral-ME) OTH Radome -> assets/radars/type366/type366.gltf
  2. Type 344 (MR-34) Fire-Control Radar & EO Director -> assets/radars/type344/type344.gltf
  3. Type 360 (SR60 / Seagull-S) Surface/Air Radar   -> assets/radars/type360/type360.gltf

Features:
  - DDG-51/PLAN calibrated neutral naval haze-grey PBR paint
  - True periodic seamless composite radome PBR texture (zero UV wrap seams)
  - Cycles GPU 3D UV2 AO baking (1024x1024, 32 spp) wired to glTF Material Output.Occlusion
  - Clean LOD0 + Far LOD hierarchy (RADAR_Base / RADAR_Train / RADAR_Elev / RADAR_Spin)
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
ASSETS_RADARS = os.path.join(REPO_ROOT, "assets", "radars")
DDG51_TEX_DIR = os.path.join(REPO_ROOT, "assets", "ships", "ddg51", "textures")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(RENDER_DIR, exist_ok=True)


# ==============================================================================
#  PROCEDURAL PBR & NANO BANANA 3 DDG-51 / PLAN PAINT TEXTURES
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


def height_to_normal(height, strength=1.8):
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


def prepare_naval_paint_pbr(tex_dir, prefix, target_rgb=(0.59, 0.62, 0.66), seed_base=3100):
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
                centered = (pix[..., :3] - mean_rgb) * 0.55 + np.array(target_rgb, dtype=np.float32)
                pix[..., :3] = np.clip(centered, 0.04, 0.96)
            save_rgba_png(pix, dst)
        return albedo_path, orm_path, normal_path

    sz = 512
    f = fbm_2d(sz, sz, [128, 48, 16, 6], [0.40, 0.30, 0.20, 0.10], seed_base)
    alb = np.ones((sz, sz, 4), dtype=np.float32)
    for c in range(3):
        alb[..., c] = np.clip(target_rgb[c] + (f - 0.5) * 0.07, 0.05, 0.95)
    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(0.54 + (f - 0.5) * 0.14, 0.36, 0.76)
    orm[..., 2] = 0.08
    nrm = height_to_normal(f, 1.3)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def generate_radome_pbr(tex_dir, prefix, base_rgb=(0.82, 0.84, 0.86), seed_base=3200, rough_base=0.54):
    """Seamless periodic matte-satin marine fiberglass composite radome PBR texture set."""
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_radome_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_radome_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_radome_normal.png")
    sz = 512
    f = fbm_2d(sz, sz, [128, 48, 16, 6], [0.40, 0.30, 0.18, 0.12], seed_base)
    micro = value_noise_2d(sz, sz, 4, seed_base + 911)
    alb = np.ones((sz, sz, 4), dtype=np.float32)
    for c in range(3):
        alb[..., c] = np.clip(base_rgb[c] + (f - 0.5) * 0.05 + (micro - 0.5) * 0.015, 0.10, 0.96)
    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(rough_base + (f - 0.5) * 0.12 + (micro - 0.5) * 0.04, 0.44, 0.70)
    orm[..., 2] = 0.02
    nrm = height_to_normal(f * 0.7 + micro * 0.3, 0.90)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def generate_gunmetal_pbr(tex_dir, prefix, seed_base=3300, base_rgb=(0.28, 0.30, 0.33), metallic=0.62, rough=0.42):
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_gunmetal_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_gunmetal_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_gunmetal_normal.png")
    sz = 512
    f = fbm_2d(sz, sz, [96, 32, 12, 5], [0.35, 0.30, 0.20, 0.15], seed_base)
    alb = np.ones((sz, sz, 4), dtype=np.float32)
    for c in range(3):
        alb[..., c] = np.clip(base_rgb[c] + (f - 0.5) * 0.05, 0.04, 0.90)
    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(rough + (f - 0.5) * 0.14, 0.22, 0.72)
    orm[..., 2] = metallic
    nrm = height_to_normal(f, 1.5)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def make_pbr_mat(name, albedo_path, orm_path, normal_path, normal_strength=0.42):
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


def make_solid_mat(name, rgb, metallic=0.1, roughness=0.45, coat=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (rgb[0], rgb[1], rgb[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.04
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


def apply_box_uv(bm, scale=0.40):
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


def finalize_bmesh_object(name, bm, mat, parent=None, smooth_angle_deg=35.0, uv_scale=0.40):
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


def bm_add_cyl(bm, p0, p1, r0, r1=None, segs=32, cap=True, rot_z_offset=0.0):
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


def bm_add_torus_ring(bm, center, axis_vec, r_major, r_minor, segs_major=48, segs_minor=12):
    c = Vector(center)
    quat = Vector((0, 0, 1)).rotation_difference(Vector(axis_vec).normalized())
    rot = quat.to_matrix()
    rings = []
    for i in range(segs_major):
        u = 2.0 * math.pi * i / segs_major
        cu, su = math.cos(u), math.sin(u)
        ring = []
        for j in range(segs_minor):
            v = 2.0 * math.pi * j / segs_minor
            cv, sv = math.cos(v), math.sin(v)
            local = Vector(((r_major + r_minor * cv) * cu, (r_major + r_minor * cv) * su, r_minor * sv))
            ring.append(bm.verts.new(c + rot @ local))
        rings.append(ring)
    for i in range(segs_major):
        i2 = (i + 1) % segs_major
        for j in range(segs_minor):
            j2 = (j + 1) % segs_minor
            bm.faces.new((rings[i][j], rings[i2][j], rings[i2][j2], rings[i][j2]))


def bm_add_lathe_z(bm, profile_rz, segs=64, cap_bottom=True, cap_top=False):
    """Revolves a list of (radius, z) profile points smoothly around +Z."""
    rings = []
    top_pt = None
    for idx, (r, z) in enumerate(profile_rz):
        if r < 1e-4 and idx == len(profile_rz) - 1:
            top_pt = bm.verts.new(Vector((0.0, 0.0, z)))
            break
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            ring.append(bm.verts.new(Vector((r * math.cos(a), r * math.sin(a), z))))
        rings.append(ring)
    for iv in range(len(rings) - 1):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((rings[iv][i], rings[iv][j], rings[iv + 1][j], rings[iv + 1][i]))
    if cap_bottom and rings:
        bm.faces.new(list(reversed(rings[0])))
    if top_pt is not None and rings:
        last = rings[-1]
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((last[i], last[j], top_pt))
    elif cap_top and rings:
        bm.faces.new(rings[-1])


def bm_add_pipe_curve(bm, points, radius, segs=10):
    """Sweep a circular pipe along 3D points using parallel transport (ZERO bowtie twist!)."""
    pts = [Vector(p) for p in points]
    rings = []
    b1_prev = None
    for idx, p in enumerate(pts):
        if idx == 0:
            t = (pts[1] - pts[0]).normalized()
        elif idx == len(pts) - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[idx] - pts[idx - 1]).normalized() + (pts[idx + 1] - pts[idx]).normalized()).normalized()
        if b1_prev is None:
            up = Vector((0, 0, 1)) if abs(t.z) < 0.90 else Vector((1, 0, 0))
            b1 = t.cross(up).normalized()
        else:
            proj = b1_prev - t * b1_prev.dot(t)
            if proj.length < 1e-5:
                up = Vector((0, 0, 1)) if abs(t.z) < 0.90 else Vector((1, 0, 0))
                b1 = t.cross(up).normalized()
            else:
                b1 = proj.normalized()
        b2 = t.cross(b1).normalized()
        b1_prev = b1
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


# ==============================================================================
#  1. TYPE 366 ("BAND STAND" / MINERAL-ME) OTH SURFACE-SEARCH RADOME
# ==============================================================================

def build_type366():
    print("\n=== Building Type 366 (Mineral-ME / Band Stand) Radome ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_RADARS, "type366")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_naval_paint_pbr(tex_dir, "type366", target_rgb=(0.48, 0.51, 0.55), seed_base=3101)
    # Brighter matte-satin off-white/light-grey marine fiberglass radome (roughness ~0.55, zero glossy plastic spots!)
    radome_paths = generate_radome_pbr(tex_dir, "type366", base_rgb=(0.83, 0.85, 0.87), seed_base=3111, rough_base=0.56)
    gm_paths = generate_gunmetal_pbr(tex_dir, "type366", seed_base=3121, base_rgb=(0.28, 0.30, 0.33), metallic=0.62, rough=0.44)

    mat_skirt = make_pbr_mat("T366_Skirt", *paint_paths, normal_strength=0.42)
    mat_dome = make_pbr_mat("T366_Radome", *radome_paths, normal_strength=0.30)
    mat_gm = make_pbr_mat("T366_Gunmetal", *gm_paths, normal_strength=0.38)
    mat_rub = make_solid_mat("T366_Gasket", (0.11, 0.115, 0.125), metallic=0.02, roughness=0.78)
    mat_stl = make_solid_mat("T366_Bolts", (0.72, 0.75, 0.78), metallic=0.84, roughness=0.30)

    root = new_empty("RADAR")
    base = new_empty("RADAR_Base", root)

    # --- A. Darker Naval-Grey Steel Base Skirt Collar & Clamping Flanges (ref1!) ---
    bm_skirt = bmesh.new()
    bm_rub = bmesh.new()
    bm_stl = bmesh.new()
    bm_gm = bmesh.new()

    skirt_profile = [
        (1.16, 0.00),
        (1.16, 0.055),
        (1.10, 0.065),
        (1.09, 0.39),
        (1.13, 0.405),
        (1.13, 0.445),
        (1.08, 0.455),
    ]
    bm_add_lathe_z(bm_skirt, skirt_profile, segs=64, cap_bottom=True, cap_top=True)

    # Dark rubber weather seal collar at skirt-to-radome joint (Z=0.445..0.485)
    bm_add_torus_ring(bm_rub, (0, 0, 0.460), (0, 0, 1), 1.095, 0.022, segs_major=64, segs_minor=12)

    # 24 perimeter clamping bolts on upper skirt lip + 24 deck bolts on lower flange
    for i in range(24):
        a = 2.0 * math.pi * i / 24.0
        ca, sa = math.cos(a), math.sin(a)
        bm_add_cyl(bm_stl, (ca * 1.135, sa * 1.135, 0.055), (ca * 1.135, sa * 1.135, 0.080), 0.013, 0.013, segs=6)
        bm_add_cyl(bm_stl, (ca * 1.115, sa * 1.115, 0.442), (ca * 1.115, sa * 1.115, 0.464), 0.011, 0.011, segs=6)

    # Bolted inspection access hatch on rear-port skirt wall + waveguide cable gland
    bm_add_box(bm_skirt, (0.0, -1.095, 0.23), (0.42, 0.045, 0.24), bevel=0.008)
    for sx in (-0.17, 0.0, 0.17):
        for sz in (0.14, 0.32):
            bm_add_cyl(bm_stl, (sx, -1.115, sz), (sx, -1.128, sz), 0.009, 0.009, segs=6)
    bm_add_cyl(bm_gm, (0.58, -0.94, 0.16), (0.64, -1.03, 0.16), 0.045, 0.040, segs=14)

    # --- B. Tall Smooth Cylindrical-to-Hemispherical Light Fiberglass Radome (Z=0.46..2.70m, ref1!) ---
    bm_dome = bmesh.new()
    dome_profile = [
        (1.095, 0.46),
        (1.090, 0.56),
        (1.078, 0.90),
        (1.064, 1.28),
        (1.046, 1.64),
    ]
    # Smooth tangent hemispherical dome crown from Z=1.64 (R=1.046) up to apex Z=2.69
    r_crown = 1.046
    z_crown_c = 1.64
    for k in range(1, 21):
        phi = (math.pi * 0.5) * (k / 20.0)
        r = r_crown * math.cos(phi)
        z = z_crown_c + r_crown * math.sin(phi)
        dome_profile.append((r, z))
    bm_add_lathe_z(bm_dome, dome_profile, segs=64, cap_bottom=True, cap_top=False)

    # Subtle composite mold flange ring + 24 lower-rim fiberglass clamping bosses right above rubber seal (ref1!)
    bm_add_torus_ring(bm_dome, (0, 0, 0.495), (0, 0, 1), 1.095, 0.015, segs_major=64, segs_minor=10)
    for i in range(24):
        a = 2.0 * math.pi * i / 24.0
        ca, sa = math.cos(a), math.sin(a)
        bm_add_box(bm_dome, (ca * 1.102, sa * 1.102, 0.525), (0.024, 0.042, 0.046), rot_euler=(0, 0, a), bevel=0.005)
    # Subtle equatorial fiberglass joint bead at Z=1.64m
    bm_add_torus_ring(bm_dome, (0, 0, 1.64), (0, 0, 1), 1.046, 0.006, segs_major=64, segs_minor=8)

    # Apply seamless cylindrical UV mapping on skirt & dome so ZERO vertical box-UV seam ever appears!
    def apply_cyl_uv(bm, scale_u=2.0, scale_v=0.35):
        uv_layer = bm.loops.layers.uv.verify()
        for f in bm.faces:
            for loop in f.loops:
                co = loop.vert.co
                ang = math.atan2(co.y, co.x)
                u = (ang / (2.0 * math.pi) + 0.5) * scale_u
                v = co.z * scale_v
                loop[uv_layer].uv = (u, v)

    bmesh.ops.recalc_face_normals(bm_skirt, faces=bm_skirt.faces)
    apply_cyl_uv(bm_skirt, scale_u=3.0, scale_v=0.40)
    m_sk = bpy.data.meshes.new("RADAR_Base_Skirt")
    bm_skirt.to_mesh(m_sk)
    bm_skirt.free()
    m_sk.uv_layers[0].name = "UVMap"
    for p in m_sk.polygons:
        p.use_smooth = True
    o_sk = bpy.data.objects.new("RADAR_Base_Skirt", m_sk)
    bpy.context.scene.collection.objects.link(o_sk)
    o_sk.data.materials.append(mat_skirt)
    o_sk.parent = base
    mod_sk = o_sk.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
    mod_sk.split_angle = math.radians(34.0)
    mod_sk.use_edge_angle = True

    bmesh.ops.recalc_face_normals(bm_dome, faces=bm_dome.faces)
    apply_cyl_uv(bm_dome, scale_u=2.0, scale_v=0.30)
    m_dm = bpy.data.meshes.new("RADAR_Base_Dome")
    bm_dome.to_mesh(m_dm)
    bm_dome.free()
    m_dm.uv_layers[0].name = "UVMap"
    for p in m_dm.polygons:
        p.use_smooth = True
    o_dm = bpy.data.objects.new("RADAR_Base_Dome", m_dm)
    bpy.context.scene.collection.objects.link(o_dm)
    o_dm.data.materials.append(mat_dome)
    o_dm.parent = base
    mod_dm = o_dm.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
    mod_dm.split_angle = math.radians(48.0)
    mod_dm.use_edge_angle = True

    finalize_bmesh_object("RADAR_Base_Gasket", bm_rub, mat_rub, base, smooth_angle_deg=36.0)
    finalize_bmesh_object("RADAR_Base_Bolts", bm_stl, mat_stl, base, smooth_angle_deg=32.0)
    finalize_bmesh_object("RADAR_Base_Hardware", bm_gm, mat_gm, base, smooth_angle_deg=32.0)

    # Far LOD
    bm_far = bmesh.new()
    far_prof = [(1.14, 0.0), (1.09, 0.46), (1.05, 1.64), (0.85, 2.25), (0.45, 2.58), (0.0, 2.69)]
    bm_add_lathe_z(bm_far, far_prof, segs=14, cap_bottom=True)
    finalize_bmesh_object("RADAR_Far", bm_far, mat_dome, root, smooth_angle_deg=45.0)

    export_and_render(
        "type366", os.path.join(out_dir, "type366.gltf"),
        radius=4.9, center=(0.0, 0.0, 1.35)
    )


# ==============================================================================
#  2. TYPE 344 (MR-34) MAIN GUN FIRE-CONTROL RADAR & EO DIRECTOR
# ==============================================================================

def build_type344():
    print("\n=== Building Type 344 (MR-34) Fire-Control Radar & EO Director ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_RADARS, "type344")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_naval_paint_pbr(tex_dir, "type344", target_rgb=(0.56, 0.59, 0.63), seed_base=3201)
    # Matte-satin painted fiberglass dish (roughness ~0.55, zero plastic specular!)
    dish_paths = generate_radome_pbr(tex_dir, "type344", base_rgb=(0.68, 0.71, 0.75), seed_base=3211, rough_base=0.55)
    # Weathered charcoal/gunmetal bearing & trim (NOT stark jet black!)
    gm_paths = generate_gunmetal_pbr(tex_dir, "type344", seed_base=3221, base_rgb=(0.34, 0.36, 0.39), metallic=0.52, rough=0.48)

    mat_paint = make_pbr_mat("T344_Paint", *paint_paths, normal_strength=0.42)
    mat_dish = make_pbr_mat("T344_Dish", *dish_paths, normal_strength=0.28)
    mat_gm = make_pbr_mat("T344_Gunmetal", *gm_paths, normal_strength=0.38)
    mat_rub = make_solid_mat("T344_Cable", (0.12, 0.125, 0.135), metallic=0.04, roughness=0.72)
    mat_stl = make_solid_mat("T344_Steel", (0.72, 0.75, 0.78), metallic=0.84, roughness=0.28)
    mat_glass = make_solid_mat("T344_Glass", (0.04, 0.07, 0.11), metallic=0.22, roughness=0.05, coat=1.0)

    root = new_empty("RADAR")
    base = new_empty("RADAR_Base", root)
    train = new_empty("RADAR_Train", root, (0, 0, 0.30))
    elev = new_empty("RADAR_Elev", train, (0, 0.08, 1.12))

    # --- A. Fixed Bolted Circular Deck Base & Azimuth Bearing Ring ---
    bm_base = bmesh.new()
    bm_base_hw = bmesh.new()
    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.055), 0.72, 0.70, segs=48)
    bm_add_cyl(bm_base, (0, 0, 0.055), (0, 0, 0.26), 0.62, 0.60, segs=48)
    bm_add_cyl(bm_base_hw, (0, 0, 0.25), (0, 0, 0.31), 0.635, 0.635, segs=48)
    for i in range(16):
        a = 2.0 * math.pi * i / 16.0
        bm_add_cyl(bm_base_hw, (math.cos(a) * 0.665, math.sin(a) * 0.665, 0.055),
                   (math.cos(a) * 0.665, math.sin(a) * 0.665, 0.080), 0.013, 0.013, segs=6)
    finalize_bmesh_object("RADAR_Base_Pedestal", bm_base, mat_paint, base, smooth_angle_deg=34.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Base_Ring", bm_base_hw, mat_gm, base, smooth_angle_deg=32.0)

    # --- B. Rotating Twin-Cheek Heavy U-Yoke, Rear Louvered Cabinet & EO Sight (ref1!) ---
    bm_tr = bmesh.new()
    bm_tr_gm = bmesh.new()
    bm_tr_stl = bmesh.new()
    bm_tr_rub = bmesh.new()
    bm_tr_gl = bmesh.new()

    # Rotating turntable deck & thick lower yoke base
    bm_add_cyl(bm_tr, (0, 0, 0.0), (0, 0, 0.14), 0.62, 0.60, segs=48)
    bm_add_box(bm_tr, (0.0, -0.02, 0.18), (1.14, 0.94, 0.20), bevel=0.018)

    # Twin heavy chamfered vertical yoke cheeks (X = ±0.46m, rounded circular trunnion crowns at Z=1.12m, ref1!)
    for sx_s in (-1.0, 1.0):
        cx = sx_s * 0.455
        # Main tapered vertical cheek column
        bm_add_box(bm_tr, (cx, -0.02, 0.68), (0.24, 0.78, 0.90), bevel=0.022)
        # Rounded cylindrical trunnion crown at top of cheek (Z=1.12m)
        bm_add_cyl(bm_tr, (cx - 0.12, 0.08, 1.12), (cx + 0.12, 0.08, 1.12), 0.30, 0.30, segs=32)
        # Circular bolted trunnion bearing cover on outer flank
        bm_add_cyl(bm_tr, (cx + sx_s * 0.11, 0.08, 1.12), (cx + sx_s * 0.18, 0.08, 1.12), 0.175, 0.165, segs=24)
        for bi in range(8):
            ba = 2.0 * math.pi * bi / 8.0
            bm_add_cyl(bm_tr_stl, (cx + sx_s * 0.175, 0.08 + math.cos(ba) * 0.135, 1.12 + math.sin(ba) * 0.135),
                       (cx + sx_s * 0.195, 0.08 + math.cos(ba) * 0.135, 1.12 + math.sin(ba) * 0.135), 0.010, 0.010, segs=6)
        # Mid-cheek circular drive housing boss & lower bolted rectangular inspection hatch (ref1!)
        bm_add_cyl(bm_tr, (cx + sx_s * 0.11, 0.06, 0.68), (cx + sx_s * 0.165, 0.06, 0.68), 0.13, 0.12, segs=24)
        bm_add_box(bm_tr, (cx + sx_s * 0.125, -0.02, 0.38), (0.032, 0.38, 0.24), bevel=0.006)
        # Two small side grab/tie cleats
        for cz_c in (0.58, 0.66):
            bm_add_box(bm_tr_gm, (cx + sx_s * 0.13, -0.22, cz_c), (0.03, 0.06, 0.03), bevel=0.004)

    # Starboard trunnion electro-optical (EO) sight pod with recessed glass lens (clearly visible in ref1!)
    bm_add_box(bm_tr, (0.61, 0.14, 1.00), (0.14, 0.20, 0.16), bevel=0.012)
    bm_add_cyl(bm_tr_gm, (0.61, 0.22, 1.00), (0.61, 0.26, 1.00), 0.048, 0.048, segs=20)
    bm_add_cyl(bm_tr_gl, (0.61, 0.245, 1.00), (0.61, 0.262, 1.00), 0.038, 0.038, segs=20)

    # Tall bolted rear electronics cabinet with upper louvered cooling vent grille (Y=-0.42..-0.64m, ref1!)
    bm_add_box(bm_tr, (0.0, -0.52, 0.64), (0.96, 0.24, 0.88), bevel=0.014)
    bm_add_box(bm_tr, (0.0, -0.645, 0.54), (0.82, 0.028, 0.56), bevel=0.006)
    # Upper louvered cooling vent housing (Z=0.88..1.05m)
    bm_add_box(bm_tr_gm, (0.0, -0.645, 0.96), (0.82, 0.035, 0.18), bevel=0.005)
    for lz in np.linspace(0.89, 1.03, 6):
        bm_add_box(bm_tr, (0.0, -0.662, lz), (0.76, 0.018, 0.014), rot_euler=(0.35, 0, 0))

    # Flexible armored waveguide/cable harness curving smoothly over top-rear of yoke + strain-relief gland collars!
    for sx_c in (-0.36, 0.36):
        c_pts = eval_cubic_bezier(
            (sx_c, -0.44, 1.04),
            (sx_c * 0.95, -0.34, 1.38),
            (sx_c * 0.78, -0.05, 1.44),
            (sx_c * 0.62, 0.12, 1.24),
            n=20
        )
        bm_add_pipe_curve(bm_tr_rub, c_pts, 0.040, segs=14)
        # Metallic strain-relief gland collars at cabinet & drum entry
        bm_add_cyl(bm_tr_stl, (sx_c, -0.44, 1.00), (sx_c, -0.44, 1.10), 0.054, 0.050, segs=14)
        bm_add_cyl(bm_tr_stl, (sx_c * 0.64, 0.09, 1.27), (sx_c * 0.60, 0.15, 1.21), 0.052, 0.050, segs=14)

    finalize_bmesh_object("RADAR_Train_Yoke", bm_tr, mat_paint, train, smooth_angle_deg=34.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Train_Trim", bm_tr_gm, mat_gm, train, smooth_angle_deg=32.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Train_Bolts", bm_tr_stl, mat_stl, train, smooth_angle_deg=32.0)
    finalize_bmesh_object("RADAR_Train_Cables", bm_tr_rub, mat_rub, train, smooth_angle_deg=34.0)
    finalize_bmesh_object("RADAR_Train_Optics", bm_tr_gl, mat_glass, train, smooth_angle_deg=36.0)

    # --- C. Elevating Large Convex Circular Parabolic Radome Dish & Backing Drum (RADAR_Elev, ref1!) ---
    bm_el_dish = bmesh.new()
    bm_el_p = bmesh.new()
    bm_el_gm = bmesh.new()

    # Horizontal trunnion shaft & central elevation cradle drum (Y=-0.16..+0.42)
    bm_add_cyl(bm_el_p, (-0.42, 0.0, 0.0), (0.42, 0.0, 0.0), 0.155, 0.155, segs=28)
    bm_add_cyl(bm_el_p, (0.0, -0.18, 0.0), (0.0, 0.44, 0.0), 0.34, 0.42, segs=36)
    # 4 structural radial gusset struts bracing the dish backing ring
    for ang_d in (45, 135, 225, 315):
        ar = math.radians(ang_d)
        bm_add_cyl(bm_el_p, (math.cos(ar) * 0.24, 0.06, math.sin(ar) * 0.24),
                   (math.cos(ar) * 0.56, 0.46, math.sin(ar) * 0.56), 0.042, 0.036, segs=10)

    # Smooth 20-ring convex circular parabolic radome dish facing +Y (ZERO meridional faceting! ref1!)
    bm_dish_tmp = bmesh.new()
    dish_prof = [
        (0.42, 0.42),
        (0.74, 0.46),
        (0.815, 0.495),
        (0.822, 0.520),
    ]
    for k in range(1, 17):
        phi = (math.pi * 0.5) * (k / 16.0)
        r = 0.820 * math.cos(phi)
        y_d = 0.520 + 0.400 * math.sin(phi)
        dish_prof.append((r, y_d))
    bm_add_lathe_z(bm_dish_tmp, dish_prof, segs=64, cap_bottom=True)
    bmesh.ops.rotate(bm_dish_tmp, verts=bm_dish_tmp.verts, cent=(0, 0, 0), matrix=Euler((-math.pi * 0.5, 0, 0), 'XYZ').to_matrix())
    vmap = {v: bm_el_dish.verts.new(v.co) for v in bm_dish_tmp.verts}
    for f in bm_dish_tmp.faces:
        bm_el_dish.faces.new([vmap[v] for v in f.verts])
    bm_dish_tmp.free()

    # Painted light naval-grey stepped outer rim lip matching ref1 (NOT a thick black ring!) + subtle recessed back seam
    bm_add_torus_ring(bm_el_dish, (0, 0.518, 0), (0, 1, 0), 0.822, 0.014, segs_major=64, segs_minor=10)
    bm_add_torus_ring(bm_el_gm, (0, 0.492, 0), (0, 1, 0), 0.808, 0.008, segs_major=64, segs_minor=8)

    finalize_bmesh_object("RADAR_Elev_Dish", bm_el_dish, mat_dish, elev, smooth_angle_deg=48.0, uv_scale=0.35)
    finalize_bmesh_object("RADAR_Elev_Drum", bm_el_p, mat_paint, elev, smooth_angle_deg=34.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Elev_Trim", bm_el_gm, mat_gm, elev, smooth_angle_deg=32.0)

    # Far LOD
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0.0), (0, 0, 0.44), 0.65, 0.60, segs=12)
    bm_add_box(bm_far, (0, -0.06, 1.10), (1.14, 1.05, 1.25))
    bm_add_cyl(bm_far, (0, 0.50, 1.42), (0, 0.92, 1.42), 0.82, 0.42, segs=14)
    finalize_bmesh_object("RADAR_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "type344", os.path.join(out_dir, "type344.gltf"),
        radius=4.25, center=(0.0, 0.15, 1.22),
        elev_obj=elev, elev_deg=20.0
    )


# ==============================================================================
#  3. TYPE 360 (SR60 / SEAGULL-S) SURFACE & LOW-ALTITUDE AIR-SEARCH RADAR
# ==============================================================================

def build_type360():
    print("\n=== Building Type 360 (SR60 / Seagull-S) Surface/Air-Search Radar ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_RADARS, "type360")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_naval_paint_pbr(tex_dir, "type360", target_rgb=(0.60, 0.63, 0.67), seed_base=3301)
    gm_paths = generate_gunmetal_pbr(tex_dir, "type360", seed_base=3311, base_rgb=(0.30, 0.32, 0.36), metallic=0.68, rough=0.38)

    mat_paint = make_pbr_mat("T360_Paint", *paint_paths, normal_strength=0.40)
    mat_gm = make_pbr_mat("T360_Gunmetal", *gm_paths, normal_strength=0.36)
    mat_mesh = make_solid_mat("T360_Mesh", (0.28, 0.30, 0.34), metallic=0.72, roughness=0.40)
    mat_stl = make_solid_mat("T360_Steel", (0.74, 0.77, 0.80), metallic=0.84, roughness=0.28)
    mat_rub = make_solid_mat("T360_Cable", (0.12, 0.125, 0.135), metallic=0.04, roughness=0.72)

    root = new_empty("RADAR")
    base = new_empty("RADAR_Base", root)
    # Stout rotary turret pedestal (Z=0..0.42m, wide bolted flange + 8 gusset ribs! ref1/ref2!)
    spin = new_empty("RADAR_Spin", root, (0, 0, 0.42))

    # --- A. Stout Bolted Rotary Turret Base Pedestal with 8 Gusset Ribs ---
    bm_base = bmesh.new()
    bm_base_hw = bmesh.new()
    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.05), 0.42, 0.40, segs=40)
    bm_add_cyl(bm_base, (0, 0, 0.05), (0, 0, 0.37), 0.31, 0.27, segs=40)
    bm_add_cyl(bm_base_hw, (0, 0, 0.36), (0, 0, 0.42), 0.30, 0.30, segs=40)
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0
        ca, sa = math.cos(a), math.sin(a)
        # Vertical radial gusset ribs reinforcing stout pedestal flange
        bm_add_box(bm_base, (ca * 0.33, sa * 0.33, 0.19), (0.11, 0.024, 0.28), rot_euler=(0, 0, a), bevel=0.004)
        ba = a + math.pi / 8.0
        bm_add_cyl(bm_base_hw, (math.cos(ba) * 0.37, math.sin(ba) * 0.37, 0.05),
                   (math.cos(ba) * 0.37, math.sin(ba) * 0.37, 0.075), 0.012, 0.012, segs=6)
    finalize_bmesh_object("RADAR_Base_Pedestal", bm_base, mat_paint, base, smooth_angle_deg=30.0, uv_scale=0.50)
    finalize_bmesh_object("RADAR_Base_Bolts", bm_base_hw, mat_gm, base, smooth_angle_deg=32.0)

    # --- B. Rotating Drive Gearbox, Smooth-Arched Open-Grid Parabolic Reflector & Flared Naval-Grey Feedhorn ---
    bm_p = bmesh.new()
    bm_gm = bmesh.new()
    bm_mesh = bmesh.new()
    bm_stl = bmesh.new()
    bm_rub = bmesh.new()

    # Compact integrated rotating drive housing + side motor/access box + top cradle yoke
    bm_add_cyl(bm_p, (0, 0, 0.0), (0, 0, 0.36), 0.29, 0.26, segs=36)
    bm_add_box(bm_p, (-0.28, -0.02, 0.18), (0.20, 0.28, 0.24), bevel=0.012)
    bm_add_box(bm_p, (0.26, -0.04, 0.16), (0.16, 0.22, 0.18), bevel=0.010)
    bm_add_box(bm_p, (0.0, -0.08, 0.38), (0.64, 0.44, 0.16), bevel=0.014)
    # Smooth parallel-transported black cable loop on drive housing (ZERO kink!)
    c_loop = eval_cubic_bezier((-0.28, -0.14, 0.12), (-0.36, -0.22, 0.06), (-0.32, -0.24, 0.24), (-0.20, -0.18, 0.30), n=16)
    bm_add_pipe_curve(bm_rub, c_loop, 0.015, segs=8)

    # Smooth continuous curved Seagull-S arch (ZERO V-chevron peak at u=0! ref1/ref2!)
    W_HALF = 1.78
    Z_CENTER = 0.98

    def dish_pt(u, v):
        x = u * W_HALF
        # Smooth continuous top arch + nearly flat/gently curved bottom edge (no |u| cusp!)
        z_top = Z_CENTER + 0.54 - 0.25 * (u * u)
        z_bot = Z_CENTER - 0.46 + 0.11 * (u * u)
        z = 0.5 * (z_bot + z_top) + 0.5 * v * (z_top - z_bot)
        # Parabolic concavity facing +Y
        y = -0.30 + 0.38 * (u * u) + 0.20 * (v * v)
        return Vector((x, y, z))

    # 1. Crisp Structural Outer Perimeter Frame (haze-grey tubular steel)
    n_u_frame = 32
    top_edge = [dish_pt(-1.0 + 2.0 * i / n_u_frame, 1.0) for i in range(n_u_frame + 1)]
    bot_edge = [dish_pt(-1.0 + 2.0 * i / n_u_frame, -1.0) for i in range(n_u_frame + 1)]
    left_edge = [dish_pt(-1.0, -1.0 + 2.0 * j / 8) for j in range(9)]
    right_edge = [dish_pt(1.0, -1.0 + 2.0 * j / 8) for j in range(9)]
    bm_add_pipe_curve(bm_p, top_edge, 0.024, segs=10)
    bm_add_pipe_curve(bm_p, bot_edge, 0.024, segs=10)
    bm_add_pipe_curve(bm_p, left_edge, 0.024, segs=10)
    bm_add_pipe_curve(bm_p, right_edge, 0.024, segs=10)

    # 2. Internal Structural Grid Ribs (2 horizontal ribs + 7 vertical ribs — exact grid from ref1!)
    for vr in (-0.34, 0.34):
        rib = [dish_pt(-1.0 + 2.0 * i / n_u_frame, vr) for i in range(n_u_frame + 1)]
        bm_add_pipe_curve(bm_p, rib, 0.017, segs=8)
    for ur in np.linspace(-0.75, 0.75, 7):
        rib = [dish_pt(ur, -1.0 + 2.0 * j / 10) for j in range(11)]
        bm_add_pipe_curve(bm_p, rib, 0.017, segs=8)

    # 3. Real Open-Grid Parabolic Wire-Mesh Reflector (17 horizontal slats + 21 vertical wires)
    for vs in np.linspace(-0.92, 0.92, 17):
        slat = [dish_pt(-1.0 + 2.0 * i / 20, vs) for i in range(21)]
        bm_add_pipe_curve(bm_mesh, slat, 0.0065, segs=6)
    for us in np.linspace(-0.90, 0.90, 21):
        wire = [dish_pt(us, -1.0 + 2.0 * j / 8) for j in range(9)]
        bm_add_pipe_curve(bm_mesh, wire, 0.0055, segs=6)

    # 4. Contoured Tapered Rear Support Truss tucked tightly against parabolic back curve (ref2!)
    def rear_truss_pt(u, z_off):
        p = dish_pt(u, 0.0)
        # Tapers smoothly inward toward outer tips (depth 0.24m at center tapering to 0.09m at outer truss ends!)
        depth = 0.24 * (1.0 - 0.62 * (u * u))
        return Vector((p.x, p.y - depth, Z_CENTER + z_off * (1.0 - 0.35 * (u * u))))

    u_truss = np.linspace(-0.78, 0.78, 13)
    bm_add_pipe_curve(bm_p, [rear_truss_pt(u, 0.22) for u in u_truss], 0.020, segs=8)
    bm_add_pipe_curve(bm_p, [rear_truss_pt(u, -0.22) for u in u_truss], 0.020, segs=8)
    for ur in (-0.75, -0.45, -0.18, 0.18, 0.45, 0.75):
        rt_top = rear_truss_pt(ur, 0.22)
        rt_bot = rear_truss_pt(ur, -0.22)
        bm_add_cyl(bm_p, dish_pt(ur, 0.34), rt_top, 0.017, 0.017, segs=8)
        bm_add_cyl(bm_p, dish_pt(ur, -0.34), rt_bot, 0.017, 0.017, segs=8)
        bm_add_cyl(bm_p, rt_bot, rt_top, 0.017, 0.017, segs=8)
    # Heavy diagonal struts from rotating cradle (Z=0.42) up to contoured rear truss & dish bottom
    for sx_s in (-1.0, 1.0):
        bm_add_cyl(bm_p, (sx_s * 0.24, -0.14, 0.42), rear_truss_pt(sx_s * 0.22, 0.22), 0.028, 0.024, segs=10)
        bm_add_cyl(bm_p, (sx_s * 0.24, -0.14, 0.42), rear_truss_pt(sx_s * 0.55, -0.22), 0.024, 0.022, segs=10)
        bm_add_cyl(bm_p, (sx_s * 0.22, -0.02, 0.44), dish_pt(sx_s * 0.25, -1.0), 0.026, 0.024, segs=10)

    # 5. Forward Tapered/Flared Light Naval-Grey Waveguide Feedhorn Assembly (ref1/ref2!)
    feed_arm = eval_cubic_bezier(
        (0.0, 0.06, 0.40),
        (0.0, 0.54, 0.36),
        (0.0, 0.86, 0.56),
        (0.0, 0.80, Z_CENTER),
        n=18
    )
    bm_add_pipe_curve(bm_p, feed_arm, 0.034, segs=12)
    # Bolted waveguide flange collar on boom
    bm_add_cyl(bm_gm, (0.0, 0.82, Z_CENTER - 0.14), (0.0, 0.82, Z_CENTER - 0.09), 0.052, 0.052, segs=14)
    # Slightly thicker diagonal guy stays (R=0.017m so they never alias away at RTS range!)
    for sx_s in (-1.0, 1.0):
        bm_add_cyl(bm_p, (sx_s * 0.48, -0.04, Z_CENTER - 0.44), (0.0, 0.78, Z_CENTER - 0.08), 0.017, 0.015, segs=8)
    # Tapered light naval-grey flared waveguide feedhorn aiming BACK (-Y) into dish + small dark throat window!
    bm_add_box(bm_p, (0.0, 0.84, Z_CENTER), (0.12, 0.16, 0.18), bevel=0.012)
    bm_add_cyl(bm_p, (0.0, 0.78, Z_CENTER), (0.0, 0.66, Z_CENTER), 0.082, 0.118, segs=4, rot_z_offset=math.pi / 4.0)
    bm_add_box(bm_gm, (0.0, 0.658, Z_CENTER), (0.11, 0.016, 0.14), bevel=0.004)
    # Compact upper IFF dipole fin on feedhorn
    bm_add_box(bm_stl, (0.0, 0.82, Z_CENTER + 0.13), (0.032, 0.075, 0.085), bevel=0.004)

    finalize_bmesh_object("RADAR_Spin_Structure", bm_p, mat_paint, spin, smooth_angle_deg=34.0, uv_scale=0.40)
    finalize_bmesh_object("RADAR_Spin_Grid", bm_mesh, mat_mesh, spin, smooth_angle_deg=32.0)
    finalize_bmesh_object("RADAR_Spin_Feedhorn", bm_gm, mat_gm, spin, smooth_angle_deg=32.0, uv_scale=0.45)
    finalize_bmesh_object("RADAR_Spin_Steel", bm_stl, mat_stl, spin, smooth_angle_deg=32.0)
    finalize_bmesh_object("RADAR_Spin_Cables", bm_rub, mat_rub, spin, smooth_angle_deg=34.0)

    # Far LOD
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0.0), (0, 0, 0.80), 0.34, 0.26, segs=8)
    bm_add_box(bm_far, (0, -0.08, 1.40), (3.50, 0.65, 0.98))
    finalize_bmesh_object("RADAR_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "type360", os.path.join(out_dir, "type360.gltf"),
        radius=5.0, center=(0.0, 0.08, 1.15)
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


def export_and_render(asset_name, gltf_path, radius, center, elev_obj=None, elev_deg=0.0):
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

    views = [
        (f"{asset_name}_1_front34.png", (cx + radius * 0.80, cy + radius * 0.84, cz + radius * 0.34), False, radius * 1.15, 48.0, False),
        (f"{asset_name}_2_rear34.png", (cx - radius * 0.80, cy - radius * 0.84, cz + radius * 0.34), False, radius * 1.15, 48.0, False),
        (f"{asset_name}_3_ortho_side.png", (cx + radius * 1.55, cy, cz), True, radius * 1.25, 50.0, True),
        (f"{asset_name}_4_ortho_front.png", (cx, cy + radius * 1.55, cz), True, radius * 1.25, 50.0, False),
    ]

    for fname, loc, is_ortho, oscale, lens, do_elev in views:
        if elev_obj is not None:
            elev_obj.rotation_euler = Euler((math.radians(elev_deg if do_elev else 0.0), 0.0, 0.0), 'XYZ')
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

    if only in (None, "type366", "366"):
        build_type366()
    if only in (None, "type344", "344"):
        build_type344()
    if only in (None, "type360", "360"):
        build_type360()

    print("\nALL LUYANG III SENSORS BUILT, AO-BAKED & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
