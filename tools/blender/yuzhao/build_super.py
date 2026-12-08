# Type 071 superstructure (spec 3): one long flush slab carried up from the hull plating (Main_Block, Z 10.2 -> 17.6)
# with concave swept fairing walls at both ends, gun house and terrace forward, bridge house, upper house, tapered
# tower mast, mid deckhouse, twin funnel casings flush with the sides, aft deckhouse with the flight control bay.
import math
from yzlib import Part, deck_z, empty, wall_x, TL, HB_DE, MAIN_DECK, TOP_DECK, HANGAR_FACE
import bpy

ROOT = bpy.data.objects["Yuzhao"]
Z0 = MAIN_DECK - 0.05


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


def mirror_ring(half):
    """half = starboard points going forward (aft -> front, x > 0); returns a closed ring."""
    return list(half) + [(-x, y) for x, y in reversed(half)]


def wall_pts(y0, y1, z, n=10, inset=0.0):
    return [(wall_x(y0 + (y1 - y0) * k / (n - 1), z) - inset, y0 + (y1 - y0) * k / (n - 1)) for k in range(n)]


# ------------------------------------------------------------------ main flush slab Y HANGAR_FACE .. 48.5 (spec 3)
YA, YF = HANGAR_FACE, 48.5
mb = Part("Main_Block")
zrings(mb, [(z, mirror_ring(wall_pts(YA, YF, z, 16))) for z in (Z0, 13.0, TOP_DECK)])
mb.build(parent=ROOT)

# terrace Y 48.5 .. 54.2, Z 10.2 -> 15.2, set 0.4 inside the side fairing walls
tr = Part("Terrace")
zrings(tr, [(z, mirror_ring(wall_pts(YF - 0.05, 54.2, z, 5, inset=0.38))) for z in (Z0, 15.2)])
tr.build(parent=ROOT)


def fairing(name, y_top, y_foot, z_top):
    """Side fairing wall on the hull plane, 0.4 thick: concave quarter curve from (y_top, z_top) down to the deck at
    y_foot (spec 3: hollow sweep, vertical at the top, flat at the foot); the straight part runs from y_top inboard to
    the block. Built for both sides."""
    p = Part(name)
    sgn = 1 if y_foot > y_top else -1
    a = abs(y_foot - y_top)
    for s in (-1, 1):
        rings = []
        N = 14
        for k in range(N + 1):
            th = (math.pi / 2) * k / N
            y = y_foot - sgn * a * math.cos(th)
            zt = z_top - (z_top - MAIN_DECK) * math.sin(th)
            zt = max(zt, deck_z(y) + 0.06)
            zb = deck_z(y) - 0.05
            xo = wall_x(y, zb); xo2 = wall_x(y, zt)
            ring = [(xo, y, zb), (xo2, y, zt), (xo2 - 0.4, y, zt), (xo - 0.4, y, zb)]
            if s < 0:
                ring = [(-x, yy, z) for x, yy, z in reversed(ring)]
            rings.append(ring)
        if sgn > 0:
            rings = rings
        p.rings(rings, "M_Super")
    return p.build(parent=ROOT)


# forward: bulwark walls 16.3 high beside the terrace (Y 48.5 .. 55), sweeping down to the deck at Y 60
fw = Part("Fairing_Fwd_Straight")
for s in (-1, 1):
    rings = []
    for y in (YF - 0.3, 55.0):
        zb = deck_z(y) - 0.05
        ring = [(wall_x(y, zb), y, zb), (wall_x(y, 16.3), y, 16.3), (wall_x(y, 16.3) - 0.4, y, 16.3), (wall_x(y, zb) - 0.4, y, zb)]
        if s < 0:
            ring = [(-x, yy, z) for x, yy, z in reversed(ring)]
        rings.append(ring)
    fw.rings(rings, "M_Super")
fw.build(parent=ROOT)
fairing("Fairing_Fwd", 55.0, 60.0, 16.3)
# aft: from the top deck at the hangar face sweeping down to the flight deck at Y HANGAR_FACE - 7
fairing("Fairing_Aft", YA + 0.1, YA - 7.0, TOP_DECK)

# ------------------------------------------------------------------ gun house (spec 3): pentagon plan, 10.2 -> 14.1
gh = Part("Gun_House")
GP = [(-6.2, 54.0), (6.2, 54.0), (6.2, 58.5), (3.0, 71.5), (-3.0, 71.5), (-6.2, 58.5)]
zrings(gh, [(Z0, GP), (14.1, GP)])
gh.build(parent=ROOT)

