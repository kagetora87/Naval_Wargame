"""Point-defence interceptor model (headless Blender / bpy). Spec: docs/specs/searam_design_spec.md section 1.

Built 1.2x real size like the mount it fires from: 3.36 m long, 0.152 m diameter. Along Blender +Y (nose
forward), tail at the origin, so the glTF export gives Godot -Z forward. Nodes the game drives
(weapons/Interceptor.cs):
  RAM            root
  RAM_Body       round body in three sections, translucent seeker dome with a dark seeker inside, two forward
                 antenna probes on root fairings, two canards, recessed nozzle
  RAM_Fin_1..4   tail fins (origin on the hinge at the body surface); modelled sprung out, the game folds them
                 round the body about the hinge
  RAM_Far        ~40-tri far LOD (eight-sided stick with a cross of fins)
  Nozzle / Nose_Tip / Body_Mid   empties

Usage: python3 tools/blender/ram/build_ram.py   (needs bpy, numpy, scipy, Pillow)
"""
import math
import os
import sys

import bpy  # noqa: E402 (bpy must load before bmesh)
import bmesh
import numpy as np
from mathutils import Vector
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "../nsm"))
import build_nsm as N  # noqa: E402  shared helpers: fbm, save, normal_from_height, stencil, pbr, new_obj, empty, circle, export

ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/weapons/ram")
os.makedirs(OUT + "/textures", exist_ok=True)

L = 3.36          # overall length
R = 0.076         # body radius
J1, J2 = 1.90, 2.45   # joints: motor | warhead | guidance (from the tail)
V_BODY = 0.2      # atlas: v 0-0.2 fins and canards (bare light metal), v 0.2-1 the body wrap


