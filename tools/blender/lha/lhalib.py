# Shared helpers for the LHA (America class) build scripts (docs/specs/lha_design_spec.md); adapted from tools/blender/type054b/jklib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
# Godot's glTF import turns this into +Y up with the bow toward -Z, the same frame as the LCS 2.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "LHA_build"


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


# ------------------------------------------------------------------ hull definition (spec 2.1)
# y, half-breadth at WL, at Z = 10, at Z = 17, keel z
ST = [
    (-126.5, 15.40, 16.15, 16.15, -1.8),
    (-115.0, 15.90, 16.15, 16.15, -4.0),
    (-100.0, 16.15, 16.15, 16.15, -6.6),
    (-80.0, 16.15, 16.15, 16.15, -7.9),
    (0.0, 16.15, 16.15, 16.15, -7.9),
    (40.0, 15.60, 16.15, 16.15, -7.9),
    (60.0, 14.00, 15.60, 16.15, -7.9),
    (80.0, 11.20, 13.80, 15.80, -7.9),
    (95.0, 8.00, 11.60, 14.80, -7.8),
    (105.0, 5.00, 9.20, 13.40, -7.5),
    (112.0, 2.40, 6.60, 11.60, -6.8),
    (117.0, 0.10, 4.20, 9.60, -5.0),
    (123.0, 0.10, 1.20, 6.40, 0.0),
    (126.5, 0.10, 0.10, 3.00, 0.0),
]
_c = list(zip(*ST))
HB_WL, HB_10, HB_17, _KEEL = (pchip(_c[0], col) for col in _c[1:])
Y_STERN, Y_BOW = -126.5, 126.5
STEM_WL = 117.0
Z_TOP = 19.0            # hull top (inside the flight deck slab, whose underside is Z 18.8)
Z_FD = 20.0             # flight deck top
Z_HD = 10.5             # hangar deck
FD_HW = 18.0            # flight deck half width
Y_FD0, Y_FD1 = -128.5, 128.5   # flight-deck texture span (UVs); the slab itself ends at Y_FD_AFT
Y_FD_AFT, FD_CHAMF = -123.5, 4.5   # stern spec 1.2: deck aft edge trimmed 5 m (staircase stern), 45 deg corners 4.5 m
Z_FAN, Z_GAL, Y_BHD = 14.0, 17.1, -123.0   # stern spec: fantail deck, upper gallery deck, stern bulkhead


def stem_z(y):
    """Height of the stem line forward of the waterline stem (raked about 30 deg)."""
    return max(0.0, (y - STEM_WL) * 17.0 / (126.5 - STEM_WL))


def keel_z(y):
    if y > STEM_WL:
        return stem_z(y)
    if y > 108.0:
        t = (y - 108.0) / (STEM_WL - 108.0)
        return float(_KEEL(108.0)) * (1 - t ** 1.6)
    return float(_KEEL(y))


def side_hb(y, z):
    """Half-breadth of the side shell at station y, height z (smooth through WL, Z 10, Z 17)."""
    f = pchip([0.0, 10.0, 17.0], [float(HB_WL(y)), float(HB_10(y)), float(HB_17(y))])
    if z >= 17.0:
        return float(HB_17(y))
    return max(0.1, float(f(max(0.0, z))))


NB = 12   # points on the bottom curve
NS = 14   # points on the side, waterline (or stem) -> Z 17


