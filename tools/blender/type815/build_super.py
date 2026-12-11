# Type 815G superstructure (spec 2, 3): lower forward house, forward house, bridge with visor roof, mast house and
# mast, the twin funnel casings with black flared trays, service block, aft house and hangar with its roller door,
# and the six radomes (mid sphere, aft sphere on its pyramid and service ring, bridge drum, two hangar bulbs, fore
# ball). Every block is built from the spec's numbers; panes are separate glass plates 3 cm proud of the walls.
import math
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, root, zrings, fine, exhaust, spinner, empty, rail, cover, slide
from shipkit import fittings as F
from type815lib import deck_z, hb_de, Z_01, Z_HELO, Z_GALL

ROOT = root()


def crect(y0, y1, x, c=0.0, cf=None, ca=None):
    """Plan ring (CCW from above) of a block y0..y1, half-width x, corners chamfered c (front cf / aft ca)."""
    cf = c if cf is None else cf
    ca = c if ca is None else ca
    return [(-x + ca, y0), (x - ca, y0), (x, y0 + ca), (x, y1 - cf), (x - cf, y1), (-x + cf, y1), (-x, y1 - cf), (-x, y0 + ca)]


def ring(plan, z):
    return [(x, y, z) for x, y in plan]


def block(name, plans, m="M_Super"):
    p = Part(name)
    p.rings([ring(pl, z) for z, pl in plans], m)
    return p.build(parent=ROOT)


def panes(part, n, a, b, z0, z1, w=0.45, gap=0.25, pair=True, out=None):
    """Rows of window panes along a wall from a to b (plan points, wall face), 3 cm proud. Paired windows by default."""
    a, b = Vector((a[0], a[1], 0)), Vector((b[0], b[1], 0))
    t = (b - a).normalized(); L = (b - a).length
    nrm = Vector(out) if out else Vector((t.y, -t.x, 0))
    step = L / n
    for k in range(n):
        c = a + t * (step * (k + 0.5))
        offs = (-(w + gap) / 2, (w + gap) / 2) if pair else (0.0,)
        for o in offs:
            q = c + t * o + nrm * 0.012
            ww = w / 2
            part.face([q - t * ww + Vector((0, 0, z0)), q + t * ww + Vector((0, 0, z0)), q + t * ww + Vector((0, 0, z1)),
                       q - t * ww + Vector((0, 0, z1))], "M_Glass")
            f = q - nrm * 0.006; b = 0.06
            for (u0, u1, v0, v1) in ((-ww - b, ww + b, z0 - b, z0), (-ww - b, ww + b, z1, z1 + b), (-ww - b, -ww, z0, z1), (ww, ww + b, z0, z1)):
                frames.face([f + t * u0 + Vector((0, 0, v0)), f + t * u1 + Vector((0, 0, v0)), f + t * u1 + Vector((0, 0, v1)),
                             f + t * u0 + Vector((0, 0, v1))], "M_FitDark")


glass = Part("Glass")
frames = Part("Window_Frames")

# ------------------------------------------------------------------ A. lower forward house (Y 19.8 .. 37, Z 4.4 .. 7.4)
A_PLAN = [(-7.6, 19.8), (7.6, 19.8), (7.6, 29.0), (6.0, 34.9), (3.5, 37.0), (-3.5, 37.0), (-6.0, 34.9), (-7.6, 29.0)]
blockA = Part("Fwd_House_Low")
blockA.rings([ring(A_PLAN, 4.3), ring(A_PLAN, Z_01 - 0.25)], "M_Super")
A_TOP = [(x * (1 + 0.4 / abs(x)) if abs(x) > 0.1 else x, y + (0.4 if y > 36 else (0.3 if y > 34 else 0.0))) for x, y in A_PLAN]
A_TOP[0] = (-hb_de(19.8) + 0.2, 19.8); A_TOP[1] = (hb_de(19.8) - 0.2, 19.8)
A_TOP[2] = (7.9, 29.0); A_TOP[7] = (-7.9, 29.0)
blockA.rings([ring(A_TOP, Z_01 - 0.25), ring(A_TOP, Z_01)], "M_Deck")
blockA.build(parent=ROOT)

