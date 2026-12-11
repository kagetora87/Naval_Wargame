# Type 072-III superstructure (spec 2, 3): gun deck front, 02 house, wheelhouse with leaning window band and open wings,
# flying bridge with the white awning, mast house and plated tower mast (galleries, swept yard, top platform, topmast,
# radars), aft house with the helideck portal, funnel with black cap and uptakes, forecastle drum, foremast, satcom
# dome, whips. Panes are glass plates 12 mm off the walls with dark frame strips round them.
import math
from mathutils import Vector
from shipkit.geo import Part, root, fine, exhaust, empty, rail
from shipkit import fittings as F
from type072iiilib import deck_z, Z_01, Z_MAIN

ROOT = root()
Z02, Z03 = 10.6, 13.2


def crect(y0, y1, x, c=0.0, cf=None, ca=None):
    cf = c if cf is None else cf
    ca = c if ca is None else ca
    return [(-x + ca, y0), (x - ca, y0), (x, y0 + ca), (x, y1 - cf), (x - cf, y1), (-x + cf, y1), (-x, y1 - cf), (-x, y0 + ca)]


def ring(plan, z):
    return [(x, y, z) for x, y in plan]


def block(name, plans, m="M_Super"):
    p = Part(name)
    p.rings([ring(pl, z) for z, pl in plans], m)
    return p.build(parent=ROOT)


glass = Part("Glass")
frames = Part("Window_Frames")


def pane(c, t, nrm, w, z0, z1, lean=0.0):
    """One pane centred at plan point c on a wall with tangent t and outward normal nrm; top leans out by `lean` m."""
    c, t, nrm = Vector((c[0], c[1], 0)), Vector(t).normalized(), Vector(nrm).normalized()
    q = c + nrm * 0.012; hw = w / 2
    L = nrm * lean
    glass.face([q - t * hw + Vector((0, 0, z0)), q + t * hw + Vector((0, 0, z0)), q + t * hw + L + Vector((0, 0, z1)),
                q - t * hw + L + Vector((0, 0, z1))], "M_Glass")
    f = c + nrm * 0.006; b = 0.07
    for (u0, u1, v0, v1) in ((-hw - b, hw + b, z0 - b, z0), (-hw - b, hw + b, z1, z1 + b), (-hw - b, -hw, z0, z1), (hw, hw + b, z0, z1)):
        k0 = (v0 - z0) / max(0.01, z1 - z0); k1 = (v1 - z0) / max(0.01, z1 - z0)
        frames.face([f + t * u0 + L * k0 + Vector((0, 0, v0)), f + t * u1 + L * k0 + Vector((0, 0, v0)),
                     f + t * u1 + L * k1 + Vector((0, 0, v1)), f + t * u0 + L * k1 + Vector((0, 0, v1))], "M_FitDark")


def door(part, c, t, nrm, z0, w=0.8, h=1.9):
    """Weather door: dark recessed panel with a frame (normal-map detail is in the paint)."""
    c, t, nrm = Vector((c[0], c[1], z0)), Vector(t).normalized(), Vector(nrm).normalized()
    p = c + nrm * 0.03
    part.box(p + Vector((0, 0, h / 2)), (w, 0.05, h), "M_Door", yaw=math.degrees(math.atan2(-t.y, t.x)) if abs(t.x) < 0.5 else 0.0)


# ------------------------------------------------------------------ C. 02 house (Y -25 .. -9, hb 5.6, Z 8.0 .. 10.6)
C = crect(-25.0, -9.0, 5.6, cf=0.8, ca=0.3)
block("House_02", [(Z_01 - 0.02, C), (Z02, C)])
for x in (-3.6, -2.6, -0.5, 0.5, 2.6, 3.6):
    pane((x, -9.0), (1, 0, 0), (0, 1, 0), 0.6, 8.9, 9.6)
