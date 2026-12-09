# IRGCN jet ski (personal watercraft), PLACEHOLDER unit model, built to docs/specs/irgcn_jetski_design_spec.md.
# Geometry, generated textures, materials, UV1 projections, UV2 + AO bake, far LOD and glTF export in one script.
#   python3 tools/blender/bpy_cli.py -b --factory-startup --python tools/blender/jetski/build_jetski.py -- [ao_size] [ao_samples]
# (on the PC: blender -b --factory-startup --python build_jetski.py -- ...)
# Spec coordinates: X forward from the transom keel, Y up from the keel, Z to starboard. Blender: x = Z, y = X - 1.675,
# z = Y - DRAFT, so the origin sits at the static waterline amidships and +Y (Blender) is the bow (-Z in Godot).
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
AO_SIZE = int(args[0]) if len(args) > 0 else 1024
AO_SAMPLES = int(args[1]) if len(args) > 1 else 64
OUTDIR = os.path.join(HERE, "out")
TEX = os.path.join(HERE, "tex")
ASSET = os.path.abspath(os.path.join(HERE, "../../../assets/ships/jetski"))
for d in (OUTDIR, TEX, os.path.join(ASSET, "textures")):
    os.makedirs(d, exist_ok=True)

L, DRAFT, XMID = 3.35, 0.30, 1.675
rng = np.random.default_rng(7)
for _o in list(bpy.data.objects):
    bpy.data.objects.remove(_o)


def P(X, Y, Z=0.0):
    """spec -> Blender"""
    return Vector((Z, X - XMID, Y - DRAFT))


def ss(a, b, x):
    t = min(max((x - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


# ============================================================== hull form (spec coordinates)
def hb(X):          # gunwale half-beam
    if X < 1.9:
        return 0.565 + 0.035 * ss(0.0, 0.45, X)
    t = (X - 1.9) / (L - 1.9)
    return max(0.6 * (1 - t ** 1.8) ** 0.72, 0.004)


def yk(X):          # keel height (rocker in the forward 0.85)
    return 0.62 * max(0.0, (X - 2.5) / 0.85) ** 2.1


def deadrise(X):
    return math.radians(22.5 + 17.5 * ss(1.0, 3.1, X))


def hc(X):          # chine half-beam
    return hb(X) * lerp(0.86, 0.80, ss(2.0, 3.3, X))


def yc(X):          # chine height
    return yk(X) + hc(X) * math.tan(deadrise(X))


def yg(X):          # gunwale height: low at the reboard platform, rising to the bow
    return 0.44 + 0.06 * ss(0.35, 0.62, X) + 0.20 * ss(1.9, L, X)


def well(X):        # footwell depth factor
    return ss(0.52, 0.64, X) * (1 - ss(1.72, 1.9, X))


def hood(X):        # 0 aft of the fairing, 1 on the front hood
    return ss(1.72, 1.98, X)


def ytop(X):        # centreline deck height (tunnel under the seat / hood crown)
    aft = lerp(yg(X), 0.60, ss(0.42, 0.56, X))
    if X < 2.02:
        h = lerp(0.62, 0.95, ss(1.74, 2.02, X))
    else:
        h = lerp(0.95, yg(X) + 0.03, ((X - 2.02) / (L - 2.02)) ** 1.3)
    return lerp(aft, h, hood(X))


def ring(X):
    """starboard half-section from the keel round to the deck centreline: list of (z, y, segment_kind)"""
    b, c, k, g = hb(X), hc(X), yk(X), yg(X)
    tn = math.tan(deadrise(X))
    w, hd = well(X), hood(X)
    zt = 0.21 * (1 - hd)
    pts = [(0.0, k, "bottom")]
    for f in (0.36, 0.68):                                   # two lifting strakes: small downward-facing steps
        z = c * f
        pts += [(z, k + z * tn, "bottom"), (z + 0.022 * min(1, c / 0.3), k + z * tn - 0.004, "bottom")]
    pts += [(c, yc(X), "bottom"), (c + 0.045 * min(1, b / 0.3), yc(X) - 0.006, "bottom"),
            (c + 0.05 * min(1, b / 0.3), yc(X) + 0.03, "top"),
            (b + 0.004, g - 0.095, "top"), (b + 0.02, g - 0.065, "rub"), (b + 0.006, g - 0.03, "rub"),
            (b - 0.006, g, "top")]
    # deck: lip, footwell, tunnel; on the hood the same points ride a convex crown
    lip = (b - 0.11 * min(1, b / 0.4), g + 0.02)
    yfl = lerp(lip[1], 0.36, w)
    lip = (max(lip[0], 0.02 * min(1, b / 0.1)), lip[1])
    deck = [(lip[0], lip[1], "deck"), (max(lip[0] - 0.015, zt + 0.02 * min(1, b / 0.1)), yfl, "deck"), (zt + 0.016, yfl, "floor" if w > 0.3 else "deck"),
            (zt, ytop(X) if X < 1.72 else lerp(yfl, ytop(X), 0.9), "deck"), (0.0, ytop(X), "deck")]
    out = []
    crown = ytop(X)
    for z, y, kind in deck:
        if hd > 0 and b > 1e-3:
            s = min(max(z, 0.0) / max(b, 1e-3), 1.0)
            yh = g + 0.02 + (crown - g - 0.02) * (1 - s ** 2.2)
            y = lerp(y, yh, hd)
            kind = "hood" if hd > 0.5 else kind
        out.append((z, y, kind))
    if X < 0.5:                                              # reboard platform: flat traction mat across
        out = [(z, y, "floor" if z < b - 0.1 else kind) for z, y, kind in out]
    return pts + out


# ============================================================== mesh helpers
MATS = {}


def mat(name):
    if name not in MATS:
        MATS[name] = bpy.data.materials.new(name)
    return MATS[name]


ROOT = bpy.data.objects.new("JetSki", None)
bpy.context.scene.collection.objects.link(ROOT)


def make_obj(name, bm, mats, parent=ROOT, sharp=math.radians(38), uv_keep=False):
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(mat(m))
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.parent = parent
    for p in me.polygons:
        p.use_smooth = True
    try:
        me.set_sharp_from_angle(angle=sharp)
    except Exception:
        pass
    if uv_keep:
        o["uv_keep"] = 1
    return o


def loft(bm, rings, mat_idx_fn, cap_start=False, cap_end=False, closed=False):
    """rings: list of lists of Vector (same count). Faces between ring i and i+1; mat_idx_fn(i, j) per quad."""
    vs = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    faces = []
    for i in range(len(rings) - 1):
        for j in range(n if closed else n - 1):
            j2 = (j + 1) % n
            q = [vs[i][j], vs[i + 1][j], vs[i + 1][j2], vs[i][j2]]
            if len({v.index if v.index >= 0 else id(v) for v in q}) < 3:
                continue
            try:
                f = bm.faces.new(q)
                f.material_index = mat_idx_fn(i, j)
                faces.append(f)
            except ValueError:
                pass
    for cap, idx in ((cap_start, 0), (cap_end, len(rings) - 1)):
        if cap:
            try:
                f = bm.faces.new(vs[idx] if idx else list(reversed(vs[idx])))
                f.material_index = mat_idx_fn(idx, -1)
            except ValueError:
                pass
    return vs, faces


def tube(bm, path, radius, segs=10, mi=0, caps=True):
    """swept circle along a list of Vector points; radius float or list"""
    rings = []
    for i, p in enumerate(path):
        d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        a = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
        u = d.cross(a).normalized()
        v = d.cross(u).normalized()
        r = radius[i] if isinstance(radius, (list, tuple)) else radius
        rings.append([p + (u * math.cos(t) + v * math.sin(t)) * r for t in np.linspace(0, 2 * math.pi, segs, endpoint=False)])
    loft(bm, rings, lambda i, j: mi, cap_start=caps, cap_end=caps, closed=True)


def rbox(bm, c, sx, sy, sz, mi=0, bevel=0.0):
    r = bmesh.ops.create_cube(bm, size=1.0)
    for v in r["verts"]:
        v.co = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz)) + c
    for f in bm.faces:
        if f.material_index == 0 and f.verts[0] in r["verts"]:
            f.material_index = mi
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=[e for e in bm.edges if e.verts[0] in r["verts"] and e.verts[1] in r["verts"]],
                        offset=bevel, segments=2, profile=0.5, affect='EDGES')
    return r


