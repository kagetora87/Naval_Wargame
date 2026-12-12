# USS Bunker Hill (CG-52) fittings (spec 5-7): two 61-cell Mk 41 VLS fields, pole foremast and lattice main mast with
# their sensors (four SPG-62 illuminators rigged Train/Elev, SPQ-9B, nav and surface radars spinning, TACAN, SATCOM
# domes, SLQ-32), boats and davits, life rafts, forecastle ground tackle, bitts, guard rails, ladders, whips, and the
# sockets for the weapon modules (Mk 45 and Harpoon empty until those modules exist).
import math
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, fine, root, socket, empty, spinner, rail
from shipkit import fittings as F
from cg52lib import (deck_z, hb_de, top_z, Y_BREAK, Y_SWEEP0, Z_MAIN, Z01, Z02, Z03, Z04, Z_BR, Z_FANT)

ROOT = root()


# ================================================================== Mk 41 VLS (spec 6.3)
def vls(prefix, y0, y1, deck, crane_corner):
    """8 modules (4 along x 2 across), each two athwartship rows of 4 hatches with an uptake strip between; the crane
    module (crane_corner = (sx, sy) of the module) has 5 hatches and one long strikedown hatch: 61 cells."""
    p = Part(prefix + "_Deck")
    top = deck + 0.5
    PL = [(-3.9, y0), (3.9, y0), (3.9, y1), (-3.9, y1)]
    AP = [(-4.4, y0 - 0.5), (4.4, y0 - 0.5), (4.4, y1 + 0.5), (-4.4, y1 + 0.5)]
    p.rings([[(x, y, deck - 0.15) for x, y in AP], [(x, y, deck + 0.05) for x, y in AP],
             [(x, y, top) for x, y in PL]], "M_Fit")                                   # plinth with sloped apron
    p.box((0, (y0 + y1) / 2, top + 0.015), (0.08, y1 - y0 - 0.8, 0.03), "M_Fit")       # centreline seam
    pitch = 0.78
    L = (y1 - y0 - 1.0) / 4
    cells = []
    for r in range(4):
        my = y0 + 0.5 + L * (r + 0.5)
        for sx in (-1, 1):
            mx = sx * 1.6
            p.box((mx, my, top + 0.03), (4 * pitch - 0.1, 0.42, 0.06), "M_VLS", bevel=0.02)     # uptake hatch strip
            crane = (sx, 1 if r == 3 else (-1 if r == 0 else 0)) == crane_corner
            for oy in (-(pitch / 2 + 0.25), pitch / 2 + 0.25):
                ks = range(4)
                if crane and oy * crane_corner[1] > 0:                                        # strikedown crane hatch
                    xs = [mx + (k - 1.5) * pitch for k in range(4)]
                    keep = xs[0] if sx > 0 else xs[3]
                    far = [x for x in xs if x != keep]
                    p.box((sum(far) / 3, my + oy, top + 0.05), (3 * pitch - 0.08, 0.7, 0.1), "M_VLS", bevel=0.04)
                    ks = [xs.index(keep)]
                for k in ks:
                    x = mx + (k - 1.5) * pitch
                    yy = my + oy
                    p.box((x, yy, top + 0.05), (0.68, 0.68, 0.1), "M_VLS", bevel=0.04, taper=(0.96, 0.96))
                    p.box((x, yy + (-0.37 if oy > 0 else 0.37), top + 0.07), (0.5, 0.05, 0.08), "M_Metal")   # hinge lugs (uptake side)
                    cells.append((x, yy, top + 0.1))
    ob = p.build(parent=ROOT)
    cells.sort(key=lambda c: (-c[1], c[0]))
    for i, c in enumerate(cells):
        empty(f"{prefix}_Cell_{i + 1:02d}", c, ob)
    return ob


vls("VLS_Fwd", 36.0, 45.7, top_z(40.0), (-1, 1))
vls("VLS_Aft", -66.2, -56.5, Z_MAIN + 0.15, (-1, -1))


# ================================================================== masts (spec 5.1, 5.2)
mast = Part("Foremast")
FM = Vector((0, 21.0, Z04))
# Rebuilt 2026-12-12 (Takeru: "still a huge mess"): the wide raked tripod, long yards and diagonal braces crossed the
# directors, domes and funnel. Photos (CG-59 beam) show a single pole rising from a narrow lattice base on the roof
# behind the bridge, short yards, and the SPQ-9B as one banded beehive on a platform at the front.
mast.cyl(Vector((0, 21.0, Z03 + 0.03)), FM + Vector((0, 0, 17.7)), 0.46, "M_Fit", r1=0.2, seg=14)  # pole Z03 -> 34.7
mast.cyl(Vector((0, 21.0, Z03 - 0.02)), Vector((0, 21.0, Z03 + 0.08)), 0.62, "M_Fit", seg=14)   # foot plate
LB = [((-1.0, 20.0), (-0.55, 20.45)), ((1.0, 20.0), (0.55, 20.45)), ((1.0, 21.5), (0.55, 21.5)), ((-1.0, 21.5), (-0.55, 21.5))]
ZL0, ZL1 = Z03, 22.2
legs4 = [(Vector((a[0], a[1], ZL0)), Vector((b[0], b[1], ZL1))) for a, b in LB]
for a, b in legs4:
    mast.cyl(a, b, 0.09, "M_Fit", seg=8)                                                       # lattice base legs