dr = Part("Doors")
for s in (-1, 1):
    for y in (-23.0, -20.5, -15.5, -13.0, -11.0):
        pane((s * 5.6, y), (0, 1, 0), (s, 0, 0), 0.6, 8.9, 9.6)
    for y in (-18.2, -10.0):
        door(dr, (s * 5.6, y), (0, 1, 0), (s, 0, 0), Z_01)

# ------------------------------------------------------------------ F. mast house (Y -22.5 .. -17, hb 2.6, Z 10.6 .. 13.2)
block("Mast_House", [(Z02 - 0.02, crect(-22.5, -16.4, 2.6, c=0.2)), (Z03, crect(-22.5, -16.4, 2.6, c=0.2))])

# ------------------------------------------------------------------ D. wheelhouse (Y -16.5 .. -10, hb 6.0, overhang 1.0 fwd)
D0 = crect(-16.5, -10.0, 5.4, cf=0.9, ca=0.2)
D1 = crect(-16.5, -9.0, 6.0, cf=1.2, ca=0.2)
block("Wheelhouse", [(Z02 - 0.02, D0), (11.3, D0), (11.55, D1), (12.75, D1), (Z03, D1)])
blk = Part("Wheelhouse_Band")                                   # dark recessed band behind the panes
for k in range(13):                                             # 13 front panes, leaning out 8 deg
    x = -3.9 + k * 0.65
    pane((x, -9.0), (1, 0, 0), (0, 1, 0), 0.56, 11.65, 12.55, lean=0.12)
for s in (-1, 1):
    for k in range(4):
        pane((s * 6.0, -15.6 + k * 1.3), (0, 1, 0), (s, 0, 0), 1.1, 11.65, 12.55, lean=0.12)
    c = Vector((s * 5.4, -9.6, 0)); t = Vector((s * -1, 1, 0)).normalized()
    pane((s * 5.4, -9.6), (-0.7071 * s, 0.7071, 0), (s * 0.7071, 0.7071, 0), 1.2, 11.65, 12.55, lean=0.12)
# open wings to 7.4 with solid dodgers (spec 2D)
wg = Part("Bridge_Wings")
for s in (-1, 1):
    wg.box((s * 6.7, -11.8, Z02 + 0.95), (1.4, 3.2, 0.18), "M_Deck")
    wg.box((s * 7.38, -11.8, Z02 + 1.6), (0.08, 3.2, 1.1), "M_Super")
    wg.box((s * 6.7, -10.24, Z02 + 1.6), (1.4, 0.08, 1.1), "M_Super")
    for y in (-13.0, -10.6):
        wg.cyl((s * 5.95, y, Z02 + 0.1), (s * 7.2, y, Z02 + 0.88), 0.08, "M_Super", seg=6)
wg.build(parent=ROOT)

# ------------------------------------------------------------------ E. flying bridge + white awning (Z 13.2 deck, 15.0 awning)
aw = Part("Awning")
AX0, AX1, AY0, AY1 = -5.6, 5.6, -16.4, -9.6
aw.box((0, (AY0 + AY1) / 2, 15.0), (AX1 - AX0, AY1 - AY0, 0.08), "M_Awning")
for s in (-1, 1):                                               # valance
    aw.box((s * 5.6, (AY0 + AY1) / 2, 14.86), (0.03, AY1 - AY0, 0.22), "M_Awning")
aw.box((0, AY1, 14.86), (11.2, 0.03, 0.22), "M_Awning")
aw.box((0, AY0, 14.86), (11.2, 0.03, 0.22), "M_Awning")
aw.build(parent=ROOT)
fb = Part("Flying_Bridge")
for x in (-5.4, 0.0, 5.4):                                      # 6 awning posts
    for y in (-16.2, -9.8):
        fb.cyl((x, y, Z03), (x, y, 14.94), 0.05, "M_Fit", seg=6)
