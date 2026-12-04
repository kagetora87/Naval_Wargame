# Shared helpers for the DDG-51 Flight IIA build scripts (docs/specs/ddg51_design_spec.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
# Godot's glTF import turns this into +Y up with the bow toward -Z, the same frame as the LCS 2.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "DDG51_build"


# ------------------------------------------------------------------ smooth monotone interpolation (no overshoot)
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


# ------------------------------------------------------------------ hull definition (spec section 2)
# y, half-breadth at WL, knuckle z, half-breadth at knuckle, half-breadth at deck edge, main-deck z
ST = [
    (-77.65, 8.05, 2.2, 8.20, 8.30, 3.7),
    (-74.1, 7.40, 2.2, 8.10, 8.50, 3.7),
    (-66.0, 8.10, 2.2, 8.70, 9.10, 3.7),
    (-55.0, 8.60, 2.2, 9.15, 9.60, 3.7),
    (-40.0, 8.90, 3.6, 9.55, 9.95, 6.4),
    (-25.0, 9.00, 4.3, 9.50, 10.05, 6.4),
    (-10.0, 9.00, 4.4, 9.50, 10.05, 6.4),
    (5.0, 8.90, 4.5, 9.40, 10.05, 6.5),
    (20.0, 8.30, 4.8, 8.90, 9.90, 6.8),
    (33.0, 7.00, 5.2, 7.80, 9.30, 7.3),
    (45.0, 5.20, 5.8, 6.20, 8.10, 7.9),
    (55.0, 3.40, 6.4, 4.50, 6.30, 8.5),
    (63.0, 1.70, 7.0, 2.80, 4.30, 9.0),
    (69.5, 0.10, 7.6, 1.20, 2.40, 9.4),
    (74.0, 0.10, 8.6, 0.40, 1.10, 9.65),
    (77.65, 0.10, 9.7, 0.20, 0.25, 9.8),
]
_c = list(zip(*ST))
HB_WL, Z_KN, HB_KN, HB_DE, Z_MAIN = (pchip(_c[0], col) for col in _c[1:])
Y_STEP = -36.0          # flight deck (3.7) aft of here; the step is hidden under the hangar front
Y_STERN, Y_BOW = -77.65, 77.65
STEM_WL = 69.5


def deck_z(y):
    return 3.7 if y < Y_STEP else Z_MAIN(y)


def keel_z(y):
    """Bottom of the section at station y (above water forward of the stem foot)."""
    if y > STEM_WL:
        return (y - STEM_WL) * 9.8 / (Y_BOW - STEM_WL + 0.0)
    if y > 45.0:
        t = (y - 45.0) / (STEM_WL - 45.0)
        return -6.6 * (1 - t ** 2.2)
    if y < -30.0:
        t = min(1.0, (-30.0 - y) / 44.1)
        return -6.6 + 6.1 * t ** 1.6
    return -6.6


def transom_y(z):
    """The raked transom plane: Y of the transom at height z."""
    return -74.1 - (z + 0.5) * (3.55 / 4.2)


NB = 10   # points on the bottom curve
NS = 10   # points on the side above the waterline (incl. knuckle and deck edge)


def section(y, deck=None):
    """Half section (x >= 0) from the keel centre round to the deck centre, constant point count."""
    zb = keel_z(y)
    dz = deck_z(y) if deck is None else deck
    hw = max(0.10, HB_WL(y)); zk = Z_KN(y); hk = HB_KN(y); hd = HB_DE(y)
    zk = min(zk, dz - 0.6)
    pts = []
    # U amidships -> V forward -> flat wide run aft
    p = 3.6 if -30 < y < 30 else (1.8 if y >= 30 else 5.0)
    if zb < -0.05:
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            x = hw * math.sin(t) ** (2.0 / p)
            z = zb * math.cos(t) ** (2.0 / p)
            pts.append((x, z))
        z0 = 0.0
        x0 = hw
    else:  # stem overhang: tiny bottom strip at the stem line
        for k in range(NB):
            pts.append((0.10 * k / (NB - 1) + 0.001 * k, zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02
        x0 = pts[-1][0]
    # side: waterline -> knuckle (straight flare, slight concave), knuckle -> deck edge (steeper flare)
    sharp = 1.0 if y > 20 else max(0.0, (y + 30) / 50.0)       # knuckle crisp forward, fades aft
    if zk <= z0 + 0.2:
        zk = z0 + 0.5 * (dz - z0)
        hk = x0 + 0.5 * (hd - x0)
    nlow = 5
    for k in range(1, nlow + 1):
        t = k / nlow
        xl = x0 + (hk - x0) * t
        # smooth when the knuckle fades: blend toward a single straight flare
        xs = x0 + (hd - x0) * ((z0 + (zk - z0) * t) - z0) / max(0.01, dz - z0)
        pts.append((xl * sharp + xs * (1 - sharp), z0 + (zk - z0) * t))
    nup = NS - nlow
    for k in range(1, nup + 1):
        t = k / nup
        xu = hk + (hd - hk) * t
        z = zk + (dz - zk) * t
        xs = x0 + (hd - x0) * (z - z0) / max(0.01, dz - z0)
        pts.append((xu * sharp + xs * (1 - sharp), z))
    # rounded gunwale and cambered deck to the centreline
    pts.append((hd - 0.18, dz + 0.04))
    pts.append((hd * 0.5, dz + 0.10))
    pts.append((0.0, dz + 0.12))
    return pts


def hull_hb(y, z):
    """Hull half-breadth at station y, height z (linear along the section)."""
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
