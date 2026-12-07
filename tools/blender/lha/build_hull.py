# LHA hull (spec 2): one constant-topology loft of station sections (slab sides, flared bow, flat transom),
# bulbous bow, bilge keels, shafts, A-brackets, rigged propellers (Prop_P/S) and spade rudders (Rudder_P/S),
# the deck-edge soffit and the stern galleries (fantail Z 11.5, upper gallery Z 15.5).
import math
import numpy as np
from lhalib import ELEV_S_Y, ELEV_P_Y, fine, round_rect, Part, section, keel_z, STEM_WL, empty, rotm, HB_WL, hull_hb, Z_TOP, FD_HW, Z_FAN, Z_GAL, Y_BHD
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
SOFFIT_GAPS = {1: [(ELEV_S_Y - 7.4, ELEV_S_Y + 7.4), (-47.5, 9.5), (-126.5, -117.0)], -1: [(ELEV_P_Y - 7.4, ELEV_P_Y + 7.4), (-126.5, -117.0)]}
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

# ---- stern (lha_stern_spec.md): a staircase under the trimmed flight deck (Y -123.5): stern bulkhead at Y -123
# (the hull cut face, post.py), upper gallery balcony Z 17.1 carrying the aft ESSM, fantail Z 14.0 open to the sky
# at its starboard end (aft CIWS), port-quarter RAM sponson Z 17.1 on two lightened plate knees, starboard quarter
# sponson Z 17.0 on tube struts. Nothing is open into the hull: the old two-storey hollow box is gone.
st = Part("Stern_Galleries")
YT = -126.5
ZF, ZG, YB = Z_FAN, Z_GAL, Y_BHD


def slab(poly, z0, z1, m="M_Hull"):
    st.rings([[(x, y, z0) for x, y in poly], [(x, y, z1) for x, y in poly]], m)


def wall(xa, ya, xb, yb, z0, z1, t=0.22, m="M_Hull"):
    d = Vector((xb - xa, yb - ya, 0)); L = d.length
    st.box(((xa + xb) / 2, (ya + yb) / 2, (z0 + z1) / 2), (L + 0.04, t, z1 - z0), m, yaw=-math.degrees(math.atan2(d.y, d.x)))


# fantail: deck slab Z 12..14 overhanging the transom 2 m
fan = round_rect(-15.9, 15.9, -128.5, YB + 0.02, 1.5)
slab(fan, 12.0, ZF)
# (the slab underside at Z 12 is the overhang: the mooring recesses at Z 10.4..11.8 stay visible below it, ref3)
# bulwark 1.2 m, with rail openings (port, centre, starboard CIWS notch); side bulwarks run forward to the bulkhead
OPEN = [(-12.9, -10.6), (-5.1, 5.1), (10.4, 13.1)]
ring = [p for p in fan]
for (xa, ya), (xb, yb) in zip(ring, ring[1:] + ring[:1]):
    if ya > YB - 0.1 and yb > YB - 0.1:
        continue                                                            # the bulkhead side
    xm = (xa + xb) / 2
    if (ya + yb) / 2 < -128.3 and any(o0 < xm < o1 for o0, o1 in OPEN):
        continue
    wall(xa, ya, xb, yb, ZF, ZF + 1.2)
# split the long aft bulwark run at the openings
for x0, x1 in [(-14.4, -12.9), (-10.6, -5.1), (5.1, 10.4), (13.1, 14.4)]:
    wall(x0, -128.39, x1, -128.39, ZF, ZF + 1.2)
st.box((11.75, -128.75, ZF - 0.15), (2.7, 0.6, 0.3), "M_Hull")                 # CIWS notch step-out
st.box((0.0, -128.7, 13.25), (10.2, 0.4, 0.3), "M_Hull")                     # centre ledge under the rail opening
for k in range(11):
    st.box((-5.0 + k, -128.62, 13.0), (0.08, 0.3, 0.3), "M_Hull")