# ============================================================== hull + deck (one loft, mirrored)
NST = 64
Xs = [L * (1 - math.cos(math.pi * 0.5 * i / NST)) if False else L * (i / NST) ** 1.0 for i in range(NST + 1)]
Xs[-1] = L - 0.002
HULL_MATS = ["M_Bottom", "M_Top", "M_Plastic", "M_Mat", "M_Hood"]
KIND = {"bottom": 0, "top": 1, "rub": 2, "deck": 1, "floor": 3, "hood": 4}
bm = bmesh.new()
rings, kinds = [], []
for X in Xs:
    r = ring(X)
    half = [P(X, y, z) for z, y, _ in r]
    kinds.append([k for _, _, k in r])
    full = [Vector((-p.x, p.y, p.z)) for p in reversed(half[1:])] + half      # port (reversed) + starboard, keel shared
    rings.append(full)
nh = len(ring(1.0))


def hull_mat(i, j):
    if j < 0:
        return KIND["top"]
    k = j - (nh - 1)                                          # index into the starboard half
    kk = k if k >= 0 else -k - 1
    kk = min(kk, nh - 2)
    a, b = kinds[i][kk], kinds[i][kk + 1]
    if "hood" in (a, b) and a != "top":
        return KIND["hood"]
    if a == "floor" and b == "floor":
        return KIND["floor"]
    if a == "rub" or b == "rub":
        return KIND["rub"] if not (a == "top" and b == "top") else KIND["top"]
    return KIND[a] if a != "deck" else KIND["deck"]


loft(bm, rings, hull_mat, cap_start=True)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0015)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
hull = make_obj("Hull", bm, HULL_MATS)

# transom face material -> top (gelcoat) above the chine, bottom below
for p in hull.data.polygons:
    if p.normal.y < -0.9 and p.center.y < -XMID + 0.01:
        p.material_index = 1


def deck_y(X, Z):
    """deck surface height at (X, |Z|) from the ring (linear between section points)"""
    r = ring(X)[nh - 6:] if False else ring(X)
    deck = [(z, y) for z, y, k in r if k in ("deck", "floor", "hood", "top")]
    deck = sorted(deck)
    Z = abs(Z)
    for (z0, y0), (z1, y1) in zip(deck, deck[1:]):
        if z0 <= Z <= z1 and z1 > z0:
            return lerp(y0, y1, (Z - z0) / (z1 - z0))
    return deck[0][1]


