# Type 815G hull (spec 1): station-table loft to the lowest deck at each station, bulbous bow, skeg, bilge keels,
# twin shafts with rigged propellers (Prop_P/S_Rot) and a centreline rudder; then the high sides above the loft as
# pierced walls: the stern box round the mooring deck (stern slots + four transom openings) carrying the helideck,
# and the midbody strake with the four gallery slots carrying the 01 deck; bow bulwark.
import math
import numpy as np
from mathutils import Vector
from shipkit.hullform import propeller, rudder, bilge_keels, skeg, shaft
from shipkit.geo import Part, empty, rect, zrings
from type815lib import (H, ROOTNAME, Y_STERN, Y_BOW, STEP_YS, hb_de, deck_z, pierced_wall, stations_for, side_path,
                        Z_MOOR, Z_HELO, Z_GALL, Z_01, Y_MOOR, Y_MID0, Y_MID1, Y_STEP1)

ROOT = empty(ROOTNAME, (0, 0, 0))
H.build(ROOT, extra_stations=STEP_YS + [Y_MID1, Y_STEP1])

# ------------------------------------------------------------------ bulb (spec 1.3): egg, 3.2 dia, nose Y +62.5, centre Z -4.3
bulb = Part("Hull_Bulb")
prof = []
for k in range(17):
    t = k / 16.0                                   # 0 = buried tail, 1 = nose
    y = 54.0 + 8.5 * t
    r = 1.6 * math.sin(math.pi * 0.5 * min(1.0, t / 0.62)) ** 0.7 if t < 0.62 else 1.6 * math.sqrt(max(0.0, 1 - ((t - 0.62) / 0.38) ** 2))
    prof.append((max(r, 0.0), y))
prof[0] = (0.9, 54.0)
bulb.lathe(prof, (0, 0, -4.3), "M_Antifoul", seg=20, axis='Y')
bulb.build(parent=ROOT)

# ------------------------------------------------------------------ running gear (spec 1.4)
skeg(H, -40.0, -55.0, depth=1.0)
bilge_keels(H, -22.0, 22.0, depth=0.45)
app = Part("Hull_Appendages")
for nm, s in (("P", -1), ("S", 1)):
    hub = (s * 3.6, -58.0, -4.0)
    shaft(app, H, s * 3.6, -36.0, hub, boss_r=0.45, shaft_r=0.18)
    for zb, yb in ((-2.6, -56.2),):               # A-bracket legs to the hull
        app.cyl((s * 3.6, yb, -4.0), (s * 2.2, yb + 0.6, H.bot_z(2.2, yb + 0.6) - 0.05), 0.12, "M_Antifoul", seg=8)
        app.cyl((s * 3.6, yb, -4.0), (s * 4.9, yb + 0.6, H.bot_z(4.9, yb + 0.6) - 0.05), 0.12, "M_Antifoul", seg=8)
    propeller("Prop_" + nm, hub, 1.7, side=s, blades=4)
app.build(parent=ROOT)
rudder("Rudder_C", (0.0, -62.0, H.bot_z(0.0, -62.0) - 0.1), chord=3.0, span=3.6, side=1)

# ------------------------------------------------------------------ stern box (spec 1.4/1.5): mooring deck walls + helideck
CR = 0.6                                           # transom corner radius


def _stern_polyline():
    pts = []
    for y in np.linspace(Y_MOOR, Y_STERN + CR, 40):          # starboard side, forward -> aft
        pts.append((hb_de(y), y))
    hx = hb_de(Y_STERN + CR) - CR
    for k in range(1, 7):                                     # corner
        a = math.pi / 2 * k / 6
        pts.append((hx + CR * math.cos(a), Y_STERN + CR - CR * math.sin(a)))
    for x in np.linspace(hx, -hx, 30)[1:]:
        pts.append((x, Y_STERN))
    for k in range(1, 7):
        a = math.pi / 2 * k / 6
        pts.append((-hx - CR * math.sin(a), Y_STERN + CR - CR * math.cos(a)))
    for y in np.linspace(Y_STERN + CR, Y_MOOR, 40)[1:]:
        pts.append((-hb_de(y), y))
    return pts


