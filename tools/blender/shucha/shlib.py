# Shared helpers for the China Coast Guard "Shucha II" cutter (hull 1301) build scripts (docs/specs/shucha_design_spec.md);
# adapted from tools/blender/jiangdao/jdlib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
# K scales every athwartships size and position from the refs' 13.4 m beam to the published 15.2 m (spec 9.1;
# Takeru's choice). Shapes of small round fittings are not stretched: only their X positions use kx().
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "Shucha_build"
ROOTNAME = "Shucha"
K = 15.2 / 13.4


def kx(x):
    return x * K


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


# ------------------------------------------------------------------ hull (spec 1 station table)
# y, hb waterline, hb 01 edge, keel z
ST = [
    (-49.0, 5.70, 6.60, -1.0),
    (-45.0, 5.85, 6.60, -1.45),
    (-40.0, 6.00, 6.60, -2.0),
    (-35.0, 6.20, 6.65, -2.8),
    (-30.0, 6.40, 6.70, -3.6),
    (-25.0, 6.60, 6.70, -4.4),
    (-22.0, 6.68, 6.70, -5.0),
    (-17.0, 6.70, 6.70, -5.0),
    (0.0, 6.70, 6.70, -5.0),
    (8.0, 6.60, 6.70, -5.0),
    (15.0, 6.10, 6.50, -5.0),
    (22.0, 5.40, 6.20, -5.0),
    (28.0, 4.50, 5.85, -5.0),
    (32.0, 3.70, 5.50, -5.0),
    (35.6, 2.90, 5.15, -5.0),
    (39.0, 1.90, 4.75, -4.8),
    (42.0, 1.00, 4.10, -3.2),
    (44.6, 0.02, 3.40, 0.0),
    (47.0, 0.02, 2.10, 4.3),
    (49.0, 0.02, 0.05, 7.4),
]
_c = list(zip(*ST))
_HB_WL, _HB_DE, _KEEL = (pchip(_c[0], col) for col in _c[1:4])
Y_STERN, Y_BOW = -49.0, 49.0
STEM_WL = 44.6
MAIN = 3.7          # main deck (boat wells, under the flight deck)
D01 = 6.3           # forecastle / flight deck / centre strip
D02 = 9.0
D03 = 11.7          # bridge deck
D04 = 14.3          # wheelhouse roof
KNUCKLE_Z = 2.5     # stern knuckle (aft of Y -30)
WELL_Y0, WELL_Y1 = -35.7, -17.2     # boat wells (main deck open to the sky)
STRIP = 3.45        # half-width of the centre strip / inboard wall of the wells (spec units)
FD_Y = WELL_Y0      # full-beam flight deck starts here
FD_SLAB = 0.5


def hb_wl(y):
    return kx(float(_HB_WL(y)))


def hb_de(y):
    """Half-breadth of the hull side at the 01 deck edge."""
    return kx(float(_HB_DE(y)))


_DK = [(-49.0, 6.3), (28.0, 6.3), (34.0, 6.45), (40.0, 6.75), (45.0, 7.05), (49.0, 7.4)]
_Z01 = pchip([a for a, b in _DK], [b for a, b in _DK])


def z01(y):
    """01 deck (forecastle / weather deck edge) height."""
    return float(_Z01(y))


SWEEP_Y = -13.9


def deck_z(y):
    """Top of the hull loft: 01 deck forward, a concave quarter-ellipse sweep down (Y -13.9 .. -17.2, spec 1) to the
    main deck in the wells and under the flight deck."""
    if y >= SWEEP_Y:
        return z01(y)
    if y <= WELL_Y1:
        return MAIN
    u = (SWEEP_Y - y) / (SWEEP_Y - WELL_Y1)
    return MAIN + (D01 - MAIN) * (1 - math.sqrt(max(0.0, 1 - (1 - u) ** 2)))


