"""RGM-84D Harpoon missile + Mk 141 quad canister launcher (headless Blender 5.2 / bpy).

References:
  - Generated Assets/harpmd.jpg (RGM-84D in flight: white cylindrical body, ogive nose, 4 cruciform X-wings,
    4 cruciform X-tail fins, brown + dark-blue ordnance bands, ventral intake, dark recessed exhaust)
  - Generated Assets/launcher_harpoon.jpg (Mk 141 2x2 cylindrical haze-grey canisters at 35 deg elevation,
    stiffening rings, square steel cradles with diagonal gussets, A-frame pedestal, tan frangible end-caps)

Coordinate convention: built along Blender +Y (nose forward), Z up, so glTF export (export_yup=True)
gives Godot -Z forward, Y up.

Missile nodes driven by weapons/Missile.cs:
  Harpoon           root
  Harpoon_Body      cylindrical body, ogive radome, ventral intake, tail fins, sustainer nozzle
  NSM_Wing_L / R    (paired cruciform wing assemblies so Missile.cs wing-deploy animation works cleanly!)
  NSM_Booster       round solid booster with clamp ring, 4 booster fins, steel nozzle
  Harpoon_Far       ~140-tri far LOD (body + 4 wings)
  Harpoon_BoosterFar ~40-tri far LOD of booster
  Exhaust_Booster / Exhaust_Sustainer / Nose_Tip  empties

Mk 141 Launcher nodes driven by weapons/NsmLauncher.cs:
  Mk141             root (origin at deck mounting pad centre, firing along +Y at 35 deg elevation)
  Mk141_Frame       pedestal, A-frame legs, junction box, 2 square cradles with gussets, 4 outer canisters
  Cell_1..4         empties at canister mouths (-Z local in Godot = firing axis; +Y in Blender)
  Round_1..4        empties at canister rear/round base (firing axis = mouth - round)
  Cover_1..4        tan fiberglass frangible front end-caps (hidden/burst on launch)

Usage:
  blender -b --python tools/blender/harpoon/build_harpoon.py
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/weapons/harpoon")
TEX = os.path.join(OUT, "textures")
os.makedirs(TEX, exist_ok=True)


# ================================================================ pure-numpy textures -> PNG via bpy
def save_png(arr, path, srgb=True):
    """arr: float32 (H, W, 3) or (H, W, 4) in [0, 1]."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1)
    else:
        rgba = arr.astype(np.float32)
    # Blender image pixels are bottom-to-top, float32
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def simple_noise(h, w, seed, grid=16):
    rng = np.random.default_rng(seed)
    g = rng.random((grid + 1, grid + 1), dtype=np.float32)
    ys = np.linspace(0, grid - 1e-4, h)
    xs = np.linspace(0, grid - 1e-4, w)
    y0 = np.floor(ys).astype(int)
    x0 = np.floor(xs).astype(int)
    fy = (ys - y0)[:, None]
    fx = (xs - x0)[None, :]
    v00 = g[y0[:, None], x0[None, :]]
    v10 = g[y0[:, None], x0[None, :] + 1]
    v01 = g[y0[:, None] + 1, x0[None, :]]
    v11 = g[y0[:, None] + 1, x0[None, :] + 1]
    return (v00 * (1 - fx) + v10 * fx) * (1 - fy) + (v01 * (1 - fx) + v11 * fx) * fy