fb.cyl((0, -10.8, Z03), (0, -10.8, Z03 + 1.2), 0.18, "M_Fit", seg=10)          # binnacle
fb.dome((0, -10.8, Z03 + 1.2), 0.25, 0.2, "M_Glass", seg=10, rings=3)
for s in (-1, 1):                                               # signal lamps
    fb.cyl((s * 4.6, -9.8, Z03), (s * 4.6, -9.8, Z03 + 1.0), 0.05, "M_Fit", seg=6)
    fb.lathe([(0.05, 0.0), (0.2, 0.06), (0.2, 0.1), (0.0, 0.11)], (s * 4.6, -9.8, Z03 + 0.92), "M_Fit", seg=10)   # lamp base flange (premerge gap)
    fb.cyl((s * 4.6, -9.8, Z03 + 1.0), (s * 4.6, -9.8, Z03 + 1.45), 0.18, "M_Black", seg=10)
fine(fb.build(parent=ROOT))
rails = Part("Super_Rails")
rail(rails, [(-5.5, -9.4, Z03), (5.5, -9.4, Z03)], h=1.0)
for s in (-1, 1):
    rail(rails, [(s * 5.9, -9.6, Z03), (s * 5.9, -16.3, Z03)], h=1.0)
    rail(rails, [(s * 5.45, -9.05, Z02), (s * 5.45, -24.6, Z02)], h=1.0)              # 02 deck walkway rails
    rail(rails, [(s * 3.3, -36.7, Z02), (s * 3.3, -24.6, Z02)], h=1.0)               # aft house roof

# ------------------------------------------------------------------ G. aft house (Y -37 .. -24, hb 3.4, Z 8.0 .. 10.6) with portal
G = crect(-36.98, -24.0, 3.4, c=0.2)
gh = Part("Aft_House")
gh.rings([ring(G, Z_01 - 0.04), ring(G, Z02 - 0.02)], "M_Super")       # premerge: roof/end 2 cm off House_02 and Deck01
gh.build(parent=ROOT)
po = Part("Aft_Portal")                                         # dark recess 3.6 x 2.9, 3 m deep (spec 2G)
po.box((0, -37.0 + 1.5 - 0.02, Z_01 + 1.45), (3.6, 3.0, 2.9), "M_GalleryWall")
po.build(parent=ROOT)
for s in (-1, 1):
    door(dr, (s * 2.6, -37.0), (1, 0, 0), (0, -1, 0), Z_01, w=0.7)
dr.build(parent=ROOT)

# ------------------------------------------------------------------ H. funnel (Y -32 .. -26.5, 5.5 x 4.4 -> 4.6 x 3.4 at 14.5)
fu = Part("Funnel")
def frr(y0, y1, hx, r=0.5, k=3):
    pts = []
    cs = [(hx - r, y1 - r, 0), (-hx + r, y1 - r, 90), (-hx + r, y0 + r, 180), (hx - r, y0 + r, 270)]
    for cx, cy, a0 in cs:
        for i in range(k + 1):
            a = math.radians(a0 + 90 * i / k)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts
F0 = frr(-32.0, -26.5, 2.2); F1 = frr(-31.6, -27.0, 1.7)
fu.rings([ring(F0, Z02 - 0.02), ring(F1, 14.5)], "M_Super", cap0=False, cap1=False)
fu.rings([ring(F1, 14.5), ring(F1, 15.5)], "M_FunnelBlack", cap0=False)
fu.build(parent=ROOT)
cap = Part("Funnel_Cap")                                        # raked exhaust deflector plate, uptakes under it
cap.rings([[(-1.8, -26.8, 15.6), (1.8, -26.8, 15.6), (1.8, -32.4, 16.3), (-1.8, -32.4, 16.3)],
           [(-1.8, -26.8, 15.72), (1.8, -26.8, 15.72), (1.8, -32.4, 16.42), (-1.8, -32.4, 16.42)]], "M_FunnelBlack")
for ei, (x, y) in enumerate([(x, y) for x in (-0.6, 0.6) for y in (-28.6, -29.8)]):
    if True:
        cap.cyl((x, y, 15.3), (x, y, 15.62 + (-26.8 - y) * 0.125 - 0.05), 0.35, "M_Soot", seg=12, cap1=False)
        exhaust(str(ei + 1), (x, y, 15.6))
