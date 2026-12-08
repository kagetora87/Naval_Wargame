# Type 056A hull (spec 1): one constant-topology loft of station sections with one hard knuckle, 13 deg flare below,
# plating leaning 9 deg inboard above it; near-vertical transom, raked stem, round bulbous sonar bow, one pair of
# stabiliser fins, open shafts on V-brackets, rigged propellers (Prop_P/S) and spade rudders (Rudder_P/S).
# No bilge keels or skeg (none in the refs).
import math
import numpy as np
from jdlib import Part, section, transom_y, keel_z, STEM_WL, Y_BOW, empty
from mathutils import Vector

ROOT = empty("Jiangdao", (0, 0, 0))


def stations():
    ys = list(np.arange(-44.3, -24.0, 0.8)) + list(np.arange(-24.0, 10.0, 1.6)) + list(np.arange(10.0, 41.0, 0.6))
    ys += list(np.arange(41.0, 44.3, 0.25)) + [-12.6, -12.2, -11.7, -11.2, -10.8, 12.6, 12.9, 13.2, 13.5, 13.8, 14.1]
    ys += [STEM_WL - 0.1, STEM_WL + 0.1, Y_BOW - 0.05]
    return sorted(set(round(y, 3) for y in ys if -44.45 < y < Y_BOW))


def full_ring(y, yfun=None):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, yfun(z) if yfun else y, z) for x, z in full]


hull = Part("Hull")
rings = [full_ring(-44.45, transom_y)] + [full_ring(y) for y in stations()]
hull.rings(rings, "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- sonar bulb: ellipsoid of revolution 5.5 long x 2.2 diameter, axis Z -2.7, nose Y 43.5, faired into the forefoot
bulb = Part("Hull_Bulb")
rb = []
N = 24
for k in range(N + 1):
    t = k / N
    yy = 35.6 + 6.8 * t
    s = math.sin(math.pi * (0.04 + 0.96 * t) ** 0.6) ** 0.65 if k < N else 0.0
    w = max(0.03, 1.1 * s)
    hz = max(0.03, 1.15 * s)
    zc = -2.7 + 0.9 * (1 - t) ** 3
    rb.append([(w * math.cos(2 * math.pi * i / 24), yy, zc + hz * math.sin(2 * math.pi * i / 24)) for i in range(24)])
bulb.rings(rb, "M_Antifoul", smooth=True)
bulb.build(parent=ROOT)


def hull_bot_z(x, y):
    """Hull bottom z at half-breadth |x| (bottom curve of the section), plus 0.2 m into the plating."""
    s = section(y)
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(s[:-1], s[1:]):
        if x0 <= ax <= x1 and x1 > x0:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.2
    return 0.0


# ---- appendages
SX, Y_SH, Z_SH = 2.25, -28.0, -2.9
HUB = (-39.6, -2.85)
app = Part("Hull_Appendages")
for s in (-1, 1):
    # stabiliser fins: 2.0 span x 1.3 root / 0.9 tip chord, 35 deg below horizontal, at Y -4 on the turn of the bilge
    x, z = section(-4.0)[8]
    fin = []
    for u, ch in ((0.0, 1.3), (2.0, 0.9)):
        cx = s * (x - 0.1 + u * math.cos(math.radians(35))); cz = z - 0.05 - u * math.sin(math.radians(35))
        fin.append([(cx + s * dz * math.sin(math.radians(35)) * 0, -4.0 + ch * (0.5 - a), cz + dz) for a, dz in
                    ((0.0, 0.0), (0.15, 0.09), (0.5, 0.11), (1.0, 0.0), (0.5, -0.11), (0.15, -0.09))])
    app.rings(fin, "M_Antifoul", smooth=True)
    # shaft from the hull bottom (Y -28) to the hub, 0.30 diameter
    z0 = hull_bot_z(SX, Y_SH) - 0.25
    app.cyl((s * SX, Y_SH, z0), (s * SX, HUB[0] + 0.6, HUB[1]), 0.15, "M_Bronze", seg=14)
    # open V-bracket at Y -38.5: two foil arms to a 0.5 m barrel
    f = (-38.5 - Y_SH) / (HUB[0] + 0.6 - Y_SH)
    bz = z0 + (HUB[1] - z0) * f
    for dx in (-1.1, 0.9):
        top = Vector((s * (SX + dx), -38.3, hull_bot_z(SX + dx, -38.3)))
        app.cyl((s * SX, -38.5, bz), top, 0.13, "M_Antifoul", r1=0.11, seg=8)
    app.cyl((s * SX, -38.0, bz), (s * SX, -39.0, bz), 0.25, "M_Antifoul", seg=16)
    # intermediate bracket at Y -33
    f = (-33.0 - Y_SH) / (HUB[0] + 0.6 - Y_SH)
    bz = z0 + (HUB[1] - z0) * f
    app.cyl((s * SX, -33.0, bz), (s * SX, -32.8, hull_bot_z(SX, -32.8)), 0.12, "M_Antifoul", r1=0.10, seg=8)
    app.cyl((s * SX, -32.6, bz), (s * SX, -33.4, bz), 0.24, "M_Antifoul", seg=16)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * SX, HUB[0], HUB[1]))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.lathe([(0.0, 0.55), (0.26, 0.5), (0.3, 0.0), (0.28, -0.45), (0.16, -0.75), (0.0, -0.85)], hub, "M_Bronze", seg=18, axis='Y')
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.28 + 0.92 * k / 7
            w = 0.42 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.05
            pitch = math.radians(38 - 14 * k / 7)
            skew = 0.35 * (k / 7) ** 2
            row = []
            for side in (-1, -0.33, 0.33, 1):
                ang = a0 + s * (side * w / r * math.cos(pitch) + skew)
                row.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch) + 0.04 * (1 - side * side),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], "M_Bronze", smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], "M_Bronze", smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)


def rudder(name, s):
    stock = Vector((s * SX, -42.2, hull_bot_z(SX, -42.2) - 0.15))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    zt = stock.z - 0.05
    for z, ch in ((zt, 1.6), (zt - 1.2, 1.5), (zt - 2.4, 1.35)):
        y0 = -42.2 + 0.45
        th = 0.13
        rp.append([(s * SX + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.5)), stock - Vector((0, 0, 0.2)), 0.12, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
