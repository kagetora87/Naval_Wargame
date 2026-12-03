"""Light missile model (headless Blender / bpy). Spec: docs/specs/light_missile_design_spec.md section 1.

Built along Blender +Y (nose forward), Z up, so the glTF export gives Godot -Z forward, origin on the tail face.
Nodes the game uses (weapons/LightMissile.cs):
  LightMissile        root
  LM_Body             16-sided body with a blunt-ogive radome, joint rings, rail shoes, recessed nozzle,
                      4 clipped-delta wings and 4 control fins in an X (bevelled plates)
  LM_Mid              ~300-tri middle LOD,  LM_Far  ~40-tri far LOD
  Exhaust / nose_tip  empties

Usage: python3 tools/blender/light_missile/build_light_missile.py   (needs bpy, numpy, scipy, Pillow)
"""
import math
import os

import bpy  # noqa: E402 (bpy must load before bmesh)
import bmesh
import numpy as np
from mathutils import Vector
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, zoom

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/weapons/light_missile")
os.makedirs(OUT + "/textures", exist_ok=True)
rng = np.random.default_rng(114)

L, R = 1.78, 0.089          # length, body radius
DOME0 = 1.58                # radome base station
BODY_V = 0.70               # body unwrap uses v 0.30..1.0 of the atlas; fins/caps live below


# ================================================================ textures
def fbm(h, w, seed, octaves=5, base=4):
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


def save(arr, path):
    Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(path, optimize=True)


def srgb(r, g, b):
    return np.array([r, g, b], np.float32) / 255