for k in range(4):                                              # cap struts
    x = -1.6 if k % 2 == 0 else 1.6; y = -27.2 if k < 2 else -31.8
    cap.cyl((x, y, 15.45), (x, y, 15.6 + (-26.8 - y) * 0.125), 0.06, "M_FunnelBlack", seg=6)
cap.build(parent=ROOT)
lv = Part("Funnel_Louvres")
for s in (-1, 1):
    lv.box((s * 2.02, -29.25, 12.0), (0.06, 2.6, 1.0), "M_Louvre", roll=s * 6)
lv.build(parent=ROOT)

# ------------------------------------------------------------------ 3.2 main mast: plated tower on the mast house (X 0, Y -20)
mt = Part("Mainmast")
MY = -19.6
mt.rings([ring([(-1.2, MY - 1.5), (1.2, MY - 1.5), (1.2, MY + 1.5), (-1.2, MY + 1.5)], Z03 - 0.02),
          ring([(-0.5, MY - 1.5), (0.5, MY - 1.5), (0.5, MY - 0.3), (-0.5, MY - 0.3)], 22.5)], "M_Super")
mt.box((0, MY - 1.0, 17.0), (2.6, 2.6, 0.18), "M_Deck")                      # lower gallery, round front
mt.cyl((0, MY + 0.3, 16.92), (0, MY + 0.3, 17.08), 1.3, "M_Deck", seg=16)
mt.box((0, MY - 0.9, 22.5), (2.4, 2.4, 0.18), "M_Deck")                      # top platform
for s in (-1, 1):                                               # plated yard swept aft 10 deg (r1 critic: wider, ref 003)
    L = 5.6
    mt.rings([[(s * 0.45, MY - 0.4, 19.3), (s * 0.45, MY - 1.0, 19.3), (s * 0.45, MY - 1.0, 19.7), (s * 0.45, MY - 0.4, 19.7)],
              [(s * (0.45 + L), MY - 0.4 - L * 0.176, 19.42), (s * (0.45 + L), MY - 0.7 - L * 0.176, 19.42),
               (s * (0.45 + L), MY - 0.7 - L * 0.176, 19.6), (s * (0.45 + L), MY - 0.4 - L * 0.176, 19.6)]], "M_Super")
    mt.cyl((s * 1.8, MY + 0.2, 17.1), (s * 1.8, MY + 0.2, 17.5), 0.12, "M_Fit", seg=8)               # searchlights
    mt.cyl((s * 1.8, MY + 0.0, 17.75), (s * 1.8, MY + 0.55, 17.75), 0.3, "M_Black", seg=12)
    for f in (0.35, 0.75):                                      # yard braces down to the tower
        p = Vector((s * (0.45 + L * f), MY - 0.7 - L * f * 0.176, 19.4))
        mt.cyl(p, (s * 0.5, MY - 0.7, 18.3), 0.05, "M_Fit", seg=6)
    for k in range(3):                                          # wire-antenna insulator posts under the yard
        x = s * (2.0 + k * 1.6)
        mt.cyl((x, MY - 0.55 - (abs(x) - 0.45) * 0.176, 19.38), (x, MY - 0.55 - (abs(x) - 0.45) * 0.176, 19.1), 0.06, "M_White", seg=8)
    mt.box((s * 0.95, MY - 1.0, 20.6), (0.9, 1.2, 0.12), "M_Deck")                      # side platforms (lamps, ESM)
    mt.cyl((s * 1.15, MY - 1.0, 20.66), (s * 1.15, MY - 1.0, 21.2), 0.18, "M_Fit", seg=10)
    mt.dome((s * 1.15, MY - 1.0, 21.2), 0.24, 0.22, "M_White", seg=12, rings=4)
