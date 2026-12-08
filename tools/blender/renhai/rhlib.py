# Shared helpers for the Type 055 Renhai build scripts (docs/specs/renhai_design_spec.md); adapted from type054b/jklib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "Renhai_build"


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


# ------------------------------------------------------------------ hull definition (spec 2.1)
# y, half-breadth WL, half-breadth knuckle, knuckle z, half-breadth deck edge, keel z
ST = [
    (-88.6, 8.60, 9.45, 2.20, 9.02, -0.50),
    (-84.0, 8.75, 9.55, 2.20, 9.14, -0.90),
    (-78.0, 8.90, 9.68, 2.20, 9.27, -1.50),
    (-70.0, 9.15, 9.80, 2.20, 9.39, -2.50),
    (-63.7, 9.30, 9.90, 2.20, 9.49, -3.20),
    (-52.0, 9.58, 10.08, 2.20, 9.38, -4.40),
    (-39.8, 9.72, 10.17, 2.20, 9.47, -5.30),
    (-30.0, 9.80, 10.20, 2.20, 9.50, -5.70),
    (-15.0, 9.81, 10.20, 2.20, 9.50, -5.90),
    (0.0, 9.81, 10.20, 2.20, 9.50, -5.90),
    (10.0, 9.81, 10.20, 2.20, 9.50, -5.90),
    (18.3, 9.81, 10.20, 2.20, 9.47, -5.90),
    (22.2, 9.20, 9.69, 2.51, 9.46, -5.90),
    (30.0, 8.60, 9.44, 3.12, 9.24, -5.90),
    (40.0, 7.26, 9.00, 3.91, 8.82, -5.90),
    (50.0, 5.45, 8.39, 4.70, 8.24, -5.90),
    (60.0, 2.94, 7.55, 5.49, 7.42, -5.80),
    (70.0, 0.78, 6.05, 6.28, 5.95, -5.20),
    (77.5, 0.00, 4.45, 6.87, 4.37, 0.00),
    (80.0, 0.00, 3.85, 7.07, 3.78, 1.72),
    (85.0, 0.00, 2.30, 7.46, 2.24, 5.16),
    (88.0, 0.00, 1.15, 7.70, 1.10, 7.22),
    (90.0, 0.00, 0.22, 8.10, 0.20, 8.50),
]
_c = list(zip(*ST))
HB_WL, HB_KN, Z_KN, HB_DE, _KEEL = (pchip(_c[0], col) for col in _c[1:])
# deck z: flight deck 4.8 aft (and the hangar floor), stepping up to the 6.6 main deck inside the aft block (Y -45..-44)
_DK = [(-90.0, 4.8), (-45.0, 4.8), (-44.0, 6.6), (10.0, 6.6), (18.3, 6.8), (22.2, 6.9), (30.0, 7.0), (40.0, 7.3),
       (50.0, 7.6), (60.0, 7.9), (70.0, 8.2), (77.5, 8.39), (80.0, 8.45), (85.0, 8.53), (88.0, 8.58), (90.0, 8.6)]
Z_DECK = pchip([a for a, b in _DK], [b for a, b in _DK])
Y_STERN, Y_BOW = -90.0, 90.0
STEM_WL = 77.5
LEAN = 9.0              # flush side wall above the knuckle leans inboard 9 deg
TL = math.tan(math.radians(LEAN))


def deck_z(y):
    return float(Z_DECK(y))


def keel_z(y):
    if y >= STEM_WL:
        return (y - STEM_WL) * 8.6 / (Y_BOW - STEM_WL)     # straight raked stem, 55.5 deg from vertical
    if y > 66.0:                                            # forefoot rounds up into the stem (the bulb sits below)
        t = (y - 66.0) / (STEM_WL - 66.0)
        return -5.4 * (1 - t ** 1.6)
    return float(_KEEL(y))


def transom_y(z):
    """Transom plane raked 16 deg: Y -88.6 at the waterline, -90.0 at the flight deck (Z 4.8)."""
    return -88.6 - 1.4 * max(-0.5, z) / 4.8


def wall_x(y, z):
    """Outer face of the flush side (hull above the knuckle and the superstructure wall carried on up)."""
    return float(HB_DE(y)) - 0.004 - TL * (z - deck_z(y))


NB = 12   # bottom curve points
NS = 8    # flare points, waterline -> knuckle


def section(y, deck=None):
    """Half section (x >= 0) from the keel round to the deck centre, constant point count. Hard knuckle, flare below,
    plating leaning inboard above it up to the deck edge (spec 2.2)."""
    zb = keel_z(y)
    dz = deck_z(y) if deck is None else deck
    hw = max(0.06, float(HB_WL(y))); hk = float(HB_KN(y)); zk = float(Z_KN(y)); hd = float(HB_DE(y))
    zk = min(zk, dz - 0.3)
    pts = []
    # bottom fullness: U amidships, deep V forward, flat and wide aft
    if y > 20:
        p = 3.2 + (1.5 - 3.2) * min(1.0, (y - 20) / 48.0)
    elif y < -45:
        p = 3.2 + (5.0 - 3.2) * min(1.0, (-45 - y) / 40.0)
    else:
        p = 3.2
    if zb < -0.05:
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            pts.append((hw * math.sin(t) ** (2.0 / p), zb * math.cos(t) ** (2.0 / p)))
        z0 = 0.0; x0 = hw
    else:   # stem overhang: a thin strip on the stem line
        for k in range(NB):
            pts.append((0.06 * k / (NB - 1) + 0.001 * k, zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02; x0 = pts[-1][0]
    if z0 >= zk - 0.05:                                     # stem head: knuckle at or under the stem line
        zk = z0 + 0.06
    conc = 0.0 if y < 45 else min(1.0, (y - 45) / 20.0) * 0.30      # slightly concave flare forward
    for k in range(1, NS + 1):
        t = k / NS
        z = z0 + (zk - z0) * t
        x = x0 + (hk - x0) * (t + conc * (t ** 2 - t))
        pts.append((x, z))
    # above the knuckle: straight plating leaning inboard to the deck edge, then the cambered deck
    pts.append((hk + (hd - hk) * 0.5, zk + (dz - zk) * 0.5))
    pts.append((hd, dz))
    pts.append((hd - 0.05, dz + 0.02))
    pts.append((hd * 0.5, dz + 0.09))
    pts.append((0.0, dz + 0.11))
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

    def lathe(self, prof, c, m, seg=24, axis='Z', smooth=True, yaw=0.0, pitch=0.0):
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
        vr = self.rings(rings, m, closed=True, cap0=prof[0][0] > 0, cap1=prof[-1][0] > 0, smooth=smooth)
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
