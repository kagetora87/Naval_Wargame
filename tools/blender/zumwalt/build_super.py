# Zumwalt deckhouse (spec 2): every face a flat plane. A = steel base tier (hull side carried up, three-facet front
# leaning back 10 deg), B = bridge shelf, C = composite upper tier (truncated pyramid: front 30 deg, sides 22, aft 19),
# D = hangar block (hull side carried up, aft face leaning forward 12 deg) with its roof slab, E = Mk 46 housings.
# Openings (hangar, door recess, uptake wells) are cut in post.py.
import math
from zwlib import Part, side_x, ROOTNAME, FWD_DECK, FLT_DECK, STEP_Y, HANGAR_FACE
import bpy

ROOT = bpy.data.objects[ROOTNAME]
T10, T19, T12 = (math.tan(math.radians(a)) for a in (10, 19, 12))
A_TOP, D_TOP, C_TOP = 16.0, 14.5, 30.5


def aft_c(z):
    """Aft face of C (and of A above the hangar roof): foot Y -34 at Z 14.5, leaning 19 deg top forward."""
    return STEP_Y + max(0.0, z - D_TOP) * T19


NSIDE = 9


def ring_a(z):
    yf = 14.2 - (z - FWD_DECK) * T10
    yc = 7.5 - (z - FWD_DECK) * T10
    ya = aft_c(z) if z > D_TOP else STEP_Y
    right = [(4.4, yf), (side_x(yc, z), yc)]
    for k in range(1, NSIDE + 1):
        y = yc + (ya - yc) * k / NSIDE
        right.append((side_x(y, z), y))
    left = [(-x, y) for x, y in reversed(right)]
    return [(x, y, z) for x, y in right + left]


A = Part("Base_Tier")
A.rings([ring_a(FWD_DECK - 0.05), ring_a(A_TOP)], "M_Super")
A.build(parent=ROOT)


def ring_c(z):
    t = (z - A_TOP) / (C_TOP - A_TOP)
    # foot (Z 16) and roof (Z 30.5) outlines, matched point for point
    yf0, yc0, ya0 = 13.0, 6.0, aft_c(A_TOP)
    yf1, yc1, ya1 = 4.6, 1.6, aft_c(C_TOP)
    hw_f = 4.2 + (1.9 - 4.2) * t
    yf = yf0 + (yf1 - yf0) * t
    yc = yc0 + (yc1 - yc0) * t
    ya = ya0 + (ya1 - ya0) * t
    right = [(hw_f, yf)]
    for k in range(NSIDE + 1):
        y0 = yc0 + (ya0 - yc0) * k / NSIDE
        x0 = side_x(y0, A_TOP) - 0.02 if k else 9.1
        y = yc + (ya - yc) * k / NSIDE
        right.append((x0 + (3.9 - x0) * t, y))
    left = [(-x, y) for x, y in reversed(right)]
    return [(x, y, z) for x, y in right + left]


C = Part("Upper_Tier")
C.rings([ring_c(A_TOP - 0.03), ring_c(C_TOP)], "M_Composite")
C.build(parent=ROOT)

# B: bridge shelf, a slab 0.45 thick with a sloped top projecting 0.7 beyond A's three front facets and running 6.5 aft
# along each side, tapering to nothing
z0, z1 = 15.55, 16.0
yf, yc = 14.2 - (z1 - FWD_DECK) * T10, 7.5 - (z1 - FWD_DECK) * T10
path = [(side_x(1.0, z1), 1.0, 0.0), (side_x(3.5, z1), 3.5, 0.35), (side_x(yc, z1), yc, 0.7), (4.4, yf, 0.7)]
path = path + [(-x, y, o) for x, y, o in reversed(path)]
B = Part("Bridge_Shelf")
rings = []
for i, (x, y, o) in enumerate(path):
    a = path[max(0, i - 1)]; b = path[min(len(path) - 1, i + 1)]
    tx, ty = b[0] - a[0], b[1] - a[1]
    L = math.hypot(tx, ty)
    nx, ny = ty / L, -tx / L                                 # outward normal (path runs clockwise from above)
    if nx * x + ny * (y - 4.0) < 0:
        nx, ny = -nx, -ny
    xi, yi = x - nx * 0.3, y - ny * 0.3                     # 0.3 into A
    xo, yo = x + nx * o, y + ny * o
    rings.append([(xi, yi, z0), (xo, yo, z0), (xo, yo, z1 - 0.12 * o / 0.7), (xi, yi, z1 + 0.02)])
B.rings(rings, "M_Super")
B.build(parent=ROOT)


def ring_d(z):
    ya = HANGAR_FACE + (z - FLT_DECK) * T12
    right = []
    for k in range(5):
        y = STEP_Y + 0.2 + (ya - STEP_Y - 0.2) * k / 4
        right.append((side_x(y, z), y))
    left = [(-x, y) for x, y in reversed(right)]
    return [(x, y, z) for x, y in right + left]


D = Part("Hangar_Block")
D.rings([ring_d(FLT_DECK - 0.05), ring_d(D_TOP - 0.4)], "M_Composite")
D.build(parent=ROOT)

# hangar roof slab, 0.4 thick, overhanging the aft face by 0.5
R = Part("Hangar_Roof")
ya = HANGAR_FACE + (D_TOP - 0.4 - FLT_DECK) * T12 - 0.5
rr = []
for z in (D_TOP - 0.4, D_TOP):
    right = [(side_x(y, z), y) for y in (STEP_Y + 0.2, -40.0, ya)]
    rr.append([(x, y, z) for x, y in right + [(-x, y) for x, y in reversed(right)]])
R.rings(rr, "M_DeckTop")
R.build(parent=ROOT)

# E: Mk 46 housings, fixed four-sided frusta on the hangar roof (socket on top, build_fittings)
E = Part("Mk46_Housings")
for s in (-1, 1):
    E.box((s * 5.0, -41.5, D_TOP + 1.1), (5.0, 5.0, 2.2), "M_Composite", taper=(0.52, 0.52))
E.build(parent=ROOT)
