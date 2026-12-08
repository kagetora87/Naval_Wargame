r"""
AAA Modular Yuzhao LPD (Type 071) Weapon & Fire-Control Mount Suite — PASS 2 AAA POLISH
Addresses EVERY P0 & P1 finding from AAA Visual Critic Pass 1 across all 5 mounts:
  - Global: Eliminated cow-spot rust & X=0 UV mirroring; clean weathered PLAN haze-grey PBR paint
    with subtle vertical rain streaks, rust-free composite radome for MR-123, satin gunmetal barrels.
  - AK-630M: Flush turret-to-pedestal seating (zero gap), boolean-free sculpted U-slot carapace
    (zero phantom cylinder, zero barrel clipping), flush curved-corner rear hatch, skirt-mounted
    wrap-around handrail, readable satin gunmetal shroud + 6+1 hollow rotary barrels.
  - MR-123: True cylindrical drum radome (not spherical) in rust-free composite with painted bolted
    clamping collar, angled twin-door rear cabinet & forward-facing optical/TV tracker on elev axis,
    crinkled canvas weather boot on clean chamfered square plinth.
  - Kolonka-1: Continuous-UV tapered column, sculpted beveled U-yoke & rounded trunnion drums,
    ergonomic curved grips, lower fine metallic concentric ring sight, full uncropped framing.
  - AK-176M: True broad flat-topped faceted-front carapace (not dome), zero protruding slot planks,
    clean turntable shadow gap, faceted polygonal roof cupola in recessed pocket, flush rounded-corner
    watertight doors with subtle painted hinges, vertically-aligned recessed front sight shutters,
    readable satin gunmetal barrel with prominent bare-steel overhead & forward cooling conduits.
  - Type 726-4 (18-Tube): Stepped outer muzzle reinforcing collars & thin painted rims over deep
    hollow bores, smooth 24-pt Bezier umbilical conduit, stepped rear breech collars with compact
    red cam-lock latches, oval stadium trunnion caps, 3-spoke red handwheels, subtle painted rivets.
"""

