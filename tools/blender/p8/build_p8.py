"""Boeing P-8A Poseidon Maritime Patrol Aircraft (no markings, high-detail lofted geometry, PBR textures).

References:
  - Generated Assets/References/P-8/P-8 Plain.png
  - Generated Assets/References/P-8/P-8 with Harpoon.png

Real-world dimensions (exact scale, 1 unit = 1 m):
  Length: 39.47 m (fuselage y = -20.5 tail .. +18.97 nose tip, centre of mass near y = 0)
  Wingspan: 37.64 m (x = -18.82 .. +18.82, 25 deg sweep, 5 deg dihedral, raked wingtips)
  Fuselage: 3.76 m wide x 4.01 m tall double-bubble cross-section (multi-station loft, sculpted nose & brow)
  Engines: 2x CFM56-7B27A flattened-bottom nacelles with metallic intake lips, 24-blade fans, pylons, exhaust cones
  Tail: Swept airfoil vertical fin with 737 curved dorsal fillet + swept airfoil horizontal stabilizers
  P-8 mission features: black radome nose cap, 6-pane 737 cockpit windshield, belly EO/IR fairing, wing-box belly
  fairing, recessed main wheel well tires, 3 flap-track canoes per wing, aft weapons bay contour, dorsal SATCOM
  radome & antennas, 4 underwing weapon pylons holding 4 visible AGM-84D Harpoons (Pylon_1..4, Round_1..4).
  NO national/squadron markings — clean weathered light tactical grey PBR textures (2048x2048 albedo + normal + ORM).

Coordinate convention: Blender +Y nose forward, +Z up -> glTF export (export_yup=True) gives Godot -Z forward, +Y up.

Usage:
  blender -b --python tools/blender/p8/build_p8.py
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/aircraft/p8")
TEX = os.path.join(OUT, "textures")
os.makedirs(TEX, exist_ok=True)


# ================================================================ high-res numpy PBR textures
def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1)
    else:
        rgba = arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_p8_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def fbm_noise(h, w, seed, grids=(8, 24, 64)):
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for idx, g in enumerate(grids):
        rng = np.random.default_rng(seed + idx * 17)
        pts = rng.random((g + 1, g + 1), dtype=np.float32)
        ys = np.linspace(0, g - 1e-4, h)
        xs = np.linspace(0, g - 1e-4, w)
        y0 = np.floor(ys).astype(int)
        x0 = np.floor(xs).astype(int)
        fy = (ys - y0)[:, None]
        fx = (xs - x0)[None, :]
        # smoothstep interpolation for organic weathering
        fy = fy * fy * (3 - 2 * fy)
        fx = fx * fx * (3 - 2 * fx)
        v = ((pts[y0[:, None], x0[None, :]] * (1 - fx) + pts[y0[:, None], x0[None, :] + 1] * fx) * (1 - fy)
             + (pts[y0[:, None] + 1, x0[None, :]] * (1 - fx) + pts[y0[:, None] + 1, x0[None, :] + 1] * fx) * fy)
        acc += v * amp
        tot += amp
        amp *= 0.48
    return acc / tot


def normal_from_height(hgt, strength=2.2):
    gy, gx = np.gradient(hgt)
    n = np.dstack([-gx * strength, gy * strength, np.ones_like(hgt, np.float32)])
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def generate_textures():
    # ---- 1. P-8A Airframe tactical grey PBR set (2048 x 2048, NO markings!)
    # U = longitudinal (0 tail .. 1 nose) for fuselage, V = around circumference (0 belly, 0.25 stbd, 0.5 top, 0.75 port, 1.0 belly)
    W, H = 2048, 2048
    n = fbm_noise(H, W, 101, (10, 32, 96))
    # Light-medium maritime tactical grey (slightly greyer & semi-glossy per P-8A naval paint)
    alb = np.empty((H, W, 3), np.float32)
    alb[..., 0] = 0.56 + 0.035 * (n - 0.5)
    alb[..., 1] = 0.59 + 0.035 * (n - 0.5)
    alb[..., 2] = 0.62 + 0.035 * (n - 0.5)

    hgt = np.zeros((H, W), np.float32)
    rough = 0.27 + 0.09 * n
    metal = np.full((H, W), 0.08, np.float32)

    u = np.linspace(0, 1, W)[None, :]
    v = np.linspace(0, 1, H)[:, None]

    # Very subtle 737 barrel-section breaks only (dialed way back so fuselage reads smooth and sleek)
    for pu in (0.18, 0.38, 0.58, 0.78, 0.88):
        m = np.abs(u - pu) < 0.0006
        hgt[np.broadcast_to(m, (H, W))] -= 0.08
        alb[np.broadcast_to(m, (H, W))] *= 0.985
    for pv in (0.14, 0.36, 0.64, 0.86):
        m = np.abs(v - pv) < 0.0005
        hgt[np.broadcast_to(m, (H, W))] -= 0.05
        alb[np.broadcast_to(m, (H, W))] *= 0.990

    # Subtle grime/weathering streak along lower belly (v < 0.08 or v > 0.92)
    belly = np.clip(1.0 - np.minimum(v, 1.0 - v) / 0.10, 0.0, 1.0)
    alb *= (1.0 - 0.09 * belly * (0.5 + 0.5 * n))[..., None]
    rough += 0.12 * belly

    # Forward & aft passenger/crew doors + observer windows (clean, no text/markings!)
    def draw_rect_outline(u0, u1, v0, v1, darken=0.65, width=0.0018):
        in_u = (u >= u0) & (u <= u1)
        in_v = (v >= v0) & (v <= v1)
        edge_u = (np.abs(u - u0) < width) | (np.abs(u - u1) < width)
        edge_v = (np.abs(v - v0) < width) | (np.abs(v - v1) < width)
        mask = (in_u & edge_v) | (in_v & edge_u)
        alb[mask] *= darken
        hgt[mask] -= 0.55

    # Forward crew door (port & stbd) + aft door + overwing hatch (true 737 narrow/tall door proportions)
    for vs in (0.26, 0.74):
        draw_rect_outline(0.832, 0.854, vs - 0.044, vs + 0.052, darken=0.72, width=0.0014)
        draw_rect_outline(0.165, 0.185, vs - 0.040, vs + 0.044, darken=0.72, width=0.0014)
        draw_rect_outline(0.502, 0.520, vs - 0.026, vs + 0.032, darken=0.74, width=0.0013)
        # Single dark P-8 observer window forward of wing (visible in P-8 Plain.png!)
        win = (u >= 0.725) & (u <= 0.735) & (v >= vs - 0.008) & (v <= vs + 0.015)
        alb[win] = np.array([0.05, 0.07, 0.10], np.float32)
        rough[win] = 0.08
        metal[win] = 0.15

    # Black dielectric nose tip cap (u > 0.978, iconic on both P-8 photos!)
    tip = np.broadcast_to(u >= 0.978, (H, W))
    alb[tip] = np.array([0.07, 0.075, 0.08], np.float32)
    rough[tip] = 0.28

    # 6-pane Boeing 737 cockpit windshield painted directly into PBR textures (zero clipping, crisp mullions!)
    # v = 0.50 is top crown; v = 0.31..0.69 wraps from stbd side window across front brow to port side window
    dv = np.abs(v - 0.50)
    # Front brow sweeps slightly aft from center (u~0.922) to side windows (u~0.888)
    u_bot = 0.924 - 0.16 * dv
    u_top = 0.903 - 0.13 * dv
    in_band = (dv <= 0.175) & (u >= u_top) & (u <= u_bot)
    # 6 panes separated by narrow mullions at v = 0.50 (center), 0.50 +/- 0.058, 0.50 +/- 0.118
    mullion = (np.abs(dv - 0.000) < 0.0038) | (np.abs(dv - 0.058) < 0.0036) | (np.abs(dv - 0.118) < 0.0036)
    glass = in_band & (~mullion)
    alb[glass] = np.array([0.025, 0.042, 0.070], np.float32)
    rough[glass] = 0.06
    metal[glass] = 0.25
    hgt[glass] -= 0.45
    # Thin dark metallic window frame border around the glass band
    frame = (dv <= 0.180) & (u >= u_top - 0.0025) & (u <= u_bot + 0.0025) & (~glass)
    alb[frame] *= 0.72
    hgt[frame] -= 0.20

    # Aft weapons bay doors outline on belly
    draw_rect_outline(0.24, 0.37, 0.0, 0.045, darken=0.72)
    draw_rect_outline(0.24, 0.37, 0.955, 1.0, darken=0.72)

    save_png(alb, os.path.join(TEX, "p8_airframe_albedo.png"), srgb=True)
    save_png(normal_from_height(hgt, strength=2.0), os.path.join(TEX, "p8_airframe_normal.png"), srgb=False)
    save_png(np.dstack([np.ones((H, W), np.float32), rough, metal]), os.path.join(TEX, "p8_airframe_orm.png"), srgb=False)

    # ---- 2. Wing / Tail control-surface texture (1024 x 1024, clean grey with flap/aileron/slat panel lines)
    W2, H2 = 1024, 1024
    n2 = fbm_noise(H2, W2, 202, (8, 24, 64))
    walb = np.empty((H2, W2, 3), np.float32)
    walb[..., 0] = 0.55 + 0.032 * (n2 - 0.5)
    walb[..., 1] = 0.58 + 0.032 * (n2 - 0.5)
    walb[..., 2] = 0.61 + 0.032 * (n2 - 0.5)
    whgt = np.zeros((H2, W2), np.float32)
    wrough = 0.29 + 0.09 * n2
    wmetal = np.full((H2, W2), 0.10, np.float32)

    u2 = np.linspace(0, 1, W2)[None, :]  # chord: 0 leading edge .. 1 trailing edge
    v2 = np.linspace(0, 1, H2)[:, None]  # span: 0 root .. 1 tip
    # Bare-metal leading edge anti-ice slat strip (u2 < 0.085)
    le = np.broadcast_to(u2 < 0.085, (H2, W2))
    walb[le] = np.array([0.70, 0.72, 0.75], np.float32)
    wrough[le] = 0.22
    wmetal[le] = 0.72
    # Flap / aileron hinge line (u2 ~ 0.72) & spoiler line (u2 ~ 0.58)
    for ch in (0.14, 0.58, 0.72):
        m = np.broadcast_to(np.abs(u2 - ch) < 0.0022, (H2, W2))
        walb[m] *= 0.90
        whgt[m] -= 0.30
    # Subtle rib lines along span
    for sp in np.linspace(0.10, 0.90, 8):
        m = np.broadcast_to(np.abs(v2 - sp) < 0.0014, (H2, W2))
        walb[m] *= 0.965
        whgt[m] -= 0.12

    save_png(walb, os.path.join(TEX, "p8_wing_albedo.png"), srgb=True)
    save_png(normal_from_height(whgt, strength=2.0), os.path.join(TEX, "p8_wing_normal.png"), srgb=False)
    save_png(np.dstack([np.ones((H2, W2), np.float32), wrough, wmetal]), os.path.join(TEX, "p8_wing_orm.png"), srgb=False)


# ================================================================ materials & lofting builders
def pbr_mat(name, alb_path=None, norm_path=None, orm_path=None, rough=0.45, metal=0.0, base_color=None):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    if alb_path:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(alb_path)
        t.image.colorspace_settings.name = "sRGB"
        nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    elif base_color is not None:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
    if norm_path:
        nt_img = nt.nodes.new("ShaderNodeTexImage")
        nt_img.image = bpy.data.images.load(norm_path)
        nt_img.image.colorspace_settings.name = "Non-Color"
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.65
        nt.links.new(nt_img.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    if orm_path:
        ot = nt.nodes.new("ShaderNodeTexImage")
        ot.image = bpy.data.images.load(orm_path)
        ot.image.colorspace_settings.name = "Non-Color"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(ot.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
    return m


def make_obj(name, bm, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    for mat in mats:
        me.materials.append(mat)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def make_empty(name, parent, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    e.parent = parent
    return e


def loft_rings(bm, uvl, rings_pts, u_vals, mat_idx=0, cap_start=True, cap_end=True, smooth=True):
    """Lofts a closed tube through a list of rings (each ring = list of N 3D points)."""
    n = len(rings_pts[0])
    v_rings = [[bm.verts.new(p) for p in ring] for ring in rings_pts]
    for i in range(len(v_rings) - 1):
        r0, r1 = v_rings[i], v_rings[i + 1]
        u0, u1 = u_vals[i], u_vals[i + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = smooth
            for lp, uv in zip(f.loops, ((u0, k / n), (u0, (k + 1) / n), (u1, (k + 1) / n), (u1, k / n))):
                lp[uvl].uv = uv
    if cap_start:
        f = bm.faces.new(list(reversed(v_rings[0])))
        f.material_index = mat_idx
        for lp in f.loops:
            lp[uvl].uv = (u_vals[0], 0.5)
    if cap_end:
        f = bm.faces.new(v_rings[-1])
        f.material_index = mat_idx
        for lp in f.loops:
            lp[uvl].uv = (u_vals[-1], 0.5)


def naca_airfoil_2d(n_half=12, thick=0.12, camber=0.015):
    """Returns closed 2D airfoil points (chord 0..1 from LE to TE, z thickness) counter-clockwise."""
    # Cosine spacing for crisp leading edge
    xs = [0.5 * (1.0 - math.cos(math.pi * i / n_half)) for i in range(n_half + 1)]
    upper, lower = [], []
    for x in xs:
        yt = 5.0 * thick * (0.2969 * math.sqrt(max(x, 0.0)) - 0.1260 * x - 0.3516 * x**2 + 0.2843 * x**3 - 0.1036 * x**4)
        yc = camber * 4.0 * x * (1.0 - x)
        upper.append((x, yc + yt))
        lower.append((x, yc - yt))
    # Combine LE -> upper -> TE -> lower (skip duplicate LE/TE)
    return upper + list(reversed(lower[1:-1]))


def loft_wing_surface(bm, uvl, stations, side=1, mat_idx=0, thick_scale=1.0, camber=0.015):
    """stations: list of (span_x, le_y, chord, z_center, thickness_ratio, twist_deg).
    side: +1 starboard (+X), -1 port (-X)."""
    foil_base = naca_airfoil_2d(n_half=11, thick=0.12, camber=camber)
    n = len(foil_base)
    rings = []
    v_vals = []
    max_s = max(abs(st[0]) for st in stations) or 1.0
    for (sx, le_y, chord, zc, tr, twist_deg) in stations:
        tw = math.radians(twist_deg)
        ct, st_ = math.cos(tw), math.sin(tw)
        ring = []
        for (fx, fz) in foil_base:
            # fx = 0 at LE -> 1 at TE (in Blender +Y is forward, so TE is le_y - chord * fx)
            ly = -fx * chord
            lz = fz * (tr / 0.12) * chord * thick_scale
            # apply twist
            ry = ly * ct - lz * st_
            rz = ly * st_ + lz * ct
            ring.append((side * sx, le_y + ry, zc + rz))
        if side < 0:
            ring.reverse()
        rings.append(ring)
        v_vals.append(abs(sx) / max_s)

    v_rings = [[bm.verts.new(p) for p in ring] for ring in rings]
    for i in range(len(v_rings) - 1):
        r0, r1 = v_rings[i], v_rings[i + 1]
        v0, v1 = v_vals[i], v_vals[i + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = True
            u_a = foil_base[k if side > 0 else (n - 1 - k)][0]
            u_b = foil_base[kn if side > 0 else (n - 1 - kn)][0]
            for lp, uv in zip(f.loops, ((u_a, v0), (u_b, v0), (u_b, v1), (u_a, v1))):
                lp[uvl].uv = uv
    # Tip cap
    f_tip = bm.faces.new(v_rings[-1])
    f_tip.material_index = mat_idx
    for lp in f_tip.loops:
        lp[uvl].uv = (0.5, 1.0)


def build_p8():
    m_fuse = pbr_mat("P8_Airframe",
                     os.path.join(TEX, "p8_airframe_albedo.png"),
                     os.path.join(TEX, "p8_airframe_normal.png"),
                     os.path.join(TEX, "p8_airframe_orm.png"))
    m_wing = pbr_mat("P8_Wing",
                     os.path.join(TEX, "p8_wing_albedo.png"),
                     os.path.join(TEX, "p8_wing_normal.png"),
                     os.path.join(TEX, "p8_wing_orm.png"))
    m_nacelle = pbr_mat("P8_Nacelle", None, rough=0.28, metal=0.10, base_color=(0.30, 0.33, 0.37))
    m_glass = pbr_mat("P8_Glass", None, rough=0.05, metal=0.20, base_color=(0.025, 0.04, 0.065))
    m_metal = pbr_mat("P8_Metal", None, rough=0.22, metal=0.88, base_color=(0.72, 0.74, 0.77))
    m_dark = pbr_mat("P8_Dark", None, rough=0.45, metal=0.65, base_color=(0.10, 0.11, 0.13))
    m_tire = pbr_mat("P8_Tire", None, rough=0.85, metal=0.05, base_color=(0.05, 0.05, 0.055))
    m_harpoon = pbr_mat("P8_HarpoonBody", None, rough=0.34, metal=0.06, base_color=(0.78, 0.80, 0.81))
    m_hp_nose = pbr_mat("P8_HarpoonRadome", None, rough=0.26, metal=0.04, base_color=(0.86, 0.85, 0.82))
    m_hp_band = pbr_mat("P8_HarpoonBand", None, rough=0.40, metal=0.05, base_color=(0.82, 0.68, 0.14))
    m_hp_fin = pbr_mat("P8_HarpoonFin", None, rough=0.38, metal=0.18, base_color=(0.46, 0.48, 0.50))

    root = bpy.data.objects.new("P8_Poseidon", None)
    bpy.context.scene.collection.objects.link(root)

    # ================================================================ 1. Sculpted 737-800 / P-8A Fuselage
    bm_f = bmesh.new()
    uvf = bm_f.loops.layers.uv.new("UVMap")
    # Stations: (y, half_width, top_z, bottom_z) — length 39.47 m (y = -20.50 .. +18.97)
    fuse_stations = [
        (-20.50, 0.16,  1.22,  0.90),  # APU tail tip
        (-19.40, 0.42,  1.45,  0.55),
        (-17.20, 0.85,  1.72,  0.02),
        (-14.20, 1.32,  1.92, -0.68),
        (-10.80, 1.72,  2.02, -1.42),
        ( -7.50, 1.88,  2.05, -1.86),  # aft cabin full section
        (  0.00, 1.88,  2.05, -1.96),  # mid wing-box
        (  9.50, 1.88,  2.05, -1.96),  # forward cabin
        ( 13.40, 1.84,  2.02, -1.92),  # cockpit brow starts
        ( 14.80, 1.66,  1.86, -1.78),  # windshield crown
        ( 16.00, 1.38,  1.32, -1.52),  # stepped 737 nose brow
        ( 17.20, 1.02,  0.86, -1.16),
        ( 18.10, 0.64,  0.46, -0.78),
        ( 18.68, 0.30,  0.14, -0.44),
        ( 18.97, 0.04, -0.10, -0.22),  # radome tip
    ]
    seg = 32
    y_min, y_max = fuse_stations[0][0], fuse_stations[-1][0]
    rings, uvals = [], []
    for (y, hw, tz, bz) in fuse_stations:
        cz = 0.5 * (tz + bz)
        hz = 0.5 * (tz - bz)
        ring = []
        for k in range(seg):
            # angle 0 = bottom (belly), pi/2 = stbd, pi = top, 3pi/2 = port
            a = 2.0 * math.pi * k / seg
            x = math.sin(a) * hw
            # subtle 737 double-bubble cross-section (slightly fuller upper lobe)
            c = -math.cos(a)
            w_mod = 1.0 + 0.03 * max(c, 0.0)
            z = cz + c * hz
            ring.append((x * w_mod, y, z))
        rings.append(ring)
        uvals.append((y - y_min) / (y_max - y_min))
    loft_rings(bm_f, uvf, rings, uvals, mat_idx=0, cap_start=True, cap_end=True, smooth=True)

    # Wing-to-body belly fairing canoe (smooth lofted blister under wing box y = -5.5 .. +5.5)
    belly_st = [
        (-5.8, 0.65, -1.55, -2.02),
        (-3.2, 1.82, -1.20, -2.28),
        ( 1.2, 1.92, -1.15, -2.30),
        ( 4.0, 1.65, -1.30, -2.22),
        ( 6.0, 0.75, -1.60, -2.02),
    ]
    brings, buv = [], []
    for (y, hw, tz, bz) in belly_st:
        cz, hz = 0.5 * (tz + bz), 0.5 * (tz - bz)
        brings.append([(math.sin(2 * math.pi * k / 20) * hw, y, cz - math.cos(2 * math.pi * k / 20) * hz) for k in range(20)])
        buv.append((y - y_min) / (y_max - y_min))
    loft_rings(bm_f, uvf, brings, buv, mat_idx=0, cap_start=True, cap_end=True, smooth=True)

    # Dorsal SATCOM / ESM canoe fairing + aft tail ESM blister + forward belly EO/IR turret
    for (y0, y1, hw, zc, hz) in (
        ( 2.0,  6.5, 0.42,  2.14, 0.24),  # dorsal SATCOM radome
        (-19.2, -16.8, 0.36, 0.15, 0.28), # aft ventral ESM pod (visible in P-8 Plain.png!)
        ( 10.2, 11.8, 0.34, -2.06, 0.24), # forward belly EO/IR fairing
    ):
        pr, pu = [], []
        for t in (0.0, 0.2, 0.5, 0.8, 1.0):
            s = math.sin(math.pi * t) ** 0.55
            y = y0 + (y1 - y0) * t
            pr.append([(math.sin(2 * math.pi * k / 16) * hw * max(s, 0.15), y, zc - math.cos(2 * math.pi * k / 16) * hz * max(s, 0.15)) for k in range(16)])
            pu.append((y - y_min) / (y_max - y_min))
        loft_rings(bm_f, uvf, pr, pu, mat_idx=0, cap_start=True, cap_end=True, smooth=True)

    # Recessed main wheel well dark tires flush in the belly (signature 737 detail visible in P-8 with Harpoon.png!)
    for side in (-1, 1):
        res = bmesh.ops.create_cone(bm_f, cap_ends=True, cap_tris=False, segments=20, radius1=0.56, radius2=0.56, depth=0.14)
        bmesh.ops.translate(bm_f, vec=(side * 0.68, -1.65, -2.26), verts=res["verts"])
        for f in bm_f.faces:
            if all(v in res["verts"] for v in f.verts):
                f.material_index = 4  # tire rubber
                for lp in f.loops:
                    lp[uvf].uv = (0.5, 0.5)

    # (6-pane Boeing 737 cockpit windshield is baked flush into p8_airframe PBR albedo/roughness/normal maps)

    # APU exhaust metal pipe at tail tip
    res_apu = bmesh.ops.create_cone(bm_f, cap_ends=True, cap_tris=False, segments=14, radius1=0.14, radius2=0.11, depth=0.35)
    bmesh.ops.rotate(bm_f, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=res_apu["verts"])
    bmesh.ops.translate(bm_f, vec=(0.0, -20.58, 1.06), verts=res_apu["verts"])
    for f in bm_f.faces:
        if all(v in res_apu["verts"] for v in f.verts):
            f.material_index = 3  # dark metal

    make_obj("P8_Fuselage", bm_f, [m_fuse, m_metal, m_glass, m_dark, m_tire], root)

    # ================================================================ 2. Swept Wings + Raked Wingtips + Tail
    bm_w = bmesh.new()
    uvw = bm_w.loops.layers.uv.new("UVMap")

    # Main wing stations: (span_x, le_y, chord, z_center, thickness_ratio, twist_deg)
    # 37.64 m span (half-span 18.82 m), 25 deg sweep, 5 deg dihedral, sharply swept raked wingtips (16.4 -> 18.82 m)!
    wing_st = [
        ( 1.55,  4.40, 7.20, -1.15, 0.135,  1.5),  # root inside wing-box
        ( 4.80,  2.75, 5.15, -0.82, 0.115,  0.5),  # engine station
        ( 9.50,  0.45, 3.65, -0.38, 0.100, -0.5),  # mid-wing pylon station
        (14.50, -2.05, 2.45,  0.10, 0.092, -1.5),  # outer wing
        (16.40, -3.02, 1.98,  0.28, 0.088, -2.0),  # raked wingtip start
        (18.00, -4.45, 1.12,  0.48, 0.080, -2.5),  # swept raked tip
        (18.82, -5.45, 0.42,  0.62, 0.072, -3.0),  # sharp raked tip end
    ]
    for side in (-1, 1):
        loft_wing_surface(bm_w, uvw, wing_st, side=side, mat_idx=0, camber=0.018)

        # 3 Flap-track canoe fairings under each wing (super visible in both reference photos!)
        for (fx, fy, flen, fz) in (
            ( 4.2, -1.8, 2.3, -1.05),
            ( 8.2, -2.6, 2.0, -0.62),
            (11.6, -3.4, 1.7, -0.26),
        ):
            cr, cu = [], []
            for t in (0.0, 0.25, 0.65, 1.0):
                r = 0.14 * max(math.sin(math.pi * t) ** 0.5, 0.12)
                y = fy + (0.5 - t) * flen
                cr.append([(side * fx + math.cos(2 * math.pi * k / 10) * r * 0.7, y, fz + math.sin(2 * math.pi * k / 10) * r) for k in range(10)])
                cu.append(t)
            loft_rings(bm_w, uvw, cr, cu, mat_idx=0, cap_start=True, cap_end=True, smooth=True)

        # Swept horizontal stabilizers (span ~14.35 m -> half-span 7.18 m)
        hstab_st = [
            (0.45, -15.30, 3.35, 0.95, 0.105, 0.0),
            (3.60, -17.35, 2.25, 1.28, 0.095, 0.0),
            (7.18, -19.85, 1.05, 1.65, 0.085, 0.0),
        ]
        loft_wing_surface(bm_w, uvw, hstab_st, side=side, mat_idx=0, camber=0.0)

    # Vertical stabilizer + Boeing 737 curved dorsal fillet (root seated deep into sloping tail cone so zero aft gap!)
    v_foil = naca_airfoil_2d(n_half=10, thick=0.11, camber=0.0)
    v_stations = [
        ( 1.02, -10.40, 9.20, 0.07),  # deep root embedded inside sloping tail cone (y=-19.6 -> tz~1.42)
        ( 1.85, -10.80, 8.85, 0.08),  # fuselage dorsal crown exit
        ( 2.65, -12.70, 7.05, 0.095), # dorsal fillet transition
        ( 4.15, -14.15, 5.35, 0.105),
        ( 7.20, -16.45, 3.65, 0.10),
        (10.55, -19.00, 1.95, 0.092), # top of vertical fin
    ]
    v_rings = []
    for (sz, le_y, chord, tr) in v_stations:
        ring = []
        for (fx, ft) in v_foil:
            ring.append((ft * (tr / 0.11) * chord, le_y - fx * chord, sz))
        v_rings.append(ring)
    loft_rings(bm_w, uvw, v_rings, [0.0, 0.12, 0.28, 0.48, 0.74, 1.0], mat_idx=0, cap_start=False, cap_end=True, smooth=True)

    make_obj("P8_Wings_Tail", bm_w, [m_wing], root)

    # ================================================================ 3. Twin CFM56-7B Turbofan Engines
    bm_e = bmesh.new()
    uve = bm_e.loops.layers.uv.new("UVMap")
    for side in (-1, 1):
        ex, ey, ez = side * 4.85, 3.45, -1.78
        # Sculpted flattened-bottom ("hamster pouch") 737 NG nacelle: (dy, rx, rz_top, rz_bot)
        nac_st = [
            (-1.95, 0.72, 0.72, 0.68),  # fan cowl trailing edge
            (-0.60, 1.08, 1.06, 0.96),
            ( 0.80, 1.12, 1.10, 0.98),  # max nacelle section (flattened bottom!)
            ( 1.85, 1.02, 1.00, 0.90),
            ( 2.18, 0.92, 0.90, 0.82),  # intake lip outer
        ]
        nrings, nuv = [], []
        for (dy, rx, rzt, rzb) in nac_st:
            ring = []
            for k in range(28):
                a = 2.0 * math.pi * k / 28
                ca, sa = math.cos(a), math.sin(a)
                rz = rzt if sa >= 0 else rzb
                ring.append((ex + ca * rx, ey + dy, ez + sa * rz))
            nrings.append(ring)
            nuv.append((dy + 2.0) / 4.2)
        loft_rings(bm_e, uve, nrings, nuv, mat_idx=0, cap_start=True, cap_end=False, smooth=True)

        # Bright brushed-metal intake lip ring + dark hollow intake duct
        lip_st = [
            (2.14, 0.94, 0.92, 0.84),
            (2.26, 0.88, 0.86, 0.78),
            (2.18, 0.78, 0.76, 0.70),
            (1.10, 0.76, 0.74, 0.68),
        ]
        lrings, luv = [], []
        for idx_l, (dy, rx, rzt, rzb) in enumerate(lip_st):
            ring = []
            for k in range(28):
                a = 2.0 * math.pi * k / 28
                ca, sa = math.cos(a), math.sin(a)
                rz = rzt if sa >= 0 else rzb
                ring.append((ex + ca * rx, ey + dy, ez + sa * rz))
            lrings.append(ring)
            luv.append(idx_l / 3.0)
        loft_rings(bm_e, uve, lrings[:3], luv[:3], mat_idx=1, cap_start=False, cap_end=False, smooth=True)  # shiny lip
        loft_rings(bm_e, uve, lrings[2:], luv[2:], mat_idx=2, cap_start=False, cap_end=True, smooth=True)   # dark duct

        # Spinner cone inside intake
        res_sp = bmesh.ops.create_cone(bm_e, cap_ends=True, cap_tris=False, segments=16, radius1=0.24, radius2=0.02, depth=0.45)
        bmesh.ops.rotate(bm_e, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(-90), 3, "X"), verts=res_sp["verts"])
        bmesh.ops.translate(bm_e, vec=(ex, ey + 1.32, ez), verts=res_sp["verts"])
        for f in bm_e.faces:
            if all(v in res_sp["verts"] for v in f.verts):
                f.material_index = 2

        # Rear core exhaust nozzle & central plug cone (metallic dark steel)
        res_ex = bmesh.ops.create_cone(bm_e, cap_ends=True, cap_tris=False, segments=20, radius1=0.62, radius2=0.44, depth=1.15)
        bmesh.ops.rotate(bm_e, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=res_ex["verts"])
        bmesh.ops.translate(bm_e, vec=(ex, ey - 2.35, ez), verts=res_ex["verts"])
        for f in bm_e.faces:
            if all(v in res_ex["verts"] for v in f.verts):
                f.material_index = 2

        # Sculpted over-wing engine pylon fairing connecting nacelle to wing
        p_st = [
            ( 0.00, ey + 1.55, 3.60, ez + 0.85, 0.14),
            ( 0.00, ey + 0.60, 4.20, ez + 1.30, 0.16),
        ]
        # Simple streamlined lofted pylon
        py_r0 = [(ex + math.cos(2 * math.pi * k / 12) * 0.24, ey + 0.25 + math.sin(2 * math.pi * k / 12) * 1.65, ez + 0.82) for k in range(12)]
        py_r1 = [(ex + math.cos(2 * math.pi * k / 12) * 0.20, ey - 0.55 + math.sin(2 * math.pi * k / 12) * 2.15, ez + 1.32) for k in range(12)]
        loft_rings(bm_e, uve, [py_r0, py_r1], [0.0, 1.0], mat_idx=0, cap_start=True, cap_end=True, smooth=True)

    make_obj("P8_Engines", bm_e, [m_nacelle, m_metal, m_dark], root)

    # ================================================================ 4. 4 Underwing Weapon Pylons + 4 Visible AGM-84D Harpoons
    # Positioned outboard of engines (matching P-8 with Harpoon.png: inboard & outboard stations on each wing!)
    pylon_coords = [
        (-7.60, 0.55, -0.58),  # Pylon 1: port inboard
        (+7.60, 0.55, -0.58),  # Pylon 2: stbd inboard
        (-9.60, -0.40, -0.40), # Pylon 3: port outboard
        (+9.60, -0.40, -0.40), # Pylon 4: stbd outboard
    ]
    bm_p = bmesh.new()
    uvp = bm_p.loops.layers.uv.new("UVMap")
    for idx, (px, py, pz) in enumerate(pylon_coords, start=1):
        # Streamlined airfoil-shaped weapon pylon
        r_top = [(px + math.cos(2 * math.pi * k / 12) * 0.11, py + math.sin(2 * math.pi * k / 12) * 1.25, pz) for k in range(12)]
        r_bot = [(px + math.cos(2 * math.pi * k / 12) * 0.08, py + 0.10 + math.sin(2 * math.pi * k / 12) * 1.05, pz - 0.52) for k in range(12)]
        loft_rings(bm_p, uvp, [r_top, r_bot], [0.0, 1.0], mat_idx=0, cap_start=True, cap_end=True, smooth=True)

        # Release empty Pylon_1..4 right below pylon rack
        drop_pos = (px, py + 0.15, pz - 0.72)
        make_empty(f"Pylon_{idx}", root, loc=drop_pos)

        # Detailed air-launched AGM-84D Harpoon (no ship booster: 3.84 m cylindrical body, rounded ogive nosecone,
        # yellow live-warhead band, 4 clipped-delta cruciform mid-wings, 4 aft cruciform control fins, flush belly J402 intake)
        bh = bmesh.new()
        uvh = bh.loops.layers.uv.new("UVMap")
        R = 0.1715
        # Boat-tail nozzle -> main cylindrical body -> yellow warhead band -> ogive radome nosecone
        segs_hp = [
            # (y_start, y_end, r_start, r_end, mat_idx)
            (-1.92, -1.76, R * 0.72, R * 0.96, 4),  # dark metallic exhaust boat-tail
            (-1.76,  0.55, R,        R,        0),  # aft & mid white/light-grey fuselage
            ( 0.55,  0.67, R * 1.003, R * 1.003, 2),# yellow live-warhead tactical band
            ( 0.67,  1.24, R,        R,        0),  # forward guidance section
        ]
        for (ys, ye, rs, re, midx) in segs_hp:
            r0 = [(math.cos(2 * math.pi * k / 18) * rs, ys, math.sin(2 * math.pi * k / 18) * rs) for k in range(18)]
            r1 = [(math.cos(2 * math.pi * k / 18) * re, ye, math.sin(2 * math.pi * k / 18) * re) for k in range(18)]
            loft_rings(bh, uvh, [r0, r1], [0.0, 1.0], mat_idx=midx, cap_start=(ys < -1.90), cap_end=False, smooth=True)
        # Smooth 6-station ogive radome nosecone (y = 1.24 .. 1.92)
        nose_rings, nose_u = [], []
        for idx_n in range(7):
            t = idx_n / 6.0
            yn = 1.24 + 0.68 * t
            rn = max(R * math.cos(t * math.pi * 0.5) ** 0.72, 0.008)
            nose_rings.append([(math.cos(2 * math.pi * k / 18) * rn, yn, math.sin(2 * math.pi * k / 18) * rn) for k in range(18)])
            nose_u.append(t)
        loft_rings(bh, uvh, nose_rings, nose_u, mat_idx=1, cap_start=False, cap_end=True, smooth=True)

        # Flush ventral J402 turbojet air intake scoop under aft body
        scoop_r0 = [(math.cos(2 * math.pi * k / 10) * 0.065, -0.78, -R - 0.02 + math.sin(2 * math.pi * k / 10) * 0.045) for k in range(10)]
        scoop_r1 = [(math.cos(2 * math.pi * k / 10) * 0.055, -1.25, -R + 0.01 + math.sin(2 * math.pi * k / 10) * 0.035) for k in range(10)]
        loft_rings(bh, uvh, [scoop_r0, scoop_r1], [0.0, 1.0], mat_idx=4, cap_start=True, cap_end=True, smooth=True)

        # 4 clipped-delta cruciform mid-wings + 4 aft cruciform control fins (real AGM-84D 91.4 cm span -> half-span 0.457 m!)
        for deg in (45, 135, 225, 315):
            a = math.radians(deg)
            ca, sa = math.cos(a), math.sin(a)
            tx, tz = -sa * 0.010, ca * 0.010  # crisp fin thickness
            for (y_le_r, y_te_r, y_le_t, y_te_t, r_tip) in (
                ( 0.16, -0.46, -0.14, -0.42, 0.46),  # Harpoon clipped-delta mid-wing
                (-1.46, -1.78, -1.62, -1.78, 0.41),  # Harpoon aft cruciform tail fin
            ):
                p_base = [
                    (ca * R * 0.92 + tx, y_le_r, sa * R * 0.92 + tz),
                    (ca * R * 0.92 + tx, y_te_r, sa * R * 0.92 + tz),
                    (ca * R * 0.92 - tx, y_te_r, sa * R * 0.92 - tz),
                    (ca * R * 0.92 - tx, y_le_r, sa * R * 0.92 - tz),
                ]
                p_tip = [
                    (ca * r_tip + tx * 0.4, y_le_t, sa * r_tip + tz * 0.4),
                    (ca * r_tip + tx * 0.4, y_te_t, sa * r_tip + tz * 0.4),
                    (ca * r_tip - tx * 0.4, y_te_t, sa * r_tip - tz * 0.4),
                    (ca * r_tip - tx * 0.4, y_le_t, sa * r_tip - tz * 0.4),
                ]
                loft_rings(bh, uvh, [p_base, p_tip], [0.0, 1.0], mat_idx=3, cap_start=False, cap_end=True, smooth=False)

        make_obj(f"Round_{idx}", bh, [m_harpoon, m_hp_nose, m_hp_band, m_hp_fin, m_dark], root, loc=drop_pos)

    make_obj("P8_Pylons", bm_p, [m_nacelle], root)

    # ================================================================ 5. Far LOD (~180 tris)
    bfar = bmesh.new()
    uvfar = bfar.loops.layers.uv.new("UVMap")
    # Simple low-seg fuselage + wings + tail
    far_st = [(-20.5, 0.2, 1.0), (-10.0, 1.85, 0.2), (13.0, 1.85, 0.0), (19.0, 0.1, -0.1)]
    frings = [[(math.cos(2 * math.pi * k / 8) * r, y, z + math.sin(2 * math.pi * k / 8) * r) for k in range(8)] for (y, r, z) in far_st]
    loft_rings(bfar, uvfar, frings, [0.0, 0.3, 0.85, 1.0], mat_idx=0, cap_start=True, cap_end=True, smooth=True)
    for side in (-1, 1):
        loft_wing_surface(bfar, uvfar, [(1.5, 4.4, 7.0, -1.1, 0.11, 0), (18.8, -5.4, 0.5, 0.6, 0.07, 0)], side=side, mat_idx=0)
        loft_wing_surface(bfar, uvfar, [(0.4, -15.3, 3.2, 1.0, 0.09, 0), (7.1, -19.8, 1.0, 1.6, 0.08, 0)], side=side, mat_idx=0)
    make_obj("P8_Far", bfar, [m_fuse], root)

    return root


def export_gltf(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLTF_SEPARATE",
        use_selection=True,
        export_texture_dir="textures",
        export_apply=True,
        export_yup=True,
    )
    tris = sum(len(o.data.polygons) for o in [root] + list(root.children_recursive) if o.type == "MESH")
    print(f"EXPORTED {path} ({tris} faces)")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_textures()
    p8 = build_p8()
    export_gltf(p8, os.path.join(OUT, "p8.gltf"))