for k in range(4):                                                                             # 3 bays: rings + X bracing
    t0, t1 = k / 3, (k + 1) / 3
    P0 = [a.lerp(b, min(t0, 1.0)) for a, b in legs4]
    for i in range(4):
        mast.cyl(P0[i], P0[(i + 1) % 4], 0.04, "M_Fit", seg=5)
    if k < 3:
        P1 = [a.lerp(b, t1) for a, b in legs4]
        for i in range(4):
            j = (i + 1) % 4
            mast.cyl(P0[i], P1[j], 0.03, "M_Fit", seg=4)
mast.cyl(FM + Vector((0, 0, 5.2)), FM + Vector((0, 0, 5.32)), 1.3, "M_Grating", seg=16)          # platform Z 22.2 on the lattice
mast.box(FM + Vector((0, 0.3, 5.6)), (5.2, 0.16, 0.16), "M_Fit")                                  # lower yard Z 22.6 (box section:
mast.box(FM + Vector((0, 0, 9.0)), (7.0, 0.18, 0.18), "M_Fit")                                     # round yards glinted like loose rods, r8)
for s in (-1, 1):
    mast.cyl(FM + Vector((s * 2.2, 0.3, 5.6)), FM + Vector((0, 0.3, 6.6)), 0.04, "M_Fit", seg=6)
    mast.cyl(FM + Vector((s * 3.0, 0, 9.0)), FM + Vector((0, 0, 8.0)), 0.045, "M_Fit", seg=6)
mast.box(Vector((0, 22.6, 26.03)), (2.6, 2.9, 0.15), "M_Grating")                             # SPQ-9B platform
for s in (-1, 1):                                                                              # struts from the pole under its front corners
    mast.cyl(Vector((s * 0.15, 21.2, 24.3)), Vector((s * 1.1, 23.85, 25.96)), 0.07, "M_Fit", seg=8)
mast.box(Vector((0, 24.03, 26.165)), (2.52, 0.04, 0.12), "M_Fit")                                   # edge lip
for s in (-1, 1):
    mast.box(Vector((s * 1.28, 22.6, 26.17)), (0.04, 2.86, 0.13), "M_Fit")
mast.build(parent=ROOT)

lm = Part("Mainmast")
MZ0, MZ1 = Z02, 31.5
legs = [((-2.25, -3.9, MZ0), (-0.8, -3.9, MZ1)), ((2.25, -3.9, MZ0), (0.8, -3.9, MZ1)),
        ((-2.25, -9.0, MZ0), (-0.8, -5.5, MZ1)), ((2.25, -9.0, MZ0), (0.8, -5.5, MZ1))]
L = [(Vector(a), Vector(b)) for a, b in legs]
for a, b in L:
    lm.cyl(a, b, 0.17, "M_Fit", r1=0.12, seg=8)
NB = 9
for k in range(NB + 1):                                                                       # horizontal rings + X bracing
    t0 = k / NB; t1 = (k + 1) / NB
    P0 = [a.lerp(b, t0) for a, b in L]
    order = (0, 1, 3, 2)
    for i in range(4):
        lm.cyl(P0[order[i]], P0[order[(i + 1) % 4]], 0.06, "M_Fit", seg=5)
    if k < NB:
        P1 = [a.lerp(b, t1) for a, b in L]
        for i in range(4):
            j = (i + 1) % 4
            lm.cyl(P0[order[i]], P1[order[j]], 0.045, "M_Fit", seg=4)
            lm.cyl(P0[order[j]], P1[order[i]], 0.045, "M_Fit", seg=4)
lm.box((0, -4.7, MZ1 + 0.1), (2.2, 2.4, 0.2), "M_Grating")
lm.box((0, -3.9, 30.5), (15.0, 0.2, 0.2), "M_Fit")                                           # box section (r9: round yard glinted)                            # yard Z 30.5 on the fwd legs (was floating between them)
for s in (-1, 1):
    lm.cyl((s * 7.0, -3.9, 30.5), (s * 1.0, -3.9, 28.2), 0.06, "M_Fit", seg=6)
    for x in np.arange(1.5, 7.6, 1.2):                                                      # dipoles on the yard
        lm.cyl((s * x, -3.9, 30.5), (s * x, -3.9, 31.4), 0.025, "M_Fit", seg=4)
TM = Vector((0, -4.6, MZ1))
lm.cyl(TM + Vector((0, 0, 0.21)), TM + Vector((0, 0, 10.0)), 0.25, "M_Fit", r1=0.12, seg=10, cap0=False)                        # topmast to 41.5
lm.cyl(TM + Vector((0, 0, 2.1)), TM + Vector((0, 0, 2.2)), 1.5, "M_Grating", seg=16)          # platform Z 33.6 (wider: carries the dome beside the topmast)
lm.cyl(TM + Vector((0, 0, 6.5)), TM + Vector((0, 0, 6.6)), 0.7, "M_Grating", seg=12)          # platform Z 38
lm.build(parent=ROOT)
fine_rails = Part("Mast_Rails")
for zc, r in ((33.7, 1.5), (38.1, 0.7)):
    pts = [(r * math.cos(a), -4.6 + r * math.sin(a), zc) for a in np.linspace(0, 2 * math.pi - 0.3, 12)]
    rail(fine_rails, pts, h=0.9, spacing=0.9)
