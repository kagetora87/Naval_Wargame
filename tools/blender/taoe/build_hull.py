# T-AOE-6 hull (spec 2): one constant-topology loft of station sections: raked stem, concave flare forward, long
# parallel body, round bilge, stepped bulwark screens along the UNREP deck, bridge-block base and forward screen wall,
# forecastle with sheer, flat flight deck aft over a raked transom. Ram bulb, centre skeg, bilge keels, twin shafts on
# A-brackets, rigged 5-blade propellers (Prop_P/S_Rot) and spade rudders (Rudder_P/S).
import math
import numpy as np
from tolib import (Part, section, keel_z, STEM_WL, Y_BOW, Y_STERN, empty, ROOTNAME, transom_y, NB, NS, STEP_YS, hb_lo)
from mathutils import Vector

ROOT = empty(ROOTNAME, (0, 0, 0))


def stations():
    ys = list(np.arange(-114.6, -100.0, 1.5)) + list(np.arange(-100.0, 40.0, 4.0)) + list(np.arange(40.0, 100.0, 2.5))
    ys += list(np.arange(100.0, 115.0, 0.8)) + [STEM_WL - 0.05, STEM_WL + 0.05, Y_BOW - 0.04, 82.85, 82.95, 83.05, 83.15]
    for s in STEP_YS:
        ys += [s - 0.12, s - 0.06, s + 0.06, s + 0.12]
    return sorted(set(round(y, 3) for y in ys if Y_STERN + 0.05 < y < Y_BOW))


def full_ring(y, transom=False):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    if transom:      # first ring: a full section moved onto the raked transom plane
        return [(x, transom_y(z), z) for x, z in full]
    return [(x, y, z) for x, z in full]


hull = Part("Hull")
hull.rings([full_ring(Y_STERN + 1.9, True)] + [full_ring(y) for y in stations() if y > Y_STERN + 2.0], "M_Hull", smooth=True)
H = hull.build(parent=ROOT, weld=0.002)


def hull_bot_z(x, y):
    """Hull bottom z at |x| (bottom curve of the section), 0.1 m into the plating."""
    s = section(y)
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(s[:NB], s[1:NB]):
        if x0 <= ax <= x1 and x1 > x0:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.1
    return s[NB - 1][1]


# ---- ram bulb (spec 2.3): axis Z -7.5, 7.0 m diameter, hemispherical nose at Y +114, faired into the forefoot by Y +96
bb = Part("Hull_Bulb")
prof = []
for k in range(9):                                   # nose hemisphere
    a = (math.pi / 2) * k / 8
    prof.append((3.5 * math.sin(a), 114.0 - 3.5 * (1 - math.cos(a))))
prof = list(reversed(prof))
prof = [(r, y) for r, y in reversed(prof)]
rings = []
for r, y in [(0.0, 114.0)] + [(3.5 * math.sin((math.pi / 2) * k / 8), 114.0 - 3.5 + 3.5 * math.cos((math.pi / 2) * k / 8)) for k in range(1, 9)] \
        + [(3.45, 107.0), (3.2, 103.0), (2.7, 99.5), (2.0, 96.5), (1.2, 94.5)]:
    zc = -7.5 + (0.0 if y > 103 else -1.5 * (103 - y) / 8.5)      # tail drops toward the keel as it fairs in
    ring = []
    for i in range(20):
        t = 2 * math.pi * i / 20
        ring.append((max(r, 0.001) * math.cos(t), y, zc + max(r, 0.001) * 1.0 * math.sin(t)))
    rings.append(ring)
bb.rings(rings, "M_Antifoul", cap0=False, cap1=True, smooth=True)
bb.build(parent=ROOT, weld=0.0005)

# ---- centre skeg Y -55 .. -98 and bar keel
sk = Part("Hull_Skeg")
rings = []
for y in np.linspace(-56.0, -99.0, 16):
    top = hull_bot_z(0.0, y) + 0.2
    depth = min(top + 11.9, 1.0 + 6.0 * math.sin(math.pi * min(1.0, (-56.0 - y) / 43.0)) ** 0.6)
    bot = max(-11.9, top - max(0.3, depth))
    th = 0.45 if y > -94 else 0.45 * max(0.25, (99.0 + y) / 5.0)
    rings.append([(-th, y, top), (th, y, top), (th, y, bot), (-th, y, bot)])
