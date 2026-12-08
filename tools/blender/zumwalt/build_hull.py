# Zumwalt hull (spec 1): one constant-topology loft of station sections: knife-edge inverse stem over a bulbous sonar dome,
# boot-top strip and hard chine at Z 0.6, straight topsides leaning in 9.3 deg, foredeck Z 10.7 stepping down to the
# flight deck Z 7.5 at Y -34 (inside the hangar block), flat transom leaning forward 8.6 deg. Bilge keels, shafts with
# bossings and struts, rigged 5-blade propellers (Prop_P/S) and spade rudders (Rudder_P/S).
import math
import numpy as np
from zwlib import (Part, section, body_keel, transom_y, empty, ROOTNAME, Y_STERN, Y_BOW, STEP_Y, APEX, STEM_CHINE)
from mathutils import Vector

ROOT = empty(ROOTNAME, (0, 0, 0))


def stations():
    ys = list(np.arange(-92.6, -80.0, 0.6)) + list(np.arange(-80.0, 60.0, 2.0)) + list(np.arange(60.0, 86.0, 0.8))
    ys += list(np.arange(86.0, 92.9, 0.35)) + [STEP_Y + 0.02, STEP_Y - 0.02, APEX, STEM_CHINE - 0.05, STEM_CHINE + 0.05, 89.0, 92.85]
    return sorted(set(round(y, 3) for y in ys if Y_STERN + 0.05 < y < Y_BOW))


def full_ring(y):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, max(y, transom_y(z)), z) for x, z in full]


hull = Part("Hull")
hull.rings([full_ring(Y_STERN)] + [full_ring(y) for y in stations()], "M_Hull", smooth=True)
H = hull.build(parent=ROOT)


def hull_bot_z(x, y):
    """Hull bottom z at |x| (from the section), 0.1 m into the plating."""
    s = section(y)
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(s[:-1], s[1:]):
        if x0 <= ax <= x1 and x1 > x0:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.1
    return body_keel(y) + 0.1


# ---- bilge keels (spec 1): Y +12 .. -34, 0.7 deep, 0.1 thick, on the turn of the bilge at about Z -5.5, normal to the shell
bk = Part("Hull_BilgeKeels")
for s in (-1, 1):
    rings = []
    ys = np.linspace(12.0, -34.0, 24)
    for k, y in enumerate(ys):
        sec = section(y)
        j = min(range(1, len(sec) - 1), key=lambda i: abs(sec[i][1] + 5.5))
        (x0, z0), (x1, z1) = sec[j - 1], sec[j + 1]
        t = Vector((x1 - x0, z1 - z0)).normalized()
        n = Vector((t.y, -t.x))                         # outward (x+, z-)
        px, pz = sec[j]
        d = 0.7 * min(1.0, k / 3.0, (len(ys) - 1 - k) / 3.0) + 0.02
        a = Vector((px, pz)) - n * 0.1
        b_ = Vector((px, pz)) + n * d
        th = Vector((-n.y, n.x)) * 0.05
        rings.append([(s * (a.x - th.x), y, a.y - th.y), (s * (b_.x - th.x), y, b_.y - th.y),
                      (s * (b_.x + th.x), y, b_.y + th.y), (s * (a.x + th.x), y, a.y + th.y)])
    bk.rings(rings, "M_Antifoul")
bk.build(parent=ROOT)

# ---- appendages (spec 1): shafts X +/-5.5, 0.6 diameter, from faired bossings at Y -58 to hubs at (-86, Z -3.6),
# a single-arm intermediate strut at Y -72 and a V-strut just ahead of the propeller
SX = 5.5
HUB = (-86.0, -3.6)
app = Part("Hull_Appendages")
for s in (-1, 1):
    y0 = -58.0
    z0 = hull_bot_z(SX, y0)
    p0 = Vector((s * SX, y0 + 1.0, z0 + 0.2))
    p1 = Vector((s * SX, HUB[0] + 0.7, HUB[1]))
    d = (p1 - p0).normalized()
    br = []
    for k in range(10):                                  # faired bossing, tapering into the shaft
        t = k / 9
        c = p0 + d * (7.0 * t)
        r = 0.32 + 0.55 * (1 - t) ** 1.4
        top = hull_bot_z(SX, c.y)
        zc = min(c.z, top - r * 0.3)
        br.append([(s * SX + r * math.cos(2 * math.pi * i / 14), c.y, zc + r * 1.15 * math.sin(2 * math.pi * i / 14)) for i in range(14)])
    app.rings(br, "M_Antifoul", smooth=True)
    app.cyl(p0 + d * 6.5, p1, 0.3, "M_Antifoul", seg=14)
    for frac, two in ((0.45, False), (0.92, True)):
        sp = p0.lerp(p1, frac)
        tops = [(s * (SX - 1.6), sp.y + 0.3)] + ([(s * (SX + 1.4), sp.y + 0.3)] if two else [])
        for tx, ty in tops:
            top = Vector((tx, ty, hull_bot_z(tx, ty)))
            app.cyl(sp, top, 0.17, "M_Antifoul", r1=0.14, seg=8)
        app.cyl(sp - d * 0.6, sp + d * 0.6, 0.42, "M_Antifoul", seg=16)          # strut barrel
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * SX, HUB[0], HUB[1]))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.lathe([(0.0, 0.7), (0.38, 0.62), (0.42, 0.0), (0.38, -0.55), (0.22, -0.9), (0.0, -1.0)], hub, "M_Bronze", seg=18, axis='Y')
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.38 + 1.32 * k / 7                      # 3.4 m diameter (spec 1)
            w = 0.62 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.06
            pitch = math.radians(38 - 14 * k / 7)
            skew = 0.35 * (k / 7) ** 2
            row = []
            for side in (-1, -0.33, 0.33, 1):
                ang = a0 + s * (side * w / r * math.cos(pitch) + skew)
                row.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch) + 0.05 * (1 - side * side),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], "M_Bronze", smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], "M_Bronze", smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)


def rudder(name, s):
    YS_ = -90.0
    stock = Vector((s * SX, YS_, min(-0.8, hull_bot_z(SX, YS_) - 0.05)))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch, rake in ((-0.8, 3.2, 0.0), (-3.05, 2.5, 0.45), (-5.3, 1.8, 0.9)):     # leading edge raked aft
        y0 = YS_ + 0.8 - rake
        th = 0.22
        rp.append([(s * SX + xx * th * ch / 3.2, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.3)), Vector((s * SX, YS_, -0.9)), 0.18, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