def textures():
    """1024 atlas. Body: u = station / L (tail 0 .. nose 1), v = 0.30 + around * 0.70 (image rows 0..717 from the
    top, since v=1 is the top row). Bottom strip (v < 0.26): left = fin plates, middle = bare edge metal,
    right = nozzle steel."""
    W = H = 1024
    n1, n2, n3 = fbm(H, W, 1, 6, 4), fbm(H, W, 2, 4, 48), fbm(H, W, 3, 5, 12)
    black = srgb(28, 29, 31)
    alb = black * (0.9 + 0.22 * n1[..., None] + 0.08 * n2[..., None])
    rough = 0.55 + 0.07 * (n1 - 0.5) + 0.05 * (n2 - 0.5)
    metal = np.zeros((H, W), np.float32)
    # handling scuffs: slightly greyer and glossier streaks along the body
    scuff = np.clip((fbm(H, W, 9, 5, 6)[:, ::1] - 0.62) * 5, 0, 1) * np.clip((n2 - 0.3) * 2, 0, 1)
    alb = alb + scuff[..., None] * 0.035
    rough = rough - scuff * 0.12
    body_rows = int(H * BODY_V)                      # image rows 0..body_rows are the body
    X = np.arange(W)[None, :] / W * L                # station per column (m)
    row_body = (np.arange(H)[:, None] < body_rows)

    def band(z0, z1):
        return ((X >= z0) & (X < z1)) & row_body

    # radome: ivory, a touch glossier, faint moulding mottling
    dome = band(DOME0 + 0.004, L + 1)
    ivory = srgb(222, 218, 205) * (0.95 + 0.07 * n3[..., None])
    alb = np.where(dome[..., None], ivory, alb)
    rough = np.where(dome, 0.40 + 0.06 * (n2 - 0.5), rough)
    # ordnance bands: yellow (warhead, z 1.05) and brown (motor, z 0.60), 20 mm wide, slightly worn edges
    for z, col in ((1.05, srgb(196, 160, 40)), (0.60, srgb(110, 76, 46))):
        m = band(z - 0.01, z + 0.01)
        alb = np.where(m[..., None], col * (0.9 + 0.15 * n2[..., None]), alb)
    img = Image.fromarray((np.clip(alb, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    hd = Image.fromarray(np.zeros((H, W), np.uint8))
    dh = ImageDraw.Draw(hd)

    def px(z):
        return z / L * W

    # stencil blocks (placeholder glyph bars, 8 mm letters) on the motor and guidance sections, two sides
    def stencil(x, y, w, rows, lh, color):
        for r_ in range(rows):
            cx = x
            while cx < x + w * (0.55 + 0.45 * rng.random()):
                gw = lh * (0.5 + 0.3 * rng.random())
                d.rectangle([cx, y + r_ * lh * 1.5, cx + gw, y + r_ * lh * 1.5 + lh], fill=color)
                cx += gw + lh * (0.25 if rng.random() > 0.2 else 0.7)

    lh = max(3, int(0.008 / L * W))
    for v0 in (0.12, 0.62):
        y = v0 * body_rows
        stencil(px(0.40), y, 60, 3, lh, (226, 222, 196))
        stencil(px(1.28), y + 10, 48, 2, lh, (230, 230, 226))
        stencil(px(0.92), y + 40, 40, 2, lh, (226, 222, 196))
    # normal-map height: section seams, radome joint ring, tail ring, screw rows, band paint steps
    for z in (0.28, 0.85, 1.20):
        dh.line([px(z), 0, px(z), body_rows], fill=255, width=2)
    dh.line([px(DOME0), 0, px(DOME0), body_rows], fill=255, width=4)
    for z in (0.30, 0.83, 0.87, 1.18, 1.22, 1.56):
        for k in range(16):
            yy = (k + 0.5) / 16 * body_rows
            dh.ellipse([px(z) - 2, yy - 2, px(z) + 2, yy + 2], fill=170)
    seams = -gaussian_filter(np.asarray(hd, np.float32) / 255, 1.0)
    steps = np.zeros((H, W), np.float32)
    for z in (1.05, 0.60):
        steps += band(z - 0.01, z + 0.01) * 0.25
    steps = gaussian_filter(steps, 0.8)
    hgt = seams + steps + (n2 - 0.5) * 0.03
    alb = np.asarray(img, np.float32) / 255
    alb = alb * (1 + seams[..., None] * 0.5)        # seams read a little darker (dirt in the joint)
    # matt soot gradient over the rear 0.3 m of the body
    soot = np.clip(1 - X / 0.3, 0, 1) * row_body
    alb = alb * (1 - soot[..., None] * 0.35 * (0.5 + 0.5 * n3[..., None]))
    rough = rough + soot * 0.25

    # ---- bottom strip
    rows = np.arange(H)[:, None]
    cols = np.arange(W)[None, :]
    strip = rows >= int(H * 0.74)
    fin = strip & (cols < int(W * 0.6))
    edge = strip & (cols >= int(W * 0.6)) & (cols < int(W * 0.8))
    steel = strip & (cols >= int(W * 0.8))
    alb = np.where(fin[..., None], black * (0.92 + 0.2 * n1[..., None]) + scuff[..., None] * 0.03, alb)
    rough = np.where(fin, 0.55 + 0.08 * (n2 - 0.5) - scuff * 0.1, rough)
    bare = np.array([0.56, 0.57, 0.58], np.float32) * (0.8 + 0.3 * n2[..., None])
    alb = np.where(edge[..., None], bare, alb)
    rough = np.where(edge, 0.35 + 0.15 * n3, rough)
    metal = np.where(edge, 0.8, metal)
    blue = np.clip((n3 - 0.45) * 3, 0, 1)[..., None]
    st = srgb(60, 58, 56) * (0.8 + 0.3 * n1[..., None]) * (1 - blue) + np.array([0.12, 0.13, 0.2], np.float32) * blue
    alb = np.where(steel[..., None], st, alb)
    rough = np.where(steel, 0.35 + 0.1 * n2, rough)
    metal = np.where(steel, 1.0, metal)
    hgt = np.where(strip, (n2 - 0.5) * 0.03, hgt)

    gy, gx = np.gradient(hgt)
    nrm = np.dstack([-gx * 3.0, gy * 3.0, np.ones_like(hgt)])
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    T = OUT + "/textures/"
    save(alb, T + "lm_albedo.png")
    save(nrm * 0.5 + 0.5, T + "lm_normal.png")
    save(np.dstack([np.ones_like(rough), np.clip(rough, 0.05, 1), metal]), T + "lm_orm.png")


# ================================================================ geometry
def pbr(name, albedo, orm, normal):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(albedo)
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(orm)
    t.image.colorspace_settings.name = "Non-Color"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], b.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], b.inputs["Metallic"])
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(normal)
    t.image.colorspace_settings.name = "Non-Color"
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(t.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    return m


def profile(dome_rings):
    """(station y, radius) from tail to nose tip: tail ring 2 mm proud, plain sections, blunt-ogive radome."""
    p = [(0.0, R + 0.002), (0.275, R + 0.002), (0.28, R), (0.85, R), (1.20, R), (DOME0 - 0.006, R), (DOME0 - 0.003, R + 0.0015), (DOME0, R)]
    n = dome_rings
    for k in range(1, n + 1):
        a = k / n * math.pi * 0.5
        # blunt ogive: a little longer than a hemisphere (0.20 m long on a 0.089 radius), superellipse-like
        y = DOME0 + (L - DOME0) * math.sin(a) ** 0.9
        r = R * math.cos(a) ** 0.8
        p.append((y, max(r, 0.0)))
    return p


def revolve(bm, uvl, prof, seg, smooth=True):
    rings = []
    for (y, r) in prof:
        if r < 1e-5:
            rings.append([bm.verts.new((0, y, 0))])
        else:
            rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / seg), y, r * math.sin(2 * math.pi * i / seg))) for i in range(seg)])
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(seg):
            j = (i + 1) % seg
            if len(b) == 1:
                f = bm.faces.new([a[i], a[j], b[0]])
                uvs = ((prof[k][0], i), (prof[k][0], i + 1), (prof[k + 1][0], i + 0.5))
            else:
                f = bm.faces.new([a[i], a[j], b[j], b[i]])
                uvs = ((prof[k][0], i), (prof[k][0], i + 1), (prof[k + 1][0], i + 1), (prof[k + 1][0], i))
            f.smooth = smooth
            for lp, (y, v) in zip(f.loops, uvs):
                lp[uvl].uv = (y / L, (1 - BODY_V) + v / seg * BODY_V)
    return rings


