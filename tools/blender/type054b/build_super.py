# Type 054B superstructure (spec 3): flush walls continuing the hull side above the knuckle, leaning 9 deg;
# forward block with the 27 deg sloped front, bridge, forward mast tower, CIWS house, concave side fairings,
# open missile well, aft block with the hangar, aft mast pyramid, stack with its uptake well.
import math
from jklib import Part, offset_poly, HB_KN, deck_z, empty, LEAN
import bpy

ROOT = bpy.data.objects["Type054B"]
TL = math.tan(math.radians(LEAN))


def wall_x(y, z):
    """Outer face of the flush side wall at station y, height z (leans in from the knuckle)."""
    return float(HB_KN(y)) - 0.004 - TL * max(0.0, z - deck_z(y))


def flush_block(part, ys, ztop, y_front_top=None, y_aft_top=None, m="M_Super"):
    """Full-width block whose sides are the flush walls; first/last station tops may lean (raked end faces)."""
    rings = []
    for i, y in enumerate(ys):
        z0 = deck_z(y) - 0.03
        yt = y
        if i == 0 and y_aft_top is not None:
            yt = y_aft_top
        if i == len(ys) - 1 and y_front_top is not None:
            yt = y_front_top
        xb = wall_x(y, z0); xt = wall_x(y, ztop)
        rings.append([(-xb, y, z0), (xb, y, z0), (xt, yt, ztop), (-xt, yt, ztop)])
    part.rings(rings, m)


def side_plate(part, pts_yz, thick=0.3, m="M_Super"):
    """Thin plate in the side-wall plane, both sides: pts_yz = [(y, ztop)] along the plate, base on the deck."""
    for s in (-1, 1):
        rings = []
        for y, zt in pts_yz:
            z0 = deck_z(y) - 0.03
            xo0 = wall_x(y, z0); xo1 = wall_x(y, zt)
            ring = [(s * (xo0 - thick), y, z0), (s * xo0, y, z0), (s * xo1, y, zt), (s * (xo1 - thick), y, zt)]
            if s < 0:
                ring = [ring[1], ring[0], ring[3], ring[2]]
            rings.append(ring)
        part.rings(rings, m)


def zrings(part, plans, m="M_Super", cap0=True, cap1=True):
    """Loft through plan polygons at heights: plans = [(z, [(x, y), ...])] (equal counts, CCW from above)."""
    part.rings([[(x, y, z) for x, y in poly] for z, poly in plans], m, cap0=cap0, cap1=cap1)


def rect(y0, y1, hx):
    return [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]


# ------------------------------------------------------------------ forward mass
fwd = Part("Super_Fwd")
ys = [-1.0, 1.0, 4.0, 7.0, 10.0, 13.0, 16.0, 19.0]
flush_block(fwd, ys, 11.6, y_front_top=16.0, y_aft_top=-1.0 + math.tan(math.radians(10)) * (11.6 - deck_z(-1.0)))
fwd.build(parent=ROOT)

# concave side fairings: forward edge falls from the bridge-front corner (Y 16, Z 11.6) to the deck edge at Y 25
fair = Part("Super_Fairings")
pts = []
for k in range(13):
    a = (math.pi / 2) * k / 12
    y = 25.0 - 9.0 * math.cos(a)
    dz = deck_z(y)
    pts.append((y, max(dz + 0.05, 11.6 - (11.6 - deck_z(25.0)) * math.sin(a))))
side_plate(fair, pts)
# aft fairings: from the hangar roof corner down to the flight deck edge (ref2)
pts = []
for k in range(11):
    a = (math.pi / 2) * k / 10
    y = -46.95 - 4.05 * (1 - math.cos(a))
    pts.append((y, max(deck_z(y) + 0.05, 5.0 + 5.4 * (1 - math.sin(a)))))
side_plate(fair, list(reversed(pts)))
fair.build(parent=ROOT)

# CIWS house: hexagon, straight sides to Y 27.5 then 45 deg chamfers to a 3.2 m front; walls lean 12 deg
ciws = Part("Super_CIWSHouse")
plan = [(-5.0, 17.0), (5.0, 17.0), (5.0, 27.5), (1.6, 30.9), (-1.6, 30.9), (-5.0, 27.5)]
ciws.prism(plan, 5.5, 9.4, "M_Super", lean=12)
ciws.build(parent=ROOT)