def textures():
    """1024 x 512 atlas. Body: semi-matt white, warmer guidance section, yellow and brown bands, joint lines,
    stencil blocks, cable conduit and fastener rows in the normal map, scuffs, soot on the rear 0.4 m."""
    from scipy.ndimage import gaussian_filter
    W, H = 1024, 512
    n1, n2 = N.fbm(H, W, 11, 6, 4), N.fbm(H, W, 12, 4, 32)
    u = (np.arange(W) / W)[None, :]
    v = (np.arange(H) / H)[:, None]
    body = v >= V_BODY
    base = np.where((u > J2 / L)[..., None], np.array([228, 226, 218], np.float32), np.array([222, 224, 222], np.float32)) / 255
    alb = base * (0.95 + 0.06 * n1[..., None] + 0.025 * n2[..., None])
    img = Image.fromarray((np.clip(alb, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    hd = Image.fromarray(np.zeros((H, W), np.uint8))
    dh = ImageDraw.Draw(hd)
    y0 = int(V_BODY * H)
    # ordnance bands: yellow on the warhead section, brown on the motor section
    d.rectangle([int(2.14 / L * W), y0, int(2.14 / L * W) + 10, H], fill=(200, 164, 42))
    d.rectangle([int(1.2 / L * W), y0, int(1.2 / L * W) + 10, H], fill=(112, 78, 48))
    # joint lines (thin black in albedo, grooves in the normal map)
    for yj in (J1, J2, L - 0.14, 0.3):
        x = int(yj / L * W)
        d.line([x, y0, x, H], fill=(40, 40, 40), width=2)
        dh.line([x, y0, x, H], fill=255, width=3)
    # stencil blocks, two sides
    for vv in (0.34, 0.74):
        N.stencil(d, 0.36 * W, vv * H, 70, 18, 2, (30, 30, 30))
        N.stencil(d, 0.60 * W, vv * H, 44, 14, 2, (30, 30, 30))
        N.stencil(d, 0.76 * W, vv * H, 50, 14, 2, (30, 30, 30))
    hgt = -gaussian_filter(np.asarray(hd, np.float32) / 255, 1.0)
    # raised cable conduit along the motor section and a fastener row at each joint
    cond = Image.fromarray(np.zeros((H, W), np.uint8))
    dc = ImageDraw.Draw(cond)
    dc.rectangle([int(0.32 / L * W), int(0.57 * H), int(1.86 / L * W), int(0.57 * H) + 12], fill=255)
    for yj in (J1, J2):
        for py in range(y0 + 8, H, 20):
            dc.ellipse([yj / L * W + 7, py - 2, yj / L * W + 11, py + 2], fill=160)
    hgt = hgt + gaussian_filter(np.asarray(cond, np.float32) / 255, 1.2) * 0.8
    alb = np.asarray(img, np.float32) / 255
    # scuffs, and soot from the tube on the rear 0.4 m
    scuff = np.clip((n2 - 0.62) * 4, 0, 1)[..., None]
    alb = alb * (1 - 0.12 * scuff)
    tail = np.clip(1 - u / (0.4 / L), 0, 1)[..., None]
    alb = alb * (1 - tail * 0.55 * (0.55 + 0.45 * n1[..., None]))
    rough = 0.5 + 0.06 * n1 + 0.1 * scuff[..., 0] + tail[..., 0] * 0.3
    metal = np.zeros((H, W), np.float32)
    # fins and canards: bare light metal with a brushed grain along the chord
    grain = N.fbm(H, W, 13, 3, 64)
    fin = np.array([170, 172, 175], np.float32) / 255 * (0.9 + 0.14 * grain[..., None])
    alb = np.where(body[..., None], alb, fin)
    rough = np.where(body, rough, 0.35 + 0.1 * grain)
    metal = np.where(body, metal, 0.7)
    hgt = np.where(body, hgt, 0.0)
    # image row 0 is the top, UV v = 0 the bottom: flip so the fin strip really sits at v < V_BODY
    alb, hgt, rough, metal = (np.flipud(a) for a in (alb, hgt, rough, metal))
    N.save(alb, OUT + "/textures/ram_albedo.png")
    N.save(N.normal_from_height(hgt, 3.0), OUT + "/textures/ram_normal.png")
    N.save(np.dstack([np.ones_like(rough), np.clip(rough, 0, 1), metal]), OUT + "/textures/ram_orm.png")


def revolve(bm, uvl, prof, mi, seg=32, smooth=True, cap0=False, cap1=False, uv=None):
    """Rings from a (y, r) profile. UV: u = y / L, v wraps the body part of the atlas (or a fixed uv)."""
    rings = [[bm.verts.new((r * math.cos(2 * math.pi * i / seg), y, r * math.sin(2 * math.pi * i / seg))) for i in range(seg)] for (y, r) in prof]
    for k in range(len(prof) - 1):
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new([rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]])
            f.material_index = mi
            f.smooth = smooth
            vs = (i / seg, (i + 1) / seg, (i + 1) / seg, i / seg)
            ys = (prof[k][0], prof[k][0], prof[k + 1][0], prof[k + 1][0])
            for lp, vv, yy in zip(f.loops, vs, ys):
                lp[uvl].uv = uv if uv else (min(max(yy / L, 0.0), 1.0), V_BODY + vv * (1 - V_BODY))
    for flag, ring in ((cap0, list(reversed(rings[0]))), (cap1, rings[-1])):
        if flag:
            f = bm.faces.new(ring)
            f.material_index = mi
            for lp in f.loops:
                lp[uvl].uv = uv if uv else (0.01, V_BODY + 0.01)
    return rings


def fin_plate(bm, uvl, pts, normal, thick, mi, uv0=(0.05, 0.02), uv_scale=0.6):
    """Thin plate from a planar outline (list of Vector), with a chamfered edge so it is not a razor."""
    n = normal.normalized() * thick * 0.5
    c = sum(pts, Vector()) / len(pts)
    span = normal.normalized().cross(Vector((0, 1, 0)))
    a = [bm.verts.new(p + n) for p in pts]
    b = [bm.verts.new(p - n) for p in pts]
    faces = [bm.faces.new(a), bm.faces.new(list(reversed(b)))]
    for i in range(len(pts)):
        j = (i + 1) % len(pts)
        faces.append(bm.faces.new([b[i], b[j], a[j], a[i]]))
    for f in faces:
        f.material_index = mi
        for lp in f.loops:
            q = lp.vert.co - c
            lp[uvl].uv = (uv0[0] + 0.2 + q.y * uv_scale, min(max(uv0[1] + 0.09 + q.dot(span) * 0.35, 0.01), V_BODY - 0.02))


def build():
    T = OUT + "/textures/"
    PAINT = N.pbr("RAM_Paint", T + "ram_albedo.png", T + "ram_orm.png", T + "ram_normal.png")
    DOME = N.pbr("RAM_Dome", color=(0.31, 0.26, 0.19), rough=0.1)
    DOME.node_tree.nodes["Principled BSDF"].inputs["Alpha"].default_value = 0.6
    try:
        DOME.surface_render_method = "BLENDED"
    except AttributeError:
        DOME.blend_method = "BLEND"
    DARK = N.pbr("RAM_DarkMetal", color=(0.03, 0.03, 0.033), rough=0.4, metal=0.9)
    SEEK = N.pbr("RAM_Seeker", color=(0.02, 0.02, 0.025), rough=0.25, metal=0.5)

    root = bpy.data.objects.new("RAM", None)
    bpy.context.scene.collection.objects.link(root)

    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    # body tube, tail lip to the dome seat
    revolve(bm, uvl, [(0.0, R * 0.9), (0.03, R), (L - 0.14, R), (L - 0.13, 0.07)], 0, cap1=True)
    # recessed nozzle: dark steel, 0.10 exit, 0.05 deep
    revolve(bm, uvl, [(0.0, R * 0.9), (0.0, 0.05), (0.05, 0.035), (0.05, 0.0)], 2, uv=(0.5, 0.5))
    # seeker inside the dome: a dark gimbal drum with a lens face
    revolve(bm, uvl, [(L - 0.13, 0.045), (L - 0.085, 0.04), (L - 0.07, 0.026)], 3, seg=16, cap1=True, uv=(0.5, 0.5))
    # dome: rounded, slightly ogival, translucent
    dome = [(L - 0.13, 0.07)]
    for k in range(1, 7):
        a = k / 7 * math.pi / 2
        dome.append((L - 0.13 + 0.13 * math.sin(a) ** 0.9, 0.07 * math.cos(a) ** 0.8))
    rings = revolve(bm, uvl, dome, 1, uv=(0.5, 0.5))
    tip = bm.verts.new((0, L, 0))
    for i in range(32):
        f = bm.faces.new([rings[-1][i], rings[-1][(i + 1) % 32], tip])
        f.material_index = 1
        f.smooth = True
    # two forward antenna probes on root fairings, 180 degrees apart, tips 0.03 ahead of the dome
    for sx in (-1, 1):
        x = sx * 0.066
        ring_f = [(L - 0.30, 0.004), (L - 0.26, 0.016), (L - 0.16, 0.016), (L - 0.12, 0.008)]
        fr = [[bm.verts.new((x + sx * 0.004 + r * math.cos(2 * math.pi * i / 8), y, r * math.sin(2 * math.pi * i / 8))) for i in range(8)] for (y, r) in ring_f]
        pr = [[bm.verts.new((x + sx * 0.004 + r * math.cos(2 * math.pi * i / 8), y, r * math.sin(2 * math.pi * i / 8))) for i in range(8)]
              for (y, r) in [(L - 0.12, 0.007), (L + 0.02, 0.007), (L + 0.03, 0.003)]]
        for rr, mi_ in ((fr, 0), (pr, 2)):
            for k in range(len(rr) - 1):
                for i in range(8):
                    j = (i + 1) % 8
                    f = bm.faces.new([rr[k][i], rr[k][j], rr[k + 1][j], rr[k + 1][i]])
                    f.material_index = mi_
                    f.smooth = True
                    for lp in f.loops:
                        lp[uvl].uv = (0.9, 0.5) if mi_ == 0 else (0.5, 0.5)
            for ring, rev in ((rr[0], True), (rr[-1], False)):
                f = bm.faces.new(list(reversed(ring)) if rev else ring)
                f.material_index = mi_
                for lp in f.loops:
                    lp[uvl].uv = (0.9, 0.5) if mi_ == 0 else (0.5, 0.5)
    # two canards just behind the guidance joint, in the plane of the probes
    for sx in (-1, 1):
        y0 = J2 + 0.16
        pts = [Vector((sx * (R - 0.004), y0 - 0.09, 0)), Vector((sx * (R - 0.004), y0, 0)), Vector((sx * (R + 0.10), y0 - 0.035, 0)), Vector((sx * (R + 0.10), y0 - 0.075, 0))]
        fin_plate(bm, uvl, pts, Vector((0, 0, 1)), 0.005, 0, uv0=(0.55, 0.0))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    N.new_obj("RAM_Body", bm, [PAINT, DOME, DARK, SEEK], root)

    # tail fins: X arrangement, each its own object with the origin on its hinge at the body surface
    for k, ang in enumerate((45, 135, 225, 315)):
        a = math.radians(ang)
        out = Vector((math.cos(a), 0, math.sin(a)))
        tang = Vector((-math.sin(a), 0, math.cos(a)))
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        pts = [Vector((0, 0.22, 0)) - out * 0.004, Vector((0, 0.0, 0)) - out * 0.004, out * 0.19 + Vector((0, -0.01, 0)), out * 0.19 + Vector((0, 0.12, 0))]
        fin_plate(bm, uvl, pts, tang, 0.006, 0, uv0=(0.05 + 0.1 * k, 0.0))
        # hinge fairing: a short knuckle along the root
        hr = [[bm.verts.new(Vector((0, y, 0)) + out * (0.006 * math.cos(t)) + tang * (r * math.sin(t))) for t in [2 * math.pi * i / 6 for i in range(6)]]
              for (y, r) in ((0.01, 0.009), (0.21, 0.009))]
        for i in range(6):
            j = (i + 1) % 6
            f = bm.faces.new([hr[0][i], hr[0][j], hr[1][j], hr[1][i]])
            f.smooth = True
            for lp in f.loops:
                lp[uvl].uv = (0.5, 0.05)
        bm.faces.new(list(reversed(hr[0])))
        bm.faces.new(hr[1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        N.new_obj(f"RAM_Fin_{k + 1}", bm, [PAINT], root, loc=tuple(out * R + Vector((0, 0.04, 0))))

    N.empty("Nozzle", (0, 0.0, 0), root)
    N.empty("Nose_Tip", (0, L, 0), root)
    N.empty("Body_Mid", (0, L * 0.5, 0), root)

    # far LOD: eight-sided stick with a cross of fins (flat white from the atlas body)
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    revolve(bm, uvl, [(0.0, R), (L - 0.1, R), (L, 0.02)], 0, seg=8, smooth=True, cap0=True, cap1=True, uv=(0.45, 0.5))
    for ang in (45, 135):
        a = math.radians(ang)
        out = Vector((math.cos(a), 0, math.sin(a)))
        v = [bm.verts.new(p) for p in (out * (R + 0.19) + Vector((0, 0.03, 0)), out * (R + 0.19) + Vector((0, 0.16, 0)), -out * (R + 0.19) + Vector((0, 0.16, 0)), -out * (R + 0.19) + Vector((0, 0.03, 0)))]
        v2 = [bm.verts.new(q.co) for q in v]
        for f in (bm.faces.new(v), bm.faces.new(list(reversed(v2)))):
            for lp in f.loops:
                lp[uvl].uv = (0.2, 0.05)
    N.new_obj("RAM_Far", bm, [PAINT], root)

    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in root.children_recursive if o.type == "MESH" and not o.name.endswith("Far"))
    print("RAM tris (LOD0)", tris)
    return root


if __name__ == "__main__":
    textures()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    N.export(build(), OUT + "/ram.gltf")