# ------------------------------------------------------------------ B. forward house (Y 6 .. 33, hb 6.0, Z 7.4 .. 13.0)
B = crect(6.0, 33.0, 6.0, cf=1.0, ca=0.3)
block("Fwd_House", [(Z_01 - 0.02, B), (13.0, B)])
for s in (-1, 1):
    for zr in (9.0, 11.4):                                 # two rows of paired windows, 6 pairs per side
        panes(glass, 6, (s * 6.0, 8.0), (s * 6.0, 31.0), zr - 0.45, zr + 0.45, out=(s, 0, 0))
for zr in (9.0, 11.4):                                     # 4 pairs on the front
    panes(glass, 4, (-5.0, 33.0), (5.0, 33.0), zr - 0.45, zr + 0.45, out=(0, 1, 0))

# ------------------------------------------------------------------ C. bridge (Y 24 .. 34, Z 13 .. 15.8), chamfered overhang, leaning windows
C0 = crect(24.0, 33.0, 6.0, cf=1.0, ca=0.3)
C1 = crect(24.0, 33.8, 6.4, cf=1.2, ca=0.3)
C2 = crect(24.0, 34.15, 6.55, cf=1.3, ca=0.3)
block("Bridge", [(13.0 - 0.02, C0), (13.6, C1), (13.9, C1), (15.1, C2), (15.8, C2)])
VIS = crect(23.6, 34.95, 7.3, cf=2.0, ca=0.6)              # visor roof: overhangs 0.8 all round, corners cut 45 deg
block("Bridge_Roof", [(15.78, crect(23.8, 34.1, 6.5, cf=1.3, ca=0.4)), (15.8, VIS), (16.0, VIS)], "M_Super")
# window band: 7 front panes, 3 per side, tops leaning out like the wall
lean = (15.1 - 13.9)
for k in range(7):
    x0 = -4.55 + k * 1.3
    glass.face([(x0, 33.812, 13.95), (x0 + 1.15, 33.812, 13.95), (x0 + 1.15, 34.162, 15.05), (x0, 34.162, 15.05)], "M_Glass")
for s in (-1, 1):
    for k in range(3):
        y0 = 25.0 + k * 2.6
        glass.face([(s * 6.412, y0, 13.95), (s * 6.412, y0 + 2.2, 13.95), (s * 6.562, y0 + 2.2, 15.05), (s * 6.562, y0, 15.05)], "M_Glass")
    # 45 deg front corner panes
    o = 0.012 * 0.7071
    glass.face([(s * (5.35 + o), 33.65 + o, 13.95), (s * (6.25 + o), 32.75 + o, 13.95), (s * (6.4 + o), 33.0 + o, 15.05),
                (s * (5.4 + o), 34.0 + o, 15.05)], "M_Glass")
# open bridge wings with solid dodgers (Y 24 .. 28 out to 7.6)
wings = Part("Bridge_Wings")
for s in (-1, 1):
    wings.box((s * 7.0, 26.0, 13.1), (1.3, 4.0, 0.2), "M_Deck")
    wings.box((s * 7.6, 26.0, 13.75), (0.08, 4.0, 1.1), "M_Super")
    wings.box((s * 6.95, 27.96, 13.75), (1.21, 0.08, 1.1), "M_Super")
    for y in (24.6, 27.4):                                 # brackets under the wing
        wings.cyl((s * 5.98, y, 12.1), (s * 7.2, y, 13.02), 0.09, "M_Super", seg=6)
wings.build(parent=ROOT)

# ------------------------------------------------------------------ E. mast house + F. main mast (centre Y +13)
block("Mast_House", [(12.98, crect(9.0, 18.0, 3.2, c=0.3)), (16.0, crect(9.0, 18.0, 3.2, c=0.3))])
mast = Part("Mainmast")
mast.rings([ring([(-2.1, 11.2), (2.1, 11.2), (2.1, 14.8), (-2.1, 14.8)], 15.98),
            ring([(-0.9, 13.2), (0.9, 13.2), (0.9, 14.8), (-0.9, 14.8)], 26.0)], "M_Super")
