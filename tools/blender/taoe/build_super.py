# T-AOE-6 superstructure (spec 3, 5): forward deckhouse, bridge block (levels 1-2 with open side galleries, full-beam
# level 3 with swept window corners, pilot-house top), centre spine and shoulders, elevator trunk, aft house, intake
# houses, two banded funnel casings with uptakes, hangar block (2 bays, real interior, roll-up doors as sequenced
# slide panels into drum housings), wing decks on posts, helo control station.
import math
import numpy as np
import bpy
from mathutils import Vector
from tolib import (Part, hb_de, ROOTNAME, round_rect, empty, FD_Z, UN_Z, BR_Z, fine, plate, sq, deck_z, fcsle_z)

ROOT = bpy.data.objects[ROOTNAME]


def rect(y0, y1, x0, x1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def crect(y0, y1, hx, c, xc=0.0):
    return [(xc - hx + c, y0), (xc + hx - c, y0), (xc + hx, y0 + c), (xc + hx, y1 - c), (xc + hx - c, y1), (xc - hx + c, y1),
            (xc - hx, y1 - c), (xc - hx, y0 + c)]


def slab(part, poly, z0, z1, m="M_Super"):
    part.rings([[(x, y, z0) for x, y in poly], [(x, y, z1) for x, y in poly]], m)


GL = Part("Glass")


def panes(p0, p1, z0, z1, n, normal, inset=0.0, w=None):
    """n window panes along the wall from p0 to p1 (x, y), sill z0, head z1, 3 cm proud of the wall plane."""
    p0 = Vector((p0[0], p0[1], 0)); p1 = Vector((p1[0], p1[1], 0))
    L = (p1 - p0).length
    pitch = L / n
    pw = w or pitch * 0.8
    nn = Vector(normal).normalized()
    for k in range(n):
        c = p0.lerp(p1, (k + 0.5) / n) + nn * 0.0
        plate(GL, (c.x, c.y, (z0 + z1) / 2), nn, sq(pw, z1 - z0), 0.03, "M_Glass")


# ------------------------------------------------------------------ forward deckhouse (Y +83 .. +88)
FH = Part("Fwd_House")
slab(FH, crect(82.9, 88.0, 5.0, 0.4), fcsle_z(83.0) - 0.3, 17.0)
FH.build(parent=ROOT)

# ------------------------------------------------------------------ bridge block levels 1-2 (Z 16.5 .. 22.5), galleries
BB = Part("Bridge_Lower")
slab(BB, crect(50.0, 77.0, 13.5, 0.3), BR_Z - 0.3, 22.5)
BB.build(parent=ROOT)
GA = Part("Bridge_Galleries")
for s in (-1, 1):
    for zd in (19.5,):                                                 # level-2 gallery deck, out to the ship side
        x0, x1 = 13.45, 16.0
        GA.box((s * (x0 + x1) / 2, 63.5, zd - 0.15), (x1 - x0, 23.0, 0.3), "M_Super")
    for y in (52.0, 57.5, 63.0, 68.5, 74.5):                           # gallery posts at the ship side
        GA.box((s * 15.8, y, (BR_Z + 0.5 + 19.35) / 2), (0.3, 0.3, 19.35 - BR_Z - 0.5), "M_Super")
GA.build(parent=ROOT)

# ------------------------------------------------------------------ level 3 (bridge, full beam, swept window corners)
L3Y1, WINGY = 77.6, 74.0
L3 = [(-16.3, 50.0), (16.3, 50.0), (16.3, WINGY), (11.0, L3Y1), (-11.0, L3Y1), (-16.3, WINGY)]
B3 = Part("Bridge_Top")
slab(B3, L3, 22.5, 25.5)
B3.build(parent=ROOT)
panes((-11.0, L3Y1 + 0.0), (11.0, L3Y1), 23.3, 24.7, 18, (0, 1, 0), w=1.0)
for s in (-1, 1):
    a, b = (s * 11.0, L3Y1), (s * 16.3, WINGY)
    d = Vector((b[0] - a[0], b[1] - a[1], 0)); n = Vector((d.y, -d.x, 0)) * (-s); n.normalize()
    if n.y < 0:
        n = -n
    panes(a, b, 23.3, 24.7, 5, n, w=1.0)
    panes((s * 16.3, WINGY - 0.6), (s * 16.3, WINGY - 6.0), 23.3, 24.7, 4, (s, 0, 0), w=1.0)
    panes((s * 13.5, 75.5), (s * 13.5, 54.0), 20.1, 21.2, 9, (s, 0, 0), w=0.9)     # level-2 portlights in the gallery
    panes((s * 13.5, 75.5), (s * 13.5, 54.0), 17.2, 18.2, 9, (s, 0, 0), w=0.9)     # level 1
panes((-9.0, 77.0), (9.0, 77.0), 20.1, 21.2, 10, (0, 1, 0), w=0.9)                 # level-2 front

# ------------------------------------------------------------------ pilot-house top (front raked 15 deg)
PH = Part("Pilot_Top")
t15 = math.tan(math.radians(15)) * 2.8
PH.rings([[(x, y, 25.5) for x, y in crect(60.0, 71.0, 5.5, 0.3)],
          [(x, (y - t15) if y > 65 else y, 28.3) for x, y in crect(60.0, 71.0, 5.5, 0.3)]], "M_Super")
PH.build(parent=ROOT)
panes((-4.5, 71.0 - t15 / 2), (4.5, 71.0 - t15 / 2), 26.4, 27.6, 7, (0, 1, 0.27), w=1.0)

# ------------------------------------------------------------------ centre spine + shoulders (Y -20 .. +50)
SP = Part("Spine")
slab(SP, crect(-20.0, 50.0, 4.5, 0.25), UN_Z - 0.1, 17.5)
SP.build(parent=ROOT)
SH = Part("Shoulders")
slab(SH, crect(-20.0, 49.9, 9.5, 0.4), UN_Z - 0.1, 13.0)
SH.build(parent=ROOT)

# ------------------------------------------------------------------ aft house, elevator trunk, upper block
AH = Part("Aft_House")
slab(AH, crect(-66.2, -20.0, 11.0, 0.5), UN_Z - 0.1, 20.0)
AH.build(parent=ROOT)
ET = Part("Elevator_Trunk")
slab(ET, crect(-27.0, -19.0, 4.0, 0.2, xc=-3.0), 19.9, 23.5)
slab(ET, crect(-20.2, -19.0, 4.0, 0.2, xc=-3.0), UN_Z - 0.1, 20.1)
ET.build(parent=ROOT)
UB = Part("Aft_Upper")
slab(UB, crect(-74.0, -64.0, 3.5, 0.2, xc=-5.5), 18.4, 22.5)
UB.box((-0.5, -71.0, 19.7), (2.0, 3.0, 2.6), "M_Super", bevel=0.08)
UB.build(parent=ROOT)

# ------------------------------------------------------------------ intakes + funnel casings with uptakes (spec 3.1)
IN = Part("Intakes")
slab(IN, crect(-50.0, -40.0, 4.0, 0.3), 19.9, 24.5)
IN.build(parent=ROOT)
LV = Part("Intake_Louvres")
for s in (-1, 1):
    for y in (-48.6, -46.7, -43.3, -41.4):
        for z in (21.2, 23.2):
            plate(LV, (s * 4.0, y, z), (s, 0, 0), sq(1.4, 1.8), 0.06, "M_Louvre")
LV.build(parent=ROOT)
for nm, yc in (("Fwd", -35.0), ("Aft", -55.0)):
    F = Part("Funnel_" + nm)
    poly = round_rect(-4.5, 4.5, yc - 4.0, yc + 4.0, 0.8, 4)
    slab(F, poly, 19.9, 26.2, "M_Funnel")
    inner = round_rect(-4.2, 4.2, yc - 3.7, yc + 3.7, 0.6, 4)
    F.rings([[(x, y, 26.2) for x, y in poly], [(x, y, 26.5) for x, y in poly], [(x, y, 26.5) for x, y in inner],
             [(x, y, 26.3) for x, y in inner]], "M_FunnelBlack", cap0=False, cap1=True)
    for x in (-1.4, 1.4):                                               # two large uptakes
        F.lathe([(1.1, 26.2), (1.1, 28.2), (1.18, 28.2), (1.18, 28.45), (0.95, 28.45), (0.95, 27.2)], (x, yc + 0.6, 0),
                "M_FunnelBlack", seg=24, caps=False)
        F.lathe([(0.96, 27.2), (0.0, 27.2)], (x, yc + 0.6, 0), "M_Soot", seg=24, caps=False)
    for k, x in enumerate((-1.6, 0.0, 1.6)):                            # three small pipes, tops bent aft
        b = Vector((x, yc - 2.6, 26.2)); m1 = b + Vector((0, 0, 1.6)); t = m1 + Vector((0, -0.9, 0.5))
        F.cyl(b, m1, 0.35, "M_FunnelBlack", seg=12, cap1=False)
        F.cyl(m1, t, 0.35, "M_FunnelBlack", seg=12, cap0=False)
    F.build(parent=ROOT)
    empty("Exhaust_" + nm + "_P", (-1.4, yc + 0.6, 28.5), ROOT)
    empty("Exhaust_" + nm + "_S", (1.4, yc + 0.6, 28.5), ROOT)

# ------------------------------------------------------------------ hangar block (spec 5): 2 bays, doors at Y -85
HY0, HY1 = -85.0, -66.0
HZ0, HZ1 = FD_Z, 18.5
OPEN = 17.0                          # door head (the drum housing sits above it inside)
BAYS = (("S", 1.4, 8.0), ("P", -8.0, -1.4))
HG = Part("Hangar")
HG.box((0, (HY0 + HY1) / 2 + 0.05, HZ1 - 0.25), (20.0, HY1 - HY0 - 0.1, 0.5), "M_Super")            # roof
for s in (-1, 1):
    HG.box((s * 9.85, (HY0 + HY1) / 2, (HZ0 + HZ1 - 0.5) / 2), (0.3, HY1 - HY0, HZ1 - 0.5 - HZ0), "M_Super")   # side walls
HG.box((0, HY1 - 0.15, (HZ0 + HZ1 - 0.5) / 2), (19.4, 0.3, HZ1 - 0.5 - HZ0), "M_Super")                           # forward wall
HG.box((0, -75.5, (HZ0 + HZ1 - 0.5) / 2), (0.3, 18.0, HZ1 - 0.5 - HZ0), "M_Super")                    # centre bulkhead
# aft face: pieces round the two openings (wall 0.3 thick from Y -85.0)
for x0, x1 in ((-10.0, -8.0), (-1.4, 1.4), (8.0, 10.0)):
    HG.box(((x0 + x1) / 2, HY0 + 0.15, (HZ0 + HZ1 - 0.5) / 2), (x1 - x0, 0.3, HZ1 - 0.5 - HZ0), "M_Super")
for _, x0, x1 in BAYS:                                                 # thin fascia above each opening
    HG.box(((x0 + x1) / 2, HY0 + 0.025, (OPEN + HZ1 - 0.5) / 2), (x1 - x0, 0.05, HZ1 - 0.5 - OPEN), "M_Super")
HG.build(parent=ROOT)
HI = Part("Hangar_Interior")                                           # inward-facing room per bay (white paint)
for _, x0, x1 in BAYS:
    xa, xb = (x0 - 1.1, x1 + 1.55) if x0 > 0 else (x0 - 1.55, x1 + 1.1)
    xa, xb = (0.16, 9.69) if x0 > 0 else (-9.69, -0.16)
    ya, yb, za, zb = HY0 + 0.31, HY1 - 0.31, HZ0 + 0.03, HZ1 - 0.51
    v = [(xa, ya, za), (xb, ya, za), (xb, yb, za), (xa, yb, za), (xa, ya, zb), (xb, ya, zb), (xb, yb, zb), (xa, yb, zb)]
    for f, m in (((0, 3, 2, 1), "M_HangarFloor"), ((4, 5, 6, 7), "M_HangarInt"), ((0, 1, 5, 4), None), ((1, 2, 6, 5), "M_HangarInt"),
                 ((2, 3, 7, 6), "M_HangarInt"), ((3, 0, 4, 7), "M_HangarInt")):
        if m:
            HI.face([v[i] for i in reversed(f)], m)                    # reversed: normals point into the room
HI.build(parent=ROOT, recalc=False)
for nm, x0, x1 in BAYS:                                                # light strips in the overhead
    LT = Part("Hangar_Lights_" + nm)
    for xx in (x0 + 1.5, x1 - 1.5):
        LT.box((xx, -75.5, HZ1 - 0.95), (0.25, 14.0, 0.06), "M_Light")
        LT.box((xx, -75.5, HZ1 - 0.87), (0.4, 14.2, 0.16), "M_Fit")             # fitting body under the frames
    fine(LT.build(parent=ROOT))
HF = Part("Hangar_Frames")                                             # web frames on the walls and deck beams overhead
for _, x0, x1 in BAYS:
    xa, xb = (0.16, 9.69) if x0 > 0 else (-9.69, -0.16)
    for y in np.arange(-82.4, -67.0, 2.4):
        for x in (xa + 0.12, xb - 0.12):
            HF.box((x, y, (HZ0 + HZ1 - 0.51) / 2), (0.24, 0.2, HZ1 - 0.51 - HZ0 - 0.04), "M_HangarInt")
        HF.box(((xa + xb) / 2, y, HZ1 - 0.51 - 0.15), (xb - xa - 0.02, 0.2, 0.3), "M_HangarInt")
    for y in (-81.2, -71.6):                                            # tool lockers along the inboard wall
        xl = xa + 0.5 if x0 > 0 else xb - 0.5
        HF.box((xl, y, HZ0 + 0.95), (0.7, 1.6, 1.9), "M_Fit", bevel=0.04)
HF.build(parent=ROOT)

# roll-up doors: each bay's curtain is 11 horizontal panels; panel k slides up (lift_m) into a drum housing above the
# opening inside the hangar; win1 = its travel / the bottom panel's travel, so all panels move together (Renhai rig)
NP = 11
PH_ = (OPEN - HZ0) / NP
for nm, x0, x1 in BAYS:
    HS = Part("Hangar_" + nm + "_Housing")
    HS.box(((x0 + x1) / 2, HY0 + 0.6, (OPEN + HZ1 - 0.5) / 2 + 0.02), (x1 - x0 + 0.4, 1.0, HZ1 - 0.5 - OPEN - 0.04), "M_Fit", bevel=0.15)
    HS.build(parent=ROOT)
    top_travel = OPEN + 0.05 - HZ0
    for k in range(NP):
        zb = HZ0 + k * PH_
        travel = OPEN + 0.05 - zb
        e = empty("Hangar_%s_Slide_%02d" % (nm, k + 1), ((x0 + x1) / 2, HY0 + 0.12, zb), ROOT)
        e["lift_m"] = float(travel)
        e["win1"] = float(travel / top_travel)
        e["rate"] = 0.12
        p = Part("Hangar_%s_Panel_%02d" % (nm, k + 1))
        p.box(((x0 + x1) / 2, HY0 + 0.12, zb + PH_ / 2), (x1 - x0 - 0.02, 0.06, PH_ - 0.01), "M_Shutter")
        p.build(parent=e, pivot=((x0 + x1) / 2, HY0 + 0.12, zb))
    # hazard-striped sill and door frame
    HZ = Part("Hangar_%s_Sill" % nm)
    HZ.box(((x0 + x1) / 2, HY0 - 0.25, HZ0 + 0.06), (x1 - x0, 0.5, 0.12), "M_Hazard")
    for xx in (x0 - 0.12, x1 + 0.12):
        HZ.box((xx, HY0 - 0.06, (HZ0 + OPEN) / 2), (0.24, 0.12, OPEN - HZ0), "M_Fit")
    HZ.build(parent=ROOT)
    empty("Hangar_Spot_" + nm, ((x0 + x1) / 2 + (0.0), -76.5, HZ0), ROOT)

# ------------------------------------------------------------------ wing decks either side of the hangar (Z +15.0)
WD = Part("Wing_Decks")
for s in (-1, 1):
    WD.box((s * 13.15, -74.0, 14.85), (6.3, 24.0, 0.3), "M_Super")
    for y in (-85.0, -81.0, -77.0, -73.0, -69.0, -65.0, -62.5):
        WD.box((s * 15.95, y, 13.6), (0.3, 0.3, 2.2), "M_Super")
WD.build(parent=ROOT)

# ------------------------------------------------------------------ helo control station on the hangar roof
HC = Part("Helo_Control")
slab(HC, crect(-84.5, -81.5, 1.5, 0.15, xc=-2.0), HZ1 - 0.02, 21.0)
HC.build(parent=ROOT)
for x in (-3.0, -2.0, -1.0):
    plate(GL, (x, -84.5, 19.9), (0, -1, 0), sq(0.8, 1.0), 0.03, "M_Glass")
for s in (-1, 1):
    plate(GL, (-2.0 + s * 1.5, -83.2, 19.9), (s, 0, 0), sq(1.6, 1.0), 0.03, "M_Glass")
# ------------------------------------------------------------------ wall detail (critic 1): watertight doors, vent grilles,
# ladders on the house sides that were bare boxes
WDT = Part("Wall_Details")


def door(c, n):
    n = Vector(n)
    plate(WDT, c, n, round_rect(-0.52, 0.52, -1.08, 1.08, 0.18, 3), 0.03, "M_Fit")          # frame / coaming
    plate(WDT, Vector(c) + n * 0.03, n, round_rect(-0.4, 0.4, -0.95, 0.95, 0.15, 3), 0.04, "M_Fit")   # leaf
    t = Vector((0, 0, 1)).cross(n).normalized()
    for dz in (-0.6, 0.0, 0.6):                                                               # dogs
        WDT.box(Vector(c) + n * 0.1 + t * 0.32 + Vector((0, 0, dz)), (0.08, 0.08, 0.08), "M_Metal")


def vent(c, n, w=0.9, h=0.6):
    plate(WDT, c, n, sq(w + 0.12, h + 0.12), 0.03, "M_Fit")
    plate(WDT, Vector(c) + Vector(n) * 0.03, Vector(n), sq(w, h), 0.02, "M_Louvre")


def ladder(x, y, z0, z1, n):
    n = Vector(n); t = Vector((0, 0, 1)).cross(n).normalized()
    b = Vector((x, y, 0)) + n * 0.2
    for d in (-0.22, 0.22):
        WDT.cyl(b + t * d + Vector((0, 0, z0)), b + t * d + Vector((0, 0, z1 + 1.0)), 0.03, "M_Fit", seg=6)
        for z in (z0 + 0.6, z1 - 0.4):
            WDT.cyl(b + t * d + Vector((0, 0, z)), b + t * d - n * 0.2 + Vector((0, 0, z)), 0.025, "M_Fit", seg=4)
    for z in np.arange(z0 + 0.3, z1, 0.3):
        WDT.cyl(b - t * 0.22 + Vector((0, 0, z)), b + t * 0.22 + Vector((0, 0, z)), 0.018, "M_Fit", seg=4)


for s_ in (-1, 1):
    nx = (s_, 0, 0)
    for y in (-24.0, -31.0, -47.0, -58.0):                                    # aft house sides, main deck level
        door((s_ * 11.0, y, UN_Z + 1.1), nx)
    for y in (-27.0, -44.0, -52.0, -61.0):
        vent((s_ * 11.0, y, 16.5), nx)
    ladder(s_ * 11.0, -64.6, 15.0, 20.0, nx)
    for y in (41.0, 20.0, 3.0, -12.0):                                        # spine sides above the shoulders
        door((s_ * 4.5, y, 13.0 + 1.1), nx)
    for y in (35.0, 7.0, -3.0):
        vent((s_ * 4.5, y, 16.2), nx, 1.2, 0.5)
    for y in (40.0, 21.0, 4.0, -2.0):                                         # shoulder sides on the UNREP deck
        door((s_ * 9.5, y, UN_Z + 1.1), nx)
    ladder(s_ * 9.5, 36.0, UN_Z, 13.0, nx)
    door((s_ * 8.3, -20.0, 13.0 + 1.1), (0, 1, 0))                            # aft house forward face, on the shoulder roof
    vent((s_ * 9.6, -20.0, 17.6), (0, 1, 0), 1.0, 0.7)
WDT.build(parent=ROOT)

GL.build(parent=ROOT)
