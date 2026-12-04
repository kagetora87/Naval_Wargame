# DDG-51 Flight IIA superstructure (spec 3): faceted deckhouse blocks lofted along Y with 10 deg tumblehome,
# raked end faces, the two masses with the midships break, stacks, bridge, twin hangars.
import math
from ddglib import Part, yloft, offset_poly, HB_DE, deck_z, hull_hb, empty
import bpy

ROOT = bpy.data.objects["DDG51"]
T10 = math.tan(math.radians(10))


def ylr(part, stations, m, lean=10.0, rake=10.0):
    """yloft with raked end faces: the first station's top moves forward, the last one's top moves aft
    (fore and aft faces lean inward like the side walls)."""
    tl = math.tan(math.radians(lean)); tr = math.tan(math.radians(rake))
    rings = []
    n = len(stations)
    for i, (y, xin, xout, z0, z1) in enumerate(stations):
        xt = max(0.05, xout - tl * (z1 - z0))
        yb = yt = y
        if i == 0:
            yt = y + tr * (z1 - z0)
        elif i == n - 1:
            yt = y - tr * (z1 - z0)
        if xin < 0:
            rings.append([(-xout, yb, z0), (xout, yb, z0), (xt, yt, z1), (-xt, yt, z1)])
        else:
            rings.append([(xin, yb, z0), (xout, yb, z0), (xt, yt, z1), (xin, yt, z1)])
    return part.rings(rings, m)


# ------------------------------------------------------------------ forward mass
fwd = Part("Super_Fwd")
# lower house, flush with the hull deck edge (01-02 levels), chamfered forward corners
st = []
for y in (0.0, 4.0, 8.0, 12.0, 16.0, 20.0, 24.0, 28.0, 31.0):
    st.append((y, -1, HB_DE(y) - 0.20, deck_z(y) - 0.15, 12.0))
st.append((34.6, -1, HB_DE(34.6) - 3.4, deck_z(34.6) - 0.15, 12.0))
ylr(fwd, st, "M_Super", rake=8)
# SPY block (03-04 levels): octagon, aft end one deck higher for the raised aft arrays
C = 3.7
ylr(fwd, [(16.0, -1, 7.6 - C, 11.9, 19.9), (16.0 + C, -1, 7.6, 11.9, 19.9), (20.4, -1, 7.6, 11.9, 19.9),
          (21.4, -1, 7.6, 11.9, 17.2), (29.3, -1, 7.6, 11.9, 17.2), (33.0, -1, 7.6 - C, 11.9, 17.2)], "M_Super", rake=0)
# mast house behind the bridge
ylr(fwd, [(11.6, -1, 2.6, 11.9, 20.5), (12.6, -1, 3.2, 11.9, 20.5), (17.0, -1, 3.2, 11.9, 20.5), (18.4, -1, 2.4, 11.9, 20.5)], "M_Super", rake=0)
# forward stack house: elongated hexagon, louvred intakes on the sides
ylr(fwd, [(0.6, -1, 3.6, 11.9, 22.5), (3.0, -1, 6.6, 11.9, 22.5), (10.0, -1, 6.6, 11.9, 22.5), (12.6, -1, 3.8, 11.9, 22.5)], "M_Super", rake=6)
fwd.build(parent=ROOT)

# bridge (pilot house): three-facet front, windows canted out, roof eyebrow
br = Part("Super_Bridge")
base = [(-6.0, 23.6), (6.0, 23.6), (6.0, 29.8), (2.4, 31.6), (-2.4, 31.6), (-6.0, 29.8)]
base = [(x, y) for x, y in base]
tc = math.tan(math.radians(12))
rings = []
for z, off in ((17.1, 0.0), (18.35, -tc * 1.25), (19.35, -tc * 2.25), (19.9, -tc * 2.8), (19.9, -tc * 2.8 - 0.45),
               (20.15, -tc * 2.8 - 0.45), (20.2, -tc * 2.8 - 0.2)):
    p = offset_poly(base, off)
    # keep the aft wall vertical (it meets the director platform)
    p = [(x, 23.6 if y0 < 24 else y) for (x, y), (x0, y0) in zip(p, base)]
    rings.append([(x, y, z) for x, y in p])
br.rings(rings, "M_Super")
br.build(parent=ROOT)

# bridge wings: open platforms with solid bulwarks and braces under them
wings = Part("Super_BridgeWings")
for s in (-1, 1):
    x0, x1 = 6.2, 9.0
    # deck plate with a rounded outboard end (plan ring) and 0.25 m thickness
    plan = [(x0 - 0.6, 24.6), (x1 - 0.5, 24.6), (x1, 25.2), (x1, 28.4), (x1 - 0.5, 29.0), (x0 - 0.6, 29.0)]
    if s < 0:
        plan = [(-x, y) for x, y in reversed(plan)]
    wings.rings([[(x, y, 16.95) for x, y in plan], [(x, y, 17.2) for x, y in plan]], "M_Super")
    # bulwark (1.1 m, 0.08 thick) around the outboard edges
    edge = [(x1 - 0.6, 24.6), (x1 - 0.5, 24.6), (x1, 25.2), (x1, 28.4), (x1 - 0.5, 29.0), (x1 - 0.6, 29.0)]
    for (ax, ay), (bx, by) in zip(edge[:-1], edge[1:]):
        if abs(ax - bx) < 0.2 and abs(ay - by) < 0.2:
            continue
        cx, cy = (ax + bx) / 2, (ay + by) / 2
        L = math.hypot(bx - ax, by - ay)
        yaw = math.degrees(math.atan2(bx - ax, by - ay))
        wings.box((s * cx, cy, 17.75), (0.08, L + 0.05, 1.1), "M_Super", yaw=s * yaw)
    for yy in (25.0, 28.6):
        wings.box((s * x0, yy, 17.2), (0.08, 0.6, 1.1), "M_Super")
    # forward bulwark across the wing front, aft open
    wings.box((s * (x0 + x1) / 2 - s * 0.3, 28.97, 17.75), (x1 - x0 - 0.5, 0.08, 1.1), "M_Super")
    # diagonal braces down to the SPY block wall
    for yy in (25.4, 28.2):
        wings.cyl((s * 8.4, yy, 16.95), (s * 6.95, yy, 15.0), 0.09, "M_Super", seg=6)