# ============================================================== seat (loft along X, UVs kept: u along, v around)
bm = bmesh.new()
uvl = bm.loops.layers.uv.new("UVMap")
SX0, SX1 = 0.55, 1.72
seat_rings, seat_v = [], []
NS = 28
for i in range(NS + 1):
    t = i / NS
    X = lerp(SX0, SX1, t)
    end0, end1 = ss(0.0, 0.06, t), 1 - ss(0.93, 1.0, t)
    shrink = min(end0, end1)
    w = lerp(0.20, 0.14, ss(0.55, 1.0, t)) * (0.55 + 0.45 * shrink)
    top = lerp(0.745, 0.80, ss(0.30, 0.36, t))                       # stepped pillion
    top = lerp(top, 0.71, ss(0.86, 1.0, t))                          # nose drops into the fairing
    base = 0.58
    top = lerp(base + 0.03, top, shrink ** 0.6)
    prof = [(1.0, 0.0), (1.02, 0.35), (0.97, 0.72), (0.86, 0.9), (0.62, 0.985), (0.3, 1.0), (0.0, 1.0)]
    half = [(w * a, base + (top - base) * b) for a, b in prof]
    full = [(-z, y) for z, y in reversed(half[1:])] + half
    seat_rings.append([P(X, y, z) for z, y in full])
vs, faces = loft(bm, seat_rings, lambda i, j: 0, cap_start=True, cap_end=True)
nseat = len(seat_rings[0])
for f in faces:
    for l in f.loops:
        for i, r in enumerate(vs):
            if l.vert in r:
                j = r.index(l.vert)
                l[uvl].uv = (i / NS * 2.4, j / (nseat - 1))
                break
seat = make_obj("Seat", bm, ["M_Seat"], uv_keep=True, sharp=math.radians(60))

# ============================================================== handlebar pod / fairing, display, bars, grips, mirrors
bm = bmesh.new()
pod_rings = []
for i in range(13):
    t = i / 12
    X = lerp(1.80, 2.20, t)
    w = 0.19 * math.sin(math.pi * (0.12 + 0.88 * t) ** 0.8) + 0.02
    base = deck_y(X, 0.0) - 0.03
    top = lerp(0.97, 1.04, ss(0.0, 0.5, t)) - 0.08 * ss(0.6, 1.0, t)
    top = max(top, base + 0.02)
    prof = [(1.0, 0.0), (1.0, 0.5), (0.85, 0.85), (0.5, 1.0), (0.0, 1.02)]
    half = [(w * a, base + (top - base) * b) for a, b in prof]
    full = [(-z, y) for z, y in reversed(half[1:])] + half
    pod_rings.append([P(X, y, z) for z, y in full])
loft(bm, pod_rings, lambda i, j: 0, cap_start=True, cap_end=True)
pod = make_obj("Pod", bm, ["M_Plastic"])

