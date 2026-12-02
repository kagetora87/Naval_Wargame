# Sweep check: every mount through its full train/elevation range, doors through 0-1, radars through a
# full turn; reports any intersection with other parts. Limits mirror ships/ModelRig.cs.
#   blender -b lcs2.blend --python sweep_check.py
import bpy, math
from mathutils import Matrix
from mathutils.bvhtree import BVHTree

LIMITS = {   # name: (train_min, train_max, elev_min, elev_max, stow_yaw)
    "Mk110": (-150, 150, -5, 77, 0),
    "SeaRAM": (-155, 155, -10, 80, 180),
    "NSM_S": (-60, 45, 0, 0, 0),
    "NSM_P": (-45, 60, 0, 0, 0),
    "EO_Ball": (-170, 170, -20, 80, 0),
}
dg = bpy.context.evaluated_depsgraph_get()
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far")]

import bmesh
def bvh(o):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.transform(o.matrix_world)       # world space, so different objects are comparable
    t = BVHTree.FromBMesh(bm)
    bm.free()
    return t

def moving_set(root):
    out = []
    def walk(o):
        if o.type == 'MESH':
            out.append(o)
        for c in o.children:
            walk(c)
    walk(root)
    return out

def check(label, movers, exclude):
    bpy.context.view_layer.update()
    hits = set()
    mt = [(m, bvh(m)) for m in movers]
    for o in meshes:
        if o in movers or o.name in exclude:
            continue
        ob = bvh(o)
        for m, t in mt:
            if t.overlap(ob):
                hits.add(f"{m.name} x {o.name}")
    return hits

problems = {}
for name, (tmin, tmax, emin, emax, stow) in LIMITS.items():
    tr = bpy.data.objects.get(name + "_Train")
    if tr is None:
        continue
    el = bpy.data.objects.get(name + "_Elev")
    movers = moving_set(tr)
    base = {name + "_Base", name + "_Pedestal"}
    t0, e0 = tr.rotation_euler.copy(), el.rotation_euler.copy() if el else None
    for td in range(tmin, tmax + 1, 5):
        for ed in sorted({emin, 0, emax}):
            tr.rotation_euler = (0, 0, -math.radians(td + stow))
            if el:
                el.rotation_euler = (math.radians(ed), 0, 0)
            for h in check(f"{name} t{td} e{ed}", movers, base):
                problems.setdefault(h, []).append((td, ed))
    tr.rotation_euler = t0
    if el:
        el.rotation_euler = e0

for door in ("SSMM_Door_P", "SSMM_Door_S"):
    d = bpy.data.objects.get(door)
    if not d:
        continue
    s = 1 if door.endswith("_P") else -1
    for k in range(0, 101, 10):
        d.rotation_euler = (0, -s * math.radians(k), 0)   # Godot Z axis = Blender -Y
        for h in check(door, [d], {"SSMM_Box", "SSMM_Door_P", "SSMM_Door_S"}):
            problems.setdefault(h, []).append((k, 0))
    d.rotation_euler = (0, 0, 0)

for sp in ("SeaGiraffe_Rot", "NavRadar_Fwd_Rot", "NavRadar_Mast_Rot"):
    o = bpy.data.objects.get(sp)
    if not o:
        continue
    for a in range(0, 360, 10):
        o.rotation_euler = (0, 0, math.radians(a))
        excl = {"SeaGiraffe_Base", "NavRadar_Fwd_Pedestal", "NavRadar_Mast_Bracket"}
        for h in check(sp, [o], excl):
            problems.setdefault(h, []).append((a, 0))
    o.rotation_euler = (0, 0, 0)

if not problems:
    print("SWEEP OK: no intersections")
for h, poses in sorted(problems.items()):
    tr = sorted({p[0] for p in poses})
    print(f"SWEEP HIT {h}: {len(poses)} poses, train/angle {tr[0]}..{tr[-1]}, elev {sorted({p[1] for p in poses})}")
