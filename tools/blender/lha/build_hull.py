# LHA hull (spec 2): one constant-topology loft of station sections (slab sides, flared bow, flat transom),
# bulbous bow, bilge keels, shafts, A-brackets, rigged propellers (Prop_P/S) and spade rudders (Rudder_P/S),
# the deck-edge soffit and the stern galleries (fantail Z 11.5, upper gallery Z 15.5).
import math
import numpy as np
from lhalib import ELEV_S_Y, ELEV_P_Y, fine, round_rect, Part, section, keel_z, STEM_WL, empty, rotm, HB_WL, hull_hb, Z_TOP, FD_HW
from mathutils import Vector
import bpy

ROOT = empty("LHA", (0, 0, 0))


def stations():
    ys = list(np.arange(-126.5, -95.0, 1.5)) + list(np.arange(-95.0, 40.0, 5.0)) + list(np.arange(40.0, 126.0, 1.25))
    ys += [126.2]
    return sorted(set(round(float(y), 3) for y in ys))


def full_ring(y):
    half = section(y)
    full = half + [(-x, z) for x, z in reversed(half[1:-1])]
    return [(x, y, z) for x, z in full]


hull = Part("Hull")
hull.rings([full_ring(y) for y in stations()], "M_Hull", smooth=True)
H = hull.build(parent=ROOT)

# ---- bulbous bow [G]: Y +106..+120, centre Z -5.0, 4.0 m wide, 4.5 m deep
bulb = Part("Hull_Bulb")
rb = []
N = 18
for k in range(N + 1):
    t = k / N
    yy = 104.0 + 16.0 * t
    s = math.sin(math.pi * (0.03 + 0.97 * t) ** 0.62) ** 0.75 if k < N else 0.0
    w = max(0.05, 2.0 * s); hz = max(0.05, 2.25 * s)
    zc = -5.0 + 2.6 * (1 - t) ** 3
    rb.append([(w * math.cos(2 * math.pi * i / 22), yy, zc + hz * math.sin(2 * math.pi * i / 22)) for i in range(22)])
bulb.rings(rb, "M_Antifoul", smooth=True)
bulb.build(parent=ROOT)

# ---- appendages: bilge keels, shafts, A-brackets
app = Part("Hull_Appendages")
for s in (-1, 1):
    pts = []
    for y in np.linspace(-40, 30, 11):
        x, z = section(y)[9]
        pts.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(pts[:-1], pts[1:]):
        app.box((s * ((x0 + x1) / 2 + 0.3), (y0 + y1) / 2, (z0 + z1) / 2 - 0.25), (0.08, abs(y1 - y0) + 0.02, 0.9), "M_Antifoul", roll=-s * 45)
    hub = Vector((s * 7.0, -113.0, -4.6))
    app.cyl((s * 4.5, -70, keel_z(-70) + 0.5), hub + Vector((0, 1.2, 0)), 0.38, "M_Metal", seg=14)
    for dx in (-1, 1):
        top = Vector((s * (7.0 + dx * 1.6), -111.4, keel_z(-111.4) + 0.4))
        app.cyl(hub + Vector((0, 1.6, 0)), top, 0.18, "M_Antifoul", r1=0.12, seg=8)
    app.cyl(hub + Vector((0, 2.1, 0)), hub + Vector((0, 1.0, 0)), 0.62, "M_Antifoul", seg=16)
    # skeg / shaft fairing
    app.box((s * 5.6, -88.0, keel_z(-88) - 0.2), (0.4, 26.0, 1.2), "M_Antifoul", bevel=0.15)
app.build(parent=ROOT)