# gauge display: a sloped dark panel on the pod's aft face
bm = bmesh.new()
c = (P(1.84, 0.98, 0.0) + P(1.90, 1.02, 0.0)) * 0.5
v = [bm.verts.new(c + Vector((sx * 0.075, sy * 0.035, sy * 0.022))) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
for q in v:
    q.co.y -= 0.03
bm.faces.new(v)
make_obj("Display", bm, ["M_Display"], uv_keep=False)

bm = bmesh.new()
# steering column and bar (slight sweep back at the ends)
tube(bm, [P(1.95, 1.0, 0), P(1.93, 1.075, 0)], 0.022, mi=1)
bar = [P(1.93 - 0.06 * (abs(z) / 0.36) ** 2, 1.08 + 0.02 * (abs(z) / 0.36) ** 2, z) for z in np.linspace(-0.36, 0.36, 15)]
tube(bm, bar, 0.0115, mi=1)
for s in (-1, 1):
    g = [P(1.93 - 0.06 * (r / 0.36) ** 2, 1.08 + 0.02 * (r / 0.36) ** 2, s * r) for r in np.linspace(0.225, 0.36, 6)]
    tube(bm, g, [0.018, 0.0185, 0.0185, 0.0185, 0.0185, 0.017], mi=0)
    # throttle lever under the right grip / brake-reverse lever left
    tube(bm, [P(1.97, 1.07, s * 0.26), P(2.0, 1.055, s * 0.33)], 0.006, mi=1)
make_obj("Bars", bm, ["M_Rubber", "M_Steel"])

bm = bmesh.new()
for s in (-1, 1):
    yb = deck_y(2.15, 0.40)
    tube(bm, [P(2.15, yb - 0.01, s * 0.38), P(2.13, yb + 0.07, s * 0.42)], 0.008, mi=0, segs=6)
    rbox(bm, P(2.12, yb + 0.10, s * 0.43), 0.12, 0.035, 0.07, mi=0, bevel=0.012)
    rbox(bm, P(2.10, yb + 0.10, s * 0.43), 0.10, 0.004, 0.055, mi=1)
make_obj("Fine_Mirrors", bm, ["M_Plastic", "M_Mirror"])

# ============================================================== sponsons, rideplate, nozzle, reverse bucket, intake grate
bm = bmesh.new()
for s in (-1, 1):
    rs = []
    for i in range(9):
        t = i / 8
        X = lerp(0.12, 0.76, t)
        dep = 0.075 * math.sin(math.pi * min(1, t * 1.6) ** 0.7) * (1 - ss(0.75, 1.0, t)) + 0.004
        out = 0.10 * (0.4 + 0.6 * math.sin(math.pi * min(t * 1.4, 1.0) ** 0.6)) * (1 - 0.6 * ss(0.7, 1, t))
        z0, y0 = hc(X) + 0.045, yc(X) - 0.006
        sec = [(z0 - 0.01, y0 + 0.02), (z0 + out, y0 - 0.005), (z0 + out * 0.8, y0 - dep), (z0 - 0.01, y0 - 0.01)]
        rs.append([P(X, y, s * z) for z, y in sec])
    loft(bm, rs, lambda i, j: 0, cap_start=True, cap_end=True, closed=True)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
make_obj("Sponsons", bm, ["M_Plastic"], sharp=math.radians(30))

bm = bmesh.new()
rbox(bm, P(0.21, -0.008, 0.0), 0.32, 0.45, 0.014, mi=0, bevel=0.004)
make_obj("Rideplate", bm, ["M_Alu"])

STEER = bpy.data.objects.new("Steer_Nozzle", None)          # pivot about the vertical axis, driven in game
bpy.context.scene.collection.objects.link(STEER)
STEER.parent = ROOT
STEER.location = P(0.02, 0.14, 0.0)
bm = bmesh.new()
# pump housing from the transom, then the steering nozzle hung on the pivot
tube(bm, [P(0.06, 0.14, 0) - STEER.location, P(-0.02, 0.14, 0) - STEER.location], 0.075, segs=16, mi=0)
noz = [P(-0.02 - 0.16 * t, 0.14, 0) - STEER.location for t in np.linspace(0, 1, 5)]
tube(bm, noz, [0.065, 0.058, 0.052, 0.048, 0.046], segs=16, mi=0, caps=False)
# reverse bucket: curved shell above the nozzle, hinged at its top
rs = []
for i in range(6):
    t = i / 5
    X = -0.12 - 0.10 * t
    rr = 0.085 + 0.02 * t
    rs.append([P(X, 0.14 + rr * math.sin(a) * 0.9, rr * math.cos(a)) - STEER.location for a in np.linspace(math.radians(10), math.radians(170), 9)])
loft(bm, rs, lambda i, j: 1, cap_start=False, cap_end=False)
for s in (-1, 1):
    tube(bm, [P(-0.10, 0.20, s * 0.08) - STEER.location, P(0.0, 0.25, s * 0.09) - STEER.location], 0.008, segs=6, mi=1)
nozzle = make_obj("Nozzle", bm, ["M_Alu", "M_Plastic"], parent=STEER)
nozzle.location = (0, 0, 0)

bm = bmesh.new()
for k in range(6):
    X = 0.56 + k * 0.08
    rbox(bm, P(X, yk(X) - 0.006, 0.0), 0.18, 0.012, 0.014, mi=0)
rbox(bm, P(0.78, yk(0.78) - 0.004, 0.0), 0.012, 0.45, 0.012, mi=0)
make_obj("Fine_Grate", bm, ["M_Alu"])

# ============================================================== stainless: tow eye, grab handle, fuel cap, cleats
bm = bmesh.new()
eye = [P(3.25 + 0.035 * math.cos(a), 0.55 + 0.035 * math.sin(a), 0.0) for a in np.linspace(0, 2 * math.pi, 13)]
tube(bm, eye, 0.008, segs=6, mi=0, caps=False)
yh = 0.62
gh = [P(0.42 + 0.06 * math.sin(math.pi * t), yh + 0.11 * math.sin(math.pi * t) ** 0.5, lerp(-0.17, 0.17, t)) for t in np.linspace(0, 1, 11)]
tube(bm, gh, 0.014, segs=8, mi=1)
for z in (-0.17, 0.17):
    tube(bm, [P(0.42, 0.56, z), P(0.42, yh + 0.01, z)], 0.016, segs=8, mi=1)
for s in (-1, 1):
    tube(bm, [P(0.08, yg(0.08) - 0.01, s * 0.48), P(0.08, yg(0.08) + 0.03, s * 0.48)], 0.012, segs=6, mi=0)
yc_cap = deck_y(2.55, 0.0)
tube(bm, [P(2.55, yc_cap - 0.01, 0), P(2.55, yc_cap + 0.012, 0)], 0.038, segs=14, mi=1)
make_obj("Fine_Fittings", bm, ["M_Steel", "M_Plastic"])

# ============================================================== flag decals on the forward topsides (both sides)
bm = bmesh.new()
uvl = bm.loops.layers.uv.new("UVMap")
for s in (-1, 1):
    X0, X1, Y0, Y1 = 2.30, 2.52, 0.50, 0.60
    vv = []
    for X, Y in ((X0, Y0), (X1, Y0), (X1, Y1), (X0, Y1)):
        z = hb(X) + 0.004 + (0.02 if Y > yg(X) - 0.1 else 0) * 0
        vv.append(bm.verts.new(P(X, Y, s * (hb(X) + 0.006))))
    f = bm.faces.new(vv if s > 0 else list(reversed(vv)))
    uvs = [(1, 0), (0, 0), (0, 1), (1, 1)] if s > 0 else [(0, 1), (1, 1), (1, 0), (0, 0)]
    # flag reads hoist (green) up from either side; mirror so the hoist is toward the bow on both sides
    for l, (u, v) in zip(f.loops, ([(1, 1), (0, 1), (0, 0), (1, 0)] if s < 0 else [(1, 0), (0, 0), (0, 1), (1, 1)])):
        l[uvl].uv = (u, v)
make_obj("Fine_Flags", bm, ["M_Flag"], uv_keep=True)

# ============================================================== attach points (empties)
for name, pos in (("Rider_Stand", P(1.0, 0.36, 0)), ("Rider_Seat", P(1.05, 0.80, 0)), ("Jet_Outlet", P(-0.14, 0.14, 0)),
                  ("Spray_Bow", P(2.9, 0.25, 0)), ("Spray_Chine_P", P(1.6, yc(1.6), -hc(1.6) - 0.05)),
                  ("Spray_Chine_S", P(1.6, yc(1.6), hc(1.6) + 0.05)), ("Slick_Origin", P(0.0, 0.0, 0)),
                  ("Grip_P", P(1.93 - 0.045, 1.09, -0.30)), ("Grip_S", P(1.93 - 0.045, 1.09, 0.30))):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.parent = ROOT
    e.location = pos

# ============================================================== textures (numpy, tileable)
N = 1024


def fbm(n, octaves=5, base=4, seed=0):
    r = np.random.default_rng(seed)
    out = np.zeros((n, n), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        k = base * 2 ** o
        g = r.random((k, k)).astype(np.float32)
        # bicubic-ish tileable upsample via FFT-free bilinear wrap
        xs = np.arange(n) * k / n
        i0 = np.floor(xs).astype(int) % k
        i1 = (i0 + 1) % k
        f = xs - np.floor(xs)
        f = f * f * (3 - 2 * f)
        row = g[:, i0] * (1 - f) + g[:, i1] * f
        out += amp * (row[i0, :] * (1 - f)[:, None] + row[i1, :] * f[:, None])
        tot += amp
        amp *= 0.5
    return out / tot


def save(name, arr, color):
    """arr: (n, n, 3|4) float, row 0 = v 0 (bottom)"""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        arr = np.concatenate([arr, np.ones((h, w, 1), np.float32)], 2)
    im = bpy.data.images.new(name, w, h, alpha=True)
    im.colorspace_settings.name = 'sRGB' if color else 'Non-Color'
    im.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel())
    im.update()
    im.filepath_raw = os.path.join(TEX, name + ".png")
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)


