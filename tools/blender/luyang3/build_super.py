# Type 052D superstructure (spec 2): forward base (CIWS platform), the octagonal bridge block whose sides are the hull
# plating carried up (flush, 8 deg lean) with the four array diagonals, the tapered integrated mast, uptake house,
# funnel with its tray and two uptakes, aft radar house and tower, and the hangar block (full-beam lower tier, centred
# upper tier) with the wings that sweep down to the flight deck. Openings (hangar room, door, boat bays) are cut in post.py.
import math
from lylib import Part, deck_z, empty, wall_x, TL, offset_poly, UPPER_DECK, FLIGHT_DECK, HANGAR_FACE, on_wall, bridge_half, T8, S2
import bpy

ROOT = bpy.data.objects["Luyang3"]
T6, T10 = (math.tan(math.radians(a)) for a in (6, 10))


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


def mirror_ring(half):
    """half = starboard points going forward (aft -> front, x > 0); returns a CCW ring (from above)."""
    return list(half) + [(-x, y) for x, y in reversed(half)]


# ------------------------------------------------------------------ Tier A: forward base and CIWS platform (spec 2.2)
def tierA_half(z, inset=0.0):
    yf = 33.2 - T8 * (z - 6.8) - inset
    c = 4.0 + yf - T8 * (z - 6.8) * (S2 - 1) - inset * S2          # chamfer line x + y = c, leaning 8 deg along its normal
    xc, yc = on_wall(c - 0.0, z, 1, 29.0)
    xf = c - yf
    pts = []
    for k in range(6):
        y = 22.6 + (yc - 22.6) * k / 5
        pts.append((wall_x(y, z) - inset, y))
    pts.append((xf, yf))
    return pts


ta = Part("Fwd_Base")
zrings(ta, [(z, mirror_ring(tierA_half(z))) for z in (6.75, 8.8, 11.0)])
ta.build(parent=ROOT)


# ------------------------------------------------------------------ Tier B: bridge block (spec 2.2), rings from lylib.bridge_half
tb = Part("Bridge_Block")
BAND0, BAND1, ROOF = 16.3, 18.0, 18.3
zrings(tb, [(8.75, mirror_ring(bridge_half(8.75))), (BAND0, mirror_ring(bridge_half(BAND0))),
            (BAND0, mirror_ring(bridge_half(BAND0, 0.25))), (BAND1, mirror_ring(bridge_half(BAND1, 0.25))),
            (BAND1, mirror_ring(bridge_half(BAND1, -0.08))), (ROOF, mirror_ring(bridge_half(ROOF, -0.08)))])
tb.build(parent=ROOT)

# bridge roof bulwark, 0.9 m open ring plate on the roof edge
bw = Part("Bridge_Bulwark")
outer = mirror_ring(bridge_half(ROOF, -0.08)[1:])
inner = mirror_ring([(x - 0.12, y - (0.12 if y > 15 else -0.12)) for x, y in bridge_half(ROOF, -0.08)[1:]])
bw.rings([[(x, y, ROOF - 0.02) for x, y in outer], [(x, y, ROOF + 0.9) for x, y in outer]], "M_Super", cap0=False, cap1=False)
bw.rings([[(x, y, ROOF + 0.9) for x, y in outer], [(x, y, ROOF + 0.9) for x, y in inner], [(x, y, ROOF) for x, y in inner]],
         "M_Super", cap0=False, cap1=False)
bw.build(parent=ROOT)

# small deckhouse on the roof for the gun fire-control radar (spec 2.2): Y 10 .. 14.5, half 2.2, roof 20.4
fc = Part("FC_House")
zrings(fc, [(ROOF - 0.05, rect(9.6, 14.5, 2.2)), (20.4, rect(9.6, 14.5 - 0.25, 2.2 - 0.25))])
fc.build(parent=ROOT)


