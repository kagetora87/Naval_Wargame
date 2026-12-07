# In-module sweep: the elevating group through its whole range against the training group and the base, the training
# group a full turn against the base; new contacts only (contacts in the stowed pose are where parts are seated).
# Also prints the swing radius (furthest horizontal reach from the train axis at any elevation) and the lowest point
# of the elevating group above the deck. blender -b out/<kind>/<kind>.blend --python sweep_check.py
import bpy, bmesh, math, json
from mathutils.bvhtree import BVHTree
R = bpy.data.objects["MOUNT"]
TR = bpy.data.objects["MOUNT_Train"]; EL = bpy.data.objects["MOUNT_Elev"]
tmin, tmax, emin, emax = json.loads(R["limits"])


def sub(root):
    out = []
    def walk(o):
        if o.type == 'MESH' and not o.name.endswith("_Far"):
            out.append(o)
        for c in o.children:
            walk(c)
    walk(root)
    return out


elev = sub(EL)
train = [o for o in sub(TR) if o not in elev]
base = [o for o in sub(R) if o not in elev and o not in train]


WHERE = {}
LAST = {}


def bvh(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
    t = BVHTree.FromBMesh(bm); bm.faces.ensure_lookup_table()
    cen = [f.calc_center_median().copy() for f in bm.faces]
    bm.free(); return t, cen


def contacts(a, b):
    bpy.context.view_layer.update()
    tb = [(o, bvh(o)) for o in b]
    out = set()
    for o in a:
        ta, ca = bvh(o)
        for p, (t, cb) in tb:
            ov = ta.overlap(t)
            if ov:
                k = f"{o.name} x {p.name}"
                out.add(k)
                i, j = ov[0]
                LAST[k] = "at %s / %s" % (tuple(round(x, 2) for x in ca[i]), tuple(round(x, 2) for x in cb[j]))
    return out


probs = {}
b0 = contacts(elev, train + base)
for ed in range(int(emin), int(emax) + 1, 5):
    EL.rotation_euler = (math.radians(ed), 0, 0)
    for h in contacts(elev, train + base) - b0:
        probs.setdefault(h, []).append(ed); WHERE.setdefault(h, LAST.get(h, ""))
EL.rotation_euler = (0, 0, 0)
b1 = contacts(train + elev, base)
for td in range(0, 360, 15):
    TR.rotation_euler = (0, 0, -math.radians(td))
    for h in contacts(train + elev, base) - b1:
        probs.setdefault(h, []).append(("train", td))
TR.rotation_euler = (0, 0, 0)
reach, low = 0.0, 99.0
for ed in (emin, 0, emax, (emin + emax) / 2):
    EL.rotation_euler = (math.radians(ed), 0, 0); bpy.context.view_layer.update()
    for o in elev + train:
        mw = o.matrix_world
        for v in o.data.vertices:
            p = mw @ v.co
            reach = max(reach, math.hypot(p.x, p.y))
            if o in elev:
                low = min(low, p.z)
EL.rotation_euler = (0, 0, 0)
for h, poses in sorted(probs.items()):
    print("SWEEP HIT", h, poses[:6], "..." if len(poses) > 6 else "", WHERE.get(h, ""))
if not probs:
    print("SWEEP OK: no new contacts")
print("SWING RADIUS %.2f m, elevating group lowest Z %.2f m" % (reach, low))