def generate_textures():
    # ---- 1. Harpoon body paint (1024 x 512): U = tail(0)..nose(1), V = around cylinder
    W, H = 1024, 512
    n = 0.6 * simple_noise(H, W, 11, 12) + 0.4 * simple_noise(H, W, 22, 48)
    # Crisp naval missile off-white (sRGB ~226/228/224, slightly warm so it doesn't clip pure white)
    alb = np.empty((H, W, 3), np.float32)
    alb[..., 0] = 0.87 + 0.04 * (n - 0.5)
    alb[..., 1] = 0.88 + 0.04 * (n - 0.5)
    alb[..., 2] = 0.86 + 0.04 * (n - 0.5)
    rough = 0.42 + 0.08 * n
    metal = np.zeros((H, W), np.float32)

    u = np.linspace(0, 1, W)[None, :]
    # Panel seam lines along fuselage
    for pos in (0.08, 0.24, 0.48, 0.62, 0.72, 0.84):
        m = np.abs(u - pos) < 0.0022
        alb[np.broadcast_to(m, (H, W))] *= 0.72
        rough[np.broadcast_to(m, (H, W))] = 0.75

    # Ordnance bands matching harpmd.jpg:
    # Wide tan/brown warhead band around u=0.66..0.71, dark blue/black band at u=0.58..0.592, thin red-brown tail band at u=0.14..0.15
    tan_band = np.broadcast_to((u >= 0.66) & (u <= 0.705), (H, W))
    alb[tan_band] = np.array([0.62, 0.56, 0.46], np.float32)
    blue_band = np.broadcast_to((u >= 0.575) & (u <= 0.588), (H, W))
    alb[blue_band] = np.array([0.14, 0.20, 0.28], np.float32)
    brown_band = np.broadcast_to((u >= 0.145) & (u <= 0.158), (H, W))
    alb[brown_band] = np.array([0.46, 0.22, 0.14], np.float32)
    # Warm composite radome tip (u > 0.90)
    radome = np.broadcast_to(u >= 0.91, (H, W))
    alb[radome] *= np.array([0.97, 0.96, 0.92], np.float32)
    # Dark soot at very tail (u < 0.04)
    tail = np.clip(1.0 - u / 0.04, 0.0, 1.0)
    alb *= (1.0 - 0.55 * tail[..., None])

    # Subtle stencil bars on both sides
    for v_center in (0.25, 0.75):
        y0, y1 = int((v_center - 0.025) * H), int((v_center + 0.025) * H)
        for x0 in range(int(0.74 * W), int(0.82 * W), 14):
            alb[y0:y1, x0:x0 + 8] *= 0.25

    save_png(alb, os.path.join(TEX, "harpoon_paint_albedo.png"), srgb=True)
    orm = np.dstack([np.ones((H, W), np.float32), rough, metal])
    save_png(orm, os.path.join(TEX, "harpoon_paint_orm.png"), srgb=False)

    # ---- 2. Booster casing (512 x 256): off-white/pale-grey metal + dark steel nozzle end
    W2, H2 = 512, 256
    n2 = simple_noise(H2, W2, 33, 16)
    balb = np.empty((H2, W2, 3), np.float32)
    balb[..., 0] = 0.76 + 0.05 * (n2 - 0.5)
    balb[..., 1] = 0.77 + 0.05 * (n2 - 0.5)
    balb[..., 2] = 0.75 + 0.05 * (n2 - 0.5)
    u2 = np.linspace(0, 1, W2)[None, :]
    b_rough = 0.45 + 0.08 * n2
    b_metal = np.full((H2, W2), 0.15, np.float32)
    noz = np.broadcast_to(u2 < 0.18, (H2, W2))
    balb[noz] = np.array([0.22, 0.23, 0.25], np.float32)
    b_rough[noz] = 0.35
    b_metal[noz] = 0.85
    clamp = np.broadcast_to(u2 > 0.90, (H2, W2))
    balb[clamp] = np.array([0.34, 0.36, 0.38], np.float32)
    b_metal[clamp] = 0.70
    save_png(balb, os.path.join(TEX, "harpoon_booster_albedo.png"), srgb=True)
    save_png(np.dstack([np.ones((H2, W2), np.float32), b_rough, b_metal]), os.path.join(TEX, "harpoon_booster_orm.png"), srgb=False)

    # ---- 3. Mk 141 launcher haze grey (512 x 512) — matches LCS 2 haze grey (~sRGB 128,131,134)
    W3, H3 = 512, 512
    n3 = 0.6 * simple_noise(H3, W3, 44, 12) + 0.4 * simple_noise(H3, W3, 55, 40)
    malb = np.empty((H3, W3, 3), np.float32)
    malb[..., 0] = 0.48 + 0.05 * (n3 - 0.5)
    malb[..., 1] = 0.50 + 0.05 * (n3 - 0.5)
    malb[..., 2] = 0.52 + 0.05 * (n3 - 0.5)
    mrough = 0.62 + 0.10 * n3
    mmetal = np.full((H3, W3), 0.12, np.float32)
    save_png(malb, os.path.join(TEX, "mk141_albedo.png"), srgb=True)
    save_png(np.dstack([np.ones((H3, W3), np.float32), mrough, mmetal]), os.path.join(TEX, "mk141_orm.png"), srgb=False)

    # ---- 4. Mk 141 tan fiberglass frangible end-cap (256 x 256) with riveted rim
    W4, H4 = 256, 256
    n4 = simple_noise(H4, W4, 66, 20)
    calb = np.empty((H4, W4, 3), np.float32)
    calb[..., 0] = 0.64 + 0.05 * (n4 - 0.5)
    calb[..., 1] = 0.58 + 0.05 * (n4 - 0.5)
    calb[..., 2] = 0.45 + 0.04 * (n4 - 0.5)
    yy, xx = np.mgrid[0:H4, 0:W4]
    rr = np.sqrt(((xx - W4 * 0.5) / (W4 * 0.5)) ** 2 + ((yy - H4 * 0.5) / (H4 * 0.5)) ** 2)
    rim = rr > 0.86
    calb[rim] = np.array([0.38, 0.40, 0.42], np.float32)
    save_png(calb, os.path.join(TEX, "mk141_cap_albedo.png"), srgb=True)