def section(y):
    """Half section (x >= 0) from the keel centre round to the hull top centre, constant point count.
    Slab sides amidships; strong flare forward; top at Z_TOP (hidden inside the flight deck slab)."""
    zb = keel_z(y)
    pts = []
    hw = max(0.10, float(HB_WL(y)))
    if zb < -0.05:
        p = 6.0 if -100 < y < 60 else (3.0 if y >= 60 else 4.0)
        if y >= 60:
            p = 6.0 + (2.2 - 6.0) * min(1.0, (y - 60) / 55.0)
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            pts.append((hw * math.sin(t) ** (2.0 / p), zb * math.cos(t) ** (2.0 / p)))
        z0 = 0.0
    else:
        for k in range(NB):
            pts.append((0.10 * k / (NB - 1), zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02
    for k in range(1, NS + 1):
        t = k / NS
        z = z0 + (17.0 - z0) * t
        pts.append((side_hb(y, z), z))
    hb = float(HB_17(y))
    pts.append((hb, Z_TOP))
    pts.append((hb * 0.5, Z_TOP))
    pts.append((0.0, Z_TOP))
    return pts


def hull_hb(y, z):
    if z >= 17.0:
        return float(HB_17(y))
    return side_hb(y, z)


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


def fine(ob):
    """Mark a small part: post.py renames it Fine_* (hidden beyond 450 m, no sun shadow in game)."""
    import json
    root = bpy.data.objects["LHA"]
    lst = json.loads(root.get("fine_parts", "[]"))
    lst.append(ob.name)
    root["fine_parts"] = json.dumps(lst)
    return ob


def frame_from_normal(n, up=Vector((0, 0, 1))):
    n = Vector(n).normalized()
    x = up.cross(n)
    if x.length < 1e-6:
        x = Vector((1, 0, 0))
    x.normalize()
    y = n.cross(x).normalized()
    return x, y, n


def plate(part, c, n, poly, thick, m, up=Vector((0, 0, 1))):
    """Flat panel on a plane (centre c, outward normal n), outline poly in local (u, v) metres."""
    x, y, nn = frame_from_normal(n, up)
    c = Vector(c)
    back = [c + x * u + y * v for u, v in poly]
    front = [p + nn * thick for p in back]
    part.rings([back, front], m)


def round_rect(x0, x1, y0, y1, r, k=4):
    pts = []
    for cx, cy, a0 in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180), (x1 - r, y0 + r, 270)):
        for i in range(k + 1):
            a = math.radians(a0 + 90 * i / k)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def rail(part, pts, h=1.1, spacing=2.0, m="M_Fit", wires=(0.5, 1.0)):
    """Stanchion rail along a polyline (stanchions every `spacing`, round top rail and wires)."""
    seg = []
    for a, b in zip(pts[:-1], pts[1:]):
        a = Vector(a); b = Vector(b)
        n = max(1, int((b - a).length / spacing))
        for k in range(n):
            seg.append(a.lerp(b, k / n))
    seg.append(Vector(pts[-1]))
    for p in seg:
        part.cyl(p, p + Vector((0, 0, h)), 0.025, m, seg=4, cap0=False)
    for frac in wires:
        for a, b in zip(seg[:-1], seg[1:]):
            part.cyl(a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac)), 0.014 if frac < 1 else 0.024,
                     m, seg=4, cap0=False, cap1=False)


# ------------------------------------------------------------------ layout (spec 3, revised from ref4/ref8/ref9 positions)
ELEV_S_Y, ELEV_P_Y = -85.0, -58.0      # elevator platform centres (Y); platforms 13.7 m fore-aft
ELEV_HL = 6.85                         # platform half length
ELEV_X0, ELEV_X1 = 16.4, 31.6          # platform inboard / outboard edge (|X|)
ISL_Y0, ISL_Y1 = -47.0, 41.5           # island footprint (aft end, forward end of the forward weapons house; ref9/ref7 measured)
HANGAR = (-13.0, 13.0, -104.0, 0.0)    # hangar plan x0, x1, y0, y1
HANGAR_Z, HANGAR_TOP, HIGHBAY_TOP, HIGHBAY_Y = 10.5, 16.9, 18.6, -70.0
OPEN_HW, OPEN_TOP = 5.75, 16.9         # side opening half width, head height


# island port-face emblem panel (ref10, Takeru's photo): winged crossed anchors + "BEWARE OF JET BLAST AND ROTORS",
# forward of the island hull number (numeral centred at Y -5.5). Texture tools/blender/lha/emblem_src.png.
EMB_X = 8.47
EMB_Y0, EMB_Y1 = -18.9, -6.9   # forward of (reader's left of) the numeral at station -21.5, clear of SLQ-32; 12 m as on LHA-6
EMB_Z0, EMB_Z1 = 22.8, 28.05   # between the two port pipe runs (22.55, 28.15)
