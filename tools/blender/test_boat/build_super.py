# Test boat deck: aft lockers, aft frame (ladder-sided arch with a solid top), tow post, helm seat with backrest,
# faceted centre console with dash and windscreen, forward console seat, bow locker and samson post, stern rail.
# Spec section 3 (s = metres forward of the transom, Y = s - 4).
import math
from mathutils import Vector
from shipkit.geo import Part, root, fine, round_rect, offset_poly
from test_boatlib import (Y, S, deck_z, hull_bottom_z, DECK, sheer, hbo, collar_inner, collar_w, rblock, fillet, sweep_tube)

ROOT = root()
D0 = DECK - 0.01                                 # blocks start just below the deck sole (no coplanar bottoms)


def P(x, s, z):
    return Vector((x, Y(s), z))


# ------------------------------------------------------------------ aft lockers (raised step, centre walk-through)
lk = Part("Aft_Lockers")
xi = collar_inner(0.9) + 0.02
for sg in (-1, 1):
    x0, x1 = (0.27, xi) if sg > 0 else (-xi, -0.27)
    rblock(lk, x0, x1, 0.46, 1.35, D0, 0.58, "M_Gel", r=0.05, top_r=0.03)
rblock(lk, -0.42, 0.42, 1.62, 2.14, D0, 0.60, "M_Gel", r=0.05, top_r=0.03)        # centre box between frame and seat (ref1)
lk.build(parent=ROOT)
lids = Part("Aft_Locker_Lids")                   # flush hatch lids 15 mm proud, rounded
for sg in (-1, 1):
    xc = sg * 0.62
    rblock(lids, xc - 0.27, xc + 0.27, 0.62, 1.18, 0.575, 0.592, "M_NonSkid", r=0.04, top_r=0.008, k=2)
lids.build(parent=ROOT)

# ------------------------------------------------------------------ aft frame: two ladder sides + top loop and plate
fr = Part("Aft_Frame")
ZT = 2.08
for sg in (-1, 1):
    xb, xt = sg * 0.72, sg * 0.64                 # legs lean inboard ~3 deg
    for s in (0.58, 1.27):
        sweep_tube(fr, [P(xb, s, 0.56), P(xt, s, ZT - 0.03)], 0.030, "M_Frame", seg=12)
top = [P(x, s, ZT) for x, s in round_rect(-0.75, 0.75, 0.50, 1.35, 0.16, 5)]
sweep_tube(fr, top, 0.028, "M_Frame", seg=12, closed=True)
fr.box(P(0, 0.925, ZT - 0.004), (1.42, 0.77, 0.024), "M_Frame", bevel=0.01)
fr.build(parent=ROOT)
rungs = Part("Aft_Frame_Rungs")
for sg in (-1, 1):
    for z in (0.94, 1.30, 1.66):
        x = sg * (0.72 - 0.08 * (z - 0.60) / (ZT - 0.63))
        sweep_tube(rungs, [P(x, 0.58, z), P(x, 1.27, z)], 0.020, "M_Frame", seg=8)
sweep_tube(rungs, [P(-0.66, 0.58, 1.40), P(0.66, 0.58, 1.40)], 0.022, "M_Frame", seg=8)      # cross tube, aft face
fl = Part("Aft_Frame_Feet")
for sg in (-1, 1):
    for s in (0.58, 1.27):
        fl.cyl(P(sg * 0.72, s, 0.578), P(sg * 0.72, s, 0.594), 0.06, "M_Frame", seg=16)
fine(fl.build(parent=ROOT))
fine(rungs.build(parent=ROOT))

# ------------------------------------------------------------------ tow post
tp = Part("Tow_Post")
tp.cyl(P(0, 1.47, D0), P(0, 1.47, 0.97), 0.045, "M_Frame", seg=16)
tp.lathe([(0.045, 0.0), (0.052, 0.01), (0.052, 0.03), (0.0, 0.035)], P(0, 1.47, 0.97), "M_Frame", seg=16)
tp.build(parent=ROOT)
tpin = Part("Tow_Post_Pin")
tpin.cyl(P(-0.11, 1.47, 0.90), P(0.11, 1.47, 0.90), 0.016, "M_Steel", seg=10)
fine(tpin.build(parent=ROOT))

