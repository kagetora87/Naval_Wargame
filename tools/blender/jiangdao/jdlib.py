# Shared helpers for the Type 056A Jiangdao II build scripts (docs/specs/jiangdao_design_spec.md); adapted from luyang3/lylib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "Jiangdao_build"


def pchip(xs, ys):
    xs = np.asarray(xs, float); ys = np.asarray(ys, float)
    h = np.diff(xs); d = np.diff(ys) / h
    m = np.zeros_like(ys)
    for i in range(1, len(xs) - 1):
        if d[i - 1] * d[i] <= 0:
            m[i] = 0.0
        else:
            w1 = 2 * h[i] + h[i - 1]; w2 = h[i] + 2 * h[i - 1]
            m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])
    m[0] = d[0]; m[-1] = d[-1]

    def f(x):
        x = float(np.clip(x, xs[0], xs[-1]))
        i = int(np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2))
        t = (x - xs[i]) / h[i]
        t2, t3 = t * t, t * t * t
        return ((2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h[i] * m[i]
                + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h[i] * m[i + 1])
    return f


# ------------------------------------------------------------------ hull definition (spec 1, docs/specs/jiangdao_design_spec.md)
# y, half-breadth WL, half-breadth knuckle, knuckle z, keel z (centreline, appendages excluded)
ST = [
    (-44.5, 4.60, 5.10, 2.80, -1.05),
    (-40.0, 4.75, 5.20, 2.80, -1.40),
    (-35.0, 4.90, 5.30, 2.85, -2.00),
    (-30.0, 5.05, 5.40, 2.90, -2.60),
    (-26.0, 5.10, 5.45, 2.90, -3.10),
    (-22.5, 5.15, 5.50, 2.90, -3.40),
    (-15.0, 5.20, 5.55, 3.00, -3.80),
    (-9.0, 5.20, 5.55, 3.00, -4.00),
    (0.0, 5.15, 5.55, 3.10, -4.00),
    (5.0, 5.00, 5.50, 3.20, -4.00),
    (10.0, 4.70, 5.35, 3.30, -4.00),
    (15.0, 4.25, 5.05, 3.40, -4.00),
    (20.0, 3.65, 4.60, 3.55, -4.00),
    (23.0, 3.25, 4.25, 3.65, -4.00),
    (27.0, 2.65, 3.75, 3.80, -4.00),
    (32.0, 1.85, 2.95, 4.00, -4.00),
    (36.0, 1.20, 2.20, 4.20, -4.00),
    (40.0, 0.50, 1.30, 4.40, -3.90),
    (43.0, 0.05, 0.55, 4.55, -2.0),
    (44.4, 0.00, 0.06, 4.60, 4.5),
]
_c = list(zip(*ST))
HB_WL, HB_KN, Z_KN, _KEEL = (pchip(_c[0], col) for col in _c[1:5])
FLIGHT_DECK = 5.3      # flight deck (Y -44.5 .. -22.5, carried on under the aft deckhouse)
WELL_DECK = 6.0        # missile well amidships (Y -11 .. +13)
BRIDGE_DECK = 7.3      # top of the lower forward deckhouse and of the well side
AFT_ROOF = 8.4         # aft deckhouse roof
# hull deck z: flight deck aft, step up to the well deck inside the aft deckhouse, down to the forecastle inside the
# lower forward deckhouse, sheer up to 4.6 at the stem (spec 1)
_DK = [(-44.5, 5.3), (-12.2, 5.3), (-11.2, 6.0), (12.8, 6.0), (13.8, 3.8), (27.0, 3.85), (32.0, 4.0), (36.0, 4.2),
       (40.0, 4.4), (44.5, 4.6)]
Z_DECK = pchip([a for a, b in _DK], [b for a, b in _DK])
Y_STERN, Y_BOW = -44.5, 44.4
STEM_WL = 41.5
LEAN = 9.0              # flush side above the knuckle leans inboard 9 deg, carried up into every deckhouse side
TL = math.tan(math.radians(LEAN))
UPPER_DECK = WELL_DECK


def deck_z(y):
    return float(Z_DECK(y))


def keel_z(y):
    if y >= STEM_WL:
        return (y - STEM_WL) * 4.6 / (Y_BOW + 0.1 - STEM_WL)   # straight raked stem (about 33 deg from vertical)
    if y > 35.0:                                               # forefoot rounds up into the stem (the bulb sits below)
        t = (y - 35.0) / (STEM_WL - 35.0)
        return -4.0 * (1 - t ** 1.8)
    return float(_KEEL(y))


def transom_y(z):
    """Near-vertical transom, 3 deg rake: Y -44.4 at the immersed bottom, -44.5 at the flight deck."""
    return -44.5 + 0.1 * (5.3 - max(-1.05, z)) / 6.35


def _wall_aft(y, z):
    return float(HB_KN(y)) - TL * (z - float(Z_KN(y)))


def hb_de(y):
    """Deck edge half-breadth: the leaning side above the knuckle, at the hull deck."""
    return _wall_aft(y, deck_z(y))


def wall_x(y, z):
    """Outer face of the flush side (hull above the knuckle and the walls carried on up from it)."""
    return _wall_aft(y, z) - 0.004


NB = 12   # bottom curve points
NS = 8    # flare points, waterline -> knuckle


def section(y, deck=None):
    """Half section (x >= 0) from the keel round to the deck centre, constant point count. Hard knuckle, 13 deg flare
    below, plating leaning 9 deg inboard above it up to the deck edge."""
    zb = keel_z(y)
    dz = deck_z(y) if deck is None else deck
    hw = max(0.06, float(HB_WL(y))); hk = float(HB_KN(y)); zk = float(Z_KN(y))
    zk = min(zk, dz - 0.12)
    hd = _wall_aft(y, dz) if dz > zk + 0.13 else hk - 0.02
    pts = []
    if y > 8:
        p = 2.6 + (1.5 - 2.6) * min(1.0, (y - 8) / 30.0)
    elif y < -22:
        p = 2.6 + (4.5 - 2.6) * min(1.0, (-22 - y) / 22.5)
    else:
        p = 2.6
    if zb < -0.05:
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            pts.append((hw * math.sin(t) ** (2.0 / p), zb * math.cos(t) ** (2.0 / p)))
        z0 = 0.0; x0 = hw
    else:   # stem overhang: a thin strip on the stem line
        for k in range(NB):
            pts.append((0.04 * k / (NB - 1) + 0.001 * k, zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02; x0 = pts[-1][0]
    if z0 >= zk - 0.05:
        zk = z0 + 0.06
    if hk < x0 + 0.02:
        hk = x0 + 0.02
    conc = 0.0 if y < 25 else min(1.0, (y - 25) / 15.0) * 0.25      # slightly concave flare forward
    for k in range(1, NS + 1):
        t = k / NS
        z = z0 + (zk - z0) * t
        x = x0 + (hk - x0) * (t + conc * (t ** 2 - t))
        pts.append((x, z))
    hd = max(hd, 0.02)
    pts.append((hk + (hd - hk) * 0.5, zk + (dz - zk) * 0.5))
    pts.append((hd, dz))
    pts.append((hd - 0.05, dz + 0.02))
    pts.append((hd * 0.5, dz + 0.07))
    pts.append((0.0, dz + 0.08))
    return pts


def hull_hb(y, z):
    s = section(y)
    for (x0, z0), (x1, z1) in zip(s[:-1], s[1:]):
        if z0 <= z <= z1 and z1 > z0:
            return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    return s[-4][0]


# ------------------------------------------------------------------ Blender helpers
def coll(name=COLL):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(c)
    return c


def clear(name):
    o = bpy.data.objects.get(name)
    if o:
        for ch in list(o.children):
            clear(ch.name)
        me = o.data if o.type == 'MESH' else None
        bpy.data.objects.remove(o, do_unlink=True)
        if me and me.users == 0:
            bpy.data.meshes.remove(me)


def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
    return m


def rotm(yaw=0.0, pitch=0.0, roll=0.0):
    """yaw: clockwise from above (deg, 0 = bow); pitch: nose up about X; roll about Y. Applied roll, pitch, yaw."""
    return (Matrix.Rotation(math.radians(-yaw), 3, 'Z') @ Matrix.Rotation(math.radians(pitch), 3, 'X')
            @ Matrix.Rotation(math.radians(roll), 3, 'Y'))


class Part:
    """Accumulates closed, shaped geometry with per-face material names, then becomes one object."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.mats = []

    def _mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def v(self, p):
        return self.bm.verts.new(Vector(p))

    def face(self, pts, m, smooth=False):
        f = self.bm.faces.new([self.v(p) for p in pts])
        f.material_index = self._mi(m); f.smooth = smooth
        return f

    def rings(self, rings, m, closed=True, cap0=True, cap1=True, smooth=False):
        """Loft through rings (lists of 3D points, equal counts)."""
        vr = [[self.v(p) for p in r] for r in rings]
        n = len(vr[0]); mi = self._mi(m)
        rng = range(n) if closed else range(n - 1)
        for a, b in zip(vr[:-1], vr[1:]):
            for i in rng:
                j = (i + 1) % n
                f = self.bm.faces.new((a[i], a[j], b[j], b[i]))
                f.material_index = mi; f.smooth = smooth
        if closed and cap0:
            f = self.bm.faces.new(list(reversed(vr[0]))); f.material_index = mi
        if closed and cap1:
            f = self.bm.faces.new(vr[-1]); f.material_index = mi
        return vr

    def box(self, c, s, m, yaw=0.0, pitch=0.0, roll=0.0, bevel=0.0, taper=(1.0, 1.0)):
        """Oriented block, size s = (sx, sy, sz); bevel > 0 chamfers the 4 edges running along Y;
        taper scales the top (+Z) face in x, y."""
        sx, sy, sz = s[0] / 2, s[1] / 2, s[2] / 2
        R = rotm(yaw, pitch, roll); c = Vector(c)
        if bevel > 0:
            b = min(bevel, sx * 0.9, sz * 0.9)
            ring = [(-sx + b, -sz), (sx - b, -sz), (sx, -sz + b), (sx, sz - b), (sx - b, sz), (-sx + b, sz), (-sx, sz - b), (-sx, -sz + b)]
        else:
            ring = [(-sx, -sz), (sx, -sz), (sx, sz), (-sx, sz)]
        tx, ty = taper

        def pt(x, y, z):
            k = (z + sz) / (2 * sz) if sz > 0 else 0
            sxk = 1 + (tx - 1) * k; syk = 1 + (ty - 1) * k
            return c + R @ Vector((x * sxk, y * syk, z))
        self.rings([[pt(x, -sy, z) for x, z in ring], [pt(x, sy, z) for x, z in ring]], m)

    def prism(self, poly, z0, z1, m, lean=0.0, smooth=False):
        """Vertical prism from a convex plan polygon (CCW from above), top inset by tan(lean) * height."""
        top = offset_poly(poly, math.tan(math.radians(lean)) * (z1 - z0))
        self.rings([[(x, y, z0) for x, y in poly], [(x, y, z1) for x, y in top]], m, smooth=smooth)

    def cyl(self, p0, p1, r0, m, r1=None, seg=16, smooth=True, cap0=True, cap1=True):
        r1 = r0 if r1 is None else r1
        p0, p1 = Vector(p0), Vector(p1)
        axis = (p1 - p0).normalized()
        a = axis.orthogonal().normalized(); b = axis.cross(a).normalized()
        ring0 = [p0 + (a * math.cos(2 * math.pi * i / seg) + b * math.sin(2 * math.pi * i / seg)) * r0 for i in range(seg)]
        ring1 = [p1 + (a * math.cos(2 * math.pi * i / seg) + b * math.sin(2 * math.pi * i / seg)) * r1 for i in range(seg)]
        vr = self.rings([ring0, ring1], m, closed=True, cap0=False, cap1=False, smooth=smooth)
        mi = self._mi(m)
        if cap0 and r0 > 0:
            f = self.bm.faces.new(list(reversed(vr[0]))); f.material_index = mi
        if cap1 and r1 > 0:
            f = self.bm.faces.new(vr[1]); f.material_index = mi

    def lathe(self, prof, c, m, seg=24, axis='Z', smooth=True, yaw=0.0, pitch=0.0, caps=True):
        """Surface of revolution: prof = [(r, h)] from bottom to top; open ends at r = 0 collapse to a pole."""
        R = rotm(yaw, pitch); c = Vector(c)
        rings = []
        for r, h in prof:
            ring = []
            for i in range(seg):
                t = 2 * math.pi * i / seg
                p = Vector((r * math.cos(t), r * math.sin(t), h)) if axis == 'Z' else Vector((r * math.cos(t), h, r * math.sin(t)))
                ring.append(c + R @ p)
            rings.append(ring)
        vr = self.rings(rings, m, closed=True, cap0=caps and prof[0][0] > 0, cap1=caps and prof[-1][0] > 0, smooth=smooth)
        return vr

    def tube(self, pts, r, m, seg=6):
        for a, b in zip(pts[:-1], pts[1:]):
            self.cyl(a, b, r, m, seg=seg, cap0=False, cap1=False)

    def dome(self, c, r, h, m, seg=24, rings=7, skirt=0.0):
        """Radome: short cylinder skirt (height skirt) under a half-ellipsoid of height h."""
        prof = [(r, -skirt)] if skirt > 0 else []
        for k in range(rings + 1):
            a = (math.pi / 2) * k / rings
            prof.append((r * math.cos(a) if k < rings else 0.0, h * math.sin(a)))
        self.lathe(prof, c, m, seg=seg)

    def build(self, parent=None, pivot=(0, 0, 0), weld=0.0, recalc=True):
        clear(self.name)
        bm = self.bm
        if weld > 0:
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld)
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        piv = Vector(pivot)
        bmesh.ops.translate(bm, verts=bm.verts, vec=-piv)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        for mname in self.mats:
            me.materials.append(mat(mname))
        ob = bpy.data.objects.new(self.name, me)
        coll().objects.link(ob)
        if parent is not None:
            ob.parent = parent
            ob.location = piv - parent.matrix_world.translation
        else:
            ob.location = piv
        bpy.context.view_layer.update()
        return ob


def empty(name, pivot, parent=None, rot=None):
    clear(name)
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.5
    coll().objects.link(e)
    piv = Vector(pivot)
    if parent is not None:
        e.parent = parent
        e.location = piv - parent.matrix_world.translation
    else:
        e.location = piv
    if rot is not None:
        e.rotation_mode = 'QUATERNION'
        e.rotation_quaternion = rot.to_quaternion()
    bpy.context.view_layer.update()
    return e


def offset_poly(poly, d):
    """Inset a convex CCW polygon by d (edge-parallel offset)."""
    if abs(d) < 1e-9:
        return list(poly)
    n = len(poly); out = []
    for i in range(n):
        p0 = Vector(poly[i - 1]); p1 = Vector(poly[i]); p2 = Vector(poly[(i + 1) % n])
        e0 = (p1 - p0).normalized(); e1 = (p2 - p1).normalized()
        n0 = Vector((-e0.y, e0.x)); n1 = Vector((-e1.y, e1.x))      # inward normals for CCW
        a0 = p0 + n0 * d; a1 = p1 + n1 * d
        den = e0.x * e1.y - e0.y * e1.x
        if abs(den) < 1e-9:
            out.append(tuple(p1 + n0 * d)); continue
        t = ((a1.x - a0.x) * e1.y - (a1.y - a0.y) * e1.x) / den
        out.append(tuple(a0 + e0 * t))
    return out


def yloft(part, stations, m, lean=10.0, smooth=False):
    """Deckhouse block lofted along Y. stations = [(y, x_in, x_out, z0, z1)] per side are built as one closed
    mesh: x_out is the base half-width (outer walls lean inboard by `lean`), x_in < 0 means symmetric
    (full width), x_in >= 0 builds the starboard half only from the vertical wall at x_in (mirror with -1)."""
    tl = math.tan(math.radians(lean))
    rings = []
    for y, xin, xout, z0, z1 in stations:
        xt = max(0.05, xout - tl * (z1 - z0))
        if xin < 0:
            rings.append([(-xout, y, z0), (xout, y, z0), (xt, y, z1), (-xt, y, z1)])
        else:
            rings.append([(xin, y, z0), (xout, y, z0), (xt, y, z1), (xin, y, z1)])
    return part.rings(rings, m, smooth=smooth)


def mirror_x(pts):
    return [(-x, y, z) for x, y, z in pts]


# ------------------------------------------------------------------ layout constants shared by the builders
BULKHEAD = -22.5                                                     # aft face of the aft deckhouse (faces the flight deck)
AFT_FRONT = -8.5                                                     # forward face of the aft deckhouse (in the well)
TORP_BAY = dict(x0=1.5, x1=4.55, y0=BULKHEAD + 0.15, y1=-17.0, z0=FLIGHT_DECK, z1=8.1)   # one bay each side (spec 5)
TDOOR = dict(x0=1.8, x1=4.2, z0=FLIGHT_DECK + 0.05, z1=7.75)                             # roll-up shutter in the bulkhead
TPORT = dict(y0=-21.3, y1=-19.7, z0=5.6, z1=7.4)                                         # top-hinged hull-side flap
TUBE = dict(x=2.9, y=-20.5, z=6.5)
BOATBAY = dict(y0=-36.0, y1=-29.7, z0=2.95, z1=4.85)                                     # white roller shutter, fixed
PILOT_ROOF = 9.9


# ------------------------------------------------------------------ fitting helpers shared by the builders
def fine(ob):
    """Mark a small part: post.py renames it Fine_* (hidden beyond 450 m, no sun shadow in game)."""
    import json
    root = bpy.data.objects["Jiangdao"]
    lst = json.loads(root.get("fine_parts", "[]"))
    lst.append(ob.name)
    root["fine_parts"] = json.dumps(lst)
    ob["fine"] = 1
    return ob


def frame_from_normal(n, up=Vector((0, 0, 1))):
    n = Vector(n).normalized()
    x = Vector(up).cross(n)
    if x.length < 1e-6:
        x = Vector((1, 0, 0))
    x.normalize()
    y = n.cross(x).normalized()
    return x, y, n


def plate(part, c, n, poly, thick, m, up=Vector((0, 0, 1))):
    x, y, nn = frame_from_normal(n, up)
    c = Vector(c)
    back = [c + x * u + y * v for u, v in poly]
    front = [p + nn * thick for p in back]
    part.rings([back, front], m)


def sq(w, h=None):
    h = w if h is None else h
    return [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]


def round_rect(x0, x1, y0, y1, r, k=4):
    pts = []
    for cx, cy, a0 in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180), (x1 - r, y0 + r, 270)):
        for i in range(k + 1):
            a = math.radians(a0 + 90 * i / k)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def rail(part, pts, h=1.1, spacing=2.0, m="M_Fit", wires=(0.36, 0.68)):
    """Stanchion rail along a polyline (stanchions every `spacing`, top rail and wires)."""
    seg = []
    for a, b in zip(pts[:-1], pts[1:]):
        a = Vector(a); b = Vector(b)
        n = max(1, int((b - a).length / spacing))
        for k in range(n):
            seg.append(a.lerp(b, k / n))
    seg.append(Vector(pts[-1]))
    for p in seg:
        part.cyl(p, p + Vector((0, 0, h)), 0.025, m, seg=4, cap0=False)
    for frac in tuple(wires) + (1.0,):
        for a, b in zip(seg[:-1], seg[1:]):
            part.cyl(a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac)), 0.014 if frac < 1 else 0.022,
                     m, seg=4, cap0=False, cap1=False)


def spot(name, x, y, z, yaw=0.0, parent=None):
    """Handling empty (+Y = parked / travel heading, yaw clockwise from the bow)."""
    return empty(name, (x, y, z), parent or bpy.data.objects["Jiangdao"], rot=rotm(yaw))


def lane(name, pts):
    """Polyline of empties Lane_<name>_1..n, each turned toward the next point."""
    for i, (x, y, z) in enumerate(pts):
        if i + 1 < len(pts):
            dx, dy = pts[i + 1][0] - x, pts[i + 1][1] - y
        else:
            dx, dy = x - pts[i - 1][0], y - pts[i - 1][1]
        spot("%s_%d" % (name, i + 1), x, y, z, yaw=math.degrees(math.atan2(dx, dy)))


def cover(name, pivot, yaw, open_deg, **extras):
    """Hinged part X_Cover_*: turns about its local X by open_deg (ModelRig); extras win0/win1/rate as custom props."""
    e = empty(name, pivot, bpy.data.objects["Jiangdao"])
    e.rotation_mode = 'XYZ'
    e.rotation_euler = (0, 0, math.radians(yaw))
    e["open_deg"] = float(open_deg)
    for k, v in extras.items():
        e[k] = float(v)
    bpy.context.view_layer.update()
    return e


def under(ob, e):
    """Re-parent a world-placed object under empty e, keeping its world transform."""
    mw = ob.matrix_world.copy()
    ob.parent = e
    ob.matrix_world = mw
    return ob


# ------------------------------------------------------------------ lower forward deckhouse front (spec 2, block A), shared
T32 = math.tan(math.radians(32.0))
T40 = math.tan(math.radians(40.0))
A_BASE, A_FRONT0, A_CX = 3.7, 24.6, 1.6


def a_front_y(z):
    """Centre facet of the lower forward deckhouse front: 24.6 at the base, sloping back 32 deg."""
    return A_FRONT0 - T32 * (z - A_BASE)


def a_side_end(z):
    """(x, y) where the corner facet (40 deg in plan from athwartships) meets the flush side at height z."""
    yf = a_front_y(z)
    y = yf - 2.0
    for _ in range(16):
        y = yf - (wall_x(y, z) - A_CX) * T40
    return wall_x(y, z), y

# funnel: one continuous truncated pyramid from the well deck to the lip (critic 1, ref4/8/12); black paint above FUN_BLACK
FUN_TOP, FUN_BLACK, FUN_Z0 = 13.8, 10.6, WELL_DECK - 0.05
FUN_B, FUN_T = (-8.6, 0.25, 3.1), (-5.9, -0.6, 1.9)     # (y aft, y fwd, half width) at base / lip


def funnel_rect(z):
    t = (z - FUN_Z0) / (FUN_TOP - FUN_Z0)
    return tuple(a + (b - a) * t for a, b in zip(FUN_B, FUN_T))


def funnel_normals():
    """outward normals (side +x, aft -y, front +y) of the funnel faces"""
    H = FUN_TOP - FUN_Z0
    from mathutils import Vector as V
    return (V((H, 0, FUN_B[2] - FUN_T[2])).normalized(), V((0, -H, FUN_T[0] - FUN_B[0])).normalized(),
            V((0, H, FUN_B[1] - FUN_T[1])).normalized())
