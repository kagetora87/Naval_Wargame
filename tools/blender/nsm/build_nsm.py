"""Naval Strike Missile model + blast debris pieces (headless Blender / bpy).

Spec: docs/specs/nsm_design_spec.md section 1. Built along Blender +Y (nose forward), Z up, so the glTF export
gives Godot -Z forward. Nodes the game drives (weapons/Missile.cs):
  NSM            root
  NSM_Body       faceted chined body, nose with seeker window, ventral intake, tail fins, sustainer nozzle
  NSM_Wing_L/R   hinged wings (origin on the hinge); modelled deployed, the game folds them about local Z
  NSM_Booster    round booster with clamp ring, cruciform fins and nozzle (origin on the separation plane)
  NSM_Far        ~150-tri far LOD (body + wings deployed, no booster)
  NSM_BoosterFar ~40-tri far LOD of the booster
  Exhaust_Booster / Exhaust_Sustainer / Nose_Tip  empties
Debris (assets/effects/debris/debris.gltf): Debris_1..6 torn, bent hull plates and a buckled stiffener, origin at
the centre of mass, painted grey on the outside, scorched primer and bare steel on the inside and torn edges.

Usage: python3 tools/blender/nsm/build_nsm.py   (needs the bpy module; writes textures with numpy first)
"""
import math
import os
import sys

import bpy  # noqa: E402 (bpy must load before bmesh)
import bmesh
import numpy as np
from mathutils import Vector, Matrix
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_M = os.path.join(ROOT, "assets/weapons/nsm")
OUT_D = os.path.join(ROOT, "assets/effects/debris")
for d in (OUT_M, OUT_M + "/textures", OUT_D, OUT_D + "/textures"):
    os.makedirs(d, exist_ok=True)
rng = np.random.default_rng(184)

# ================================================================ textures (numpy)
def fbm(h, w, seed, octaves=5, base=4):
    from scipy.ndimage import zoom
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp, tot, c = 1.0, 0.0, base
    for _ in range(octaves):
        g = r.random((c + 2, int(c * w / h) + 2)).astype(np.float32)
        up = zoom(g, (h / c, w / (c * w / h)), order=3)[:h, :w]
        up = np.pad(up, ((0, h - up.shape[0]), (0, w - up.shape[1])), mode="edge")
        acc += amp * up
        tot += amp
        amp *= 0.5
        c *= 2
    acc /= tot
    return (acc - acc.min()) / (np.ptp(acc) + 1e-6)


def save(arr, path, mode="RGB"):
    Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(path, optimize=True)


def normal_from_height(hgt, strength):
    gy, gx = np.gradient(hgt)
    n = np.dstack([-gx * strength, gy * strength, np.ones_like(hgt)])
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def stencil(draw, x, y, w, h, rows, color):
    """Small block of fake stencil text: rows of short glyph bars (no real words or numbers)."""
    lh = h / rows
    for r in range(rows):
        cx = x
        while cx < x + w * (0.55 + 0.45 * rng.random()):
            gw = lh * (0.45 + 0.25 * rng.random())
            draw.rectangle([cx, y + r * lh + lh * 0.15, cx + gw, y + r * lh + lh * 0.8], fill=color)
            cx += gw + lh * (0.2 if rng.random() > 0.2 else 0.6)


