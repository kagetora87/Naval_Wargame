r"""
AAA Modular Naval Sensor Suite — AN/SLQ-32(V)3, Type 364 & AN/SPY-1D (PASS 2 AAA POLISH)
Addresses EVERY P0 & P1 finding from AAA Visual Critic Pass 1:
  - AN/SLQ-32(V)3: Stockier squat pedestal (0.64m), wider V-wedge planform with flush rear cover
    (zero dark trench), lower flat radome ~18% wider than upper beveled half-barrel radome,
    body-color cool USN Haze Grey nose bay & smooth lower ESM drum, 5 deep gusset ribs per side,
    cool USN Haze Grey Nano Banana 3 paint calibration, slender lifting eyebolts, balanced fill light.
  - Type 364: 100% seamless fiberglass composite dome (zero plate seams, zero equatorial bead ring,
    zero north-pole frustum cap), shorter squatter base collar (0.24m), low-contrast painted collar
    clamps, cantilevered waveguide/insulator stack 100% clear of the dome underside, uncropped framing.
  - AN/SPY-1D: Sleek thin octagon (0.19m thick, ~5.2% ratio) with narrow single 45-deg chamfered rim
    (no Oreo double-step), cohesive warm off-white/khaki-grey seamless composite face & bezel,
    48 small low-profile painted perimeter bolts, 4 sleek flat vertical pad-eye tabs with real
    through-holes inset cleanly inside the bolt ring, uncropped framing.
"""

import os
import sys
import math
import shutil
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ASSETS_ROOT = r"D:\Naval Wargame\assets\radars"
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


def prepare_ddg51_nb3_haze_grey(tex_dir, prefix, cool_lift=True):
    """Copies the upgraded Nano Banana 3 DDG-51 PBR normal/ORM maps and calibrates cool USN Haze Grey albedo."""
    os.makedirs(tex_dir, exist_ok=True)
    p_nrm = os.path.join(tex_dir, f"{prefix}_paint_normal.png")
    p_orm = os.path.join(tex_dir, f"{prefix}_paint_orm.png")
    p_alb = os.path.join(tex_dir, f"{prefix}_paint_albedo.png")
    shutil.copy2(os.path.join(DDG51_TEX_DIR, "paint_normal.png"), p_nrm)
    shutil.copy2(os.path.join(DDG51_TEX_DIR, "paint_orm.png"), p_orm)

    src_alb = os.path.join(DDG51_TEX_DIR, "paint_albedo.png")
    if cool_lift:
        # Calibrate DDG-51 Nano Banana 3 base to crisp cool USN Haze Grey (~0.55, 0.58, 0.62) for strong radome contrast!
        img = bpy.data.images.load(src_alb)
        w, h = img.size
        px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
        rgb = np.flipud(px[:, :, :3])
        mean_l = float(rgb.mean())
        detail = (rgb - mean_l) * 0.48
        target = np.array([0.55, 0.58, 0.62], dtype=np.float32)
        out_rgb = np.clip(target + detail, 0.0, 1.0)
        bpy.data.images.remove(img)
        save_np_png(out_rgb, p_alb, True)
    else:
        shutil.copy2(src_alb, p_alb)
    return p_alb, p_nrm, p_orm


def generate_seamless_composite_pbr(tex_dir, prefix, tag, base_srgb, seed_base=100, roughness_base=0.45):
    """Generates 100% seamless, rust-free dielectric composite / fiberglass radome PBR maps (ZERO plate seams!)."""
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024
    # Strictly tileable seamless subtle composite micro-texture (zero straight seam lines!)
    nc = value_noise_2d(S, S, 180, seed=seed_base + 1)
    nm = value_noise_2d(S, S, 48, seed=seed_base + 2)
    nf = value_noise_2d(S, S, 8, seed=seed_base + 3)

    alb = np.ones((S, S, 3), dtype=np.float32) * np.array(base_srgb, dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * 0.022 + (nm[:, :, None] - 0.5) * 0.010 + (nf[:, :, None] - 0.5) * 0.005

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.008 + (nf - 0.5) * 0.006
    ao = np.ones((S, S), dtype=np.float32) * (0.99 + (nc - 0.5) * 0.02)
    rough = np.ones((S, S), dtype=np.float32) * roughness_base + (nc - 0.5) * 0.07 + (nm - 0.5) * 0.04
    metal = np.zeros((S, S), dtype=np.float32)

    p_alb = os.path.join(tex_dir, f"{prefix}_{tag}_albedo.png")
    p_nrm = os.path.join(tex_dir, f"{prefix}_{tag}_normal.png")
    p_orm = os.path.join(tex_dir, f"{prefix}_{tag}_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(height_to_normal(height, 1.1), p_nrm, False)
    save_np_png(np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.22, 0.85), metal], axis=-1), p_orm, False)
    return p_alb, p_nrm, p_orm