mt.cyl((0, MY - 1.3, 22.6), (0, MY - 1.3, 26.5), 0.125, "M_Fit", r1=0.08, seg=10)   # topmast
mt.cyl((0, MY - 1.3, 24.5), (0, MY - 3.0, 24.2), 0.05, "M_Fit", seg=6)              # ensign gaff
mt.build(parent=ROOT)
mr = Part("Mast_Rails")
rail(mr, [(-1.2, MY - 2.1, 22.6), (1.2, MY - 2.1, 22.6), (1.2, MY + 0.3, 22.6), (-1.2, MY + 0.3, 22.6), (-1.2, MY - 2.1, 22.6)], h=0.9, spacing=1.2)
rail(mr, [(-1.3, MY + 0.3, 17.09), (-1.3, MY + 1.0, 17.09), (0, MY + 1.6, 17.09), (1.3, MY + 1.0, 17.09), (1.3, MY + 0.3, 17.09)], h=0.9, spacing=1.0)
for z in [17.3 + 0.35 * k for k in range(15)]:                  # ladder rungs on the aft face
    mr.box((0, MY - 1.62, z), (0.45, 0.03, 0.03), "M_Black")
for x in (-0.24, 0.24):                                         # ladder stiles with stand-offs to the mast
    mr.box((x, MY - 1.62, 19.75), (0.05, 0.05, 5.2), "M_Black")
    for z in (17.4, 22.1):
        mr.box((x, MY - 1.56, z), (0.04, 0.14, 0.04), "M_Black")
fine(mr.build(parent=ROOT))
F.navradar("NavRadar", (0, MY + 0.0, 23.2), bar_len=2.4)
sr = Part("Mast_Radar2")                                        # second small bar radar (spec 3.2)
sr.box((0, MY + 0.6, 18.2), (0.3, 0.6, 0.3), "M_Fit")
sr.box((0, MY + 0.85, 18.42), (1.4, 0.18, 0.2), "M_Fit")
sr.build(parent=ROOT)
empty("Flag", (0, MY - 3.0, 24.2), ROOT)
hal = Part("Halyards")                                          # signal halyards from the yard to the 02 deck rail
for s in (-1, 1):
    for k in range(4):
        x = s * (1.4 + k * 0.9)
        hal.cyl((x, MY - 0.6 - (abs(x) - 0.45) * 0.176, 19.4), (s * 5.4, -24.0 + k * 0.4, Z02 + 1.0), 0.012, "M_Wire", seg=4)
    for k in range(3):                                          # wire antennas: yard insulators down to the house roof
        x = s * (2.0 + k * 1.6)
        hal.cyl((x, MY - 0.55 - (abs(x) - 0.45) * 0.176, 19.1), (s * (3.2 + k * 1.0), -26.5 - k * 0.6, Z02 + 0.05), 0.01, "M_Wire", seg=4)
fine(hal.build(parent=ROOT, recalc=False))

# ------------------------------------------------------------------ 3.3 foremast, forecastle drum, satcom dome, whips
fm = Part("Foremast")
fz = deck_z(41.0)
fm.cyl((0, 41.0, fz - 0.05), (0, 41.0, 15.5), 0.28, "M_Fit", r1=0.15, seg=12)
fm.cyl((0, 41.0, 14.9), (0, 41.0, 15.5), 0.17, "M_Red", seg=12)
fm.box((0, 41.25, 13.0), (0.4, 0.3, 0.3), "M_Fit")
# r1 critic K5 (plain pole): tabernacle at the foot, lamp platform with a rail, short yard with lamps, rungs
fm.box((0, 41.0, fz + 0.6), (0.75, 0.75, 1.2), "M_Fit", bevel=0.12)
fm.lathe([(0.55, 0.0), (0.55, 0.08), (0.3, 0.12), (0.0, 0.14)], (0, 41.0, fz + 1.2), "M_Fit", seg=14)
fm.cyl((0, 41.0, 10.95), (0, 41.0, 11.05), 0.75, "M_Deck", seg=18)
for k in range(10):
    a = 2 * math.pi * k / 10
    fm.cyl((0.72 * math.cos(a), 41.0 + 0.72 * math.sin(a), 11.05), (0.72 * math.cos(a), 41.0 + 0.72 * math.sin(a), 11.85), 0.025, "M_Fit", seg=4)