# upper gallery balcony (Z 17.1): port part 2.5 m deep, centre/starboard part 4 m deep; knees underneath
ESSM_C, BUMP_R = (0.0, -126.8), 1.25          # aft ESSM sits on a rounded bump of the balcony, clear of the deck overhang
_a0 = math.asin((-127.0 - ESSM_C[1]) / BUMP_R)   # angle where the bump meets the straight edge at Y -127
bump = [(ESSM_C[0] + BUMP_R * math.cos(t), ESSM_C[1] + BUMP_R * math.sin(t)) for t in np.linspace(_a0, -math.pi - _a0, 17)]
gal = [(-7.0, YB + 0.02), (-7.0, -125.5), (-3.6, -125.5), (-3.6, -127.0)] + bump[::-1] + [(7.1, -127.0), (7.1, YB + 0.02)]
st.rings([[(x, y, ZG - 0.35) for x, y in reversed(gal)], [(x, y, ZG) for x, y in reversed(gal)]], "M_Hull")
st.rings([[(ESSM_C[0] + r * math.cos(t), ESSM_C[1] + r * math.sin(t), ZG + h) for t in np.linspace(_a0, -math.pi - _a0, 17)]
          for r, h in ((BUMP_R - 0.12, 0.0), (BUMP_R - 0.12, 0.12), (BUMP_R + 0.03, 0.12), (BUMP_R + 0.03, -0.38))], "M_Hull", closed=False)   # toe coaming + bump fascia
for x0, x1 in ((-3.6, -1.23), (1.23, 7.1)):                                  # fascia (straight edges)
    st.box(((x0 + x1) / 2, -127.0, ZG - 0.55), (x1 - x0, 0.06, 0.4), "M_Hull")
for x in (-6.0, -2.2, 1.8, 5.6):              # clear of the doors and lockers below
    yo = -125.3 if x < -3.6 else -126.8
    st.rings([[(x - 0.06, YB, ZG - 0.35), (x - 0.06, yo, ZG - 0.35), (x - 0.06, YB, ZG - 2.2)],
              [(x + 0.06, YB, ZG - 0.35), (x + 0.06, yo, ZG - 0.35), (x + 0.06, YB, ZG - 2.2)]], "M_Hull")
st.lathe([(1.0, -0.02), (1.0, 0.3), (0.0, 0.3)], (ESSM_C[0], ESSM_C[1], ZG), "M_Hull", seg=24)   # ESSM plinth (module flange r 0.95)
st.box((7.6, (YB - 124.0) / 2, ZG - 0.175), (1.0, YB + 124.0 + 0.02, 0.35), "M_Hull")   # ladder landing, starboard end
# equipment house on the port end of the gallery (joins the RAM sponson)
st.box((-8.65, -124.5, ZG + 1.15), (3.3, 3.0, 2.3), "M_Super", bevel=0.12)
st.box((-8.65, -126.02, ZG + 1.2), (2.4, 0.06, 1.6), "M_FitDark")
# port-quarter RAM sponson (Z 17.1): 10.2 x 5 m, overhangs the side shell 5 m; plate knees (post.py cuts the holes)
ram_poly = round_rect(-20.5, -10.3, -128.0, YB + 0.02, 0.5)
slab(ram_poly, ZG - 0.35, ZG)
st.rings([[(x, -128.0 + 0.3, ZG - 1.2) for x in (-20.2, -15.9)] + [(-15.9, -128.0 + 0.3, ZG - 0.35), (-20.2, -128.0 + 0.3, ZG - 0.35)],
          [(x, YB - 0.3, ZG - 1.2) for x in (-20.2, -15.9)] + [(-15.9, YB - 0.3, ZG - 0.35), (-20.2, YB - 0.3, ZG - 0.35)]], "M_Hull")  # edge beam
wall(-14.5, -127.9, -10.3, -127.9, ZG, ZG + 1.1, t=0.15)                      # solid bulwark, inboard aft edge
for k in range(7):
    st.box((-14.2 + 0.65 * k, -128.0, ZG + 0.55), (0.06, 0.08, 1.1), "M_Hull")