import os
import sys
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ASSETS_ROOT = r"D:\Naval Wargame\assets\mounts"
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
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell + 2), max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi, xi = ys.astype(np.int32), xs.astype(np.int32)
    yf, xf = (ys - yi)[:, None], (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    return ((grid[yi[:, None], xi[None, :]] * (1 - xf) + grid[yi[:, None], xi[None, :] + 1] * xf) * (1 - yf) +
            (grid[yi[:, None] + 1, xi[None, :]] * (1 - xf) + grid[yi[:, None] + 1, xi[None, :] + 1] * xf) * yf)


def height_to_normal(height, strength=1.8):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_pbr_textures(tex_dir, prefix, seed_base=100, rust_strength=0.14, light_grey=False):
    """Generates clean, AAA weathered PLAN naval grey + satin gunmetal PBR textures (zero cow-spot rust)."""
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024

    # --- 1. Clean Weathered PLAN Haze Grey Marine Paint ---
    nc = value_noise_2d(S, S, 160, seed=seed_base + 1)
    nm = value_noise_2d(S, S, 48, seed=seed_base + 2)
    nf = value_noise_2d(S, S, 8, seed=seed_base + 3)
    # Fine vertical rain/salt streaking (subtle directional smudge, NOT blotches)
    nr = value_noise_2d(S, S, 12, seed=seed_base + 4)
    streak_v = (0.30 * nr + 0.28 * np.roll(nr, 14, axis=0) +
                0.24 * np.roll(nr, 32, axis=0) + 0.18 * np.roll(nr, 58, axis=0))

    base = np.array([0.77, 0.78, 0.79] if light_grey else [0.65, 0.67, 0.70], dtype=np.float32)
    alb = np.ones((S, S, 3), dtype=np.float32) * base
    # Broad gentle tonal variation across steel plates
    alb += (nc[:, :, None] - 0.5) * 0.045 + (nm[:, :, None] - 0.5) * 0.020 + (nf[:, :, None] - 0.5) * 0.008

    # Subtle vertical rain grime
    grime = np.clip(streak_v - 0.55, 0.0, 1.0)[:, :, None]
    alb -= grime * np.array([0.085, 0.088, 0.095], dtype=np.float32)

    # Very subtle rust streaks ONLY along high-threshold vertical drips (never polka dots!)
    rm = np.clip((streak_v - 0.72) * 3.2, 0.0, 1.0) * rust_strength
    # Modulate by large coarse patches so 85% of surface stays clean naval grey
    rm *= np.clip((nc - 0.55) * 3.0, 0.0, 1.0)
    rm3 = rm[:, :, None]
    rust_col = np.array([0.48, 0.29, 0.17], dtype=np.float32)
    alb = alb * (1.0 - rm3) + rust_col * rm3

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.016 + (nf - 0.5) * 0.009
    ao = np.ones((S, S), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.04) - grime[:, :, 0] * 0.12
    rough = np.ones((S, S), dtype=np.float32) * 0.44 + (nc - 0.5) * 0.14 + grime[:, :, 0] * 0.18 + rm * 0.25
    metal = np.ones((S, S), dtype=np.float32) * 0.10 * (1.0 - rm)

    # Subtle welded plate seams + faint seam rust tint
    for pos in (0, 512):
        height[:, pos:pos + 2] -= 0.10
        ao[:, pos:pos + 4] *= 0.82
        alb[:, pos:pos + 2] *= 0.91
        height[pos:pos + 2, :] -= 0.10
        ao[pos:pos + 4, :] *= 0.82
        alb[pos:pos + 2, :] *= 0.91

    orm = np.stack([np.clip(ao, 0.0, 1.0), np.clip(rough, 0.20, 0.92), np.clip(metal, 0.0, 1.0)], axis=-1)
    nrm = height_to_normal(height, 1.6)

    p_paint_alb = os.path.join(tex_dir, f"{prefix}_paint_albedo.png")
    p_paint_nrm = os.path.join(tex_dir, f"{prefix}_paint_normal.png")
    p_paint_orm = os.path.join(tex_dir, f"{prefix}_paint_orm.png")
    save_np_png(alb, p_paint_alb, True)
    save_np_png(nrm, p_paint_nrm, False)
    save_np_png(orm, p_paint_orm, False)

    # --- 2. Satin Machined Dark Gunmetal Steel (readable speculars, NOT pitch black!) ---
    gm_c = value_noise_2d(S, S, 96, seed=seed_base + 11)
    gm_f = value_noise_2d(S, S, 8, seed=seed_base + 12)
    gm_lathe = np.sin(np.linspace(0, 220 * math.pi, S, dtype=np.float32))[:, None] * 0.010
    gm_alb = np.ones((S, S, 3), dtype=np.float32) * np.array([0.32, 0.34, 0.36], dtype=np.float32)
    gm_alb += (gm_c[:, :, None] - 0.5) * 0.045 + (gm_f[:, :, None] - 0.5) * 0.018
    gm_h = np.ones((S, S), dtype=np.float32) * 0.5 + gm_lathe + (gm_f - 0.5) * 0.012
    gm_ao = np.ones((S, S), dtype=np.float32) * (0.96 + (gm_c - 0.5) * 0.05)
    gm_r = np.ones((S, S), dtype=np.float32) * 0.34 + (gm_c - 0.5) * 0.14
    gm_m = np.ones((S, S), dtype=np.float32) * 0.80
    gm_orm = np.stack([np.clip(gm_ao, 0, 1), np.clip(gm_r, 0.16, 0.72), gm_m], axis=-1)
    gm_nrm = height_to_normal(gm_h, 1.5)

    p_gm_alb = os.path.join(tex_dir, f"{prefix}_gunmetal_albedo.png")
    p_gm_nrm = os.path.join(tex_dir, f"{prefix}_gunmetal_normal.png")
    p_gm_orm = os.path.join(tex_dir, f"{prefix}_gunmetal_orm.png")
    save_np_png(gm_alb, p_gm_alb, True)
    save_np_png(gm_nrm, p_gm_nrm, False)
    save_np_png(gm_orm, p_gm_orm, False)

    return {
        "paint": (p_paint_alb, p_paint_nrm, p_paint_orm),
        "gunmetal": (p_gm_alb, p_gm_nrm, p_gm_orm),
    }


def make_pbr_mat(name, alb_path, nrm_path, orm_path):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(alb_path, check_existing=True)
    tex_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = bpy.data.images.load(orm_path, check_existing=True)
    tex_orm.image.colorspace_settings.name = 'Non-Color'
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(nrm_path, check_existing=True)
    tex_nrm.image.colorspace_settings.name = 'Non-Color'
    nrm_node = nt.nodes.new("ShaderNodeNormalMap")
    nrm_node.inputs["Strength"].default_value = 0.75
    nt.links.new(tex_nrm.outputs["Color"], nrm_node.inputs["Color"])
    nt.links.new(nrm_node.outputs["Normal"], bsdf.inputs["Normal"])

    gltf_occ = nt.nodes.new("ShaderNodeGroup")
    grp = bpy.data.node_groups.get("glTF Material Output")
    if grp is None:
        grp = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        grp.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    gltf_occ.node_tree = grp
    nt.links.new(sep.outputs["Red"], gltf_occ.inputs["Occlusion"])
    return mat


def make_solid_mat(name, srgb_col, metallic=0.0, roughness=0.5):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_rgba(*srgb_col)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def create_material_library(tex_dir, prefix, seed_base=100, rust_strength=0.14, light_grey=False):
    paths = generate_pbr_textures(tex_dir, prefix, seed_base, rust_strength, light_grey)
    return {
        "paint": make_pbr_mat(f"{prefix}_Paint", *paths["paint"]),
        "gunmetal": make_pbr_mat(f"{prefix}_Gunmetal", *paths["gunmetal"]),
        "radome": make_solid_mat(f"{prefix}_Radome", (0.75, 0.76, 0.77), metallic=0.02, roughness=0.56),
        "dark_trim": make_solid_mat(f"{prefix}_DarkTrim", (0.24, 0.26, 0.28), metallic=0.55, roughness=0.42),
        "bore": make_solid_mat(f"{prefix}_Bore", (0.04, 0.042, 0.048), metallic=0.65, roughness=0.45),
        "steel": make_solid_mat(f"{prefix}_Steel", (0.76, 0.78, 0.80), metallic=0.86, roughness=0.25),
        "canvas": make_solid_mat(f"{prefix}_Canvas", (0.72, 0.72, 0.71), metallic=0.0, roughness=0.88),
        "red_accent": make_solid_mat(f"{prefix}_RedAccent", (0.68, 0.14, 0.11), metallic=0.12, roughness=0.38),
        "rubber": make_solid_mat(f"{prefix}_Rubber", (0.14, 0.14, 0.15), metallic=0.05, roughness=0.76),
        "dark_recess": make_solid_mat(f"{prefix}_DarkRecess", (0.22, 0.24, 0.26), metallic=0.28, roughness=0.60),
        "lens": make_solid_mat(f"{prefix}_Lens", (0.06, 0.10, 0.15), metallic=0.20, roughness=0.08),
    }


# ==============================================================================
#  MESH & BMESH HELPERS
# ==============================================================================

def new_empty(name, parent=None, loc=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = Vector(loc)
    if parent is not None:
        obj.parent = parent
    return obj


def apply_box_uv(bm, scale=0.45):
    """Non-mirrored asymmetric world-box UV projection (zero centerline Rorschach mirroring!)."""
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = (co.x + 1.37) * scale, (co.y + 0.83) * scale
            elif ax >= ay and ax >= az:
                # Offset +X vs -X so left and right flanks sample distinct non-mirrored regions
                u_off = 0.41 if n.x >= 0 else 1.73
                u, v = (co.y + u_off) * scale, (co.z + 0.19) * scale
            else:
                u_off = 0.67 if n.y >= 0 else 1.91
                u, v = (co.x + u_off) * scale, (co.z + 0.29) * scale
            loop[uv_layer].uv = (u, v)


def finalize_bmesh_object(name, bm, mat, parent=None, loc=(0, 0, 0), smooth_angle_deg=35.0, uv_scale=0.45):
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


def bm_add_cyl(bm, p0, p1, r0, r1=None, segs=32, cap=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-6:
        return []
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap, cap_tris=False, segments=segs,
        radius1=r0, radius2=r1, depth=length, matrix=mat
    )
    return res["verts"]


def bm_add_hollow_tube(bm, p0, p1, r_out, r_in, segs=28, back_cap=False):
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    rot = quat.to_matrix()

    ring_o0, ring_o1, ring_i0, ring_i1 = [], [], [], []
    for i in range(segs):
        ang = 2.0 * math.pi * i / segs
        ca, sa = math.cos(ang), math.sin(ang)
        dir_r = rot @ Vector((ca, sa, 0.0))
        ring_o0.append(bm.verts.new(v0 + dir_r * r_out))
        ring_o1.append(bm.verts.new(v1 + dir_r * r_out))
        ring_i0.append(bm.verts.new(v0 + dir_r * r_in))
        ring_i1.append(bm.verts.new(v1 + dir_r * r_in))

    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((ring_o0[i], ring_o0[j], ring_o1[j], ring_o1[i]))
        bm.faces.new((ring_i0[j], ring_i0[i], ring_i1[i], ring_i1[j]))
        bm.faces.new((ring_o1[i], ring_o1[j], ring_i1[j], ring_i1[i]))
        if not back_cap:
            bm.faces.new((ring_i0[i], ring_i0[j], ring_o0[j], ring_o0[i]))

    if back_cap:
        bm.faces.new(list(reversed(ring_o0)))
        bm.faces.new(ring_i0)


def bm_add_torus_ring(bm, center, axis_vec, r_major, r_minor, segs_major=32, segs_minor=12, arc_start=0.0, arc_end=2.0 * math.pi):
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
            ang = 2.0 * math.pi * j / segs
            ring.append(bm.verts.new(p + (b1 * math.cos(ang) + b2 * math.sin(ang)) * radius))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(segs):
            j2 = (j + 1) % segs
            bm.faces.new((rings[i][j], rings[i][j2], rings[i + 1][j2], rings[i + 1][j]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def eval_cubic_bezier(p0, p1, p2, p3, n=24):
    pts = []
    v0, v1, v2, v3 = Vector(p0), Vector(p1), Vector(p2), Vector(p3)
    for i in range(n):
        t = i / (n - 1)
        mt = 1.0 - t
        p = (mt ** 3) * v0 + 3 * (mt ** 2) * t * v1 + 3 * mt * (t ** 2) * v2 + (t ** 3) * v3
        pts.append(p)
    return pts


def bm_add_spoked_wheel(bm, center, axis_vec, r_wheel, r_rim=0.013, n_spokes=3, dish=0.016):
    c = Vector(center)
    ax = Vector(axis_vec).normalized()
    quat = Vector((0, 0, 1)).rotation_difference(ax)
    rot = quat.to_matrix()
    rim_c = c + ax * dish
    bm_add_torus_ring(bm, rim_c, ax, r_wheel, r_rim, segs_major=28, segs_minor=10)
    bm_add_cyl(bm, c - ax * 0.022, c + ax * 0.022, r_rim * 1.9, r_rim * 1.7, segs=16)
    for k in range(n_spokes):
        ang = 2.0 * math.pi * k / n_spokes + math.radians(30.0)
        p_out = rim_c + rot @ Vector((math.cos(ang) * r_wheel, math.sin(ang) * r_wheel, 0.0))
        bm_add_cyl(bm, c, p_out, r_rim * 0.72, r_rim * 0.62, segs=8)


def bm_add_uv_sphere(bm, center, radius, segs=24, rings=14, scale=(1, 1, 1)):
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    res = bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=radius, matrix=mat)
    return res["verts"]


# ==============================================================================
#  1. AK-630M 30mm 6-BARREL CIWS — PASS 2
# ==============================================================================

def build_ak630():
    print("\n=== Building AK-630M CIWS (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "ak630")
    tex_dir = os.path.join(out_dir, "textures")
    mats = create_material_library(tex_dir, "ak630", seed_base=211, rust_strength=0.14)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    # Squat, authentic pedestal height matching ref3-ref6!
    train = new_empty("MOUNT_Train", root, (0, 0, 0.60))
    elev = new_empty("MOUNT_Elev", train, (0, 0.08, 0.36))
    barrels = new_empty("MOUNT_Barrels", elev, (0, 0.0, 0.0))
    new_empty("MOUNT_Muzzle_01", elev, (0, 1.92, 0))

    # --- BASE: Bolted deck flange + 16-rib conical barbette + flush curved hatch ---
    bm_base = bmesh.new()
    bm_base_trim = bmesh.new()

    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.048), 0.90, 0.89, segs=48)
    bm_add_cyl(bm_base, (0, 0, 0.048), (0, 0, 0.56), 0.82, 0.64, segs=48)
    # Overhanging circular top lip collar + stepped slewing ring (sits 100% flush with MOUNT_Train!)
    bm_add_cyl(bm_base, (0, 0, 0.54), (0, 0, 0.58), 0.685, 0.685, segs=48)
    bm_add_cyl(bm_base, (0, 0, 0.58), (0, 0, 0.615), 0.645, 0.635, segs=48)

    hatch_ang = math.radians(-135.0)
    for i in range(16):
        ang = 2.0 * math.pi * i / 16.0
        diff = abs((ang - hatch_ang + math.pi) % (2 * math.pi) - math.pi)
        if diff < math.radians(26.0):
            continue
        ca, sa = math.cos(ang), math.sin(ang)
        r_b_in, r_b_out = 0.79, 0.862
        r_t_in, r_t_out = 0.61, 0.668
        hw = 0.022
        tx, ty = -sa * hw, ca * hw
        pts = [
            Vector((ca * r_b_in + tx, sa * r_b_in + ty, 0.046)),
            Vector((ca * r_b_out + tx, sa * r_b_out + ty, 0.046)),
            Vector((ca * r_t_out + tx, sa * r_t_out + ty, 0.545)),
            Vector((ca * r_t_in + tx, sa * r_t_in + ty, 0.545)),
            Vector((ca * r_b_in - tx, sa * r_b_in - ty, 0.046)),
            Vector((ca * r_b_out - tx, sa * r_b_out - ty, 0.046)),
            Vector((ca * r_t_out - tx, sa * r_t_out - ty, 0.545)),
            Vector((ca * r_t_in - tx, sa * r_t_in - ty, 0.545)),
        ]
        vs = [bm_base.verts.new(p) for p in pts]
        bm_base.faces.new((vs[0], vs[1], vs[2], vs[3]))
        bm_base.faces.new((vs[7], vs[6], vs[5], vs[4]))
        bm_base.faces.new((vs[1], vs[5], vs[6], vs[2]))
        bm_base.faces.new((vs[3], vs[2], vs[6], vs[7]))
        bm_base.faces.new((vs[0], vs[4], vs[5], vs[1]))

    # 24 perimeter hex flange bolts
    for i in range(24):
        ang = 2.0 * math.pi * i / 24.0
        bx, by = math.cos(ang) * 0.858, math.sin(ang) * 0.858
        bm_add_cyl(bm_base_trim, (bx, by, 0.045), (bx, by, 0.066), 0.015, 0.015, segs=6)

    # Flush curved-corner watertight access hatch on rear-starboard cone (ref4!)
    tilt = math.atan2(0.82 - 0.64, 0.56 - 0.048)
    hatch_r = 0.722
    hx, hy, hz = math.cos(hatch_ang) * hatch_r, math.sin(hatch_ang) * hatch_r, 0.29
    h_rot = Matrix.Rotation(hatch_ang - math.pi * 0.5, 4, 'Z') @ Matrix.Rotation(-tilt, 4, 'X')
    hatch_mat = Matrix.Translation((hx, hy, hz)) @ h_rot
    res = bmesh.ops.create_cube(bm_base, size=1.0, matrix=hatch_mat @ Matrix.Diagonal((0.42, 0.048, 0.36, 1.0)))
    bmesh.ops.bevel(bm_base, geom=list({e for v in res["verts"] for e in v.link_edges}), offset=0.022, segments=3, affect='EDGES', clamp_overlap=True)
    for dz in (-0.10, 0.10):
        bm_add_box(bm_base, hatch_mat @ Vector((0.20, 0.024, dz)), (0.045, 0.025, 0.026), rot_euler=(0, 0, hatch_ang - math.pi * 0.5), bevel=0.004)
    bm_add_cyl(bm_base, hatch_mat @ Vector((-0.11, 0.036, 0.0)), hatch_mat @ Vector((0.03, 0.036, 0.0)), 0.011, 0.011, segs=10)

    finalize_bmesh_object("MOUNT_Base_Body", bm_base, mats["paint"], base, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Base_Trim", bm_base_trim, mats["dark_trim"], base, smooth_angle_deg=30.0)

    # --- TRAIN: 100% BOOLEAN-FREE Flush Lower Skirt + Flat-Crested U-Slot Carapace ---
    bm_skirt = bmesh.new()
    bm_trim = bmesh.new()
    bm_recess = bmesh.new()

    # Lower cylindrical turret skirt sitting FLUSH on Z=0.0 (overlap -0.01 into bearing collar)
    bm_add_cyl(bm_skirt, (0, 0, -0.01), (0, 0, 0.045), 0.625, 0.610, segs=48)
    bm_add_cyl(bm_skirt, (0, 0, 0.045), (0, 0, 0.275), 0.602, 0.602, segs=48)
    # Molded equatorial step seam ring (ref3-ref6)
    bm_add_torus_ring(bm_skirt, (0, 0, 0.272), (0, 0, 1), 0.604, 0.011, segs_major=48, segs_minor=10)

    # Sculpt the iconic AK-630M upper carapace DIRECTLY as a clean U-shaped manifold mesh:
    # 1. Left & Right rounded shoulder cheeks (X in [-0.60..-0.155] and [+0.155..+0.60])
    # 2. Wide flat-crested central bridge over the rear half (Y in [-0.58..+0.02])
    # 3. Genuine deep open front U-slot (X in [-0.155..+0.155], Y > 0.02, Z > 0.18) with dark inner floor!
    bm_dome = bmesh.new()

    # Build left & right symmetrical domed cheek lobes cleanly using extruded/beveled curved profiles
    # Even cleaner: loft the exact outer dome profile from Z=0.27 to Z=0.78 on two clean closed halves
    # (for X >= 0.155 and X <= -0.155) + the rear central bridge (|X| <= 0.155, Y <= 0.02)!
    def dome_z_profile(r_norm, x_abs, y_val):
        # Smooth cylindrical wall -> rounded shoulder -> flat-crested top (ref3, ref5, ref6)
        # r_norm in [0, 1] from center to outer skirt R=0.60
        shoulder = 0.27 + 0.34 * math.sqrt(max(0.0, 1.0 - (r_norm ** 3.2)))
        # Raised flat-topped central armored bridge over |x| < 0.34, y in [-0.48, +0.48]
        wx = max(0.0, 1.0 - (x_abs / 0.36) ** 4.0)
        wy = max(0.0, 1.0 - ((y_val + 0.02) / 0.50) ** 4.0)
        bridge = 0.175 * (wx * wy) ** 0.55
        return shoulder + bridge

    # Build a clean high-res grid for the U-shaped carapace (polar grid on each side + rear bridge,
    # or clean Cartesian 3D solid sculpted directly to the circular planform R=0.60 with open U-slot!)
    # Cartesian-to-circle sculpted carapace: X in [-0.60..+0.60], Y in [-0.60..+0.60], skipping slot (|X|<0.155 & Y>0.0)!
    # Let's build the 3 clean solid sub-blocks with generous rounded bevels and smooth lofted profiles:
    # Block A: Rear continuous dome (semicircular rear Y <= 0.02, R = 0.60, rising Z = 0.26..0.77)
    # Block B: Left front cheek (X = -0.59..-0.155, Y = -0.04..+0.57, curved outer radius R=0.60, flat-topped!)
    # Block C: Right front cheek (mirror of Block B)
    # Because they share the exact same mathematical outer surface dome_z_profile(r/0.60, |x|, y), they fuse SEAMLESSLY!
    def build_u_carapace_bm(bm_out):
        # Build a clean polar dome over the FULL circle EXCEPT the front U-slot (|x| < 0.155, y > 0.02)
        # Angle sweeps from right edge of slot (theta_R) counter-clockwise around back to left edge (theta_L)!
        slot_hw = 0.155
        n_rad = 14   # radial rings from slot back/center to outer edge
        n_ang = 56   # angular steps around the U-perimeter

        # For each v in [0..n_rad-1], parameterize a U-shaped ring from outer skirt (v=0) inward to top crown (v=n_rad-1)
        # Wait: simpler & 100% watertight: build outer shell + inner slot wall + top flat deck + bottom cap!
        # Let's sample a clean 2D grid (iu in 0..48, iv in 0..24) where:
        #   - Angle phi goes from right-front (y_slot) around back (-Y) to left-front!
        #   - At every angle phi, radial coordinate r goes from r_min(phi) to R_outer = 0.602.
        #   - For the front quadrant where the ray hits the U-slot wall (x = ±slot_hw, y > 0.02), r_min(phi) stops cleanly AT the slot wall!
        R_out = 0.602
        # Build clean solid using extruded vertical slices along Y or clean lofted Z-contours!
        # Lofted Z-contours of a circle-with-U-slot are 100% watertight, manifold, smooth, and ZERO boolean!
        z_steps = [
            (0.260, 1.000, 0.000),
            (0.320, 0.995, 0.000),
            (0.400, 0.975, 0.000),
            (0.480, 0.935, 0.000),
            (0.550, 0.870, 0.000),
            (0.605, 0.780, 0.000),
            (0.645, 0.680, 0.020),
            (0.690, 0.615, 0.055),
            (0.735, 0.565, 0.085),
            (0.768, 0.505, 0.105),
            (0.785, 0.435, 0.115),
        ]
        # For each Z level, trace the exact closed 2D U-shaped contour:
        #   Outer arc from right-front slot edge -> right flank -> rear -> left flank -> left-front slot edge
        #   Then straight down left inner slot wall (x = -slot_hw) -> semicircular slot back (y = 0.02, r = slot_hw) -> up right inner slot wall (x = +slot_hw)!
        contour_rings = []
        for z_val, r_scale, x_squeeze in z_steps:
            # Outer radius at this height (slightly wider in Y than X on the upper raised central bridge!)
            rx = R_out * r_scale * (1.0 - x_squeeze * 0.42)
            ry = R_out * r_scale * (1.0 + x_squeeze * 0.22)
            # Ensure rx > slot_hw + 0.04 so cheeks always have solid armor thickness
            rx = max(rx, slot_hw + 0.055)
            ry = max(ry, 0.34)
            # Angle where outer ellipse meets x = +slot_hw on front (+Y)
            sin_a = min(0.95, slot_hw / rx)
            # Standard polar angle: 0 = +X, pi/2 = +Y. Right slot edge is at pi/2 - asin(slot_hw/rx)
            ang_r = math.pi * 0.5 - math.asin(sin_a)
            ang_l = math.pi * 0.5 + math.asin(sin_a)

            pts_2d = []
            # 1. Outer arc from ang_r clockwise (decreasing angle) around -Y to (ang_l - 2*pi)
            n_outer = 44
            for k in range(n_outer + 1):
                t = k / n_outer
                a = ang_r - t * (2.0 * math.pi - (ang_l - ang_r))
                pts_2d.append((math.cos(a) * rx, math.sin(a) * ry))
            # 2. Inner left slot wall going back from front edge to y_slot_back
            y_front_l = math.sin(ang_l) * ry
            y_back = -0.02
            for k in range(1, 5):
                t = k / 5.0
                pts_2d.append((-slot_hw, y_front_l * (1.0 - t) + y_back * t))
            # 3. Semicircular back of slot (from -slot_hw around -Y to +slot_hw)
            for k in range(9):
                a = math.pi + math.pi * (k / 8.0)
                pts_2d.append((math.cos(a) * slot_hw, y_back + math.sin(a) * slot_hw * 0.55))
            # 4. Inner right slot wall going forward back to front edge
            y_front_r = math.sin(ang_r) * ry
            for k in range(1, 5):
                t = k / 5.0
                pts_2d.append((slot_hw, y_back * (1.0 - t) + y_front_r * t))

            ring = [bm_out.verts.new(Vector((px, py, z_val))) for (px, py) in pts_2d]
            contour_rings.append(ring)

        n_pts = len(contour_rings[0])
        for iv in range(len(contour_rings) - 1):
            for ip in range(n_pts):
                ip2 = (ip + 1) % n_pts
                bm_out.faces.new((contour_rings[iv][ip], contour_rings[iv][ip2], contour_rings[iv + 1][ip2], contour_rings[iv + 1][ip]))
        # Cap top flat crest cleanly using inset bridge or fan
        bm_out.faces.new(contour_rings[-1])
        bm_out.faces.new(list(reversed(contour_rings[0])))

    build_u_carapace_bm(bm_dome)

    # Dark inner slot floor & backplate inside the open U-slot (so looking into slot shows dark armor)
    bm_add_box(bm_recess, (0.0, 0.24, 0.22), (0.30, 0.52, 0.14))

    # Wrap-around tubular steel handrail bolted directly onto lower cylindrical skirt (Z=0.16, ref3-ref6)
    rail_z = 0.165
    rail_r = 0.658
    # Wraps from front-left (116 deg) around rear to front-right (64 deg) -> terminates cleanly on either side of gun slot!
    arc_s = math.radians(116.0)
    arc_e = math.radians(360.0 + 64.0)
    bm_add_torus_ring(bm_trim, (0, 0, rail_z), (0, 0, 1), rail_r, 0.013, segs_major=44, segs_minor=10, arc_start=arc_s, arc_end=arc_e)
    for deg in (64, 116, 168, 225, 315, 372):
        ang = math.radians(deg)
        ca, sa = math.cos(ang), math.sin(ang)
        bm_add_box(bm_trim, (ca * 0.608, sa * 0.608, rail_z), (0.042, 0.052, 0.044), rot_euler=(0, 0, ang), bevel=0.005)
        bm_add_cyl(bm_trim, (ca * 0.58, sa * 0.58, rail_z), (ca * rail_r, sa * rail_r, rail_z), 0.012, 0.012, segs=10)
    # 2 neat top inspection latch pads on rear flat crest
    for sx in (-0.12, 0.12):
        bm_add_box(bm_trim, (sx, -0.26, 0.788), (0.065, 0.048, 0.016), bevel=0.003)

    finalize_bmesh_object("MOUNT_Train_Skirt", bm_skirt, mats["paint"], train, smooth_angle_deg=34.0)
    finalize_bmesh_object("MOUNT_Train_Carapace", bm_dome, mats["paint"], train, smooth_angle_deg=42.0)
    finalize_bmesh_object("MOUNT_Train_Trim", bm_trim, mats["dark_trim"], train, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Train_Recess", bm_recess, mats["dark_recess"], train, smooth_angle_deg=30.0)

    # --- ELEV: Spherical mantlet drum + satin gunmetal water-cooled barrel shroud ---
    bm_elev = bmesh.new()
    bm_add_uv_sphere(bm_elev, (0, 0.02, 0.0), 0.148, segs=28, rings=16)
    bm_add_cyl(bm_elev, (0, 0.04, 0), (0, 0.56, 0), 0.104, 0.098, segs=36)
    bm_add_cyl(bm_elev, (0, 0.56, 0), (0, 0.86, 0), 0.094, 0.090, segs=36)
    # 3 crisp machined cooling step rings (ref3, ref5, ref6)
    for yg in (0.64, 0.70, 0.76):
        bm_add_torus_ring(bm_elev, (0, yg, 0), (0, 1, 0), 0.092, 0.0065, segs_major=36, segs_minor=8)
    bm_add_hollow_tube(bm_elev, (0, 0.86, 0), (0, 1.84, 0), 0.088, 0.074, segs=36)
    bm_add_hollow_tube(bm_elev, (0, 1.80, 0), (0, 1.87, 0), 0.097, 0.075, segs=36)
    finalize_bmesh_object("MOUNT_Elev_Shroud", bm_elev, mats["gunmetal"], elev, smooth_angle_deg=35.0)

    # --- BARRELS: Independently spinning 6-barrel 30mm rotary cluster (MOUNT_Barrels) ---
    bm_barrels = bmesh.new()
    bm_bores = bmesh.new()
    bm_add_hollow_tube(bm_barrels, (0, 1.40, 0), (0, 1.91, 0), 0.022, 0.015, segs=18)
    for i in range(6):
        ang = 2.0 * math.pi * i / 6.0 + math.radians(30.0)
        bx, bz = math.cos(ang) * 0.047, math.sin(ang) * 0.047
        bm_add_hollow_tube(bm_barrels, (bx, 1.40, bz), (bx, 1.93, bz), 0.0195, 0.0135, segs=18)
        bm_add_cyl(bm_bores, (bx, 1.55, bz), (bx, 1.78, bz), 0.013, 0.013, segs=12)
    bm_add_cyl(bm_bores, (0, 1.42, 0), (0, 1.46, 0), 0.072, 0.072, segs=24)

    finalize_bmesh_object("MOUNT_Barrels_Cluster", bm_barrels, mats["gunmetal"], barrels, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Barrels_Bores", bm_bores, mats["bore"], barrels, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 0.60), 0.86, 0.64, segs=12)
    bm_add_cyl(bm_far, (0, 0, 0.60), (0, 0, 1.38), 0.59, 0.44, segs=12)
    bm_add_cyl(bm_far, (0, 0.20, 0.96), (0, 1.90, 0.96), 0.095, 0.085, segs=8)
    finalize_bmesh_object("MOUNT_Far", bm_far, mats["paint"], root, smooth_angle_deg=45.0)

    export_gltf(os.path.join(out_dir, "ak630.gltf"))
    render_mount_views("ak630", elev_node=elev, elev_deg=38.0, radius=2.55, center=(0.0, 0.35, 0.72))


# ==============================================================================
#  2. MR-123 "BASS TILT" FIRE CONTROL RADAR DIRECTOR — PASS 2
# ==============================================================================

def build_mr123():
    print("\n=== Building MR-123 Bass Tilt Radar Director (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "mr123")
    tex_dir = os.path.join(out_dir, "textures")
    mats = create_material_library(tex_dir, "mr123", seed_base=311, rust_strength=0.10)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    train = new_empty("MOUNT_Train", root, (0, 0, 0.54))
    elev = new_empty("MOUNT_Elev", train, (0, 0.0, 0.78))
    new_empty("MOUNT_Muzzle_01", elev, (0, 0.68, 0))

    # --- BASE: Clean chamfered square deck plinth + crinkled waterproof canvas boot (ref1/ref2) ---
    bm_base = bmesh.new()
    bm_boot = bmesh.new()
    bm_base_trim = bmesh.new()

    # Clean single chamfered square steel plinth (zero stair-step notches!)
    bm_add_box(bm_base, (0, 0, 0.11), (1.44, 1.44, 0.22), bevel=0.025, bevel_segs=2)
    # Lower steel clamping collar ring for canvas boot
    bm_add_cyl(bm_base_trim, (0, 0, 0.215), (0, 0, 0.255), 0.68, 0.67, segs=40)
    for sx in (-0.61, 0.61):
        for sy in (-0.61, 0.61):
            bm_add_cyl(bm_base_trim, (sx, sy, 0.215), (sx, sy, 0.242), 0.022, 0.022, segs=6)

    # Crisp pleated marine canvas weather boot with upper & lower steel clamping bands (ref1/ref2!)
    n_u, n_v = 72, 12
    rings = []
    for iv in range(n_v):
        t = iv / (n_v - 1)
        z = 0.245 + t * 0.30
        r_base = 0.66 * (1.0 - t) + 0.34 * t
        # Crisp gathered 18-pleat marine canvas accordion folds (zero melted-clay blobbiness!)
        env = math.sin(t * math.pi)
        ring = []
        for iu in range(n_u):
            ang = 2.0 * math.pi * iu / n_u
            pleat = (0.024 * abs(math.sin(ang * 9.0)) + 0.010 * math.sin(ang * 18.0 + t * 1.4)) * env
            r = r_base + pleat
            ring.append(bm_boot.verts.new(Vector((math.cos(ang) * r, math.sin(ang) * r, z))))
        rings.append(ring)
    for iv in range(n_v - 1):
        for iu in range(n_u):
            iu2 = (iu + 1) % n_u
            bm_boot.faces.new((rings[iv][iu], rings[iv][iu2], rings[iv + 1][iu2], rings[iv + 1][iu]))
    bm_boot.faces.new(list(reversed(rings[0])))
    bm_boot.faces.new(rings[-1])
    # Upper clamping band collar around top of canvas boot
    bm_add_cyl(bm_base_trim, (0, 0, 0.52), (0, 0, 0.56), 0.365, 0.365, segs=36)

    finalize_bmesh_object("MOUNT_Base_Plinth", bm_base, mats["paint"], base, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Base_Boot", bm_boot, mats["canvas"], base, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Base_Bolts", bm_base_trim, mats["dark_trim"], base, smooth_angle_deg=30.0)

    # --- TRAIN: Central azimuth column + wide mechanical elevation trunnion yoke & saddle cradle ---
    bm_tr = bmesh.new()
    bm_tr_trim = bmesh.new()
    bm_add_cyl(bm_tr, (0, 0, -0.02), (0, 0, 0.30), 0.35, 0.33, segs=36)
    # Wide horizontal saddle beam spanning clear underneath drum to twin outer trunnion arms!
    bm_add_box(bm_tr, (0, -0.08, 0.28), (1.58, 0.44, 0.18), bevel=0.018, bevel_segs=2)
    for sx in (-0.74, 0.74):
        s_out = 1.0 if sx > 0 else -1.0
        # Twin vertical elevation yoke arms rising cleanly to drum elevation axis (Z=0.78)
        bm_add_box(bm_tr, (sx, -0.02, 0.56), (0.12, 0.34, 0.54), bevel=0.016, bevel_segs=2)
        # Circular bolted trunnion bearing cap at elevation pivot (Z=0.78)
        bm_add_cyl(bm_tr, (sx - s_out * 0.04, 0.0, 0.78), (sx + s_out * 0.09, 0.0, 0.78), 0.14, 0.135, segs=24)
        bm_add_cyl(bm_tr_trim, (sx + s_out * 0.085, 0.0, 0.78), (sx + s_out * 0.105, 0.0, 0.78), 0.065, 0.065, segs=18)
    finalize_bmesh_object("MOUNT_Train_Yoke", bm_tr, mats["paint"], train, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Train_Trim", bm_tr_trim, mats["dark_trim"], train, smooth_angle_deg=30.0)

    # --- ELEV: Cylindrical drum radome + integrated angled twin-door rear cabinet + forward-facing optical tracker ---
    # All mounted on MOUNT_Elev so when the drum tilts +25..30 deg, the rear cabinet & optical tracker
    # lean cleanly perpendicular to the drum axis — matching ref1 & ref2 100%!
    bm_radome = bmesh.new()
    bm_metal = bmesh.new()
    bm_trim = bmesh.new()
    bm_lens = bmesh.new()

    # True CYLINDRICAL drum (R=0.68m, straight cylindrical barrel Y=-0.38..+0.48, gently flattened convex front face!)
    r_drum = 0.68
    n_u = 48
    prof = [
        (-0.38, 0.68),
        (0.42, 0.68),
        (0.49, 0.668),
        (0.55, 0.635),
        (0.60, 0.565),
        (0.635, 0.440),
        (0.655, 0.260),
        (0.665, 0.020),
    ]
    rings = []
    for py, pr in prof:
        ring = []
        for iu in range(n_u):
            ang = 2.0 * math.pi * iu / n_u
            ring.append(bm_radome.verts.new(Vector((math.cos(ang) * pr, py, math.sin(ang) * pr))))
        rings.append(ring)
    for iv in range(len(rings) - 1):
        for iu in range(n_u):
            iu2 = (iu + 1) % n_u
            bm_radome.faces.new((rings[iv][iu], rings[iv][iu2], rings[iv + 1][iu2], rings[iv + 1][iu]))
    bm_radome.faces.new(list(reversed(rings[0])))
    bm_radome.faces.new(rings[-1])

    # Painted light-grey bolted clamping collar around drum rear-mid with 8 symmetric latches (zero stray nubs!)
    bm_add_cyl(bm_metal, (0, -0.34, 0), (0, -0.24, 0), r_drum + 0.020, r_drum + 0.020, segs=48)
    for i in range(8):
        ang = 2.0 * math.pi * i / 8.0 + math.radians(22.5)
        ca, sa = math.cos(ang), math.sin(ang)
        bm_add_box(bm_trim, (ca * (r_drum + 0.024), -0.29, sa * (r_drum + 0.024)), (0.024, 0.058, 0.028), rot_euler=(0, -ang, 0), bevel=0.004)
    # 2 clean top lifting eyes seated flush into drum crown (ref1)
    for sx in (-0.32, 0.32):
        bm_add_torus_ring(bm_metal, (sx, -0.06, 0.60), (0, 1, 0), 0.050, 0.010, segs_major=16, segs_minor=8, arc_start=0.0, arc_end=math.pi)

    # Integrated rear twin-door transmitter cabinet with CLEAN continuous chamfers (no stair-step notches!)
    bm_add_box(bm_metal, (0, -0.54, -0.06), (1.42, 0.40, 0.84), bevel=0.024, bevel_segs=2)
    for sx in (-0.33, 0.33):
        bm_add_box(bm_metal, (sx, -0.742, -0.06), (0.56, 0.026, 0.68), bevel=0.008, bevel_segs=2)
        h_x = sx + (0.275 if sx > 0 else -0.275)
        l_x = sx + (-0.23 if sx > 0 else 0.23)
        bm_add_cyl(bm_metal, (h_x, -0.752, -0.34), (h_x, -0.752, 0.22), 0.013, 0.013, segs=10)
        for dz in (-0.18, 0.18):
            bm_add_box(bm_trim, (l_x, -0.760, -0.06 + dz), (0.028, 0.018, 0.022), bevel=0.003)

    # Side-mounted Optical/TV Tracker tucked snugly against drum side (+X=0.80) with FORWARD-FACING lens (ref1/ref2!)
    bm_add_box(bm_metal, (0.82, -0.22, -0.10), (0.24, 0.54, 0.50), bevel=0.018, bevel_segs=2)
    bm_add_box(bm_metal, (0.82, -0.10, 0.21), (0.20, 0.36, 0.18), bevel=0.016, bevel_segs=2)
    bm_add_cyl(bm_trim, (0.82, 0.07, 0.21), (0.82, 0.105, 0.21), 0.068, 0.064, segs=20)
    bm_add_cyl(bm_lens, (0.82, 0.085, 0.21), (0.82, 0.108, 0.21), 0.052, 0.052, segs=20)

    finalize_bmesh_object("MOUNT_Elev_Radome", bm_radome, mats["radome"], elev, smooth_angle_deg=45.0)
    finalize_bmesh_object("MOUNT_Elev_Housing", bm_metal, mats["paint"], elev, smooth_angle_deg=34.0)
    finalize_bmesh_object("MOUNT_Elev_Trim", bm_trim, mats["dark_trim"], elev, smooth_angle_deg=30.0)
    finalize_bmesh_object("MOUNT_Elev_Lens", bm_lens, mats["lens"], elev, smooth_angle_deg=35.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_box(bm_far, (0, 0, 0.24), (1.38, 1.38, 0.48))
    bm_add_box(bm_far, (0, -0.52, 1.28), (1.42, 0.44, 0.84))
    bm_add_cyl(bm_far, (0, -0.36, 1.32), (0, 0.64, 1.32), 0.68, 0.62, segs=12)
    finalize_bmesh_object("MOUNT_Far", bm_far, mats["paint"], root, smooth_angle_deg=45.0)

    export_gltf(os.path.join(out_dir, "mr123.gltf"))
    # Render MR-123 at its iconic ~26 deg elevated Bass Tilt posture in 3/4 views + ortho side!
    elev.rotation_euler = Euler((math.radians(26.0), 0.0, 0.0), 'XYZ')
    render_mount_views("mr123", elev_node=elev, elev_deg=26.0, radius=2.75, center=(0.0, -0.08, 1.12), keep_elev_on_34=True)


# ==============================================================================
#  3. KOLONKA-1 (K-1) OPTICAL TARGET DESIGNATION POST — PASS 2
# ==============================================================================

def build_kolonka1():
    print("\n=== Building Kolonka-1 Optical Director (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "kolonka1")
    tex_dir = os.path.join(out_dir, "textures")
    mats = create_material_library(tex_dir, "kolonka1", seed_base=411, rust_strength=0.08)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    train = new_empty("MOUNT_Train", root, (0, 0, 1.12))
    elev = new_empty("MOUNT_Elev", train, (0, 0.0, 0.24))
    new_empty("MOUNT_Muzzle_01", elev, (0, 0.12, 0.135))

    # --- BASE: Bolted circular deck flange + 6 radial gusset fins + smooth tapered column ---
    bm_base = bmesh.new()
    bm_base_trim = bmesh.new()

    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.032), 0.21, 0.205, segs=32)
    bm_add_cyl(bm_base, (0, 0, 0.032), (0, 0, 1.10), 0.115, 0.068, segs=32)
    bm_add_cyl(bm_base, (0, 0, 1.08), (0, 0, 1.13), 0.090, 0.090, segs=32)
    for i in range(6):
        ang = 2.0 * math.pi * i / 6.0
        ca, sa = math.cos(ang), math.sin(ang)
        hw = 0.011
        tx, ty = -sa * hw, ca * hw
        pts = [
            Vector((ca * 0.10 + tx, sa * 0.10 + ty, 0.030)),
            Vector((ca * 0.195 + tx, sa * 0.195 + ty, 0.030)),
            Vector((ca * 0.105 + tx, sa * 0.105 + ty, 0.20)),
            Vector((ca * 0.10 - tx, sa * 0.10 - ty, 0.030)),
            Vector((ca * 0.195 - tx, sa * 0.195 - ty, 0.030)),
            Vector((ca * 0.105 - tx, sa * 0.105 - ty, 0.20)),
        ]
        vs = [bm_base.verts.new(p) for p in pts]
        bm_base.faces.new((vs[0], vs[1], vs[2]))
        bm_base.faces.new((vs[5], vs[4], vs[3]))
        bm_base.faces.new((vs[1], vs[4], vs[5], vs[2]))
        bm_base.faces.new((vs[0], vs[3], vs[4], vs[1]))
        ba = ang + math.pi / 6.0
        bm_add_cyl(bm_base_trim, (math.cos(ba) * 0.17, math.sin(ba) * 0.17, 0.030), (math.cos(ba) * 0.17, math.sin(ba) * 0.17, 0.048), 0.010, 0.010, segs=6)

    finalize_bmesh_object("MOUNT_Base_Column", bm_base, mats["paint"], base, smooth_angle_deg=35.0, uv_scale=0.22)
    finalize_bmesh_object("MOUNT_Base_Bolts", bm_base_trim, mats["dark_trim"], base, smooth_angle_deg=30.0)

    # --- TRAIN: Stepped azimuth collar + sculpted beveled U-yoke (ref1/ref2) ---
    bm_tr = bmesh.new()
    bm_add_cyl(bm_tr, (0, 0, -0.01), (0, 0, 0.04), 0.088, 0.086, segs=24)
    bm_add_box(bm_tr, (0, 0, 0.095), (0.145, 0.145, 0.115), bevel=0.016, bevel_segs=3)
    # Sculpted tapered U-yoke arms (beveled, zero raw boxes!)
    bm_add_box(bm_tr, (0, 0, 0.168), (0.25, 0.115, 0.044), bevel=0.014, bevel_segs=3)
    for sx in (-0.112, 0.112):
        bm_add_box(bm_tr, (sx, 0, 0.222), (0.038, 0.100, 0.115), bevel=0.012, bevel_segs=3)
    finalize_bmesh_object("MOUNT_Train_Yoke", bm_tr, mats["paint"], train, smooth_angle_deg=36.0, uv_scale=0.35)

    # --- ELEV: Rounded trunnion drums + curved ergonomic handgrips + fine metallic ring sight ---
    bm_el = bmesh.new()
    bm_el_steel = bmesh.new()
    bm_el_grip = bmesh.new()

    bm_add_cyl(bm_el, (-0.175, 0, 0), (0.175, 0, 0), 0.024, 0.024, segs=20)
    for sx in (-0.160, 0.160):
        # Rounded trunnion drums with beveled end caps (ref1/ref2)
        bm_add_cyl(bm_el, (sx, -0.048, 0), (sx, 0.048, 0), 0.046, 0.044, segs=24)
        bm_add_uv_sphere(bm_el, (sx, 0.048, 0), 0.044, segs=20, rings=10, scale=(1.0, 0.35, 1.0))
        bm_add_uv_sphere(bm_el, (sx, -0.048, 0), 0.044, segs=20, rings=10, scale=(1.0, 0.35, 1.0))
        # Smoothly curved ergonomic operator handgrip angling down and aft (ref1/ref2)
        s_sgn = 1.0 if sx > 0 else -1.0
        pts_arm = eval_cubic_bezier(
            (sx, -0.02, -0.02),
            (sx + s_sgn * 0.02, -0.06, -0.08),
            (sx + s_sgn * 0.03, -0.10, -0.14),
            (sx + s_sgn * 0.035, -0.12, -0.22),
            n=12
        )
        bm_add_pipe_curve(bm_el, pts_arm[:6], 0.012, segs=10)
        bm_add_pipe_curve(bm_el_grip, pts_arm[5:], 0.0155, segs=12)

    # Fine light-grey metallic concentric spider-web ring sight seated LOWER & CLOSER to crossbar (ref1/ref2!)
    sight_c = Vector((0.0, 0.02, 0.138))
    bm_add_cyl(bm_el, (0, 0.0, 0.0), (0, 0.02, 0.032), 0.012, 0.010, segs=12)
    bm_add_torus_ring(bm_el_steel, sight_c, (0, 1, 0), 0.112, 0.0042, segs_major=36, segs_minor=8)
    bm_add_torus_ring(bm_el_steel, sight_c, (0, 1, 0), 0.052, 0.0032, segs_major=28, segs_minor=8)
    for ang_d in (0, 90, 45, 135):
        ang = math.radians(ang_d)
        r_wire = 0.0028 if ang_d in (0, 90) else 0.0020
        p0 = sight_c + Vector((math.cos(ang) * -0.112, 0, math.sin(ang) * -0.112))
        p1 = sight_c + Vector((math.cos(ang) * 0.112, 0, math.sin(ang) * 0.112))
        bm_add_cyl(bm_el_steel, p0, p1, r_wire, r_wire, segs=6)
    bm_add_uv_sphere(bm_el_steel, sight_c, 0.007, segs=10, rings=8)

    finalize_bmesh_object("MOUNT_Elev_Head", bm_el, mats["paint"], elev, smooth_angle_deg=35.0)
    finalize_bmesh_object("MOUNT_Elev_Sight", bm_el_steel, mats["steel"], elev, smooth_angle_deg=35.0)
    finalize_bmesh_object("MOUNT_Elev_Grips", bm_el_grip, mats["rubber"], elev, smooth_angle_deg=35.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 1.36), 0.14, 0.07, segs=8)
    bm_add_box(bm_far, (0, 0, 1.42), (0.34, 0.14, 0.22))
    finalize_bmesh_object("MOUNT_Far", bm_far, mats["paint"], root, smooth_angle_deg=45.0)

    export_gltf(os.path.join(out_dir, "kolonka1.gltf"))
    # Generous uncropped framing from base flange (Z=0) to top of ring sight (Z=1.62)!
    render_mount_views("kolonka1", elev_node=elev, elev_deg=28.0, radius=1.95, center=(0.0, 0.0, 0.80))


# ==============================================================================
#  4. AK-176M 76mm NAVAL DECK GUN — PASS 2
# ==============================================================================

def build_ak176():
    print("\n=== Building AK-176M 76mm Deck Gun (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "ak176")
    tex_dir = os.path.join(out_dir, "textures")
    mats = create_material_library(tex_dir, "ak176", seed_base=511, rust_strength=0.16)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    # Crisp turntable shadow gap at Z=0.28..0.35 (ref8/ref9/ref11/ref12!)
    train = new_empty("MOUNT_Train", root, (0, 0, 0.34))
    elev = new_empty("MOUNT_Elev", train, (0, 0.36, 0.96))
    new_empty("MOUNT_Muzzle_01", elev, (0, 4.46, 0))

    # --- BASE: Ribbed conical deck barbette ring + recessed dark turntable shadow collar ---
    bm_base = bmesh.new()
    bm_base_trim = bmesh.new()

    bm_add_cyl(bm_base, (0, 0, 0.0), (0, 0, 0.048), 1.62, 1.60, segs=48)
    bm_add_cyl(bm_base, (0, 0, 0.048), (0, 0, 0.27), 1.54, 1.28, segs=48)
    # Dark recessed turntable shadow neck (Z=0.27..0.35, ref8/ref9/ref11)
    bm_add_cyl(bm_base_trim, (0, 0, 0.27), (0, 0, 0.35), 1.21, 1.21, segs=48)

    for i in range(24):
        ang = 2.0 * math.pi * i / 24.0
        ca, sa = math.cos(ang), math.sin(ang)
        hw = 0.017
        tx, ty = -sa * hw, ca * hw
        pts = [
            Vector((ca * 1.24 + tx, sa * 1.24 + ty, 0.046)),
            Vector((ca * 1.58 + tx, sa * 1.58 + ty, 0.046)),
            Vector((ca * 1.30 + tx, sa * 1.30 + ty, 0.265)),
            Vector((ca * 1.24 + tx, sa * 1.24 + ty, 0.265)),
            Vector((ca * 1.24 - tx, sa * 1.24 - ty, 0.046)),
            Vector((ca * 1.58 - tx, sa * 1.58 - ty, 0.046)),
            Vector((ca * 1.30 - tx, sa * 1.30 - ty, 0.265)),
            Vector((ca * 1.24 - tx, sa * 1.24 - ty, 0.265)),
        ]
        vs = [bm_base.verts.new(p) for p in pts]
        bm_base.faces.new((vs[0], vs[1], vs[2], vs[3]))
        bm_base.faces.new((vs[7], vs[6], vs[5], vs[4]))
        bm_base.faces.new((vs[1], vs[5], vs[6], vs[2]))
        bm_base.faces.new((vs[3], vs[2], vs[6], vs[7]))
        bm_base.faces.new((vs[0], vs[4], vs[5], vs[1]))
        ba = ang + math.pi / 24.0
        bm_add_cyl(bm_base_trim, (math.cos(ba) * 1.56, math.sin(ba) * 1.56, 0.046), (math.cos(ba) * 1.56, math.sin(ba) * 1.56, 0.068), 0.017, 0.017, segs=6)

    finalize_bmesh_object("MOUNT_Base_Ring", bm_base, mats["paint"], base, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Base_Trim", bm_base_trim, mats["dark_trim"], base, smooth_angle_deg=30.0)

    # --- TRAIN: True Broad Flat-Topped Angular-Front AK-176M Carapace (ref7-ref12!) ---
    bm_tur = bmesh.new()
    bm_tur_trim = bmesh.new()
    bm_tur_recess = bmesh.new()

    # Exact AK-176M hull profile matching ref8 (front), ref9 (rear), ref10 (top), ref11 (front34), ref12 (rear34):
    # - Vertical flat parallel side walls (X = ±1.35) from Y = -0.10 to Y = +0.75
    # - True semicircular rear (Y <= -0.10, R = 1.35)
    # - Broad, steeply sloped faceted front glacis (Y = +1.48 at bottom -> +0.86 at roof shoulder Z=1.68)
    # - Crisp 45-deg angled shoulder chamfers & FLAT TOP ROOF at Z = 1.98!
    def ak176_contour(z_val):
        # Upper roof shoulder chamfer starts at Z=1.56 -> flat roof at Z=1.98
        if z_val <= 1.56:
            ch = 0.0
        else:
            t = (z_val - 1.56) / 0.42
            # Smooth-chamfered roof shoulder (stays broad & flat across top!)
            ch = 0.34 * (1.0 - math.sqrt(max(0.0, 1.0 - t * t)))

        # Front glacis slope: vertical chin Z=0..0.52, then sloped glacis Z=0.52..1.98
        if z_val < 0.52:
            y_front = 1.46
        else:
            y_front = 1.46 - ((z_val - 0.52) / 1.46) * 0.62

        x_side = 1.35 - ch
        # Lower front corner 45-deg bevel (ref8!)
        front_bevel = 0.24 + (0.14 * max(0.0, (0.45 - z_val) / 0.45))

        pts = []
        # Trace counter-clockwise starting from front-right corner:
        # Front-right glacis corner
        pts.append((x_side - front_bevel, y_front))
        pts.append((x_side, y_front - front_bevel * 1.05))
        # Flat starboard side wall going aft to Y=-0.10
        pts.append((x_side, 0.45))
        pts.append((x_side, -0.10))
        # Semicircular rear arc (from ang=0 to ang=-pi around center (0, -0.10))
        r_rear = x_side
        for k in range(1, 24):
            a = -math.pi * (k / 24.0)
            pts.append((math.cos(a) * r_rear, -0.10 + math.sin(a) * r_rear))
        # Flat port side wall going forward
        pts.append((-x_side, -0.10))
        pts.append((-x_side, 0.45))
        pts.append((-x_side, y_front - front_bevel * 1.05))
        pts.append((-x_side + front_bevel, y_front))
        return pts

    z_levels = [0.00, 0.14, 0.45, 0.54, 0.90, 1.25, 1.56, 1.70, 1.82, 1.91, 1.97, 2.00]
    rings = []
    for zl in z_levels:
        pts_2d = ak176_contour(zl)
        rings.append([bm_tur.verts.new(Vector((px, py, zl))) for (px, py) in pts_2d])
    n_p = len(rings[0])
    for iv in range(len(rings) - 1):
        for ip in range(n_p):
            ip2 = (ip + 1) % n_p
            bm_tur.faces.new((rings[iv][ip], rings[iv][ip2], rings[iv + 1][ip2], rings[iv + 1][ip]))
    bm_tur.faces.new(list(reversed(rings[0])))
    bm_tur.faces.new(rings[-1])

    tur_obj = finalize_bmesh_object("MOUNT_Train_Hull", bm_tur, mats["paint"], train, smooth_angle_deg=34.0)

    # Boolean carve: (1) Clean recessed central vertical barrel elevation slot (ref8, ref10)
    #                (2) Clean recessed roof pocket for starboard-top cupola (ref10, ref12)
    bm_cut = bmesh.new()
    bm_add_box(bm_cut, (0.0, 0.92, 1.26), (0.54, 1.96, 1.66))
    bm_add_box(bm_cut, (0.64, -0.12, 1.96), (0.64, 0.68, 0.44))
    cut_obj = finalize_bmesh_object("_tmp_ak176_cut", bm_cut, None, train, smooth_angle_deg=None)

    bmod = tur_obj.modifiers.new("CarveAK176", 'BOOLEAN')
    bmod.operation = 'DIFFERENCE'
    bmod.object = cut_obj
    bmod.solver = 'EXACT'
    deps = bpy.context.evaluated_depsgraph_get()
    eval_mesh = bpy.data.meshes.new_from_object(tur_obj.evaluated_get(deps))
    tur_obj.modifiers.remove(bmod)
    tur_obj.data = eval_mesh
    bpy.data.objects.remove(cut_obj, do_unlink=True)
    for m in list(tur_obj.modifiers):
        tur_obj.modifiers.remove(m)
    mod_es = tur_obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
    mod_es.split_angle = math.radians(34.0)
    mod_es.use_edge_angle = True

    # --- Turret Fittings (ZERO protruding slot planks; flush doors & faceted roof cupola!) ---
    bm_fit = bmesh.new()

    # Dark interior backing inside barrel slot
    bm_add_box(bm_tur_recess, (0.0, 0.14, 1.06), (0.50, 0.44, 1.18))

    # Faceted polygonal starboard-top cupola hood nested inside recessed pocket with front observation viewport!
    bm_add_box(bm_fit, (0.64, -0.12, 1.78), (0.58, 0.60, 0.12), bevel=0.015)
    bm_add_cyl(bm_fit, (0.40, -0.12, 1.96), (0.88, -0.12, 1.96), 0.265, 0.265, segs=8)
    bm_add_cyl(bm_fit, (0.87, -0.12, 1.96), (0.93, -0.12, 1.96), 0.10, 0.085, segs=16)
    # Recessed dark-tinted front observation periscope window on cupola front face (ref7/ref8/ref10!)
    bm_add_box(bm_fit, (0.64, 0.125, 1.99), (0.30, 0.045, 0.13), rot_euler=(0.35, 0, 0), bevel=0.006)
    bm_add_box(bm_tur_recess, (0.64, 0.145, 1.99), (0.23, 0.025, 0.075), rot_euler=(0.35, 0, 0))

    # Twin symmetrical, VERTICALLY-ALIGNED, FLUSH-RECESSED front sight shutters parallel to sloped glacis (+glacis_tilt!)
    glacis_tilt = math.atan2(0.62, 1.46)
    for sx in (-0.66, 0.66):
        y_surf = 1.46 - ((1.28 - 0.52) / 1.46) * 0.62
        bm_add_box(bm_fit, (sx, y_surf - 0.01, 1.28), (0.34, 0.055, 0.40), rot_euler=(glacis_tilt, 0, 0), bevel=0.008)
        bm_add_box(bm_tur_recess, (sx, y_surf + 0.012, 1.28), (0.25, 0.036, 0.30), rot_euler=(glacis_tilt, 0, 0))
        bm_add_box(bm_fit, (sx, y_surf + 0.020, 1.26), (0.21, 0.052, 0.22), rot_euler=(glacis_tilt + 0.14, 0, 0), bevel=0.006)

        # Lower front cheek electrical/junction box sitting flush on vertical lower chin (Z=0.36, Y=1.44)
        bm_add_box(bm_fit, (sx * 1.18, 1.43, 0.36), (0.26, 0.08, 0.22), bevel=0.010)

        # Tight, close-hugging front ladder grab rungs (ref8, ref11!)
        for rz in (0.18, 0.54, 0.90, 1.26, 1.62):
            ry = 1.46 if rz < 0.52 else (1.46 - ((rz - 0.52) / 1.46) * 0.62)
            rx = sx * 0.58
            bm_add_pipe_curve(bm_fit, [
                (rx - 0.09, ry - 0.025, rz),
                (rx - 0.09, ry + 0.038, rz),
                (rx + 0.09, ry + 0.038, rz),
                (rx + 0.09, ry - 0.025, rz),
            ], 0.012, segs=8)

    # Flush-mounted, rounded-corner watertight doors with subtle painted hinges & stamped X-embossing (ref9, ref12!)
    def add_flush_door(pos, rot_z, width=0.64, height=0.88):
        dm = Matrix.Translation(Vector(pos)) @ Matrix.Rotation(rot_z, 4, 'Z')
        # Thin flush rounded-corner door plate (tucked neatly onto wall, zero floating edges!)
        res = bmesh.ops.create_cube(bm_fit, size=1.0, matrix=dm @ Matrix.Diagonal((width, 0.048, height, 1.0)))
        bmesh.ops.bevel(bm_fit, geom=list({e for v in res["verts"] for e in v.link_edges}), offset=0.045, segments=3, affect='EDGES', clamp_overlap=True)
        # Subtle stamped X-embossing ribs (painted same body color, thin low relief)
        for s_sgn in (-1.0, 1.0):
            p0 = dm @ Vector((-width * 0.24, 0.025, -height * 0.26 * s_sgn))
            p1 = dm @ Vector((width * 0.24, 0.025, height * 0.26 * s_sgn))
            bm_add_cyl(bm_fit, p0, p1, 0.014, 0.014, segs=8)
        # Curved rain-drip eyebrow above door (ref9, ref12)
        bm_add_box(bm_fit, dm @ Vector((0, 0.028, height * 0.52)), (width * 0.92, 0.035, 0.024), rot_euler=(0, 0, rot_z), bevel=0.006)
        # Subtle painted hinges (NOT black cubes!) + neat dogging handle
        for dz in (-height * 0.26, height * 0.26):
            bm_add_box(bm_fit, dm @ Vector((width * 0.44, 0.028, dz)), (0.055, 0.032, 0.045), rot_euler=(0, 0, rot_z), bevel=0.005)
        bm_add_cyl(bm_fit, dm @ Vector((-width * 0.28, 0.042, 0.0)), dm @ Vector((-width * 0.13, 0.042, 0.0)), 0.011, 0.011, segs=8)
        # Compact vertical grab handle beside door
        bm_add_pipe_curve(bm_fit, [
            dm @ Vector((-width * 0.55, -0.02, -0.14)),
            dm @ Vector((-width * 0.55, 0.055, -0.14)),
            dm @ Vector((-width * 0.55, 0.055, 0.14)),
            dm @ Vector((-width * 0.55, -0.02, 0.14)),
        ], 0.012, segs=8)

    # Rear center watertight door (tucked flush into semicircular rear at Y=-1.43)
    add_flush_door((0.0, -1.43, 0.72), math.pi, width=0.62, height=0.92)
    # Port & Starboard flat-wall side doors (flush on X = ±1.34 flat vertical flanks!)
    add_flush_door((1.34, 0.22, 0.70), -math.pi * 0.5, width=0.66, height=0.88)
    add_flush_door((-1.34, 0.22, 0.70), math.pi * 0.5, width=0.66, height=0.88)
    # Rear-flank angled doors (flush on rear curve at ±62 deg)
    for s_x in (-1.0, 1.0):
        ang_d = math.radians(-122.0 if s_x < 0 else -58.0)
        dx = math.cos(ang_d) * 1.33
        dy = -0.10 + math.sin(ang_d) * 1.33
        add_flush_door((dx, dy, 0.70), ang_d - math.pi * 0.5, width=0.52, height=0.84)

    # Rear-left louvered exhaust vent cleanly clear of both rear & rear-left doors (ref9!)
    bm_add_box(bm_fit, (-0.42, -1.36, 0.32), (0.12, 0.10, 0.20), rot_euler=(0, 0, -0.30), bevel=0.008)
    bm_add_box(bm_tur_recess, (-0.44, -1.40, 0.29), (0.085, 0.025, 0.11), rot_euler=(0, 0, -0.30))

    # Tight, flush-mounted lower skirt step-rungs tucked cleanly on wall (zero floating overhang below skirt!)
    for px, py, rz in ((0.0, -1.44, math.pi), (1.345, 0.22, -math.pi * 0.5), (-1.345, 0.22, math.pi * 0.5)):
        rm = Matrix.Translation((px, py, 0.11)) @ Matrix.Rotation(rz, 4, 'Z')
        bm_add_pipe_curve(bm_fit, [
            rm @ Vector((-0.11, -0.02, 0.08)),
            rm @ Vector((-0.11, 0.045, 0.08)),
            rm @ Vector((-0.11, 0.045, -0.06)),
            rm @ Vector((0.11, 0.045, -0.06)),
            rm @ Vector((0.11, 0.045, 0.08)),
            rm @ Vector((0.11, -0.02, 0.08)),
        ], 0.011, segs=8)

    finalize_bmesh_object("MOUNT_Train_Fittings", bm_fit, mats["paint"], train, smooth_angle_deg=34.0)
    finalize_bmesh_object("MOUNT_Train_Trim", bm_tur_trim, mats["dark_trim"], train, smooth_angle_deg=30.0)
    finalize_bmesh_object("MOUNT_Train_Recess", bm_tur_recess, mats["dark_recess"], train, smooth_angle_deg=30.0)

    # --- ELEV: Readable satin gunmetal 76mm barrel + prominent bare-steel cooling plumbing + recoil cylinder ---
    bm_el_gm = bmesh.new()
    bm_el_steel = bmesh.new()
    bm_el_bore = bmesh.new()

    bm_add_cyl(bm_el_gm, (-0.25, 0.0, 0.0), (0.25, 0.0, 0.0), 0.32, 0.32, segs=28)
    # Heavy stepped recuperator/breech jacket (Y=0.05..1.58)
    bm_add_cyl(bm_el_gm, (0, 0.05, 0), (0, 1.38, 0), 0.165, 0.150, segs=32)
    bm_add_cyl(bm_el_gm, (0, 1.38, 0), (0, 1.60, 0), 0.150, 0.104, segs=32)
    for yr in (0.65, 0.96, 1.26):
        bm_add_torus_ring(bm_el_gm, (0, yr, 0), (0, 1, 0), 0.158, 0.009, segs_major=28, segs_minor=8)

    # Prominent lower hydraulic recoil cylinder + polished piston rod (ref7, ref8, ref11!)
    bm_add_cyl(bm_el_steel, (0, 0.05, -0.23), (0, 1.18, -0.23), 0.074, 0.070, segs=22)
    bm_add_cyl(bm_el_gm, (0, 1.18, -0.23), (0, 1.30, -0.23), 0.054, 0.044, segs=18)

    # Long tapered 76mm barrel with genuine hollow bore
    bm_add_cyl(bm_el_gm, (0, 1.58, 0), (0, 3.60, 0), 0.088, 0.074, segs=28)
    bm_add_hollow_tube(bm_el_gm, (0, 3.60, 0), (0, 4.44, 0), 0.074, 0.044, segs=28)
    bm_add_cyl(bm_el_bore, (0, 3.55, 0), (0, 3.65, 0), 0.043, 0.043, segs=18)

    # Heavy stepped muzzle collar + 3 machined barrel clamp collars (ref7, ref10, ref11)
    bm_add_hollow_tube(bm_el_gm, (0, 4.16, 0), (0, 4.39, 0), 0.106, 0.075, segs=28)
    for yc, rc in ((2.12, 0.112), (3.15, 0.100), (4.16, 0.108)):
        bm_add_cyl(bm_el_gm, (0, yc - 0.075, 0), (0, yc + 0.075, 0), rc, rc, segs=24)

    # Prominent bare-steel external water-cooling pipes (ref7, ref10, ref11!)
    # 1. Overhead/starboard main cooling feed pipe with crisp 90-deg elbow into mid-barrel collar
    bm_add_pipe_curve(bm_el_steel, [
        (0.115, 0.05, 0.155),
        (0.115, 2.04, 0.155),
        (0.085, 2.12, 0.145),
        (0.020, 2.12, 0.098),
    ], 0.028, segs=14)
    # 2. Twin prominent lower/side forward cooling conduits running to muzzle collar (Y=2.12..4.18)
    for sx in (-0.074, 0.074):
        bm_add_cyl(bm_el_steel, (sx, 2.12, -0.062), (sx, 4.18, -0.062), 0.025, 0.025, segs=14)
    # 3. Port-side upper breech sensor/cooling conduit (ref10)
    bm_add_cyl(bm_el_steel, (-0.115, 0.05, 0.13), (-0.115, 1.52, 0.11), 0.022, 0.022, segs=12)

    finalize_bmesh_object("MOUNT_Elev_Barrel", bm_el_gm, mats["gunmetal"], elev, smooth_angle_deg=35.0)
    finalize_bmesh_object("MOUNT_Elev_Cooling", bm_el_steel, mats["steel"], elev, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Elev_Bore", bm_el_bore, mats["bore"], elev, smooth_angle_deg=30.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 0.28), 1.56, 1.30, segs=12)
    bm_add_box(bm_far, (0, -0.04, 1.34), (2.68, 2.90, 1.98), bevel=0.22, bevel_segs=1)
    bm_add_cyl(bm_far, (0, 0.40, 1.30), (0, 4.82, 1.30), 0.14, 0.075, segs=8)
    finalize_bmesh_object("MOUNT_Far", bm_far, mats["paint"], root, smooth_angle_deg=45.0)

    export_gltf(os.path.join(out_dir, "ak176.gltf"))
    render_mount_views("ak176", elev_node=elev, elev_deg=34.0, radius=4.95, center=(0.0, 1.35, 1.25))


# ==============================================================================
#  5. TYPE 726-4 (18-TUBE, 3x6) OPEN-RACK DECOY LAUNCHER — PASS 2
# ==============================================================================

def build_type726_18():
    print("\n=== Building Type 726-4 (18-Tube) Decoy Launcher (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "type726_18")
    tex_dir = os.path.join(out_dir, "textures")
    # Clean pale PLAN grey with almost zero rust (matching ref14-ref18!)
    mats = create_material_library(tex_dir, "type726_18", seed_base=611, rust_strength=0.04, light_grey=True)

    root = new_empty("MOUNT")
    base = new_empty("MOUNT_Base", root)
    train = new_empty("MOUNT_Train", root, (0, 0, 0.34))
    elev = new_empty("MOUNT_Elev", train, (0, 0.0, 1.00))

    # --- BASE: Satin dark-grey steel 12-fin gusseted pedestal + light-grey turntable collar (ref15/ref17) ---
    bm_base_gm = bmesh.new()
    bm_base_ring = bmesh.new()

    bm_add_cyl(bm_base_gm, (0, 0, 0.0), (0, 0, 0.24), 0.48, 0.42, segs=36)
    for i in range(12):
        ang = 2.0 * math.pi * i / 12.0
        ca, sa = math.cos(ang), math.sin(ang)
        hw = 0.011
        tx, ty = -sa * hw, ca * hw
        pts = [
            Vector((ca * 0.40 + tx, sa * 0.40 + ty, 0.0)),
            Vector((ca * 0.58 + tx, sa * 0.58 + ty, 0.0)),
            Vector((ca * 0.43 + tx, sa * 0.43 + ty, 0.22)),
            Vector((ca * 0.40 - tx, sa * 0.40 - ty, 0.0)),
            Vector((ca * 0.58 - tx, sa * 0.58 - ty, 0.0)),
            Vector((ca * 0.43 - tx, sa * 0.43 - ty, 0.22)),
        ]
        vs = [bm_base_gm.verts.new(p) for p in pts]
        bm_base_gm.faces.new((vs[0], vs[1], vs[2]))
        bm_base_gm.faces.new((vs[5], vs[4], vs[3]))
        bm_base_gm.faces.new((vs[1], vs[4], vs[5], vs[2]))
        bm_base_gm.faces.new((vs[0], vs[3], vs[4], vs[1]))

    bm_add_cyl(bm_base_ring, (0, 0, 0.23), (0, 0, 0.29), 0.50, 0.50, segs=36)
    bm_add_cyl(bm_base_ring, (0, 0, 0.29), (0, 0, 0.35), 0.45, 0.45, segs=36)

    finalize_bmesh_object("MOUNT_Base_Pedestal", bm_base_gm, mats["gunmetal"], base, smooth_angle_deg=28.0)
    finalize_bmesh_object("MOUNT_Base_Ring", bm_base_ring, mats["paint"], base, smooth_angle_deg=32.0)

    # --- TRAIN: Yoke cheeks + oval stadium trunnion caps + 3-spoke red handwheels + smooth Bezier umbilical ---
    bm_tr = bmesh.new()
    bm_tr_trim = bmesh.new()
    bm_tr_red = bmesh.new()

    bm_add_box(bm_tr, (0, 0, 0.03), (1.56, 1.04, 0.06), bevel=0.008)

    for sx in (-0.745, 0.745):
        s_out = 1.0 if sx > 0 else -1.0
        hw = 0.032
        p_in = sx - s_out * hw
        p_out = sx + s_out * hw
        verts_in = [
            bm_tr.verts.new(Vector((p_in, -0.49, 0.05))),
            bm_tr.verts.new(Vector((p_in, 0.49, 0.05))),
            bm_tr.verts.new(Vector((p_in, 0.19, 1.10))),
            bm_tr.verts.new(Vector((p_in, -0.19, 1.10))),
        ]
        verts_out = [
            bm_tr.verts.new(Vector((p_out, -0.49, 0.05))),
            bm_tr.verts.new(Vector((p_out, 0.49, 0.05))),
            bm_tr.verts.new(Vector((p_out, 0.19, 1.10))),
            bm_tr.verts.new(Vector((p_out, -0.19, 1.10))),
        ]
        bm_tr.faces.new(list(reversed(verts_in)) if s_out > 0 else verts_in)
        bm_tr.faces.new(verts_out if s_out > 0 else list(reversed(verts_out)))
        for k in range(4):
            k2 = (k + 1) % 4
            if s_out > 0:
                bm_tr.faces.new((verts_in[k], verts_in[k2], verts_out[k2], verts_out[k]))
            else:
                bm_tr.faces.new((verts_in[k2], verts_in[k], verts_out[k], verts_out[k2]))

        # Subtle painted-over body-color perimeter rivet heads (NOT chunky black pegs!)
        for t in np.linspace(0.06, 0.94, 11):
            z_r = 0.06 + t * 1.00
            y_edge = 0.455 * (1.0 - t) + 0.16 * t
            for sy in (-y_edge, y_edge):
                bm_add_uv_sphere(bm_tr, (p_out + s_out * 0.003, sy, z_r), 0.0065, segs=6, rings=4)

        # Clean oval/stadium bolted trunnion flange plate + central bearing cap + rectangular gearbox cover (ref14/ref18!)
        bm_add_cyl(bm_tr, (p_out, 0, 1.04), (p_out + s_out * 0.045, 0, 1.04), 0.135, 0.132, segs=24)
        bm_add_cyl(bm_tr, (p_out, 0, 0.88), (p_out + s_out * 0.045, 0, 0.88), 0.135, 0.132, segs=24)
        bm_add_box(bm_tr, (p_out + s_out * 0.022, 0, 0.96), (0.045, 0.270, 0.16), bevel=0.008)
        # Rectangular raised gearbox cover + central circular bearing ring
        bm_add_box(bm_tr, (p_out + s_out * 0.068, 0, 0.93), (0.065, 0.155, 0.185), bevel=0.014, bevel_segs=2)
        bm_add_cyl(bm_tr_trim, (p_out + s_out * 0.098, 0, 1.00), (p_out + s_out * 0.115, 0, 1.00), 0.048, 0.048, segs=20)
        bm_add_cyl(bm_tr, (p_out + s_out * 0.112, 0, 1.00), (p_out + s_out * 0.122, 0, 1.00), 0.024, 0.024, segs=16)

        # 3-SPOKE dished red training handwheel on lower outer cheek (ref15/ref16!)
        bm_add_cyl(bm_tr_trim, (p_out, 0.18, 0.24), (p_out + s_out * 0.065, 0.18, 0.24), 0.022, 0.022, segs=12)
        bm_add_spoked_wheel(bm_tr_red, (p_out + s_out * 0.072, 0.18, 0.24), (s_out, 0, 0), r_wheel=0.122, r_rim=0.013, n_spokes=3, dish=0.018)

    # Upper rear small red 3-spoke elevation handwheel (ref14/ref18)
    bm_add_cyl(bm_tr_trim, (0.77, -0.22, 0.94), (0.84, -0.22, 0.94), 0.016, 0.016, segs=10)
    bm_add_spoked_wheel(bm_tr_red, (0.85, -0.22, 0.94), (1, 0, 0), r_wheel=0.075, r_rim=0.010, n_spokes=3, dish=0.012)

    # Twin lower riveted electronics cabinets (subtle painted rivets)
    for sx in (-0.36, 0.36):
        bm_add_box(bm_tr, (sx, 0.02, 0.22), (0.56, 0.44, 0.32), bevel=0.010)
        for rx in np.linspace(sx - 0.23, sx + 0.23, 7):
            bm_add_uv_sphere(bm_tr, (rx, 0.242, 0.35), 0.006, segs=6, rings=4)
            bm_add_uv_sphere(bm_tr, (rx, 0.242, 0.09), 0.006, segs=6, rings=4)

    # Smooth 24-segment Bezier armored umbilical conduit (zero kinks, ref15/ref16/ref17!)
    cable_pts = eval_cubic_bezier(
        (0.03, 0.16, 0.06),
        (0.05, 0.30, 0.24),
        (-0.18, 0.28, 0.56),
        (0.02, 0.15, 0.62),
        n=24
    )
    bm_add_pipe_curve(bm_tr_trim, cable_pts, 0.016, segs=12)

    finalize_bmesh_object("MOUNT_Train_Yoke", bm_tr, mats["paint"], train, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Train_Trim", bm_tr_trim, mats["dark_trim"], train, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Train_Red", bm_tr_red, mats["red_accent"], train, smooth_angle_deg=34.0)

    # --- ELEV: Beveled saddle + 18 hollow tubes with stepped outer muzzle collars & compact rear cam-locks ---
    bm_el = bmesh.new()
    bm_el_trim = bmesh.new()
    bm_el_bore = bmesh.new()
    bm_el_red = bmesh.new()

    bm_add_box(bm_el, (0, 0, 0.0), (1.38, 0.46, 0.72), bevel=0.020, bevel_segs=2)
    # Subtle painted-over rivets on saddle
    for rx in np.linspace(-0.63, 0.63, 13):
        bm_add_uv_sphere(bm_el, (rx, -0.20, 0.362), 0.0065, segs=6, rings=4)
        bm_add_uv_sphere(bm_el, (rx, 0.20, 0.362), 0.0065, segs=6, rings=4)
    for rz in np.linspace(-0.31, 0.31, 8):
        for sx in (-0.692, 0.692):
            bm_add_uv_sphere(bm_el, (sx, -0.20, rz), 0.0065, segs=6, rings=4)
            bm_add_uv_sphere(bm_el, (sx, 0.20, rz), 0.0065, segs=6, rings=4)

    bm_add_box(bm_el, (0.0, 0.0, -0.42), (0.54, 0.30, 0.16), bevel=0.010)
    bm_add_box(bm_el_trim, (0.02, 0.155, -0.39), (0.08, 0.02, 0.08), bevel=0.003)

    xs = np.linspace(-0.54, 0.54, 6)
    zs = (-0.225, 0.0, 0.225)
    muzzle_idx = 1
    for zt in zs:
        for xt in xs:
            # Thin-walled light-grey launch tube (R_out=0.083, R_in=0.074 -> crisp thin rim!)
            bm_add_hollow_tube(bm_el, (xt, -0.80, zt), (xt, 1.07, zt), 0.083, 0.074, segs=24, back_cap=True)
            # Distinct stepped outer reinforcing muzzle collar in body paint (ref14/ref15/ref17!)
            bm_add_hollow_tube(bm_el, (xt, 0.96, zt), (xt, 1.06, zt), 0.093, 0.082, segs=24, back_cap=False)
            # Deep dark hollow metallic bore liner set inside tube (NOT a thick black front sticker!)
            bm_add_hollow_tube(bm_el_bore, (xt, -0.74, zt), (xt, 1.05, zt), 0.0735, 0.0715, segs=20, back_cap=True)

            # Stepped rear breech collar ring (ref13/ref14/ref18!)
            bm_add_cyl(bm_el, (xt, -0.82, zt), (xt, -0.70, zt), 0.090, 0.088, segs=22)
            # Compact low-profile red circular cam-lock cap + slender tapered lever (ref13/ref14/ref18)
            bm_add_cyl(bm_el_red, (xt, -0.76, zt + 0.086), (xt, -0.76, zt + 0.106), 0.026, 0.024, segs=14)
            bm_add_cyl(bm_el_red, (xt + 0.016, -0.76, zt + 0.096), (xt + 0.016, -0.885, zt + 0.096), 0.006, 0.004, segs=8)

            new_empty(f"MOUNT_Muzzle_{muzzle_idx:02d}", elev, (xt, 1.08, zt))
            muzzle_idx += 1

    finalize_bmesh_object("MOUNT_Elev_Tubes", bm_el, mats["paint"], elev, smooth_angle_deg=32.0)
    finalize_bmesh_object("MOUNT_Elev_Trim", bm_el_trim, mats["dark_trim"], elev, smooth_angle_deg=30.0)
    finalize_bmesh_object("MOUNT_Elev_Bore", bm_el_bore, mats["bore"], elev, smooth_angle_deg=30.0)
    finalize_bmesh_object("MOUNT_Elev_Red", bm_el_red, mats["red_accent"], elev, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 0.34), 0.56, 0.44, segs=10)
    bm_add_box(bm_far, (0, 0, 0.86), (1.50, 0.90, 1.04))
    bm_add_box(bm_far, (0, 0.12, 1.34), (1.36, 1.88, 0.68))
    finalize_bmesh_object("MOUNT_Far", bm_far, mats["paint"], root, smooth_angle_deg=45.0)

    export_gltf(os.path.join(out_dir, "type726_18.gltf"))
    render_mount_views("type726_18", elev_node=elev, elev_deg=24.0, radius=2.75, center=(0.0, 0.06, 1.04))


# ==============================================================================
#  EXPORT & STUDIO + ORTHO RENDERING
# ==============================================================================

def wire_uv2_ao_to_material(mat, ao_img):
    """Wires baked 3D geometry AO image on UV2 into glTF Material Output -> Occlusion (matches ModelRig.cs AOOnUV2)."""
    nt = mat.node_tree
    # Ensure existing UV1 texture nodes explicitly bind UVMap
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

    # Remove any previous glTF Material Output group so Occlusion comes exclusively from UV2 baked AO
    for node in list(nt.nodes):
        if node.type == 'GROUP' and node.node_tree and node.node_tree.name == "glTF Material Output":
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


def bake_uv2_ao(tex_dir, prefix, ao_size=1024, samples=32):
    """Unwraps non-overlapping UV2 atlas across all LOD0 meshes and bakes 3D Cycles crevice AO to <prefix>_ao.png."""
    meshes = [o for o in bpy.data.objects if o.type == 'MESH' and o.name != "MOUNT_Far" and len(o.data.polygons) > 0]
    if not meshes:
        return

    ao_path = os.path.join(tex_dir, f"{prefix}_ao.png")
    ao_img = bpy.data.images.new(f"{prefix}_ao", width=ao_size, height=ao_size)
    ao_img.colorspace_settings.name = 'Non-Color'
    ao_img.generated_color = (1.0, 1.0, 1.0, 1.0)

    # Wire UV2 AO node into every used material and mark it active for Cycles bake
    wired_mats = set()
    for ob in meshes:
        for mat in ob.data.materials:
            if mat is not None and mat not in wired_mats:
                wire_uv2_ao_to_material(mat, ao_img)
                wired_mats.add(mat)

    # Ensure UVMap + UV2 exist on every LOD0 mesh, then pack non-overlapping UV2 atlas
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

    # Hide MOUNT_Far during AO bake so it doesn't shadow LOD0
    far = bpy.data.objects.get("MOUNT_Far")
    if far:
        far.hide_render = True
        far.hide_viewport = True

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

    if sc.world is None:
        sc.world = bpy.data.worlds.new("BakeWorld")
    sc.world.light_settings.distance = 1.6
    sc.render.bake.margin = 4

    bpy.ops.object.select_all(action='DESELECT')
    for ob in meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=4)

    # Gentle crevice floor lift so deep recesses read rich rather than pitch-black
    px = np.array(ao_img.pixels[:], dtype=np.float32).reshape(-1, 4)
    px[:, :3] = 0.32 + 0.68 * px[:, :3]
    ao_img.pixels.foreach_set(px.ravel())
    ao_img.update()
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()
    print(f"  Baked 3D UV2 AO ({ao_size}x{ao_size}, {samples} spp) -> {ao_path}")

    if far:
        far.hide_viewport = False
        far.hide_render = False


def export_gltf(gltf_path):
    os.makedirs(os.path.dirname(gltf_path), exist_ok=True)
    prefix = os.path.splitext(os.path.basename(gltf_path))[0]
    tex_dir = os.path.join(os.path.dirname(gltf_path), "textures")
    bake_uv2_ao(tex_dir, prefix, ao_size=1024, samples=32)
    deps = bpy.context.evaluated_depsgraph_get()
    tri_main, tri_far = 0, 0
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            ev = obj.evaluated_get(deps)
            m = ev.to_mesh()
            m.calc_loop_triangles()
            if obj.name == "MOUNT_Far":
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


def setup_render_studio():
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Base Contrast'
    scene.view_settings.exposure = 0.08

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    bg = nt.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.16, 0.18, 0.21, 1.0)
    bg.inputs["Strength"].default_value = 0.85

    def add_light(name, ltype, loc, rot_deg, energy, color=(1, 1, 1), size=3.0):
        ld = bpy.data.lights.new(name, type=ltype)
        ld.energy = energy
        ld.color = color
        if ltype == 'AREA':
            ld.size = size
        elif ltype == 'SUN':
            ld.angle = math.radians(3.0)
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = Euler([math.radians(a) for a in rot_deg], 'XYZ')

    add_light("KeySun", 'SUN', (6, 8, 10), (50, 0, -145), 3.8, (1.0, 0.98, 0.94))
    add_light("FillSky", 'AREA', (-6, 5, 5), (60, 0, -45), 165.0, (0.78, 0.88, 1.0), size=6.5)
    add_light("RimLight", 'AREA', (3, -7, 4), (72, 0, 20), 125.0, (0.96, 0.97, 1.0), size=5.5)

    far = bpy.data.objects.get("MOUNT_Far")
    if far:
        far.hide_render = True

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    return cam


def aim_camera(cam, eye, target, ortho=False, ortho_scale=3.0, lens=52.0):
    cam.location = Vector(eye)
    direction = Vector(target) - Vector(eye)
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    if ortho:
        cam.data.type = 'ORTHO'
        cam.data.ortho_scale = ortho_scale
    else:
        cam.data.type = 'PERSP'
        cam.data.lens = lens


def render_mount_views(prefix, elev_node=None, elev_deg=30.0, radius=2.5, center=(0, 0, 1.0), keep_elev_on_34=False):
    cam = setup_render_studio()
    cx, cy, cz = center
    scene = bpy.context.scene

    # 1. Front 3/4 Beauty
    if elev_node is not None and not keep_elev_on_34:
        elev_node.rotation_euler = Euler((0.0, 0.0, 0.0), 'XYZ')
    aim_camera(cam, (cx + radius * 1.18, cy + radius * 1.38, cz + radius * 0.50), (cx, cy, cz), ortho=False, lens=50.0)
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_1_front34.png")
    bpy.ops.render.render(write_still=True)

    # 2. Rear 3/4 Detail
    aim_camera(cam, (cx - radius * 1.18, cy - radius * 1.38, cz + radius * 0.52), (cx, cy, cz), ortho=False, lens=50.0)
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_2_rear34.png")
    bpy.ops.render.render(write_still=True)

    # 3. Ortho Side (elevated sweep verification!)
    if elev_node is not None:
        elev_node.rotation_euler = Euler((math.radians(elev_deg), 0.0, 0.0), 'XYZ')
    aim_camera(cam, (cx + radius * 2.5, cy, cz + 0.10), (cx, cy, cz + 0.10), ortho=True, ortho_scale=radius * 1.65)
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_3_ortho_side_elev.png")
    bpy.ops.render.render(write_still=True)

    # 4. Ortho Front
    if elev_node is not None and not keep_elev_on_34:
        elev_node.rotation_euler = Euler((0.0, 0.0, 0.0), 'XYZ')
    aim_camera(cam, (cx, cy + radius * 2.5, cz), (cx, cy, cz), ortho=True, ortho_scale=radius * 1.48)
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
        ("ak630", build_ak630),
        ("mr123", build_mr123),
        ("kolonka1", build_kolonka1),
        ("ak176", build_ak176),
        ("type726_18", build_type726_18),
    ]
    for name, fn in builders:
        if only is None or name in only:
            fn()
    print("\nALL PASS 2 YUZHAO MOUNTS BUILT & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
