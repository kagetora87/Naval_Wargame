r"""
AAA Modular USN Weapon Mount Suite — Mk 45 Mod 2, Mk 36 SRBOC & Mk 32 Mod 15 SVTT (PASS 2 AAA POLISH)
Addresses EVERY P0 & P1 finding from AAA Visual Critic Pass 1:
  - Mk 45 Mod 2: Authentic flat-crowned inward-tapering gunhouse silhouette (not egg-shaped),
    smooth horseshoe/U-shaped gun slot hugging mantlet flush (no open roof trench), flush conformed
    side access doors & lower-front bolted ejection hatch, flat-forward octagonal base (zero center
    seam), sleek ribbed circular mantlet exhaust cover, slimmer satin bronze recoil ring, uncropped framing.
  - Mk 36 SRBOC: Tubes terminate cleanly in bolted square breech flanges on canted cradle saddles
    (zero slab penetration), open flared triangular side gusset pedestal, authentic Mk 214/216
    canisters (flat edge-to-edge brown twist-bar cap, white stepped collar, single brown band),
    sleek flanged muzzle collars with silver latch clips, full-length stiffening ribs, metallic sheen.
  - Mk 32 Mod 15 SVTT: Pitch-black deep hollow 324mm bores (zero rear-dome interior leak), top muzzle
    door hinged at +Z swinging cleanly UPWARD (zero lower-tube collision), contoured bolted starboard
    manifold saddle with twin diagonal strap ribs & realistic knobs, cast-aluminum beveled firing/valve
    boxes with side hinges & clamped hoses, refined breech dome radial ribs & compact gauge guards,
    stepped turntable bearing race, and raised metallic rivets.
"""

import os
import sys
import math
import shutil
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ASSETS_ROOT = r"D:\Naval Wargame\assets\mounts"
DDG51_TEX_DIR = r"D:\Naval Wargame\assets\ships\ddg51\textures"
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(RENDER_DIR, exist_ok=True)


# ==============================================================================
#  COLOR / TEXTURE / MATERIAL UTILITIES
# ==============================================================================

