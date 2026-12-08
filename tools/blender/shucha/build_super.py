# Shucha II superstructure (spec 2): forward deckhouse (A), full-beam link (B), two-deck main block (C) with the 03
# deck overhang and the 45 deg side fashion plates, wheelhouse (D) with its three-facet forward-leaning front, the
# full-beam block under the lifeboat recesses (C2), funnel casing (E), wedge funnel (F), the 02 platform over the
# covered 01 space (P), aft tower with the roll-up shutter (G, opening cut in post.py), flight control cabin (H),
# centre strip casing between the boat wells, full-beam flight deck with concave fillets, forecastle bulwark.
# Every athwartships size is kx() of the spec value (shlib.K, published beam).
import math
from shlib import (Part, kx, hb_de, z01, D01, D02, D03, D04, MAIN, WELL_Y0, WELL_Y1, STRIP, FD_SLAB, offset_poly,
                   ROOTNAME, side_x, Y_STERN)
import bpy

ROOT = bpy.data.objects[ROOTNAME]


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


def crect(y0, y1, hx, c):
    return [(-hx + c, y0), (hx - c, y0), (hx, y0 + c), (hx, y1 - c), (hx - c, y1), (-hx + c, y1), (-hx, y1 - c), (-hx, y0 + c)]


def side_ring(y0, y1, n=8, inset=0.0):
    """CCW plan ring whose sides follow the hull side (hb_de) from y0 to y1."""
    ys = [y0 + (y1 - y0) * k / n for k in range(n + 1)]
    st = [(hb_de(y) - inset, y) for y in ys]
    return st + [(-x, y) for x, y in reversed(st)]


def slab(part, poly, z0, z1, m="M_Super"):
    zrings(part, [(z0, poly), (z1, poly)], m)


# ------------------------------------------------------------------ A: forward deckhouse
A = Part("Fwd_House")
slab(A, rect(13.3, 21.3, kx(4.2)), D01 - 0.05, D02)
A.build(parent=ROOT)

# ------------------------------------------------------------------ B: full-beam link (flush with the hull side), C: main block
B = Part("Link_Block")
slab(B, side_ring(8.65, 13.3, 6, 0.005), D01 - 0.05, D02)
B.build(parent=ROOT)
C = Part("Main_Block")
slab(C, side_ring(-7.1, 8.65, 10, 0.005), D01 - 0.05, D03 - 0.25)
C.build(parent=ROOT)
# 03 deck: overhangs 0.25 at the sides and the front, continues aft over the funnel casing (E)
D3 = Part("Deck03")
hw3 = hb_de(0.0) + 0.25
slab(D3, rect(-7.1, 8.9, hw3), D03 - 0.25, D03)
slab(D3, rect(-17.2, -7.05, kx(2.5) + 0.25), D03 - 0.25, D03)
D3.build(parent=ROOT)
# 45 deg fashion plates on the 02 deck at the front of C, flush with the hull side (2.7 m rise)
FP = Part("Fashion_Plates")
for s in (-1, 1):
    pts = []
    for y, z in ((8.65, D02 - 0.02), (8.65 + 2.7, D02 - 0.02), (8.65, D03 - 0.25)):
        x = hb_de(y)
        pts.append((x, y, z))
    ring_o = [(s * x, y, z) for x, y, z in pts]
    ring_i = [(s * (x - 0.15), y, z) for x, y, z in pts]
    if s < 0:
        ring_o, ring_i = ring_o[::-1], ring_i[::-1]
    FP.rings([ring_o, ring_i], "M_Super")
FP.build(parent=ROOT)

# ------------------------------------------------------------------ D: wheelhouse (front leans forward 12 deg, 45 deg corner facets)
T12 = math.tan(math.radians(12))
WH = kx(5.0)


def wh_plan(z):
    f = 3.6 + T12 * (z - D03)                   # front face moves forward with height
    c = 1.7
    return [(-WH, -3.7), (WH, -3.7), (WH, f - c), (WH - c, f), (-WH + c, f), (-WH, f - c)]


D = Part("Wheelhouse")
WB0, WB1 = 12.45 - 0.06, 12.45 + 1.1 + 0.06    # sh1 critic: taller panes      # window band (recessed 0.1)
zrings(D, [(D03 - 0.02, wh_plan(D03 - 0.02)), (WB0, wh_plan(WB0)), (WB0, offset_poly(wh_plan(WB0), 0.1)),
           (WB1, offset_poly(wh_plan(WB1), 0.1)), (WB1, wh_plan(WB1)), (D04 - 0.2, wh_plan(D04 - 0.2))])
