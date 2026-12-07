r"""
AAA AGM-158C LRASM (Long Range Anti-Ship Missile) Parametric Builder — PASS 2
Target: D:\Naval Wargame\assets\weapons\lrasm\lrasm.gltf

Pass 2 AAA Fixes:
  - True crisp chined stealth cross-section (flat crown, sharp lateral chines with split normals,
    sloped trapezoidal lower cheeks, chisel wedge nose, recessed hexagonal chin IIR seeker window)
  - Broader swept high-aspect wings emerging from flush lower-chine root pockets (sharp LE/TE normals)
  - Sleek semi-flush crescent ventral S-duct intake aft of wings (ref3_lrasm_underside.jpg)
  - Removed protruding dorsal lugs; wider swept vertical tail fin & canted horizontal tailplanes
  - Unified dark gunmetal-grey RAM coating across fuselage, wings & tail; crisp non-jagged yellow/black bands
  - Uncropped studio hero & underside renders with full margin
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector

OUT_DIR = r"D:\Naval Wargame\assets\weapons\lrasm"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "lrasm.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)
L_TOTAL = 4.270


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
    gh = max(2, h // cell + 2)
    gw = max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi = ys.astype(np.int32)
    xi = xs.astype(np.int32)
    yf = (ys - yi)[:, None]
    xf = (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    v00 = grid[yi[:, None], xi[None, :]]
    v10 = grid[yi[:, None], xi[None, :] + 1]
    v01 = grid[yi[:, None] + 1, xi[None, :]]
    v11 = grid[yi[:, None] + 1, xi[None, :] + 1]
    return (v00 * (1 - xf) + v10 * xf) * (1 - yf) + (v01 * (1 - xf) + v11 * xf) * yf


def height_to_normal(height, strength=2.4):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def draw_circle_rivet(height, ao, alb, cy, cx, r_px=2.2):
    H, W = height.shape
    y0, y1 = max(0, int(cy - r_px - 2)), min(H, int(cy + r_px + 3))
    x0, x1 = max(0, int(cx - r_px - 2)), min(W, int(cx + r_px + 3))
    if y1 <= y0 or x1 <= x0:
        return
    yy, xx = np.ogrid[y0:y1, x0:x1]
    d = np.sqrt((yy - cy) ** 2 + (xx - cx) ** 2)
    ring = (d > r_px * 0.6) & (d <= r_px * 1.15)
    inner = d <= r_px * 0.6
    height[y0:y1, x0:x1][ring] -= 0.18
    height[y0:y1, x0:x1][inner] += 0.05
    ao[y0:y1, x0:x1][ring] *= 0.78
    alb[y0:y1, x0:x1][ring] *= 0.88


def generate_lrasm_textures():
    W, H = 2048, 1024
    nc = value_noise_2d(H, W, 96, seed=11)
    nm = value_noise_2d(H, W, 28, seed=23)
    nf = value_noise_2d(H, W, 8, seed=37)

    # Unified dark gunmetal-grey RAM composite (matching ref1_lrasm_hero.png)
    base_col = np.array([0.215, 0.238, 0.268], dtype=np.float32)
    alb = np.ones((H, W, 3), dtype=np.float32) * base_col
    alb += (nc[:, :, None] - 0.5) * 0.026 + (nm[:, :, None] - 0.5) * 0.014 + (nf[:, :, None] - 0.5) * 0.008

    height = np.ones((H, W), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.020 + (nf - 0.5) * 0.012
    ao = np.ones((H, W), dtype=np.float32) * 0.97
    rough = np.ones((H, W), dtype=np.float32) * 0.36 + (nc - 0.5) * 0.07 + (nf - 0.5) * 0.03
    metal = np.ones((H, W), dtype=np.float32) * 0.18

    def y_to_u(y_m):
        return int(np.clip(y_m / L_TOTAL, 0.0, 1.0) * (W - 1))

    # Subtle section tonal variation
    sec_u = [0, y_to_u(0.66), y_to_u(1.96), y_to_u(2.68), y_to_u(3.22), W]
    for i, dlt in enumerate([-0.012, 0.005, -0.007, 0.008, -0.004]):
        alb[:, sec_u[i]:sec_u[i + 1], :] += dlt

    # Crisp pale-yellow live warhead band (Y = 3.165..3.215 m, matching ref1)
    u_yb0, u_yb1 = y_to_u(3.165), y_to_u(3.215)
    alb[:, u_yb0:u_yb1, :] = np.array([0.72, 0.70, 0.25], dtype=np.float32) * (0.96 + 0.08 * nf[:, u_yb0:u_yb1, None])
    rough[:, u_yb0:u_yb1] = 0.34
    metal[:, u_yb0:u_yb1] = 0.05

    # Crisp dark section-joint seams (Y = 2.68 m and Y = 1.96 m)
    for y_band in (2.68, 1.96):
        ub0, ub1 = y_to_u(y_band - 0.008), y_to_u(y_band + 0.008)
        alb[:, ub0:ub1, :] = np.array([0.06, 0.065, 0.072], dtype=np.float32)
        height[:, ub0:ub1] -= 0.16
        ao[:, ub0:ub1] *= 0.68
        rough[:, ub0:ub1] = 0.55

    # Subtle dark recessed aft louver vents (matching ref1 — NOT bright white stripes!)
    st_u0, st_u1 = y_to_u(0.88), y_to_u(1.10)
    for v_c in (int(0.20 * H), int(0.80 * H)):
        for row in range(5):
            vy0 = v_c - 20 + row * 9
            alb[vy0:vy0 + 4, st_u0:st_u1, :] = np.array([0.08, 0.088, 0.098], dtype=np.float32)
            height[vy0:vy0 + 4, st_u0:st_u1] -= 0.22
            ao[vy0:vy0 + 4, st_u0:st_u1] *= 0.60

    # Small crisp white alignment ticks (ref1_lrasm_hero.png)
    for y_tick in (2.40, 2.74):
        ut0, ut1 = y_to_u(y_tick - 0.009), y_to_u(y_tick + 0.009)
        for vc in (int(0.22 * H), int(0.78 * H)):
            alb[vc - 18:vc + 18, ut0:ut1, :] = np.array([0.82, 0.84, 0.86], dtype=np.float32)
            rough[vc - 18:vc + 18, ut0:ut1] = 0.40

    # Subtle flush dorsal hook slot markings (no protruding lugs!)
    for y_slot in (2.28, 2.86):
        us0, us1 = y_to_u(y_slot - 0.035), y_to_u(y_slot + 0.035)
        alb[0:14, us0:us1, :] = 0.06
        alb[H - 14:H, us0:us1, :] = 0.06
        height[0:14, us0:us1] -= 0.25
        height[H - 14:H, us0:us1] -= 0.25

    # Countersunk circular fasteners along major seams
    for y_seam in (0.68, 1.92, 2.00, 2.64, 2.72, 3.12):
        ux = y_to_u(y_seam)
        for k in range(30):
            draw_circle_rivet(height, ao, alb, int((k + 0.5) / 30.0 * H), ux, r_px=2.2)

    # Subtle tail exhaust darkening
    u_tail = y_to_u(0.32)
    t_grad = np.linspace(1.0, 0.0, u_tail)[None, :]
    alb[:, :u_tail, :] *= (1.0 - 0.25 * t_grad[:, :, None])
    rough[:, :u_tail] = np.clip(rough[:, :u_tail] + 0.14 * t_grad, 0.0, 1.0)

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.05, 0.98), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, strength=2.4)

    p_alb = os.path.join(TEX_DIR, "lrasm_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "lrasm_normal.png")
    p_orm = os.path.join(TEX_DIR, "lrasm_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(nrm, p_nrm, False)
    save_np_png(orm, p_orm, False)
    return p_alb, p_nrm, p_orm


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_lrasm_materials(p_alb, p_nrm, p_orm):
    mats = {}
    m = bpy.data.materials.new("Mat_LRASM_Body")
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_orm = nt.nodes.new("ShaderNodeTexImage")
    t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
    t_orm.image.colorspace_settings.name = 'Non-Color'
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    ao_grp = nt.nodes.new("ShaderNodeGroup")
    ao_grp.node_tree = get_or_create_ao_group()
    nt.links.new(sep.outputs["Red"], ao_grp.inputs["Occlusion"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
    t_nrm.image.colorspace_settings.name = 'Non-Color'
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.85
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    mats["body"] = m

    def solid_mat(name, col, rough=0.36, metal=0.18):
        ms = bpy.data.materials.new(name)
        b = ms.node_tree.nodes.get("Principled BSDF")
        b.inputs["Base Color"].default_value = (*col, 1.0)
        b.inputs["Roughness"].default_value = rough
        b.inputs["Metallic"].default_value = metal
        return ms

    # Unified exact gunmetal RAM match for wings & tail fin!
    mats["wing"] = solid_mat("Mat_LRASM_Wing", (0.215, 0.238, 0.268), rough=0.36, metal=0.18)
    mats["seeker"] = solid_mat("Mat_LRASM_SeekerGlass", (0.035, 0.048, 0.068), rough=0.04, metal=0.15)
    mats["dark_metal"] = solid_mat("Mat_LRASM_DarkMetal", (0.075, 0.080, 0.090), rough=0.45, metal=0.72)
    mats["cavity"] = solid_mat("Mat_LRASM_Cavity", (0.018, 0.020, 0.024), rough=0.88, metal=0.15)
    return mats


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.15):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def lrasm_stealth_section(y):
    """
    True AGM-158C LRASM chined stealth cross-section (16 points, crisp facet corners!):
      - Wide flat-topped stealth crown with bevelled upper shoulders
      - Sharp protruding lateral stealth chine at Z = -0.045 m
      - Flat inward-sloped lower trapezoidal cheeks meeting a flat belly keel
      - Sharp wedge chisel nose tip at Y = 4.27 m
    """
    if y >= 3.22:
        t = (y - 3.22) / (L_TOTAL - 3.22)
        w_s = (1.0 - t ** 1.55) ** 0.72
        ht_s = (1.0 - t ** 1.42) ** 0.78
        hb_s = (1.0 - t ** 1.25) ** 0.88
        z_sh = -0.035 * (t ** 1.4)
    elif y <= 0.66:
        t = (0.66 - y) / 0.66
        w_s = 1.0 - 0.36 * (t ** 1.35)
        ht_s = 1.0 - 0.42 * (t ** 1.35)
        hb_s = 1.0 - 0.38 * (t ** 1.30)
        z_sh = 0.018 * t
    else:
        w_s = ht_s = hb_s = 1.0
        z_sh = 0.0

    hw = max(0.005, 0.285 * w_s)
    zt = max(0.003, 0.222 * ht_s)
    zb = max(0.003, 0.195 * hb_s)
    zc = -0.042 * min(ht_s, hb_s)

    # 9 half-profile points from top-center -> starboard chine -> bottom-center
    # (notice the flat crown, crisp upper shoulder, razor lateral chine, flat lower cheek, flat keel!)
    half = [
        (0.000 * hw,  1.000 * zt),
        (0.320 * hw,  0.985 * zt),
        (0.620 * hw,  0.895 * zt),
        (0.840 * hw,  0.560 * zt),
        (1.000 * hw,  zc),                   # Sharp stealth lateral chine (idx 4)
        (0.880 * hw,  zc - 0.42 * (zb + zc)),
        (0.680 * hw, -0.940 * zb),           # Lower belly chine corner (idx 6)
        (0.340 * hw, -0.995 * zb),
        (0.000 * hw, -1.000 * zb),
    ]
    pts = [(x, z + z_sh) for (x, z) in half]
    for (x, z) in reversed(half[1:-1]):
        pts.append((-x, z + z_sh))
    return pts  # 16 points total


def add_sharp_airfoil_wing(bm, root_le, root_chord, tip_le, tip_chord, th_root, th_tip, mat_idx=0, n_span=5):
    """Sleek stealth airfoil with crisp split edges on leading/trailing edges (zero pillow shading!)."""
    # Upper and lower airfoil profiles built cleanly as separate smooth sheets so LE/TE stay razor-sharp
    u_pts = [0.0, 0.12, 0.32, 0.62, 1.0]
    zu_pts = [0.0, 0.42, 0.56, 0.34, 0.0]
    zl_pts = [0.0, -0.18, -0.24, -0.14, 0.0]

    for z_prof, flip in ((zu_pts, False), (zl_pts, True)):
        rows = []
        for i in range(n_span + 1):
            t = i / n_span
            le = root_le.lerp(tip_le, t)
            ch = root_chord * (1 - t) + tip_chord * t
            th = th_root * (1 - t) + th_tip * t
            rows.append([bm.verts.new(Vector((le.x, le.y - u * ch, le.z + pz * th))) for u, pz in zip(u_pts, z_prof)])
        for i in range(n_span):
            r0, r1 = rows[i], rows[i + 1]
            for j in range(len(u_pts) - 1):
                verts = (r0[j], r1[j], r1[j + 1], r0[j + 1]) if not flip else (r0[j + 1], r1[j + 1], r1[j], r0[j])
                f = bm.faces.new(verts)
                f.material_index = mat_idx
                f.smooth = True

    # Flat tip cap (non-smooth to keep razor tip edge!)
    tip_loop = []
    for u, pz in zip(u_pts, zu_pts):
        tip_loop.append(bm.verts.new(Vector((tip_le.x, tip_le.y - u * tip_chord, tip_le.z + pz * th_tip))))
    for u, pz in zip(reversed(u_pts[1:-1]), reversed(zl_pts[1:-1])):
        tip_loop.append(bm.verts.new(Vector((tip_le.x, tip_le.y - u * tip_chord, tip_le.z + pz * th_tip))))
    ft = bm.faces.new(tip_loop)
    ft.material_index = mat_idx
    ft.smooth = False


def finalize_obj(bm, name, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), split_sharp_angle=None):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if split_sharp_angle is not None:
        thresh = math.radians(split_sharp_angle)
        sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
        if sharp_edges:
            bmesh.ops.split_edges(bm, edges=sharp_edges)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def build_lrasm():
    reset_scene()
    p_alb, p_nrm, p_orm = generate_lrasm_textures()
    mats = make_lrasm_materials(p_alb, p_nrm, p_orm)
    root = make_empty("LRASM", size=0.30)

    # 1. Main Chined Stealth Fuselage (dense stations around yellow/black bands so zero polygon zig-zag!)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    y_stations = [
        0.00, 0.12, 0.28, 0.48, 0.66,
        1.05, 1.50, 1.94, 1.98, 2.35, 2.66, 2.70, 3.00, 3.15, 3.22,
        3.38, 3.55, 3.72, 3.88, 4.02, 4.14, 4.22, 4.27
    ]
    rings = []
    for y in y_stations:
        pts = lrasm_stealth_section(y)
        rings.append([bm.verts.new(Vector((x, y, z))) for (x, z) in pts])

    n_p = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        u0, u1 = y_stations[i] / L_TOTAL, y_stations[i + 1] / L_TOTAL
        for j in range(n_p):
            jn = (j + 1) % n_p
            f = bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
            f.material_index = 0
            f.smooth = True
            for loop, uv in zip(f.loops, [(u0, j / n_p), (u1, j / n_p), (u1, (j + 1) / n_p), (u0, (j + 1) / n_p)]):
                loop[uv_layer].uv = uv

    bm.faces.new(rings[-1]).material_index = 0

    # Recessed trapezoidal stealth exhaust nozzle at Y = 0.00 m
    r_aft = rings[0]
    r_lip = [bm.verts.new(Vector((v.co.x * 0.78, 0.00, v.co.z * 0.68))) for v in r_aft]
    r_deep = [bm.verts.new(Vector((v.co.x * 0.58, 0.28, v.co.z * 0.50))) for v in r_aft]
    for j in range(n_p):
        jn = (j + 1) % n_p
        bm.faces.new((r_aft[jn], r_lip[jn], r_lip[j], r_aft[j])).material_index = 2
        bm.faces.new((r_lip[jn], r_deep[jn], r_deep[j], r_lip[j])).material_index = 3
    bm.faces.new(list(reversed(r_deep))).material_index = 3

    # Recessed hexagonal dark IIR sapphire seeker window on lower-forward nose chin (ref1 & ref3!)
    hex_local = [
        (0.000,  0.082, -0.052),
        (0.058,  0.040, -0.068),
        (0.048, -0.052, -0.095),
        (0.000, -0.078, -0.106),
        (-0.048, -0.052, -0.095),
        (-0.058,  0.040, -0.068),
    ]
    f_out = [bm.verts.new(Vector((x * 1.18, 4.06 + y * 1.18, z + 0.003))) for (x, y, z) in hex_local]
    f_in = [bm.verts.new(Vector((x, 4.06 + y, z - 0.005))) for (x, y, z) in hex_local]
    for k in range(6):
        kn = (k + 1) % 6
        bm.faces.new((f_out[k], f_out[kn], f_in[kn], f_in[k])).material_index = 2
    bm.faces.new(f_in).material_index = 1

    # Sleek semi-flush crescent ventral S-duct turbofan intake aft of wings (Y = 1.18..1.66 m, ref3!)
    # Low-profile curved lip protruding only 0.018 m below belly with curved dark crescent mouth
    cowl_y = [1.18, 1.36, 1.54, 1.66]
    cowl_rings = []
    for idx, cy in enumerate(cowl_y):
        t = idx / (len(cowl_y) - 1)
        w = 0.140 * (0.35 + 0.65 * math.sin(t * math.pi * 0.65 + 0.25))
        drop = 0.020 * (0.15 + 0.85 * (t ** 0.7))
        zb = -0.194
        cowl_rings.append([
            bm.verts.new(Vector((-w, cy, zb + 0.008))),
            bm.verts.new(Vector((-w * 0.62, cy, zb - drop))),
            bm.verts.new(Vector((0.0, cy, zb - drop * 0.80))),  # Subtle M/crescent splitter!
            bm.verts.new(Vector((w * 0.62, cy, zb - drop))),
            bm.verts.new(Vector((w, cy, zb + 0.008))),
        ])
    for i in range(len(cowl_rings) - 1):
        r0, r1 = cowl_rings[i], cowl_rings[i + 1]
        for j in range(len(r0) - 1):
            f = bm.faces.new((r0[j], r0[j + 1], r1[j + 1], r1[j]))
            f.material_index = 0
            f.smooth = True
    bm.faces.new(list(reversed(cowl_rings[-1]))).material_index = 3

    # Broader canted chined horizontal tailplanes flanking aft stealth boat-tail (span = 0.98 m)
    for side in (-1.0, 1.0):
        add_sharp_airfoil_wing(
            bm,
            root_le=Vector((side * 0.18, 0.78, -0.02)),
            root_chord=0.66,
            tip_le=Vector((side * 0.50, 0.28, -0.075)),
            tip_chord=0.26,
            th_root=0.044,
            th_tip=0.016,
            mat_idx=0,
            n_span=4,
        )

    # Split edges sharper than 32 deg so the lateral stealth chine and nose wedge stay razor-crisp!
    finalize_obj(bm, "LRASM_Body", [mats["body"], mats["seeker"], mats["dark_metal"], mats["cavity"]],
                 parent=root, split_sharp_angle=32.0)

    # 2. Broader Swept Deployable Main Wings (Wing_L, Wing_R — emerging cleanly from lower-chine slot!)
    for side, wname in ((-1.0, "Wing_L"), (1.0, "Wing_R")):
        pivot = Vector((side * 0.21, 2.38, -0.115))
        bm_w = bmesh.new()
        add_sharp_airfoil_wing(
            bm_w,
            root_le=Vector((0.0, 0.0, 0.0)),
            root_chord=0.34,
            tip_le=Vector((side * 1.14, -0.44, 0.02)),
            tip_chord=0.185,
            th_root=0.040,
            th_tip=0.016,
            mat_idx=0,
            n_span=6,
        )
        finalize_obj(bm_w, wname, [mats["wing"]], parent=root, loc=pivot, split_sharp_angle=38.0)

    # 3. Wider-Chord Swept Foldable Dorsal Vertical Tail Fin (Tail_Fin — matching ref1 & ref2!)
    tail_pivot = Vector((0.0, 0.72, 0.170))
    bm_t = bmesh.new()
    u_pts = [0.0, 0.14, 0.38, 0.68, 1.0]
    x_pts = [0.0, 0.36, 0.52, 0.32, 0.0]
    for sgn in (1.0, -1.0):
        rows = []
        for i in range(5):
            f = i / 4.0
            z = f * 0.44
            le_y = -0.30 * f
            ch = 0.62 * (1 - f) + 0.28 * f
            th = 0.044 * (1 - f) + 0.016 * f
            rows.append([bm_t.verts.new(Vector((sgn * px * th, le_y - u * ch, z))) for u, px in zip(u_pts, x_pts)])
        for i in range(4):
            r0, r1 = rows[i], rows[i + 1]
            for j in range(len(u_pts) - 1):
                verts = (r0[j], r1[j], r1[j + 1], r0[j + 1]) if sgn > 0 else (r0[j + 1], r1[j + 1], r1[j], r0[j])
                fc = bm_t.faces.new(verts)
                fc.material_index = 0
                fc.smooth = True
    # Flat tip cap
    tip_v = [bm_t.verts.new(Vector((px * 0.016, -0.30 - u * 0.28, 0.44))) for u, px in zip(u_pts, x_pts)]
    tip_v += [bm_t.verts.new(Vector((-px * 0.016, -0.30 - u * 0.28, 0.44))) for u, px in zip(reversed(u_pts[1:-1]), reversed(x_pts[1:-1]))]
    bm_t.faces.new(tip_v).material_index = 0
    finalize_obj(bm_t, "Tail_Fin", [mats["wing"]], parent=root, loc=tail_pivot, split_sharp_angle=38.0)

    # 4. Far LOD
    bm_far = bmesh.new()
    far_rings = [[bm_far.verts.new(Vector((x, y, z))) for (x, z) in lrasm_stealth_section(y)[::2]] for y in (0.0, 0.66, 3.22, 4.27)]
    for i in range(3):
        r0, r1 = far_rings[i], far_rings[i + 1]
        for j in range(len(r0)):
            jn = (j + 1) % len(r0)
            bm_far.faces.new((r0[j], r1[j], r1[jn], r0[jn])).material_index = 0
    bm_far.faces.new(list(reversed(far_rings[0]))).material_index = 0
    bm_far.faces.new(far_rings[-1]).material_index = 0
    far = finalize_obj(bm_far, "LRASM_Far", [mats["wing"]], parent=root)

    make_empty("Nozzle", loc=(0, 0.0, 0), parent=root)
    make_empty("Exhaust_Sustainer", loc=(0, -0.02, 0), parent=root)
    make_empty("Nose_Tip", loc=(0, L_TOTAL, 0), parent=root)
    make_empty("Body_Mid", loc=(0, L_TOTAL * 0.5, 0), parent=root)

    exact_lod0 = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                     for o in bpy.data.objects if o.type == 'MESH' and o.name != "LRASM_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[LRASM Pass 2] LOD0={exact_lod0} tris, Far={far_tris} tris")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )

    far.hide_render = True
    render_studio_shots()


def render_studio_shots():
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.74, 0.80, 0.88, 1.0)
    bg.inputs["Strength"].default_value = 0.88

    def add_light(name, loc, rot, energy, size=4.0, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (4.0, 6.0, 4.5), (math.radians(52), 0, math.radians(145)), 460, size=4.5, col=(1.0, 0.97, 0.92))
    add_light("Fill", (-4.8, 3.0, -2.0), (math.radians(110), 0, math.radians(-58)), 220, size=5.0, col=(0.82, 0.90, 1.0))
    add_light("Rim", (-1.8, -4.0, 3.2), (math.radians(55), 0, math.radians(-22)), 280, size=3.5, col=(0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 45.0
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(cam_pos, target, out_name):
        cam.location = Vector(cam_pos)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, out_name)
        bpy.ops.render.render(write_still=True)

    # Full uncropped front-3/4 hero (matches ref1_lrasm_hero.png with generous margin!)
    shoot((3.25, 6.45, 1.15), (0.0, 2.08, 0.04), "lrasm_1_hero.png")
    # Full uncropped ventral-3/4 underside (shows hex nose seeker, flush crescent S-duct & full wings!)
    shoot((-2.95, 5.75, -2.15), (0.0, 2.10, -0.04), "lrasm_2_underside.png")


if __name__ == "__main__":
    build_lrasm()
