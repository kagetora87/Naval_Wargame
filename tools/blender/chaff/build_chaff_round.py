"""Chaff cartridge in flight (headless Blender / bpy). Spec: docs/specs/chaff_design_spec.md section 2:
130 mm x 1.2 m dark grey-green case, red-orange nose cap, same look as the loaded rounds in the LCS 2 launchers.

Built along Blender +Y (nose forward), Z up, so the glTF export gives Godot -Z forward, origin on the base.
Nodes: ChaffRound (root), CR_Body (24 sides, base flange with obturator groove, crimp band, domed cap).
Usage: python3 tools/blender/chaff/build_chaff_round.py   (needs bpy, numpy, scipy, Pillow)
"""
import math
import os

import bpy  # noqa: E402 (bpy before bmesh)
import bmesh
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, zoom

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/weapons/chaff")
os.makedirs(OUT + "/textures", exist_ok=True)

L, R = 1.2, 0.065
CAP0 = 1.10                     # nose cap starts here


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


def textures():
    """1024 x 256: u = station / L (base 0 .. nose 1), v = around. Last 32 columns hold the base face."""
    H, W = 256, 1024
    n1, n2 = fbm(H, W, 1, 6, 4), fbm(H, W, 2, 4, 32)
    X = np.arange(W)[None, :] / W * L * np.ones((H, 1))
    case = np.array([62, 68, 58], np.float32) / 255          # dark grey-green
    cap = np.array([196, 78, 34], np.float32) / 255          # red-orange
    alb = np.broadcast_to(case, (H, W, 3)).copy()
    alb *= (0.9 + 0.2 * n1[..., None] + 0.06 * n2[..., None])
    rough = 0.6 + 0.08 * (n1 - 0.5)
    metal = np.zeros((H, W), np.float32)
    hgt = (n2 - 0.5) * 0.004
    capm = X >= CAP0
    alb[capm] = cap * (0.92 + 0.12 * n1[capm, None])
    rough[capm] = 0.5
    base = X < 0.035                                           # bare-steel flange and obturator
    alb[base] = np.array([96, 94, 90], np.float32) / 255 * (0.85 + 0.25 * n2[base, None])
    rough[base] = 0.42
    metal[base] = 1.0
    band = (X > 0.42) & (X < 0.445)                            # crimp band
    alb[band] *= 0.75
    hgt[band] += 0.01
    hgt[(X > 0.014) & (X < 0.02)] -= 0.01                      # obturator groove
    # stencil lettering in faded yellow, along the case on two sides
    img = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(img)
    try:
        font = ImageFont.truetype("DejaVuSans-Bold.ttf", 22)
    except OSError:
        font = ImageFont.load_default()
    for vy in (40, 168):
        d.text((int(0.5 / L * W), vy), "DECOY  CHAFF  MK 214", fill=255, font=font)
        d.text((int(0.5 / L * W), vy + 30), "LOT 07-26", fill=200, font=font)
    st = np.asarray(img, np.float32) / 255 * np.clip(0.6 + 0.6 * n2, 0, 1)
    alb = alb * (1 - st[..., None] * 0.8) + np.array([0.78, 0.7, 0.36]) * st[..., None] * 0.8
    # handling wear: lighter scuffs, a little soot at the base from earlier firings in the tube
    scuff = np.clip((fbm(H, W, 9, 5, 6) - 0.66) * 5, 0, 1) * np.clip((n2 - 0.3) * 2, 0, 1)
    alb += scuff[..., None] * 0.05
    rough -= scuff * 0.1
    soot = np.clip(1 - X / 0.25, 0, 1) * 0.5 * n1
    alb *= (1 - soot[..., None])
    hgt = gaussian_filter(hgt, 1.0)
    gy, gx = np.gradient(hgt * 400)
    nrm = np.dstack([-gx, gy, np.ones_like(hgt)])
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    T = OUT + "/textures/"
    save(alb, T + "chaff_round_albedo.png")
    save(nrm * 0.5 + 0.5, T + "chaff_round_normal.png")
    save(np.dstack([np.ones_like(rough), np.clip(rough, 0.05, 1), metal]), T + "chaff_round_orm.png")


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


def profile():
    """(station, radius) base to nose: flange 3 mm proud, groove, plain case, crimp band, domed cap."""
    p = [(0.0, R + 0.003), (0.012, R + 0.003), (0.014, R + 0.001), (0.02, R + 0.001), (0.022, R + 0.003), (0.035, R + 0.003),
         (0.037, R), (0.42, R), (0.422, R + 0.0015), (0.443, R + 0.0015), (0.445, R), (CAP0, R)]
    n = 8
    for k in range(1, n + 1):
        a = k / n * math.pi * 0.5
        p.append((CAP0 + (L - CAP0) * math.sin(a), R * math.cos(a) ** 0.7 if k < n else 0.0))
    return p


def build():
    T = OUT + "/textures/"
    mat = pbr("CR_Paint", T + "chaff_round_albedo.png", T + "chaff_round_orm.png", T + "chaff_round_normal.png")
    root = bpy.data.objects.new("ChaffRound", None)
    bpy.context.scene.collection.objects.link(root)
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    seg = 24
    prof = profile()
    rings = []
    for (y, r) in prof:
        if r < 1e-5:
            rings.append([bm.verts.new((0, y, 0))])
        else:
            rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / seg), y, r * math.sin(2 * math.pi * i / seg))) for i in range(seg)])
    U = 992 / 1024          # body uses u 0 .. U, the base face the last strip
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
            f.smooth = True
            for lp, (y, v) in zip(f.loops, uvs):
                lp[uvl].uv = (y / L * U, v / seg)
    f = bm.faces.new(list(reversed(rings[0])))           # base face: bare steel strip
    for lp in f.loops:
        lp[uvl].uv = (U + 0.012 + lp.vert.co.x * 0.1, 0.5 + lp.vert.co.z * 2)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("CR_Body")
    bm.to_mesh(me)
    print("CR_Body tris", sum(len(f.verts) - 2 for f in bm.faces))
    bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new("CR_Body", me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = root
    return root


if __name__ == "__main__":
    textures()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = build()
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=OUT + "/chaff_round.gltf", export_format="GLTF_SEPARATE", use_selection=True,
                              export_texture_dir="textures", export_apply=True, export_yup=True)
    print("EXPORTED")