def tail_and_nozzle(bm, uvl, ring0, seg):
    """Flat tail face as an annulus, and the nozzle recessed 30 mm in it (exit 0.09 m diameter, dark ring)."""
    def circ(y, r):
        return [bm.verts.new((r * math.cos(2 * math.pi * i / seg), y, r * math.sin(2 * math.pi * i / seg))) for i in range(seg)]
    rings = [ring0, circ(0.0, 0.056), circ(0.0, 0.045), circ(0.03, 0.03)]
    for k in range(3):
        a, b = rings[k], rings[k + 1]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new([a[j], a[i], b[i], b[j]])
            f.smooth = k == 2
            for lp in f.loops:
                c = lp.vert.co
                lp[uvl].uv = (0.9 + c.x * 0.9, 0.13 + c.z * 0.9 + (0.0 if k < 1 else 0.0))
    f = bm.faces.new(list(reversed(rings[3])))
    for lp in f.loops:
        lp[uvl].uv = (0.9 + lp.vert.co.x * 0.9, 0.13 + lp.vert.co.z * 0.9)


def plate(bm, uvl, outline, ang, thick, bevel, uv0):
    """A fin: outline [(along y, out from the axis)] in its own plane at angle ang about the body axis; a plate
    'thick' wide with its free edges chamfered ('bevel' > 0) so the edge catches the light as bare metal."""
    a = math.radians(ang)
    dv = Vector((math.cos(a), 0, math.sin(a)))
    pv = Vector((-math.sin(a), 0, math.cos(a)))
    cy = sum(p[0] for p in outline) / len(outline)
    co = sum(p[1] for p in outline) / len(outline)

    def P(y, o, side):
        return Vector((0, y, 0)) + dv * o + pv * side

    n = len(outline)
    if bevel > 0:
        inner = []
        for (y, o) in outline:
            # pull the face outline in from the free edges (not at the root, which is buried in the body)
            ky = y + (cy - y) * 0 + (bevel if y < cy else -bevel)
            ko = o - bevel if o > R + 0.01 else o
            inner.append((ky, ko))
        faces = [[bm.verts.new(P(y, o, s * thick / 2)) for (y, o) in inner] for s in (1, -1)]
        mid = [bm.verts.new(P(y, o, 0)) for (y, o) in outline]
        for s, fv in zip((1, -1), faces):
            f = bm.faces.new(fv if s > 0 else list(reversed(fv)))
            for lp, (y, o) in zip(f.loops, inner if s > 0 else list(reversed(inner))):
                lp[uvl].uv = (uv0[0] + (y - outline[1][0]) * 1.2, uv0[1] + (o - R) * 1.2)
            for i in range(n):
                j = (i + 1) % n
                q = [fv[i], fv[j], mid[j], mid[i]]
                f = bm.faces.new(q if s < 0 else list(reversed(q)))
                for lp in f.loops:      # chamfer = bare-metal strip of the atlas
                    lp[uvl].uv = (0.62 + (lp.vert.co.y % 0.15), 0.05 + (lp.vert.co.x % 0.1))
    else:
        for s in (1, -1):
            fv = [bm.verts.new(P(y, o, 0)) for (y, o) in outline]
            f = bm.faces.new(fv if s > 0 else list(reversed(fv)))
            for lp, (y, o) in zip(f.loops, outline if s > 0 else list(reversed(outline))):
                lp[uvl].uv = (uv0[0] + (y - outline[1][0]) * 1.2, uv0[1] + (o - R) * 1.2)