st.build(parent=ROOT)
kn = Part("Stern_Knees")
for y in (-127.3, -123.6):
    kn.rings([[(-15.95, y - 0.075, ZG - 0.37), (-19.6, y - 0.075, ZG - 0.37), (-15.95, y - 0.075, 13.0)],
              [(-15.95, y + 0.075, ZG - 0.37), (-19.6, y + 0.075, ZG - 0.37), (-15.95, y + 0.075, 13.0)]], "M_Hull")
    kn.cyl((-19.6, y, ZG - 0.45), (-15.95, y, 13.1), 0.12, "M_Hull", seg=8)        # flange on the sloping edge
kn.build(parent=ROOT)
# starboard quarter sponson (Z 17.0) in the cut corner under the deck chamfer, on two raking tube struts
sq = Part("Sponson_Quarter_S")
sq.rings([[(x, y, 16.7) for x, y in round_rect(15.0, 18.0, YB + 0.02, -117.0, 0.6)], [(x, y, 17.0) for x, y in round_rect(15.0, 18.0, YB + 0.02, -117.0, 0.6)]], "M_Hull")
for y in (-122.3, -117.8):
    sq.cyl((16.2, y, 14.0), (17.6, y, 16.7), 0.14, "M_Hull", seg=8)
sq.build(parent=ROOT)
# stern bulkhead fittings: doors at the fantail and gallery, hose reels, lockers
bd = Part("Stern_Bulkhead_Fittings")
def bdoor(x, z):
    bd.box((x, YB - 0.03, z + 1.0), (1.05, 0.06, 2.0), "M_Fit")
    bd.box((x, YB - 0.07, z + 0.98), (0.82, 0.04, 1.75), "M_FitDark")
    for dz in (0.5, 1.45):
        bd.box((x + 0.33, YB - 0.1, z + dz), (0.12, 0.04, 0.05), "M_Metal")
for x in (-12.0, -4.0, 4.0, 9.0):
    bdoor(x, ZF)
bdoor(5.0, ZG)
for x in (-8.0, 1.0, 12.5):
    bd.box((x, YB - 0.25, ZF + 1.0), (0.9, 0.5, 1.6), "M_Super", bevel=0.05)
    bd.box((x, YB - 0.51, ZF + 1.4), (0.35, 0.03, 0.3), "M_Red")
bd.box((-1.5, YB - 0.04, ZG + 1.6), (0.5, 0.05, 0.35), "M_Red")
# inclined ladder from the gallery's starboard end down to the fantail
for dx in (-0.4, 0.4):
    bd.cyl((7.6 + dx, -126.0, ZF), (7.6 + dx, -124.0, ZG), 0.04, "M_Fit", seg=6)
    bd.cyl((7.6 + dx, -126.1, ZF + 1.0), (7.6 + dx, -124.1, ZG + 1.0), 0.025, "M_Fit", seg=6)
    bd.cyl((7.6 + dx, -124.1, ZG - 0.02), (7.6 + dx, -124.1, ZG + 1.02), 0.03, "M_Fit", seg=6)      # landing posts
    bd.cyl((7.6 + dx, -126.1, ZF - 0.02), (7.6 + dx, -126.1, ZF + 1.02), 0.03, "M_Fit", seg=6)
for k in range(11):
    t = (k + 0.5) / 11
    bd.box((7.6, -126.0 + 2.0 * t, ZF + (ZG - ZF) * t), (0.75, 0.22, 0.04), "M_Fit")
fine(bd.build(parent=ROOT))

# transom fittings: guide slots (raised lips), mooring chock rims
tr = Part("Transom_Fittings")
for x in (-12.5, 12.5):
    for dx in (-0.35, 0.35):
        tr.box((x + dx, YT - 0.06, 5.2), (0.12, 0.14, 10.6), "M_Hull")
for x in (-13.6, -12.2, 12.2, 13.6):
    tr.lathe([(0.48, 0.0), (0.48, 0.25), (0.36, 0.25), (0.36, 0.05), (0.0, 0.05)], (x, YT, 11.1), "M_Hull", seg=16, axis='Y', yaw=180)
fine(tr.build(parent=ROOT))

print("hull verts", len(H.data.vertices))
