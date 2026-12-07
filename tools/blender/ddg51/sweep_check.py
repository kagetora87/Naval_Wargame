# Sweep check: every mount through its full train/elevation range, roller doors 0-1, radars a full turn;
# reports intersections that are not already there in the stowed pose (so a pedestal resting on a deck is
# not a hit). Limits mirror ships/ModelRig.cs.
#   blender -b ddg51.blend --python sweep_check.py
import bpy, math, bmesh
from mathutils.bvhtree import BVHTree

LIMITS = {   # name: (train_min, train_max, elev_min, elev_max, stow_yaw)
    "Mk45": (-170, 170, 0, 65, 0),
    "CIWS_Fwd": (-150, 150, -25, 85, 0),
    "CIWS_Aft": (-150, 150, -25, 85, 180),
    "SPG62_Fwd": (-165, 165, -5, 85, 0),
    "SPG62_Aft_P": (-150, 150, -5, 85, 180),
    "SPG62_Aft_S": (-150, 150, -5, 85, 180),
    "Mk38_P": (-120, 120, -5, 40, 0),       # module at a socket turned outboard
    "Mk38_S": (-120, 120, -5, 40, 0),
    "Torpedo_P": (-45, 0, 0, 0, 0),
    "Torpedo_S": (0, 45, 0, 0, 0),
    "Davit_S": (0, 180, 0, 0, 0),
}
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far")]

def bvh(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
    t = BVHTree.FromBMesh(bm); bm.free()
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

def hits(movers):
    bpy.context.view_layer.update()
    mt = [(m, bvh(m)) for m in movers]
    out = set()
    for o in meshes:
        if o in movers:
            continue
        ob = bvh(o)
        for m, t in mt:
            if t.overlap(ob):
                out.add(f"{m.name} x {o.name}")
    return out

problems = {}
for name, (tmin, tmax, emin, emax, stow) in LIMITS.items():
    tr = bpy.data.objects.get(name + "_Train")
    if tr is None:
        print("missing", name); continue
    el = bpy.data.objects.get(name + "_Elev")
    movers = moving_set(tr)
    base = hits(movers)                       # contacts in the built (stowed) pose are where it stands
    t0 = tr.rotation_euler.copy(); e0 = el.rotation_euler.copy() if el else None
    for td in range(tmin, tmax + 1, 5):
        for ed in sorted({emin, 0, emax}):
            tr.rotation_euler = (0, 0, -math.radians(td + stow))
            if el:
                el.rotation_euler = (math.radians(ed), 0, 0)
            for h in hits(movers) - base:
                problems.setdefault(h, []).append((td, ed))
    tr.rotation_euler = t0
    if el:
        el.rotation_euler = e0

for sp in ("SPS67_Rot", "NavRadar_Rot"):
    o = bpy.data.objects.get(sp)
    if not o:
        continue
    base = hits([o])
    for a in range(0, 360, 10):
        o.rotation_euler = (0, 0, math.radians(a))
        for h in hits([o]) - base:
            problems.setdefault(h, []).append((a, 0))
    o.rotation_euler = (0, 0, 0)

for rd in ("Hangar_Door_P_Roll", "Hangar_Door_S_Roll"):
    o = bpy.data.objects.get(rd)
    if not o:
        continue
    base = hits([o])
    for k in range(0, 101, 10):
        o.scale = (1, 1, max(0.04, 1 - k / 100))
        for h in hits([o]) - base:
            problems.setdefault(h, []).append((k, 0))
    o.scale = (1, 1, 1)

if not problems:
    print("SWEEP OK: no intersections")
for h, poses in sorted(problems.items()):
    tr = sorted({p[0] for p in poses})
    print(f"SWEEP HIT {h}: {len(poses)} poses, train/angle {tr[0]}..{tr[-1]}, elev {sorted({p[1] for p in poses})}")