wings.build(parent=ROOT)

# ------------------------------------------------------------------ midships and aft mass
mid = Part("Super_Mid")
st = [(y, -1, HB_DE(y) - 0.20, 6.25, 9.1) for y in (-36.0, -30.0, -24.0, -18.0, -12.0, -6.0, 0.2)]
ylr(mid, st, "M_Super", rake=0)
mid.build(parent=ROOT)

aft = Part("Super_Aft")
ylr(aft, [(-31.2, -1, 5.6, 8.95, 17.2), (-28.6, -1, 8.2, 8.95, 17.2), (-14.6, -1, 8.2, 8.95, 17.2), (-12.0, -1, 5.6, 8.95, 17.2)], "M_Super", rake=8)
# aft stack house
ylr(aft, [(-26.4, -1, 3.4, 17.0, 21.5), (-24.0, -1, 6.4, 17.0, 21.5), (-17.0, -1, 6.4, 17.0, 21.5), (-14.6, -1, 3.6, 17.0, 21.5)], "M_Super", rake=6)
# director platforms for the tandem aft SPG-62s (two steps) and the CIWS platform aft of them
ylr(aft, [(-31.2, -1, 1.9, 17.0, 19.0), (-30.4, -1, 2.6, 17.0, 19.0), (-28.8, -1, 2.6, 17.0, 19.0), (-28.2, -1, 2.0, 17.0, 19.0)], "M_Super", lean=6, rake=6)
ylr(aft, [(-28.4, -1, 1.9, 17.0, 20.5), (-27.8, -1, 2.4, 17.0, 20.5), (-26.2, -1, 2.4, 17.0, 20.5), (-25.6, -1, 1.9, 17.0, 20.5)], "M_Super", lean=6, rake=6)
aft.build(parent=ROOT)

# CIWS platform cantilevered off the aft face of the aft deckhouse, with a solid apron
cp = Part("Super_CIWSPlatform")
plan = [(-2.2, -34.4), (2.2, -34.4), (2.6, -33.4), (2.6, -31.0), (-2.6, -31.0), (-2.6, -33.4)]
cp.rings([[(x, y, 14.2) for x, y in plan], [(x, y, 14.5) for x, y in plan]], "M_Super")
for x0, y0, x1, y1 in ((-2.2, -34.4, 2.2, -34.4), (2.2, -34.4, 2.6, -33.4), (-2.2, -34.4, -2.6, -33.4)):
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    cp.box((cx, cy, 14.95), (math.hypot(x1 - x0, y1 - y0) + 0.05, 0.08, 0.9), "M_Super", yaw=math.degrees(math.atan2(y1 - y0, x1 - x0)) * -1 if x1 != x0 else 0)
cp.cyl((0, -32.9, 14.2), (0, -31.6, 11.5), 0.25, "M_Super", seg=8)
cp.build(parent=ROOT)

# ------------------------------------------------------------------ hangars
hg = Part("Super_Hangars")
for s in (-1, 1):
    rings = []
    for y in (-53.0, -49.0, -45.0, -41.0, -37.4, -36.0):
        xb = HB_DE(y) - 0.20
        x64 = xb + 2.7 * math.tan(math.radians(7))          # continue the hull flare up to the main-deck line
        xt = x64 - T10 * (11.8 - 6.4)
        if y > -37.5:                                          # forward corners chamfered into the missile deck
            xt -= 0.0
        ring = [(3.6, y, 3.65), (xb, y, 3.65), (x64, y, 6.4), (xt, y, 11.8), (3.6, y, 11.8)]
        if s < 0:
            ring = [(-x, yy, z) for x, yy, z in reversed(ring)]
        rings.append(ring)
    hg.rings(rings, "M_Super")
# centre block between the hangars (LSO station, aft VLS on top)
hg.rings([[(-3.68, y, 3.65), (3.68, y, 3.65), (3.68, y, 9.1), (-3.68, y, 9.1)] for y in (-53.0, -36.0)], "M_Super")
hg.build(parent=ROOT)

# forward breakwater: shallow V across the foredeck
bw = Part("Super_Breakwater")
pts = []
for k in range(9):
    t = -1 + 2 * k / 8
    x = t * 6.8
    y = 38.0 + 1.5 * (1 - abs(t)) - 0.0
    pts.append((x, y))
for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
    zb0 = deck_z(y0) - 0.1
    bw.rings([[(x0, y0, zb0), (x0, y0 - 0.12, zb0), (x0, y0 - 0.12 + 0.3, zb0 + 1.15), (x0, y0 + 0.3, zb0 + 1.15)],
              [(x1, y1, zb0), (x1, y1 - 0.12, zb0), (x1, y1 - 0.12 + 0.3, zb0 + 1.15), (x1, y1 + 0.3, zb0 + 1.15)]], "M_Super")
bw.build(parent=ROOT)
print("super done")