def generate_plan_paint_pbr(tex_dir, prefix, base_srgb=(0.68, 0.71, 0.74), seed_base=200):
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024
    nc = value_noise_2d(S, S, 160, seed=seed_base + 1)
    nm = value_noise_2d(S, S, 48, seed=seed_base + 2)
    nf = value_noise_2d(S, S, 8, seed=seed_base + 3)

    alb = np.ones((S, S, 3), dtype=np.float32) * np.array(base_srgb, dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * 0.032 + (nm[:, :, None] - 0.5) * 0.014 + (nf[:, :, None] - 0.5) * 0.006

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.012 + (nf - 0.5) * 0.007
    ao = np.ones((S, S), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.03)
    rough = np.ones((S, S), dtype=np.float32) * 0.45 + (nc - 0.5) * 0.10
    metal = np.ones((S, S), dtype=np.float32) * 0.10

    p_alb = os.path.join(tex_dir, f"{prefix}_paint_albedo.png")
    p_nrm = os.path.join(tex_dir, f"{prefix}_paint_normal.png")
    p_orm = os.path.join(tex_dir, f"{prefix}_paint_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(height_to_normal(height, 1.3), p_nrm, False)
    save_np_png(np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.22, 0.88), metal], axis=-1), p_orm, False)
    return p_alb, p_nrm, p_orm


def make_pbr_mat(name, alb_path, nrm_path, orm_path, normal_strength=0.60):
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

