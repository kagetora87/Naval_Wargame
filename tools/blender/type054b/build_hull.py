# Type 054B hull (spec 2): one constant-topology loft of station sections with one hard knuckle at the deck edge,
# near-vertical transom, bulbous sonar bow, bilge keels, stabiliser fins, shafts, A-brackets,
# rigged propellers (Prop_P/S) and spade rudders (Rudder_P/S).
import math
import numpy as np
from jklib import Part, section, transom_y, keel_z, STEM_WL, Y_BOW, empty, rotm, HB_WL
from mathutils import Vector

ROOT = empty("Type054B", (0, 0, 0))


def stations():
    ys = list(np.arange(-72.4, -40.0, 1.6)) + list(np.arange(-40.0, 40.0, 2.5)) + list(np.arange(40.0, 73.0, 0.9))
    ys += [STEM_WL - 0.3, STEM_WL + 0.3, 73.2, 73.45]
    return sorted(set(round(y, 3) for y in ys))


def full_ring(y, yfun=None):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, yfun(z) if yfun else y, z) for x, z in full]


hull = Part("Hull")
rings = [full_ring(-72.9, transom_y)] + [full_ring(y) for y in stations()]
hull.rings(rings, "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- bulbous sonar bow: teardrop Y 60..71, centre Z -4.3, 3.6 m wide, 4.0 m deep, lowest Z -6.3 (spec 2.2)
bulb = Part("Hull_Bulb")
rb = []
N = 18
for k in range(N + 1):
    t = k / N
    yy = 58.5 + 12.5 * t
    # teardrop: blunt nose forward, long taper aft into the forefoot
    s = math.sin(math.pi * (0.03 + 0.97 * t) ** 0.62) ** 0.75 if k < N else 0.0
    w = max(0.04, 1.8 * s)
    hz = max(0.04, 2.0 * s)
    zc = -4.3 + 1.6 * (1 - t) ** 3          # neck rises aft into the hull bottom
    ring = []
    for i in range(20):
        a_ = 2 * math.pi * i / 20
        ring.append((w * math.cos(a_), yy, zc + hz * math.sin(a_)))
    rb.append(ring)
bulb.rings(rb, "M_Antifoul", smooth=True)
bulb.build(parent=ROOT)

# ---- appendages
app = Part("Hull_Appendages")
for s in (-1, 1):
    # bilge keel along the turn of the bilge, Y -18..+8
    pts = []
    for y in np.linspace(-18, 8, 9):
        sec = section(y)
        x, z = sec[7]
        pts.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(pts[:-1], pts[1:]):
        app.box(((s * (x0 + x1) / 2 + s * 0.25), (y0 + y1) / 2, (z0 + z1) / 2 - 0.2), (0.06, abs(y1 - y0) + 0.02, 0.6), "M_Antifoul", roll=-s * 40)
    # stabiliser fins: 2.8 m span, 1.6 m chord, 35 deg below horizontal, at Y +12 and -22
    for yf in (12.0, -22.0):
        sec = section(yf); x, z = sec[6]
        c = Vector((s * (x + 1.1), yf, z - 0.8))
        app.box(c, (2.8, 1.6, 0.18), "M_Antifoul", roll=s * 35, bevel=0.07)
    # shaft from the hull bottom to the hub, A-bracket
    app.cyl((s * 2.6, -42, keel_z(-42) + 0.4), (s * 4.0, -63.3, -3.3), 0.25, "M_Metal", seg=12)
    for dx in (-1, 1):
        top = Vector((s * (4.0 + dx * 1.2), -61.6, keel_z(-61.6) + 0.6 if keel_z(-61.6) < -1.5 else -1.0))
        bot = Vector((s * 4.0, -61.8, -3.25))
        mid = (top + bot) / 2; L = (top - bot).length
        d = (top - bot).normalized()
        app.cyl(bot, top, 0.12, "M_Antifoul", r1=0.08, seg=8)
    app.cyl((s * 4.0, -61.3, -3.3), (s * 4.0, -62.4, -3.3), 0.42, "M_Antifoul", seg=14)
app.build(parent=ROOT)


# ---- propellers: 5 blades, 4.0 m, hub on the shaft axis (rigged Prop_P / Prop_S spin about the shaft)
def propeller(name, s):
    hub = Vector((s * 4.0, -64.0, -3.3))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.cyl(hub + Vector((0, 0.7, 0)), hub - Vector((0, 0.6, 0)), 0.42, "M_Bronze", r1=0.22, seg=16)
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(7):
            r = 0.38 + 1.62 * k / 6
            w = 0.55 * math.sin(math.pi * (0.12 + 0.82 * k / 6)) + 0.06
            pitch = math.radians(38 - 14 * k / 6)
            row = []
            for side in (-1, -0.33, 0.33, 1):
                ang = a0 + s * side * w / r * math.cos(pitch)
                row.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch) + 0.04 * (1 - side * side),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], "M_Bronze", smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], "M_Bronze", smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)


def rudder(name, s):
    stock = Vector((s * 4.0, -68.5, -0.2))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch in ((-0.25, 2.6), (-1.9, 2.55), (-3.6, 2.3)):
        y0 = -68.5 + ch * 0.32
        th = 0.20
        rp.append([(s * 4.0 + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.6)), stock - Vector((0, 0, 0.3)), 0.16, "M_Antifoul", seg=10)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)
print("hull verts", len(H.data.vertices))
