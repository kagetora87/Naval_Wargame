# Militia vessel hull (spec 1): one constant-topology loft of station sections: 45 deg raked flared stem, round bilge,
# raised forecastle with an S-curve break, low well deck inside a 0.9 m bulwark, hull ending at the blue line under the
# full-breadth deckhouse, aft mooring deck inside a 1.0 m bulwark, raked transom. Skeg, bar keel, bilge keels, twin
# shafts on V-brackets, rigged 4-blade propellers (Prop_P/S) and spade rudders (Rudder_P/S).
import math
import numpy as np
from mmlib import Part, section, keel_z, STEM_WL, Y_BOW, Y_STERN, empty, ROOTNAME, transom_y, NB, NS
from mathutils import Vector

ROOT = empty(ROOTNAME, (0, 0, 0))


def stations():
    ys = list(np.arange(-28.3, -24.0, 0.5)) + list(np.arange(-24.0, 12.0, 2.0)) + list(np.arange(12.0, 23.0, 0.9))
    ys += list(np.arange(23.0, 28.45, 0.5)) + [-25.25, -25.15, -25.05, -24.95, -5.3, -5.22, -5.14, -5.05,
                                               13.6, 13.9, 14.2, 14.4, 14.5, 14.55, 14.6, 14.65, 14.7, 14.8, 15.0, 15.3,
                                               STEM_WL - 0.05, STEM_WL + 0.05, Y_BOW - 0.04]
    return sorted(set(round(y, 3) for y in ys if Y_STERN + 0.05 < y < Y_BOW))


def full_ring(y, transom=False):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    if transom:      # first ring: a full section moved onto the raked transom plane
        return [(x, transom_y(z), z) for x, z in full]
    return [(x, y, z) for x, z in full]


hull = Part("Hull")
hull.rings([full_ring(Y_STERN + 0.05, True)] + [full_ring(y) for y in stations()], "M_Hull", smooth=True)
H = hull.build(parent=ROOT, weld=0.002)


def hull_bot_z(x, y):
    """Hull bottom z at |x| (bottom curve of the section), 0.1 m into the plating."""
    s = section(y)
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(s[:NB], s[1:NB]):
        if x0 <= ax <= x1 and x1 > x0:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.1
    return s[NB - 1][1]


# ---- skeg (Y -12 to -22, fading), bar keel along the flat
sk = Part("Hull_Skeg")
rings = []
for y in np.linspace(-11.0, -23.0, 13):
    top = hull_bot_z(0.0, y) + 0.1
    depth = 0.2 + 1.2 * math.sin(math.pi * min(1.0, (-11.0 - y) / 12.0)) ** 0.7
    bot = min(-3.75, top - 0.2) if y > -18 else max(top - depth, -3.75)
    bot = min(bot, top - 0.15)
    th = 0.125 if y > -21 else 0.125 * max(0.3, (23.0 + y) / 2.0)
    rings.append([(-th, y, top), (th, y, top), (th, y, bot), (-th, y, bot)])
sk.rings(rings, "M_Antifoul")
kr = [[(-0.075, y, keel_z(y) + 0.05), (0.075, y, keel_z(y) + 0.05), (0.075, y, keel_z(y) - 0.15), (-0.075, y, keel_z(y) - 0.15)]
      for y in np.linspace(-11.0, 19.0, 16)]
sk.rings(kr, "M_Antifoul")
sk.build(parent=ROOT)

# ---- bilge keels: 0.3 deep plates on the turn of the bilge, Y -10 to +8
bk = Part("Hull_BilgeKeels")
for s in (-1, 1):
    rings = []
    for y in np.linspace(-10.0, 8.0, 10):
        sec = section(y)
        p = Vector((sec[NB // 2][0], sec[NB // 2][1]))    # about 45 deg round the bilge
        q = Vector((sec[NB // 2 + 1][0], sec[NB // 2 + 1][1]))
        t = (q - p).normalized(); n = Vector((t.y, -t.x))
        if n.x < 0:
            n = -n
        taper = min(1.0, (y + 10.0) / 2.0, (8.0 - y) / 2.0) * 0.3 + 0.02
        a = p + n * -0.05; b = p + n * taper
        rings.append([(s * a.x, y, a.y + 0.02), (s * b.x, y, b.y + 0.02), (s * b.x, y, b.y - 0.02), (s * a.x, y, a.y - 0.02)])
    bk.rings(rings, "M_Antifoul")
bk.build(parent=ROOT)

# ---- twin shafts on V-brackets
SX = 1.9
HUB = (-24.0, -2.4)
app = Part("Hull_Appendages")
for s in (-1, 1):
    y0 = -15.0
    z0 = hull_bot_z(SX, y0) - 0.05
    p0 = Vector((s * SX, y0, z0)); p1 = Vector((s * SX, HUB[0] + 0.45, HUB[1]))
    # stern tube boss where the shaft leaves the hull
    d = (p1 - p0).normalized()
    app.cyl(p0 - d * 0.3, p0 + d * 1.6, 0.26, "M_Antifoul", r1=0.14, seg=14)
    app.cyl(p0, p1, 0.11, "M_Antifoul", seg=12)
    # V-bracket just ahead of the propeller: two raked arms to the hull
    sp = p0.lerp(p1, 0.88)
    app.cyl(sp - d * 0.35, sp + d * 0.35, 0.2, "M_Antifoul", seg=14)
    for ax in (s * 0.85, -s * 0.9):
        top = Vector((sp.x + ax, sp.y + 0.2, hull_bot_z(sp.x + ax, sp.y + 0.2) + 0.15))
        app.cyl(sp, top, 0.07, "M_Antifoul", r1=0.06, seg=8)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * SX, HUB[0], HUB[1]))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.lathe([(0.0, 0.4), (0.2, 0.36), (0.22, 0.0), (0.2, -0.3), (0.12, -0.5), (0.0, -0.58)], hub, "M_Bronze", seg=16, axis='Y')
    for b in range(4):
        a0 = 2 * math.pi * b / 4
        rows = []
        for k in range(8):
            r = 0.2 + 0.75 * k / 7                     # 1.9 m diameter
            w = 0.36 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.04
            pitch = math.radians(36 - 12 * k / 7)
            skew = 0.25 * (k / 7) ** 2
            row = []
            for side in (-1, -0.33, 0.33, 1):
                ang = a0 + s * (side * w / r * math.cos(pitch) + skew)
                row.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch) + 0.03 * (1 - side * side),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], "M_Bronze", smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], "M_Bronze", smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)


def rudder(name, s):
    ys = -26.0
    stock = Vector((s * SX, ys, hull_bot_z(SX, ys) - 0.05))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    ztop = stock.z - 0.12
    for z, ch in ((ztop, 1.3), (ztop - 0.95, 1.25), (ztop - 1.9, 1.15)):
        y0 = ys + 0.35
        th = 0.14
        rp.append([(s * SX + xx * th * ch / 1.3, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.3)), stock - Vector((0, 0, 0.2)), 0.09, "M_Antifoul", seg=10)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