def new_empty(name, parent=None, loc=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = Vector(loc)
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


def bm_add_torus_ring(bm, center, axis_vec, r_major, r_minor, segs_major=28, segs_minor=10, arc_start=0.0, arc_end=2.0 * math.pi):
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


def bm_add_beveled_half_cyl(bm, center, axis_dir, out_dir, radius, length, segs=24, end_chamfer=0.022):
    """Smooth half-cylinder radome pod with chamfered end-caps (zero hard primitive cylinder edges!)."""
    c = Vector(center)
    ax = Vector(axis_dir).normalized()
    od = Vector(out_dir).normalized()
    sd = ax.cross(od).normalized()
    od = sd.cross(ax).normalized()
    hl = length * 0.5

    stations = [
        (-hl, radius - end_chamfer),
        (-hl + end_chamfer, radius),
        (hl - end_chamfer, radius),
        (hl, radius - end_chamfer),
    ]
    rings = []
    for pos_a, rad in stations:
        ring = []
        for i in range(segs + 1):
            ang = -math.pi * 0.5 + math.pi * (i / segs)
            local = od * (math.cos(ang) * rad) + sd * (math.sin(ang) * rad)
            ring.append(bm.verts.new(c + ax * pos_a + local))
        rings.append(ring)

    for ir in range(len(rings) - 1):
        for i in range(segs):
            bm.faces.new((rings[ir][i], rings[ir][i + 1], rings[ir + 1][i + 1], rings[ir + 1][i]))
        bm.faces.new((rings[ir][-1], rings[ir][0], rings[ir + 1][0], rings[ir + 1][-1]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def bm_add_extruded_poly(bm, pts_2d, z0, z1, bevel=0.0):
    v0 = [bm.verts.new(Vector((x, y, z0))) for (x, y) in pts_2d]
    v1 = [bm.verts.new(Vector((x, y, z1))) for (x, y) in pts_2d]
    n = len(pts_2d)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v0[i], v0[j], v1[j], v1[i]))
    bm.faces.new(list(reversed(v0)))
    bm.faces.new(v1)
    if bevel > 0.0:
        edges = list({e for v in (v0 + v1) for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)


def bm_add_flat_padeye(bm, center, thickness_x=0.028, height_z=0.145, proj_y=0.095, hole_r=0.028, segs=18):
    """Creates a realistic flat vertical steel padeye tab protruding along +Y with a real circular through-hole along X!"""
    cx, cy, cz = center
    hx = thickness_x * 0.5
    r_out = height_z * 0.5
    # Center of circular lug eye
    eye_y = cy + proj_y - r_out
    # Build outer ring + inner hole ring on both -hx and +hx faces
    # Outer boundary: square base at cy (z = cz ± r_out) transitioning to semicircular tip around (eye_y, cz)
    outer_2d = []
    # Semicircle from -90 deg to +90 deg on +Y side
    for i in range(segs + 1):
        a = -math.pi * 0.5 + math.pi * (i / segs)
        outer_2d.append((eye_y + math.cos(a) * r_out, cz + math.sin(a) * r_out))
    # Add back corners at cy
    outer_2d.append((cy, cz + r_out))
    outer_2d.append((cy, cz - r_out))

    # Build clean ring bridge around the circular hole using 20-segment radial ring between hole_r and outer contour!
    n_ring = 20
    vo_l, vo_r, vi_l, vi_r = [], [], [], []
    for i in range(n_ring):
        a = 2.0 * math.pi * i / n_ring
        ca, sa = math.cos(a), math.sin(a)
        # Inner hole vertex
        iy = eye_y + ca * hole_r
        iz = cz + sa * hole_r
        # Outer vertex: circular on +Y half, clipped/squared to back mounting plane cy on -Y half
        if ca >= 0.0:
            oy = eye_y + ca * r_out
            oz = cz + sa * r_out
        else:
            oy = max(cy, eye_y + ca * r_out * 1.35)
            oz = max(cz - r_out, min(cz + r_out, cz + sa * r_out * 1.15))
        vi_l.append(bm.verts.new(Vector((cx - hx, iy, iz))))
        vi_r.append(bm.verts.new(Vector((cx + hx, iy, iz))))
        vo_l.append(bm.verts.new(Vector((cx - hx, oy, oz))))
        vo_r.append(bm.verts.new(Vector((cx + hx, oy, oz))))

    for i in range(n_ring):
        j = (i + 1) % n_ring
        # Left & right flat tab faces
        bm.faces.new((vo_l[i], vo_l[j], vi_l[j], vi_l[i]))
        bm.faces.new((vi_r[i], vi_r[j], vo_r[j], vo_r[i]))
        # Outer perimeter rim
        bm.faces.new((vo_l[j], vo_l[i], vo_r[i], vo_r[j]))
        # Inner through-hole wall
        bm.faces.new((vi_l[i], vi_l[j], vi_r[j], vi_r[i]))


# ==============================================================================
#  1. AN/SLQ-32(V)3 ELECTRONIC WARFARE SUITE — PASS 2
# ==============================================================================

def build_slq32():
    print("\n=== Building AN/SLQ-32(V)3 EW Suite (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "slq32")
    tex_dir = os.path.join(out_dir, "textures")

    # Cool USN Haze Grey steel (~0.55, 0.58, 0.62) vs bright satin off-white fiberglass radomes (0.86, 0.87, 0.86)!
    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "slq32", cool_lift=True)
    radome_paths = generate_seamless_composite_pbr(tex_dir, "slq32", "radome", (0.86, 0.87, 0.86), seed_base=711, roughness_base=0.28)

    mat_paint = make_pbr_mat("SLQ32_Paint", *paint_paths, normal_strength=0.40)
    mat_radome = make_pbr_mat("SLQ32_Radome", *radome_paths, normal_strength=0.28)
    mat_steel = make_solid_mat("SLQ32_Steel", (0.58, 0.61, 0.64), metallic=0.72, roughness=0.34)
    mat_gasket = make_solid_mat("SLQ32_Gasket", (0.16, 0.17, 0.19), metallic=0.05, roughness=0.72)

    root = new_empty("SLQ32")
    base = new_empty("SLQ32_Base", root)

    bm_steel = bmesh.new()
    bm_rad = bmesh.new()
    bm_hw = bmesh.new()
    bm_gask = bmesh.new()

    # --- A. Squat, Stocky Square Welded Deck Pedestal (0.84 x 0.84 x 0.64m, ~0.8x head height, ref1!) ---
    bm_add_box(bm_steel, (0, 0, 0.022), (0.88, 0.88, 0.044), bevel=0.008)
    bm_add_box(bm_steel, (0, 0, 0.34), (0.84, 0.84, 0.61), bevel=0.012)
    bm_add_box(bm_steel, (0, 0, 0.65), (0.88, 0.88, 0.036), bevel=0.006)

    # Twin SINGLE-MESH extruded oval/stadium watertight inspection hatches on ±X flanks (ZERO coplanar Z-fighting!)
    for sx in (-0.422, 0.422):
        s_out = 1.0 if sx > 0 else -1.0
        # Build clean 24-vertex stadium contour in Y-Z plane, extrude outward along X
        stad_yz = []
        for k in range(13):
            a = math.pi * k / 12.0
            stad_yz.append((math.cos(a) * 0.145, 0.46 + math.sin(a) * 0.145))
        for k in range(13):
            a = math.pi + math.pi * k / 12.0
            stad_yz.append((math.cos(a) * 0.145, 0.21 + math.sin(a) * 0.145))
        v_in = [bm_steel.verts.new(Vector((sx, y, z))) for (y, z) in stad_yz]
        v_out = [bm_steel.verts.new(Vector((sx + s_out * 0.022, y, z))) for (y, z) in stad_yz]
        n_s = len(stad_yz)
        for i in range(n_s):
            j = (i + 1) % n_s
            bm_steel.faces.new((v_in[i], v_in[j], v_out[j], v_out[i]) if s_out > 0 else (v_in[j], v_in[i], v_out[i], v_out[j]))
        bm_steel.faces.new(v_out if s_out > 0 else list(reversed(v_out)))

        bolt_pts = []
        for k in range(6):
            a = math.pi * k / 5.0
            bolt_pts.append((math.cos(a) * 0.122, 0.46 + math.sin(a) * 0.122))
        for k in range(6):
            a = math.pi + math.pi * k / 5.0
            bolt_pts.append((math.cos(a) * 0.122, 0.21 + math.sin(a) * 0.122))
        for z_mid in (0.29, 0.38):
            bolt_pts.append((-0.122, z_mid))
            bolt_pts.append((0.122, z_mid))
        for (by, bz) in bolt_pts:
            bm_add_cyl(bm_hw, (sx + s_out * 0.020, by, bz), (sx + s_out * 0.034, by, bz), 0.010, 0.010, segs=6)

    # --- B. Flared Gusseted Transition Collar (Z=0.66..1.00m) with 5 DEEP Gusset Ribs per Side (ref1!) ---
    v_bot = [bm_steel.verts.new(Vector((x, y, 0.66))) for x, y in [(-0.42, -0.42), (0.42, -0.42), (0.42, 0.42), (-0.42, 0.42)]]
    v_top = [bm_steel.verts.new(Vector((x, y, 1.00))) for x, y in [(-0.58, -0.44), (0.58, -0.44), (0.58, 0.44), (-0.58, 0.44)]]
    for i in range(4):
        j = (i + 1) % 4
        bm_steel.faces.new((v_bot[i], v_bot[j], v_top[j], v_top[i]))
    bm_steel.faces.new(list(reversed(v_bot)))
    bm_steel.faces.new(v_top)

    # 5 prominent, deeply sculpted vertical triangular stiffening gussets per flank (ref1!)
    for sx_s in (-1.0, 1.0):
        for gy in np.linspace(-0.34, 0.34, 5):
            hw = 0.014
            pts = [
                Vector((sx_s * 0.41, gy - hw, 0.665)),
                Vector((sx_s * 0.66, gy - hw, 1.00)),
                Vector((sx_s * 0.41, gy - hw, 1.00)),
                Vector((sx_s * 0.41, gy + hw, 0.665)),
                Vector((sx_s * 0.66, gy + hw, 1.00)),
                Vector((sx_s * 0.41, gy + hw, 1.00)),
            ]
            vs = [bm_steel.verts.new(p) for p in pts]
            bm_steel.faces.new((vs[0], vs[1], vs[2]) if sx_s > 0 else (vs[2], vs[1], vs[0]))
            bm_steel.faces.new((vs[5], vs[4], vs[3]) if sx_s > 0 else (vs[3], vs[4], vs[5]))
            bm_steel.faces.new((vs[0], vs[3], vs[4], vs[1]) if sx_s > 0 else (vs[1], vs[4], vs[3], vs[0]))

    # Bolted rectangular inspection cover plates on front & rear collar faces (ref1/ref4/ref5)
    for sy_s in (-1.0, 1.0):
        bm_add_box(bm_steel, (0, sy_s * 0.44, 0.82), (0.54, 0.032, 0.22), rot_euler=(sy_s * -0.06, 0, 0), bevel=0.005)
        for bx in np.linspace(-0.22, 0.22, 5):
            for bz in (0.74, 0.90):
                bm_add_cyl(bm_hw, (bx, sy_s * 0.45, bz), (bx, sy_s * 0.464, bz), 0.009, 0.009, segs=6)

    # --- C. Cohesive V-Wedge Armored Upper Housing (ZERO notched rear step!) ---
    wedge_pts = [
        (-0.31, 0.58),
        (0.31, 0.58),
        (1.16, -0.02),
        (1.16, -0.40),
        (-1.16, -0.40),
        (-1.16, -0.02),
    ]
    bm_add_extruded_poly(bm_steel, wedge_pts, 1.00, 1.78, bevel=0.024)

    # Flush rear service access panel on back wall (subtle low-relief cover, zero notched box!)
    bm_add_box(bm_steel, (0.0, -0.415, 1.39), (1.96, 0.032, 0.66), bevel=0.010, bevel_segs=2)

    # 4 slender forged steel lifting eyebolts on smooth roof (ref1/ref6!)
    for ex, ey in ((-0.25, 0.42), (0.25, 0.42), (-0.54, -0.22), (0.54, -0.22)):
        bm_add_cyl(bm_hw, (ex, ey, 1.77), (ex, ey, 1.795), 0.013, 0.011, segs=12)
        bm_add_torus_ring(bm_hw, (ex, ey, 1.82), (0, 1, 0), 0.025, 0.0055, segs_major=18, segs_minor=8)

    # --- D. Center Nose Sensor Bay in Body-Color Cool USN Haze Grey + Crisp Gasket Trim ---
    bm_add_box(bm_steel, (0.0, 0.585, 1.39), (0.52, 0.036, 0.64), bevel=0.012)
    bm_add_box(bm_gask, (0.0, 0.598, 1.39), (0.42, 0.012, 0.54))
    for bx in np.linspace(-0.22, 0.22, 5):
        bm_add_cyl(bm_hw, (bx, 0.60, 1.68), (bx, 0.612, 1.68), 0.007, 0.007, segs=6)
        bm_add_cyl(bm_hw, (bx, 0.60, 1.10), (bx, 0.612, 1.10), 0.007, 0.007, segs=6)
    bm_add_beveled_half_cyl(bm_rad, (0.0, 0.602, 1.50), (0, 0, 1), (0, 1, 0), radius=0.138, length=0.24, segs=24, end_chamfer=0.014)
    bm_add_box(bm_steel, (0.0, 0.604, 1.24), (0.34, 0.022, 0.22), bevel=0.005)
    bm_add_beveled_half_cyl(bm_rad, (0.0, 0.612, 1.23), (0, 0, 1), (0, 1, 0), radius=0.162, length=0.145, segs=24, end_chamfer=0.012)
    bm_add_beveled_half_cyl(bm_gask, (0.0, 0.610, 1.155), (0, 0, 1), (0, 1, 0), radius=0.170, length=0.018, segs=24, end_chamfer=0.004)

    # --- E. Twin Angled Side Wing ECM/ESM Arrays + Dark Neoprene Weather Gaskets ---
    for s_x in (-1.0, 1.0):
        p_in = Vector((s_x * 0.31, 0.58, 0.0))
        p_out = Vector((s_x * 1.16, -0.02, 0.0))
        wing_vec = (p_out - p_in).normalized()
        wing_mid = (p_in + p_out) * 0.5
        out_n = Vector((s_x * 0.60, 0.85, 0.0)).normalized()
        wing_ang = math.atan2(out_n.y, out_n.x) - math.pi * 0.5

        pod_c = Vector((wing_mid.x, wing_mid.y, 1.58)) + wing_vec * 0.055 + out_n * 0.012
        bm_add_beveled_half_cyl(bm_rad, pod_c, wing_vec, out_n, radius=0.130, length=0.68, segs=24, end_chamfer=0.024)

        # Thin dark weather gasket behind lower flat radome
        gask_c = Vector((wing_mid.x, wing_mid.y, 1.23)) - wing_vec * 0.015 + out_n * 0.006
        bm_add_box(bm_gask, gask_c, (0.84, 0.016, 0.36), rot_euler=(0, 0, wing_ang))
        arr_c = Vector((wing_mid.x, wing_mid.y, 1.23)) - wing_vec * 0.015 + out_n * 0.034
        bm_add_box(bm_rad, arr_c, (0.82, 0.062, 0.34), rot_euler=(0, 0, wing_ang), bevel=0.014, bevel_segs=2)

    # Small uv_scale=0.11 keeps the Nano Banana 3 paint grain crisp without wrapping arbitrary seam lines across bevels!
    finalize_bmesh_object("SLQ32_Base_Housing", bm_steel, mat_paint, base, smooth_angle_deg=34.0, uv_scale=0.11)
    finalize_bmesh_object("SLQ32_Base_Radomes", bm_rad, mat_radome, base, smooth_angle_deg=42.0, uv_scale=0.35)
    finalize_bmesh_object("SLQ32_Base_Hardware", bm_hw, mat_steel, base, smooth_angle_deg=32.0)
    finalize_bmesh_object("SLQ32_Base_Gaskets", bm_gask, mat_gasket, base, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_box(bm_far, (0, 0, 0.50), (0.86, 0.86, 1.00))
    bm_add_extruded_poly(bm_far, wedge_pts, 1.00, 1.78)
    finalize_bmesh_object("SLQ32_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render("slq32", os.path.join(out_dir, "slq32.gltf"), radius=2.75, center=(0.0, 0.04, 0.92), ortho_top=True)


# ==============================================================================
#  2. TYPE 364 ("SEAGULL-C" / SR64) MASTHEAD RADOME RADAR — PASS 2
# ==============================================================================

def build_type364():
    print("\n=== Building PLAN Type 364 Radome Radar (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "type364")
    tex_dir = os.path.join(out_dir, "textures")

    # Distinct PBR material separation: matte PLAN haze-grey steel collar vs bright semi-gloss fiberglass gelcoat dome!
    paint_paths = generate_plan_paint_pbr(tex_dir, "type364", (0.58, 0.62, 0.66), seed_base=821)
    radome_paths = generate_seamless_composite_pbr(tex_dir, "type364", "radome", (0.88, 0.89, 0.90), seed_base=831, roughness_base=0.25)

    mat_paint = make_pbr_mat("Type364_Paint", *paint_paths, normal_strength=0.45)
    mat_radome = make_pbr_mat("Type364_Radome", *radome_paths, normal_strength=0.18)
    mat_hw = make_solid_mat("Type364_Hardware", (0.48, 0.51, 0.54), metallic=0.65, roughness=0.36)
    mat_gasket = make_solid_mat("Type364_Gasket", (0.14, 0.15, 0.17), metallic=0.04, roughness=0.72)

    root = new_empty("Type364")
    base = new_empty("Type364_Base", root)

    bm_col = bmesh.new()
    bm_dome = bmesh.new()
    bm_hw = bmesh.new()
    bm_gask = bmesh.new()

    # --- A. Shorter, Squatter Stepped Base Collar (Z=0.00..0.24m) + Dark Neoprene Seal Gasket ---
    bm_add_cyl(bm_col, (0, 0, 0.0), (0, 0, 0.040), 0.96, 0.95, segs=48)
    bm_add_cyl(bm_col, (0, 0, 0.040), (0, 0, 0.215), 0.89, 0.87, segs=48)
    bm_add_cyl(bm_col, (0, 0, 0.200), (0, 0, 0.238), 0.905, 0.895, segs=48)
    # Dark neoprene weather seal gasket ring where fiberglass radome meets steel collar!
    bm_add_torus_ring(bm_gask, (0, 0, 0.242), (0, 0, 1), 0.872, 0.016, segs_major=48, segs_minor=10)

    for i in range(24):
        a = 2.0 * math.pi * i / 24.0
        bm_add_cyl(bm_hw, (math.cos(a) * 0.92, math.sin(a) * 0.92, 0.038), (math.cos(a) * 0.92, math.sin(a) * 0.92, 0.058), 0.014, 0.014, segs=6)
    for i in range(16):
        a = 2.0 * math.pi * i / 16.0
        bm_add_box(bm_col, (math.cos(a) * 0.895, math.sin(a) * 0.895, 0.220), (0.038, 0.032, 0.042), rot_euler=(0, 0, a), bevel=0.004)

    bm_add_box(bm_col, (0.0, -0.88, 0.125), (0.30, 0.036, 0.14), bevel=0.006)

    # Cantilevered masthead waveguide/junction feed box with routed 90-deg conduit elbow into base collar!
    ang_f = math.radians(38.0)
    ca, sa = math.cos(ang_f), math.sin(ang_f)
    bm_add_box(bm_col, (ca * 0.96, sa * 0.96, 0.045), (0.28, 0.18, 0.055), rot_euler=(0, 0, ang_f), bevel=0.006)
    fx, fy = ca * 1.03, sa * 1.03
    bm_add_cyl(bm_col, (fx, fy, 0.07), (fx, fy, 0.28), 0.058, 0.052, segs=20)
    for z_rib in (0.11, 0.17, 0.23):
        bm_add_cyl(bm_hw, (fx, fy, z_rib), (fx, fy, z_rib + 0.018), 0.072, 0.070, segs=20)
    # Rounded cap + 90-deg armored conduit elbow routing cleanly inward into the steel collar wall at Z=0.14!
    bm_add_cyl(bm_hw, (fx, fy, 0.28), (fx, fy, 0.305), 0.045, 0.038, segs=18)
    bm_add_cyl(bm_gask, (ca * 0.87, sa * 0.87, 0.14), (ca * 1.02, sa * 1.02, 0.14), 0.026, 0.026, segs=14)
    bm_add_cyl(bm_hw, (ca * 0.86, sa * 0.86, 0.14), (ca * 0.91, sa * 0.91, 0.14), 0.042, 0.042, segs=14)

    # --- B. Smooth Continuous Truncated-Sphere Fiberglass Radome (NO equatorial bead, NO pole volcano cap!) ---
    R = 1.15
    zc = 1.00  # Deeper/squatter seating matching ref1_type364_masthead.jpg!
    phi_min = math.asin((0.24 - zc) / R)  # ~ -41.4 deg -> R_base = 0.863m
    phi_max = math.pi * 0.5
    n_u = 56
    n_v = 28
    rings = []
    for iv in range(n_v):
        t = iv / (n_v - 1)
        phi = phi_min + t * (phi_max - phi_min)
        if iv == n_v - 1:
            r_ring = 0.008
            z_ring = zc + R
        else:
            r_ring = R * math.cos(phi)
            z_ring = zc + R * math.sin(phi)
        ring = []
        for iu in range(n_u):
            a = 2.0 * math.pi * iu / n_u
            ring.append(bm_dome.verts.new(Vector((math.cos(a) * r_ring, math.sin(a) * r_ring, z_ring))))
        rings.append(ring)
    for iv in range(n_v - 1):
        for iu in range(n_u):
            iu2 = (iu + 1) % n_u
            bm_dome.faces.new((rings[iv][iu], rings[iv][iu2], rings[iv + 1][iu2], rings[iv + 1][iu]))
    bm_dome.faces.new(list(reversed(rings[0])))
    bm_dome.faces.new(rings[-1])

    finalize_bmesh_object("Type364_Base_Collar", bm_col, mat_paint, base, smooth_angle_deg=34.0, uv_scale=0.30)
    finalize_bmesh_object("Type364_Base_Radome", bm_dome, mat_radome, base, smooth_angle_deg=180.0, uv_scale=0.25)
    finalize_bmesh_object("Type364_Base_Hardware", bm_hw, mat_hw, base, smooth_angle_deg=32.0)
    finalize_bmesh_object("Type364_Base_Gasket", bm_gask, mat_gasket, base, smooth_angle_deg=35.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0), (0, 0, 0.24), 0.92, 0.86, segs=12)
    bmesh.ops.create_uvsphere(bm_far, u_segments=14, v_segments=10, radius=1.15, matrix=Matrix.Translation((0, 0, 1.00)))
    finalize_bmesh_object("Type364_Far", bm_far, mat_radome, root, smooth_angle_deg=180.0)

    export_and_render("type364", os.path.join(out_dir, "type364.gltf"), radius=3.35, center=(0.0, 0.0, 1.06), ortho_top=False)


# ==============================================================================
#  3. AN/SPY-1D AEGIS OCTAGONAL PHASED-ARRAY RADAR PANEL — PASS 2
# ==============================================================================

def build_spy1d():
    print("\n=== Building AN/SPY-1D Aegis Phased-Array Panel (Pass 2) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_ROOT, "spy1d")
    tex_dir = os.path.join(out_dir, "textures")

    # Crisp PBR separation: satin warm composite array face vs matte painted bezel frame vs satin steel hardware!
    paint_paths = prepare_ddg51_nb3_haze_grey(tex_dir, "spy1d", cool_lift=True)
    array_paths = generate_seamless_composite_pbr(tex_dir, "spy1d", "array", (0.80, 0.79, 0.74), seed_base=911, roughness_base=0.32)

    mat_back = make_pbr_mat("SPY1D_Back", *paint_paths, normal_strength=0.38)
    mat_bezel = make_solid_mat("SPY1D_Bezel", (0.68, 0.67, 0.64), metallic=0.08, roughness=0.56)
    mat_array = make_pbr_mat("SPY1D_Array", *array_paths, normal_strength=0.20)
    mat_bolt = make_solid_mat("SPY1D_Bolt", (0.62, 0.61, 0.59), metallic=0.35, roughness=0.40)
    mat_lug = make_solid_mat("SPY1D_Lug", (0.58, 0.59, 0.60), metallic=0.52, roughness=0.36)

    root = new_empty("SPY1D")
    base = new_empty("SPY1D_Base", root)

    bm_bezel = bmesh.new()
    bm_face = bmesh.new()
    bm_back = bmesh.new()
    bm_bolts = bmesh.new()
    bm_lugs = bmesh.new()

    def oct_ring(bm_out, apothem, y_val):
        r = apothem / math.cos(math.pi / 8.0)
        verts = []
        for i in range(8):
            a = math.pi / 8.0 + i * (math.pi / 4.0)
            verts.append(bm_out.verts.new(Vector((math.cos(a) * r, y_val, math.sin(a) * r))))
        return verts

    # --- A. Sleek Thin Octagon (0.19m total thickness) with Narrow Single 45-deg Chamfered Bezel + Seamless Satin Face ---
    rb0 = oct_ring(bm_back, 1.83, 0.00)
    rb1 = oct_ring(bm_back, 1.83, 0.06)
    for i in range(8):
        j = (i + 1) % 8
        bm_back.faces.new((rb0[i], rb0[j], rb1[j], rb1[i]))
    bm_back.faces.new(list(reversed(rb0)))

    # Matte painted narrow 45-deg chamfered outer bezel ring (Y=0.06..0.185)
    prof = [(1.830, 0.060), (1.830, 0.110), (1.755, 0.185)]
    rings = [oct_ring(bm_bezel, a, y) for (a, y) in prof]
    for iv in range(len(rings) - 1):
        for i in range(8):
            j = (i + 1) % 8
            bm_bezel.faces.new((rings[iv][i], rings[iv][j], rings[iv + 1][j], rings[iv + 1][i]))

    # Seamless satin dielectric composite phased-array face (Y=0.185)
    bm_face.faces.new(oct_ring(bm_face, 1.755, 0.185))

    # --- B. 48 Small, Low-Profile Perimeter Bolts (6 per edge x 8 edges) ---
    r_bolt_oct = 1.665 / math.cos(math.pi / 8.0)
    oct_corners = [
        Vector((math.cos(math.pi / 8.0 + i * math.pi / 4.0) * r_bolt_oct, 0.185, math.sin(math.pi / 8.0 + i * math.pi / 4.0) * r_bolt_oct))
        for i in range(8)
    ]
    for i in range(8):
        p0 = oct_corners[i]
        p1 = oct_corners[(i + 1) % 8]
        for k in range(6):
            t = (k + 0.5) / 6.0
            bp = p0.lerp(p1, t)
            bm_add_cyl(bm_bolts, (bp.x, 0.184, bp.z), (bp.x, 0.205, bp.z), 0.019, 0.017, segs=8)

    # --- C. 4 Sleek Flat Vertical Steel Pad-Eye Tabs Cleanly INSET Inside Bolt Line ---
    for sx in (-0.54, 0.54):
        for sz in (-1.46, 1.46):
            bm_add_flat_padeye(bm_lugs, (sx, 0.184, sz), thickness_x=0.028, height_z=0.140, proj_y=0.095, hole_r=0.028)

    finalize_bmesh_object("SPY1D_Base_Back", bm_back, mat_back, base, smooth_angle_deg=32.0, uv_scale=0.15)
    finalize_bmesh_object("SPY1D_Base_Bezel", bm_bezel, mat_bezel, base, smooth_angle_deg=32.0)
    finalize_bmesh_object("SPY1D_Base_Array", bm_face, mat_array, base, smooth_angle_deg=32.0, uv_scale=0.22)
    finalize_bmesh_object("SPY1D_Base_Bolts", bm_bolts, mat_bolt, base, smooth_angle_deg=35.0)
    finalize_bmesh_object("SPY1D_Base_Padeyes", bm_lugs, mat_lug, base, smooth_angle_deg=32.0)

    # --- FAR LOD ---
    bm_far = bmesh.new()
    rf0 = oct_ring(bm_far, 1.83, 0.00)
    rf1 = oct_ring(bm_far, 1.755, 0.185)
    for i in range(8):
        j = (i + 1) % 8
        bm_far.faces.new((rf0[i], rf0[j], rf1[j], rf1[i]))
    bm_far.faces.new(list(reversed(rf0)))
    bm_far.faces.new(rf1)
    finalize_bmesh_object("SPY1D_Far", bm_far, mat_array, root, smooth_angle_deg=45.0)

    export_and_render("spy1d", os.path.join(out_dir, "spy1d.gltf"), radius=4.25, center=(0.0, 0.10, 0.0), ortho_top=False)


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


def bake_uv2_ao(tex_dir, prefix, ao_size=1024, samples=32, distance=1.4):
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
    px[:, :3] = 0.42 + 0.58 * px[:, :3]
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


def preview_multiply_ao_in_eevee(ao_img, factor=0.45):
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


def export_and_render(prefix, gltf_path, radius=2.7, center=(0, 0, 1.0), ortho_top=False):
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

    preview_multiply_ao_in_eevee(ao_img, factor=0.45)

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

    # Balanced naval daylight studio (no crushed black side shadows!)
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

    cx, cy, cz = center
    aim((cx + radius * 1.18, cy + radius * 1.38, cz + radius * 0.45), (cx, cy, cz))
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_1_front34.png")
    bpy.ops.render.render(write_still=True)

    aim((cx - radius * 1.18, cy - radius * 1.38, cz + radius * 0.45), (cx, cy, cz))
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_2_rear34.png")
    bpy.ops.render.render(write_still=True)

    aim((cx + radius * 2.5, cy, cz), (cx, cy, cz), ortho=True, ortho_scale=radius * 1.48)
    scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_3_ortho_side.png")
    bpy.ops.render.render(write_still=True)

    if ortho_top:
        aim((cx, cy + 0.01, cz + radius * 2.5), (cx, cy, cz), ortho=True, ortho_scale=radius * 1.25)
        scene.render.filepath = os.path.join(RENDER_DIR, f"{prefix}_4_ortho_top.png")
    else:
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
        ("slq32", build_slq32),
        ("type364", build_type364),
        ("spy1d", build_spy1d),
    ]
    for name, fn in builders:
        if only is None or name in only:
            fn()
    print("\nALL PASS 2 MODULAR SENSORS BUILT, AO-BAKED & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