# ------------------------------------------------------------------ helm seat: moulded base, cushion, backrest
hs = Part("Helm_Seat")
rblock(hs, -0.45, 0.45, 2.20, 2.70, D0, 0.82, "M_Gel", r=0.05, top_r=0.025)
hs.box(P(0, 2.66, 0.45), (0.80, 0.10, 0.30), "M_Gel", bevel=0.02)      # toe kick shadow line (front face recess lip)
hs.build(parent=ROOT)
cu = Part("Helm_Cushions")
rblock(cu, -0.44, 0.44, 2.24, 2.69, 0.815, 0.90, "M_Vinyl", r=0.07, top_r=0.035)
for sg in (-1, 1):                                 # backrest stanchions
    sweep_tube(cu, [P(sg * 0.30, 2.24, 0.88), P(sg * 0.30, 2.20, 1.05)], 0.016, "M_Steel", seg=8)
# backrest pad, leaning aft 8 deg
c = P(0, 2.185, 1.16)
cu.box(c, (0.88, 0.075, 0.32), "M_Vinyl", pitch=-8, bevel=0.03)
cu.build(parent=ROOT)

# ------------------------------------------------------------------ centre console: faceted pedestal, extruded across
co = Part("Console")
# tb1 critic K6 + ref3: the console box stands ~0.6 m above the collar and its screen/hoop ~1.05 m (was 0.10 lower)
CT = 1.36                                                                         # console top
DA = (3.10, 1.10)                                                                 # foot of the aft (dash) slope
prof = [(3.05, D0), (3.88, D0), (3.72, CT), (3.36, CT), DA]                        # (s, z) CCW seen from starboard


def ring_at(x, inset):
    q = offset_poly([(s, z) for s, z in prof], inset) if inset else prof
    return [(x, Y(s), z) for s, z in q]


# the (s, z) polygon is CCW in (s, z); offset_poly insets for CCW
co.rings([ring_at(-0.45, 0.035), ring_at(-0.42, 0.0), ring_at(0.42, 0.0), ring_at(0.45, 0.035)], "M_Gel")
co.build(parent=ROOT)
# dash panel on the aft slope (instrument face), 12 mm proud
da = Part("Dash")
a, b = Vector((Y(DA[0]), DA[1])), Vector((Y(3.36), CT))
t = (b - a).normalized(); n = Vector((-t.y, t.x))          # outward (aft-up) normal in (y, z)
if n.x > 0:
    n = -n
quad = []
for u, v in ((-0.36, 0.06), (0.36, 0.06), (0.36, 0.30), (-0.36, 0.30)):
    p = a + t * v + n * 0.012
    quad.append((u, p.x, p.y))
da.face(quad, "M_Dash")
da.face([(u, y - n.x * 0.012, z - n.y * 0.012) for u, y, z in reversed(quad)], "M_Gel")
da.build(parent=ROOT, recalc=False)
DASH_A, DASH_T, DASH_N = a, t, n

# ------------------------------------------------------------------ windscreen: bent frame round a smoked pane
ws = Part("Windscreen_Frame")
base_s, h, rake = 3.64, 0.42, math.radians(25)
ts = base_s - h * math.tan(rake)
WB = CT + 0.005                                 # windscreen base
pane = [P(-0.44, base_s, WB), P(-0.35, ts, WB + h), P(0.35, ts, WB + h), P(0.44, base_s, WB)]
sweep_tube(ws, fillet(pane, 0.06), 0.020, "M_Frame", seg=10)
for x in (-0.44, 0.44):                      # side wings back to the dash corners
    sweep_tube(ws, fillet([P(x, base_s, WB), P(x * 0.98, 3.42, WB + 0.075), P(x * 0.94, 3.30, WB + 0.01)], 0.05), 0.016, "M_Frame", seg=8)
ws.build(parent=ROOT)
# grab hoop (ref1/ref3): orange tube from the console's aft shoulders, up and over the windscreen, down to the console front
hp = Part("Console_Hoop")
for sg in (-1, 1):
    x = sg * 0.48
    sweep_tube(hp, fillet([P(x, 3.14, DA[1] + 0.06), P(x, 3.26, CT + 0.44), P(x * 0.96, 3.50, CT + 0.50),
                           P(x * 0.96, 3.64, CT + 0.36), P(x, 3.70, CT - 0.04)], 0.12), 0.022, "M_Frame", seg=10)
sweep_tube(hp, fillet([P(-0.46, 3.42, CT + 0.495), P(0.0, 3.43, CT + 0.52), P(0.46, 3.42, CT + 0.495)], 0.2), 0.022, "M_Frame", seg=10)
for sg in (-1, 1):                                    # foot pads on the console sides
    hp.box(P(sg * 0.468, 3.14, DA[1] + 0.06), (0.03, 0.07, 0.07), "M_Frame", bevel=0.01)
    hp.box(P(sg * 0.468, 3.70, CT - 0.04), (0.03, 0.07, 0.07), "M_Frame", bevel=0.01)
