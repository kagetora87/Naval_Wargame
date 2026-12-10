# Shared helpers for the Sansha maritime militia fishing vessel (FT-18 type, Qiong San Sha Yu 00310) build scripts
# (docs/specs/maritime_militia_design_spec.md); helpers adapted from tools/blender/shucha/shlib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline, origin amidships.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "Militia_build"
ROOTNAME = "Militia"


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


def smooth01(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------------ hull (spec 1 station table)
# y, hb at the top of the bilge curve (waterline amidships), hb at the shell top / deck edge, keel / profile z
ST = [
    (-28.5, 3.20, 3.60, 0.50),
    (-27.0, 3.50, 3.85, -0.05),
    (-26.0, 3.70, 4.00, -0.50),
    (-22.0, 4.00, 4.35, -1.90),
    (-18.0, 4.25, 4.50, -3.20),
    (-12.0, 4.40, 4.50, -3.60),
    (-6.0, 4.45, 4.50, -3.60),
    (0.0, 4.45, 4.50, -3.60),
    (6.0, 4.35, 4.50, -3.60),
    (11.0, 3.95, 4.40, -3.60),
    (14.7, 3.40, 4.20, -3.60),
    (18.0, 2.60, 3.75, -3.50),
    (21.0, 1.70, 3.10, -2.30),
    (23.5, 0.05, 2.40, 0.00),
    (26.0, 0.05, 1.50, 2.50),
    (28.5, 0.05, 0.25, 5.00),
]
_c = list(zip(*ST))
_HB_LO, _HB_DE, _KEEL = (pchip(_c[0], col) for col in _c[1:4])
Y_STERN, Y_BOW = -28.5, 28.5
STEM_WL = 23.5
WELL = 1.3            # well deck
HOUSE_Y0, HOUSE_Y1 = -25.0, -5.0     # main deckhouse A (full breadth, sides flush with the shell)
BREAK_Y = 14.7        # forecastle break
BLUE_TOP = 2.2        # bulwark top / blue paint line along the house


def hb_lo(y):
    return float(_HB_LO(y))


def hb_de(y):
    return float(_HB_DE(y))


def fcsle_z(y):
    """Forecastle deck height: 4.0 at the break, sheer to 5.0 at the stem head."""
    t = max(0.0, (y - BREAK_Y) / (Y_BOW - BREAK_Y))
    return 4.0 + 1.0 * t ** 1.6


def deck_z(y):
    """Top of the hull loft inboard of the bulwark."""
    if y < -25.25:                       # aft mooring deck
        return 1.70 - 0.1 * (y - Y_STERN) / 3.25
    if y < -24.95:
        return 1.6 + (BLUE_TOP - 1.6) * smooth01((y + 25.25) / 0.3)
    if y < -5.3:                         # under the deckhouse: the hull ends at the blue line
        return BLUE_TOP
    if y < -5.05:
        return BLUE_TOP + (WELL - BLUE_TOP) * smooth01((y + 5.3) / 0.25)
    if y < 14.55:
        return WELL + 0.05 * max(0.0, y - 10.0) / 4.55
    if y < 14.65:                         # vertical break bulkhead up to the forecastle
        return WELL + 0.05 + (fcsle_z(14.65) - WELL - 0.05) * (y - 14.55) / 0.1
    return fcsle_z(y)


def shell_z(y):
    """Top of the side plating: bulwark top, blue line along the house, forecastle deck edge (open rails)."""
    if y < -25.25:
        return deck_z(y) + 1.0
    if y < -24.95:
        return 2.65 + (BLUE_TOP - 2.65) * smooth01((y + 25.25) / 0.3)
    if y < 13.6:
        return BLUE_TOP + 0.1 * max(0.0, y - 11.0) / 2.6
    if y < 14.8:                          # bulwark top sweeps up to the forecastle edge (S-curve)
        return BLUE_TOP + 0.1 + (fcsle_z(14.8) + 0.05 - BLUE_TOP - 0.1) * smooth01((y - 13.6) / 1.2)
    return fcsle_z(y) + 0.05


def keel_z(y):
    if y >= STEM_WL:
        return (y - STEM_WL) * 5.0 / (Y_BOW - STEM_WL)                 # straight stem, 45 deg
    if y > 19.0:                                                        # forefoot
        t = (y - 19.0) / (STEM_WL - 19.0)
        return -3.6 * max(0.0, math.cos(t * math.pi / 2)) ** 0.85
    return float(_KEEL(y))


def bilge_top_z(y):
    """z where the bottom curve meets the side: the waterline, but above it at the raised stern."""
    return max(0.0, keel_z(y) + 0.4) if y < -24.0 else 0.0


def side_x(y, z):
    """Hull side half-breadth at height z, from the bilge top up to the shell top."""
    w, d = hb_lo(y), hb_de(y)
    z0, z1 = bilge_top_z(y), shell_z(y)
    t = min(1.0, max(0.0, (z - z0) / max(0.05, z1 - z0)))
    if y > 6.0:                                                         # flare forward: rounded top
        k = min(1.0, (y - 6.0) / 8.0)
        return w + (d - w) * ((1 - k) * t + k * (1 - (1 - t) ** 1.7))
    return w + (d - w) * t


NB = 8
NS = 6
BW = 0.12             # bulwark thickness


def section(y):
    """Half section (x >= 0): keel round the bilge, up the side to the shell top, inboard over the bulwark cap, down its
    inner face to the deck, deck centre. Constant point count."""
    zb = keel_z(y)
    zt = shell_z(y)
    dz = deck_z(y)
    pts = []
    if zb < -0.05 or y < 0:
        hw = max(0.05, hb_lo(y)); zw = bilge_top_z(y)
        if y > 12:
            p = 3.4 + (1.6 - 3.4) * min(1.0, (y - 12) / 9.0)
        elif y < -12:
            p = 3.4 + (2.3 - 3.4) * min(1.0, (-12 - y) / 12.0)
        else:
            p = 3.4
        e = 2.0 / p
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            pts.append((hw * max(0.0, math.sin(t)) ** e, zw + (zb - zw) * max(0.0, math.cos(t)) ** e))
        z0 = zw
    else:                                 # stem above water: thin stem bar
        for k in range(NB):
            pts.append((0.1 * k / (NB - 1), zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02
    for k in range(1, NS + 1):
        z = z0 + (zt - z0) * k / NS
        if zb >= -0.05 and y > 0:
            t = (z - z0) / max(0.05, zt - z0)
            x = pts[NB - 1][0] + (hb_de(y) - pts[NB - 1][0]) * (1 - (1 - t) ** 1.7)
        else:
            x = side_x(y, z)
        pts.append((max(0.02, x), z))
    hd = pts[-1][0]
    xi = max(0.01, hd - BW)
    pts.append((xi, zt))
    pts.append((xi, max(dz, zt - 1.2) if zt - dz > 0.01 else zt - 0.005))
    pts.append((xi * 0.97, dz + 0.0))
    pts.append((xi * 0.5, dz + 0.04))
    pts.append((0.0, dz + 0.05))
    return pts


def transom_y(z):
    """Raked transom: foot at Y -27.8, Z +0.5; top aft at Y -28.5, Z 2.7 (12 deg)."""
    return -27.8 - (z - 0.5) * 0.7 / 2.2


def hull_hb(y, z):
    s = section(y)
    for (x0, z0), (x1, z1) in zip(s[:NB + NS - 1], s[1:NB + NS]):
        if z0 <= z <= z1 and z1 > z0:
            return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    return s[NB + NS - 1][0]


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