fm.lathe([(0.74, -0.025), (0.74, 0.025)], (0, 41.0, 11.85), "M_Fit", seg=20, caps=False)
fm.lathe([(0.7, -0.025), (0.7, 0.025)], (0, 41.0, 11.85), "M_Fit", seg=20, caps=False)
fm.cyl((-1.3, 41.05, 13.6), (1.3, 41.05, 13.6), 0.06, "M_Fit", seg=8)
for sx in (-1.2, 1.2):
    fm.cyl((sx, 41.05, 13.66), (sx, 41.05, 13.9), 0.08, "M_Fit", seg=8)
    fm.cyl((sx, 41.05, 13.9), (sx, 41.05, 14.1), 0.1, "M_Light", seg=10)
for k in range(24):
    z = fz + 1.6 + k * 0.38
    if abs(z - 11.0) > 0.25 and z < 14.5:
        rz = 0.28 + (0.15 - 0.28) * (z - (fz - 0.05)) / (15.5 - (fz - 0.05))      # pole radius here: rung on the surface
        fm.box((0, 41.0 - rz - 0.01, z), (0.32, 0.04, 0.03), "M_Black")
fm.build(parent=ROOT)
sh = Part("Foremast_Shrouds")
for s in (-1, 1):
    sh.cyl((0, 41.0, 13.8), (s * 3.4, 39.8, deck_z(39.8) + 0.4), 0.015, "M_Wire", seg=4)
fine(sh.build(parent=ROOT, recalc=False))
dm = Part("Fcsl_Drum")
dz = deck_z(38.5)
# r1 critic K5: the white drum read as a plain cylinder -> radome (ref 003): flanged pedestal, base ring, dome
dm.lathe([(0.75, 0.0), (0.75, 0.1), (0.42, 0.16), (0.38, 0.9), (0.62, 1.0), (0.62, 1.1)], (0, 38.5, dz - 0.02), "M_Fit", seg=20)
dm.dome((0, 38.5, dz + 1.25), 0.98, 1.15, "M_White", seg=28, rings=8, skirt=0.17)
for k in range(6):
    a = 2 * math.pi * k / 6
    dm.box((0.5 * math.cos(a), 38.5 + 0.5 * math.sin(a), dz + 0.55), (0.06, 0.4, 0.75), "M_Fit", yaw=90 - math.degrees(a), pitch=0)
dm.build(parent=ROOT)
sd = Part("Satcom")
sd.cyl((1.6, -23.5, Z02), (1.6, -23.5, Z02 + 1.6), 0.15, "M_Fit", seg=8)
sd.lathe([(0.15, 0.0), (0.62, 0.04), (0.62, 0.1), (0.0, 0.12)], (1.6, -23.5, Z02 + 1.1), "M_Fit", seg=16)   # dome base ring on the post (premerge gap)
sd.dome((1.6, -23.5, Z02 + 1.55), 0.55, 0.9, "M_White", seg=20, rings=6, skirt=0.35)
sd.build(parent=ROOT)
wh = Part("Whips")
for x, y, z, L in [(-3.5, 43.5, deck_z(43.5), 8.0), (3.5, 43.5, deck_z(43.5), 8.0)] + \
                  [(s * 5.4, y, Z03, 7.0) for s in (-1, 1) for y in (-11.0, -16.0)] + [(s * 7.3, -57.0, Z_01, 3.0) for s in (-1, 1)]:
    wh.cyl((x, y, z), (x, y, z + 0.4), 0.08, "M_Fit", seg=6)
    wh.cyl((x, y, z + 0.4), (x, y, z + L), 0.035, "M_Fit", r1=0.015, seg=5)
fine(wh.build(parent=ROOT))
glass.build(parent=ROOT, recalc=False)
fine(frames.build(parent=ROOT, recalc=False))
rails_ob = rails.build(parent=ROOT, recalc=False)
fine(rails_ob)