for z, span, dep in ((23.5, 7.0, 0.9), (26.0, 5.0, 0.7)):     # plated wedge yardarms swept aft 15 deg (t1 K4)
    for s_ in (-1, 1):
        L = span / 2 - 0.8
        sweep = math.tan(math.radians(15)) * L
        a0 = (s_ * 0.8, 14.6, z - dep / 2); 
        mast.rings([[(s_ * 0.8, 14.6, z - dep / 2), (s_ * 0.8, 13.6, z - 0.05), (s_ * 0.8, 13.6, z + 0.12), (s_ * 0.8, 14.6, z + 0.12)],
                    [(s_ * (0.8 + L), 14.3 - sweep, z - 0.12), (s_ * (0.8 + L), 13.9 - sweep, z - 0.02), (s_ * (0.8 + L), 13.9 - sweep, z + 0.08), (s_ * (0.8 + L), 14.3 - sweep, z + 0.08)]], "M_Super")
mast.box((0, 14.0, 26.1), (3.0, 2.4, 0.2), "M_Deck")       # upper platform
mast.build(parent=ROOT)
plat = Part("Mast_Platform")                               # lower platform: grating deck on a beam frame, truss bracing to the tower (t1 K4)
plat.box((0, 13.0, 20.0), (10.0, 7.0, 0.08), "M_Grating")
for y in (9.55, 16.45):
    plat.box((0, y, 19.88), (10.0, 0.14, 0.24), "M_Fit")
for x in (-4.95, -2.4, 2.4, 4.95):
    plat.box((x, 13.0, 19.88), (0.14, 7.0, 0.24), "M_Fit")
for s_ in (-1, 1):
    for y in (9.6, 13.0, 16.4):
        plat.cyl((s_ * 2.0, 13.0 if y == 13.0 else (11.4 if y < 13 else 14.6), 17.2), (s_ * 4.9, y, 19.78), 0.07, "M_Fit", seg=6)
        plat.cyl((s_ * 2.4, y, 19.78), (s_ * 4.9, y, 19.78 - 1.4), 0.05, "M_Fit", seg=6)
    plat.cyl((s_ * 4.9, 9.6, 18.4), (s_ * 4.9, 16.4, 18.4), 0.05, "M_Fit", seg=6)
    plat.cyl((s_ * 1.0, 11.3, 17.6), (s_ * 1.0, 9.6, 19.78), 0.07, "M_Fit", seg=6)
    plat.cyl((s_ * 1.0, 14.7, 17.6), (s_ * 1.0, 16.4, 19.78), 0.07, "M_Fit", seg=6)
plat.build(parent=ROOT)
prail = Part("Mast_Rails")
pr = [(-5.0, 9.5), (5.0, 9.5), (5.0, 16.5), (-5.0, 16.5), (-5.0, 9.5)]
F.lifeline(prail, [(x, y, 20.08) for x, y in pr], h=1.0, spacing=1.6)
fine(prail.build(parent=ROOT, recalc=False))
lat = Part("Mast_Lattice")                                 # square lattice topmast 1.5 -> 0.7, Z 26 .. 35, X-braced 1.5 m bays
zs = np.linspace(26.2, 35.0, 7)
hw = lambda z: 0.75 - 0.4 * (z - 26.2) / 8.8
cy = 14.0
for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
    lat.cyl((sx * hw(26.2), cy + sy * hw(26.2), 26.2), (sx * hw(35.0), cy + sy * hw(35.0), 35.0), 0.06, "M_Fit", seg=6)
for z0, z1 in zip(zs[:-1], zs[1:]):
    for (ax, ay), (bx, by) in (((-1, -1), (1, -1)), ((1, -1), (1, 1)), ((1, 1), (-1, 1)), ((-1, 1), (-1, -1))):
        lat.cyl((ax * hw(z0), cy + ay * hw(z0), z0), (bx * hw(z1), cy + by * hw(z1), z1), 0.03, "M_Fit", seg=4)
        lat.cyl((bx * hw(z0), cy + by * hw(z0), z0), (ax * hw(z1), cy + ay * hw(z1), z1), 0.03, "M_Fit", seg=4)
        lat.cyl((ax * hw(z1), cy + ay * hw(z1), z1), (bx * hw(z1), cy + by * hw(z1), z1), 0.035, "M_Fit", seg=4)
