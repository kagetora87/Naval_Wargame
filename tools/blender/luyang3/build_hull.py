# Type 052D hull (spec 1): one constant-topology loft of station sections with one hard knuckle, flare below,
# plating leaning 8 deg inboard above it (aft) and flaring on out to the bulwark (bow); raked transom, raked stem,
# bulbous sonar bow, bilge keels, two pairs of fins, open shafts on struts, rigged propellers (Prop_P/S) and
# spade rudders (Rudder_P/S). No centreline skeg (ref4, ref8).
import math
import numpy as np
from lylib import Part, section, transom_y, keel_z, STEM_WL, Y_BOW, empty, HB_KN, Z_KN
from mathutils import Vector

ROOT = empty("Luyang3", (0, 0, 0))


def stations():
    ys = list(np.arange(-77.0, -40.0, 1.0)) + list(np.arange(-40.0, -36.0, 0.35)) + list(np.arange(-36.0, 30.0, 3.0))
    ys += list(np.arange(30.0, 36.0, 0.3)) + list(np.arange(36.0, 69.0, 1.0)) + list(np.arange(69.0, 77.4, 0.4))
    ys += [STEM_WL - 0.15, STEM_WL + 0.15, 77.35, 77.47]
    return sorted(set(round(y, 3) for y in ys if -77.1 < y < 77.5))


def full_ring(y, yfun=None):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, yfun(z) if yfun else y, z) for x, z in full]


hull = Part("Hull")
rings = [full_ring(-77.1, transom_y)] + [full_ring(y) for y in stations()]
hull.rings(rings, "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- sonar bulb: nose Y 68.6, centre Z -4.3, 3.6 wide, 4.5 deep, bottom Z -5.8, faired aft by Y 55 (spec 1.3)
bulb = Part("Hull_Bulb")
rb = []
N = 22
for k in range(N + 1):
    t = k / N
    yy = 54.0 + 14.6 * t
    s = math.sin(math.pi * (0.03 + 0.97 * t) ** 0.62) ** 0.7 if k < N else 0.0
    w = max(0.04, 1.8 * s)
    hz = max(0.04, 2.25 * s)
    zc = -4.0 + 1.6 * (1 - t) ** 3 - 0.3 * t
    rb.append([(w * math.cos(2 * math.pi * i / 24), yy, zc + hz * math.sin(2 * math.pi * i / 24)) for i in range(24)])
bulb.rings(rb, "M_Antifoul", smooth=True)
bulb.build(parent=ROOT)

def hull_hb_z(x, y):
    """Hull bottom z at half-breadth |x| (bottom curve of the section), plus 0.25 m into the plating."""
    s = section(y)
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(s[:-1], s[1:]):
        if x0 <= ax <= x1 and x1 > x0:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.25
    return 0.0


# ---- appendages
app = Part("Hull_Appendages")
for s in (-1, 1):
    # bilge keel along the turn of the bilge, Y -18.8 .. +10.5
    pts = []
    for y in np.linspace(-18.8, 10.5, 11):
        x, z = section(y)[7]
        pts.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(pts[:-1], pts[1:]):
        app.box(((s * (x0 + x1) / 2 + s * 0.22), (y0 + y1) / 2, (z0 + z1) / 2 - 0.18), (0.06, abs(y1 - y0) + 0.02, 0.6), "M_Antifoul", roll=-s * 40)
    # fins: 2.5 span x 1.5 chord, 30 deg below horizontal, at Y 15 and -22
    for yf in (15.0, -22.0):
        x, z = section(yf)[6]
        app.box(Vector((s * (x + 1.0), yf, z - 0.6)), (2.5, 1.5, 0.18), "M_Antifoul", roll=s * 30, bevel=0.07)
    # shaft from the hull bottom (Y -48, X 3.0) to the hub (Y -66.6, X 3.4, Z -4.5): intermediate strut Y -57, V-strut Y -63.5
    app.cyl((s * 3.0, -46.5, keel_z(-46.5) + 0.4), (s * 3.4, -65.9, -4.5), 0.25, "M_Bronze", seg=14)
    for ys_, zz in ((-57.0, None), (-63.5, None)):
        f = (ys_ + 46.5) / (-65.9 + 46.5)
        sx = 3.0 + 0.4 * f; sz = (keel_z(-46.5) + 0.4) + (-4.5 - keel_z(-46.5) - 0.4) * f
        for dx in ((-1, 1) if ys_ < -60 else (0,)):
            top = Vector((s * (sx + dx * 1.2), ys_ + 0.3, hull_hb_z(sx + dx * 1.2, ys_)))
            bot = Vector((s * sx, ys_, sz))
            app.cyl(bot, top, 0.13, "M_Antifoul", r1=0.10, seg=8)
        app.cyl((s * sx, ys_ + 0.6, sz), (s * sx, ys_ - 0.6, sz), 0.42, "M_Antifoul", seg=16)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * 3.4, -66.6, -4.5))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.cyl(hub + Vector((0, 0.8, 0)), hub - Vector((0, 0.7, 0)), 0.48, "M_Bronze", r1=0.25, seg=18)
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.42 + 1.58 * k / 7
            w = 0.58 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.07
            pitch = math.radians(38 - 14 * k / 7)
            row = []
            for side in (-1, -0.33, 0.33, 1):
                ang = a0 + s * side * w / r * math.cos(pitch)
                row.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch) + 0.05 * (1 - side * side),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], "M_Bronze", smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], "M_Bronze", smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)


def rudder(name, s):
    stock = Vector((s * 3.4, -69.5, keel_z(-69.5) + 0.05))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch in ((stock.z - 0.05, 3.2), (-3.8, 3.0), (-6.0, 2.6)):
        y0 = -69.5 + 0.2
        th = 0.24
        rp.append([(s * 3.4 + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.6)), stock - Vector((0, 0, 0.3)), 0.2, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
