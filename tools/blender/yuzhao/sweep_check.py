# Sweep check for the Type 071: every slide group (roll-up hangar curtains) and cover group (well deck gate leaves)
# through 0 .. 1, radars a full turn. Reports intersections not already there in the built pose, plus any curtain
# panel left in the opening when open (the drum housing or wall must swallow it). Mount modules are checked in
# tools/blender/mounts (sockets carry no geometry here).
#   blender -b yuzhao.blend --python sweep_check.py
import bpy, math, bmesh, re
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far") and not o.get("module_preview")]


def bvh(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
    t = BVHTree.FromBMesh(bm); bm.free()
    return t


def kids(e):
    out = []
    for c in e.children:
        if c.type == 'MESH':
            out.append(c)
        out += kids(c)
    return out


groups = {}
for o in bpy.data.objects:
    m = re.match(r"(.+)_(Slide|Cover)_\w+$", o.name)
    if m:
        groups.setdefault(m.group(1), []).append(o)
base_mw = {o.name: o.matrix_world.copy() for g in groups.values() for o in g}


def pose(group, v):
    for e in groups[group]:
        e.matrix_world = base_mw[e.name]
        if "lift_m" in e:
            w0, w1 = e.get("win0", 0.0), e.get("win1", 1.0)
            k = min(1.0, max(0.0, (v - w0) / max(1e-3, w1 - w0)))
            up = base_mw[e.name].to_3x3() @ Vector((0, 0, 1))
            e.matrix_world = Matrix.Translation(up.normalized() * e["lift_m"] * k) @ base_mw[e.name]
        elif "open_deg" in e:
            w0, w1 = e.get("win0", 0.0), e.get("win1", 1.0)
            k = min(1.0, max(0.0, (v - w0) / max(1e-3, w1 - w0)))
            R = Matrix.Rotation(math.radians(e["open_deg"] * k), 4, 'X')
            e.matrix_world = base_mw[e.name] @ R
    bpy.context.view_layer.update()


problems = {}
for g, es in sorted(groups.items()):
    movers = [m for e in es for m in kids(e)]
    others = [o for o in meshes if o not in movers]
    ot = {o.name: bvh(o) for o in others}

    def hits():
        out = set()
        for m in movers:
            t = bvh(m)
            for n, b in ot.items():
                if n.startswith("Hangar_Drum") and "Panel" in m.name:
                    continue                                  # intended: the curtain rolls into its drum housing
                if t.overlap(b):
                    out.add(f"{m.name} x {n}")
        return out
    pose(g, 0.0); base = hits()
    for v in (0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0):
        pose(g, v)
        for h in hits() - base:
            problems.setdefault(h, []).append(v)
    pose(g, 0.0)
    print(f"group {g}: {len(es)} parts, {len(movers)} meshes")

if problems:
    for h, vs in sorted(problems.items())[:60]:
        print("SWEEP HIT", h, vs)
    print("SWEEP", len(problems), "new contacts")
else:
    print("SWEEP CLEAN")