SP = _stern_polyline()
SL = [0.0]
for a, b in zip(SP[:-1], SP[1:]):
    SL.append(SL[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))


def s_path(u):
    u = min(max(u, 0.0), SL[-1])
    i = max(0, min(len(SL) - 2, int(np.searchsorted(SL, u) - 1)))
    t = (u - SL[i]) / max(1e-9, SL[i + 1] - SL[i])
    return (SP[i][0] + (SP[i + 1][0] - SP[i][0]) * t, SP[i][1] + (SP[i + 1][1] - SP[i][1]) * t)


def s_in(u):
    x0, y0 = s_path(u - 0.02); x1, y1 = s_path(u + 0.02)
    tx, ty = x1 - x0, y1 - y0; L = math.hypot(tx, ty) or 1.0
    nx, ny = -ty / L, tx / L                                  # left of travel
    px, py = s_path(u)
    if nx * (0 - px) + ny * (-56.0 - py) < 0:
        nx, ny = -nx, -ny
    return nx, ny


def u_at_y(y, starboard=True):                                # path position of a side point
    best = None
    for k, (x, yy) in enumerate(SP):
        if (x > 0) == starboard and abs(yy - y) < 0.6:
            d = abs(yy - y)
            if best is None or d < best[0]:
                best = (d, SL[k])
    return best[1]


def u_at_x(x):                                                # path position on the transom
    for k, (xx, yy) in enumerate(SP[:-1]):
        if abs(yy - Y_STERN) < 1e-6 and abs(SP[k + 1][1] - Y_STERN) < 1e-6 and min(xx, SP[k + 1][0]) <= x <= max(xx, SP[k + 1][0]):
            return SL[k] + abs(xx - x)
    raise ValueError(x)


SLOT_Z = (2.7, 4.8)
holes = []
for st in (True, False):                                      # stern slots each side, Y -61.5 .. -48.0
    a, b = u_at_y(-48.0, st), u_at_y(-61.5, st)
    holes.append((min(a, b), max(a, b), SLOT_Z[0], SLOT_Z[1], 0.8))
for x0, x1 in ((5.6, 6.9), (2.0, 5.0), (-5.0, -2.0), (-6.9, -5.6)):   # transom openings (spec 1.4)
    a, b = u_at_x(x1), u_at_x(x0)
    holes.append((min(a, b), max(a, b), SLOT_Z[0], SLOT_Z[1], 0.5))
stern = Part("Hull_Stern")
pierced_wall(stern, s_path, s_in, sorted(set(stations_for(0.0, SL[-1], holes, step=0.8)) | set(SL)), Z_MOOR, Z_HELO, holes, t=0.2,
             m="M_Hull", caps=True)
# helideck slab 5.2 .. 5.4 inside the walls
inner = [(x + s_in(u)[0] * 0.2, y + s_in(u)[1] * 0.2) for u, (x, y) in zip(SL, SP)]
heli = Part("Helideck")
heli.rings([[(x, y, Z_HELO - 0.2) for x, y in reversed(inner)], [(x, y, Z_HELO) for x, y in reversed(inner)]], "M_HeloDeck")
heli.build(parent=ROOT)
stern.build(parent=ROOT, weld=0.002, recalc=False)

# ------------------------------------------------------------------ midbody strake (spec 1.5): four gallery slots, 01 deck
SLOTS = [(-37.0, -23.8), (-22.6, -9.4), (-8.2, 5.0), (6.2, 19.4)]
U0, U1 = Y_MID0 + 0.05, Y_STEP1


def mid_top(u):
    if u <= 19.8:
        return Z_01
    t = (u - 19.8) / (Y_STEP1 - 19.8)
    return Z_01 + (deck_z(Y_STEP1) + 0.02 - Z_01) * t


