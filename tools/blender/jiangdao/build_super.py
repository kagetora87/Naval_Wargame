# Type 056A superstructure (spec 2): lower forward deckhouse (A) with its three-facet sloped front, pilothouse (B),
# faceted pyramid mast tower (C), funnel with its black top (E), aft deckhouse (F) carrying the HHQ-10 roof and the
# torpedo compartments, the side fins that sweep down to the flight deck (G), the aft radar pylon (H), the light sill (I)
# and the flush side bulwarks (well side, the rising triangle at the bridge front, forecastle bulwark).
# Every outer side face is the hull side plane carried up (wall_x, 9 deg lean). Openings are cut in post.py.
import math
from jdlib import (Part, deck_z, wall_x, offset_poly, FLIGHT_DECK, WELL_DECK, BRIDGE_DECK, AFT_ROOF, BULKHEAD, AFT_FRONT,
                   PILOT_ROOF, a_front_y, a_side_end, A_BASE, A_CX)
import bpy

ROOT = bpy.data.objects["Jiangdao"]


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


def crect(y0, y1, hx, c):
    """Rectangle with chamfered corners (c), CCW from above."""
    return [(-hx + c, y0), (hx - c, y0), (hx, y0 + c), (hx, y1 - c), (hx - c, y1), (-hx + c, y1), (-hx, y1 - c), (-hx, y0 + c)]


def mirror_ring(half):
    """half = starboard points going forward (aft -> front, x > 0); returns a CCW ring (from above)."""
    return list(half) + [(-x, y) for x, y in reversed(half)]


# ------------------------------------------------------------------ A: lower forward deckhouse
def a_half(z):
    xs, ys = a_side_end(z)
    pts = [(wall_x(13.0 + (ys - 13.0) * k / 7, z), 13.0 + (ys - 13.0) * k / 7) for k in range(8)]
    pts.append((A_CX, a_front_y(z)))
    return pts


A = Part("Fwd_House")
zrings(A, [(z, mirror_ring(a_half(z))) for z in (A_BASE, 5.5, BRIDGE_DECK)])
A.build(parent=ROOT)

# ------------------------------------------------------------------ B: pilothouse (window band recessed, eyebrow)
PB = [(-3.9, 14.5), (3.9, 14.5), (3.4, 19.5), (2.2, 22.2), (-2.2, 22.2), (-3.4, 19.5)]
T8 = math.tan(math.radians(8))
B0, BW0, BW1 = BRIDGE_DECK - 0.02, 8.25, 9.62   # critic 1: windows ~1.2 m tall (ref10)
B = Part("Pilothouse")
zrings(B, [(B0, PB), (BW0, offset_poly(PB, T8 * (BW0 - B0))), (BW0, offset_poly(PB, T8 * (BW0 - B0) + 0.14)),
           (BW1, offset_poly(PB, T8 * (BW0 - B0) + 0.14)), (BW1, offset_poly(PB, T8 * (BW1 - B0) - 0.16)),
           (PILOT_ROOF, offset_poly(PB, T8 * (BW1 - B0) - 0.16))])
B.build(parent=ROOT)

# ------------------------------------------------------------------ C: mast tower (truncated pyramid, 0.4 chamfers)
C = Part("Tower")
zrings(C, [(WELL_DECK - 0.05, crect(5.5, 14.5, 2.6, 0.4)), (12.3, crect(6.3, 14.3, 1.6, 0.35))])
zrings(C, [(12.25, crect(6.3, 11.0, 1.45, 0.3)), (16.8, crect(6.8, 9.0, 0.9, 0.2))])
C.build(parent=ROOT)

# ------------------------------------------------------------------ E: funnel, one taper, black top (split at FUN_BLACK), open top
from jdlib import FUN_TOP, FUN_BLACK, FUN_Z0, funnel_rect
fr_ = lambda z: rect(*funnel_rect(z))
E = Part("Funnel")
zrings(E, [(FUN_Z0, fr_(FUN_Z0)), (AFT_ROOF, fr_(AFT_ROOF)), (FUN_BLACK, fr_(FUN_BLACK))])
E.build(parent=ROOT)
EB = Part("Funnel_Black")
zrings(EB, [(FUN_BLACK, fr_(FUN_BLACK)), (FUN_TOP, fr_(FUN_TOP))], m="M_FunnelBlack", cap1=False)
y0, y1, hx = funnel_rect(FUN_TOP)
o = [(x, y, FUN_TOP) for x, y in rect(y0, y1, hx)]
w = [(x, y, FUN_TOP) for x, y in rect(y0 + 0.15, y1 - 0.15, hx - 0.15)]
EB.rings([o, w], "M_FunnelBlack", cap0=False, cap1=False)
EB.rings([w, [(x, y, FUN_TOP - 1.2) for x, y, _ in w]], "M_FunnelTop", cap0=False, cap1=True)
EB.build(parent=ROOT)