hp.build(parent=ROOT)
gl = Part("Windscreen_Glass")
gq = [P(-0.42, base_s - 0.01, WB + 0.01), P(0.42, base_s - 0.01, WB + 0.01), P(0.335, ts + 0.01, WB - 0.01 + h), P(-0.335, ts + 0.01, WB - 0.01 + h)]
gl.face(gq, "M_Screen")
gl.face(list(reversed(gq)), "M_Screen")
gl.build(parent=ROOT, recalc=False)

# ------------------------------------------------------------------ forward console seat (moulded box on the console front)
fs = Part("Fwd_Seat")
rblock(fs, -0.40, 0.40, 3.70, 4.35, D0, 0.72, "M_Gel", r=0.05, top_r=0.03)
fs.build(parent=ROOT)
fsl = Part("Fwd_Seat_Lid")
rblock(fsl, -0.34, 0.34, 3.90, 4.29, 0.715, 0.73, "M_NonSkid", r=0.04, top_r=0.008, k=2)
fsl.build(parent=ROOT)

# ------------------------------------------------------------------ bow locker / foredeck, following the collar
bl = Part("Bow_Locker")
ss = [6.45 + (7.95 - 6.45) * k / 14 for k in range(15)]
half = []
for s in ss:
    w = collar_w(s)
    half.append((max(0.0, hbo(s) - min(0.30, 0.65 * w)), s))
half[-1] = (0.0, half[-1][1])


def plan(inset_s, inset_x):
    st = [(max(0.0, x - inset_x), max(s, 6.45 + inset_s)) for x, s in half]
    st = [(x, s) for x, s in st]
    return [(x, Y(s)) for x, s in st] + [(-x, Y(s)) for x, s in reversed(st[:-1])]


ZB = 0.86
# bottom follows the deck and, forward where the hull narrows, the inside of the bottom (no box poking out under the nose)
rings = [[(x, y, min(ZB - 0.06, max(deck_z(S(y)) - 0.01, hull_bottom_z(x, S(y)) + 0.03))) for x, y in plan(0.0, 0.0)],
         [(x, y, ZB - 0.02) for x, y in plan(0.0, 0.0)],
         [(x, y, ZB) for x, y in plan(0.02, 0.0)]]
bl.rings(rings, "M_Gel")
bl.build(parent=ROOT)
bll = Part("Bow_Locker_Lid")
rblock(bll, -0.35, 0.35, 6.62, 7.22, ZB - 0.005, ZB + 0.01, "M_NonSkid", r=0.05, top_r=0.008, k=2)
bll.build(parent=ROOT)

# ------------------------------------------------------------------ samson post on the bow
bp = Part("Bow_Post")
bp.lathe([(0.05, 0.0), (0.05, 0.58), (0.058, 0.59), (0.058, 0.62), (0.0, 0.625)], P(0, 7.55, ZB - 0.02), "M_Frame", seg=16)
bp.build(parent=ROOT)
bpp = Part("Bow_Post_Pin")
bpp.cyl(P(-0.11, 7.55, 1.30), P(0.11, 7.55, 1.30), 0.016, "M_Steel", seg=10)
fine(bpp.build(parent=ROOT))

# ------------------------------------------------------------------ stern rail: double-bar guard over the engines
sr = Part("Stern_Rail")
zc = sheer(0.4)


def rail_path(dx, dz, back):
    half = [(1.02 - dx, 0.42, zc - 0.01), (1.02 - dx, -0.30, 1.36 + dz), (0.95 - dx, back, 1.40 + dz)]
    pts = [P(x, s, z) for x, s, z in half] + [P(-x, s, z) for x, s, z in reversed(half)]
    return fillet(pts, 0.16, 7)


sweep_tube(sr, rail_path(0.0, 0.0, -1.02), 0.026, "M_Frame", seg=12)
sr.build(parent=ROOT)
sr2 = Part("Stern_Rail_Lower")
sweep_tube(sr2, fillet([P(1.02, -0.02, 1.10), P(0.92, -0.88, 1.16), P(-0.92, -0.88, 1.16), P(-1.02, -0.02, 1.10)], 0.14, 6),
           0.018, "M_Frame", seg=10)
for x in (-0.6, 0.0, 0.6):                     # stand-offs between the bars
    sweep_tube(sr2, [P(x, -0.88, 1.16), P(x, -1.02, 1.40)], 0.014, "M_Frame", seg=8)
for sg in (-1, 1):
    sr2.cyl(P(sg * 1.02, 0.42, zc - 0.03), P(sg * 1.02, 0.42, zc + 0.012), 0.055, "M_Frame", seg=16)
fine(sr2.build(parent=ROOT))