# ------------------------------------------------------------------ integrated mast (spec 2.3)
def mast_rect(z):
    t = max(0.0, (z - ROOF) / (27.0 - ROOF))
    y0 = 4.94 + 0.5 * t
    y1 = 10.0 - 1.5 * t
    hx = 2.5 - 1.6 * t
    return rect(y0, y1, hx)


ms = Part("Mast")
zrings(ms, [(UPPER_DECK - 0.05, mast_rect(UPPER_DECK)), (ROOF, mast_rect(ROOF)), (27.0, mast_rect(27.0))])
ms.build(parent=ROOT)

# ------------------------------------------------------------------ uptake house and funnel (spec 2.4)
def xloft(name, prof, hx0, lean, z0=UPPER_DECK, m="M_Super"):
    """Block extruded across the ship from a (y, z) side profile; walls lean inboard by `lean`."""
    p = Part(name)
    tl = math.tan(math.radians(lean))
    hx = lambda z: hx0 - tl * (z - z0)
    p.rings([[(-hx(z), y, z) for y, z in prof], [(hx(z), y, z) for y, z in prof]], m)
    return p


# critic 2: ridge roof running fore-aft, sloping to both sides (ref1, ref2, ref6), not a flat-topped box
up = Part("Uptake_House")
EAVE, RIDGE = 11.3, 12.6
hxu = lambda z: 4.5 - T6 * (z - UPPER_DECK)
gsec = [(hxu(UPPER_DECK - 0.05), UPPER_DECK - 0.05), (hxu(EAVE), EAVE), (0.0, RIDGE), (-hxu(EAVE), EAVE), (-hxu(UPPER_DECK - 0.05), UPPER_DECK - 0.05)]
up.rings([[(x, y, z) for x, z in gsec] for y in (3.7, -3.0)], "M_Super")
up.build(parent=ROOT)

FUN_TOP = 15.2


def funnel_ring(z, inset=0.0):
    t = (z - UPPER_DECK) / (FUN_TOP - UPPER_DECK)
    y0 = -13.3 + 0.9 * t + inset
    y1 = -3.0 - 1.0 * t - inset
    hx = 4.3 - T6 * (z - UPPER_DECK) - inset
    return rect(y0, y1, hx)


fn = Part("Funnel")
zrings(fn, [(UPPER_DECK - 0.05, funnel_ring(UPPER_DECK - 0.05)), (FUN_TOP - 0.7, funnel_ring(FUN_TOP - 0.7)),
            (FUN_TOP, funnel_ring(FUN_TOP))], cap1=False)
o = [(x, y, FUN_TOP) for x, y in funnel_ring(FUN_TOP)]
w = [(x, y, FUN_TOP) for x, y in funnel_ring(FUN_TOP, 0.3)]
fn.rings([o, w], "M_Super", cap0=False, cap1=False)                             # rim
fn.rings([w, [(x, y, FUN_TOP - 0.9) for x, y in funnel_ring(FUN_TOP, 0.3)]], "M_FunnelTop", cap0=False, cap1=True)   # tray
fn.build(parent=ROOT)

ut = Part("Funnel_Uptakes")
for x in (-1.5, 1.5):
    c = (x, -6.2, 0)
    ut.lathe([(1.25, FUN_TOP - 0.95), (1.25, 17.3), (1.1, 17.3), (1.1, 16.6), (0.0, 16.6)], c, "M_Exhaust", seg=32)
    for k in range(5):                                                         # stiffening rings
        zr = FUN_TOP + 0.1 + k * 0.42
        ut.lathe([(1.25, zr), (1.32, zr + 0.03), (1.32, zr + 0.11), (1.25, zr + 0.14)], c, "M_Exhaust", seg=32, caps=False)
ut.build(parent=ROOT)

# ------------------------------------------------------------------ aft radar house and tower (spec 2.5)
ah = Part("Radar_House")
ah.prism([(-5.5, -27.9), (5.5, -27.9), (5.5, -17.1), (3.5, -15.1), (-3.5, -15.1), (-5.5, -17.1)], UPPER_DECK - 0.05, 11.0, "M_Super", lean=6)
ah.build(parent=ROOT)
rt = Part("Radar_Tower")
zrings(rt, [(10.95, rect(-22.6, -19.3, 1.6)), (15.7, rect(-22.6 + 0.3, -19.3 - 0.3, 1.2))])
rt.build(parent=ROOT)

