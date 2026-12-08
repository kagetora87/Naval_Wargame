# Type 055 superstructure (spec 3): the flush side carried up from the hull plating, the octagonal tower
# (Super_Lower / Super_Band / Bridge_Block, all front and diagonal faces one plane each), array shoulders,
# pyramid mast, mid deckhouse with two exhaust wells, aft block with the two hangars, aft house.
import math
from rhlib import Part, deck_z, empty, wall_x, TL, HB_DE
import bpy

ROOT = bpy.data.objects["Renhai"]
T8, T10, T6 = (math.tan(math.radians(a)) for a in (8, 10, 6))
Z0 = 6.55                      # blocks start just under the main deck


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


def mirror_ring(half):
    """half = starboard points going forward (aft -> front, x > 0); returns a CCW ring (from above)."""
    return list(half) + [(-x, y) for x, y in reversed(half)]


# ------------------------------------------------------------------ the octagonal tower front (spec 3.2)
def front_at(z):
    """Front face Y and half-width at height z; the diagonal faces (normal at bearing +/-45) join it to the wall."""
    yf = 28.1 - T8 * (z - 6.9)
    xf = 3.6 - (3.6 - 2.93) * (z - 6.9) / 6.1
    return yf, xf


def tower_half(z, y_aft, nwall=7, x_side=None):
    """Starboard half of the tower ring at height z: wall (or a set-in side at x_side) from y_aft to the diagonal
    corner, the diagonal, the front corner."""
    yf, xf = front_at(z)
    pts = []
    if x_side is None:
        # corner on the leaning wall: y_c = yf - (x_wall - xf), solve with the wall's slow change in y
        yc = 22.0
        for _ in range(6):
            yc = yf - (wall_x(yc, z) - xf)
        for k in range(nwall):
            y = y_aft + (yc - y_aft) * k / (nwall - 1)
            pts.append((wall_x(y, z), y))
    else:
        yc = yf - (x_side - xf)
        for k in range(nwall):
            pts.append((x_side, y_aft + (yc - y_aft) * k / (nwall - 1)))
    pts.append((xf, yf))
    return pts


def aft_y(z):
    """Aft end of the flush slab, near vertical like the photos (critic 1: the old 33 deg rake caught the sun as a
    white wedge): deck corner Y -11.0, top corner (Z 13.0) Y -10.2."""
    return -11.0 + (z - 6.6) * 0.8 / 6.4


def lower_half(z):
    ya = aft_y(z)
    wx = wall_x(ya, z)
    return [(5.0, ya - (wx - 5.0))] + tower_half(z, ya, nwall=12)


# Super_Lower: the full-width slab, deck -> 11.8, with the 45 deg aft fairings closing it toward Mid_B
lo = Part("Super_Lower")
zrings(lo, [(z, mirror_ring(lower_half(z))) for z in (Z0, 9.2, 11.8)])
lo.build(parent=ROOT)

# Super_Band: Y 7.5 forward, 11.8 -> 13.0 (the bridge walk deck is its roof outboard of the bridge)
bd = Part("Super_Band")
zrings(bd, [(z, mirror_ring(tower_half(z, 7.5))) for z in (11.79, 13.0)])
bd.build(parent=ROOT)

# gallery bulwarks: flush wall plates 11.8 -> 13.0 from the raked aft end to Y 7.5, with the 45 deg fairing ends
gb = Part("Super_Gallery")
for s in (-1, 1):
    rings = []
    for z in (11.79, 13.0):
        ya = aft_y(z); wx = wall_x(ya, z)
        outer = [(5.0, ya - (wx - 5.0)), (wx, ya)] + [(wall_x(y, z), y) for y in (0.0, 7.52)]
        inner = [(5.3, ya - (wx - 5.0) + 0.12)] + [(wall_x(ya + 0.1, z) - 0.3, ya + 0.17)] + [(wall_x(y, z) - 0.3, y) for y in (0.0, 7.52)]
        ring = outer + list(reversed(inner))
        if s < 0:
            ring = [(-x, y) for x, y in reversed(ring)]
        rings.append([(x, y, z) for x, y in ring])
    gb.rings(rings, "M_Super")
gb.build(parent=ROOT)

# Bridge_Block 13.0 -> 18.4 (spec ring, set in from the slab; front and diagonals carry the slab's planes on up)
br = Part("Bridge_Block")
# aft diagonal kept just behind the array shoulders' face plane (spec ring adjusted so the aft arrays stand clear)
B0 = [(3.2, 8.4), (3.2, 9.1), (6.9, 12.9), (6.9, 23.28), (2.93, 27.25)]
B1 = [(3.3, 8.4), (3.3, 10.85), (6.33, 13.88), (6.33, 22.53), (2.36, 26.5)]


