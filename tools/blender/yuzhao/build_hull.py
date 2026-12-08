# Type 071 hull (spec 2): one constant-topology loft of station sections with a hard knuckle, flare below and plating
# leaning 6.3 deg inboard above it; raked transom (the well deck gate is cut into it in post.py), raked concave stem,
# bulbous bow, skeg, bilge keels, open shafts on V-brackets, rigged propellers (Prop_P/S) and spade rudders (Rudder_P/S).
import math
import numpy as np
from yzlib import Part, section, transom_y, keel_z, STEM_WL, Y_BOW, empty
from mathutils import Vector

ROOT = empty("Yuzhao", (0, 0, 0))


def stations():
    ys = list(np.arange(-100.0, -60.0, 1.5)) + list(np.arange(-60.0, 40.0, 3.0)) + list(np.arange(40.0, 92.0, 1.0))
    ys += list(np.arange(92.0, 104.4, 0.4))
    ys += [STEM_WL - 0.1, STEM_WL + 0.1, 104.5, 104.58]
    return sorted(set(round(y, 3) for y in ys if -100.3 < y < Y_BOW))


def full_ring(y, yfun=None):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, yfun(z) if yfun else y, z) for x, z in full]


hull = Part("Hull")
rings = [full_ring(-100.3, transom_y)] + [full_ring(y) for y in stations()]
hull.rings(rings, "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- bulbous bow: round-nosed body 4.6 m across, axis Z -3.4, tip Y 97.1, faired into the forefoot by Y 84
bulb = Part("Hull_Bulb")
rb = []
N = 24
for k in range(N + 1):
    t = k / N
    yy = 82.0 + 15.1 * t
    s = math.sin(math.pi / 2 * min(1.0, (1 - t) / 0.28)) ** 0.5 if t > 0.72 else 1.0
    s = s if k < N else 0.0
    w = max(0.04, 2.3 * s * (0.55 + 0.45 * min(1.0, t / 0.35)))
    hz = max(0.04, 2.3 * s)
    zc = -3.4 - 0.6 * (1 - min(1.0, t / 0.35)) ** 2
    rb.append([(w * math.cos(2 * math.pi * i / 24), yy, zc + hz * math.sin(2 * math.pi * i / 24)) for i in range(24)])
bulb.rings(rb, "M_Antifoul", smooth=True)
bulb.build(parent=ROOT)

# ---- appendages
app = Part("Hull_Appendages")
sk = []
for y in np.linspace(-72.0, -40.0, 13):                    # shallow centreline skeg, 0.8 thick
    zt = keel_z(y) + 0.3
    t = (y + 72.0) / 32.0
    zb = keel_z(y) - 1.6 * math.sin(math.pi * min(1.0, t * 1.1)) ** 0.6 if t < 0.97 else keel_z(y) - 0.05
    zb = max(-7.0, min(zb, keel_z(y) - 0.05))
    sk.append([(-0.4, y, zt), (0.4, y, zt), (0.4, y, zb), (0, y, zb - 0.15), (-0.4, y, zb)])
app.rings(sk, "M_Antifoul")
for s in (-1, 1):
    pts = []                                                 # bilge keel along the turn of the bilge, Y -28 .. +14
    for y in np.linspace(-28, 14, 13):
        x, z = section(y)[12]
        pts.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(pts[:-1], pts[1:]):
        app.box(((s * (x0 + x1) / 2 + s * 0.3), (y0 + y1) / 2, (z0 + z1) / 2 - 0.3), (0.07, abs(y1 - y0) + 0.02, 0.9), "M_Antifoul", roll=-s * 45)
    # open shaft from the hull (Y -58) to the hub (Y -86.2, X 7.0, Z -4.9), one V-bracket at Y -83
    app.cyl((s * 6.6, -56.0, keel_z(-56.0) + 0.6), (s * 7.0, -85.4, -4.9), 0.3, "M_Metal", seg=14)
    for dx in (-1, 1):
        top = Vector((s * (7.0 + dx * 1.5), -82.6, keel_z(-82.6) + 0.4))
        bot = Vector((s * 7.0, -83.0, -4.85))
        app.cyl(bot, top, 0.17, "M_Antifoul", r1=0.12, seg=8)
    app.cyl((s * 7.0, -82.3, -4.9), (s * 7.0, -83.7, -4.9), 0.52, "M_Antifoul", seg=16)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * 7.0, -86.2, -4.9))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.cyl(hub + Vector((0, 0.9, 0)), hub - Vector((0, 0.8, 0)), 0.55, "M_Bronze", r1=0.28, seg=18)
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.5 + 1.6 * k / 7
            w = 0.62 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.07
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
    stock = Vector((s * 7.0, -90.6, keel_z(-90.6) + 0.1))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch in ((stock.z - 0.15, 5.5), (-4.3, 4.8), (-6.6, 4.0)):
        y0 = -90.6 + ch * 0.28
        th = 0.36
        rp.append([(s * 7.0 + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.7)), stock - Vector((0, 0, 0.3)), 0.25, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