# ------------------------------------------------------------------ hangar block (spec 2.7, 3)
LOW_TOP, UP_TOP = 11.1, 13.6


def hangar_half(z):
    """Starboard half ring of the lower tier at height z: the flush wall from the hangar face forward to the sloped
    front face (30 deg: Y -35.8 at the upper deck, -37.1 at the roof)."""
    yfr = -35.8 if z <= UPPER_DECK else -35.8 - (z - UPPER_DECK) * 1.3 / (LOW_TOP - UPPER_DECK)
    pts = []
    for k in range(9):
        y = HANGAR_FACE + (yfr - HANGAR_FACE) * k / 8
        pts.append((wall_x(y, z), y))
    return pts


hb = Part("Hangar_Lower")
zrings(hb, [(z, mirror_ring(hangar_half(z))) for z in (FLIGHT_DECK - 0.05, UPPER_DECK, LOW_TOP)])
hb.build(parent=ROOT)

hu = Part("Hangar_Upper")
zrings(hu, [(LOW_TOP - 0.05, rect(HANGAR_FACE, -37.7, 3.6)), (UP_TOP, rect(HANGAR_FACE, -37.7 - 0.27, 3.6 - T6 * 2.55))])
hu.build(parent=ROOT)

# wings: the side plating carried aft of the hangar face, sweeping down to the flight deck (concave quarter curve)
wg = Part("Hangar_Wings")
for s in (-1, 1):
    rings = []
    ys = [HANGAR_FACE + 0.02, -56.9] + [-56.9 - 2.8 * k / 10 for k in range(1, 11)]
    for y in ys:
        u = min(1.0, max(0.0, (-56.9 - y) / 2.8))
        zt = LOW_TOP - 5.6 * (1 - math.sqrt(max(0.0, 1 - u * u))) if y < -56.9 else LOW_TOP
        zt = max(zt, FLIGHT_DECK + 0.03)
        xo = wall_x(y, zt); xb = wall_x(y, FLIGHT_DECK - 0.05)
        ring = [(xb, y, FLIGHT_DECK - 0.05), (xo, y, zt), (xo - 0.3, y, zt), (xb - 0.3, y, FLIGHT_DECK - 0.05)]
        if s < 0:
            ring = [(-x, yy, zz) for x, yy, zz in reversed(ring)]
        rings.append(ring)
    wg.rings(rings, "M_Super")
wg.build(parent=ROOT)

# critic 2: the flush side plating carries on past the bridge and the aft block as thin fairings that sweep down in a
# concave curve to rail height (ref1, ref6, ref17), instead of stopping at a plain vertical edge
def side_fairing(name, y_hi, y_lo, z_hi, z_lo=UPPER_DECK + 1.1, n=12):
    fp = Part(name)
    for s in (-1, 1):
        rings = []
        for k in range(n + 1):
            u = k / n
            y = y_hi + (y_lo - y_hi) * u
            zt = z_lo + (z_hi - z_lo) * (1 - u) ** 2
            xo = wall_x(y, zt); xb = wall_x(y, UPPER_DECK - 0.05)
            ring = [(xb, y, UPPER_DECK - 0.05), (xo, y, zt), (xo - 0.3, y, zt), (xb - 0.3, y, UPPER_DECK - 0.05)]
            if s < 0:
                ring = [(-x, yy, zz) for x, yy, zz in reversed(ring)]
            rings.append(ring)
        fp.rings(rings, "M_Super")
    fp.build(parent=ROOT)


side_fairing("Bridge_Fairing", 9.6, 4.6, 11.0)
side_fairing("Aft_Fairing", -37.0, -31.0, LOW_TOP)
print("super done")