rail(fine_rails, [(-1.2, -3.5, MZ1 + 0.2), (1.2, -3.5, MZ1 + 0.2), (1.2, -5.9, MZ1 + 0.2), (-1.2, -5.9, MZ1 + 0.2), (-1.2, -3.8, MZ1 + 0.2)], h=0.9, spacing=1.0)
fine(fine_rails.build(parent=ROOT))


# ================================================================== sensors (spec 5.3)
def spg62(name, base, yaw=0.0):
    bx, by, bz = base
    e = empty(name, base, ROOT)
    e.rotation_euler = (0, 0, -math.radians(yaw))
    t = Part(name + "_Train")
    t.lathe([(0.65, 0.0), (0.65, 0.2), (0.45, 0.35), (0.4, 1.6), (0.0, 1.6)], base, "M_Fit", seg=16)
    for s in (-1, 1):
        t.box((bx + s * 1.25, by, bz + 2.1), (0.14, 0.45, 1.1), "M_Fit", bevel=0.04)          # yoke arms
    t.box((bx, by, bz + 1.6), (2.65, 0.45, 0.16), "M_Fit")
    tob = t.build(parent=e, pivot=base)
    el = Part(name + "_Elev")
    pz = bz + 2.3
    R = 1.15
    prof = [(0.0, 0.0)] + [(R * k / 8, 0.35 * (k / 8) ** 2) for k in range(1, 9)]
    el.lathe(prof + [(R, 0.43), (0.25, -0.15), (0.0, -0.18)], (bx, by - 0.1, pz), "M_Fit", seg=24, axis='Y')
    for k in range(4):
        a = 2 * math.pi * k / 4 + math.pi / 4
        el.cyl((bx + 1.05 * math.cos(a), by + 0.25, pz + 1.05 * math.sin(a)), (bx, by + 1.15, pz), 0.025, "M_Fit", seg=5)
    el.box((bx, by + 1.2, pz), (0.2, 0.25, 0.2), "M_Fit", bevel=0.03)
    el.cyl((bx - 1.18, by - 0.1, pz), (bx + 1.18, by - 0.1, pz), 0.09, "M_Fit", seg=8)
    el.build(parent=tob, pivot=(bx, by, pz))
    return e


# director towers (Takeru/critic r2: plain box towers): octagonal drums with a railed platform under each SPG-62,
# the tall aft tower with an intermediate platform and a rung ladder
ped = Part("Director_Pedestals")
drl = Part("Director_Rails")


