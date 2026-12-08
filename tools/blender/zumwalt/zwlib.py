# Shared helpers for the USS Zumwalt (DDG-1000) build scripts (docs/specs/zumwalt_design_spec.md); Blender helpers
# from tools/blender/shucha/shlib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
# Hull (spec 1): wave-piercing tumblehome. Above the chine (Z 0.6) every section is one straight line leaning in 9.3 deg;
# below it a 0.9 m vertical strip (boot-top) and a round bilge to the keel; a bulbous sonar dome under the inverse stem.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "Zumwalt_build"
ROOTNAME = "Zumwalt"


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
Y_STERN, Y_BOW = -92.95, 92.95
STEM_CHINE = 88.4          # stem meets the chine
APEX = 78.0                # deck apex (knife stem top)
CHINE_Z = 0.6
BOOT_Z = -0.3
LEAN = math.tan(math.radians(9.3))
FWD_DECK = 10.7            # foredeck
FLT_DECK = 7.5             # flight deck / hangar floor
STEP_Y = -34.0             # hull top steps down here (hidden inside the hangar block)
HANGAR_FACE = -47.0
KEEL = -8.4
TRANSOM_K = math.tan(math.radians(8.6))

# y, hb chine, hb at Z -4 (None = bulb region / not fitted)
_ST = [(-92.95, 10.8, None), (-75.0, 11.4, None), (-60.0, 11.9, 7.5), (-47.0, 12.2, 10.0), (-30.0, 12.3, 11.1),
       (-10.0, 12.3, 11.2), (0.0, 12.0, 10.8), (14.0, 11.0, 9.5), (20.0, 10.4, 8.9), (30.0, 9.15, 7.6), (40.0, 7.7, 6.2),
       (50.0, 6.15, 4.8), (60.0, 4.55, 3.4), (70.0, 2.95, 2.2), (78.0, 1.65, None), (STEM_CHINE, 0.0, None)]
_HBC = pchip([a for a, b, c in _ST], [b for a, b, c in _ST])
_KL = pchip([-92.95, -75.0, -60.0, -47.0, -30.0, -20.0, 78.0], [BOOT_Z, -2.9, -5.2, -6.6, -7.7, KEEL, KEEL])


def hb_chine(y):
    return max(0.0, float(_HBC(y))) if y < STEM_CHINE else 0.0


def body_keel(y):
    if y <= APEX:
        return float(_KL(y))
    return KEEL + (BOOT_Z - KEEL) * min(1.0, (y - APEX) / (89.0 - APEX)) ** 1.3     # cutwater rises to the stem at the WL


def side_x(y, z):
    """Topside half-breadth at height z (the leaning plane carried up into the deckhouse base and hangar block)."""
    return hb_chine(y) - (z - CHINE_Z) * LEAN


def deck_z(y):
    return FWD_DECK if y > STEP_Y else FLT_DECK


def stem_top(y):
    """Top of the section: the deck, or forward of the apex the knife stem (where the leaning sides meet)."""
    if y <= APEX:
        return deck_z(y)
    if y < STEM_CHINE:
        return min(FWD_DECK, CHINE_Z + hb_chine(y) / LEAN)
    return FWD_DECK * (89.0 - y) / (89.0 - APEX)        # below the waterline the stem runs on, forward and down, into the dome


def transom_y(z):
    return Y_STERN + max(0.0, z - BOOT_Z) * TRANSOM_K


def _fit_p(w, d, target):
    """Superellipse exponent so that the bilge passes through half-breadth target at Z -4."""
    t = (BOOT_Z + 4.0) / d
    if target is None or d < 4.0:
        return 2.2
    r = min(0.985, max(0.3, target / w))
    lo, hi = 0.8, 8.0
    for _ in range(40):
        p = (lo + hi) / 2
        v = (1 - t ** p) ** (1 / p)
        if v < r:
            lo = p
        else:
            hi = p
    return (lo + hi) / 2