def bridge_half(z):
    t = (z - 13.0) / 5.4
    return [(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t) for a, b in zip(B0, B1)]


# window band recess: the glazing (fittings) sits in the planes; brow 0.4 m deep above it at Z 17.8 .. 18.0
def brow_half(z, d):
    h = bridge_half(z)
    out = []
    for i, (x, y) in enumerate(h):
        if i < 2:
            out.append((x, y))
        elif i == 2:
            out.append((x + d * 0.7, y))
        elif i == 3:
            out.append((x + d, y + d * 0.41))
        else:
            out.append((x + d * 0.41, y + d))
    return out


zrings(br, [(12.99, mirror_ring(bridge_half(12.99))), (17.8, mirror_ring(bridge_half(17.8))),
            (17.8, mirror_ring(brow_half(17.8, 0.4))), (18.05, mirror_ring(brow_half(18.05, 0.4))),
            (18.05, mirror_ring(bridge_half(18.05))), (18.4, mirror_ring(bridge_half(18.4)))])
br.build(parent=ROOT)

# bridge roof bulwark 1.0 m (open-topped ring plate) 18.4 -> 19.4
bw = Part("Bridge_Bulwark")
outer = [bridge_half(18.4)[i] for i in (1, 2, 3, 4)]
outer = mirror_ring([(3.3, 10.85)] + outer[1:])
inner = [(x * 0.96 - (0.15 if abs(x) > 0.5 else 0), y - (0.15 if y > 20 else -0.1)) for x, y in outer]
rings = []
for z in (18.38, 19.4):
    rings.append([(x, y, z) for x, y in outer])
bw.rings(rings, "M_Super", cap0=False, cap1=False)
bw.rings([[(x, y, 19.4) for x, y in outer], [(x, y, 19.4) for x, y in inner], [(x, y, 18.4) for x, y in inner]], "M_Super", cap0=False, cap1=False)
bw.build(parent=ROOT)

# array shoulders beside the mast: face (6.9, 12.8)-(3.2, 9.0), normal at bearing +/-135, leaning 12 deg, top 19.6
sh = Part("Array_Shoulders")
t12 = math.tan(math.radians(12))
for s in (-1, 1):
    rings = []
    for z in (13.0, 19.6):
        d = t12 * (z - 13.0) / math.sqrt(2)
        tri = [(3.0, 8.85), (3.2 - d, 9.0 + d), (6.9 - d, 12.8 + d), (3.0, 12.8 + d)]
        if s < 0:
            tri = [(-x, y) for x, y in reversed(tri)]
        rings.append([(x, y, z) for x, y in tri])
    sh.rings(rings, "M_Super")
sh.build(parent=ROOT)

# pyramid mast 18.4 -> 27.5 (aft face carried down to the Mid_A roof)
ms = Part("Mast")
MB = (8.4, 16.2, 3.3); MT = (9.7, 14.4, 1.6)


def mast_rect(z):
    t = (z - 18.4) / 9.1
    return rect(MB[0] + (MT[0] - MB[0]) * t, MB[1] + (MT[1] - MB[1]) * t, MB[2] + (MT[2] - MB[2]) * t)


zrings(ms, [(16.45, mast_rect(16.45)), (27.5, mast_rect(27.5))])
ms.build(parent=ROOT)

# ------------------------------------------------------------------ mid deckhouse (spec 3.2, 3.3)
def lean_rect(y0, y1, hx0, hx1, z0, z1):
    return [(z0, rect(y0, y1, hx0)), (z1, rect(y0, y1, hx1))]


ma = Part("Mid_A")
zrings(ma, lean_rect(-2.0, 8.45, 4.5, 4.1, 11.75, 16.5))
ma.build(parent=ROOT)


