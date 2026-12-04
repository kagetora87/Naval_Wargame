# DDG-51 Flight IIA hull: one constant-topology loft of station sections (spec 2), raked transom,
# sonar dome, bilge keels, shafts, struts, propellers and rudders.
import math
import numpy as np
from ddglib import Part, section, transom_y, keel_z, Y_STEP, STEM_WL, Y_BOW, empty, rotm
from mathutils import Vector

ROOT = empty("DDG51", (0, 0, 0))


def stations():
    ys = list(np.arange(-73.0, -40.0, 1.5)) + list(np.arange(-40.0, 40.0, 2.5)) + list(np.arange(40.0, 77.0, 1.0))
    ys += [Y_STEP - 0.25, Y_STEP + 0.25, STEM_WL - 0.3, STEM_WL + 0.3, 77.3, 77.6]
    ys = sorted(set(round(y, 3) for y in ys if not (Y_STEP - 0.25 < y < Y_STEP + 0.25)))
    return ys


def full_ring(y, yfun=None):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, yfun(z) if yfun else y, z) for x, z in full]


hull = Part("Hull")
rings = [full_ring(-74.1, transom_y)] + [full_ring(y) for y in stations()]
# the transom ring sits on the raked plane; nudge the first real stations forward of it where they overlap
hull.rings(rings, "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- sonar dome (SQS-53C): bulb forming the forefoot, Y 56..72.5, lowest Z -9.4; its top is inside the hull
dome = Part("Hull_SonarDome")
rings_d = []
for k in range(15):
    t = k / 14
    yy = 56.0 + 16.5 * t
    w = 2.5 * math.sin(math.pi * min(1.0, 0.04 + t * 1.25) ** 0.85) ** 0.6 if t < 0.995 else 0.05
    top = keel_z(min(yy, 69.0)) + 0.8
    bot = -9.4 + 2.6 * abs(t - 0.4) ** 1.6 / 0.6 ** 1.6 if t > 0.4 else -9.4 + 4.0 * (0.4 - t) ** 1.4 / 0.4 ** 1.4
    bot = min(bot, top - 0.3)
    w = max(0.05, w)
    ring = []
    for i in range(20):
        a_ = 2 * math.pi * i / 20
        zc = (top + bot) / 2; hz = (top - bot) / 2
        ring.append((w * math.cos(a_), yy, zc + hz * math.sin(a_)))
    rings_d.append(ring)
dome.rings(rings_d, "M_SonarDome", smooth=True)
dome.build(parent=ROOT)

# ---- appendages: bilge keels, shafts, struts, rudders, propellers
app = Part("Hull_Appendages")
for s in (-1, 1):
    # bilge keel: thin fin along the turn of the bilge
    pts = []
    for y in np.linspace(-25, 20, 10):
        sec = section(y)
        x, z = sec[5]
        pts.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(pts[:-1], pts[1:]):
        app.face([(s * x0, y0, z0), (s * (x0 + 0.5), y0, z0 - 0.4), (s * (x1 + 0.5), y1, z1 - 0.4), (s * x1, y1, z1)], "M_Antifoul")
    # shaft from the hull bottom to the propeller hub
    app.cyl((s * 3.2, -30, -6.0), (s * 4.6, -63.5, -5.6), 0.32, "M_Metal", seg=10)
    # A-bracket strut
    for dx in (-0.9, 0.9):
        app.box((s * (4.6 + dx * 0.6), -61.5, -4.2), (0.18, 1.2, 3.4), "M_Antifoul", roll=s * dx * 18)
    # 5-bladed propeller, 5.2 m
    hub = Vector((s * 4.6, -64.0, -5.6))
    app.cyl(hub + Vector((0, 0.6, 0)), hub - Vector((0, 0.7, 0)), 0.55, "M_Bronze", r1=0.3, seg=12)
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        blade = []
        for k in range(6):
            r = 0.5 + 2.1 * k / 5
            w = 0.55 * math.sin(math.pi * (0.15 + 0.85 * k / 5)) + 0.08
            pitch = math.radians(35 - 12 * k / 5)
            for side in (-1, 1):
                ang = a0 + side * w / r * math.cos(pitch)
                blade.append((hub.x + r * math.cos(ang), hub.y + side * w * math.sin(pitch), hub.z + r * math.sin(ang)))
        for k in range(5):
            q = [blade[2 * k], blade[2 * k + 1], blade[2 * k + 3], blade[2 * k + 2]]
            app.face(q, "M_Bronze", smooth=True)
    # spade rudder
    rp = []
    for z, ch in ((-1.6, 3.8), (-6.4, 3.0)):
        rp.append([(s * 4.6 - 0.22, -70.0 + ch * 0.35, z), (s * 4.6, -70.0 + ch * 0.4, z), (s * 4.6 + 0.22, -70.0 + ch * 0.35, z),
                   (s * 4.6 + 0.12, -70.0 - ch * 0.6, z), (s * 4.6 - 0.12, -70.0 - ch * 0.6, z)])
    app.rings(rp, "M_Antifoul")
app.build(parent=ROOT)
print("hull verts", len(H.data.vertices))