def propeller(name, s):
    hub = Vector((s * 7.0, -113.6, -4.6))
    piv = empty(name, hub, ROOT)
    p = Part(name + "_Blades")
    p.cyl(hub + Vector((0, 0.6, 0)), hub - Vector((0, 0.9, 0)), 0.6, "M_Bronze", r1=0.3, seg=18)
    for b in range(5):
        a0 = 2 * math.pi * b / 5
        rows = []
        for k in range(8):
            r = 0.55 + 1.95 * k / 7
            w = 0.75 * math.sin(math.pi * (0.12 + 0.82 * k / 7)) + 0.08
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
    stock = Vector((s * 7.0, -120.0, keel_z(-120.0) + 0.3))
    piv = empty(name, stock, ROOT)
    p = Part(name + "_Blade")
    rp = []
    for z, ch in ((stock.z - 0.4, 3.6), (stock.z - 2.8, 3.5), (stock.z - 5.2, 3.1)):
        y0 = -120.0 + ch * 0.3
        th = 0.3
        rp.append([(s * 7.0 + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, "M_Antifoul", smooth=True)
    p.cyl(stock + Vector((0, 0, 0.8)), stock - Vector((0, 0, 0.4)), 0.22, "M_Antifoul", seg=12)
    p.build(parent=piv, pivot=stock)


for nm, s in (("Prop_P", -1), ("Prop_S", 1)):
    propeller(nm, s)
for nm, s in (("Rudder_P", -1), ("Rudder_S", 1)):
    rudder(nm, s)

# ---- deck-edge soffit (spec 2.3): plated slope from the side shell (Z 16) out under the catwalk (X 19.5, Z 18.4),
# interrupted at the elevators, the island overhang and the sponsons. Web brackets every 4 m.
SOFFIT_GAPS = {1: [(ELEV_S_Y - 7.4, ELEV_S_Y + 7.4), (-47.5, 9.5), (-126.5, -104.0)], -1: [(ELEV_P_Y - 7.4, ELEV_P_Y + 7.4), (-126.5, -117.0)]}
SOFFIT_END = 121.0
RECESS_S = [(-67.0, -59.5), (-40.0, -31.0)]       # starboard boat bay, side port (post.py)
RECESS_P = [(16.0, 24.0)]                          # port boat platform


def soffit_runs(s):
    runs = []; y = -126.0
    for a, b in sorted(SOFFIT_GAPS[s]):
        if a > y:
            runs.append((y, a))
        y = max(y, b)
    runs.append((y, SOFFIT_END))
    return runs


so = Part("Soffit")
br = Part("Soffit_Brackets")
for s in (-1, 1):
    for y0, y1 in soffit_runs(s):
        ys = np.linspace(y0, y1, max(2, int((y1 - y0) / 2.0) + 1))
        rings = []
        for y in ys:
            x16 = hull_hb(y, 16.0) - 0.05
            z16 = 16.0 if x16 > 15.0 else 16.0 + (15.0 - x16) * 0.12
            rings.append([(s * x16, y, z16), (s * 19.5, y, 18.35), (s * 19.5, y, 18.55), (s * (x16 - 0.3), y, 18.9)])
        if s < 0:
            rings = [list(reversed(r)) for r in rings]
        so.rings(rings, "M_Hull")
        for y in np.arange(y0 + 2.0, y1 - 1.0, 4.0):
            if any(r[0] - 0.5 < y < r[1] + 0.5 for r in (RECESS_S if s > 0 else RECESS_P)):
                continue
            x16 = hull_hb(y, 15.0)
            br.rings([[(s * x16, y - 0.06, 13.6), (s * x16, y - 0.06, 16.1), (s * 19.3, y - 0.06, 18.3), (s * (x16 + 0.6), y - 0.06, 14.2)],
                      [(s * x16, y + 0.06, 13.6), (s * x16, y + 0.06, 16.1), (s * 19.3, y + 0.06, 18.3), (s * (x16 + 0.6), y + 0.06, 14.2)]], "M_Hull")
so.build(parent=ROOT)
fine(br.build(parent=ROOT))

# ---- vertical fender strakes / downpipes on the side shell, every ~15 m (spec 2.2)
fs = Part("Hull_Strakes")
for s in (-1, 1):
    for y in (-100, -66, -27, -8, 22, 45, 66):
        if s > 0 and abs(y - ELEV_S_Y) < 7.6 or s < 0 and abs(y - ELEV_P_Y) < 7.6:
            continue
        if any(r[0] - 0.5 < y < r[1] + 0.5 for r in (RECESS_S if s > 0 else RECESS_P)):
            continue
        x = hull_hb(y, 8.0)
        fs.cyl((s * (x + 0.05), y, 2.0), (s * (hull_hb(y, 15.8) + 0.05), y, 15.8), 0.16, "M_Hull", seg=8, cap0=True)
fs.build(parent=ROOT)

# ---- stern galleries (spec 2.2): the hull block above Z 11.5 is recessed to Y -121 (post.py cuts it);
# fantail deck Z 11.5 overhangs the transom to Y -128.5 with a 1.2 m bulwark; upper gallery Z 15.5 from Y -127.
st = Part("Stern_Galleries")
YT = -126.5


# fantail deck slab with concave fairing below it to the transom
fan = round_rect(-15.9, 15.9, -128.5, -120.5, 1.4)
st.rings([[(x, y, 11.1) for x, y in fan], [(x, y, 11.5) for x, y in fan]], "M_Hull")
st.rings([[(x, -128.45 + 0.0, 11.1) for x in (-15.6, 15.6)] + [(15.6, YT + 0.1, 9.8), (-15.6, YT + 0.1, 9.8)],
          [(x, -128.45 + 0.0, 11.12) for x in (-15.6, 15.6)] + [(15.6, YT + 0.1, 9.82), (-15.6, YT + 0.1, 9.82)]], "M_Hull")
# centre balcony bulging aft
bal = [(x, y) for x, y in round_rect(-3.0, 3.0, -130.0, -127.5, 1.2)]
st.rings([[(x, y, 11.1) for x, y in bal], [(x, y, 11.49) for x, y in bal]], "M_Hull")   # 1 cm under the fantail top: no z-fight in the overlap
# bulwark 1.2 m around the fantail edge (aft side and corners)
edge = [p for p in fan if p[1] < -124.0]
edge = sorted(edge, key=lambda p: p[0])
for (xa, ya), (xb, yb) in zip(edge[:-1], edge[1:]):
    if abs(xa) < 3.0 and abs(xb) < 3.0:
        continue
    d = Vector((xb - xa, yb - ya, 0)); L = d.length
    yaw = -math.degrees(math.atan2(d.y, d.x))
    st.box(((xa + xb) / 2, (ya + yb) / 2, 12.1), (L + 0.08, 0.22, 1.2), "M_Hull", yaw=yaw)
for (xa, ya), (xb, yb) in zip(bal[:-1], bal[1:]):
    if ya < -127.4 and yb < -127.4:
        d = Vector((xb - xa, yb - ya, 0)); L = d.length
        st.box(((xa + xb) / 2, (ya + yb) / 2, 12.1), (L + 0.08, 0.22, 1.2), "M_Hull", yaw=-math.degrees(math.atan2(d.y, d.x)))
# upper gallery deck Z 15.5 (Y -127..-121) with equipment house on its port end
up = round_rect(-15.6, 8.3, -127.0, -120.8, 0.8)          # cut back to starboard: CIWS_Aft below
st.rings([[(x, y, 15.2) for x, y in up], [(x, y, 15.5) for x, y in up]], "M_Hull")
st.box((-12.6, -123.4, 17.15), (5.6, 4.6, 3.3), "M_Super", bevel=0.2)
# stern-gallery support pillars
for x in (-8.0, 8.0):
    st.box((x, -126.6, 13.4), (0.5, 0.5, 3.8), "M_Hull")
    st.box((x, -126.6, 17.35), (0.5, 0.5, 3.7), "M_Hull")
st.build(parent=ROOT)

# transom fittings: guide slots (raised lips), mooring chock rims
tr = Part("Transom_Fittings")
for x in (-12.5, 12.5):
    for dx in (-0.35, 0.35):
        tr.box((x + dx, YT - 0.06, 5.2), (0.12, 0.14, 10.6), "M_Hull")
for x in (-13.6, -12.2, 12.2, 13.6):
    tr.lathe([(0.48, 0.0), (0.48, 0.25), (0.36, 0.25), (0.36, 0.05), (0.0, 0.05)], (x, YT, 9.7), "M_Hull", seg=16, axis='Y', yaw=180)
fine(tr.build(parent=ROOT))

print("hull verts", len(H.data.vertices))