# ------------------------------------------------------------------ bridge house 17.6 -> 21.3 (chamfered front corners)
BH = [(5.9, 21.0), (5.9, 41.6), (7.6, 43.3), (7.6, 46.3), (6.4, 47.5)]
bh = Part("Bridge_House")
br_ring = mirror_ring(BH)
zrings(bh, [(TOP_DECK - 0.05, br_ring), (19.25, br_ring)])
# window band recess 19.3 .. 20.3 (glass in the fittings), 0.25 deep at the front and round the corners
inset = [(x - 0.25 if y > 40 else x, y - 0.25 if y > 46 else y) for x, y in BH]
zrings(bh, [(19.25, mirror_ring(inset)), (20.35, mirror_ring(inset))])
zrings(bh, [(20.35, br_ring), (21.3, br_ring)])
bh.build(parent=ROOT)
# roof parapet 1.0 m
pp = Part("Bridge_Parapet")
outer = mirror_ring(BH)
inner = [(x - 0.15 if x > 0 else x + 0.15, y + (0.15 if y < 22 else -0.15 if y > 46 else 0)) for x, y in outer]
pp.rings([[(x, y, 21.28) for x, y in outer], [(x, y, 22.3) for x, y in outer]], "M_Super", cap0=False, cap1=False)
pp.rings([[(x, y, 22.3) for x, y in outer], [(x, y, 22.3) for x, y in inner], [(x, y, 21.3) for x, y in inner]], "M_Super", cap0=False, cap1=False)
pp.build(parent=ROOT)

# upper house 21.3 -> 24.0, front face sloped 10 deg (top aft)
uh = Part("Upper_House")
t10 = math.tan(math.radians(10))
zrings(uh, [(21.25, rect(28.0, 36.3, 3.15)), (24.0, rect(28.0, 36.3 - t10 * 2.75, 3.15))])
uh.build(parent=ROOT)

# tower mast 21.3 -> 32.5: base Y 22..28 x 5.0 wide, top Y 22..24.2 x 2.2; front raked, aft face vertical
tw = Part("Mast_Tower")
zrings(tw, [(21.25, [(-2.5, 22.0), (2.5, 22.0), (2.5, 28.0), (-2.5, 28.0)]), (32.5, [(-1.1, 22.0), (1.1, 22.0), (1.1, 24.2), (-1.1, 24.2)])])
tw.build(parent=ROOT)

# mid deckhouse Y 10 .. 13.3, 17.6 -> 20.7
md = Part("Mid_House")
zrings(md, [(TOP_DECK - 0.05, rect(10.0, 13.3, 3.0)), (20.7, rect(10.15, 13.15, 2.85))])
md.build(parent=ROOT)


# ------------------------------------------------------------------ funnel casings, port and starboard (spec 3)
def funnel(name, s):
    p = Part(name)
    plans = []
    for z, ya, yf in ((TOP_DECK - 0.05, -25.0, -10.5), (21.9, -24.1, -10.9), (22.5, -24.0, -11.0)):
        outer = [(wall_x(ya + (yf - ya) * k / 5, z) - 0.02, ya + (yf - ya) * k / 5) for k in range(6)]
        ring = [(7.0, ya)] + outer + [(7.0, yf)]
        ring = list(reversed(ring)) if s > 0 else [(-x, y) for x, y in ring]
        plans.append((z, ring))
    zrings(p, plans, cap1=False)
    # top rim -> well walls -> well floor 0.6 below the rim
    top = [(x, y, 22.5) for x, y in plans[-1][1]]
    cx = sum(x for x, y, z in top) / len(top); cy = sum(y for x, y, z in top) / len(top)
    well = [(cx + (x - cx) * 0.93, cy + (y - cy) * 0.95, 22.5) for x, y, z in top]
    p.rings([top, well], "M_Soot", cap0=False, cap1=False)                 # sooted grey well, black uptakes (ref13)
    p.rings([well, [(x, y, 21.6) for x, y, z in well]], "M_Soot", cap0=False, cap1=True)
    p.build(parent=ROOT)
    up = Part(name + "_Uptakes")
    xm = s * 9.8
    for y in (-21.0, -14.5):
        up.lathe([(1.15, 21.55), (1.15, 23.1), (1.0, 23.1), (1.0, 22.0), (0.0, 22.0)], (xm, y, 0), "M_Exhaust", seg=32)
    for k, y in enumerate((-23.0, -19.0, -17.7, -16.4, -12.5)):
        up.lathe([(0.35, 21.55), (0.35, 22.95), (0.29, 22.95), (0.29, 22.6), (0.0, 22.6)], (s * (8.0 if k % 2 else 11.3), y, 0), "M_Exhaust", seg=16)
    up.build(parent=ROOT)


funnel("Funnel_P", -1)
funnel("Funnel_S", 1)

# ------------------------------------------------------------------ aft deckhouse (spec 3) and flight control bay
ad = Part("Aft_House")
zrings(ad, [(TOP_DECK - 0.05, rect(-26.5, -12.0, 3.2)), (23.2, rect(-26.4, -12.1, 3.1))])
ad.build(parent=ROOT)
fc = Part("Flight_Control")
# plan widening from 3.2 at Y -26.5 to 4.5, then a faceted bay of slanted windows overhanging the hangar face by 0.7
FC = [(3.2, -26.55), (4.5, -28.5), (4.5, YA - 0.2), (3.4, YA - 0.7), (1.2, YA - 0.95)]
fcr = mirror_ring(list(reversed(FC)))
FCt = [(3.2, -26.55), (4.5, -28.5), (4.5, YA + 0.1), (3.5, YA - 0.4), (1.25, YA - 0.65)]
fct = mirror_ring(list(reversed(FCt)))
zrings(fc, [(TOP_DECK - 0.05, [(x, max(y, YA + 0.05)) for x, y in fcr]), (18.4, [(x, max(y, YA + 0.05)) for x, y in fcr]),
            (18.4, fcr), (20.7, fct)])
fc.build(parent=ROOT)
print("super done")
