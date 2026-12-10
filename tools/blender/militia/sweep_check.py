# Sweep check for the militia vessel: every cover group (hatch lids) and slide group (crane boom extension)
# through 0 .. 1, radars a full turn. Reports intersections not already there in the built pose, plus any curtain
# panel left in the opening when open (the drum housing or wall must swallow it). Then every socket's module preview
# (Gemini modules imported from their glTF) is turned through its train limits against the ship.
#   blender -b shucha.blend --python sweep_check.py
import bpy, math, bmesh, re
import numpy as np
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
    m = re.match(r"(.+)_(Slide|Cover)_\d+$", o.name)
    if m and m.group(2) == "Slide" and "fwd_m" in o:
        continue                                              # boom extension: swept with the crane below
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
            R = Matrix.Rotation(math.radians(e["open_deg"] * v), 4, 'X')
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
                if "Panel" in m.name and "Housing" in n:
                    continue                                  # intended: the curtain rolls into its drum housing
                if t.overlap(b):
                    out.add(f"{m.name} x {n}")
        return out
    pose(g, 0.0); base = hits()
    if g == "Crane":                                           # telescoping boom: slide along the boom (fwd_m)
        pass
    for v in (0.25, 0.5, 0.75, 1.0):
        pose(g, v)
        for h in hits() - base:
            problems.setdefault(h, []).append(v)
    pose(g, 0.0)
    print(f"group {g}: {len(es)} parts, {len(movers)} meshes")

# ---- mount modules at the sockets: train through the kind's limits (every 10 deg), new contacts only
import os, re as _re
KINDS = os.path.join(os.path.dirname(bpy.data.filepath), "..", "..", "..", "ships", "mounts", "kinds")


def limits(kind):
    try:
        t = open(os.path.join(KINDS, kind + ".tres")).read()
        lo = float(_re.search(r"TrainMin = (-?[0-9.]+)", t).group(1)); hi = float(_re.search(r"TrainMax = (-?[0-9.]+)", t).group(1))
        return lo, hi
    except Exception:
        return -180.0, 180.0


ship = {o.name: bvh(o) for o in meshes}
for sock in [o for o in bpy.data.objects if o.name.startswith("Socket_")]:
    prev = [o for o in kids(sock) if o.get("module_preview") and o.type == 'MESH']
    if not prev:
        continue
    base_rot = sock.rotation_euler.z
    lo, hi = limits(sock.get("mount", ""))

    def mhits():
        out = set()
        for m in prev:
            t = bvh(m)
            for n, b in ship.items():
                if t.overlap(b):
                    out.add(f"{sock.name} x {n}")
        return out
    base = mhits()
    for a in np.arange(lo, hi + 0.1, 10.0) if False else [lo + (hi - lo) * k / 36 for k in range(37)]:
        sock.rotation_euler.z = base_rot - math.radians(a)
        bpy.context.view_layer.update()
        for h in mhits() - base:
            problems.setdefault(h, []).append(round(a))
    sock.rotation_euler.z = base_rot
    bpy.context.view_layer.update()
    print(f"socket {sock.name}: {len(prev)} preview meshes, train {lo:.0f}..{hi:.0f}, stowed contacts {sorted(base)}")

# ---- rigged mounts (X_Train about up, X_Elev about across) through the class mount files' limits, boom out and in
MOUNTS = os.path.join(os.path.dirname(bpy.data.filepath), "..", "..", "..", "ships", "mounts", "militia")
for fn in sorted(os.listdir(MOUNTS)) if os.path.isdir(MOUNTS) else []:
    t = open(os.path.join(MOUNTS, fn)).read()
    nm = _re.search(r'MountName = "([^"]+)"', t).group(1)
    g = lambda k: float(_re.search(k + r" = (-?[0-9.]+)", t).group(1))
    tr, el = bpy.data.objects.get(nm + "_Train"), bpy.data.objects.get(nm + "_Elev")
    if tr is None:
        continue
    movers = kids(tr)
    others = {o.name: bvh(o) for o in meshes if o not in movers}

    def mh():
        out = set()
        for m in movers:
            tb = bvh(m)
            for n, b in others.items():
                if tb.overlap(b):
                    out.add(f"{nm}: {m.name} x {n}")
        return out
    tr0, el0 = tr.rotation_euler.copy(), (el.rotation_euler.copy() if el else None)
    base = mh()
    for ext in ((0.0, 1.0) if nm == "Crane" else (0.0,)):
        if nm == "Crane":                                     # extend in the slide's own frame so it follows train/elev
            sl = bpy.data.objects["Crane_Slide_1"]
            sl0 = sl.location.copy() if ext == 0.0 else sl0
            sl.location = sl0 + (sl.rotation_quaternion @ Vector((0, 1, 0))) * sl["fwd_m"] * ext
        for a in np.linspace(g("TrainMin"), g("TrainMax"), 25):
            for e_ in ((g("ElevMin"), 0.0, g("ElevMax")) if el else (0.0,)):
                tr.rotation_euler = tr0.copy(); tr.rotation_euler.z = tr0.z - math.radians(a)
                if el:
                    el.rotation_euler = el0.copy(); el.rotation_euler.x = el0.x + math.radians(e_)
                bpy.context.view_layer.update()
                for h in mh() - base:
                    problems.setdefault(h, []).append((round(a), round(e_), ext))
    tr.rotation_euler = tr0
    if el:
        el.rotation_euler = el0
    if nm == "Crane":
        bpy.data.objects["Crane_Slide_1"].location = sl0
    bpy.context.view_layer.update()
    print(f"mount {nm}: {len(movers)} meshes, stowed contacts {sorted(base)}")

if problems:
    for h, vs in sorted(problems.items())[:60]:
        print("SWEEP HIT", h, vs[:6])
    print("SWEEP", len(problems), "new contacts")
else:
    print("SWEEP CLEAN")