lat.cyl((0, cy, 34.8), (0, cy, 37.2), 0.07, "M_Fit", r1=0.04, seg=6)
lat.cyl((0, cy, 36.2), (0, cy - 1.4, 36.9), 0.035, "M_Fit", seg=4)          # ensign gaff
fine(lat.build(parent=ROOT))
empty("Flag", (0, cy - 1.3, 36.6), ROOT)
F.navradar("NavRadar_P", (-4.3, 13.0, 20.08), bar_len=2.0)
F.navradar("NavRadar_S", (4.3, 13.0, 20.08), bar_len=2.0)
mh = empty("MastRadar", (0, 14.9, 26.2), ROOT)
mrot = Part("MastRadar_Rot")
mrot.cyl((0, 14.9, 26.2), (0, 14.9, 26.5), 0.22, "M_Fit", seg=10)
mrot.box((0, 14.9, 26.75), (1.2, 0.6, 0.5), "M_Super", bevel=0.08)
mrot.build(parent=mh, pivot=(0, 14.9, 26.2))

# ------------------------------------------------------------------ G. twin funnel casings with black flared trays (Y -16.5 .. -9.5)
for nm, cx in (("P", -3.5), ("S", 3.5)):
    trunk = crect(-16.5, -9.5, 2.6, c=0.25)
    tr = [(x + cx, y) for x, y in trunk]
    block("Funnel_" + nm, [(Z_01 - 0.02, tr), (13.4, tr)])
    cap = Part("Funnel_Cap_" + nm)
    lo = [(x + cx, y) for x, y in crect(-16.5, -9.5, 2.6, c=0.25)]
    hi = [(x + cx, y) for x, y in crect(-16.8, -9.2, 3.2, c=0.3)]
    hi_in = [(x + cx, y) for x, y in crect(-16.6, -9.4, 3.0, c=0.28)]
    tray = [(x + cx, y) for x, y in crect(-16.3, -9.7, 2.4, c=0.2)]
    cap.rings([ring(lo, 13.38), ring(hi, 15.6), ring(hi_in, 15.6), ring(tray, 14.2)], "M_FunnelBlack", cap0=True, cap1=True)
    for dx in (-0.7, 0.7):                                  # two uptakes side by side, mouths at 15.9
        cap.cyl((cx + dx, -13.4, 14.1), (cx + dx, -13.4, 15.9), 0.6, "M_Soot", seg=20)
        cap.cyl((cx + dx, -13.4, 15.84), (cx + dx, -13.4, 15.9), 0.62, "M_Black", seg=20, cap1=False)
        exhaust(nm + ("1" if dx < 0 else "2"), (cx + dx, -13.4, 15.95))
    cap.cyl((cx, -11.4, 14.1), (cx, -11.4, 15.2), 0.5, "M_FunnelBlack", seg=14)          # cowl vent, mouth turned aft
    cap.cyl((cx, -11.4, 15.2), (cx, -11.9, 15.7), 0.5, "M_FunnelBlack", seg=14)
    cap.build(parent=ROOT)
vents = Part("Vents")                                       # mushroom vent columns forward of the casings
for x, y, r, h in ((5.0, -8.0, 0.6, 4.2), (2.0, -7.5, 0.5, 2.6), (-4.5, -8.0, 0.5, 3.0)):
    vents.cyl((x, y, Z_01 - 0.02), (x, y, Z_01 + h), r, "M_Super", seg=16)
    vents.lathe([(r * 1.5, 0.0), (r * 1.55, 0.12), (r * 0.6, 0.45), (0.0, 0.5)], (x, y, Z_01 + h), "M_Super", seg=16)
vents.build(parent=ROOT)