# ------------------------------------------------------------------ F: aft deckhouse (flush sides, vertical end faces)
def f_half(z):
    return [(wall_x(BULKHEAD + (AFT_FRONT - BULKHEAD) * k / 7, z), BULKHEAD + (AFT_FRONT - BULKHEAD) * k / 7) for k in range(8)]


F = Part("Aft_House")
fr = lambda z: [(x, y) for x, y in f_half(z)] + [(-x, y) for x, y in reversed(f_half(z))]
zrings(F, [(FLIGHT_DECK - 0.05, fr(FLIGHT_DECK - 0.05)), (AFT_ROOF, fr(AFT_ROOF))])
F.build(parent=ROOT)

# ------------------------------------------------------------------ G: side fins sweeping down to the flight deck
FIN_L = 4.6
G = Part("Side_Fins")
for s in (-1, 1):
    rings = []
    ys = [BULKHEAD + 0.02] + [BULKHEAD - FIN_L * (k / 20) ** 1.6 for k in range(1, 21)]
    for y in ys:
        u = min(1.0, max(0.0, (BULKHEAD - y) / FIN_L))
        # concave sweep (critic 1, ref1/3/5/12): steep at the roof, flaring out to a toe along the deck edge
        zt = FLIGHT_DECK + (AFT_ROOF - FLIGHT_DECK) * (1 - math.sqrt(max(0.0, 1 - (1 - u) ** 2)))
        zt = max(zt, FLIGHT_DECK + 0.03)
        xo = wall_x(y, zt); xb = wall_x(y, FLIGHT_DECK - 0.05)
        ring = [(xb, y, FLIGHT_DECK - 0.05), (xo, y, zt), (xo - 0.15, y, zt), (xb - 0.15, y, FLIGHT_DECK - 0.05)]
        if s < 0:
            ring = [(-x, yy, zz) for x, yy, zz in reversed(ring)]
        rings.append(ring)
    G.rings(rings, "M_Super")
G.build(parent=ROOT)

# ------------------------------------------------------------------ H: aft radar pylon, I: light sill
H = Part("Radar_Pylon")
zrings(H, [(AFT_ROOF - 0.05, crect(-15.6, -13.4, 1.0, 0.15)), (12.0, crect(-15.3, -13.7, 0.45, 0.08))])
H.build(parent=ROOT)
I = Part("Light_Sill")
I.box((0, BULKHEAD + 0.25, AFT_ROOF + 0.25), (7.2, 0.5, 0.5), "M_Super")
I.build(parent=ROOT)


# ------------------------------------------------------------------ flush side bulwarks (0.15 plate on the side plane)
def bulwark_loop(part, ys, top, base, s):
    rings = []
    for y in ys:
        zt, zb = top(y), base(y)
        xo, xb = wall_x(y, zt), wall_x(y, zb)
        ring = [(xb, y, zb), (xo, y, zt), (xo - 0.15, y, zt), (xb - 0.15, y, zb)]
        if s < 0:
            ring = [(-x, yy, zz) for x, yy, zz in reversed(ring)]
        rings.append(ring)
    part.rings(rings, "M_Super")


def well_top(y):
    if y < AFT_FRONT:
        return AFT_ROOF
    if y < AFT_FRONT + 1.1:
        return AFT_ROOF - (y - AFT_FRONT)                  # 45 deg chamfer down to the well side
    return BRIDGE_DECK


def fwd_top(y):
    if y <= 23.0:
        return BRIDGE_DECK
    if y <= 27.0:
        return BRIDGE_DECK + (4.85 - BRIDGE_DECK) * (y - 23.0) / 4.0
    return deck_z(y) + 1.0


_, YS_TOP = a_side_end(BRIDGE_DECK)
_, YS_BASE = a_side_end(A_BASE)


def fwd_base(y):
    """Bottom of the forward bulwark: the deck, or the edge where the deckhouse's corner facet meets the side."""
    if y >= YS_BASE:
        return deck_z(y) - 0.02
    t = (YS_BASE - y) / (YS_BASE - YS_TOP)
    return A_BASE + (BRIDGE_DECK - A_BASE) * t


BW = Part("Bulwark")
yw = [AFT_FRONT - 0.1, AFT_FRONT, AFT_FRONT + 0.4, AFT_FRONT + 0.8, AFT_FRONT + 1.1] + [AFT_FRONT + 1.1 + k * 1.5 for k in range(1, 15)]
yw = [y for y in yw if y < 13.05] + [13.05]
yf = [YS_TOP + (YS_BASE - YS_TOP) * k / 6 for k in range(7)] + [23.0 + k * 0.5 for k in range(9)] + [27.5 + k * 0.8 for k in range(21)] + [44.2]
yf = sorted(set(round(y, 3) for y in yf if y <= 44.2))
for s in (-1, 1):
    bulwark_loop(BW, yw, well_top, lambda y: max(deck_z(y), WELL_DECK) - 0.02 if y > -11 else WELL_DECK - 0.02, s)
    bulwark_loop(BW, yf, fwd_top, fwd_base, s)
BW.build(parent=ROOT)
print("super done")
