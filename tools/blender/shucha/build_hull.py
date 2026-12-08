# Shucha II hull (spec 1): one constant-topology loft of station sections: straight raked stem with a rounded forefoot
# (no bulb), V bow, vertical sides amidships, stern knuckle at Z 2.5, flat vertical transom; the loft top is the 01
# deck forward of the boat wells and the main deck (Z 3.7) aft of Y -17.2. Centreline skeg, faired shaft bossings,
# open shafts with one single-arm strut, rigged 5-blade propellers (Prop_P/S) and spade rudders (Rudder_P/S).
import math
import numpy as np
from shlib import Part, section, keel_z, STEM_WL, Y_BOW, Y_STERN, empty, kx, WELL_Y1, ROOTNAME
from mathutils import Vector

ROOT = empty(ROOTNAME, (0, 0, 0))


def stations():
    ys = list(np.arange(-48.8, -30.0, 0.8)) + list(np.arange(-30.0, 8.0, 1.6)) + list(np.arange(8.0, 44.0, 0.6))
    ys += list(np.arange(44.0, 48.9, 0.25)) + [WELL_Y1 - 0.06, -17.05, -16.8, -16.5, -16.1, -15.6, -15.0, -14.4, -14.05, -13.9, -13.8, STEM_WL - 0.1, STEM_WL + 0.1, Y_BOW - 0.05]
    return sorted(set(round(y, 3) for y in ys if Y_STERN + 0.05 < y < Y_BOW))


def full_ring(y):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, y, z) for x, z in full]


hull = Part("Hull")
hull.rings([full_ring(Y_STERN)] + [full_ring(y) for y in stations()], "M_Hull", smooth=True)
H = hull.build(parent=ROOT)


def hull_bot_z(x, y):
    """Hull bottom z at |x| (bottom curve of the section), 0.15 m into the plating."""
    s = section(y)
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(s[:-1], s[1:]):
        if x0 <= ax <= x1 and x1 > x0:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.15
    return 0.0


# ---- skeg: centreline fin from Y -22 to -34, bottom on the -5.0 keel line, raked aft edge
sk = Part("Hull_Skeg")
rings = []
for y in np.linspace(-21.0, -34.0, 14):
    top = hull_bot_z(0.0, y) + 0.1
    bot = -5.0 + max(0.0, (-31.0 - y) / 3.0) * (top + 5.0) if y < -31.0 else -5.0
    bot = min(bot, top - 0.05)
    th = 0.22 * (1.0 if y > -32 else max(0.25, (34.0 + y) / 2.0))
    rings.append([(-th, y, top), (th, y, top), (th, y, bot), (-th, y, bot)])
sk.rings(rings, "M_Antifoul")
sk.build(parent=ROOT)

# ---- appendages: bossings, shafts, couplings, struts
SX = kx(3.3) / 1.0
HUB = (-41.5, -2.9)
app = Part("Hull_Appendages")
for s in (-1, 1):
    y0 = -27.0
    z0 = hull_bot_z(SX, y0) - 0.1
    # faired bossing: tapered ellipse from the hull to Y -33
    br = []
    for k in range(10):
        t = k / 9
        y = y0 - 6.0 * t
        zc = z0 + (HUB[1] - z0) * (y0 - y) / (y0 - HUB[0] - 0.8) - 0.0
        topz = hull_bot_z(SX, y)
        r = 0.55 * math.sin(math.pi * (0.15 + 0.85 * t) ** 0.7) * (1 - 0.6 * t) + 0.18
        zc = min(zc, topz - r * 0.3)
        br.append([(s * SX + r * math.cos(2 * math.pi * i / 14), y, zc + r * 1.2 * math.sin(2 * math.pi * i / 14)) for i in range(14)])
    app.rings(br, "M_Antifoul", smooth=True)
    zs = br[-1][0][2] - 0.0
    p0 = Vector((s * SX, y0 - 6.0, br[-1][3][2] - 0.66 * 0 + (HUB[1] - br[-1][3][2]) * 0.0))
    p0 = Vector((s * SX, y0 - 6.0, z0 + (HUB[1] - z0) * 6.0 / (y0 - HUB[0] - 0.8)))
    p1 = Vector((s * SX, HUB[0] + 0.6, HUB[1]))
    app.cyl(p0, p1, 0.175, "M_Antifoul", seg=14)
    cp = p0.lerp(p1, 0.45)
    d = (p1 - p0).normalized()
    app.cyl(cp - d * 0.6, cp + d * 0.6, 0.3, "M_Antifoul", seg=16)                 # coupling sleeve
    # single-arm strut just ahead of the propeller, raked up and inboard to the hull
    sp = p0.lerp(p1, 0.9)
    top = Vector((s * (SX - 1.2), sp.y + 0.3, hull_bot_z(SX - 1.2, sp.y + 0.3)))
    app.cyl(sp, top, 0.14, "M_Antifoul", r1=0.12, seg=8)
    app.cyl(sp - d * 0.45, sp + d * 0.45, 0.27, "M_Antifoul", seg=16)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * SX, HUB[0], HUB[1]))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.lathe([(0.0, 0.55), (0.3, 0.5), (0.33, 0.0), (0.3, -0.45), (0.18, -0.75), (0.0, -0.85)], hub, "M_Bronze", seg=18, axis='Y')
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.3 + 1.1 * k / 7                     # 2.8 m diameter
            w = 0.5 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.05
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
    stock = Vector((s * SX, -44.5, hull_bot_z(SX, -44.5) - 0.05))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch in ((-0.9, 2.2), (-2.25, 1.95), (-3.6, 1.7)):
        y0 = -44.5 + 0.55
        th = 0.16
        rp.append([(s * SX + xx * th * ch / 2.0, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.3)), Vector((s * SX, -44.5, -0.85)), 0.14, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