mid = Part("Hull_Strake")
for s in (1, -1):
    path, inward = side_path(s)
    hs = [(a, b, 4.7, 6.9, 0.8) for a, b in SLOTS]
    pierced_wall(mid, path, inward, stations_for(U0, U1, hs, step=1.0), lambda u: deck_z(u) if u > Y_MID1 else Z_GALL,
                 mid_top, hs, t=0.2, m="M_Hull", reveal_m="M_Hull", caps=True)
mid.build(parent=ROOT, weld=0.002, recalc=False)

# 01 deck slab over the galleries (6.9 .. 7.4) between the wall inner faces, aft bulkhead down to the helideck walkways
deck01 = Part("Deck01")
ys = np.linspace(U0, 19.8, 30)
half = [(hb_de(y) - 0.2, y) for y in ys]
ring_lo = [(x, y, 6.9) for x, y in half] + [(-x, y, 6.9) for x, y in reversed(half)]
ring_hi = [(x, y, Z_01) for x, y in half] + [(-x, y, Z_01) for x, y in reversed(half)]
deck01.rings([ring_lo, ring_hi], "M_Deck")
deck01.build(parent=ROOT)
bh = Part("Hull_AftBulkhead")                                  # Y -38 step face from the helideck walkways to the 01 deck
w = hb_de(U0)
bh.box((0, U0 + 0.1, (Z_HELO + 6.9) / 2), (2 * w - 0.02, 0.2, 6.9 - Z_HELO), "M_Hull")
bh.build(parent=ROOT)

# gallery: dark inner wall (spec: 1.6 m walkway), forward end plates; walkway floor = loft deck 4.4
gal = Part("Gallery")
XI = 6.55
gal.box((0, (U0 + 0.2 + 19.6) / 2, (Z_GALL + 6.9) / 2), (2 * XI, 19.6 - U0 - 0.2, 6.9 - Z_GALL), "M_GalleryWall")
for s in (1, -1):
    gal.box((s * (XI + hb_de(19.6) - 0.2) / 2, 19.7, (Z_GALL + 6.9) / 2), (hb_de(19.6) - 0.2 - XI, 0.2, 6.9 - Z_GALL), "M_GalleryWall")
gal.build(parent=ROOT)

# ------------------------------------------------------------------ bow bulwark (spec 1.3): Y +57 -> stem, 0 -> 1.2 high
BW = []
for y in np.linspace(57.0, 64.85, 24):
    BW.append((hb_de(y), y))
BW = BW + [(-x, y) for x, y in reversed(BW)]
BL = [0.0]
for a, b in zip(BW[:-1], BW[1:]):
    BL.append(BL[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))


def b_path(u):
    i = max(0, min(len(BL) - 2, int(np.searchsorted(BL, u) - 1)))
    t = (u - BL[i]) / max(1e-9, BL[i + 1] - BL[i])
    return (BW[i][0] + (BW[i + 1][0] - BW[i][0]) * t, BW[i][1] + (BW[i + 1][1] - BW[i][1]) * t)


def b_in(u):
    x, y = b_path(u)
    x0, y0 = b_path(max(0, u - 0.05)); x1, y1 = b_path(min(BL[-1], u + 0.05))
    tx, ty = x1 - x0, y1 - y0; L = math.hypot(tx, ty) or 1.0
    nx, ny = -ty / L, tx / L
    if nx * (0 - x) + ny * (56.0 - y) < 0:
        nx, ny = -nx, -ny
    return nx, ny


def b_h(u):
    x, y = b_path(u)
    return deck_z(y) + 1.2 * min(1.0, max(0.0, (y - 57.0) / 3.0)) ** 0.8 + 0.02


bwp = Part("Bulwark_Bow")
pierced_wall(bwp, b_path, b_in, list(np.linspace(0.0, BL[-1], 80)), lambda u: deck_z(b_path(u)[1]) - 0.02, b_h, [], t=0.15,
             m="M_Hull", caps=True)
bwp.build(parent=ROOT, weld=0.002, recalc=False)