sk.rings(rings, "M_Antifoul")
sk.build(parent=ROOT)

# ---- bilge keels: 0.6 deep plates on the turn of the bilge, Y -45 .. +25
bk = Part("Hull_BilgeKeels")
for s in (-1, 1):
    rings = []
    for y in np.linspace(-45.0, 25.0, 12):
        sec = section(y)
        p = Vector((sec[NB // 2][0], sec[NB // 2][1]))
        q = Vector((sec[NB // 2 + 1][0], sec[NB // 2 + 1][1]))
        t = (q - p).normalized(); n = Vector((t.y, -t.x))
        if n.x < 0:
            n = -n
        taper = min(1.0, (y + 45.0) / 6.0, (25.0 - y) / 6.0) * 0.6 + 0.03
        a = p + n * -0.1; b = p + n * taper
        rings.append([(s * a.x, y, a.y + 0.04), (s * b.x, y, b.y + 0.04), (s * b.x, y, b.y - 0.04), (s * a.x, y, a.y - 0.04)])
    bk.rings(rings, "M_Antifoul")
bk.build(parent=ROOT)

# ---- twin shafts on A-brackets (spec 2.3 running gear)
SX = 6.5
HUB = (-103.0, -8.4)
PR = 3.2
app = Part("Hull_Appendages")
for s in (-1, 1):
    y0 = -78.0
    z0 = hull_bot_z(SX, y0) - 0.15
    p0 = Vector((s * SX, y0, z0)); p1 = Vector((s * SX, HUB[0] + 0.9, HUB[1]))
    d = (p1 - p0).normalized()
    app.cyl(p0 - d * 0.8, p0 + d * 4.0, 0.9, "M_Antifoul", r1=0.45, seg=16)       # stern tube boss
    app.cyl(p0, p1, 0.32, "M_Antifoul", seg=14)
    sp = p0.lerp(p1, 0.9)
    app.cyl(sp - d * 1.0, sp + d * 1.0, 0.6, "M_Antifoul", seg=16)                # A-bracket barrel
    for ax in (s * 2.6, -s * 2.4):
        top = Vector((sp.x + ax, sp.y + 0.3, hull_bot_z(sp.x + ax, sp.y + 0.3) + 0.4))
        app.box(sp.lerp(top, 0.5), (0.25, 1.4, (top - sp).length), "M_Antifoul",
                roll=math.degrees(math.atan2(top.x - sp.x, top.z - sp.z)), bevel=0.1)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * SX, HUB[0], HUB[1]))
    piv = empty(name + "_Rot", hub, ROOT)
    p = Part(name + "_Blades")
    p.lathe([(0.0, 1.1), (0.55, 1.0), (0.62, 0.0), (0.55, -0.8), (0.32, -1.3), (0.0, -1.5)], hub, "M_Bronze", seg=20, axis='Y')
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(9):
            r = 0.6 + (PR - 0.6) * k / 8
            w = 1.15 * math.sin(math.pi * (0.12 + 0.82 * k / 8)) + 0.1
            pitch = math.radians(38 - 14 * k / 8)
            skew = 0.3 * (k / 8) ** 2
            row = []
            for side in (-1, -0.33, 0.33, 1):
                ang = a0 + s * (side * w / r * math.cos(pitch) + skew)
                row.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch) + 0.08 * (1 - side * side),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], "M_Bronze", smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], "M_Bronze", smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)


def rudder(name, s):
    ys = -109.0
    stock = Vector((s * SX, ys, hull_bot_z(SX, ys) - 0.1))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    ztop = stock.z - 0.2
    for z, ch in ((ztop, 5.0), (ztop - 3.5, 4.8), (-10.5, 4.3)):
        y0 = ys + 1.2
        th = 0.55
        rp.append([(s * SX + xx * th * ch / 5.0, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.6)), stock - Vector((0, 0, 0.4)), 0.35, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
