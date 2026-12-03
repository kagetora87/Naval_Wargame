"""Burnt compartments seen through impact holes (headless Blender / bpy).

Spec: docs/specs/impact_hole_design_spec.md section 4.2. Built for a hole of radius R = 1 with the opening on the
Blender XZ plane (y = 0); the room goes into the hull along +Y (Godot -Z after the Y-up export), Z up. The game
scales each copy by the real hole radius and aspect and draws it only through the opening (stencil).
Every variant is an open-front room bigger than any opening (half-width 2.6, half-height 2.1, 1.5 deep), so every
view ray through the hole lands on burnt structure:
  Cavity_Heavy_1/2  buckled back bulkhead, side walls, deckhead with beams, a broken deck slab crossing the opening
                    (sagging, torn end toward the viewer), 3 frames (one snapped and bent), hanging cable loops,
                    a bent pipe, crumpled plate debris and ash on the deck
  Cavity_Light_1/2  shallower look: one frame, torn insulation hanging, a low deck edge, debris
Textures: assets/effects/holes/char_*.png (tools/fx/holegen.py); the game applies its own material.

Usage: python3 tools/blender/holes/build_cavity.py
"""
import math
import os
import random

import bpy  # noqa: E402 (bpy before bmesh)
import bmesh
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/effects/holes")
os.makedirs(OUT, exist_ok=True)

HW, HH, D = 2.6, 2.1, 1.5          # room half-width, half-height, depth
FRONT = -0.12                       # walls start just proud of the hull plane
UVS = 0.45                          # texture tiles per unit (R)


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mat():
    m = bpy.data.materials.get("M_Char") or bpy.data.materials.new("M_Char")
    m.diffuse_color = (0.03, 0.028, 0.025, 1)
    return m


def obj_from_bm(name, bm, parent, solidify=0.0, smooth=True):
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat())
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = parent
    if solidify:
        md = ob.modifiers.new("solid", "SOLIDIFY")
        md.thickness = solidify
        md.offset = 0
    return ob


def box_uv(bm):
    """World-space box projection, so the char texture keeps one scale over every part."""
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            co = l.vert.co
            if ax == 0:
                l[uv].uv = (co.y * UVS, co.z * UVS)
            elif ax == 1:
                l[uv].uv = (co.x * UVS, co.z * UVS)
            else:
                l[uv].uv = (co.x * UVS, co.y * UVS)