def srgb_to_lin(c):
    if c <= 0.04045:
        return c / 12.92
    return ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(r, g, b, a=1.0):
    return (srgb_to_lin(r), srgb_to_lin(g), srgb_to_lin(b), a)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def save_np_png(arr, filepath, is_srgb=True):
    h, w, c = arr.shape
    arr_c = np.clip(arr, 0.0, 1.0).astype(np.float32)
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :c] = arr_c
    rgba = np.flipud(rgba)
    img = bpy.data.images.new(os.path.basename(filepath), width=w, height=h, alpha=(c == 4), float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    return img


def value_noise_2d(h, w, cell, seed=0):
    """True periodic seamless tileable 2D value noise (zero UV wrap seams!)."""
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell), max(2, w // cell)
    grid = rng.random((gh + 1, gw + 1), dtype=np.float32)
    grid[-1, :] = grid[0, :]
    grid[:, -1] = grid[:, 0]
    ys = np.linspace(0, gh, h, endpoint=False)
    xs = np.linspace(0, gw, w, endpoint=False)
    yi, xi = ys.astype(np.int32), xs.astype(np.int32)
    yf, xf = (ys - yi)[:, None], (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    return ((grid[yi[:, None], xi[None, :]] * (1 - xf) + grid[yi[:, None], xi[None, :] + 1] * xf) * (1 - yf) +
            (grid[yi[:, None] + 1, xi[None, :]] * (1 - xf) + grid[yi[:, None] + 1, xi[None, :] + 1] * xf) * yf)


def height_to_normal(height, strength=1.5):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def prepare_ddg51_nb3_haze_grey(tex_dir, prefix, target_rgb=(0.59, 0.62, 0.66), seed_base=100, weathered=True):
    """Uses upgraded Nano Banana 3 DDG-51 PBR normal/ORM + subtle periodic naval tonal breakup (no plate-step glitches)."""
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024
    p_nrm = os.path.join(tex_dir, f"{prefix}_paint_normal.png")
    p_orm = os.path.join(tex_dir, f"{prefix}_paint_orm.png")
    p_alb = os.path.join(tex_dir, f"{prefix}_paint_albedo.png")

    nc = value_noise_2d(S, S, 128, seed=seed_base + 1)
    nm = value_noise_2d(S, S, 32, seed=seed_base + 2)
    nf = value_noise_2d(S, S, 8, seed=seed_base + 3)
    nr = value_noise_2d(S, S, 14, seed=seed_base + 4)
    streak = 0.35 * nr + 0.30 * np.roll(nr, 16, axis=0) + 0.20 * np.roll(nr, 36, axis=0) + 0.15 * np.roll(nr, 64, axis=0)

    alb = np.ones((S, S, 3), dtype=np.float32) * np.array(target_rgb, dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * 0.048 + (nm[:, :, None] - 0.5) * 0.024 + (nf[:, :, None] - 0.5) * 0.010
    if weathered:
        grime = np.clip(streak - 0.54, 0.0, 1.0)[:, :, None]
        alb -= grime * np.array([0.08, 0.082, 0.088], dtype=np.float32)
    else:
        grime = np.zeros((S, S, 1), dtype=np.float32)

    h_map = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.018 + (nf - 0.5) * 0.010
    ao = np.clip(0.98 + (nc - 0.5) * 0.05 - grime[:, :, 0] * 0.12, 0.0, 1.0)
    rough = np.clip(0.46 + (nc - 0.5) * 0.16 + grime[:, :, 0] * 0.18, 0.22, 0.90)
    metal = np.ones((S, S), dtype=np.float32) * 0.12

    save_np_png(alb, p_alb, True)
    save_np_png(height_to_normal(h_map, 1.6), p_nrm, False)
    save_np_png(np.stack([ao, rough, metal], axis=-1), p_orm, False)
    return p_alb, p_nrm, p_orm


def generate_gunmetal_pbr(tex_dir, prefix, seed_base=110):
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024
    nc = value_noise_2d(S, S, 128, seed=seed_base + 1)
    nf = value_noise_2d(S, S, 8, seed=seed_base + 2)
    alb = np.ones((S, S, 3), dtype=np.float32) * np.array([0.29, 0.31, 0.34], dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * 0.045 + (nf[:, :, None] - 0.5) * 0.015
    h_map = np.ones((S, S), dtype=np.float32) * 0.5 + (nf - 0.5) * 0.014
    orm = np.stack([
        np.clip(0.96 + (nc - 0.5) * 0.05, 0, 1),
        np.clip(0.32 + (nc - 0.5) * 0.14, 0.16, 0.72),
        np.ones((S, S), dtype=np.float32) * 0.80,
    ], axis=-1)
    p_alb = os.path.join(tex_dir, f"{prefix}_gunmetal_albedo.png")
    p_nrm = os.path.join(tex_dir, f"{prefix}_gunmetal_normal.png")
    p_orm = os.path.join(tex_dir, f"{prefix}_gunmetal_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(height_to_normal(h_map, 1.4), p_nrm, False)
    save_np_png(orm, p_orm, False)
    return p_alb, p_nrm, p_orm


def make_pbr_mat(name, alb_path, nrm_path, orm_path, normal_strength=0.48):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    uv1 = nt.nodes.new("ShaderNodeUVMap")
    uv1.uv_map = "UVMap"

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.name = "BASE_ALBEDO"
    tex_alb.image = bpy.data.images.load(alb_path, check_existing=True)
    tex_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(uv1.outputs["UV"], tex_alb.inputs["Vector"])
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = bpy.data.images.load(orm_path, check_existing=True)
    tex_orm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], tex_orm.inputs["Vector"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(nrm_path, check_existing=True)
    tex_nrm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], tex_nrm.inputs["Vector"])
    nrm_node = nt.nodes.new("ShaderNodeNormalMap")
    nrm_node.uv_map = "UVMap"
    nrm_node.inputs["Strength"].default_value = normal_strength
    nt.links.new(tex_nrm.outputs["Color"], nrm_node.inputs["Color"])
    nt.links.new(nrm_node.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_solid_mat(name, srgb_col, metallic=0.0, roughness=0.5):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_rgba(*srgb_col)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


# ==============================================================================
#  MESH & BMESH HELPERS
# ==============================================================================

def new_empty(name, parent=None, loc=(0, 0, 0), rot_euler=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot_euler, 'XYZ')
    if parent is not None:
        obj.parent = parent
    return obj


def apply_box_uv(bm, scale=0.35):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = (co.x + 1.37) * scale, (co.y + 0.83) * scale
            elif ax >= ay and ax >= az:
                u_off = 0.41 if n.x >= 0 else 1.73
                u, v = (co.y + u_off) * scale, (co.z + 0.19) * scale
            else:
                u_off = 0.67 if n.y >= 0 else 1.91
                u, v = (co.x + u_off) * scale, (co.z + 0.29) * scale
            loop[uv_layer].uv = (u, v)


def finalize_bmesh_object(name, bm, mat, parent=None, loc=(0, 0, 0), smooth_angle_deg=35.0, uv_scale=0.35):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = Vector(loc)
    if parent is not None:
        obj.parent = parent
    if mat is not None:
        obj.data.materials.append(mat)

    if smooth_angle_deg is not None and smooth_angle_deg < 179.0:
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


def bm_add_torus_ring(bm, center, axis_vec, r_major, r_minor, segs_major=32, segs_minor=10, arc_start=0.0, arc_end=2.0 * math.pi):
    c = Vector(center)
    quat = Vector((0, 0, 1)).rotation_difference(Vector(axis_vec).normalized())
    rot = quat.to_matrix()
    closed = abs((arc_end - arc_start) - 2.0 * math.pi) < 1e-3
    n_u = segs_major if closed else segs_major + 1
    rings = []
    for i in range(n_u):
        u = arc_start + (arc_end - arc_start) * (i / segs_major)
        cu, su = math.cos(u), math.sin(u)
        ring = []
        for j in range(segs_minor):
            v = 2.0 * math.pi * j / segs_minor
            cv, sv = math.cos(v), math.sin(v)
            local = Vector(((r_major + r_minor * cv) * cu, (r_major + r_minor * cv) * su, r_minor * sv))
            ring.append(bm.verts.new(c + rot @ local))
        rings.append(ring)
    for i in range(segs_major):
        i2 = (i + 1) % n_u
        for j in range(segs_minor):
            j2 = (j + 1) % segs_minor
            bm.faces.new((rings[i][j], rings[i2][j], rings[i2][j2], rings[i][j2]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])


def bm_add_pipe_curve(bm, points, radius, segs=12):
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


def eval_cubic_bezier(p0, p1, p2, p3, n=24):
    v0, v1, v2, v3 = Vector(p0), Vector(p1), Vector(p2), Vector(p3)
    return [((1 - t) ** 3) * v0 + 3 * ((1 - t) ** 2) * t * v1 + 3 * (1 - t) * (t ** 2) * v2 + (t ** 3) * v3
            for t in (i / (n - 1) for i in range(n))]


def bm_add_uv_sphere(bm, center, radius, segs=24, rings=14, scale=(1, 1, 1)):
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    return bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=radius, matrix=mat)["verts"]


# ==============================================================================
#  1. MK 45 MOD 2 5-INCH/54-CALIBER NAVAL GUN — PASS 2
# ==============================================================================

def build_mk45():
    print("\n=== Building Mk 45 Mod 2 5-inch Naval Gun (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "mk45")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "mk45", target_rgb=(0.64, 0.67, 0.71), seed_base=1121, weathered=True)
    gm_paths = generate_gunmetal_pbr(tex_dir, "mk45", seed_base=1101)

    mat_paint = make_pbr_mat("Mk45_Paint", *paint_paths, normal_strength=0.45)
    mat_gm = make_pbr_mat("Mk45_Gunmetal", *gm_paths, normal_strength=0.45)
    # Authentic machined satin bronze/brass collar (less saturated yellow, ref1/ref4)
    mat_brass = make_solid_mat("Mk45_Brass", (0.66, 0.56, 0.28), metallic=0.84, roughness=0.32)
    mat_bore = make_solid_mat("Mk45_Bore", (0.03, 0.032, 0.036), metallic=0.65, roughness=0.48)
    mat_barrel_grey = make_solid_mat("Mk45_BarrelGrey", (0.74, 0.77, 0.80), metallic=0.34, roughness=0.34)
    mat_dark = make_solid_mat("Mk45_DarkTrim", (0.18, 0.19, 0.21), metallic=0.45, roughness=0.48)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    train = new_empty("MOUNT_Train", root, (0, 0, 0.44))
    elev = new_empty("MOUNT_Elev", train, (0, 0.44, 1.38))
    new_empty("MOUNT_Muzzle_01", elev, (0, 5.95, 0))

    # --- BASE: Flat-forward octagonal dark barbette (ZERO front center seam!) + circular slewing ring ---
    bm_base = bmesh.new()
    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.32), 1.38, 1.28, segs=8, rot_z_offset=math.pi / 8.0)
    bm_add_cyl(bm_base, (0, 0, 0.30), (0, 0, 0.45), 1.18, 1.16, segs=40)
    bm_add_torus_ring(bm_base, (0, 0, 0.34), (0, 0, 1), 1.19, 0.020, segs_major=40, segs_minor=10)
    finalize_bmesh_object("MOUNT_Base_Barbette", bm_base, mat_gm, base, smooth_angle_deg=30.0, uv_scale=0.35)

    # --- TRAIN: Authentic Flat-Crowned, Inward-Tapering Cast-Aluminum Mk 45 Mod 2 Gunhouse (ref1-ref4!) ---
    # Tall inward-tapering cheeks (widest near base Z=0.05..0.55, tapering steadily inward toward crisp flat roof Z=2.56!),
    # modest smooth rear overhang (NOT 45-deg egg undercut!), zero horizontal ridge artifacts!
    bm_hull = bmesh.new()

    sections = [
        (0.00, -1.16, 1.34, 1.22, 2.6),
        (0.18, -1.26, 1.32, 1.25, 2.7),
        (0.55, -1.46, 1.26, 1.24, 2.8),
        (1.05, -1.58, 1.16, 1.18, 2.8),
        (1.60, -1.56, 1.04, 1.09, 2.8),
        (2.08, -1.48, 0.90, 0.96, 2.8),
        (2.36, -1.40, 0.80, 0.84, 2.7),
        (2.50, -1.32, 0.70, 0.70, 2.6),
        (2.58, -1.22, 0.58, 0.56, 2.5),
    ]
    n_u = 56
    rings = []
    for (zl, yb, yf, xh, p_exp) in sections:
        yc = 0.5 * (yb + yf)
        yh = 0.5 * (yf - yb)
        ring = []
        for iu in range(n_u):
            a = 2.0 * math.pi * iu / n_u
            ca, sa = math.cos(a), math.sin(a)
            denom = (abs(ca) ** p_exp + abs(sa) ** p_exp) ** (1.0 / p_exp)
            nx, ny = ca / denom, sa / denom
            rear_taper = 1.0 - (0.14 * max(0.0, -ny) * min(1.0, zl / 2.2))
            ring.append(bm_hull.verts.new(Vector((nx * xh * rear_taper, yc + ny * yh, zl))))
        rings.append(ring)
    for iv in range(len(rings) - 1):
        for iu in range(n_u):
            iu2 = (iu + 1) % n_u
            bm_hull.faces.new((rings[iv][iu], rings[iv][iu2], rings[iv + 1][iu2], rings[iv + 1][iu]))
    bm_hull.faces.new(list(reversed(rings[0])))
    bm_hull.faces.new(rings[-1])

    hull_obj = finalize_bmesh_object("MOUNT_Train_Gunhouse", bm_hull, mat_paint, train, smooth_angle_deg=None, uv_scale=0.35)

    # Cleanly carve SMOOTH HORSESHOE/U-SHAPED gun slot hugging the cylindrical mantlet (R=0.72) flush!
    # Built as a single watertight extruded stadium-arch cutter (no self-intersecting shells!) on a watertight hull_obj!
    bm_cut = bmesh.new()
    arch_pts = []
    # Bottom horizontal edge at Z=0.84, vertical sides X=+-0.28 up to Z=1.86, smooth semicircular top arch to Z=2.14
    arch_pts.append((-0.28, 0.84))
    arch_pts.append((0.28, 0.84))
    for k in range(17):
        a = math.pi * (k / 16.0)
        arch_pts.append((0.28 * math.cos(a), 1.86 + 0.28 * math.sin(a)))
    y_back, y_front = 0.28, 1.65
    v_back = [bm_cut.verts.new(Vector((x, y_back, z))) for (x, z) in arch_pts]
    v_front = [bm_cut.verts.new(Vector((x, y_front, z))) for (x, z) in arch_pts]
    n_p = len(arch_pts)
    for k in range(n_p):
        k2 = (k + 1) % n_p
        bm_cut.faces.new((v_back[k], v_back[k2], v_front[k2], v_front[k]))
    bm_cut.faces.new(list(reversed(v_back)))
    bm_cut.faces.new(v_front)
    bmesh.ops.recalc_face_normals(bm_cut, faces=bm_cut.faces)
    cut_obj = finalize_bmesh_object("_tmp_mk45_cut", bm_cut, mat_paint, train, smooth_angle_deg=None)

    bmod = hull_obj.modifiers.new("CarveSlot", 'BOOLEAN')
    bmod.operation = 'DIFFERENCE'
    bmod.object = cut_obj
    bmod.solver = 'EXACT'
    deps = bpy.context.evaluated_depsgraph_get()
    eval_mesh = bpy.data.meshes.new_from_object(hull_obj.evaluated_get(deps))
    hull_obj.modifiers.remove(bmod)
    hull_obj.data = eval_mesh
    bpy.data.objects.remove(cut_obj, do_unlink=True)
    mod_es = hull_obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
    mod_es.split_angle = math.radians(44.0)
    mod_es.use_edge_angle = True

    # --- Turret Fittings (ZERO clipping doors, flush conformed ejection hatch!) ---
    bm_fit = bmesh.new()
    bm_dark = bmesh.new()

    # Dark inner slot housing backing
    bm_add_box(bm_dark, (0.0, 0.34, 1.38), (0.52, 0.34, 0.96))

    # Flush conformed lower-front bolted ejection hatch leaning BACK with front glacis (+glacis_a about +X, ref1/ref2!)
    glacis_a = math.atan2(1.34 - 1.24, 0.72)  # ~0.14 rad leaning back
    bm_add_box(bm_fit, (0.0, 1.285, 0.42), (0.72, 0.048, 0.56), rot_euler=(glacis_a, 0, 0), bevel=0.012)
    bm_add_box(bm_dark, (0.0, 1.310, 0.48), (0.28, 0.018, 0.055), rot_euler=(glacis_a, 0, 0))
    for bz in np.linspace(0.20, 0.64, 5):
        by = 1.31 - (bz - 0.18) * math.tan(glacis_a)
        for sx in (-0.32, 0.32):
            bm_add_cyl(bm_fit, (sx, by - 0.01, bz), (sx, by + 0.014, bz), 0.011, 0.011, segs=6)

    # Flush side access hatch dogging pocket (clean rectangular recess + paint latch bar, ZERO triangular artifact!)
    for sx_s in (-1.0, 1.0):
        flank_x = sx_s * 1.218
        bm_add_box(bm_dark, (flank_x, 0.32, 0.42), (0.022, 0.11, 0.085), bevel=0.004)
        bm_add_box(bm_fit, (flank_x + sx_s * 0.012, 0.32, 0.42), (0.014, 0.082, 0.020), bevel=0.003)

    # Clean recessed rear circular inspection/vent cap on rear wall (ref3)
    bm_add_cyl(bm_fit, (0.0, -1.53, 0.96), (0.0, -1.59, 0.96), 0.105, 0.095, segs=24)
    bm_add_cyl(bm_fit, (0.0, -1.58, 0.96), (0.0, -1.605, 0.96), 0.065, 0.060, segs=20)

    # Lower skirt drip flange
    bm_add_cyl(bm_fit, (0, 0.04, -0.01), (0, 0.04, 0.055), 1.21, 1.21, segs=40)

    finalize_bmesh_object("MOUNT_Train_Fittings", bm_fit, mat_paint, train, smooth_angle_deg=34.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Train_Trim", bm_dark, mat_dark, train, smooth_angle_deg=32.0)

    # --- ELEV: Mantlet drum + ribbed hinged circular exhaust cover + slim satin bronze ring + 5-inch barrel ---
    bm_el_gm = bmesh.new()
    bm_el_p = bmesh.new()
    bm_el_bar = bmesh.new()
    bm_el_brass = bmesh.new()
    bm_el_bore = bmesh.new()

    bm_add_cyl(bm_el_gm, (-0.27, 0.0, 0.0), (0.27, 0.0, 0.0), 0.72, 0.72, segs=40)
    # Detailed ribbed circular hinged exhaust/vent flap on mantlet above barrel (ref1/ref4!)
    bm_add_cyl(bm_el_p, (0.0, 0.56, 0.36), (0.0, 0.68, 0.42), 0.115, 0.108, segs=24)
    bm_add_box(bm_el_p, (0.0, 0.60, 0.48), (0.22, 0.06, 0.05), rot_euler=(-0.48, 0, 0), bevel=0.008)
    for rx_r in (-0.045, 0.0, 0.045):
        bm_add_box(bm_el_gm, (rx_r, 0.675, 0.415), (0.014, 0.025, 0.17), rot_euler=(-0.48, 0, 0))

    # Painted cylindrical breech sleeve + compact starboard recoil/sensor clamp block
    bm_add_cyl(bm_el_p, (0, 0.42, 0), (0, 1.06, 0), 0.178, 0.172, segs=32)
    bm_add_box(bm_el_p, (0.165, 0.86, -0.02), (0.10, 0.20, 0.21), bevel=0.010)

    # Slimmer, authentic machined bronze/brass retention collar with bolt detail (ref1/ref4!)
    bm_add_cyl(bm_el_brass, (0, 1.06, 0), (0, 1.155, 0), 0.174, 0.164, segs=32)
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0
        bm_add_cyl(bm_el_gm, (math.cos(a) * 0.166, 1.11, math.sin(a) * 0.166),
                   (math.cos(a) * 0.178, 1.11, math.sin(a) * 0.178), 0.008, 0.008, segs=6)

    # Dark-gunmetal stepped recuperator sleeve (Y=1.155..1.84)
    bm_add_cyl(bm_el_gm, (0, 1.155, 0), (0, 1.84, 0), 0.150, 0.138, segs=32)
    # Long smooth light-grey tapered 5-inch/54-caliber barrel (Y=1.84..5.54)
    bm_add_cyl(bm_el_bar, (0, 1.84, 0), (0, 5.54, 0), 0.120, 0.095, segs=32)
    # Crisp sharp-edged dark-gunmetal stepped muzzle collar with deep hollow 127mm bore (Y=5.52..5.95)
    bm_add_hollow_tube(bm_el_gm, (0, 5.52, 0), (0, 5.95, 0), 0.110, 0.065, segs=32, back_cap=False)
    bm_add_cyl(bm_el_bore, (0, 5.26, 0), (0, 5.58, 0), 0.064, 0.064, segs=20)

    finalize_bmesh_object("MOUNT_Elev_Mantlet", bm_el_gm, mat_gm, elev, smooth_angle_deg=34.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Elev_Breech", bm_el_p, mat_paint, elev, smooth_angle_deg=34.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Elev_Brass", bm_el_brass, mat_brass, elev, smooth_angle_deg=36.0)
    finalize_bmesh_object("MOUNT_Elev_Barrel", bm_el_bar, mat_barrel_grey, elev, smooth_angle_deg=36.0)
    finalize_bmesh_object("MOUNT_Elev_Bore", bm_el_bore, mat_bore, elev, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 0.44), 1.36, 1.18, segs=8, rot_z_offset=math.pi / 8.0)
    bm_add_box(bm_far, (0, -0.18, 1.72), (2.42, 2.86, 2.48), bevel=0.28, bevel_segs=1)
    bm_add_cyl(bm_far, (0, 0.85, 1.82), (0, 6.40, 1.82), 0.15, 0.095, segs=8)
    finalize_bmesh_object("MOUNT_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render("mk45", os.path.join(out_dir, "mk45.gltf"), elev_node=elev, elev_deg=34.0, radius=5.65, center=(0.0, 1.75, 1.50))


# ==============================================================================
#  2. MK 36 SRBOC 6-TUBE DECOY/CHAFF LAUNCHER — PASS 2
# ==============================================================================

def build_srboc():
    print("\n=== Building Mk 36 SRBOC 6-Tube Decoy Launcher (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "srboc")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "srboc", target_rgb=(0.56, 0.59, 0.63), seed_base=1221, weathered=True)
    gm_paths = generate_gunmetal_pbr(tex_dir, "srboc", seed_base=1201)

    mat_paint = make_pbr_mat("SRBOC_Paint", *paint_paths, normal_strength=0.45)
    # Distinct satin-metallic painted steel for launch tubes vs matte base (ref1/ref3!)
    mat_tube_steel = make_solid_mat("SRBOC_TubeSteel", (0.64, 0.67, 0.71), metallic=0.48, roughness=0.30)
    mat_gm = make_pbr_mat("SRBOC_Gunmetal", *gm_paths, normal_strength=0.45)
    mat_bore = make_solid_mat("SRBOC_Bore", (0.03, 0.032, 0.036), metallic=0.65, roughness=0.48)
    mat_can = make_solid_mat("SRBOC_Canister", (0.86, 0.87, 0.88), metallic=0.16, roughness=0.32)
    mat_brown = make_solid_mat("SRBOC_BrownCap", (0.44, 0.25, 0.17), metallic=0.05, roughness=0.50)
    mat_steel = make_solid_mat("SRBOC_Steel", (0.76, 0.78, 0.80), metallic=0.86, roughness=0.26)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)

    bm_base = bmesh.new()
    bm_tubes = bmesh.new()
    bm_gm = bmesh.new()
    bm_bore = bmesh.new()
    bm_stl = bmesh.new()

    # --- A. Open Flared Triangular Gusset Pedestal + Twin I-Beam Rails (ref1/ref3!) ---
    # Horizontal mounting deck plate at Z=0.29 (underside at Z=0.272)
    bm_add_box(bm_base, (0.0, 0.0, 0.29), (0.82, 1.24, 0.036), bevel=0.005)
    # Central recessed vertical steel spine box terminating cleanly BELOW top plate underside (Z=0.268 < 0.272!)
    bm_add_box(bm_base, (0.0, 0.0, 0.134), (0.36, 1.06, 0.268))
    # 5 OPEN flared triangular gusset fins along both port & starboard sides terminating cleanly at Z=0.268 (ZERO Z-fighting!)
    for wy in np.linspace(-0.54, 0.54, 5):
        for sx_s in (-1.0, 1.0):
            pts = [
                Vector((sx_s * 0.17, wy - 0.012, 0.0)),
                Vector((sx_s * 0.48, wy - 0.012, 0.0)),
                Vector((sx_s * 0.36, wy - 0.012, 0.268)),
                Vector((sx_s * 0.17, wy - 0.012, 0.268)),
                Vector((sx_s * 0.17, wy + 0.012, 0.0)),
                Vector((sx_s * 0.48, wy + 0.012, 0.0)),
                Vector((sx_s * 0.36, wy + 0.012, 0.268)),
                Vector((sx_s * 0.17, wy + 0.012, 0.268)),
            ]
            vs = [bm_base.verts.new(p) for p in pts]
            bm_base.faces.new((vs[0], vs[1], vs[2], vs[3]) if sx_s > 0 else (vs[3], vs[2], vs[1], vs[0]))
            bm_base.faces.new((vs[7], vs[6], vs[5], vs[4]) if sx_s > 0 else (vs[4], vs[5], vs[6], vs[7]))
            bm_base.faces.new((vs[1], vs[5], vs[6], vs[2]) if sx_s > 0 else (vs[2], vs[6], vs[5], vs[1]))

    # Twin longitudinal I-beam carriage rails (Z=0.31..0.44) + open cradle frame
    for sx in (-0.20, 0.20):
        bm_add_box(bm_base, (sx, 0.0, 0.375), (0.045, 1.22, 0.13), bevel=0.004)
        bm_add_box(bm_base, (sx, 0.0, 0.445), (0.14, 1.22, 0.024), bevel=0.003)

    # Detailed bolted rear firing-circuit junction box mounted square on rear bracket + firing cables!
    bm_add_box(bm_base, (0.0, -0.58, 0.39), (0.48, 0.09, 0.09), bevel=0.005)
    bm_add_box(bm_base, (0.0, -0.66, 0.41), (0.56, 0.11, 0.15), bevel=0.008)
    bm_add_box(bm_base, (0.0, -0.72, 0.41), (0.50, 0.024, 0.12), bevel=0.005)
    for bx in (-0.21, 0.0, 0.21):
        bm_add_cyl(bm_stl, (bx, -0.725, 0.45), (bx, -0.742, 0.45), 0.008, 0.008, segs=6)
        bm_add_cyl(bm_stl, (bx, -0.725, 0.37), (bx, -0.742, 0.37), 0.008, 0.008, segs=6)
    # Dark armored firing cables routed from rear junction box forward along I-beams to breech manifolds
    for sx in (-0.15, 0.15):
        c_pts = eval_cubic_bezier((sx, -0.61, 0.46), (sx, -0.50, 0.50), (sx, -0.36, 0.49), (sx, 0.36, 0.49), n=16)
        bm_add_pipe_curve(bm_gm, c_pts, 0.011, segs=8)

    # --- B. 6 Deep Hollow 130mm Launch Tubes Terminating Cleanly in Bolted Square Breech Flanges on Saddles! ---
    elev_rad = math.radians(45.0)
    axis_dir = Vector((0.0, math.cos(elev_rad), math.sin(elev_rad))).normalized()
    side_x = Vector((1.0, 0.0, 0.0))
    perp_u = side_x.cross(axis_dir).normalized()

    round_objs = []
    tube_idx = 1
    for tx in (-0.20, 0.20):
        for ty in (-0.36, 0.00, 0.36):
            # Tube terminates CLEANLY above the carriage rail at Z=0.52 inside a bolted square breech flange!
            p_breech = Vector((tx, ty, 0.52))
            p_muzzle = p_breech + axis_dir * 1.08
            p_inner = p_breech + axis_dir * 0.08

            # Canted cradle saddle bracket under breech flange connecting solidly to I-beam top (Z=0.455)
            bm_add_box(bm_base, (tx, ty - 0.02, 0.485), (0.20, 0.22, 0.065), bevel=0.005)
            # Bolted square breech flange plate strictly PERPENDICULAR to tube axis (rot_euler=(-45 deg, 0, 0), ZERO floating bolts!)
            bm_add_box(bm_tubes, p_breech + axis_dir * 0.02, (0.23, 0.23, 0.040), rot_euler=(elev_rad - math.pi * 0.5, 0, 0), bevel=0.006)
            for cx_b in (-0.085, 0.085):
                for cy_b in (-0.085, 0.085):
                    bp = p_breech + axis_dir * 0.040 + side_x * cx_b + perp_u * cy_b
                    bm_add_cyl(bm_stl, bp, bp + axis_dir * 0.016, 0.009, 0.009, segs=6)

            # Genuinely deep hollow cylindrical steel launch tube (R_out=0.086, R_in=0.072)
            bm_add_hollow_tube(bm_tubes, p_breech, p_muzzle, 0.086, 0.072, segs=28, back_cap=True)
            bm_add_hollow_tube(bm_bore, p_inner, p_muzzle - axis_dir * 0.015, 0.0715, 0.0695, segs=22, back_cap=True)

            # 4 crisp full-length longitudinal stiffening ribs stopping cleanly AT the breech flange (NO breech overhang!)
            for ang_r in (0, 90, 180, 270):
                ar = math.radians(ang_r)
                r_vec = (side_x * math.cos(ar) + perp_u * math.sin(ar)) * 0.088
                bm_add_cyl(bm_tubes, p_breech + axis_dir * 0.055 + r_vec, p_muzzle - axis_dir * 0.045 + r_vec, 0.011, 0.011, segs=8)

            # Sleek, low-profile dark-gunmetal flanged muzzle clamping collar + silver side latch clips (ref1/ref3!)
            bm_add_hollow_tube(bm_gm, p_muzzle - axis_dir * 0.042, p_muzzle + axis_dir * 0.008, 0.106, 0.073, segs=28, back_cap=False)
            bm_add_hollow_tube(bm_gm, p_muzzle - axis_dir * 0.025, p_muzzle - axis_dir * 0.005, 0.114, 0.104, segs=28, back_cap=False)
            for s_clip in (-1.0, 1.0):
                cp = p_muzzle - axis_dir * 0.020 + side_x * (s_clip * 0.108)
                bm_add_box(bm_stl, cp, (0.018, 0.032, 0.024), rot_euler=(elev_rad - math.pi * 0.5, 0, 0), bevel=0.003)

            # --- C. Authentic Mk 214/216 Decoy Canister (MOUNT_Round_1..6, ChaffLauncher.cs!) ---
            # Single brown band + white stepped collar + brown cap with flat edge-to-edge twist bar (NO center peg!)
            p_round_origin = p_breech + axis_dir * 0.68
            r_empty = new_empty(f"MOUNT_Round_{tube_idx}", base, p_round_origin)
            bm_r_can = bmesh.new()
            bm_r_brn = bmesh.new()
            bm_r_stl = bmesh.new()

            p_r0 = -axis_dir * 0.54
            p_r1 = axis_dir * 0.84
            bm_add_cyl(bm_r_stl, p_r0, p_r0 + axis_dir * 0.12, 0.068, 0.068, segs=24)
            # Clean silver-white canister body
            bm_add_cyl(bm_r_can, p_r0 + axis_dir * 0.12, p_r1 - axis_dir * 0.13, 0.068, 0.068, segs=24)
            # Single brown identification band (ref1/ref3!)
            bm_add_cyl(bm_r_brn, p_r1 - axis_dir * 0.13, p_r1 - axis_dir * 0.055, 0.0695, 0.0695, segs=24)
            # Clean white stepped collar directly below brown cap
            bm_add_cyl(bm_r_can, p_r1 - axis_dir * 0.055, p_r1 - axis_dir * 0.012, 0.071, 0.071, segs=24)
            # Low-profile brown end-cap with flat edge-to-edge twist-bar rib across face (perpendicular to tube!)
            bm_add_cyl(bm_r_brn, p_r1 - axis_dir * 0.012, p_r1 + axis_dir * 0.018, 0.072, 0.068, segs=24)
            bm_add_box(bm_r_brn, p_r1 + axis_dir * 0.022, (0.018, 0.126, 0.020), rot_euler=(elev_rad - math.pi * 0.5, 0, 0), bevel=0.004)

            o1 = finalize_bmesh_object(f"MOUNT_Round_{tube_idx}_Body", bm_r_can, mat_can, r_empty, smooth_angle_deg=35.0)
            o2 = finalize_bmesh_object(f"MOUNT_Round_{tube_idx}_Cap", bm_r_brn, mat_brown, r_empty, smooth_angle_deg=35.0)
            o3 = finalize_bmesh_object(f"MOUNT_Round_{tube_idx}_Base", bm_r_stl, mat_steel, r_empty, smooth_angle_deg=35.0)
            round_objs.append((r_empty, [o1, o2, o3]))

            new_empty(f"MOUNT_Muzzle_{tube_idx}", base, p_muzzle + axis_dir * 0.52)
            tube_idx += 1

    finalize_bmesh_object("MOUNT_Base_Foundation", bm_base, mat_paint, base, smooth_angle_deg=34.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Base_Tubes", bm_tubes, mat_tube_steel, base, smooth_angle_deg=36.0)
    finalize_bmesh_object("MOUNT_Base_Rings", bm_gm, mat_gm, base, smooth_angle_deg=32.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Base_Bores", bm_bore, mat_bore, base, smooth_angle_deg=30.0)
    finalize_bmesh_object("MOUNT_Base_Steel", bm_stl, mat_steel, base, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_box(bm_far, (0, 0, 0.22), (0.84, 1.24, 0.44))
    bm_add_box(bm_far, (0, 0.48, 1.04), (0.64, 1.28, 0.62), rot_euler=(elev_rad, 0, 0))
    finalize_bmesh_object("MOUNT_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "srboc", os.path.join(out_dir, "srboc.gltf"),
        radius=2.65, center=(0.0, 0.30, 0.92),
        srboc_rounds=round_objs
    )


# ==============================================================================
#  3. MK 32 MOD 15 SVTT TRIPLE 324mm TORPEDO LAUNCHER — PASS 2
# ==============================================================================

def build_svtt():
    print("\n=== Building Mk 32 Mod 15 SVTT Triple Torpedo Launcher (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "svtt")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "svtt", target_rgb=(0.56, 0.59, 0.63), seed_base=1321, weathered=True)
    gm_paths = generate_gunmetal_pbr(tex_dir, "svtt", seed_base=1301)

    mat_paint = make_pbr_mat("SVTT_Paint", *paint_paths, normal_strength=0.48)
    mat_gm = make_pbr_mat("SVTT_Gunmetal", *gm_paths, normal_strength=0.45)
    mat_bore = make_solid_mat("SVTT_Bore", (0.02, 0.022, 0.025), metallic=0.60, roughness=0.52)
    mat_rubber = make_solid_mat("SVTT_Rubber", (0.14, 0.145, 0.155), metallic=0.05, roughness=0.72)
    mat_steel = make_solid_mat("SVTT_Steel", (0.68, 0.71, 0.74), metallic=0.82, roughness=0.30)
    mat_red = make_solid_mat("SVTT_RedLatch", (0.72, 0.14, 0.12), metallic=0.12, roughness=0.38)
    mat_dial = make_solid_mat("SVTT_GaugeDial", (0.90, 0.90, 0.88), metallic=0.0, roughness=0.22)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    train = new_empty("MOUNT_Train", root, (0, 0, 0.54))

    # --- A. Squat 16-Rib Flared Conical Pedestal + Stepped Bearing Race (ref1/ref5!) ---
    bm_base = bmesh.new()
    bm_base_hw = bmesh.new()

    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.042), 0.59, 0.58, segs=48)
    bm_add_cyl(bm_base, (0, 0, 0.042), (0, 0, 0.48), 0.52, 0.43, segs=48)
    bm_add_cyl(bm_base, (0, 0, 0.46), (0, 0, 0.515), 0.470, 0.465, segs=48)
    # Stepped sub-collar bearing race (ref1/ref5!)
    bm_add_cyl(bm_base_hw, (0, 0, 0.515), (0, 0, 0.550), 0.445, 0.445, segs=48)

    for i in range(16):
        a = 2.0 * math.pi * i / 16.0
        ca, sa = math.cos(a), math.sin(a)
        hw = 0.012
        tx, ty = -sa * hw, ca * hw
        pts = [
            Vector((ca * 0.44 + tx, sa * 0.44 + ty, 0.040)),
            Vector((ca * 0.575 + tx, sa * 0.575 + ty, 0.040)),
            Vector((ca * 0.455 + tx, sa * 0.455 + ty, 0.465)),
            Vector((ca * 0.38 + tx, sa * 0.38 + ty, 0.465)),
            Vector((ca * 0.44 - tx, sa * 0.44 - ty, 0.040)),
            Vector((ca * 0.575 - tx, sa * 0.575 - ty, 0.040)),
            Vector((ca * 0.455 - tx, sa * 0.455 - ty, 0.465)),
            Vector((ca * 0.38 - tx, sa * 0.38 - ty, 0.465)),
        ]
        vs = [bm_base.verts.new(p) for p in pts]
        bm_base.faces.new((vs[0], vs[1], vs[2], vs[3]))
        bm_base.faces.new((vs[7], vs[6], vs[5], vs[4]))
        bm_base.faces.new((vs[1], vs[5], vs[6], vs[2]))
        bm_base.faces.new((vs[3], vs[2], vs[6], vs[7]))
        bm_base.faces.new((vs[0], vs[4], vs[5], vs[1]))
        ba = a + math.pi / 16.0
        bm_add_cyl(bm_base_hw, (math.cos(ba) * 0.555, math.sin(ba) * 0.555, 0.040), (math.cos(ba) * 0.555, math.sin(ba) * 0.555, 0.058), 0.011, 0.011, segs=6)

    finalize_bmesh_object("MOUNT_Base_Pedestal", bm_base, mat_paint, base, smooth_angle_deg=26.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Base_Bolts", bm_base_hw, mat_steel, base, smooth_angle_deg=32.0)

    # --- B. Rotating Azimuth Turntable + 3 Deep-Bore 324mm Tubes ---
    bm_tr = bmesh.new()
    bm_gm = bmesh.new()
    bm_bore = bmesh.new()
    bm_rub = bmesh.new()
    bm_stl = bmesh.new()
    bm_red = bmesh.new()
    bm_dial = bmesh.new()

    # Stepped cylindrical azimuth turntable with short sub-collar vertical gussets (ref1/ref5!)
    bm_add_cyl(bm_tr, (0, 0, 0.0), (0, 0, 0.055), 0.485, 0.485, segs=40)
    bm_add_cyl(bm_tr, (0, 0, 0.055), (0, 0, 0.28), 0.465, 0.465, segs=40)
    for i in range(12):
        a = 2.0 * math.pi * i / 12.0
        bm_add_box(bm_tr, (math.cos(a) * 0.468, math.sin(a) * 0.468, 0.032), (0.045, 0.018, 0.055), rot_euler=(0, 0, a))
    # Bolted side junction box on starboard turntable flank
    bm_add_box(bm_tr, (0.48, 0.0, 0.14), (0.14, 0.48, 0.21), bevel=0.012)
    bm_add_box(bm_tr, (0.55, 0.0, 0.14), (0.028, 0.40, 0.15), bevel=0.006)
    hose_pts = eval_cubic_bezier((0.0, -0.44, 0.14), (0.0, -0.86, 0.12), (0.0, -1.06, 0.32), (0.0, -1.10, 0.56), n=20)
    bm_add_pipe_curve(bm_rub, hose_pts, 0.034, segs=12)

    # Cradle crossbeams & center struts cleanly sized BELOW inner bore bottoms (0.340 < 0.352, 0.715 < 0.732 -> ZERO bore floor clipping!)
    for cy in (-0.42, 0.0, 0.42):
        bm_add_box(bm_tr, (0.0, cy, 0.295), (0.82, 0.10, 0.090), bevel=0.010)
        bm_add_box(bm_tr, (0.0, cy, 0.525), (0.20, 0.10, 0.380), bevel=0.010)

    Y_BREECH = -1.62
    Y_MUZZLE = 1.62
    R_OUT = 0.205
    R_IN = 0.168
    TUBES = [(-0.315, 0.52), (0.315, 0.52), (0.0, 0.90)]  # Port-lower, Stbd-lower, Top-center

    cover_pivots = []
    for idx, (tx, tz) in enumerate(TUBES):
        # 1. Real hollow 324mm cylindrical torpedo tube!
        bm_add_hollow_tube(bm_tr, (tx, Y_BREECH, tz), (tx, Y_MUZZLE, tz), R_OUT, R_IN, segs=36, back_cap=True)
        # Deep PITCH-BLACK inner bore liner + dark interior back bulkhead at Y_BREECH + 0.22 (ZERO light-grey dome leak!)
        bm_add_hollow_tube(bm_bore, (tx, Y_BREECH + 0.22, tz), (tx, Y_MUZZLE - 0.015, tz), R_IN - 0.002, R_IN - 0.008, segs=24, back_cap=True)
        bm_add_cyl(bm_bore, (tx, Y_BREECH + 0.20, tz), (tx, Y_BREECH + 0.26, tz), R_IN - 0.002, R_IN - 0.002, segs=24)

        bm_add_hollow_tube(bm_tr, (tx, Y_MUZZLE - 0.07, tz), (tx, Y_MUZZLE, tz), R_OUT + 0.016, R_IN, segs=36, back_cap=False)
        bm_add_box(bm_gm, (tx + (R_OUT + 0.018) * (1 if tx >= 0 else -1), Y_MUZZLE - 0.12, tz), (0.028, 0.22, 0.034), bevel=0.004)

        # Raised metallic rivet bosses along tube barrel (ref5!)
        for ang_d in (35, 145, 215, 325):
            ar = math.radians(ang_d)
            rx, rz = math.cos(ar) * (R_OUT + 0.003), math.sin(ar) * (R_OUT + 0.003)
            for ry in np.linspace(Y_BREECH + 0.28, Y_MUZZLE - 0.22, 12):
                bm_add_uv_sphere(bm_stl, (tx + rx, ry, tz + rz), 0.0085, segs=6, rings=4)

        # 2. Rear Breech Dome (-Y = -1.62m) with long blended cast stiffening ribs + recessed lower pocket + compact gauge!
        bm_add_cyl(bm_tr, (tx, Y_BREECH - 0.06, tz), (tx, Y_BREECH + 0.04, tz), R_OUT + 0.022, R_OUT + 0.022, segs=36)
        bm_add_uv_sphere(bm_tr, (tx, Y_BREECH - 0.05, tz), R_OUT + 0.005, segs=28, rings=14, scale=(1.0, 0.85, 1.0))
        # 4 longer, seamlessly cast radial stiffening ribs around center boss (ref1!)
        for a_d in (45, 135, 225, 315):
            ar = math.radians(a_d)
            lx, lz = tx + math.cos(ar) * 0.105, tz + math.sin(ar) * 0.105
            bm_add_box(bm_tr, (lx, Y_BREECH - 0.165, lz), (0.026, 0.055, 0.095), rot_euler=(0, ar, 0), bevel=0.008)
        bm_add_uv_sphere(bm_gm, (tx, Y_BREECH - 0.215, tz + 0.02), 0.028, segs=14, rings=8)
        # Breech door T-handle locking bar + side hinge knuckle (breaks up simple dome face!)
        bm_add_cyl(bm_stl, (tx - 0.075, Y_BREECH - 0.228, tz + 0.02), (tx + 0.075, Y_BREECH - 0.228, tz + 0.02), 0.010, 0.010, segs=10)
        bm_add_box(bm_gm, (tx + (R_OUT + 0.010), Y_BREECH - 0.05, tz), (0.036, 0.065, 0.085), bevel=0.005)
        # Recessed lower latch pocket framed in body paint (NOT a protruding black bar!)
        bm_add_box(bm_tr, (tx, Y_BREECH - 0.172, tz - 0.115), (0.125, 0.036, 0.052), bevel=0.006)
        bm_add_box(bm_bore, (tx, Y_BREECH - 0.188, tz - 0.115), (0.095, 0.014, 0.032))

        # Compact upper pressure gauge with tight protective U-frame hoop (ref1/ref4!)
        gx, gy, gz = tx, Y_BREECH - 0.11, tz + 0.232
        bm_add_cyl(bm_gm, (gx, gy, gz), (gx, gy + 0.085, gz), 0.046, 0.046, segs=22)
        bm_add_cyl(bm_dial, (gx, gy - 0.004, gz), (gx, gy + 0.004, gz), 0.038, 0.038, segs=22)
        bm_add_cyl(bm_red, (gx, gy - 0.007, gz), (gx + 0.020, gy - 0.007, gz + 0.018), 0.003, 0.002, segs=6)
        bm_add_pipe_curve(bm_gm, [
            (gx - 0.062, gy + 0.035, gz - 0.035),
            (gx - 0.065, gy + 0.035, gz + 0.068),
            (gx + 0.065, gy + 0.035, gz + 0.068),
            (gx + 0.062, gy + 0.035, gz - 0.035),
        ], 0.009, segs=8)

        # 3. Cast-Aluminum Beveled Firing & Valve Boxes with Side Hinges, Red Safety Lever & Clamped Hoses (ref4/ref5!)
        # Rear firing box with stepped beveled lid + side hinges + angled red safety latch lever
        bm_add_box(bm_tr, (tx, Y_BREECH + 0.44, tz + 0.228), (0.23, 0.34, 0.105), bevel=0.018)
        bm_add_box(bm_tr, (tx, Y_BREECH + 0.44, tz + 0.282), (0.25, 0.36, 0.028), bevel=0.010)
        for dy_h in (-0.10, 0.10):
            bm_add_cyl(bm_gm, (tx - 0.125, Y_BREECH + 0.44 + dy_h, tz + 0.275), (tx - 0.125, Y_BREECH + 0.44 + dy_h + 0.03, tz + 0.275), 0.012, 0.012, segs=8)
        bm_add_cyl(bm_red, (tx + 0.125, Y_BREECH + 0.38, tz + 0.225), (tx + 0.145, Y_BREECH + 0.36, tz + 0.285), 0.009, 0.007, segs=8)

        # Forward valve block with beveled cast lid + dual vertical clamping yokes & star-wheel T-knobs
        bm_add_box(bm_tr, (tx, Y_BREECH + 0.94, tz + 0.222), (0.23, 0.40, 0.095), bevel=0.016)
        bm_add_box(bm_tr, (tx, Y_BREECH + 0.94, tz + 0.272), (0.245, 0.415, 0.024), bevel=0.008)
        for dy_v in (-0.11, 0.11):
            bm_add_box(bm_tr, (tx, Y_BREECH + 0.94 + dy_v, tz + 0.285), (0.26, 0.048, 0.045), bevel=0.006)
            bm_add_cyl(bm_gm, (tx, Y_BREECH + 0.94 + dy_v, tz + 0.305), (tx, Y_BREECH + 0.94 + dy_v, tz + 0.355), 0.015, 0.014, segs=12)
            bm_add_cyl(bm_stl, (tx, Y_BREECH + 0.94 + dy_v, tz + 0.352), (tx, Y_BREECH + 0.94 + dy_v, tz + 0.368), 0.032, 0.030, segs=6)

        # Tightly clamped black armored conduit hugging the tube wall (with 2 metal tube clamps, ZERO floating!)
        loom = eval_cubic_bezier((tx - 0.115, Y_BREECH + 0.56, tz + 0.215), (tx - 0.195, Y_BREECH + 0.78, tz + 0.165),
                                 (tx - 0.195, Y_BREECH + 1.06, tz + 0.155), (tx - 0.120, Y_BREECH + 1.12, tz + 0.205), n=16)
        bm_add_pipe_curve(bm_rub, loom, 0.012, segs=8)
        for cp in (loom[5], loom[10]):
            bm_add_box(bm_gm, cp, (0.030, 0.032, 0.030), bevel=0.004)

        # 4. Openable Hinged Forward Muzzle Doors (MOUNT_Cover_1..3):
        # Top tube (idx=2) hinges at +Z (swings cleanly UPWARD, zero lower-tube collision!);
        # Lower tubes (idx=0, 1) hinge on outer flanks (±X) swinging cleanly outward!
        if idx == 2:
            cov_empty = new_empty(f"MOUNT_Cover_{idx + 1}", train, (tx, Y_MUZZLE, tz + R_OUT + 0.022))
            cov_empty["open_deg"] = -135.0  # Swings cleanly UPWARD (+45 deg above tube roof, zero collar clipping!)
            bm_cov = bmesh.new()
            bm_cov_gm = bmesh.new()
            dz_c = -(R_OUT + 0.022)
            bm_add_cyl(bm_cov, (0.0, 0.0, dz_c), (0.0, 0.040, dz_c), R_OUT + 0.008, R_OUT - 0.015, segs=32)
            bm_add_uv_sphere(bm_cov, (0.0, 0.030, dz_c), R_OUT - 0.018, segs=24, rings=10, scale=(1.0, 0.26, 1.0))
            bm_add_cyl(bm_cov_gm, (-0.08, -0.01, 0.0), (0.08, -0.01, 0.0), 0.017, 0.017, segs=12)
            finalize_bmesh_object(f"MOUNT_Cover_{idx + 1}_Door", bm_cov, mat_paint, cov_empty, smooth_angle_deg=34.0, uv_scale=0.35)
            finalize_bmesh_object(f"MOUNT_Cover_{idx + 1}_Hinge", bm_cov_gm, mat_gm, cov_empty, smooth_angle_deg=32.0)
            cover_pivots.append((cov_empty, 'X', -135.0))
        else:
            hinge_side = -1.0 if idx == 0 else 1.0
            hx = tx + hinge_side * (R_OUT + 0.015)
            cov_empty = new_empty(f"MOUNT_Cover_{idx + 1}", train, (hx, Y_MUZZLE, tz))
            cov_empty["open_deg"] = 105.0 * (-hinge_side)
            bm_cov = bmesh.new()
            bm_cov_gm = bmesh.new()
            dx_c = -hinge_side * (R_OUT + 0.015)
            bm_add_cyl(bm_cov, (dx_c, 0.0, 0.0), (dx_c, 0.040, 0.0), R_OUT + 0.008, R_OUT - 0.015, segs=32)
            bm_add_uv_sphere(bm_cov, (dx_c, 0.030, 0.0), R_OUT - 0.018, segs=24, rings=10, scale=(1.0, 0.26, 1.0))
            bm_add_cyl(bm_cov_gm, (0.0, -0.01, -0.08), (0.0, -0.01, 0.08), 0.017, 0.017, segs=12)
            finalize_bmesh_object(f"MOUNT_Cover_{idx + 1}_Door", bm_cov, mat_paint, cov_empty, smooth_angle_deg=34.0, uv_scale=0.35)
            finalize_bmesh_object(f"MOUNT_Cover_{idx + 1}_Hinge", bm_cov_gm, mat_gm, cov_empty, smooth_angle_deg=32.0)
            cover_pivots.append((cov_empty, 'Z', 105.0 * (-hinge_side)))

        new_empty(f"MOUNT_Muzzle_{idx + 1}", train, (tx, Y_MUZZLE + 0.06, tz))

    # --- C. Centered Vertical Manual Breech Locking Lever + Pivot Collar & Rubber Grip ---
    bm_add_box(bm_tr, (0.0, Y_BREECH - 0.14, 0.56), (0.082, 0.075, 0.34), bevel=0.010)
    bm_add_cyl(bm_gm, (0.0, Y_BREECH - 0.16, 0.39), (0.0, Y_BREECH - 0.19, 0.39), 0.028, 0.028, segs=14)
    bm_add_cyl(bm_stl, (0.0, Y_BREECH - 0.18, 0.39), (0.0, Y_BREECH - 0.25, 0.31), 0.014, 0.013, segs=12)
    bm_add_cyl(bm_rub, (0.0, Y_BREECH - 0.245, 0.315), (0.0, Y_BREECH - 0.30, 0.255), 0.020, 0.019, segs=12)

    # --- D. Contoured Starboard Clamp Saddle & Twin Diagonal Strap Ribs (NOT a billboard slab, ref1/ref2!) ---
    plate_c = Vector((0.33, 0.10, 0.77))
    plate_rot = (0.0, math.radians(-40.0), 0.0)
    bm_add_box(bm_tr, plate_c, (0.032, 0.54, 0.34), rot_euler=plate_rot, bevel=0.008)
    pm = Matrix.Translation(plate_c) @ Euler(plate_rot, 'XYZ').to_matrix().to_4x4()
    # Twin contoured diagonal strap ribs tying upper & lower-stbd tubes cleanly together (ref1/ref2!)
    for sy_r in (-0.23, 0.23):
        bm_add_box(bm_tr, pm @ Vector((-0.015, sy_r, 0.0)), (0.065, 0.042, 0.44), rot_euler=plate_rot, bevel=0.006)
    # 6 compact realistic star-wheel locking knobs
    for ky in (-0.17, 0.0, 0.17):
        for kz in (-0.09, 0.09):
            p0 = pm @ Vector((0.016, ky, kz))
            p1 = pm @ Vector((0.044, ky, kz))
            bm_add_cyl(bm_stl, p0, p1, 0.017, 0.016, segs=6)
    # Compact body-colored grab handles
    for hy in (-0.23, 0.23):
        bm_add_pipe_curve(bm_tr, [
            pm @ Vector((0.012, hy, -0.11)),
            pm @ Vector((0.052, hy, -0.11)),
            pm @ Vector((0.052, hy, 0.11)),
            pm @ Vector((0.012, hy, 0.11)),
        ], 0.008, segs=8)
    # 3 tightly routed hoses into rear valve boxes
    for hz in (-0.08, 0.0, 0.08):
        hp = eval_cubic_bezier(
            pm @ Vector((0.0, -0.27, hz)),
            pm @ Vector((0.02, -0.44, hz)),
            Vector((0.30, -0.48, 0.74 + hz * 0.5)),
            Vector((0.26, -0.62, 0.75 + hz * 0.4)),
            n=14
        )
        bm_add_pipe_curve(bm_rub, hp, 0.013, segs=8)

    finalize_bmesh_object("MOUNT_Train_Tubes", bm_tr, mat_paint, train, smooth_angle_deg=36.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Train_Trim", bm_gm, mat_gm, train, smooth_angle_deg=32.0, uv_scale=0.35)
    finalize_bmesh_object("MOUNT_Train_Bores", bm_bore, mat_bore, train, smooth_angle_deg=30.0)
    finalize_bmesh_object("MOUNT_Train_Hoses", bm_rub, mat_rubber, train, smooth_angle_deg=35.0)
    finalize_bmesh_object("MOUNT_Train_Steel", bm_stl, mat_steel, train, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Train_Red", bm_red, mat_red, train, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Train_Dials", bm_dial, mat_dial, train, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 0.54), 0.58, 0.44, segs=10)
    bm_add_cyl(bm_far, (0, 0, 0.54), (0, 0, 0.82), 0.47, 0.47, segs=10)
    for tx, tz in TUBES:
        bm_add_cyl(bm_far, (tx, Y_BREECH - 0.12, tz + 0.54), (tx, Y_MUZZLE + 0.04, tz + 0.54), R_OUT, R_OUT, segs=10)
    finalize_bmesh_object("MOUNT_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "svtt", os.path.join(out_dir, "svtt.gltf"),
        radius=3.55, center=(0.0, 0.0, 1.00),
        svtt_covers=cover_pivots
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

    uv2 = nt.nodes.new("ShaderNodeUVMap")
    uv2.uv_map = "UV2"
    ao_node = nt.nodes.new("ShaderNodeTexImage")
    ao_node.name = "AO_BAKE"
    ao_node.image = ao_img
    nt.links.new(uv2.outputs["UV"], ao_node.inputs["Vector"])

    sep2 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(ao_node.outputs["Color"], sep2.inputs["Color"])

    grp = bpy.data.node_groups.get("glTF Material Output")
    if grp is None:
        grp = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        grp.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    gltf_occ = nt.nodes.new("ShaderNodeGroup")
    gltf_occ.node_tree = grp
    nt.links.new(sep2.outputs["Red"], gltf_occ.inputs["Occlusion"])
    nt.nodes.active = ao_node


def bake_uv2_ao(tex_dir, prefix, ao_size=1024, samples=32, distance=1.6):
    meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far") and len(o.data.polygons) > 0]
    if not meshes:
        return None

    ao_path = os.path.join(tex_dir, f"{prefix}_ao.png")
    ao_img = bpy.data.images.new(f"{prefix}_ao", width=ao_size, height=ao_size)
    ao_img.colorspace_settings.name = 'Non-Color'
    ao_img.generated_color = (1.0, 1.0, 1.0, 1.0)

    wired = set()
    for ob in meshes:
        for mat in ob.data.materials:
            if mat is not None and mat not in wired:
                wire_uv2_ao_to_material(mat, ao_img)
                wired.add(mat)

    for ob in meshes:
        me = ob.data
        if "UVMap" not in me.uv_layers:
            me.uv_layers.new(name="UVMap")
        if "UV2" not in me.uv_layers:
            me.uv_layers.new(name="UV2")
        me.uv_layers.active = me.uv_layers["UV2"]

    bpy.ops.object.select_all(action='DESELECT')
    for ob in meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(52.0), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.002, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    for ob in meshes:
        ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]
        ob.data.uv_layers["UVMap"].active_render = True

    far_objs = [o for o in bpy.data.objects if o.name.endswith("_Far")]
    for f in far_objs:
        f.hide_render = True
        f.hide_viewport = True

    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = samples
    sc.cycles.use_denoising = False
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for dt in ('OPTIX', 'CUDA', 'HIP'):
            try:
                prefs.compute_device_type = dt
                prefs.get_devices()
                if any(d.type == dt for d in prefs.devices):
                    for d in prefs.devices:
                        d.use = (d.type == dt)
                    sc.cycles.device = 'GPU'
                    break
            except TypeError:
                pass
    except Exception:
        pass

    sc.world = sc.world or bpy.data.worlds.new("BakeWorld")
    sc.world.light_settings.distance = distance
    sc.render.bake.margin = 4

    bpy.ops.object.select_all(action='DESELECT')
    for ob in meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=4)

    px = np.array(ao_img.pixels[:], dtype=np.float32).reshape(-1, 4)
    px[:, :3] = 0.34 + 0.66 * px[:, :3]
    ao_img.pixels.foreach_set(px.ravel())
    ao_img.update()
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()
    print(f"  Baked 3D UV2 AO ({ao_size}x{ao_size}, {samples} spp) -> {ao_path}")

    for f in far_objs:
        f.hide_viewport = False
        f.hide_render = False
    return ao_img


def preview_multiply_ao_in_eevee(ao_img, factor=0.55):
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
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = factor
        bc_in = bsdf.inputs["Base Color"]
        if bc_in.is_linked:
            src_sock = bc_in.links[0].from_socket
            nt.links.remove(bc_in.links[0])
            nt.links.new(src_sock, mix.inputs[6])
        else:
            mix.inputs[6].default_value = tuple(bc_in.default_value)
        nt.links.new(ao_node.outputs["Color"], mix.inputs[7])
        nt.links.new(mix.outputs[2], bc_in)


def export_and_render(prefix, gltf_path, elev_node=None, elev_deg=30.0, radius=3.5, center=(0, 0, 1.0),
                      srboc_rounds=None, svtt_covers=None):
    os.makedirs(os.path.dirname(gltf_path), exist_ok=True)
    tex_dir = os.path.join(os.path.dirname(gltf_path), "textures")
    ao_img = bake_uv2_ao(tex_dir, prefix, ao_size=1024, samples=32)

    deps = bpy.context.evaluated_depsgraph_get()
    tri_main, tri_far = 0, 0
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            ev = obj.evaluated_get(deps)
            m = ev.to_mesh()
            m.calc_loop_triangles()
            if obj.name.endswith("_Far"):
                tri_far += len(m.loop_triangles)
            else:
                tri_main += len(m.loop_triangles)
            ev.to_mesh_clear()
    print(f"  Exporting {gltf_path} — LOD0: {tri_main:,} tris | Far LOD: {tri_far:,} tris")

    bpy.ops.export_scene.gltf(
        filepath=gltf_path,
        export_format='GLTF_SEPARATE',
        export_texcoords=True,
        export_normals=True,
        export_materials='EXPORT',
        export_apply=True,
        export_yup=True,
        export_extras=True,
        export_texture_dir='textures',
    )

    preview_multiply_ao_in_eevee(ao_img, factor=0.55)

    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 900
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Base Contrast'
    scene.view_settings.exposure = 0.14

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.20, 0.22, 0.26, 1.0)
    bg.inputs["Strength"].default_value = 1.15

    for name, ltype, loc, rot_deg, energy, col, sz in [
        ("KeySun", 'SUN', (6, 8, 10), (50, 0, -145), 3.4, (1.0, 0.99, 0.97), 3.0),
        ("FillSky", 'AREA', (-6, 5, 5), (60, 0, -45), 220.0, (0.82, 0.90, 1.0), 7.5),
        ("SideFill", 'AREA', (7, 0, 3), (78, 0, 90), 180.0, (0.88, 0.92, 0.98), 6.5),
        ("RimLight", 'AREA', (3, -7, 4), (72, 0, 20), 155.0, (0.96, 0.97, 1.0), 6.0),
    ]:
        ld = bpy.data.lights.new(name, type=ltype)
        ld.energy, ld.color = energy, col
        if ltype == 'AREA':
            ld.size = sz
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = Euler([math.radians(a) for a in rot_deg], 'XYZ')

    for f in [o for o in bpy.data.objects if o.name.endswith("_Far")]:
        f.hide_render = True

    cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    def aim(eye, target, ortho=False, ortho_scale=3.0, lens=50.0):
        cam.location = Vector(eye)
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.type = 'ORTHO' if ortho else 'PERSP'
        if ortho:
            cam.data.ortho_scale = ortho_scale
        else:
            cam.data.lens = lens

    def set_svtt_open(is_open):
        if not svtt_covers:
            return
        for cov, axis_ch, deg in svtt_covers:
            ang = math.radians(deg) if is_open else 0.0
            if axis_ch == 'X':
                cov.rotation_euler = Euler((ang, 0.0, 0.0), 'XYZ')
            else:
                cov.rotation_euler = Euler((0.0, 0.0, ang), 'XYZ')

    cx, cy, cz = center
    set_svtt_open(True)
    aim((cx + radius * 1.18, cy + radius * 1.38, cz + radius * 0.45), (cx, cy, cz))
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_1_front34.png")
    bpy.ops.render.render(write_still=True)

    if srboc_rounds:
        for _, objs in srboc_rounds[:3]:
            for o in objs:
                o.hide_render = True
        aim((cx + radius * 1.15, cy + radius * 1.32, cz + radius * 0.55), (cx, cy, cz))
    else:
        set_svtt_open(False)
        aim((cx - radius * 1.18, cy - radius * 1.38, cz + radius * 0.45), (cx, cy, cz))
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_2_rear34.png")
    bpy.ops.render.render(write_still=True)

    if srboc_rounds:
        for _, objs in srboc_rounds:
            for o in objs:
                o.hide_render = False

    if elev_node is not None:
        elev_node.rotation_euler = Euler((math.radians(elev_deg), 0.0, 0.0), 'XYZ')
    set_svtt_open(True)
    aim((cx + radius * 2.5, cy, cz + 0.15), (cx, cy, cz + 0.15), ortho=True, ortho_scale=radius * 1.50)
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_3_ortho_side.png")
    bpy.ops.render.render(write_still=True)

    if elev_node is not None:
        elev_node.rotation_euler = Euler((0.0, 0.0, 0.0), 'XYZ')
    aim((cx, cy + radius * 2.5, cz), (cx, cy, cz), ortho=True, ortho_scale=radius * 1.38)
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_4_ortho_front.png")
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv
    only = None
    if "--" in argv:
        extra = argv[argv.index("--") + 1:]
        for i, a in enumerate(extra):
            if a == "--only" and i + 1 < len(extra):
                only = set(x.strip().lower() for x in extra[i + 1].split(","))

    builders = [
        ("mk45", build_mk45),
        ("srboc", build_srboc),
        ("svtt", build_svtt),
    ]
    for name, fn in builders:
        if only is None or name in only:
            fn()
    print("\nALL PASS 2 USN WEAPON MOUNTS BUILT, AO-BAKED & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