_P = pchip([a for a, b, c in _ST if c is not None] + [78.0],
           [_fit_p(b, BOOT_Z - float(_KL(a)), c) for a, b, c in _ST if c is not None] + [1.2])


def bilge_p(y):
    if y < -60.0:                                   # shallow tray aft (spec 1: nearly flat, bilge radius 2.5)
        return 2.2 + 1.8 * min(1.0, (-60.0 - y) / 15.0)
    return max(1.0, float(_P(min(y, 78.0))))


def bulb(y):
    """Sonar dome (half width, half height, centre z) or None."""
    if y < 66.0:
        return None
    g = min(1.0, (y - 66.0) / 12.0); g = g * g * (3 - 2 * g)
    if y > 88.0:
        g *= math.sqrt(max(0.0, 1 - ((y - 88.0) / (Y_BOW - 88.0)) ** 2))
    zc = -5.6 + 0.2 * max(0.0, (y - 88.0) / (Y_BOW - 88.0))
    return 2.3 * g, 2.8 * g, zc


NB = 24     # underwater points (keel .. boot top)
NS = 6      # topside points above the chine


def section(y):
    """Half section (x >= 0) from the keel centre round the bilge, up the boot-top strip and the leaning topside to the
    deck (or knife stem) and in to the centreline. Constant point count; collapsed points sit on top of each other."""
    w = hb_chine(y)
    zk = body_keel(y)
    b = bulb(y)
    zmin = min(zk, (b[2] - b[1]) if b and b[0] > 0.01 else zk)
    zmin = min(zmin, BOOT_Z - 0.02)
    p = bilge_p(y)
    top = stem_top(y)
    zw = min(BOOT_Z, top)                                       # top of the underwater part (the stem, forward of the WL)
    zmin = min(zmin, zw - 0.05)
    pts = []
    for i in range(NB):
        u = i / (NB - 1)
        z = zmin + (zw - zmin) * (1 - math.cos(u * math.pi / 2)) if i < NB - 1 else zw
        # body superellipse from its own keel
        D = BOOT_Z - zk
        if D > 1e-3 and z >= zk:
            t = min(1.0, (BOOT_Z - z) / D)
            xb = w * max(0.0, 1 - t ** p) ** (1 / p)
        else:
            xb = 0.0
        if b and b[0] > 0.01:
            xu = b[0] * math.sqrt(max(0.0, 1 - ((z - b[2]) / b[1]) ** 2)) if abs(z - b[2]) < b[1] else 0.0
            k = 0.9                                              # smooth max: the dome blends up into the cutwater
            h = min(1.0, max(0.0, 0.5 + 0.5 * (xu - xb) / k))
            xb = xb + (xu - xb) * h + k * h * (1 - h) * (1.0 if xb > 0.02 or xu > 0.02 else 0.0)
        pts.append((xb if i > 0 else 0.0, z))
    if top <= BOOT_Z:                                           # all below water: close the cutwater edge
        pts[-1] = (0.01, zw)
        for k in range(1, NS + 2):
            pts.append((0.01, zw + 0.002 * k))
    else:
        pts[-1] = (max(pts[-1][0], w), BOOT_Z)
        zc = min(CHINE_Z, max(BOOT_Z + 0.01, top - 0.01))
        pts.append((w, zc))                                      # boot-top strip, vertical
        for k in range(1, NS + 1):
            z = zc + (max(top, zc + 0.02) - zc) * k / NS
            pts.append((max(0.01, min(w, side_x(y, z))), z))
    pts = [pts[0]] + [(max(0.03, x), z) for x, z in pts[1:]]     # no zero-area faces where the halves meet (knife stem)
    xd = pts[-1][0]
    pts.append((xd * 0.5, pts[-1][1] + 0.04))
    pts.append((0.0, pts[-1][1] + 0.01))
    return pts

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


