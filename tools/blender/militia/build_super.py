# Militia vessel superstructure (spec 2): main deckhouse A (full breadth, sides flush with the shell above the blue line),
# boat deck plate B with the forward veranda over the well deck, wheelhouse C (window band leaning forward under a brow,
# 45 deg chamfer down to D at its after end), after block D, compass deck E (roof of C), funnel deck F (roof of D),
# twin side-by-side funnels with sloped caps. NOTE: ref1 shows the PORT side (bow at image left), so items the spec
# lists as "starboard, seen" are built on port (SEEN = -1) and the unseen side gets the inferred items.
import math
from mmlib import Part, hb_de, offset_poly, ROOTNAME, BLUE_TOP, HOUSE_Y0, HOUSE_Y1, round_rect
import bpy

ROOT = bpy.data.objects[ROOTNAME]
SEEN = -1
BOAT = 4.3            # boat deck (top of A)
COMPASS = 8.2         # compass deck (roof of C)
FUNNEL_DK = 7.45      # funnel deck (roof of D); spec 6.9, raised to the rail line in ref1


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


def crect(y0, y1, hx, c):
    return [(-hx + c, y0), (hx - c, y0), (hx, y0 + c), (hx, y1 - c), (hx - c, y1), (-hx + c, y1), (-hx, y1 - c), (-hx, y0 + c)]


def side_ring(y0, y1, n=8, inset=0.0, out=0.0):
    """CCW plan ring whose sides follow the hull side (hb_de) from y0 to y1, with 0.05 rounded-off corners."""
    ys = [y0 + (y1 - y0) * k / n for k in range(n + 1)]
    st = [(hb_de(y) - inset + out, y) for y in ys]
    return st + [(-x, y) for x, y in reversed(st)]


def slab(part, poly, z0, z1, m="M_Super"):
    zrings(part, [(z0, poly), (z1, poly)], m)


# ------------------------------------------------------------------ A: main deckhouse, flush with the shell
A = Part("House_A")
slab(A, side_ring(HOUSE_Y0, HOUSE_Y1, 10, 0.004), BLUE_TOP - 0.02, BOAT - 0.1)
A.build(parent=ROOT)

# ------------------------------------------------------------------ B: boat deck plate (0.1 m, overhangs aft 0.5) + veranda
B = Part("Boat_Deck")
half = [(hb_de(y) + 0.04, y) for y in (-25.5, -25.0, -22.0, -18.0, -12.0, -8.0)] + [(hb_de(-5.0) + 0.04, -5.0), (3.6, -5.0), (3.6, 1.3)]
plan = half + [(-x, y) for x, y in reversed(half)]
# concave plan (veranda step): loft as strips across the ship (rings of 4)
rings = []
for (x, y) in half[:-2]:
    rings.append([(-x, y, BOAT - 0.1), (x, y, BOAT - 0.1), (x, y, BOAT), (-x, y, BOAT)])
B.rings(rings, "M_Super")
B.rings([[(-3.6, y, BOAT - 0.1), (3.6, y, BOAT - 0.1), (3.6, y, BOAT), (-3.6, y, BOAT)] for y in (-5.02, 1.3)], "M_Super")
B.build(parent=ROOT)

# ------------------------------------------------------------------ C: wheelhouse; window band leans 8 deg forward under a brow
T8 = math.tan(math.radians(8))
CF = -3.4            # wheelhouse front (spec -2.0; ref1 via the fitted camera)
CW = 3.6
WIN0, WIN1 = 6.4, 7.5


def c_front(z):
    return CF + max(0.0, min(z, WIN1) - WIN0) * T8


def c_aft(z):
    return -13.0 + max(0.0, z - (FUNNEL_DK + 0.3)) * 1.0           # 45 deg chamfer down onto the funnel deck


def c_plan(z, inset=0.0):
    f, a = c_front(z) - inset, c_aft(z) + inset
    w = CW - inset
    c = 0.3
    return [(-w + c, a), (w - c, a), (w, a + c), (w, f - c), (w - c, f), (-w + c, f), (-w, f - c), (-w, a + c)]


C = Part("Wheelhouse")
zs = [BOAT - 0.02, WIN0 - 0.05, WIN0, WIN1, WIN1 + 0.05, FUNNEL_DK + 0.3, COMPASS - 0.2]
zrings(C, [(z, c_plan(z)) for z in zs])
C.build(parent=ROOT)
E = Part("Compass_Deck")              # roof with the brow: overhangs 0.6 forward and 0.15 at the sides
ep = crect(c_aft(COMPASS) - 0.05, c_front(COMPASS) + 0.6, CW + 0.15, 0.35)
slab(E, ep, COMPASS - 0.2, COMPASS)
E.build(parent=ROOT)

# ------------------------------------------------------------------ D: after block and its roof (funnel deck)
D = Part("House_D")
slab(D, crect(-24.5, -12.9, CW, 0.3), BOAT - 0.02, FUNNEL_DK - 0.12)
D.build(parent=ROOT)
F = Part("Funnel_Deck")
slab(F, crect(-24.6, -12.85, CW + 0.08, 0.32), FUNNEL_DK - 0.12, FUNNEL_DK)
F.build(parent=ROOT)

# ------------------------------------------------------------------ funnels: twin casings side by side, sloped caps
FX, FY = 2.45, -16.4   # spec Y -15.0; ref1 puts the casings ~1.4 m further aft
for s, tag in ((-1, "P"), (1, "S")):
    fn = Part("Funnel_" + tag)
    poly = round_rect(s * FX - 0.75, s * FX + 0.75, FY - 1.3, FY + 1.3, 0.15, 3)
    slab(fn, poly, FUNNEL_DK - 0.02, 10.25)
    # cap: thin plate overhanging 0.5 forward, sloping up aft 10.2 -> 10.7
    cap = []
    for y, z in ((FY + 1.8, 10.2), (FY - 1.35, 10.7)):
        cap.append(None)
    cx0, cx1 = s * FX - 0.8, s * FX + 0.8
    y0, y1 = FY - 1.4, FY + 1.8
    z0, z1 = 10.7, 10.2
    fn.rings([[(cx0, y0, z0 - 0.06), (cx1, y0, z0 - 0.06), (cx1, y1, z1 - 0.06), (cx0, y1, z1 - 0.06)],
              [(cx0, y0, z0), (cx1, y0, z0), (cx1, y1, z1), (cx0, y1, z1)]], "M_Super")
    # side webs under the overhang
    for xx in (cx0 + 0.02, cx1 - 0.02):
        fn.face([(xx, FY + 1.3, 10.25), (xx, y1, z1 - 0.06), (xx, FY + 1.3, z1 - 0.06 + 0.02)], "M_Super")
    fn.build(parent=ROOT)
print("super done")