def stack(name, y0, y1, hx0, z0, ztop, uy):
    """Casing with a 0.25 m rim round a 7.0 x 4.0 well, floor 1.5 below the rim; two 2.6 m uptakes."""
    p = Part(name)
    hx1 = 4.1
    outer_top = rect(y0, y1, hx1)
    wy0 = (y0 + y1) / 2 - 2.0; wy1 = (y0 + y1) / 2 + 2.0
    well = rect(wy0, wy1, 3.5)
    zb = ztop - 0.6                                   # black band: the casing's top 0.6 m (post.stack_rule, z > 17.15)
    zrings(p, [(z0, rect(y0, y1, hx0)), (zb, rect(y0, y1, hx0 + (hx1 - hx0) * (zb - z0) / (ztop - z0))), (ztop, outer_top)], cap1=False)
    # roof annulus from the casing edge to the well edge (two rings, bridged), then the well walls and floor
    o = [(x, y, ztop) for x, y in outer_top]; w = [(x, y, ztop) for x, y in well]
    p.rings([o, w], "M_Super", cap0=False, cap1=False)
    p.rings([w, [(x, y, ztop - 1.5) for x, y in well]], "M_Super", cap0=False, cap1=True)
    p.build(parent=ROOT)
    up = Part(name + "_Uptakes")
    for x in (-1.75, 1.75):
        c0 = (x, uy, ztop - 1.5); c1 = (x, uy, ztop - 0.3)
        up.lathe([(1.3, ztop - 1.56), (1.3, ztop - 0.3), (1.15, ztop - 0.3), (1.15, ztop - 0.9), (0.0, ztop - 0.9)], (x, uy, 0), "M_Exhaust", seg=28)
    up.build(parent=ROOT)
    return p


stack("Stack_Fwd", -6.8, -1.98, 4.5, 11.75, 17.8, -4.4)
mb = Part("Mid_B")
zrings(mb, [(Z0 - 0.04, rect(-15.0, -6.75, 5.0)), (15.7, rect(-15.0, -6.75, 5.0 - 0.8))])
mb.build(parent=ROOT)
stack("Stack_Aft", -19.8, -14.98, 5.0, Z0, 17.8, -17.4)
# Mid_Slope: the stack block's aft face, 27 deg from vertical, Z 15.7 at Y -19.8 down to 10.2 at Y -22.6
sl = Part("Mid_Slope")
sl.rings([[(-4.95, -19.82, Z0), (4.95, -19.82, Z0), (4.3, -19.82, 15.7), (-4.3, -19.82, 15.7)],
          [(-5.4, -22.6, Z0), (5.4, -22.6, Z0), (5.05, -22.6, 10.2), (-5.05, -22.6, 10.2)]], "M_Super")
sl.build(parent=ROOT)
mf = Part("Mid_Aft")
zrings(mf, [(Z0, rect(-29.0, -22.55, 5.9)), (10.2, rect(-29.0 + 0.3, -22.55, 5.6))])
mf.build(parent=ROOT)

# ------------------------------------------------------------------ aft block with the hangars (spec 3.1, 3.2)
def aft_block_half(z):
    yh = -63.7 + T6 * (z - 4.8)              # hangar face leans forward 6 deg
    yfr = -39.8 - T10 * (z - 6.6)            # front face leans aft 10 deg
    pts = []
    for k in range(9):
        y = yh + (yfr - yh) * k / 8
        pts.append((wall_x(y, z), y))
    return pts


def ring_full(half):
    return [(x, y) for x, y in reversed([(-x, y) for x, y in half])] + []


ab = Part("Deckhouse_Aft")
plans = []
for z in (4.75, 6.6, 8.6, 10.6):
    h = aft_block_half(z)
    stb = [(x, y) for x, y in h]                                   # aft -> forward
    ring = [(-stb[0][0], stb[0][1])] + stb + [(-x, y) for x, y in reversed(stb)][:-1]
    ring = stb + [(-x, y) for x, y in reversed(stb)]
    plans.append((z, ring))
zrings(ab, plans)
ab.build(parent=ROOT)

ah = Part("Aft_House")
zrings(ah, [(10.55, rect(-52.0, -40.4, 4.4)), (12.4, rect(-52.0 + 0.26, -40.4 - 0.26, 4.4 - 0.26))])
ah.build(parent=ROOT)
au = Part("Aft_House_Upper")
zrings(au, [(12.35, rect(-46.0, -40.6, 3.4)), (14.6, rect(-46.0 + 0.31, -40.6 - 0.31, 3.4 - 0.31))])
au.build(parent=ROOT)

# CIWS house: 7.0 -> 9.6, aft end buried in the tower's front/diagonal faces, walls lean 15
ch = Part("CIWS_House")
t15 = math.tan(math.radians(15)) * 2.6
zrings(ch, [(6.95, rect(26.4, 37.0, 4.2)), (9.6, rect(26.4, 37.0 - t15, 4.2 - t15))])
ch.build(parent=ROOT)

print("super done")