D.build(parent=ROOT)
DR = Part("Wheelhouse_Roof")
slab(DR, offset_poly(wh_plan(D04 - 0.2), -0.1), D04 - 0.2, D04)        # sh3: 0.2 lip hid the sign from above
# 0.5 fascia above the front windows, slightly bowed (carries the characters, spec 2.1)
DR.build(parent=ROOT)

# ------------------------------------------------------------------ C2: full-beam block under the lifeboat recesses, P: 02 platform
C2 = Part("Aft_Block")
slab(C2, side_ring(-13.9, -7.1, 6, 0.005), D01 - 0.05, D02 - 0.25)
slab(C2, rect(-17.2, -13.85, kx(4.2)), MAIN - 0.02, D02 - 0.25)                   # covered 01 space under the platform
C2.build(parent=ROOT)
P = Part("Deck02_Aft")
slab(P, side_ring(-17.2, -7.1, 8, 0.005), D02 - 0.25, D02)
P.build(parent=ROOT)

# ------------------------------------------------------------------ E: funnel casing, F: wedge funnel (profile points, spec 2.2)
E = Part("Funnel_Casing")
slab(E, rect(-17.2, -7.1, kx(2.5)), D02 - 0.02, D03 - 0.25)
E.build(parent=ROOT)
FW = kx(2.3)
PROF = [(-7.4, D03), (-8.2, 16.2), (-13.0, 16.9), (-11.8, 15.1), (-12.4, D03)]      # (y, z) clockwise seen from starboard
F = Part("Funnel")
F.rings([[(FW, y, z) for y, z in PROF], [(-FW, y, z) for y, z in PROF]], "M_Super")
F.build(parent=ROOT)

# ------------------------------------------------------------------ centre strip casing between the wells, flight deck
CS = Part("Strip_Casing")
slab(CS, rect(-32.0, WELL_Y1 + 0.02, kx(STRIP)), MAIN - 0.02, D01)
slab(CS, rect(WELL_Y0, -32.0, kx(STRIP)), MAIN - 0.02, D01 - FD_SLAB)        # under the flight deck slab (no coplanar tops)
CS.build(parent=ROOT)


def fd_half():
    """Starboard half of the flight deck plan, aft -> forward: full beam to Y -35.7, concave fillet to the strip at -32."""
    pts = [(side_x(y, 5.8) - 0.01, y) for y in (Y_STERN, -46.0, -42.0, -38.0, WELL_Y0)]
    x0, y0 = side_x(WELL_Y0, 5.8) - 0.01, WELL_Y0
    x1, y1 = kx(STRIP), -32.0
    for k in range(1, 9):
        a = (math.pi / 2) * k / 8
        pts.append((x1 + (x0 - x1) * (1 - math.sin(a)), y0 + (y1 - y0) * (1 - math.cos(a))))
    return pts


FD = Part("Flight_Deck")
h = fd_half()
plan = [(x, y) for x, y in h] + [(-x, y) for x, y in reversed(h)]
# the plan is concave at the fillets: loft it as strips between port and starboard points (rings of 4)
rings = []
for (x, y) in h:
    rings.append([(-x, y, D01 - FD_SLAB), (x, y, D01 - FD_SLAB), (x, y, D01), (-x, y, D01)])
FD.rings(rings, "M_Super")
FD.build(parent=ROOT)

# ------------------------------------------------------------------ G: aft tower, its roof deck; H: flight control cabin
G = Part("Aft_Tower")
slab(G, rect(-23.7, -17.2, kx(2.6)), D01 - 0.02, D03 - 0.25)
slab(G, rect(-24.0, -16.6, kx(3.6)), D03 - 0.25, D03)
G.build(parent=ROOT)
H = Part("Control_Cabin")
slab(H, crect(-22.9, -18.3, kx(2.3), 0.6), D03 - 0.02, 14.05)
slab(H, offset_poly(crect(-22.9, -18.3, kx(2.3), 0.6), -0.15), 14.05, 14.2)
H.build(parent=ROOT)

# ------------------------------------------------------------------ forecastle bulwark: 0.5 m, wraps the stem for 3 m
BW = Part("Bulwark")
ys = [46.0 + k * 0.25 for k in range(12)] + [48.9]
for s in (-1, 1):
    rings = []
    for y in ys:
        x = max(0.02, hb_de(y)); z = z01(y)
        r = [(x, y, z - 0.02), (x, y, z + 0.5), (x - 0.12, y, z + 0.5), (x - 0.12, y, z - 0.02)]
        r = [(s * max(0.0, a), b, c) for a, b, c in r]
        if s < 0:
            r = r[::-1]
        rings.append(r)
    BW.rings(rings, "M_Super")
BW.build(parent=ROOT)
print("super done")