# ================================================================ Blender material & mesh helpers
def pbr_mat(name, alb_path, orm_path=None, rough=0.55, metal=0.0, base_color=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    if alb_path:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(alb_path)
        tex.image.colorspace_settings.name = "sRGB"
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    elif base_color is not None:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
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


def add_lathe_y(bm, uvl, profile, seg=24, mat_idx=0, cap_ends=True):
    """profile: list of (y, radius). Builds cylindrical lathe along +Y with cylindrical UVs (u=y norm, v=angle)."""
    y_min = min(p[0] for p in profile)
    y_max = max(p[0] for p in profile)
    y_span = max(y_max - y_min, 1e-4)
    rings = []
    for y, r in profile:
        if r < 1e-4:
            v = bm.verts.new((0.0, y, 0.0))
            rings.append([v])
        else:
            ring = []
            for k in range(seg):
                a = 2.0 * math.pi * k / seg
                ring.append(bm.verts.new((math.cos(a) * r, y, math.sin(a) * r)))
            rings.append(ring)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        u0 = (profile[i][0] - y_min) / y_span
        u1 = (profile[i + 1][0] - y_min) / y_span
        if len(r0) == 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[0], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = True
                for lp, uv in zip(f.loops, ((u0, (k + 0.5) / seg), (u1, (k + 1) / seg), (u1, k / seg))):
                    lp[uvl].uv = uv
        elif len(r1) == 1 and len(r0) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[0]))
                f.material_index = mat_idx
                f.smooth = True
                for lp, uv in zip(f.loops, ((u0, k / seg), (u0, (k + 1) / seg), (u1, (k + 0.5) / seg))):
                    lp[uvl].uv = uv
        elif len(r0) > 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = True
                for lp, uv in zip(f.loops, ((u0, k / seg), (u0, (k + 1) / seg), (u1, (k + 1) / seg), (u1, k / seg))):
                    lp[uvl].uv = uv

    if cap_ends:
        if len(rings[0]) > 1:
            f = bm.faces.new(list(reversed(rings[0])))
            f.material_index = mat_idx
            for lp in f.loops:
                lp[uvl].uv = (0.02, 0.5)
        if len(rings[-1]) > 1:
            f = bm.faces.new(rings[-1])
            f.material_index = mat_idx
            for lp in f.loops:
                lp[uvl].uv = (0.98, 0.5)


def add_fin(bm, uvl, y_root0, y_root1, y_tip0, y_tip1, r_root, r_tip, thick, angle_rad, mat_idx=0):
    """Adds a double-wedge/trapezoidal fin radiating outward at angle_rad around Y axis."""
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    # Radial outward = (ca, 0, sa), tangent = (-sa, 0, ca)
    def pt(y, r, t):
        return (ca * r - sa * t, y, sa * r + ca * t)

    ht = thick * 0.5
    # 8 vertices: root LE/TE (+/-ht), tip LE/TE (+/-ht)
    v = [
        bm.verts.new(pt(y_root0, r_root, -ht)),  # 0 root TE -
        bm.verts.new(pt(y_root1, r_root, -ht)),  # 1 root LE -
        bm.verts.new(pt(y_tip1, r_tip, -ht * 0.5)),  # 2 tip LE -
        bm.verts.new(pt(y_tip0, r_tip, -ht * 0.5)),  # 3 tip TE -
        bm.verts.new(pt(y_root0, r_root, +ht)),  # 4 root TE +
        bm.verts.new(pt(y_root1, r_root, +ht)),  # 5 root LE +
        bm.verts.new(pt(y_tip1, r_tip, +ht * 0.5)),  # 6 tip LE +
        bm.verts.new(pt(y_tip0, r_tip, +ht * 0.5)),  # 7 tip TE +
    ]
    faces = [
        (0, 1, 2, 3), (7, 6, 5, 4),
        (1, 5, 6, 2), (4, 0, 3, 7), (3, 2, 6, 7), (0, 4, 5, 1),
    ]
    for quad in faces:
        f = bm.faces.new([v[i] for i in quad])
        f.material_index = mat_idx
        for lp in f.loops:
            lp[uvl].uv = (0.40, 0.15)


