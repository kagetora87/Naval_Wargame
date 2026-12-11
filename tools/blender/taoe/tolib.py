# Shared helpers for the USNS Supply (T-AOE-6) fast combat support ship build scripts (docs/specs/taoe_design_spec.md);
# Blender helpers adapted from tools/blender/militia/mmlib.py.
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

COLL = "TAOE_build"
ROOTNAME = "TAOE"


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


# ------------------------------------------------------------------ hull (spec 2.1 station table)
# y, half-breadth at the waterline, at the deck edge, keel z
ST = [
    (-115.0, 11.5, 12.6, -1.0),
    (-108.0, 12.9, 13.8, -3.0),
    (-100.0, 14.1, 14.8, -5.2),
    (-90.0, 15.2, 15.7, -7.0),
    (-80.0, 15.9, 16.2, -9.0),
    (-65.0, 16.3, 16.3, -11.0),
    (-55.0, 16.3, 16.3, -11.9),
    (-30.0, 16.3, 16.3, -11.9),
    (5.0, 16.3, 16.3, -11.9),
    (35.0, 16.25, 16.3, -11.9),
    (40.0, 15.9, 16.3, -11.9),
    (55.0, 14.4, 16.1, -11.9),
    (68.0, 11.8, 15.0, -11.9),
    (80.0, 8.9, 13.3, -11.9),
    (90.0, 6.1, 10.9, -11.9),
    (96.0, 4.4, 9.0, -11.9),
    (100.0, 3.2, 7.7, -10.6),
    (104.0, 1.8, 6.3, -7.2),
    (106.0, 1.0, 5.5, -4.2),
    (108.0, 0.06, 4.6, 0.0),
    (112.0, 0.05, 2.3, 8.6),
    (115.0, 0.05, 0.4, 15.0),
]
_c = list(zip(*ST))
_HB_LO, _HB_DE, _KEEL = (pchip(_c[0], col) for col in _c[1:4])
Y_STERN, Y_BOW = -115.0, 115.0
STEM_WL = 108.0
BOOT = 0.8            # black boot-topping band Z 0 .. 0.8 (spec 2.3)
FD_Z = 11.5           # flight deck / hangar floor
UN_Z = 9.0            # UNREP (weather) deck
BR_Z = 16.5           # bridge block base
HANGAR_Y0, HANGAR_Y1 = -85.0, -66.0
FD_Y1 = -85.0


def hb_lo(y):
    return float(_HB_LO(y))


def hb_de(y):
    return float(_HB_DE(y))


def steps(y, table, w=0.2):
    """Piecewise-constant value with short smooth ramps: table = [(y_from, value)] sorted by y."""
    v = table[0][1]
    for y0, val in table[1:]:
        if y >= y0 + w / 2:
            v = val
        elif y > y0 - w / 2:
            v = v + (val - v) * smooth01((y - (y0 - w / 2)) / w)
            return v
    return v


def fcsle_z(y):
    t = max(0.0, (y - 83.5) / (Y_BOW - 83.5))
    return 13.5 + 1.5 * t ** 1.4


# deck inside the bulwarks: flight deck + hangar floor 11.5 aft, UNREP deck 9.0, bridge block base 16.5, forecastle
DECK_T = [(-200, FD_Z), (-66.0, UN_Z), (50.0, BR_Z), (83.0, None)]
# bulwark top (spec 2.2 stepped bulwark)
SHELL_T = [(-200, FD_Z + 0.02), (-86.0, 12.5), (-16.0, 10.5), (-4.0, 12.5), (14.0, 13.5), (33.0, 14.5), (50.0, 16.5),
           (83.0, None)]


def deck_z(y):
    if y > 83.1:
        return fcsle_z(y)
    if y > 82.9:
        return BR_Z + (fcsle_z(83.1) - BR_Z) * smooth01((y - 82.9) / 0.2)
    return steps(y, DECK_T[:3])