# bridge: full width on the forward block, sides lean 9, front leans back 8, front corners chamfered, roof brow
br = Part("Super_Bridge")
t8 = math.tan(math.radians(8))


def bridge_plan(z, brow=0.0):
    xw = wall_x(11.0, z) + brow * 0.5
    yf = 16.0 - t8 * (z - 11.6) + brow
    return [(-xw, 7.5), (xw, 7.5), (xw, yf - 1.5), (xw - 1.5, yf), (-xw + 1.5, yf), (-xw, yf - 1.5)]


zrings(br, [(11.58, bridge_plan(11.58)), (14.3, bridge_plan(14.3)), (14.3, bridge_plan(14.3, 0.28)),
            (14.5, bridge_plan(14.5, 0.28)), (14.5, bridge_plan(14.5, 0.0))])
br.build(parent=ROOT)

# forward mast tower: tapered shaft 11.6 -> 19.0, collar stepping out at 19.6 and tapering to 22.0
mf = Part("Super_MastFwd")


def lerp_rect(z, za, zb, ra, rb):
    t = (z - za) / (zb - za)
    return rect(ra[0] + (rb[0] - ra[0]) * t, ra[1] + (rb[1] - ra[1]) * t, ra[2] + (rb[2] - ra[2]) * t)


SH0 = (0.5, 7.5, 2.6); SH1 = (2.0, 6.2, 1.75)
zrings(mf, [(11.55, rect(*SH0)), (19.6, lerp_rect(19.6, 11.6, 19.0, SH0, SH1)),
            (19.6, rect(1.6, 6.4, 2.1)), (22.0, rect(1.9, 6.1, 1.9)), (22.0, rect(2.6, 5.4, 1.2))])
mf.build(parent=ROOT)

# ------------------------------------------------------------------ missile well bulwarks (open-topped)
well = Part("Super_Well")
side_plate(well, [(y, 8.6) for y in (-15.05, -12.0, -8.0, -4.0, -0.95)])
well.build(parent=ROOT)

# ------------------------------------------------------------------ aft mass with the hangar
aft = Part("Super_Aft")
ys = [-48.0, -45.0, -40.0, -35.0, -30.0, -25.0, -20.0, -15.0]
flush_block(aft, ys, 10.4, y_aft_top=-48.0 + math.tan(math.radians(12)) * (10.4 - 5.0))
aft.build(parent=ROOT)

# aft mast base: four-sided pyramid
ma = Part("Super_MastAft")
zrings(ma, [(10.35, rect(-22.0, -16.0, 2.8)), (24.0, rect(-19.6, -18.4, 0.5))])
ma.build(parent=ROOT)

# stack: hexagon elongated fore-aft, aft corners chamfered, walls lean 12, 0.8 m deep uptake well on top
st = Part("Super_Stack")
plan = [(-3.4, -31.5 + 1.5), (-3.4 + 1.5, -31.5), (3.4 - 1.5, -31.5), (3.4, -31.5 + 1.5), (3.4, -22.0), (-3.4, -22.0)]
tl12 = math.tan(math.radians(12)) * (16.6 - 10.4)
top = offset_poly(plan, tl12)
lip = offset_poly(top, 0.25)
zrings(st, [(10.35, plan), (16.6, top), (16.6, lip), (15.8, lip)], cap0=True, cap1=True)
st.build(parent=ROOT)

# HHQ-10 plinth on the hangar roof, chamfered top edge
pl = Part("Super_HHQ10Plinth")
zrings(pl, [(10.35, rect(-46.0, -43.0, 1.8)), (10.85, rect(-46.0, -43.0, 1.8)), (11.0, rect(-45.85, -43.15, 1.65))])
pl.build(parent=ROOT)

# flight control cabin standing proud of the hangar face, upper port corner (ref2)
fc = Part("Super_FlightControl")
fc.box((-6.1, -47.0, 8.9), (1.8, 1.2, 1.8), "M_Super", bevel=0.12)
fc.build(parent=ROOT)

# hangar interior room (seen only through the open door) - floor, walls, ceiling facing inward
hi = Part("Hangar_Interior")
x0, x1, y0, y1, z0, z1 = -3.0, 3.0, -47.2, -31.0, 5.02, 9.9
c = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
for q in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 4, 7, 3), (1, 2, 6, 5), (3, 7, 6, 2)):
    hi.face([c[i] for i in reversed(q)], "M_Interior")
hi.build(parent=ROOT, recalc=False)