# ------------------------------------------------------------------ H. service block, I. aft house, J. hangar
block("Service_Block", [(Z_01 - 0.02, [(-1.0, -21.0), (4.2, -21.0), (4.2, -16.5), (-1.0, -16.5)]), (10.6, [(-1.0, -21.0), (4.2, -21.0), (4.2, -16.5), (-1.0, -16.5)])])
I_PLAN = [(-5.0, -37.0), (5.0, -37.0), (5.0, -24.0), (3.0, -21.0), (-5.0, -21.0), (-5.0, -29.0)]
block("Aft_House", [(Z_01 - 0.02, I_PLAN), (11.8, I_PLAN)])
for s in (-1, 1):
    panes(glass, 4, (s * 5.0, -35.5), (s * 5.0, -25.0), 9.15, 10.05, out=(s, 0, 0))
J = crect(-47.0, -36.9, 5.6, c=0.2)
block("Hangar", [(Z_HELO - 0.02, J), (11.8, J)])
door = Part("Hangar_Door_Frame")
door.box((0, -47.15, 5.4 + 4.4 + 0.15), (5.6, 0.3, 0.3), "M_Super")
for s in (-1, 1):
    door.box((s * 2.65, -47.15, 5.4 + 2.2), (0.3, 0.3, 4.4), "M_Super")
door.build(parent=ROOT)
hd = Part("Hangar_Door")                                    # roller door face, closed (slats in its texture; spec 7: optional rig left out)
hd.box((0, -47.0, 5.4 + 2.2), (5.0, 0.12, 4.4), "M_Shutter")
hd.build(parent=ROOT)
dleaf, dframe = Part("Doors"), Part("Door_Frames")
for s_ in (-1, 1):
    for y in (11.8, 23.3):                                   # forward house sides, 01 deck (between window pairs)
        F.door(dleaf, dframe, (s_ * 6.0, y, Z_01 + 1.0), (s_, 0, 0))
    F.door(dleaf, dframe, (s_ * 5.0, -23.0, Z_01 + 1.0), (s_, 0, 0))     # aft house sides
    F.door(dleaf, dframe, (s_ * 5.6, -40.0, Z_HELO + 1.0), (s_, 0, 0))   # hangar walkway doors
    F.door(dleaf, dframe, (s_ * 3.2, 11.0, 13.0 + 1.0), (s_, 0, 0))      # mast house
F.door(dleaf, dframe, (-2.5, 6.0, Z_01 + 1.0), (0, -1, 0))                # forward house aft face
F.door(dleaf, dframe, (-2.0, -21.0, Z_01 + 1.0), (0, 1, 0))               # aft house front
dleaf.build(parent=ROOT); fine(dframe.build(parent=ROOT))
glass.build(parent=ROOT)
fine(frames.build(parent=ROOT))

# ------------------------------------------------------------------ radomes (spec 3.1)
r1 = Part("Radome_Mid")
R = 3.8; c1 = 14.0
prof = [(math.sqrt(max(0.0, R * R - (z - c1) ** 2)), z - c1) for z in list(np.linspace(c1 - 3.5, c1 + R, 30))]
prof[-1] = (0.0, R)
r1.lathe(prof, (0, -2.0, c1), "M_Radome", seg=48)
r1.build(parent=ROOT)
p1 = Part("Radome_Mid_Pedestal")
p1.cyl((0, -2.0, Z_01 - 0.02), (0, -2.0, 9.0), 1.5, "M_Super", seg=32)
p1.cyl((0, -2.0, 9.0), (0, -2.0, 10.2), 1.1, "M_Super", seg=32)
p1.cyl((0, -2.0, 10.2), (0, -2.0, 10.6), 1.6, "M_Fit", seg=32)
p1.build(parent=ROOT)