def shell_z(y):
    if y > 83.1:
        return fcsle_z(y) + 0.45
    if y > 82.9:
        return BR_Z + 0.5 + (fcsle_z(83.1) + 0.45 - BR_Z - 0.5) * smooth01((y - 82.9) / 0.2)
    if y > 49.9:
        return steps(y, [(-200, 14.5), (50.0, BR_Z + 0.5)])
    return steps(y, SHELL_T[:7])


STEP_YS = [-86.0, -66.0, -16.0, -4.0, 14.0, 33.0, 50.0, 83.0]


def keel_z(y):
    return float(_KEEL(y))


def flare_k(y):
    return min(1.0, max(0.0, (y - 38.0) / 20.0))


def side_x(y, z):
    """Hull side half-breadth at height z (z >= 0) up to the shell top; concave flare forward of Y +40."""
    w, d = hb_lo(y), hb_de(y)
    z1 = max(sum(shell_z(y + d) for d in (-8.0, -4.0, 0.0, 4.0, 8.0)) / 5.0, 1.0)   # ramped, so sheer steps don't kink the side
    t = min(1.0, max(0.0, z / z1))
    k = flare_k(y)
    return w + (d - w) * ((1 - k) * t + k * t ** 1.5)


NB = 9                # bottom points: keel .. waterline
NS = 9                # side points: boot top .. shell top
BW = 0.25             # bulwark plate thickness (cap)


def section(y):
    """Half section (x >= 0): keel round the bilge to the waterline, boot-top line, up the side to the bulwark top,
    inboard over the cap, down the inner face to the deck, deck to the centre. Constant point count."""
    zb = keel_z(y)
    zt = shell_z(y)
    dz = deck_z(y)
    pts = []
    if zb < -0.05:
        hw = max(0.05, hb_lo(y))
        # bilge: rounder amidships (p high = boxy), finer at the ends
        if y > 30:
            p = 4.0 + (2.0 - 4.0) * min(1.0, (y - 30) / 60.0)
        elif y < -55:
            p = 4.0 + (2.4 - 4.0) * min(1.0, (-55 - y) / 50.0)
        else:
            p = 4.0
        e = 2.0 / p
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            pts.append((hw * max(0.0, math.sin(t)) ** e, 0.0 + zb * max(0.0, math.cos(t)) ** e))
        z0 = 0.0
    else:                                 # stem above water: thin stem bar
        for k in range(NB):
            pts.append((0.06 * k / (NB - 1), zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02
    zs = [BOOT] if z0 < BOOT - 0.1 else []
    n_rest = NS - len(zs)
    za = zs[0] if zs else z0
    # side points on fixed heights up to ZF (below every shell top), only the top two follow the stepped shell: the
    # sheer steps then stretch the bulwark band only, instead of sliding every side row (tr3: crease + dark sliver at Y +50)
    ZF = 10.0 if za < 9.0 else za + (zt - za) * 0.75
    nf = n_rest - 2
    zs += [za + (ZF - za) * k / nf for k in range(1, nf + 1)] + [(ZF + zt) / 2, zt]
    for z in zs:
        if zb >= -0.05:
            t = (z - z0) / max(0.05, zt - z0)
            x = pts[NB - 1][0] + (hb_de(y) - pts[NB - 1][0]) * t ** 1.5
        else:
            x = side_x(y, z)
        pts.append((max(0.03, x), z))
    hd = pts[-1][0]
    xi = max(0.02, hd - BW)
    pts.append((xi, zt))
    pts.append((xi, max(dz, zt - 1.2) if zt - dz > 0.01 else zt - 0.005))
    pts.append((xi * 0.985, dz))
    pts.append((xi * 0.5, dz + 0.0))
    pts.append((0.0, dz))
    return pts


TRANSOM_RAKE = math.tan(math.radians(8.0))


def transom_y(z):
    """Flat transom raked 8 deg: Y -115 at the flight deck edge, foot at Z -1.0."""
    return Y_STERN + (FD_Z - z) * TRANSOM_RAKE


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