# wing: clipped delta, root chord 0.40 (z 0.30-0.70), tip chord 0.26, 0.076 out; fin: 0.11 chord z 0.04-0.15
RIN = R - 0.012     # roots sink into the body
WING = [(0.70, RIN), (0.30, RIN), (0.30, R + 0.076), (0.56, R + 0.076)]
FIN = [(0.15, RIN), (0.04, RIN), (0.04, R + 0.050), (0.066, R + 0.076), (0.15, R + 0.076)]


def lugs(bm, uvl):
    """Two launch-rail shoes on top of the motor section (30 mm high)."""
    for y in (0.36, 0.74):
        v = []
        for (dy, dz, w) in ((-0.03, 0, 0.014), (0.03, 0, 0.014), (0.022, 0.03, 0.011), (-0.022, 0.03, 0.011)):
            v.append((bm.verts.new((-w, y + dy, R - 0.004 + dz)), bm.verts.new((w, y + dy, R - 0.004 + dz))))
        quads = [[v[0][0], v[1][0], v[2][0], v[3][0]], [v[1][1], v[0][1], v[3][1], v[2][1]], [v[3][0], v[2][0], v[2][1], v[3][1]],
                 [v[0][0], v[3][0], v[3][1], v[0][1]], [v[2][0], v[1][0], v[1][1], v[2][1]]]
        for q in quads:
            f = bm.faces.new(q)
            for lp in f.loops:
                lp[uvl].uv = (0.05 + lp.vert.co.y * 0.3, 0.05 + lp.vert.co.z * 0.5)


def make(name, seg, dome_rings, bevel, with_lugs, mat, root):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    rings = revolve(bm, uvl, profile(dome_rings) if dome_rings > 1 else [(0, R), (DOME0, R), (L - 0.05, R * 0.6), (L, 0)], seg)
    tail_and_nozzle(bm, uvl, rings[0], seg) if dome_rings > 1 else None
    if dome_rings <= 1:
        f = bm.faces.new(list(reversed(rings[0])))
        for lp in f.loops:
            lp[uvl].uv = (0.9, 0.13)
    for k, ang in enumerate((45, 135, 225, 315)):
        plate(bm, uvl, WING, ang, 0.006, bevel, (0.03, 0.03 + 0.0 * k))
        plate(bm, uvl, FIN, ang, 0.006, bevel, (0.03, 0.14))
    if with_lugs:
        lugs(bm, uvl)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    tris = sum(len(f.verts) - 2 for f in bm.faces)
    bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = root
    print(name, "tris", tris)
    return ob


def build():
    T = OUT + "/textures/"
    M = pbr("LM_Paint", T + "lm_albedo.png", T + "lm_orm.png", T + "lm_normal.png")
    root = bpy.data.objects.new("LightMissile", None)
    bpy.context.scene.collection.objects.link(root)
    make("LM_Body", 32, 6, 0.006, True, M, root)
    make("LM_Mid", 12, 3, 0.0, False, M, root)
    make("LM_Far", 6, 1, 0.0, False, M, root)
    for nm, y in (("Exhaust", 0.0), ("nose_tip", L)):
        e = bpy.data.objects.new(nm, None)
        bpy.context.scene.collection.objects.link(e)
        e.location = (0, y, 0)
        e.parent = root
    return root


if __name__ == "__main__":
    textures()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = build()
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=OUT + "/light_missile.gltf", export_format="GLTF_SEPARATE", use_selection=True,
                              export_texture_dir="textures", export_apply=True, export_yup=True)
    print("EXPORTED")