def keel_z(y):
    if y >= STEM_WL:
        return (y - STEM_WL) * 7.4 / (Y_BOW - STEM_WL)                 # straight stem, about 33 deg from vertical
    if y > 40.0:                                                        # forefoot radius about 4 m
        t = (y - 40.0) / (STEM_WL - 40.0)
        return -5.0 * max(0.0, math.cos(t * math.pi / 2)) ** 0.9
    return float(_KEEL(y))


def side_x(y, z):
    """Hull side half-breadth at height z (z >= 0): straight from waterline to the 01 edge; aft of Y -30 vertical
    above the knuckle at Z 2.5 and leaning in about 20 deg below it."""
    w, d = hb_wl(y), hb_de(y)
    if y < -30.0:
        f = min(1.0, (-30.0 - y) / 4.0)
        kn = d
        if z >= KNUCKLE_Z:
            return d
        xs = w + (kn - w) * z / KNUCKLE_Z
        straight = w + (d - w) * z / z01(y)
        return straight + (xs - straight) * f
    zt = z01(y)
    t = min(1.0, max(0.0, z / zt))
    if y > 8.0:                                                         # gentle flare forward: rounded top
        return w + (d - w) * (1 - (1 - t) ** 1.6)
    return w + (d - w) * t


NB = 14
NS = 10


def section(y, deck=None):
    """Half section (x >= 0) from the keel round the bilge to the deck centre, constant point count."""
    zb = keel_z(y)
    dz = deck_z(y) if deck is None else deck
    hw = max(0.05, hb_wl(y))
    pts = []
    if zb < -0.05:
        # bilge: superellipse; flat floor amidships, V aft (deadrise) and forward
        if y > 30:
            p = 2.4 + (1.4 - 2.4) * min(1.0, (y - 30) / 12.0)
        elif y < -22:
            p = 3.2 + (1.6 - 3.2) * min(1.0, (-22 - y) / 20.0)
        else:
            p = 3.2
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            e = 2.0 / float(p)
            pts.append((float(hw) * max(0.0, math.sin(t)) ** e, float(zb) * max(0.0, math.cos(t)) ** e))
        z0, x0 = 0.0, hw
    else:
        for k in range(NB):
            pts.append((0.03 * k / (NB - 1) + 0.001 * k, zb + 0.02 * k / (NB - 1)))
        z0, x0 = zb + 0.02, pts[-1][0]
    for k in range(1, NS + 1):
        z = z0 + (dz - z0) * k / NS
        if zb >= -0.05:                       # stem overhang: flare from the stem line out to the deck edge
            t = min(1.0, max(0.0, (z - z0) / max(0.05, dz - z0)))
            x = x0 + (hb_de(y) - x0) * (1 - (1 - t) ** 1.6)
        else:
            x = side_x(y, z)
        pts.append((max(0.02, x), z))
    hd = pts[-1][0]
    pts.append((hd - 0.05, dz + 0.02))
    pts.append((hd * 0.5, dz + 0.06))
    pts.append((0.0, dz + 0.07))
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


# ------------------------------------------------------------------ fitting helpers shared by the builders
def fine(ob):
    """Mark a small part: post.py renames it Fine_* (hidden beyond 450 m, no sun shadow in game)."""
    import json
    root = bpy.data.objects[ROOTNAME]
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
        part.cyl(p, p + Vector((0, 0, h)), 0.032, m, seg=4, cap0=False)   # sh1 critic: rails vanished
    for frac in tuple(wires) + (1.0,):
        for a, b in zip(seg[:-1], seg[1:]):
            part.cyl(a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac)), 0.02 if frac < 1 else 0.035,
                     m, seg=4, cap0=False, cap1=False)


def spot(name, x, y, z, yaw=0.0, parent=None):
    """Handling empty (+Y = parked / travel heading, yaw clockwise from the bow)."""
    return empty(name, (x, y, z), parent or bpy.data.objects[ROOTNAME], rot=rotm(yaw))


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
    e = empty(name, pivot, bpy.data.objects[ROOTNAME])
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


