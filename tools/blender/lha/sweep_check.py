# Sweep check: every mount through its full train/elevation range, roller doors 0-1, radars a full turn;
# reports intersections that are not already there in the stowed pose (so a pedestal resting on a deck is
# not a hit). Limits mirror ships/ModelRig.cs.
#   blender -b lha.blend --python sweep_check.py
import bpy, math, bmesh
from mathutils.bvhtree import BVHTree

LIMITS = {   # name: (train_min, train_max, elev_min, elev_max, stow_yaw) = ships/mounts/lha/*.tres (socketed mounts: stow 0, the socket carries it)
    "RAM_Fwd": (-150, 150, -5, 80, 0),
    "ESSM_Fwd": (-140, 140, -5, 85, 0),
    "CIWS_Fwd": (-150, 150, -20, 80, 0),
    "ESSM_Aft": (-80, 80, -5, 80, 0),
    "RAM_Aft": (-120, 120, -10, 80, 0),
    "CIWS_Aft": (-65, 65, -10, 80, 0),
    "Mk38_Aft_C": (-85, 85, 0, 40, 0),
    "Mk38_Aft_S": (-55, 55, 0, 40, 0),
    "Mk38_Fwd_P": (-75, 75, -15, 40, 0),
    "MG_1": (-80, 80, -5, 50, -90), "MG_2": (-80, 80, -5, 50, 90), "MG_3": (-80, 80, -5, 50, -90),
    "MG_4": (-80, 80, -5, 50, 90), "MG_5": (-80, 80, -5, 50, -90), "MG_6": (-80, 80, -5, 50, 90),
    "MG_7": (-80, 80, -5, 50, 180),
    "Davit_S": (0, 55, 0, 0, 0),
}
# intended: guard rails rise out of their deck sockets; door leaves slide out of pockets inside the hull
EXCLUDE = {("Fine_Elevator_S_GuardRail", "FlightDeck"), ("Fine_Elevator_P_GuardRail", "FlightDeck"),
           ("HangarDoor_S_UpperLeaf", "Hull"), ("HangarDoor_S_LowerLeaf", "Hull"), ("HangarDoor_P_UpperLeaf", "Hull"), ("HangarDoor_P_LowerLeaf", "Hull")}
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
            if (m.name, o.name) not in EXCLUDE and t.overlap(ob):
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

# elevating mass against its own gunhouse/carriage (the train-sweep above only tests against the ship):
# every _Elev must swing through its whole elevation range inside its slot without passing through the
# _Train mesh or the _Train's other children
for name, (tmin, tmax, emin, emax, stow) in LIMITS.items():
    tr = bpy.data.objects.get(name + "_Train"); el = bpy.data.objects.get(name + "_Elev")
    if not (tr and el):
        continue
    mv = moving_set(el)
    fixed = [o for o in moving_set(tr) if o not in mv]
    e0 = el.rotation_euler.copy()
    def own_hits():
        bpy.context.view_layer.update()
        out = set()
        for m in mv:
            tm = bvh(m)
            for o in fixed:
                if tm.overlap(bvh(o)):
                    out.add(f"{m.name} x {o.name}")
        return out
    base = own_hits()
    for ed in range(emin, emax + 1):
        el.rotation_euler = (math.radians(ed), 0, 0)
        for h in own_hits() - base:
            problems.setdefault(h, []).append((0, ed))
    el.rotation_euler = e0
    print("elev-in-mount", name, "base contacts:", sorted(base) or "none")

for sp in ("SPS48_Rot", "SPS49_Rot", "SPQ9B_Rot", "SPN43_Rot", "NavRadar_1_Rot", "NavRadar_2_Rot"):
    o = bpy.data.objects.get(sp)
    if not o:
        print("missing", sp); continue
    mv = moving_set(o)
    base = hits(mv)
    for a in range(0, 360, 10):
        o.rotation_euler = (0, 0, math.radians(a))
        for h in hits(mv) - base:
            problems.setdefault(h, []).append((a, 0))
    o.rotation_euler = (0, 0, 0)

# hinged covers (VLS lids, hangar, torpedo, VDS doors) through 0..open_deg, all lids of a group together
groups = {}
for o in bpy.data.objects:
    if "_Cover_" in o.name and "open_deg" in o:
        groups.setdefault(o.name.split("_Cover_")[0], []).append(o)
for g, covs in groups.items():
    mv = [m for c in covs for m in moving_set(c)]
    base = hits(mv)
    rest = {c.name: c.rotation_euler.copy() for c in covs}
    for k in range(0, 101, 10):
        for c in covs:
            r0 = rest[c.name]
            c.rotation_euler = (math.radians(c["open_deg"] * k / 100), r0.y, r0.z)
        for h in hits(mv) - base:
            problems.setdefault(h, []).append((k, 0))
    for c in covs:
        c.rotation_euler = rest[c.name]
    print("cover group", g, len(covs))
# sliding parts (ModelRig): local X by slide_m, local up by lift_m, local forward by fwd_m, each inside its window
# win0..win1 of the group value; a whole group moves together (elevator platform, guard rail, sill rail)
sgroups = {}
for o in bpy.data.objects:
    if "_Slide_" in o.name and any(k in o for k in ("slide_m", "lift_m", "fwd_m")):
        sgroups.setdefault(o.name.split("_Slide_")[0], []).append(o)
for g, sl in sgroups.items():
    mv = [m for o in sl for m in moving_set(o)]
    base = hits(mv)
    rest = {o.name: o.location.copy() for o in sl}
    for k in range(0, 101, 5):
        v = k / 100
        for o in sl:
            w0, w1 = o.get("win0", 0.0), o.get("win1", 1.0)
            f = min(1.0, max(0.0, (v - w0) / (w1 - w0)))
            M = o.matrix_basis.to_3x3()
            o.location = rest[o.name] + M.col[0] * (o.get("slide_m", 0.0) * f) + M.col[2] * (o.get("lift_m", 0.0) * f) + M.col[1] * (o.get("fwd_m", 0.0) * f)
        for h in hits(mv) - base:
            problems.setdefault(h, []).append((k, 0))
    for o in sl:
        o.location = rest[o.name]
    print("slide group", g, len(sl))

if not problems:
    print("SWEEP OK: no intersections")
for h, poses in sorted(problems.items()):
    tr = sorted({p[0] for p in poses})
    print(f"SWEEP HIT {h}: {len(poses)} poses, train/angle {tr[0]}..{tr[-1]}, elev {sorted({p[1] for p in poses})}")