r2 = Part("Radome_Aft")
R = 3.2; c2 = 18.6
prof = [(math.sqrt(max(0.0, R * R - (z - c2) ** 2)), z - c2) for z in list(np.linspace(c2 - 3.0, c2 + R, 28))]
prof[-1] = (0.0, R)
r2.lathe(prof, (0, -25.0, c2), "M_Radome", seg=48)
r2.build(parent=ROOT)
p2 = Part("Radome_Aft_Pedestal")
p2.rings([ring(crect(-27.75, -22.25, 2.75, c=0.2), 11.78), ring(crect(-26.7, -23.3, 1.7, c=0.15), 15.0)], "M_Super")
p2.cyl((0, -25.0, 14.98), (0, -25.0, 15.75), 1.2, "M_Fit", seg=32)
p2.build(parent=ROOT)
ringp = Part("Radome_Aft_Ring")                              # octagonal service ring 8.4 across at Z 14.2 .. 15.0
oc = [(4.2 * math.cos(math.radians(22.5 + 45 * k)) / math.cos(math.radians(22.5)), -25.0 + 4.2 * math.sin(math.radians(22.5 + 45 * k)) / math.cos(math.radians(22.5))) for k in range(8)]
inn = [(x * 0.48, -25.0 + (y + 25.0) * 0.48) for x, y in oc]
for k in range(8):
    a, b = oc[k], oc[(k + 1) % 8]; ai, bi = inn[k], inn[(k + 1) % 8]
    ringp.face([(ai[0], ai[1], 14.9), (bi[0], bi[1], 14.9), (b[0], b[1], 14.9), (a[0], a[1], 14.9)], "M_Grating")
    ringp.face([(a[0], a[1], 14.75), (b[0], b[1], 14.75), (bi[0], bi[1], 14.75), (ai[0], ai[1], 14.75)], "M_Grating")
    ringp.face([(a[0], a[1], 14.75), (a[0], a[1], 14.9), (b[0], b[1], 14.9), (b[0], b[1], 14.75)], "M_Fit")
    mx, my = 0.5 * (a[0] + b[0]), 0.5 * (a[1] + b[1])
    ringp.cyl((mx * 0.97, -25.0 + (my + 25.0) * 0.97, 14.75), (mx * 0.42, -25.0 + (my + 25.0) * 0.42, 13.0), 0.07, "M_Fit", seg=6)
ringp.build(parent=ROOT, recalc=False)
rr = Part("Radome_Aft_Rails")
F.lifeline(rr, [(x, y, 14.9) for x, y in oc + [oc[0]]], h=1.0, spacing=1.6)
fine(rr.build(parent=ROOT, recalc=False))

r3 = Part("Radome_Bridge")                                   # drum: cylinder 3.3 + domed cap 2.3, dia 4.6
r3.dome((0, 26.5, 16.3 + 3.3), 2.3, 2.3, "M_Radome", seg=40, rings=10, skirt=3.3)
r3.build(parent=ROOT)
b3 = Part("Radome_Bridge_Base")
b3.cyl((0, 26.5, 15.98), (0, 26.5, 16.32), 2.45, "M_Fit", seg=40)
b3.build(parent=ROOT)

small = Part("Domes_Small")
for x, y, r, body, stem_r, stem_h in ((-3.6, -41.0, 1.5, 3.2, 0.45, 1.0), (3.2, -34.0, 1.3, 2.8, 0.4, 0.9)):
    small.cyl((x, y, 11.78), (x, y, 11.8 + stem_h), stem_r, "M_Fit", seg=16)
    small.cyl((x, y, 11.8 + stem_h), (x, y, 11.8 + stem_h + 0.15), r + 0.05, "M_Fit", seg=24)
    small.dome((x, y, 11.8 + stem_h + 0.15 + body - r), r, r, "M_Radome", seg=32, rings=8, skirt=body - r)
small.build(parent=ROOT)
fore = Part("Dome_Fore")
fore.rings([ring(crect(33.7, 35.3, 0.8), Z_01 - 0.02), ring(crect(34.05, 34.95, 0.45), Z_01 + 2.6)], "M_Super")
fore.lathe([(math.sqrt(max(0.0, 0.65 ** 2 - (z) ** 2)), z) for z in np.linspace(-0.55, 0.65, 14)], (0, 34.5, Z_01 + 2.6 + 0.55), "M_Radome", seg=28)
fore.build(parent=ROOT)