def add_box(bm, uvl, center, size, rot_mat=None, mat_idx=0):
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    scale = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    xf = Matrix.Translation(center) @ (rot_mat.to_4x4() if rot_mat else Matrix.Identity(4)) @ scale
    bmesh.ops.transform(bm, matrix=xf, verts=verts)
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx
            for lp in f.loops:
                lp[uvl].uv = (0.5, 0.5)


def add_cyl_between(bm, uvl, p0, p1, r0, r1=None, seg=20, mat_idx=0, cap=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    length = d.length
    if length < 1e-5:
        return
    z_ax = d.normalized()
    ref = Vector((1, 0, 0)) if abs(z_ax.x) < 0.9 else Vector((0, 1, 0))
    x_ax = z_ax.cross(ref).normalized()
    y_ax = z_ax.cross(x_ax).normalized()
    rot = Matrix((x_ax, y_ax, z_ax)).transposed()
    ring0, ring1 = [], []
    for k in range(seg):
        a = 2.0 * math.pi * k / seg
        ca, sa = math.cos(a), math.sin(a)
        ring0.append(bm.verts.new(v0 + rot @ Vector((ca * r0, sa * r0, 0))))
        ring1.append(bm.verts.new(v1 + rot @ Vector((ca * r1, sa * r1, 0))))
    for k in range(seg):
        kn = (k + 1) % seg
        f = bm.faces.new((ring0[k], ring0[kn], ring1[kn], ring1[k]))
        f.material_index = mat_idx
        f.smooth = True
        for lp, uv in zip(f.loops, ((0, k / seg), (0, (k + 1) / seg), (1, (k + 1) / seg), (1, k / seg))):
            lp[uvl].uv = uv
    if cap:
        f0 = bm.faces.new(list(reversed(ring0)))
        f1 = bm.faces.new(ring1)
        f0.material_index = f1.material_index = mat_idx
        for f in (f0, f1):
            for k, lp in enumerate(f.loops):
                a = 2.0 * math.pi * k / seg
                lp[uvl].uv = (0.5 + 0.48 * math.cos(a), 0.5 + 0.48 * math.sin(a))


# ================================================================ 1. RGM-84D Harpoon Missile
def build_harpoon_missile():
    m_body = pbr_mat("Harpoon_Paint", os.path.join(TEX, "harpoon_paint_albedo.png"), os.path.join(TEX, "harpoon_paint_orm.png"))
    m_dark = pbr_mat("Harpoon_Dark", None, rough=0.35, metal=0.82, base_color=(0.14, 0.15, 0.17))
    m_boost = pbr_mat("Harpoon_Booster", os.path.join(TEX, "harpoon_booster_albedo.png"), os.path.join(TEX, "harpoon_booster_orm.png"))

    root = bpy.data.objects.new("Harpoon", None)
    bpy.context.scene.collection.objects.link(root)

    # Sustainer body: 3.84 m long (y = 0.0 tail .. 3.84 nose tip), diameter 0.343 m (radius 0.1715 m)
    R = 0.1715
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    profile = [
        (0.00, R * 0.80),   # slight boat-tail around exhaust
        (0.18, R),
        (3.18, R),
        (3.38, R * 0.94),
        (3.56, R * 0.78),
        (3.70, R * 0.52),
        (3.80, R * 0.22),
        (3.84, 0.0),        # ogive radome tip
    ]
    add_lathe_y(bm, uvl, profile, seg=28, mat_idx=0, cap_ends=True)

    # Recessed turbojet exhaust ring at tail (y = -0.02..0.04)
    add_lathe_y(bm, uvl, [(-0.02, R * 0.58), (0.04, R * 0.64)], seg=20, mat_idx=1, cap_ends=True)

    # Flush ventral turbojet scoop intake under aft belly (y = 1.15..1.65)
    add_box(bm, uvl, (0.0, 1.38, -R * 0.96), (0.14, 0.48, 0.08), mat_idx=0)
    add_box(bm, uvl, (0.0, 1.62, -R * 0.98), (0.11, 0.04, 0.06), mat_idx=1)

    # 4 cruciform tail control fins in X-arrangement (±45, ±135 deg) near y = 0.12..0.52
    for deg in (45, 135, 225, 315):
        add_fin(bm, uvl, y_root0=0.14, y_root1=0.50, y_tip0=0.12, y_tip1=0.34,
                r_root=R * 0.92, r_tip=R + 0.28, thick=0.020, angle_rad=math.radians(deg), mat_idx=0)

    make_obj("Harpoon_Body", bm, [m_body, m_dark], root)

    # 4 cruciform mid-body clipped-delta wings (0.914 m total span -> tip radius ~0.457 m from centreline)
    # Split into NSM_Wing_L (left pair: 135, 225 deg) and NSM_Wing_R (right pair: 45, 315 deg) so Missile.cs
    # animates wing deployment cleanly after booster separation!
    hinge_y = 1.92
    for name, angles, hx in (("NSM_Wing_R", (45, 315), R * 0.65), ("NSM_Wing_L", (135, 225), -R * 0.65)):
        bw = bmesh.new()
        wuv = bw.loops.layers.uv.new("UVMap")
        for deg in angles:
            # Build in local wing coordinates around (hx, hinge_y, 0)
            a = math.radians(deg)
            ca, sa = math.cos(a), math.sin(a)
            # Offset so root meets body cleanly
            add_fin(bw, wuv, y_root0=-0.38, y_root1=0.38, y_tip0=-0.26, y_tip1=0.14,
                    r_root=0.0, r_tip=0.45, thick=0.022, angle_rad=a, mat_idx=0)
        bmesh.ops.translate(bw, vec=(-hx * 0.35, 0.0, 0.0), verts=bw.verts)
        make_obj(name, bw, [m_body], root, loc=(hx * 0.35, hinge_y, 0.0))

    # Solid rocket booster (RGM-84): 0.79 m long behind tail (y = -0.79..0.0), with clamp ring & 4 fins
    bb = bmesh.new()
    buv = bb.loops.layers.uv.new("UVMap")
    add_lathe_y(bb, buv, [
        (-0.82, R * 0.64),  # nozzle exit
        (-0.74, R * 0.56),  # throat
        (-0.68, R * 0.94),
        (-0.04, R * 1.00),
        (0.00, R * 1.05),   # clamp ring
    ], seg=24, mat_idx=0, cap_ends=True)
    for deg in (45, 135, 225, 315):
        add_fin(bb, buv, y_root0=-0.68, y_root1=-0.32, y_tip0=-0.70, y_tip1=-0.46,
                r_root=R * 0.92, r_tip=R + 0.24, thick=0.018, angle_rad=math.radians(deg), mat_idx=0)
    make_obj("NSM_Booster", bb, [m_boost], root, loc=(0, 0, 0))

    # Far LOD (~120 tris): simple low-seg cylinder + 4 wings
    bf = bmesh.new()
    fuv = bf.loops.layers.uv.new("UVMap")
    add_lathe_y(bf, fuv, [(0.0, R), (3.25, R), (3.84, 0.0)], seg=8, mat_idx=0, cap_ends=True)
    for deg in (45, 135, 225, 315):
        add_fin(bf, fuv, 1.54, 2.30, 1.66, 2.06, R * 0.85, 0.48, 0.025, math.radians(deg), mat_idx=0)
    make_obj("Harpoon_Far", bf, [m_body], root)

    bbf = bmesh.new()
    bfuv = bbf.loops.layers.uv.new("UVMap")
    add_lathe_y(bbf, bfuv, [(-0.80, R * 0.85), (0.0, R)], seg=8, mat_idx=0, cap_ends=True)
    make_obj("Harpoon_BoosterFar", bbf, [m_boost], root)

    # Empties required by Missile.cs
    make_empty("Exhaust_Booster", root, loc=(0.0, -0.84, 0.0))
    make_empty("Exhaust_Sustainer", root, loc=(0.0, -0.04, 0.0))
    make_empty("Nose_Tip", root, loc=(0.0, 3.84, 0.0))

    return root


# ================================================================ 2. Mk 141 Quad Canister Launcher
def build_mk141_launcher():
    m_grey = pbr_mat("Mk141_Grey", os.path.join(TEX, "mk141_albedo.png"), os.path.join(TEX, "mk141_orm.png"))
    m_cap = pbr_mat("Mk141_Cap", os.path.join(TEX, "mk141_cap_albedo.png"), None, rough=0.68, metal=0.05)
    m_dark = pbr_mat("Mk141_Dark", None, rough=0.85, metal=0.2, base_color=(0.04, 0.045, 0.05))
    m_steel = pbr_mat("Mk141_Steel", None, rough=0.45, metal=0.65, base_color=(0.35, 0.37, 0.39))

    root = bpy.data.objects.new("Mk141", None)
    bpy.context.scene.collection.objects.link(root)

    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    elev = math.radians(35.0)
    # Direction of tubes: +Y forward, +Z up at 35 deg elevation
    fwd = Vector((0.0, math.cos(elev), math.sin(elev)))
    up_t = Vector((0.0, -math.sin(elev), math.cos(elev)))
    right = Vector((1.0, 0.0, 0.0))
    rot_tube = Matrix((right, fwd, up_t)).transposed()

    # Centre of the 2x2 canister bank above deck pad (origin = deck centre)
    bank_center = Vector((0.0, 0.0, 1.85))
    tube_len = 4.65
    tube_r = 0.295
    sx = 0.72   # horizontal spacing between left/right tubes
    sz = 0.72   # perpendicular spacing between lower/upper tubes

    # 4 cylindrical canisters (2x2) + stiffening rings + dark interiors + rear caps
    offsets = [
        (-sx * 0.5, +sz * 0.5),  # Cell 1: upper-left
        (+sx * 0.5, +sz * 0.5),  # Cell 2: upper-right
        (-sx * 0.5, -sz * 0.5),  # Cell 3: lower-left
        (+sx * 0.5, -sz * 0.5),  # Cell 4: lower-right
    ]

    for idx, (ox, oz) in enumerate(offsets, start=1):
        c_mid = bank_center + right * ox + up_t * oz
        p_rear = c_mid - fwd * (tube_len * 0.5)
        p_mouth = c_mid + fwd * (tube_len * 0.5)

        # Main cylindrical canister shell
        add_cyl_between(bm, uvl, p_rear, p_mouth, tube_r, tube_r, seg=24, mat_idx=0, cap=False)
        # Flared muzzle & rear collar rings
        add_cyl_between(bm, uvl, p_mouth - fwd * 0.14, p_mouth + fwd * 0.02, tube_r * 1.07, tube_r * 1.07, seg=24, mat_idx=0, cap=False)
        add_cyl_between(bm, uvl, p_rear - fwd * 0.02, p_rear + fwd * 0.14, tube_r * 1.07, tube_r * 1.07, seg=24, mat_idx=0, cap=False)
        # Dark recessed interior bore cap (visible once frangible cover bursts on launch!)
        add_cyl_between(bm, uvl, p_mouth - fwd * 0.18, p_mouth - fwd * 0.04, tube_r * 0.94, tube_r * 0.94, seg=18, mat_idx=2, cap=True)
        # Rear tan fiberglass blast cap
        add_cyl_between(bm, uvl, p_rear - fwd * 0.03, p_rear + fwd * 0.01, tube_r * 0.96, tube_r * 0.96, seg=20, mat_idx=1, cap=True)
        # Circumferential stiffening rings along the tube (matching photo!)
        for frac in (-0.30, -0.05, 0.22, 0.38):
            rp = c_mid + fwd * (tube_len * frac)
            add_cyl_between(bm, uvl, rp - fwd * 0.04, rp + fwd * 0.04, tube_r * 1.06, tube_r * 1.06, seg=24, mat_idx=0, cap=True)

        # Front frangible cover (separate object Cover_1..4 so NsmLauncher hides/bursts it on launch)
        bc = bmesh.new()
        cuv = bc.loops.layers.uv.new("UVMap")
        add_cyl_between(bc, cuv, Vector((0, -0.02, 0)), Vector((0, 0.025, 0)), tube_r * 0.98, tube_r * 0.98, seg=22, mat_idx=0, cap=True)
        cov = make_obj(f"Cover_{idx}", bc, [m_cap], root, loc=tuple(p_mouth))
        cov.rotation_euler = rot_tube.to_euler()

        # Mouth & Round empties (NsmLauncher computes firing axis = Mouth - Round)
        m_emp = make_empty(f"Cell_{idx}", root, loc=tuple(p_mouth))
        m_emp.rotation_euler = rot_tube.to_euler()
        make_empty(f"Round_{idx}", root, loc=tuple(p_rear + fwd * 0.25))

    # Two heavy square steel mounting cradles/flanges (front & rear, matching photo's bolted frames!)
    for cradle_s in (-1.25, 1.05):
        cp = bank_center + fwd * cradle_s
        # Outer square frame plates
        fw = sx + tube_r * 2.35
        fh = sz + tube_r * 2.35
        add_box(bm, uvl, cp + up_t * (fh * 0.5), (fw, 0.10, 0.14), rot_tube, mat_idx=0)
        add_box(bm, uvl, cp - up_t * (fh * 0.5), (fw, 0.10, 0.14), rot_tube, mat_idx=0)
        add_box(bm, uvl, cp + right * (fw * 0.5), (0.14, 0.10, fh), rot_tube, mat_idx=0)
        add_box(bm, uvl, cp - right * (fw * 0.5), (0.14, 0.10, fh), rot_tube, mat_idx=0)
        # Central cross-brace between the 4 tubes
        add_box(bm, uvl, cp, (fw * 0.92, 0.08, 0.10), rot_tube, mat_idx=0)
        add_box(bm, uvl, cp, (0.10, 0.08, fh * 0.92), rot_tube, mat_idx=0)
        # Corner stiffening ribs hugging the outer canisters
        for sx_s in (-1, 1):
            for sz_s in (-1, 1):
                gp = cp + right * (sx_s * (fw * 0.42)) + up_t * (sz_s * (fh * 0.40)) - fwd * 0.20
                add_box(bm, uvl, gp, (0.05, 0.36, 0.08), rot_tube, mat_idx=0)

    # Heavy A-frame deck pedestal & support struts (anchored at z = 0 deck plane)
    deck_w = 1.55
    deck_y0, deck_y1 = -1.35, 1.15
    # Base skid rails on deck
    add_box(bm, uvl, (-deck_w * 0.5, -0.10, 0.10), (0.18, 2.75, 0.20), mat_idx=0)
    add_box(bm, uvl, (+deck_w * 0.5, -0.10, 0.10), (0.18, 2.75, 0.20), mat_idx=0)
    add_box(bm, uvl, (0.0, deck_y0, 0.10), (deck_w, 0.18, 0.20), mat_idx=0)
    add_box(bm, uvl, (0.0, deck_y1, 0.10), (deck_w, 0.18, 0.20), mat_idx=0)

    # Central armoured junction box pedestal (tucked cleanly beneath the lower canisters)
    add_box(bm, uvl, (0.0, -0.10, 0.64), (0.88, 0.96, 1.08), mat_idx=0)
    add_box(bm, uvl, (0.0, -0.59, 0.72), (0.38, 0.05, 0.30), mat_idx=3)  # data/junction plate

    # 4 heavy angled steel A-frame legs connecting deck base to front & rear cradles
    c_rear = bank_center + fwd * (-1.25) - up_t * (sz * 0.5 + tube_r * 1.15)
    c_front = bank_center + fwd * (1.05) - up_t * (sz * 0.5 + tube_r * 1.15)
    for sx_s in (-1, 1):
        add_cyl_between(bm, uvl, (sx_s * deck_w * 0.5, deck_y0, 0.15), c_rear + right * (sx_s * 0.65), 0.075, 0.075, seg=10, mat_idx=0)
        add_cyl_between(bm, uvl, (sx_s * deck_w * 0.5, deck_y1, 0.15), c_front + right * (sx_s * 0.65), 0.085, 0.085, seg=10, mat_idx=0)
        # Diagonal brace strut
        add_cyl_between(bm, uvl, (sx_s * deck_w * 0.5, deck_y0 + 0.35, 0.18), c_front + right * (sx_s * 0.65), 0.06, 0.06, seg=8, mat_idx=0)

    make_obj("Mk141_Frame", bm, [m_grey, m_cap, m_dark, m_steel], root)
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

    m = build_harpoon_missile()
    export_gltf(m, os.path.join(OUT, "harpoon.gltf"))

    bpy.ops.wm.read_factory_settings(use_empty=True)
    l = build_mk141_launcher()
    export_gltf(l, os.path.join(OUT, "mk141_launcher.gltf"))
