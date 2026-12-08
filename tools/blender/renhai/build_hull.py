# Type 055 hull (spec 2): one constant-topology loft of station sections with one hard knuckle, flare below,
# plating leaning 9 deg inboard above it; raked transom, long raked stem, bulbous sonar bow, skeg, bilge keels,
# fins, shafts and A-brackets, rigged propellers (Prop_P/S) and spade rudders (Rudder_P/S).
import math
import numpy as np
from rhlib import Part, section, transom_y, keel_z, STEM_WL, Y_BOW, empty, HB_KN, Z_KN
from mathutils import Vector

ROOT = empty("Renhai", (0, 0, 0))


def stations():
    ys = list(np.arange(-88.0, -50.0, 1.5)) + list(np.arange(-50.0, 16.0, 3.0)) + list(np.arange(16.0, 24.0, 0.8))
    ys += list(np.arange(24.0, 77.0, 1.0)) + list(np.arange(77.0, 89.6, 0.5))
    ys += [STEM_WL - 0.15, STEM_WL + 0.15, 89.8, 89.95]
    return sorted(set(round(y, 3) for y in ys if -88.6 < y < 90.0))


def full_ring(y, yfun=None):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, yfun(z) if yfun else y, z) for x, z in full]


hull = Part("Hull")
rings = [full_ring(-88.6, transom_y)] + [full_ring(y) for y in stations()]
hull.rings(rings, "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- sonar bulb: teardrop Y 68..83.5, centre Z -4.0, 4.2 wide, 5.0 deep, lowest Z -6.6 (spec 2.2)
bulb = Part("Hull_Bulb")
rb = []
N = 22
for k in range(N + 1):
    t = k / N
    yy = 64.0 + 19.5 * t
    s = math.sin(math.pi * (0.03 + 0.97 * t) ** 0.58) ** 0.7 if k < N else 0.0
    w = max(0.04, 2.1 * s)
    hz = max(0.04, 2.5 * s)
    zc = -4.1 + 1.8 * (1 - t) ** 3            # neck rises aft into the forefoot
    rb.append([(w * math.cos(2 * math.pi * i / 24), yy, zc + hz * math.sin(2 * math.pi * i / 24)) for i in range(24)])
bulb.rings(rb, "M_Antifoul", smooth=True)
bulb.build(parent=ROOT)

# ---- appendages
app = Part("Hull_Appendages")
# centreline skeg Y -66 .. -30, 0.6 thick, heel at Z -5.6
sk = []
for y in np.linspace(-66.0, -30.0, 13):
    zt = keel_z(y) + 0.3
    t = (y + 66.0) / 36.0
    zb = max(-5.6, keel_z(y) - 2.4 * math.sin(math.pi * min(1.0, t * 1.15)) ** 0.6) if t < 0.98 else keel_z(y)
    zb = min(zb, keel_z(y) - 0.05)
    sk.append([(-0.3, y, zt), (0.3, y, zt), (0.3, y, zb), (0, y, zb - 0.15), (-0.3, y, zb)])
app.rings(sk, "M_Antifoul")
for s in (-1, 1):
    # bilge keel along the turn of the bilge, Y -22 .. +12
    pts = []
    for y in np.linspace(-22, 12, 11):
        x, z = section(y)[7]
        pts.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(pts[:-1], pts[1:]):
        app.box(((s * (x0 + x1) / 2 + s * 0.22), (y0 + y1) / 2, (z0 + z1) / 2 - 0.18), (0.06, abs(y1 - y0) + 0.02, 0.5), "M_Antifoul", roll=-s * 40)
    # fins: 3.0 span x 1.8 chord, 35 deg below horizontal, at Y 18 and -28
    for yf in (18.0, -28.0):
        x, z = section(yf)[6]
        app.box(Vector((s * (x + 1.2), yf, z - 0.85)), (3.0, 1.8, 0.2), "M_Antifoul", roll=s * 35, bevel=0.08)
    # shaft from the hull bottom (Y -58) to the hub (Y -78, X 4.6, Z -3.6), one A-bracket at Y -74
    app.cyl((s * 3.0, -56.0, keel_z(-56.0) + 0.5), (s * 4.6, -77.2, -3.6), 0.28, "M_Metal", seg=14)
    for dx in (-1, 1):
        top = Vector((s * (4.6 + dx * 1.3), -73.6, -0.9))
        bot = Vector((s * 4.6, -74.0, -3.55))
        app.cyl(bot, top, 0.14, "M_Antifoul", r1=0.10, seg=8)
    app.cyl((s * 4.6, -73.4, -3.6), (s * 4.6, -74.6, -3.6), 0.46, "M_Antifoul", seg=16)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * 4.6, -78.0, -3.6))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.cyl(hub + Vector((0, 0.8, 0)), hub - Vector((0, 0.7, 0)), 0.48, "M_Bronze", r1=0.25, seg=18)
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.44 + 2.06 * k / 7
            w = 0.70 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.07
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
    stock = Vector((s * 4.6, -83.5, -0.6))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch in ((-0.55, 3.6), (-2.8, 3.5), (-5.0, 3.1)):
        y0 = -83.5 + ch * 0.30
        th = 0.24
        rp.append([(s * 4.6 + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.6)), stock - Vector((0, 0, 0.3)), 0.2, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