def grid(bm, nu, nv, pos):
    """pos(u, v) -> Vector for u, v in [0, 1]; returns the vertex grid."""
    vs = [[bm.verts.new(pos(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new((vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]))
    return vs


def n3(p, s, seed):
    return noise.noise(Vector((p[0] * s + seed, p[1] * s - seed * 0.7, p[2] * s + seed * 1.3)))


# ---------------------------------------------------------------- room shell
def room(parent, seed):
    bm = bmesh.new()

    def dish(p, amp):
        # buckled plating: dished between frames, crumpled locally
        return amp * (0.6 * n3(p, 0.7, seed) + 0.3 * n3(p, 2.1, seed + 3) + 0.1 * n3(p, 6.0, seed + 9))

    # back bulkhead (y = D), normal toward the opening
    grid(bm, 40, 32, lambda u, v: Vector((-HW + 2 * HW * u, D + dish((u * 5, 0, v * 4), 0.16), -HH + 2 * HH * v)))
    # side walls
    for sx in (-1, 1):
        grid(bm, 12, 32, lambda u, v, sx=sx: Vector((sx * (HW + dish((0, u * 3, v * 4), 0.08)), FRONT + (D - FRONT) * u, -HH + 2 * HH * v)))
    # floor and deckhead
    for sz in (-1, 1):
        grid(bm, 40, 12, lambda u, v, sz=sz: Vector((-HW + 2 * HW * u, FRONT + (D - FRONT) * v, sz * (HH + dish((u * 5, v * 3, 1), 0.05)))))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.02)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uv(bm)
    return obj_from_bm("Shell", bm, parent)


def beams_overhead(parent, seed, count=3):
    """Deckhead beams (T-section) running fore-aft under the ceiling, one sagging."""
    rnd = random.Random(seed)
    for k in range(count):
        x = -HW + (k + 0.5) * 2 * HW / count + rnd.uniform(-0.2, 0.2)
        sag = rnd.uniform(0.0, 0.25) if k == 1 else rnd.uniform(0, 0.05)
        bm = bmesh.new()
        grid(bm, 1, 14, lambda u, v: Vector((x, FRONT + (D - FRONT) * v, HH - 0.02 - u * 0.22 - sag * math.sin(math.pi * v))))
        grid(bm, 1, 14, lambda u, v: Vector((x - 0.07 + 0.14 * u, FRONT + (D - FRONT) * v, HH - 0.24 - sag * math.sin(math.pi * v))))
        box_uv(bm)
        obj_from_bm(f"Beam_{k}", bm, parent, solidify=0.025, smooth=False)


def frame(parent, name, x, seed, snapped=False, bend=0.0):
    """Vertical T-section frame on the back bulkhead; a snapped one has its top torn off and bent toward the viewer."""
    rnd = random.Random(seed)
    bm = bmesh.new()
    depth = 0.16
    snap_z = rnd.uniform(-0.3, 0.6)

    def path(v):
        z = -HH + 2 * HH * v
        y = D - 0.02
        if snapped and z > snap_z:
            t = (z - snap_z)
            ang = bend * min(1.0, t / 0.6)
            y = D - 0.02 - math.sin(ang) * t * 0.9
            z = snap_z + math.cos(ang) * t * 0.9
            if v > 0.98:
                z -= 0.0
        return y, z

    nv = 24
    vmax = 1.0 if not snapped else min(1.0, (snap_z + HH) / (2 * HH) + 0.55)
    web = grid(bm, 1, nv, lambda u, v: Vector((x + 0.02 * n3((0, 0, v * 3), 1, seed), path(v * vmax)[0] - u * depth, path(v * vmax)[1])))
    flange = grid(bm, 1, nv, lambda u, v: Vector((x - 0.06 + 0.12 * u, path(v * vmax)[0] - depth, path(v * vmax)[1])))
    if snapped:
        # ragged torn end: rounded, uneven
        for col in (web, flange):
            for i, vv in enumerate((col[0][-1], col[1][-1])):
                vv.co.z -= 0.04 + 0.05 * i
    box_uv(bm)
    return obj_from_bm(name, bm, parent, solidify=0.022, smooth=False)


def deck_slab(parent, seed, z0, reach, sag_deg):
    """Broken deck crossing the opening: from the back bulkhead toward the hull, sagging, torn front edge rounded."""
    rnd = random.Random(seed)
    bm = bmesh.new()
    nu, nv = 36, 14
    phase = rnd.uniform(0, 6)
    sag = math.radians(sag_deg)

    def front_y(u):
        # ragged edge: low and mid lobes only (no spikes), torn end nearest the viewer in the middle
        return reach + 0.25 * math.sin(u * 7.0 + phase) + 0.12 * math.sin(u * 17.0 + phase * 2) + 0.35 * math.exp(-((u - 0.55) / 0.18) ** 2)

    def pos(u, v):
        x = -HW + 2 * HW * u
        yf = D - (D - front_y(u)) * 1.0
        y = D + (yf - D) * v            # v = 0 at the bulkhead, 1 at the torn edge
        drop = math.tan(sag) * (D - y) + 0.35 * (v ** 3) * (0.5 + 0.5 * math.sin(u * 5 + phase))
        crumple = 0.05 * n3((x, y, 0), 2.0, seed) * v
        return Vector((x, y, z0 - drop + crumple))

    vs = grid(bm, nu, nv, pos)
    # torn edge curls down
    for i in range(nu + 1):
        vs[i][-1].co.z -= 0.08 + 0.05 * math.sin(i * 0.9 + phase)
    box_uv(bm)
    ob = obj_from_bm("DeckSlab", bm, parent, solidify=0.11, smooth=True)
    # stiffeners under the slab, running fore-aft, torn short at the edge
    for k in range(5):
        u = (k + 0.5) / 5 + rnd.uniform(-0.03, 0.03)
        bm = bmesh.new()
        ln = rnd.uniform(0.75, 1.0)
        grid(bm, 1, 10, lambda a, b, u=u, ln=ln: pos(u, b * ln) + Vector((0, 0, -0.06 - a * 0.16)))
        box_uv(bm)
        obj_from_bm(f"Stiffener_{k}", bm, parent, solidify=0.02, smooth=False)
    return ob


def cable(parent, name, pts, r):
    cu = bpy.data.curves.new(name, "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = r
    cu.bevel_resolution = 2
    sp = cu.splines.new("BEZIER")
    sp.bezier_points.add(len(pts) - 1)
    for bp, p in zip(sp.bezier_points, pts):
        bp.co = p
        bp.handle_left_type = bp.handle_right_type = "AUTO"
    ob = bpy.data.objects.new(name, cu)
    ob.data.materials.append(mat())
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = parent
    return ob


def cables(parent, seed, n=4):
    rnd = random.Random(seed)
    for k in range(n):
        x0 = rnd.uniform(-1.6, 1.6)
        y0 = rnd.uniform(0.5, D - 0.1)
        drop = rnd.uniform(0.6, 1.5)
        pts = [Vector((x0, y0, HH - 0.25)), Vector((x0 + rnd.uniform(-0.3, 0.3), y0 - 0.3, HH - 0.25 - drop)),
               Vector((x0 + rnd.uniform(-0.6, 0.6), y0 - 0.2, HH - 0.25 - drop * 0.5)), Vector((x0 + rnd.uniform(-0.8, 0.8), y0, HH - 0.25))]
        cable(parent, f"Cable_{k}", pts, rnd.uniform(0.014, 0.03))


def pipe(parent, seed):
    rnd = random.Random(seed)
    z = rnd.uniform(0.6, 1.2)
    pts = [Vector((-HW, D - 0.25, z)), Vector((-0.8, D - 0.25, z)), Vector((-0.1, D - 0.6, z - 0.5)), Vector((0.5, D - 0.9, z - 1.3))]
    cable(parent, "Pipe", pts, 0.055)


def debris(parent, seed, n, zfloor, ymin=0.2):
    """Crumpled plate pieces and ash heaps on a deck."""
    rnd = random.Random(seed)
    for k in range(n):
        cx, cy = rnd.uniform(-HW + 0.3, HW - 0.3), rnd.uniform(ymin, D - 0.2)
        w, l = rnd.uniform(0.2, 0.55), rnd.uniform(0.15, 0.4)
        a = rnd.uniform(0, math.pi)
        tilt = rnd.uniform(-0.5, 0.5)
        bm = bmesh.new()

        def pos(u, v, cx=cx, cy=cy, w=w, l=l, a=a, tilt=tilt, k=k):
            x, y = (u - 0.5) * w, (v - 0.5) * l
            xr, yr = x * math.cos(a) - y * math.sin(a), x * math.sin(a) + y * math.cos(a)
            z = zfloor + 0.03 + tilt * x + 0.08 * n3((x, y, k), 6.0, seed + k)
            return Vector((cx + xr, cy + yr, z))

        grid(bm, 5, 4, pos)
        box_uv(bm)
        obj_from_bm(f"Debris_{k}", bm, parent, solidify=0.018)


def insulation(parent, seed, n=6):
    """Torn insulation sheets hanging from the deckhead (light hits)."""
    rnd = random.Random(seed)
    for k in range(n):
        x0, y0 = rnd.uniform(-1.8, 1.8), rnd.uniform(0.3, D - 0.2)
        w, h = rnd.uniform(0.3, 0.7), rnd.uniform(0.4, 1.1)
        bm = bmesh.new()
        grid(bm, 4, 6, lambda u, v, x0=x0, y0=y0, w=w, h=h, k=k: Vector((x0 + (u - 0.5) * w + 0.15 * n3((u, v, k), 2, seed), y0 + 0.2 * n3((u, v, k + 5), 2.5, seed) + v * 0.15, HH - 0.03 - v * h * (0.8 + 0.4 * math.sin(u * 3 + k)))))
        box_uv(bm)
        obj_from_bm(f"Insulation_{k}", bm, parent, solidify=0.03)


def variant(name, heavy, seed):
    root = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(root)
    room(root, seed)
    beams_overhead(root, seed + 1)
    rnd = random.Random(seed)
    if heavy:
        xs = [-1.5, 0.05 + rnd.uniform(-0.3, 0.3), 1.45]
        snap = rnd.randrange(3)
        for k, x in enumerate(xs):
            frame(root, f"Frame_{k}", x, seed + 10 + k, snapped=(k == snap), bend=math.radians(rnd.uniform(35, 70)))
        z0 = rnd.uniform(-0.55, -0.15)
        deck_slab(root, seed + 20, z0, reach=rnd.uniform(0.05, 0.3), sag_deg=rnd.uniform(5, 10))
        cables(root, seed + 30, 4)
        pipe(root, seed + 40)
        debris(root, seed + 50, 10, -HH)
        debris(root, seed + 60, 6, z0 - 0.15, ymin=0.6)
    else:
        frame(root, "Frame_0", rnd.uniform(-0.6, 0.6), seed + 10, snapped=True, bend=math.radians(rnd.uniform(25, 50)))
        insulation(root, seed + 20, 6)
        debris(root, seed + 50, 7, -HH)
        cables(root, seed + 30, 2)
    return root


def main():
    clear()
    roots = [variant("Cavity_Heavy_1", True, 101), variant("Cavity_Heavy_2", True, 202),
             variant("Cavity_Light_1", False, 303), variant("Cavity_Light_2", False, 404)]
    bpy.ops.object.select_all(action="DESELECT")
    for r in roots:
        r.select_set(True)
        for c in r.children_recursive:
            c.select_set(True)
    path = os.path.join(OUT, "cavity.gltf")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLTF_SEPARATE", use_selection=True, export_apply=True, export_yup=True,
                              export_materials="PLACEHOLDER")
    tris = 0
    for o in bpy.context.scene.objects:
        if o.type in ("MESH", "CURVE"):
            dg = bpy.context.evaluated_depsgraph_get()
            me = o.evaluated_get(dg).to_mesh()
            tris += sum(len(p.vertices) - 2 for p in me.polygons)
    print("EXPORTED", path, "tris", tris)


if __name__ == "__main__":
    main()