def body_textures():
    """Body/wing paint atlas 2048 x 1024. U = along the missile (0 tail .. 1 nose) for the body (v 0-0.75),
    wings in the bottom quarter. Matt light grey, panel lines, fastener rows, ordnance bands, stencils."""
    W, H = 2048, 1024
    n1, n2 = fbm(H, W, 1, 6, 4), fbm(H, W, 2, 4, 32)
    base = np.array([150, 155, 158], np.float32) / 255
    alb = base * (0.94 + 0.08 * n1[..., None] + 0.03 * n2[..., None])
    hgt = np.zeros((H, W), np.float32)
    rough = 0.62 + 0.08 * n1 + 0.05 * n2
    img = Image.fromarray((np.clip(alb, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    hd = Image.fromarray(np.zeros((H, W), np.uint8))
    dh = ImageDraw.Draw(hd)
    body_h = int(H * 0.75)
    # panel joints around the body (constant u) and hatch outlines
    for u in (0.07, 0.19, 0.33, 0.47, 0.62, 0.78, 0.86):
        x = int(u * W)
        dh.line([x, 0, x, body_h], fill=200, width=3)
    for (u0, u1, v0, v1) in ((0.22, 0.29, 0.06, 0.16), (0.50, 0.58, 0.56, 0.66), (0.66, 0.72, 0.08, 0.18), (0.36, 0.42, 0.30, 0.40)):
        dh.rectangle([u0 * W, v0 * H, u1 * W, v1 * H], outline=200, width=3)
    # fastener rows along both chines (v of the chine lines in the body unwrap) and along joints
    for v in (0.125, 0.625):
        for x in range(40, int(0.9 * W), 22):
            dh.ellipse([x - 3, v * H - 3, x + 3, v * H + 3], fill=150)
    hgt = np.asarray(hd, np.float32) / 255
    from scipy.ndimage import gaussian_filter
    hgt = -gaussian_filter(hgt, 1.2)
    # ordnance bands: yellow (warhead section) and brown (sustainer motor/fuel section), thin, both sides
    for (u, col) in ((0.60, (196, 160, 40)), (0.615, (196, 160, 40)), (0.30, (110, 76, 46))):
        d.rectangle([u * W, 0, u * W + 14, body_h], fill=col)
    # stencils both sides of the body, hoist triangles, red outline box
    for v0 in (0.18, 0.68):
        stencil(d, 0.38 * W, v0 * H, 150, 34, 3, (30, 30, 30))
        stencil(d, 0.66 * W, v0 * H + 8, 110, 22, 2, (30, 30, 30))
        stencil(d, 0.12 * W, v0 * H, 90, 22, 2, (30, 30, 30))
        d.rectangle([0.53 * W, v0 * H, 0.53 * W + 60, v0 * H + 26], outline=(170, 40, 34), width=3)
        d.polygon([(0.45 * W, v0 * H + 40), (0.45 * W + 18, v0 * H + 40), (0.45 * W + 9, v0 * H + 26)], fill=(40, 40, 40))
    # darker RAM-grey leading-edge/nose band
    alb = np.asarray(img, np.float32) / 255
    nose = np.clip((np.arange(W) / W - 0.86) / 0.04, 0, 1)[None, :, None]
    alb = alb * (1 - nose * 0.12)
    # handling scuffs and a matt soot gradient at the tail (behind the booster ring)
    tail = np.clip(1 - (np.arange(W) / W) / 0.05, 0, 1)[None, :, None]
    alb = alb * (1 - tail * 0.45 * (0.6 + 0.4 * n2[..., None]))
    rough = rough + tail[..., 0] * 0.2
    save(alb, OUT_M + "/textures/nsm_paint_albedo.png")
    save(normal_from_height(hgt, 2.5), OUT_M + "/textures/nsm_paint_normal.png")
    save(np.dstack([np.ones_like(rough), np.clip(rough, 0, 1), np.zeros_like(rough)]), OUT_M + "/textures/nsm_paint_orm.png")


def booster_textures():
    """Booster casing 1024 x 512, U along the booster, V around: off-white painted case with a brown motor band,
    stencils, darker heat-stained aft end."""
    W, H = 1024, 512
    n1, n2 = fbm(H, W, 3, 5, 4), fbm(H, W, 4, 4, 24)
    alb = np.array([208, 206, 198], np.float32) / 255 * (0.92 + 0.08 * n1[..., None] + 0.04 * n2[..., None])
    img = Image.fromarray((np.clip(alb, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    d.rectangle([0.55 * W, 0, 0.55 * W + 20, H], fill=(110, 76, 46))
    for v0 in (0.1, 0.6):
        stencil(d, 0.25 * W, v0 * H, 160, 40, 3, (35, 35, 35))
    alb = np.asarray(img, np.float32) / 255
    aft = np.clip(1 - (np.arange(W) / W) / 0.15, 0, 1)[None, :, None]
    alb *= 1 - aft * 0.5 * (0.5 + 0.5 * n1[..., None])
    rough = 0.45 + 0.1 * n2 + aft[..., 0] * 0.3
    save(alb, OUT_M + "/textures/nsm_booster_albedo.png")
    save(np.dstack([np.ones_like(rough), np.clip(rough, 0, 1), np.zeros_like(rough)]), OUT_M + "/textures/nsm_booster_orm.png")


def debris_textures():
    """Debris 1024: left half painted haze grey hull plate (chipped, sooted), right half scorched primer and
    bare heat-tinted steel for the inner faces and torn edges."""
    W = H = 1024
    n1, n2, n3 = fbm(H, W, 5, 6, 4), fbm(H, W, 6, 4, 32), fbm(H, W, 7, 5, 8)
    paint = np.array([128, 126, 120], np.float32) / 255 * (0.9 + 0.12 * n1[..., None])
    soot = np.clip((n3 - 0.35) * 2.2, 0, 1)[..., None]
    paint = paint * (1 - soot * 0.8)
    chips = (n2 > 0.72)[..., None]
    steel = np.array([0.30, 0.28, 0.26]) * (0.8 + 0.3 * n2[..., None])
    paint = np.where(chips, steel, paint)
    inner = np.array([0.20, 0.13, 0.09]) * (0.6 + 0.6 * n1[..., None])          # burnt red-brown primer
    heat = np.clip((n3 - 0.5) * 3, 0, 1)[..., None]
    inner = inner * (1 - heat) + np.array([0.18, 0.16, 0.2]) * heat              # blued heat tint
    inner = inner * (1 - 0.6 * np.clip((n1 - 0.4) * 2, 0, 1)[..., None])
    alb = np.where((np.arange(W) < W // 2)[None, :, None], paint, inner)
    rough = np.where(np.arange(W)[None, :] < W // 2, 0.7 + 0.15 * soot[..., 0], 0.85)
    metal = np.where(np.arange(W)[None, :] < W // 2, chips[..., 0] * 0.6, 0.3 * heat[..., 0])
    save(alb, OUT_D + "/textures/debris_albedo.png")
    save(np.dstack([np.ones_like(rough), rough, metal]), OUT_D + "/textures/debris_orm.png")


# ================================================================ geometry helpers
def new_obj(name, bm, mats, parent=None, loc=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = loc
    if parent is not None:
        ob.parent = parent
    return ob


def empty(name, loc, parent):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.location = loc
    e.parent = parent
    return e


def loft(bm, rings, mi, uv_layer, u_vals, closed=True, cap0=True, cap1=True, cap_mi=None, smooth=False):
    """Rings of equal vertex count -> quads. UV: u from u_vals per ring, v = perimeter fraction."""
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    # perimeter fractions of ring 0
    per = [0.0]
    for i in range(1, n + 1):
        per.append(per[-1] + (Vector(rings[0][i % n]) - Vector(rings[0][i - 1])).length)
    per = [p / per[-1] for p in per]
    faces = []
    for k in range(len(rings) - 1):
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            f = bm.faces.new([vr[k][i], vr[k][j], vr[k + 1][j], vr[k + 1][i]])
            f.material_index = mi
            f.smooth = smooth
            for lp, (uu, vv) in zip(f.loops, ((u_vals[k], per[i]), (u_vals[k], per[i + 1]), (u_vals[k + 1], per[i + 1]), (u_vals[k + 1], per[i]))):
                lp[uv_layer].uv = (uu, 0.25 + vv * 0.75)   # body: top 3/4 of the atlas
            faces.append(f)
    caps = []
    if cap0:
        f = bm.faces.new(list(reversed(vr[0])))
        f.material_index = cap_mi if cap_mi is not None else mi
        caps.append(f)
    if cap1:
        f = bm.faces.new(vr[-1])
        f.material_index = cap_mi if cap_mi is not None else mi
        caps.append(f)
    for f in caps:
        for lp in f.loops:
            co = lp.vert.co
            lp[uv_layer].uv = (0.5 + co.x, 0.1 + co.z * 0.3)
    return vr, faces


def section(y, s=1.0, top=1.0, dz=0.0):
    """Body cross-section at station y: flat belly, sloped sides meeting at the chine, flat top (8 points).
    s scales width, top scales the top height (nose slopes the top down)."""
    pts = [(-0.15, 0.0), (0.15, 0.0), (0.21, 0.13), (0.15, 0.27), (0.09, 0.36), (-0.09, 0.36), (-0.15, 0.27), (-0.21, 0.13)]
    out = []
    for (x, z) in pts:
        zz = z * (top if z > 0.14 else 1.0) if z > 0.14 else z
        out.append((x * s, y, (zz - 0.18) * s + dz))
    return out


def circle(y, r, n=16, ofs=0.0):
    return [(r * math.cos(ofs + 2 * math.pi * i / n), y, r * math.sin(ofs + 2 * math.pi * i / n)) for i in range(n)]


def resample(ring, n):
    """Resample a closed polygon to n points spaced evenly by perimeter (for faceted->round adapters)."""
    pts = [Vector(p) for p in ring]
    seg = [(pts[(i + 1) % len(pts)] - pts[i]).length for i in range(len(pts))]
    tot = sum(seg)
    out = []
    for k in range(n):
        d = tot * k / n
        i = 0
        while d > seg[i]:
            d -= seg[i]
            i += 1
        out.append(tuple(pts[i].lerp(pts[(i + 1) % len(pts)], d / seg[i])))
    return out


def plate(bm, mi, uvl, outline, z0, thick, uv_ofs=(0.0, 0.0), uv_scale=0.5):
    """Flat plate from an outline polygon (x, y), extruded thick in +z."""
    bot = [bm.verts.new((x, y, z0)) for x, y in outline]
    top = [bm.verts.new((x, y, z0 + thick)) for x, y in outline]
    ft = bm.faces.new(top)
    fb = bm.faces.new(list(reversed(bot)))
    for f in (ft, fb):
        f.material_index = mi
        for lp in f.loops:
            lp[uvl].uv = (uv_ofs[0] + lp.vert.co.y * uv_scale, uv_ofs[1] + 0.8 + lp.vert.co.x * uv_scale)
    n = len(outline)
    for i in range(n):
        j = (i + 1) % n
        f = bm.faces.new([bot[i], bot[j], top[j], top[i]])
        f.material_index = mi
        for lp, uv in zip(f.loops, ((0.5, 0.78), (0.52, 0.78), (0.52, 0.79), (0.5, 0.79))):
            lp[uvl].uv = uv


# ================================================================ materials
def pbr(name, albedo=None, orm=None, normal=None, color=(0.6, 0.6, 0.6), rough=0.6, metal=0.0, emission=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if albedo:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(albedo)
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if orm:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(orm)
        t.image.colorspace_settings.name = "Non-Color"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], b.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], b.inputs["Metallic"])
    if normal:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(normal)
        t.image.colorspace_settings.name = "Non-Color"
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nt.links.new(t.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    return m


# ================================================================ missile
def build_missile():
    T = OUT_M + "/textures/"
    PAINT = pbr("NSM_Paint", T + "nsm_paint_albedo.png", T + "nsm_paint_orm.png", T + "nsm_paint_normal.png")
    GLASS = pbr("NSM_Seeker", color=(0.025, 0.02, 0.035), rough=0.08, metal=0.3)
    DARK = pbr("NSM_DarkMetal", color=(0.05, 0.05, 0.05), rough=0.35, metal=0.9)
    INTAKE = pbr("NSM_Intake", color=(0.02, 0.02, 0.02), rough=0.9)
    BOOST = pbr("NSM_Booster", T + "nsm_booster_albedo.png", T + "nsm_booster_orm.png")

    root = bpy.data.objects.new("NSM", None)
    bpy.context.scene.collection.objects.link(root)

    # ---- body: tail at y=0, nose tip at y=3.06 (body 2.5 m + nose 0.56 m); booster behind, to y=-0.9
    L = 3.06
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    stations = [  # (y, scale, top, dz)
        (0.00, 0.86, 1.0, 0.0), (0.10, 0.93, 1.0, 0.0), (0.24, 1.0, 1.0, 0.0), (2.30, 1.0, 1.0, 0.0),
        (2.50, 0.95, 0.93, -0.004), (2.68, 0.84, 0.80, -0.012), (2.84, 0.68, 0.66, -0.022),
        (2.96, 0.52, 0.55, -0.030), (3.06, 0.36, 0.46, -0.036),
    ]
    rings = [section(y, s, t, dz) for (y, s, t, dz) in stations]
    loft(bm, rings, 0, uvl, [y / L for (y, *_r) in stations], cap0=True, cap1=True, cap_mi=0)
    # seeker window: the nose end cap gets the glass material (last face created)
    bm.faces.ensure_lookup_table()
    bm.faces[-1].material_index = 1
    # sustainer nozzle recessed in the tail cap
    nz0, _ = loft(bm, [circle(0.02, 0.075, 12), circle(-0.04, 0.07, 12), circle(-0.04, 0.05, 12), circle(0.0, 0.045, 12)],
                  2, uvl, [0.5, 0.5, 0.5, 0.5], cap0=False, cap1=True)
    # ventral intake: faceted chin scoop under the belly, 60 % back from the nose
    y0, y1 = 1.02, 1.40
    bz = -0.18
    lip = [(-0.11, y1, bz - 0.10), (0.11, y1, bz - 0.10), (0.11, y1, bz + 0.002), (-0.11, y1, bz + 0.002)]
    ramp = [(-0.07, y0, bz + 0.002), (0.07, y0, bz + 0.002), (0.07, y0, bz + 0.002), (-0.07, y0, bz + 0.002)]
    vr, _ = loft(bm, [ramp, [(-0.10, y0 + 0.12, bz - 0.06), (0.10, y0 + 0.12, bz - 0.06), (0.10, y0 + 0.12, bz + 0.002), (-0.10, y0 + 0.12, bz + 0.002)], lip],
                 0, uvl, [0.33, 0.37, 0.46], cap0=False, cap1=True, cap_mi=3)
    # X tail fins at the rear chines: thin swept trapezoids
    for k, ang in enumerate((45, 135, 225, 315)):
        a = math.radians(ang)
        dirv = Vector((math.cos(a), 0, math.sin(a)))
        base = Vector((0.16 * math.cos(a), 0, 0.15 * math.sin(a)))
        perp = Vector((-math.sin(a), 0, math.cos(a))) * 0.008
        pts = [base + Vector((0, 0.32, 0)), base + Vector((0, 0.04, 0)), base + dirv * 0.30 + Vector((0, 0.0, 0)), base + dirv * 0.30 + Vector((0, 0.16, 0))]
        a_ = [bm.verts.new(p - perp) for p in pts]
        b_ = [bm.verts.new(p + perp) for p in pts]
        for f in ([*a_], list(reversed(b_))):
            ff = bm.faces.new(f)
            ff.material_index = 0
        for i in range(4):
            j = (i + 1) % 4
            ff = bm.faces.new([a_[i], a_[j], b_[j], b_[i]])
            ff.material_index = 0
        for f in bm.faces[-6:] if hasattr(bm.faces, "__getitem__") else []:
            pass
    bm.faces.ensure_lookup_table()
    for f in bm.faces:
        if not f.loops[0][uvl].uv.length:
            for lp in f.loops:
                lp[uvl].uv = (0.02 + lp.vert.co.y / L * 0.2, 0.1 + lp.vert.co.x * 0.3)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    body = new_obj("NSM_Body", bm, [PAINT, GLASS, DARK, INTAKE], root)

    # ---- wings: hinge on the upper side facets, mid body; modelled deployed, 5 deg anhedral
    for side, nm in ((1, "NSM_Wing_R"), (-1, "NSM_Wing_L")):
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        root_c, tip_c, span = 0.50, 0.25, 0.68 - 0.12
        sweep = 0.22
        outline = [(0.0, 0.0), (0.0, root_c), (span, sweep + tip_c), (span, sweep)]  # (out, along) local
        pts = [(side * o, -a, 0.0) for (o, a) in outline]                           # trailing edge toward -Y
        # thin cambered plate: 2 mm-faceted leading/trailing edges via a small bevel in thickness
        top = [bm.verts.new((x, y, 0.012 * (1 - abs(x) / span * 0.5))) for (x, y, _z) in pts]
        bot = [bm.verts.new((x, y, -0.012 * (1 - abs(x) / span * 0.5))) for (x, y, _z) in pts]
        ft = bm.faces.new(top if side > 0 else list(reversed(top)))
        fb = bm.faces.new(list(reversed(bot)) if side > 0 else bot)
        for i in range(4):
            j = (i + 1) % 4
            f = bm.faces.new([bot[i], bot[j], top[j], top[i]] if side > 0 else [top[i], top[j], bot[j], bot[i]])
        for f in bm.faces:
            for lp in f.loops:
                lp[uvl].uv = (0.1 + abs(lp.vert.co.x) * 0.9, 0.02 + 0.2 * (-lp.vert.co.y) / (root_c + sweep))   # wings: plain bottom strip
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        R = Matrix.Rotation(math.radians(-5 * side), 4, "Y")   # anhedral
        bmesh.ops.transform(bm, matrix=R, verts=bm.verts)
        w = new_obj(nm, bm, [PAINT], root, loc=(side * 0.12, 1.92, 0.15))

    # ---- booster: faceted->round adapter (clamp ring) then a round case, fins and nozzle; origin on the sep plane
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    hexr = resample(section(0.0, 0.86), 16)
    adapter = [(x, y, z) for (x, y, z) in hexr]
    R0 = 0.17
    rings = [adapter, circle(-0.03, R0 + 0.004, 16), circle(-0.06, R0 + 0.012, 16), circle(-0.07, R0 + 0.012, 16), circle(-0.08, R0, 16),
             circle(-0.82, R0, 16), circle(-0.86, R0 * 0.92, 16), circle(-0.90, 0.12, 16)]
    loft(bm, rings, 0, uvl, [1.0, 0.97, 0.94, 0.93, 0.9, 0.1, 0.05, 0.0], cap0=True, cap1=False, smooth=True)
    # nozzle: dark steel bell
    loft(bm, [circle(-0.90, 0.12, 16), circle(-0.95, 0.085, 16), circle(-1.02, 0.10, 16), circle(-1.02, 0.09, 16), circle(-0.93, 0.07, 16)],
         1, uvl, [0, 0, 0, 0, 0], cap0=False, cap1=True, smooth=True)
    for ang in (0, 90, 180, 270):
        a = math.radians(ang + 45)
        dv = Vector((math.cos(a), 0, math.sin(a)))
        pv = Vector((-math.sin(a), 0, math.cos(a))) * 0.006
        b0 = dv * R0
        pts = [b0 + Vector((0, -0.62, 0)), b0 + Vector((0, -0.86, 0)), b0 + dv * 0.14 + Vector((0, -0.88, 0)), b0 + dv * 0.14 + Vector((0, -0.74, 0))]
        a_ = [bm.verts.new(p - pv) for p in pts]
        c_ = [bm.verts.new(p + pv) for p in pts]
        bm.faces.new(a_)
        bm.faces.new(list(reversed(c_)))
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new([a_[i], a_[j], c_[j], c_[i]])
    for f in bm.faces:
        if f.loops[0][uvl].uv.length == 0:
            for lp in f.loops:
                lp[uvl].uv = (0.3 + lp.vert.co.y * 0.3, 0.9 + lp.vert.co.x)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    booster = new_obj("NSM_Booster", bm, [BOOST, DARK], root)
    empty("Exhaust_Booster", (0, -1.02, 0), booster)
    empty("Exhaust_Sustainer", (0, -0.04, 0), root)
    empty("Nose_Tip", (0, L, -0.04), root)

    # ---- far LODs: hex body prism + two wing plates; booster as an 8-sided cylinder
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    loft(bm, [section(0.0, 0.9), section(2.4), section(3.06, 0.4, 0.5, -0.036)], 0, uvl, [0.0, 0.8, 1.0])
    for side in (1, -1):
        o = [(side * 0.12, 1.92, 0.15), (side * 0.12, 1.42, 0.15), (side * 0.68, 1.45, 0.10), (side * 0.68, 1.70, 0.10)]
        v = [bm.verts.new(p) for p in o]
        bm.faces.new(v if side > 0 else list(reversed(v)))
        v2 = [bm.verts.new(p) for p in o]
        bm.faces.new(list(reversed(v2)) if side > 0 else v2)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    new_obj("NSM_Far", bm, [PAINT], root)
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    loft(bm, [circle(0.0, 0.16, 8), circle(-0.9, 0.17, 8), circle(-1.0, 0.1, 8)], 0, uvl, [1, 0.1, 0])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    new_obj("NSM_BoosterFar", bm, [BOOST], booster)

    tris = sum(len(o.data.polygons) for o in root.children_recursive if o.type == "MESH")
    print("NSM faces", tris)
    return root


# ================================================================ debris
def jag_outline(rng_, n, rx, ry):
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n + rng_.uniform(-0.25, 0.25) / n * 6
        r = 1.0 + rng_.uniform(-0.35, 0.25) + (0.25 if rng_.random() < 0.2 else 0.0) * rng_.choice([-1, 1])
        pts.append((math.cos(a) * rx * r, math.sin(a) * ry * r))
    return pts


def build_debris():
    T = OUT_D + "/textures/"
    M = pbr("Debris", T + "debris_albedo.png", T + "debris_orm.png")
    root = bpy.data.objects.new("Debris", None)
    bpy.context.scene.collection.objects.link(root)
    r_ = np.random.default_rng(7)
    sizes = [(1.0, 0.6), (0.7, 0.45), (0.5, 0.35), (1.4, 0.5), (0.35, 0.3)]
    for k, (rx, ry) in enumerate(sizes):
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        outline = jag_outline(r_, 14 + k * 2, rx * 0.5, ry * 0.5)
        plate(bm, 0, uvl, outline, -0.006, 0.012, uv_ofs=(r_.random() * 0.3, 0))
        if k in (0, 3):  # welded stiffener on the inside face, torn with the plate
            plate(bm, 0, uvl, [(-rx * 0.45, -0.02), (rx * 0.4, -0.02), (rx * 0.4, 0.02), (-rx * 0.45, 0.02)], -0.08, 0.075)
        # subdivide then bend + crumple: plates torn off by a blast are curled and dented
        bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=3, use_grid_fill=True)
        bend = r_.uniform(0.5, 1.4) / max(rx, 0.4)
        twist = r_.uniform(-0.6, 0.6)
        for v in bm.verts:
            x, y, z = v.co
            v.co.z = z + bend * x * x * 0.5 + twist * x * y + r_.normal(0, 0.008)
        # torn edges: inner material (UV right half) on the thin side faces
        for f in bm.faces:
            nrm = f.normal
            if abs(nrm.z) < 0.5:
                for lp in f.loops:
                    lp[uvl].uv = (0.55 + r_.random() * 0.4, r_.random())
            elif nrm.z < 0:
                for lp in f.loops:
                    lp[uvl].uv = (0.5 + lp[uvl].uv[0] * 0.5, lp[uvl].uv[1])
            else:
                for lp in f.loops:
                    lp[uvl].uv = (lp[uvl].uv[0] * 0.5, lp[uvl].uv[1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        new_obj(f"Debris_{k + 1}", bm, [M], root, loc=(k * 2.0, 0, 0))
    # buckled stiffener section (T-bar) torn off at both ends
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    plate(bm, 0, uvl, [(-0.6, -0.05), (0.62, -0.05), (0.55, 0.05), (-0.58, 0.05)], -0.006, 0.012)
    plate(bm, 0, uvl, [(-0.6, -0.006), (0.6, -0.006), (0.6, 0.006), (-0.6, 0.006)], 0.006, 0.0)
    web = [bm.verts.new(p) for p in ((-0.6, 0, 0.006), (0.6, 0, 0.006), (0.58, 0, 0.12), (-0.55, 0, 0.11))]
    f = bm.faces.new(web)
    for lp in f.loops:
        lp[uvl].uv = (0.7 + lp.vert.co.x * 0.2, 0.5 + lp.vert.co.z)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=4, use_grid_fill=True)
    for v in bm.verts:
        x = v.co.x
        v.co.z += 0.25 * math.sin(x * 2.2) * x
        v.co.y += 0.12 * x * x
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    new_obj("Debris_6", bm, [M], root, loc=(12.0, 0, 0))
    for o in root.children:
        # origin to centre of mass
        bpy.context.view_layer.objects.active = o
    return root


def export(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLTF_SEPARATE", use_selection=True,
                              export_texture_dir="textures", export_apply=True, export_yup=True)
    print("EXPORTED", path)


if __name__ == "__main__":
    body_textures()
    booster_textures()
    debris_textures()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    m = build_missile()
    export(m, OUT_M + "/nsm.gltf")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    d = build_debris()
    export(d, OUT_D + "/debris.gltf")