def srgb(hexs):
    return np.array([int(hexs[i:i + 2], 16) / 255.0 for i in (1, 3, 5)], np.float32)


def normal_from(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    n = np.stack([-dx, -dy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def orm(rough, metal):
    return np.stack([np.ones_like(rough), rough, np.full_like(rough, metal)], -1)


yy, xx = np.mgrid[0:N, 0:N].astype(np.float32) / N
mott = fbm(N, 5, 4, 1) - 0.5
fine = fbm(N, 3, 64, 2) - 0.5
streak = (fbm(N, 4, 8, 3)[:, :] - 0.5)
# salt streaks run down the faces (v): stretch noise vertically
salt = np.clip((fbm(N, 4, 16, 4) - 0.55) * 4, 0, 1)
salt = np.maximum(salt, np.roll(salt, 9, 0) * 0.8)
salt_v = np.zeros_like(salt)
for k in range(0, 40, 4):
    salt_v = np.maximum(salt_v, np.roll(salt, k, 0) * (1 - k / 44))
scuff = np.clip((fbm(N, 5, 32, 5) - 0.62) * 6, 0, 1)
peel = fbm(N, 2, 128, 6)

# gelcoat topsides (haze grey)
base = srgb("#7B8287")
alb = base[None, None, :] * (1 + 0.06 * mott[..., None] + 0.02 * fine[..., None]) + salt_v[..., None] * np.array([0.05, 0.05, 0.045]) - scuff[..., None] * 0.03
save("top_albedo", alb, True)
save("top_orm", orm(np.clip(0.45 + 0.18 * salt_v + 0.15 * scuff + 0.04 * mott, 0, 1), 0.0), False)
save("top_normal", normal_from(peel * 0.6 + scuff * 0.4, 1.2), False)

# hood: same gelcoat with the hood seam, fuel cap ring and vent slots (top projection over the hood)
hu, hv = xx, yy                     # u across (-0.62..0.62), v along X 1.72..3.35
Zh = (hu - 0.5) * 1.24
Xh = 1.72 + hv * (L - 1.72)
edge = np.array([hb(x) for x in Xh[:, 0]], np.float32)[:, None]
seam_off = np.abs(np.abs(Zh) - (edge - 0.13))
seam = np.exp(-(seam_off / 0.004) ** 2) * ((Xh > 2.22) & (Xh < 3.15))
seam_front = np.exp(-((Xh - 3.15) / 0.004) ** 2) * (np.abs(Zh) < edge - 0.13)
seam_back = np.exp(-((Xh - 2.22) / 0.004) ** 2) * (np.abs(Zh) < edge - 0.13)
hs = np.clip(seam + seam_front + seam_back, 0, 1)
cap_r = np.sqrt((Xh - 2.55) ** 2 + Zh ** 2)
capring = np.exp(-((cap_r - 0.045) / 0.004) ** 2)
vents = ((np.abs(np.abs(Zh) - 0.30) < 0.05) & (np.mod((Xh - 2.30) / 0.035, 1.0) < 0.45) & (Xh > 2.30) & (Xh < 2.48)).astype(np.float32)
hh = -hs * 1.0 - capring * 0.6 - vents * 1.2 + peel * 0.3
save("hood_albedo", alb * (1 - 0.35 * hs[..., None] - 0.5 * vents[..., None]), True)
save("hood_orm", orm(np.clip(0.45 + 0.12 * salt_v + 0.08 * scuff + 0.2 * vents, 0, 1), 0.0), False)
save("hood_normal", normal_from(hh, 4.0), False)

# bottom: charcoal gelcoat, glossier, lengthwise scratches, faint waterline scum band (v = height)
bb = srgb("#23262A")
scr = np.zeros((N, N), np.float32)
r2 = np.random.default_rng(11)
for _ in range(260):
    v0 = r2.random(); u0 = r2.random(); ln = r2.uniform(0.05, 0.4)
    row = int(v0 * N); c0 = int(u0 * N); c1 = c0 + int(ln * N)
    cols = np.arange(c0, c1) % N
    scr[row % N, cols] = np.maximum(scr[row % N, cols], r2.uniform(0.3, 1.0))
scr = np.maximum(scr, np.roll(scr, 1, 0) * 0.5)
zline = -0.35 + yy * 0.85                       # bottom texture v covers z -0.35..+0.50 (waterline at z = 0)
scum = np.exp(-((zline - 0.01) / 0.03) ** 2) * (0.5 + 0.5 * (fbm(N, 4, 16, 12) > 0.45))
balb = bb[None, None, :] * (1 + 0.05 * mott[..., None]) + scr[..., None] * 0.05 + scum[..., None] * np.array([0.10, 0.10, 0.07])
save("bottom_albedo", balb, True)
save("bottom_orm", orm(np.clip(0.30 + 0.25 * scr + 0.3 * scum + 0.03 * mott, 0, 1), 0.0), False)
save("bottom_normal", normal_from(peel * 0.4 - scr * 0.8, 1.5), False)

# seat vinyl: pebble grain + stitch lines (u along the seat, v around the section)
pebble = fbm(N, 2, 160, 21)
pebble = np.clip((pebble - 0.5) * 3 + 0.5, 0, 1)
stitch_rows = (0.30, 0.70, 0.5)
st = np.zeros((N, N), np.float32)
dash = (np.mod(xx * 2.4 / 0.008, 1.0) < 0.55).astype(np.float32)          # 8 mm stitches (u tiles 2.4 per seat? -> scale)
for vr in stitch_rows:
    groove = np.exp(-((yy - vr) / 0.004) ** 2)
    st = np.maximum(st, groove * (0.6 + 0.4 * dash) if vr != 0.5 else groove * 0.35)
sv = srgb("#1B1C1E")
salb = sv[None, None, :] * (1 + 0.15 * (pebble[..., None] - 0.5) + 0.1 * mott[..., None]) + st[..., None] * 0.02
save("seat_albedo", salb, True)
save("seat_orm", orm(np.clip(0.60 + 0.1 * (pebble - 0.5) + 0.12 * salt_v, 0, 1), 0.0), False)
save("seat_normal", normal_from(pebble * 0.5 - st * 1.5, 2.0), False)

# EVA traction mat: diamond grooves (tile 0.3 m)
d1 = np.abs(np.mod((xx + yy) * 24, 1.0) - 0.5)
d2 = np.abs(np.mod((xx - yy) * 24, 1.0) - 0.5)
groove = np.clip(1 - np.minimum(d1, d2) / 0.06, 0, 1)
ma = srgb("#2C2E30")
save("mat_albedo", ma[None, None, :] * (1 - 0.25 * groove[..., None] + 0.08 * mott[..., None]) + salt_v[..., None] * 0.04, True)
save("mat_orm", orm(np.clip(0.90 - 0.05 * groove, 0, 1), 0.0), False)
save("mat_normal", normal_from(-groove * 1.0 + fine * 0.3, 3.0), False)

# black plastic: sun-chalked (roughness 0.5 -> 0.7 with mottling), fine grain
pa = srgb("#17181A")
chalk = np.clip(fbm(N, 4, 6, 31), 0, 1)
save("plastic_albedo", pa[None, None, :] * (1 + 0.2 * chalk[..., None]) + scuff[..., None] * 0.03, True)
save("plastic_orm", orm(np.clip(0.5 + 0.2 * chalk + 0.1 * scuff, 0, 1), 0.0), False)
save("plastic_normal", normal_from(fine * 0.5 + scuff * 0.3, 1.0), False)

# metals
pit = np.clip((fbm(N, 2, 200, 41) - 0.6) * 5, 0, 1)
save("alu_albedo", srgb("#8E9194")[None, None, :] * (1 + 0.08 * mott[..., None] - 0.2 * pit[..., None]), True)
save("alu_orm", orm(np.clip(0.55 + 0.2 * pit + 0.05 * mott, 0, 1), 1.0), False)
save("alu_normal", normal_from(-pit * 0.8 + fine * 0.2, 2.0), False)
save("steel_albedo", srgb("#C9CBCD")[None, None, :] * (1 + 0.04 * mott[..., None]), True)
save("steel_orm", orm(np.clip(0.30 + 0.08 * (fbm(N, 3, 40, 42) - 0.5), 0, 1), 1.0), False)
knurl = (np.mod(xx * 90, 1.0) < 0.5).astype(np.float32) * (np.mod(yy * 90, 1.0) < 0.5)
save("rubber_albedo", np.full((N, N, 3), 0.075, np.float32) * (1 + 0.1 * mott[..., None]), True)
save("rubber_orm", orm(np.full((N, N), 0.82, np.float32), 0.0), False)
save("rubber_normal", normal_from(knurl * 0.5, 2.0), False)
save("mirror_albedo", np.full((64, 64, 3), 0.55, np.float32), True)
save("mirror_orm", orm(np.full((64, 64), 0.05, np.float32), 1.0), False)

# display: dark glass with a faint gauge face
dsp = np.full((256, 512, 3), 0.02, np.float32)
gy, gx = np.mgrid[0:256, 0:512].astype(np.float32)
ring_ = np.abs(np.sqrt((gx - 140) ** 2 + (gy - 128) ** 2) - 90) < 3
dsp[ring_] = (0.15, 0.32, 0.35)
dsp[(gx > 280) & (gx < 470) & (np.abs(gy - 160) < 18)] = (0.10, 0.22, 0.24)
dsp[(gx > 280) & (gx < 400) & (np.abs(gy - 100) < 10)] = (0.10, 0.22, 0.24)
save("display_albedo", dsp, True)
save("display_orm", orm(np.full((256, 512), 0.08, np.float32), 0.0), False)

# flag decal (Iran tricolour, simplified emblem); u along (hoist at u=0), v up
fh, fw = 256, 448
fy, fx = np.mgrid[0:fh, 0:fw].astype(np.float32)
flag = np.zeros((fh, fw, 3), np.float32)
flag[fy >= fh * 2 / 3] = srgb("#239F40")
flag[(fy < fh * 2 / 3) & (fy >= fh / 3)] = (0.95, 0.95, 0.93)
flag[fy < fh / 3] = srgb("#DA0000")
emb = (np.abs(np.sqrt((fx - fw / 2) ** 2 + (fy - fh / 2) ** 2 * 1.4) - 26) < 6) | ((np.abs(fx - fw / 2) < 4) & (np.abs(fy - fh / 2) < 30))
flag[emb] = srgb("#DA0000")
flag = flag * (1 - 0.06 * (fbm(fw, 3, 8, 51)[:fh, :fw, None]))
save("flag_albedo", flag, True)
save("flag_orm", orm(np.full((fh, fw), 0.5, np.float32), 0.0), False)
print("TEXGEN DONE")

# ============================================================== materials (glTF-friendly node trees)
SETS = {   # material: (texture set, uv mode, tile metres, has normal map)
    "M_Top": ("top", "box", 1.0, True),
    "M_Hood": ("hood", "hood", None, True),
    "M_Bottom": ("bottom", "bottom", 1.0, True),
    "M_Seat": ("seat", "keep", None, True),
    "M_Mat": ("mat", "box", 0.3, True),
    "M_Plastic": ("plastic", "box", 0.5, True),
    "M_Alu": ("alu", "box", 0.25, True),
    "M_Steel": ("steel", "box", 0.25, False),
    "M_Rubber": ("rubber", "box", 0.05, True),
    "M_Mirror": ("mirror", "box", 1.0, False),
    "M_Display": ("display", "face", None, False),
    "M_Flag": ("flag", "keep", None, False),
}


def gltf_group():
    g = bpy.data.node_groups.get("glTF Material Output")
    if g:
        return g
    g = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
    g.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    g.interface.new_socket("Thickness", in_out='INPUT', socket_type='NodeSocketFloat')
    return g


AO = bpy.data.images.new("jetski_ao", AO_SIZE, AO_SIZE)
AO.colorspace_settings.name = 'Non-Color'
AO.generated_color = (1, 1, 1, 1)


def teximg(name, color):
    i = bpy.data.images.load(os.path.join(TEX, name + ".png"), check_existing=True)
    i.colorspace_settings.name = 'sRGB' if color else 'Non-Color'
    return i


for mname, (tset, mode, tile, hasn) in SETS.items():
    m = mat(mname)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bs.outputs[0], out.inputs['Surface'])
    uv1 = nt.nodes.new('ShaderNodeUVMap'); uv1.uv_map = "UVMap"
    a = nt.nodes.new('ShaderNodeTexImage'); a.image = teximg(tset + "_albedo", True)
    nt.links.new(uv1.outputs[0], a.inputs[0]); nt.links.new(a.outputs['Color'], bs.inputs['Base Color'])
    oi = nt.nodes.new('ShaderNodeTexImage'); oi.image = teximg(tset + "_orm", False)
    nt.links.new(uv1.outputs[0], oi.inputs[0])
    sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(oi.outputs['Color'], sep.inputs[0])
    nt.links.new(sep.outputs[1], bs.inputs['Roughness']); nt.links.new(sep.outputs[2], bs.inputs['Metallic'])
    if hasn:
        ni = nt.nodes.new('ShaderNodeTexImage'); ni.image = teximg(tset + "_normal", False)
        nt.links.new(uv1.outputs[0], ni.inputs[0])
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.uv_map = "UVMap"
        nt.links.new(ni.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], bs.inputs['Normal'])
    if mname == "M_Display":
        nt.links.new(a.outputs['Color'], bs.inputs['Emission Color'])
        bs.inputs['Emission Strength'].default_value = 1.5
    uv2 = nt.nodes.new('ShaderNodeUVMap'); uv2.uv_map = "UV2"
    ao = nt.nodes.new('ShaderNodeTexImage'); ao.image = AO; ao.name = "AO_BAKE"
    nt.links.new(uv2.outputs[0], ao.inputs[0])
    sep2 = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(ao.outputs['Color'], sep2.inputs[0])
    go = nt.nodes.new('ShaderNodeGroup'); go.node_tree = gltf_group()
    nt.links.new(sep2.outputs[0], go.inputs['Occlusion'])
    nt.nodes.active = ao

# ============================================================== UV1 projections
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for ob in meshes:
    me = ob.data
    keep = ob.get("uv_keep")
    if not keep:
        while me.uv_layers:
            me.uv_layers.remove(me.uv_layers[0])
        me.uv_layers.new(name="UVMap")
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    uvl = bm.loops.layers.uv.active
    mw = ob.matrix_world
    nmat = mw.to_3x3()
    if not keep:
        for f in bm.faces:
            mname = me.materials[f.material_index].name
            tset, mode, tile, _ = SETS[mname]
            n = (nmat @ f.normal).normalized()
            ws = [mw @ lv.vert.co for lv in f.loops]
            for l, p in zip(f.loops, ws):
                if mode == "bottom":
                    u, v = p.y / tile, (p.z + 0.35) / 0.85
                elif mode == "hood":
                    u, v = p.x / 1.24 + 0.5, (p.y + XMID - 1.72) / (L - 1.72)
                elif mode == "face":
                    t = Vector((0, 0, 1)).cross(n); t = t.normalized() if t.length > 1e-6 else Vector((1, 0, 0))
                    b = n.cross(t)
                    us = [q.dot(t) for q in ws]; vs_ = [q.dot(b) for q in ws]
                    u = (p.dot(t) - min(us)) / max(1e-6, max(us) - min(us))
                    v = (p.dot(b) - min(vs_)) / max(1e-6, max(vs_) - min(vs_))
                else:
                    ax = max(range(3), key=lambda i: abs(n[i]))
                    if ax == 0:
                        u, v = p.y / tile, p.z / tile
                    elif ax == 1:
                        u, v = p.x / tile, p.z / tile
                    else:
                        u, v = p.x / tile, p.y / tile
                l[uvl].uv = (u, v)
    bm.to_mesh(me); bm.free()
    if "UV2" not in me.uv_layers:
        me.uv_layers.new(name="UV2")
    me.uv_layers.active = me.uv_layers["UV2"]

tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
print("TOTAL TRIS", tris)

# ============================================================== UV2 + AO bake (small part: whole model every time)
sys.path.insert(0, os.path.join(HERE, ".."))
import bakecache
bakecache.CELL_M = 0.5
CACHE = os.path.join(OUTDIR, "ao_cache")
bakecache.layout_uv2(meshes, AO_SIZE, CACHE, full=True)
for ob in meshes:
    ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]
    ob.data.uv_layers["UVMap"].active_render = True
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.samples = AO_SAMPLES
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for dt in ('OPTIX', 'CUDA', 'HIP'):
        try:
            prefs.compute_device_type = dt
            prefs.get_devices()
            if any(d.type == dt for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == dt
                sc.cycles.device = 'GPU'
                print("bake device", dt)
                break
        except TypeError:
            pass
except Exception as e:
    print("gpu setup", e)
sc.world = sc.world or bpy.data.worlds.new("World")
a = bakecache.bake_ao(meshes, AO, CACHE, distance=0.35, margin=4)
a[:, :3] = 0.3 + 0.7 * a[:, :3]
AO.pixels.foreach_set(a.ravel()); AO.update()
AO.filepath_raw = os.path.join(TEX, "jetski_ao.png"); AO.file_format = 'PNG'; AO.save()
print("AO baked")

# ============================================================== far LOD
copies = []
for n in ("Hull", "Seat", "Pod", "Sponsons"):
    o = bpy.data.objects[n]
    c = o.copy(); c.data = o.data.copy(); c.parent = None
    c.matrix_world = o.matrix_world.copy()
    bpy.context.scene.collection.objects.link(c)
    copies.append(c)
bpy.ops.object.select_all(action='DESELECT')
for c in copies:
    c.select_set(True)
bpy.context.view_layer.objects.active = copies[0]
bpy.ops.object.join()
far = bpy.context.view_layer.objects.active
far.name = "JetSki_Far"; far.data.name = "JetSki_Far"
t0 = sum(len(p.vertices) - 2 for p in far.data.polygons)
dec = far.modifiers.new("dec", 'DECIMATE'); dec.ratio = min(1.0, 1200.0 / max(1, t0))
bpy.ops.object.modifier_apply(modifier="dec")
far.parent = ROOT
print("far tris", sum(len(p.vertices) - 2 for p in far.data.polygons), "from", t0)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUTDIR, "jetski.blend"))
bpy.ops.object.select_all(action='DESELECT')
out = os.path.join(OUTDIR, "jetski.gltf")
bpy.ops.export_scene.gltf(filepath=out, export_format='GLTF_SEPARATE', export_texture_dir='textures', export_yup=True,
                          export_apply=True, export_texcoords=True, export_normals=True, export_tangents=True,
                          export_materials='EXPORT', export_image_format='AUTO', use_selection=False,
                          export_extras=True, export_cameras=False, export_lights=False)
print("EXPORTED", out)