def octa(cx, cy, R):
    return [(cx + R * math.cos(math.radians(22.5 + 45 * k)), cy + R * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]


def director_tower(cx, cy, z0, z1, R=1.0, P=1.75, mids=(), lad=None):
    ped.rings([[(x, y, z0) for x, y in octa(cx, cy, R * 1.12)], [(x, y, z0 + 0.25) for x, y in octa(cx, cy, R)],
               [(x, y, z1 - 0.2) for x, y in octa(cx, cy, R)]], "M_Super", cap0=False)
    for zp in list(mids) + [z1 - 0.2]:
        ped.rings([[(x, y, zp) for x, y in octa(cx, cy, P)], [(x, y, zp + 0.2) for x, y in octa(cx, cy, P)]], "M_Grating")
        pts = [(x, y, zp + 0.2) for x, y in octa(cx, cy, P - 0.06)]
        rail(drl, pts[1:] + pts[:1], h=1.0, spacing=1.1)
    if lad:
        F.ladder(lad_p, cx, cy + R, z0 + 0.12, z1 - 0.2, (0, 1, 0))


lad_p = Part("Director_Ladders")
for x in (-3.6, 3.6):                                                                         # bridge roof
    director_tower(x, 23.5, Z_BR + 0.25, 21.4, R=0.9, P=1.6)
director_tower(-3.5, -19.3, Z03 - 0.02, 21.4, R=1.25, P=1.9, mids=(17.6,), lad=True)          # aft tower
director_tower(-3.5, -24.3, 18.05, 19.4, R=0.95, P=1.6)                                       # on the aft block roof
ped.build(parent=ROOT); fine(drl.build(parent=ROOT)); fine(lad_p.build(parent=ROOT))
spg62("SPG62_Fwd_P", (-3.6, 23.5, 21.4))
spg62("SPG62_Fwd_S", (3.6, 23.5, 21.4))
spg62("SPG62_Aft_1", (-3.5, -19.3, 21.4), yaw=180)
spg62("SPG62_Aft_2", (-3.5, -24.3, 19.4), yaw=180)

dm = Part("Radomes")
pdl = Part("Radome_Pedestals")


def radome(c, d, h=None, ped_from=None, skirt=0.3, house=False):
    """Radome. house=True (big SATCOM domes, critic/Takeru r2: thin stalks read as mushrooms): the dome sits on a drum
    of its own diameter, on a railed platform carried by a chamfered equipment house from ped_from. Otherwise a small
    dome on a post (as the photos show for the small domes)."""
    c = Vector(c); r = d / 2
    if house:
        # three-quarter sphere on a collar 0.62 r (r3 critic: same-width drums read as silos)
        a0 = math.degrees(math.acos(0.62)); zc0 = -r * math.sin(math.radians(a0))
        prof = [(0.62 * r, zc0 - 0.35), (0.62 * r, zc0)]
        for k in range(1, 13):
            a = math.radians(-a0 + (90 + a0) * k / 12)
            prof.append((r * math.cos(a) if k < 12 else 0.0, r * math.sin(a)))
        dm.lathe(prof, c, "M_Radome", seg=28)
        skirt = -zc0 + 0.35
    else:
        dm.dome(c, r, h or r * 1.05, "M_Radome", seg=28, rings=8, skirt=skirt)
    if ped_from is None:
        return
    zb = c.z - skirt
    if house:
        a = 0.8 * d / 2; P = 0.6 * d
        hp = [(c.x - a + 0.25, c.y - a), (c.x + a - 0.25, c.y - a), (c.x + a, c.y - a + 0.25), (c.x + a, c.y + a - 0.25),
              (c.x + a - 0.25, c.y + a), (c.x - a + 0.25, c.y + a), (c.x - a, c.y + a - 0.25), (c.x - a, c.y - a + 0.25)]
        pdl.rings([[(x, y, ped_from) for x, y in hp], [(x, y, zb - 0.14) for x, y in hp]], "M_Super", cap0=False)
        pdl.box((c.x, c.y, zb - 0.07), (2 * P, 2 * P, 0.16), "M_Super")                     # platform
        rail(dome_rails, [(c.x - P + 0.05, c.y - P + 0.05, zb + 0.01), (c.x + P - 0.05, c.y - P + 0.05, zb + 0.01),
                          (c.x + P - 0.05, c.y + P - 0.05, zb + 0.01), (c.x - P + 0.05, c.y + P - 0.05, zb + 0.01),
                          (c.x - P + 0.05, c.y - P + 0.55, zb + 0.01)], h=1.0, spacing=1.2)
        F.ladder(dome_lad, c.x, c.y - a, ped_from, zb - 0.15, (0, -1, 0))
    else:
        pdl.cyl((c.x, c.y, ped_from), (c.x, c.y, ped_from + 0.3), r * 0.62, "M_Super", r1=r * 0.5, seg=20)   # closed top (open drum left a ring gap)
        pdl.cyl((c.x, c.y, ped_from + 0.29), (c.x, c.y, zb - 0.1), r * 0.5, "M_Super", r1=r * 0.36, seg=20, cap0=False, cap1=False)   # tapered
        pdl.cyl((c.x, c.y, zb - 0.15), (c.x, c.y, zb), r * 0.95, "M_Super", seg=24)


dome_rails, dome_lad = Part("Radome_Rails"), Part("Radome_Ladders")
for s in (-1, 1):
    radome((s * 5.0, 17.9, 20.4), 3.0, ped_from=Z03, house=True)                               # SATCOM pair aft of the bridge (y 17.0 cut the funnel casing)
radome((3.5, 0.0, 17.9), 1.4, ped_from=Z03 + 1.0)                                              # small dome by the CIWS
radome((3.5, -25.5, 19.6), 3.2, ped_from=Z03, house=True)                                      # aft large
radome((5.0, -30.0, 18.1), 1.8, ped_from=Z03)                                                  # aft small
radome((-0.85, -4.6, 33.88), 0.9, skirt=0.2)   # beside the topmast (was threaded on it)   # skirt foot set into the platform (was 5 cm above it)                                                        # main mast dome
dm.build(parent=ROOT)
pdl.build(parent=ROOT)
fine(dome_rails.build(parent=ROOT)); fine(dome_lad.build(parent=ROOT))

# SPQ-9B on the foremast forward side (spins)
QP = Vector((0, 22.85, 26.105))                                                              # SPQ-9B: one banded beehive (photos), spins
q = spinner("SPQ9B", tuple(QP))
sq9 = Part("SPQ9B_Array")
HB = 2.4
rz = lambda h: 0.85 - 0.45 * h / HB
prof = [(0.0, 0.0), (0.85, 0.0)] + [(rz(h), h) for h in np.linspace(0.3, HB, 6)] + [(0.4 * math.cos(a), HB + 0.4 * math.sin(a)) for a in np.linspace(0.3, math.pi / 2, 4)]
sq9.lathe(prof, QP, "M_Radome", seg=24)
for h in (0.55, 0.95, 1.35, 1.75):                                                             # dark slot bands
    sq9.cyl(QP + Vector((0, 0, h)), QP + Vector((0, 0, h + 0.07)), rz(h) + 0.015, "M_Fit", r1=rz(h + 0.07) + 0.015, seg=24, cap0=False, cap1=False)   # faint ribs (r8: black bands read as a cone)
sq9.build(parent=q, pivot=tuple(QP))
F.navradar("NavRadar", (0, 21.0, 34.7), bar_len=2.0, post=0.3)
F.navradar("SurfRadar", (0, 21.7, 30.9), bar_len=2.4, post=0.2)
br = Part("Foremast_Brackets")                                                               # radar shelf off the pole
br.box((0, 21.45, 30.82), (0.9, 1.0, 0.16), "M_Fit")
br.face([(0, 21.0, 29.9), (0, 21.0, 30.74), (0, 21.85, 30.74)], "M_Fit")
br.build(parent=ROOT)
tc = Part("TACAN")
tc.lathe([(0.0, 0.0), (0.65, 0.0), (0.65, 0.5), (0.3, 0.55), (0.0, 0.55)], (0, -4.6, 41.0), "M_Fit", seg=20)
for k in range(12):
    a = 2 * math.pi * k / 12
    tc.cyl((0.67 * math.cos(a), -4.6 + 0.67 * math.sin(a), 41.05), (0.67 * math.cos(a), -4.6 + 0.67 * math.sin(a), 41.45), 0.04, "M_Black", seg=4)
fine(tc.build(parent=ROOT))
ew = Part("SLQ32")
# r3 critic K7: the box and its sponson ran through the sloped block wall; now each unit stands on a plinth on the
# link house roof just aft of the forward block, antenna housings facing outboard
for s in (-1, 1):
    ew.box((s * 5.5, 20.5, Z03 + 0.3), (1.6, 2.4, 0.6), "M_Super")
    ew.box((s * 5.5, 20.5, Z03 + 1.8), (1.4, 2.2, 2.4), "M_Fit", bevel=0.12)
    for zz in (Z03 + 1.25, Z03 + 2.35):
        ew.box((s * 6.25, 20.5, zz), (0.12, 1.8, 0.95), "M_Fit", bevel=0.04)
ew.build(parent=ROOT)


# ================================================================== weapons sockets (spec 6.1, 6.2)
pads = Part("Weapon_Pads")
for y, z in ((53.3, top_z(53.3)), (-72.0, Z_FANT + 0.15)):
    pads.cyl((0, y, z - 0.25), (0, y, z + 0.25), 2.1, "M_Fit", seg=32)
for s in (-1, 1):
    pads.cyl((s * 6.6, -54.5, Z_MAIN), (s * 6.6, -54.5, Z_MAIN + 0.3), 0.8, "M_Fit", seg=20)
for s in (-1, 1):                                                                            # SVTT foundations (r2: 6-10 cm above deck)
    pads.cyl((s * 5.25, -42.0, Z_MAIN - 0.1), (s * 5.25, -42.0, Z_MAIN + 0.15), 0.85, "M_Fit", seg=20)
for y in (-83.2, -80.2):
    pads.box((-4.8, y, Z_FANT + 0.15), (2.6, 3.2, 0.1), "M_Fit")
pads.build(parent=ROOT)
socket("Mk45_Fwd", (0, 53.3, top_z(53.3) + 0.25), "mk45", 0, preview=False)
socket("Mk45_Aft", (0, -72.0, Z_FANT + 0.4), "mk45", 180, preview=False)
socket("CIWS_S", (5.5, 3.0, Z03 + 1.0), "ciws", 90)
socket("CIWS_P", (-5.5, 3.0, Z03 + 1.0), "ciws", 270)
socket("Mk38_S", (6.6, -54.5, Z_MAIN + 0.3), "mk38", 90)
socket("Mk38_P", (-6.6, -54.5, Z_MAIN + 0.3), "mk38", 270)
socket("Harpoon_A", (-4.8, -83.2, Z_FANT + 0.2), "harpoon_quad", 90, preview=False)
socket("Harpoon_B", (-4.8, -80.2, Z_FANT + 0.2), "harpoon_quad", 270, preview=False)
socket("SVTT_S", (5.25, -42.0, Z_MAIN + 0.15), "svtt", 90)
socket("SVTT_P", (-5.25, -42.0, Z_MAIN + 0.15), "svtt", 270)
for s, nm in ((1, "S"), (-1, "P")):
    for i, y in enumerate((10.0, 12.5)):
        socket("Mk36_%s%d" % (nm, i + 1), (s * 6.8, y, Z02), "mk36", 90 * s - 30 * s + 60 * i * s, preview=False)
    socket("Nulka_" + nm, (s * 6.5, 6.0, Z02), "nulka", 90 if s > 0 else 270, preview=False)
dsp = Part("Decoy_Sponsons")
for s in (-1, 1):
    dsp.box((s * 6.9, 9.3, Z02 - 0.15), (1.4, 8.2, 0.3), "M_Super")
    dsp.box((s * 7.58, 9.3, Z02 + 0.1), (0.04, 8.2, 0.2), "M_Super")                          # toe plate on the outer edge
    # knee brackets from the wall (r5: the bare sponson read as a floating shelf until its decoy modules exist)
    for yk in (5.5, 7.4, 9.3, 11.2, 13.1):
        tri = lambda yy: [(s * 6.27, yy, Z02 - 0.3), (s * 7.5, yy, Z02 - 0.3), (s * 6.27, yy, Z02 - 1.4)]
        dsp.rings([tri(yk - 0.04), tri(yk + 0.04)], "M_Super", cap0=True, cap1=True)
dsp.build(parent=ROOT)


# ================================================================== wall detail (critic r1 K7: bare boxes)
# weathertight doors on the deckhouse sides at each deck level, intake louvre panels on the funnel and link houses
from shipkit.geo import plate, sq
lf, fr, lv = Part("Doors"), Part("Door_Frames"), Part("Louvres")
for s in (-1, 1):
    n = Vector((s, 0, 0))
    for x, ys, z in ((7.5, (24.5, 31.0), Z_MAIN), (7.6, (-12.0, 14.5), Z_MAIN), (6.3, (19.8, -1.8), Z01),
                     (7.0, (-19.5, -27.0), Z_MAIN), (3.0, (-6.5,), Z01)):
        for y in ys:
            F.door(lf, fr, (s * (x - 0.01), y, z + 0.98), n)


def wall_x(x_base, z, flare, z0, z1):
    """x of a funnel-house side whose top is drawn in by `flare` over z0..z1."""
    return x_base - flare * (z - z0) / (z1 - z0)


def louvre(c, n, w=1.6, h=1.0):
    plate(lv, Vector(c) - Vector(n) * 0.01, n, sq(w + 0.12, h + 0.12), 0.05, "M_Fit")          # frame
    plate(lv, Vector(c) + Vector(n) * 0.035, n, sq(w, h), 0.03, "M_Louvre")


for y in (9.6, 12.4, 14.8):                                                                   # forward funnel house
    louvre((wall_x(-6.5, 16.4, -0.15, Z03 - 0.05, 18.8), y, 16.4), (-1, 0, 0))
    louvre((wall_x(2.5, 16.4, 0.15, Z03 - 0.05, 18.8), y, 16.4), (1, 0, 0))
for y in (-21.8, -18.2):                                                                      # aft funnel house
    louvre((wall_x(6.5, 15.9, 0.15, Z03 - 0.05, 17.5), y, 15.9), (1, 0, 0))
for s in (-1, 1):                                                                             # link house intakes
    for y in (15.0, 17.2):
        louvre((s * 6.3, y, Z02 + 0.9), (s, 0, 0), w=1.8, h=1.2)
# r3 critic K2 (blank deckhouse walls): lockers at deck level, vertical pipe runs with clamps, vent trunks with
# louvred faces, on the side walls between the doors
wk = Part("Wall_Kit")


def locker(xw, s, y, z):
    wk.box((s * (xw + 0.24), y, z + 0.55), (0.5, 1.2, 1.1), "M_Fit", bevel=0.03)
    wk.box((s * (xw + 0.49), y, z + 1.08), (0.04, 1.24, 0.06), "M_Fit")                      # drip lip


def pipe(xw, s, y, z0, z1):
    wk.cyl((s * (xw + 0.14), y, z0), (s * (xw + 0.14), y, z1), 0.07, "M_Fit", seg=8)
    for zz in np.arange(z0 + 0.6, z1 - 0.2, 1.4):
        wk.box((s * (xw + 0.07), y, zz), (0.16, 0.2, 0.08), "M_Fit")                          # clamp


def trunk(xw, s, y, z0, h=2.0):
    wk.box((s * (xw + 0.29), y, z0 + h / 2), (0.6, 1.4, h), "M_Super", bevel=0.04)
    plate(lv, Vector((s * (xw + 0.585), y, z0 + h * 0.6)), (s, 0, 0), sq(1.1, h * 0.5), 0.03, "M_Louvre")


for s in (-1, 1):
    for y in (26.4, 27.8):                                                    # forward block, lower storey (33.0 ran into the deck-edge rail, 25.4 into the door)
        locker(7.5, s, y, Z_MAIN)
    pipe(7.5, s, 22.6, Z_MAIN, Z02 - 0.3); pipe(7.5, s, 29.6, Z_MAIN + 1.2, Z02 - 0.3)
    for y in (-14.4, -8.0, 4.0, 18.6):                                        # link house, main deck level
        locker(7.6, s, y, Z_MAIN)
    for y in (-4.0, 9.5):
        trunk(7.6, s, y, Z_MAIN)
    for y in (-10.3, 1.5, 12.2, 20.6):
        pipe(7.6, s, y, Z_MAIN, Z01 - 0.25)
    for y in (2.0, 21.0):                                                     # link house, 01 level (below sponsons)
        pipe(6.3, s, y, Z01, Z03 - 0.3)
    locker(6.3, s, 15.6 if s < 0 else 13.8, Z01)
    for y in (-23.2, -29.4):                                                  # aft house, main deck level
        locker(7.0, s, y, Z_MAIN)
    pipe(7.0, s, -17.2, Z_MAIN, Z01 - 0.25)
    for y in (-28.0, -19.0):                                                  # hangar sides
        trunk(7.0, s, y, Z01 + 0.6, h=2.4)
    pipe(7.0, s, -23.5, Z01, Z03 - 0.3)
wk.build(parent=ROOT)
lf.build(parent=ROOT); fr.build(parent=ROOT); fine(lv.build(parent=ROOT))


# ================================================================== boats, davits, life rafts (spec 2.6)
bt = Part("Boats")
dv = Part("Davits")
for s in (-1, 1):
    F.rhib(bt, s * 5.8, -11.0, Z01 + 0.9, L=7.0, B=2.6)
    for yy in (-13.0, -9.0):                                                                  # cradles
        bt.box((s * 5.8, yy, Z01 + 0.3), (2.0, 0.3, 0.6), "M_Fit")
    base = Vector((s * 6.9, -6.0, Z01))
    dv.cyl(base, base + Vector((0, 0, 4.6)), 0.28, "M_Fit", r1=0.22, seg=12)                  # slewing davit post
    dv.cyl(base + Vector((0, 0, 4.4)), base + Vector((-s * 1.2, -3.8, 5.0)), 0.18, "M_Fit", r1=0.12, seg=10)
    dv.box(base + Vector((0, 0, 1.2)), (0.6, 0.7, 0.8), "M_Fit", bevel=0.06)                  # winch
bt.build(parent=ROOT)
dv.build(parent=ROOT)
rf = Part("Life_Rafts")
for s in (-1, 1):
    for y in np.linspace(2.4, 8.4, 5):                                                       # inboard of the 01 rail (x 7.45), were through it
        F.raft(rf, s * 6.85, y, Z01, along_y=True)
fine(rf.build(parent=ROOT))


# ================================================================== forecastle and ground tackle (spec 7)
gr = Part("Deck_Gear")
for s, col in ((-1, "M_Red"), (1, "M_White")):
    c = Vector((s * 1.6, 67.0, top_z(67.0, s * 1.6)))
    gr.lathe([(0.75, 0.0), (0.75, 0.15), (0.55, 0.2), (0.55, 0.8), (0.7, 0.85), (0.7, 1.0), (0.0, 1.0)], c, "M_Metal", seg=20)
    gr.cyl(c + Vector((0, 0, 1.0)), c + Vector((0, 0, 1.06)), 0.68, col, seg=20)
for y0, y1, x0, x1 in ((67.6, 83.0, -1.6, 0.0), (67.6, 77.0, 1.6, 3.2)):                     # chains in troughs
    n = int(math.hypot(y1 - y0, x1 - x0) / 0.25)
    for k in range(n):
        t = k / n
        p = Vector((x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, 0))
        p.z = top_z(p.y, p.x) + 0.08
        gr.box(p, (0.16, 0.24, 0.05 if k % 2 else 0.16), "M_Chain", yaw=math.degrees(math.atan2(x1 - x0, y1 - y0)))
for s in (-1, 1):                                                                            # line-reel screens
    c = Vector((s * 3.6, 63.0, top_z(63.0, s * 3.6)))
    gr.box(c + Vector((0, 0.95, 0.7)), (2.2, 0.08, 1.4), "M_Fit")
    for dx in (-1.06, 1.06):
        gr.box(c + Vector((dx, 0.4, 0.7)), (0.08, 1.0, 1.38), "M_Fit")
    for dx in (-0.5, 0.5):
        gr.cyl(c + Vector((dx, 0.3, 0.4)) - Vector((0, 0.35, 0)), c + Vector((dx, 0.3, 0.6)) + Vector((0, 0.35, 0)), 0.45, "M_FitDark", seg=14)
for y in (72.0, 58.0, 47.0, -45.0, -62.0, -78.0):
    for s in (-1, 1):
        x = s * (hb_de(y) - 1.0)
        F.bollard(gr, (x, y, top_z(y, x)), yaw=0)
gr.cyl((0, 85.6, deck_z(85.6)), (0, 85.6, deck_z(85.6) + 4.0), 0.06, "M_Fit", r1=0.03, seg=6)   # jackstaff
gr.cyl((0, -86.2, Z_FANT), (0, -86.8, Z_FANT + 5.5), 0.07, "M_Fit", r1=0.035, seg=6)           # ensign staff
fine(gr.build(parent=ROOT))
an = Part("Anchors")
F.anchor(an, (0.0, 82.2, 5.3), Vector((0, 1, 0)), 55)          # stem anchor laid along the 55 deg stem rake into the hawse (was floating 1 m off)
ya = 78.2
from cg52lib import hull_hb
F.anchor(an, (hull_hb(ya, 4.3) + 0.05, ya, 4.2), Vector((1, 0, 0)), 15)                      # starboard pocket anchor
an.build(parent=ROOT)


# ================================================================== bridge roof dressing (r8: bare dark slab; photos show
# an edge rail, signal lamps and small lockers), rail round the SPQ-9B platform
from cg52lib import crect
from shipkit.geo import offset_poly
brd = Part("Bridge_Roof_Kit")
ZR = Z_BR + 0.3
for s in (-1, 1):
    brd.cyl((s * 5.3, 31.6, ZR - 0.02), (s * 5.3, 31.6, ZR + 0.75), 0.1, "M_Fit", seg=10)          # signal lamp pedestal
    brd.cyl((s * 5.3, 31.6, ZR + 0.75), (s * 5.3, 31.6, ZR + 1.05), 0.24, "M_Fit", seg=16)
    brd.cyl((s * 5.3, 31.85, ZR + 0.9), (s * 5.3, 31.88, ZR + 0.9), 0.16, "M_FitDark", seg=16)
    brd.box((s * 4.9, 26.4, ZR + 0.33), (0.6, 1.1, 0.7), "M_Fit", bevel=0.03)                      # lockers
    brd.box((s * 5.4, 28.3, ZR + 0.25), (0.5, 0.8, 0.5), "M_Fit", bevel=0.03)
brd.build(parent=ROOT)
rr = Part("Bridge_Roof_Rails")
BF, BHW = 33.95, 6.3
VIS = crect(22.0, BF + 0.3, BHW + 0.25, cf=1.2, ca=0.4)
rp = [(x, y, ZR) for x, y in offset_poly(VIS, 0.15)]
k0 = max(range(len(rp)), key=lambda i: -rp[i][1] + 0 * rp[i][0])                                # start on the aft edge
rp = rp[k0:] + rp[:k0]
rail(rr, rp, h=1.0, spacing=1.6)                                                              # open on one aft segment (ladder head)
rail(rr, [(-1.22, 21.6, 26.105), (-1.22, 23.97, 26.105), (1.22, 23.97, 26.105), (1.22, 21.6, 26.105)], h=0.9, spacing=1.2)
fine(rr.build(parent=ROOT))


# ================================================================== guard rails (spec 7)
rails = Part("Deck_Rails")
for s in (-1, 1):
    ys = np.linspace(Y_SWEEP0 + 0.3, 64.6, 70)                                                 # main deck edge
    rail(rails, [(s * (hb_de(y) - 0.15), y, deck_z(y)) for y in ys], spacing=1.8)
    ys = np.linspace(-86.0, Y_BREAK - 0.4, 12)                                                 # fantail
    rail(rails, [(s * (hb_de(y) - 0.15), y, Z_FANT) for y in ys], spacing=1.8)
    rail(rails, [(s * 7.45, -15.5, Z01), (s * 7.45, 21.4, Z01)], spacing=1.8)                  # 01 walkway edge
    rail(rails, [(s * 6.95, -30.8, Z01), (s * 6.95, -15.5, Z01)], spacing=1.8)
    rail(rails, [(s * 7.65, -31.6, Z03), (s * 7.65, -22.0, Z03)], spacing=1.8)       # gallery
    xo = s * 8.25
    rail(rails, [(s * 2.75, 0.05, Z03 + 1.0), (xo, 0.05, Z03 + 1.0), (xo, 5.95, Z03 + 1.0), (s * 2.75, 5.95, Z03 + 1.0)], spacing=1.4)
rail(rails, [(-7.65, -31.9, Z03), (7.65, -31.9, Z03)], spacing=1.8)
# break edge: round the whole raised deck aft of the sweep (Takeru 2026-12-12 "missing liferails": only the 9 m centre
# face had one; the cut-back corners and sides down to the sweep were open), plus a stern rail across the transom
yb0, yb1 = Y_BREAK, Y_SWEEP0 + 0.22                                                  # stops short of the side rail's first post
bp = [(-(hb_de(yb1) - 0.15), yb1), (-(hb_de(yb0 + 2.6) - 0.2), yb0 + 2.5), (-4.35, yb0 + 0.12), (-3.5, yb0 + 0.12)]
bs = [(-2.5, yb0 + 0.12), (4.35, yb0 + 0.12), (hb_de(yb0 + 2.6) - 0.2, yb0 + 2.5), (hb_de(yb1) - 0.15, yb1)]
for pts in (bp, bs):                                                                          # open at the fantail stair (x -3)
    rail(rails, [(x, y, Z_MAIN + 0.03) for x, y in pts], spacing=1.8)
rail(rails, [(-(hb_de(-86.1) - 0.2), -86.1, Z_FANT), (hb_de(-86.1) - 0.2, -86.1, Z_FANT)], spacing=1.8)   # stern
fine(rails.build(parent=ROOT))


# ================================================================== ladders, whips (spec 7)
lad = Part("Ladders")
F.stair(lad, (-3.0, Y_BREAK - 2.8, Z_FANT), (-3.0, Y_BREAK - 0.05, Z_MAIN), width=0.8)       # fantail -> main deck
for s in (-1, 1):
    F.stair(lad, (s * 3.4, -55.4, Z_MAIN), (s * 3.4, -52.4, Z01 - 0.02), width=0.8)          # main -> flight deck
F.ladder(lad, 0.0, -9.75, Z01, Z02, (0, -1, 0))
fine(lad.build(parent=ROOT))
wh = Part("Whips")
for x, y, z, Lw in ((-6.0, 33.2, Z_BR + 0.3, 9.0), (6.0, 33.2, Z_BR + 0.3, 9.0), (-5.9, -29.9, 18.2, 9.0), (6.5, -16.0, Z03, 9.0),
                    (-5.8, -85.8, Z_FANT, 8.0), (5.8, -85.8, Z_FANT, 8.0)):
    F.whip(wh, x, y, z, Lw)
fine(wh.build(parent=ROOT))
