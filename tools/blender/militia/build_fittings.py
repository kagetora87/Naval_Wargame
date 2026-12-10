# Militia vessel fittings (spec 2-3, 5-6): rails, foremast with gallows and rigged searchlight, windlass, bitts, hull belting
# and fender frames, hawse pockets and anchors, tyre fenders, well-deck hatches (rigged covers), rigged deck crane, lattice
# main mast with platforms, rigged nav radar, funnel exhausts, boats/rafts, windows, doors, portholes, pipes, aerials, flag,
# mooring deck gear and the empty mount sockets for the separately generated water cannons, searchlight and workboat.
# ref1 shows the PORT side: SEEN = -1 puts the side-specific items the photo shows on port.
import math, sys, os
import numpy as np
import bpy
from mathutils import Vector
from mmlib import (Part, empty, ROOTNAME, hb_de, hull_hb, side_x, shell_z, deck_z, fcsle_z, keel_z, rail, fine, plate, sq,
                   round_rect, rotm, cover, under, BLUE_TOP, WELL, BREAK_Y, Y_BOW, Y_STERN, transom_y, BW)
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "mounts"))
from mountlib import socket

ROOT = bpy.data.objects[ROOTNAME]
SEEN = -1
BOAT, COMPASS, FUNNEL_DK = 4.3, 8.2, 7.45
CW = 3.6
FX, FY = 2.45, -16.4
T8 = math.tan(math.radians(8))
CF = -3.4            # wheelhouse front (spec -2.0; ref1 via the fitted camera)
V = Vector


def wall_n(y, z, s):
    """Outward normal of the hull / flush house side at (y, z) on side s (+1 starboard)."""
    dy = 0.2
    dx = hull_hb(y + dy, z) - hull_hb(y - dy, z) if z <= shell_z(y) else hb_de(y + dy) - hb_de(y - dy)
    return V((s, -s * s * dx / (2 * dy) * 1.0, 0)).normalized() if s > 0 else V((s, dx / (2 * dy), 0)).normalized()


def side_at(y, z):
    return hull_hb(y, z) if z <= shell_z(y) + 1e-3 else hb_de(y)


# ================================================================== rails (white, 1.0 m, three bars)
R = Part("Rails")
for s in (-1, 1):
    # forecastle edge: break to the stem head
    pts = [(s * (hb_de(y) - 0.06), y, fcsle_z(y) + 0.05) for y in np.linspace(15.0, 28.0, 10)]
    rail(R, pts, h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
    # boat deck outboard edge (house sides) and the veranda sides
    pts = [(s * (hb_de(y) - 0.04), y, BOAT) for y in (-25.4, -21.0, -16.0, -11.0, -5.1)] + [(s * 3.55, -5.1, BOAT), (s * 3.55, 1.25, BOAT)]
    rail(R, pts, h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
    # compass deck sides and funnel deck sides
    rail(R, [(s * (CW + 0.08), CF + 0.45, COMPASS), (s * (CW + 0.08), -12.8, COMPASS)], h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
    rail(R, [(s * (CW + 0.03), -12.9, FUNNEL_DK), (s * (CW + 0.03), -24.5, FUNNEL_DK)], h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
# veranda front (gap for the ladder head on the seen side), boat deck stern end, compass deck front, funnel deck aft end
rail(R, [(SEEN * 2.4, 1.25, BOAT), (-SEEN * 3.55, 1.25, BOAT)], h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
rail(R, [(-hb_de(-25.45) + 0.05, -25.45, BOAT), (hb_de(-25.45) - 0.05, -25.45, BOAT)], h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
rail(R, [(-(CW + 0.08), CF + 0.55, COMPASS), (CW + 0.08, CF + 0.55, COMPASS)], h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
rail(R, [(-(CW + 0.03), -24.55, FUNNEL_DK), (CW + 0.03, -24.55, FUNNEL_DK)], h=1.0, spacing=1.5, m="M_Fit", wires=(0.33, 0.66))
fine(R.build(parent=ROOT))

# dodger plates: lower half of the veranda front and the compass deck front closed in
DG = Part("Dodgers")
for (x0, x1, y, z) in ((-SEEN * 3.5, SEEN * 2.45, 1.27, BOAT), (-(CW + 0.05), CW + 0.05, CF + 0.58, COMPASS)):
    DG.box(((x0 + x1) / 2, y, z + 0.3), (abs(x1 - x0), 0.03, 0.55), "M_Fit")
DG.build(parent=ROOT)

# bulwark capping rail (flat bar on the well-deck bulwark top) and mooring-deck bulwark cap
CAP = Part("Bulwark_Cap")
for s in (-1, 1):
    for ya, yb in ((-5.0, 14.05), (-28.3, -25.3)):
        rings = []
        for y in np.linspace(ya, yb, 12):
            x = hb_de(y); z = shell_z(y)
            prof = [(0.03, -0.035), (0.04, 0.0), (0.03, 0.03), (0.0, 0.045), (-0.1, 0.045), (-0.14, 0.03), (-0.155, 0.0), (-0.145, -0.035)]
            rings.append([(s * (x + dx), y, z + dz) for dx, dz in prof])                       # rounded capping rail (critic 3)
        CAP.rings(rings if s > 0 else [r[::-1] for r in rings], "M_HullFit")
CAP.build(parent=ROOT)

# ================================================================== hull belting: knuckle moulding, fender frames, rubbing strake
BT = Part("Hull_Belting")


def strake(s, ys, zfun, r, m="M_HullFit", proud=0.0):
    pts = []
    for y in ys:
        z = zfun(y)
        pts.append(V((s * (side_at(y, z) + proud), y, z)))
    for a, b in zip(pts[:-1], pts[1:]):
        BT.cyl(a, b, r, m, seg=6, cap0=False, cap1=False)


def box_bar(s, pts, w=0.15, proud=0.15):
    """Box-section bar along (y, z) points on the shell of side s: square section, inner face on the plating."""
    rings = []
    P = [V((s * side_at(y, z), y, z)) for y, z in pts]
    for i, p in enumerate(P):
        t = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
        n = wall_n(p.y, p.z, s)
        n = (n - t * n.dot(t)).normalized()
        b = t.cross(n).normalized()
        q = p - n * 0.02
        rings.append([q + b * w / 2, q - b * w / 2, q - b * w / 2 + n * (proud + 0.02), q + b * w / 2 + n * (proud + 0.02)])
    BT.rings(rings, "M_HullFit")


for s in (-1, 1):
    strake(s, np.linspace(15.2, 27.9, 14), lambda y: fcsle_z(y) - 0.55, 0.07)                 # knuckle moulding
    strake(s, np.linspace(-27.0, 8.2, 14), lambda y: 1.2, 0.09)                                # rubbing strake
    # forward fender frame Y 15.7..20.6 (bars Z 2.2 and 0.5, four verticals); after one Y 8.2..15.1 (Z 1.2 and 0.2):
    # welded box sections 0.15 proud, lofted along the curved shell so they sit flush
    for (y0, y1, zt, zb, nv) in ((15.7, 20.6, 2.2, 0.5, 4), (8.2, 15.1, 1.2, 0.2, 3)):
        for z in (zt, zb):
            box_bar(s, [(y, z) for y in np.linspace(y0 - 0.075, y1 + 0.075, 9)])
        for y in np.linspace(y0, y1, nv):
            box_bar(s, [(y, z) for z in np.linspace(zb + 0.075, zt - 0.075, 5)])
BT.build(parent=ROOT)

# ================================================================== hawse pockets and stockless anchors
HW = Part("Hawse")
AN = Part("Anchors")
for s in (-1, 1):
    y, z = 22.7, 2.2
    n = wall_n(y, z, s)
    c = V((s * side_at(y, z), y, z))
    ring_o = [c + V((0, 0.62 * math.cos(a), 0.45 * math.sin(a))) + n * 0.02 for a in np.linspace(0, 2 * math.pi, 17)[:-1]]
    ring_i = [c + V((0, 0.5 * math.cos(a), 0.36 * math.sin(a))) - n * 0.25 for a in np.linspace(0, 2 * math.pi, 17)[:-1]]
    rr = [ring_o, ring_i] if s > 0 else [ring_i, ring_o]
    HW.rings(rr, "M_Black", cap0=s < 0, cap1=s > 0)
    # stockless (Hall) anchor housed in the pocket: shank up the pipe, crown at the bottom, two broad flukes pointing up
    t = V((0, 1, 0)); t = (t - n * n.dot(t)).normalized()
    up = V((0, 0, 1))
    base = c + n * 0.18 - up * 0.42
    AN.cyl(base + up * 0.1, base + up * 0.75 - n * 0.12, 0.075, "M_Black", seg=8)                 # shank
    AN.cyl(base - t * 0.45, base + t * 0.45, 0.11, "M_Black", seg=10)                           # crown / tripping palms
    for k in (-1, 1):
        f0 = base + t * k * 0.3
        tipp = base + t * k * 0.42 + up * 0.55
        w_ = 0.18
        AN.rings([[f0 - n * 0.06 - t * k * 0.0, f0 + n * 0.06, f0 + n * 0.06 + t * k * w_, f0 - n * 0.06 + t * k * w_],
                  [tipp - n * 0.03, tipp + n * 0.03, tipp + n * 0.03 + t * k * 0.04, tipp - n * 0.03 + t * k * 0.04]], "M_Black")
HW.build(parent=ROOT)
AN.build(parent=ROOT)

# ================================================================== tyre fenders on rope legs from the bulwark cap
TY = Part("Tyres")
RP = Part("Tyre_Ropes")
PROF = [(0.32, -0.13), (0.45, -0.17), (0.55, -0.15), (0.6, -0.07), (0.6, 0.07), (0.55, 0.15), (0.45, 0.17), (0.32, 0.13), (0.3, 0.0)]
for (y, z) in ((15.0, 0.9), (7.5, 0.9), (-4.6, 0.6), (-12.4, 0.7), (-19.8, 1.1)):   # Y from ref1 through the fitted camera (spec +3 m off)
    for s in (-1, 1):
        n = wall_n(y, z, s)
        c = V((s * side_at(y, z), y, z)) + n * 0.19
        rings = []
        for r, h in PROF + PROF[:1]:
            ring = []
            for i in range(20):   # 20 around: 12 read faceted in close-ups (mm1)
                t = 2 * math.pi * i / 20
                ring.append(c + n * h + V((0, r * math.cos(t), r * math.sin(t))))
            rings.append(ring)
        TY.rings(rings, "M_Tyre", cap0=False, cap1=False, smooth=True)
        top = shell_z(y)
        for dy in (-0.3, 0.3):
            a = c + V((0, dy, 0.5))
            b = V((s * (hb_de(y + dy) - 0.05), y + dy, top + 0.02))
            RP.cyl(a, b, 0.025, "M_Rope", seg=4, cap0=False, cap1=False)
TY.build(parent=ROOT)
fine(RP.build(parent=ROOT))

# ================================================================== forecastle: windlass, covered bitts, jackstaff, fairlead, bow mat
WL = Part("Windlass")
wy, wz = 20.5, fcsle_z(20.5)
WL.box((0, wy, wz + 0.12), (3.0, 1.6, 0.24), "M_BlueFit", bevel=0.04)                          # bed plate
WL.box((0, wy - 0.2, wz + 0.6), (0.9, 1.0, 0.8), "M_BlueFit", bevel=0.12)                      # gearbox
WL.cyl((-1.7, wy + 0.1, wz + 0.75), (1.7, wy + 0.1, wz + 0.75), 0.09, "M_Metal", seg=10)      # shaft
for k in (-1, 1):
    WL.lathe([(0.0, -0.12), (0.42, -0.12), (0.42, -0.06), (0.32, -0.04), (0.32, 0.04), (0.42, 0.06), (0.42, 0.12), (0.0, 0.12)],
             (k * 0.72, wy + 0.1, wz + 0.75), "M_BlueFit", seg=18, axis='Y', yaw=90)            # gypsies
    WL.lathe([(0.0, -0.2), (0.38, -0.2), (0.38, -0.16), (0.24, -0.14), (0.24, 0.14), (0.38, 0.16), (0.38, 0.2), (0.0, 0.2)],
             (k * 1.4, wy + 0.1, wz + 0.75), "M_BlueFit", seg=18, axis='Y', yaw=90)             # warping drums
    WL.box((k * 1.05, wy + 0.1, wz + 0.45), (0.12, 0.9, 0.62), "M_BlueFit")                    # bearing standards
    WL.cyl((k * 0.72, wy + 0.8, wz), (k * 0.72, wy + 1.0, wz + 0.35), 0.15, "M_BlueFit", r1=0.13, seg=10)   # spurling pipes
WL.build(parent=ROOT)
CH = Part("Chain")
for k in (-1, 1):
    a = V((k * 0.72, wy + 0.95, wz + 0.25)); b = V((k * 1.6, 22.45, fcsle_z(22.45) + 0.03))
    for t in np.linspace(0, 1, 9)[:-1]:
        p = a.lerp(b, t); CH.box(p, (0.07, 0.16, 0.05), "M_Chain", yaw=-math.degrees(math.atan2(b.x - a.x, b.y - a.y)), roll=45 if int(t * 8) % 2 else 0)
    CH.cyl(b + V((0, 0, 0.05)), b - V((0, 0, 0.04)), 0.2, "M_BlueFit", seg=12)                 # deck pipe
fine(CH.build(parent=ROOT))
BI = Part("Bitts")
for s_ in (-1, 1):
    for y in (23.4, 26.6):
        x = s_ * (hb_de(y) - 0.5); z = fcsle_z(y)
        BI.box((x, y, z + 0.03), (0.42, 1.0, 0.06), "M_Black", bevel=0.02)                     # base plate
        for d in (-0.28, 0.28):
            BI.lathe([(0.0, 0.0), (0.15, 0.0), (0.14, 0.05), (0.13, 0.45), (0.15, 0.5), (0.19, 0.53), (0.19, 0.58), (0.15, 0.6),
                      (0.0, 0.61)], (x, y + d, z + 0.05), "M_Black", seg=12)                      # bollard with a flared cap
BI.build(parent=ROOT)
JS = Part("Jackstaff")
JS.cyl((0, 28.25, fcsle_z(28.25)), (0, 28.25, fcsle_z(28.25) + 2.0), 0.04, "M_Fit", r1=0.025, seg=6)
JS.lathe([(0.0, 0.0), (0.35, 0.0), (0.35, 0.2), (0.2, 0.3), (0.0, 0.3)], (0, 27.4, fcsle_z(27.4)), "M_Black", seg=10)  # Panama fairlead
fine(JS.build(parent=ROOT))
MAT = Part("Bow_Mat")
for k in range(4):
    z = 4.0 + k * 0.2
    y = 28.4 - (4.8 - z) * 0.1
    MAT.lathe([(0.0, -0.09), (0.32, -0.09), (0.32, 0.09), (0.0, 0.09)], (0, y + 0.08, z), "M_Tyre", seg=10, axis='Y', yaw=0)
MAT.build(parent=ROOT)

# forecastle break bulkhead (aft face): door and two portholes
BRK = Part("Break_Fittings")
plate(BRK, (0, 14.55, WELL + 1.0), (0, -1, 0), sq(0.7, 1.8), 0.05, "M_Door")
for x in (-2.0, 2.0):
    BRK.lathe([(0.0, 0.0), (0.2, 0.0), (0.2, 0.04), (0.0, 0.04)], (x, 14.56, 2.9), "M_Glass", seg=12, axis='Y', yaw=180)
BRK.build(parent=ROOT)

# ================================================================== foremast: post, gallows, platform, rigged searchlight
FM = Part("Foremast")
my = 18.6
mz0 = fcsle_z(my)
FM.cyl((0, my, mz0), (0, my, 10.62), 0.21, "M_Fit", r1=0.15, seg=18)                        # tapered tubular post
FM.cyl((0, my, mz0), (0, my, mz0 + 0.08), 0.32, "M_Fit", seg=18)                               # deck flange
FM.box((0, my - 0.1, 10.72), (1.3, 1.3, 0.08), "M_Fit")
FM.cyl((0.2, my - 0.4, 10.76), (0.2, my - 0.4, 12.1), 0.05, "M_Fit", seg=6)                   # pole with the masthead light
FM.lathe([(0.0, 0.0), (0.09, 0.0), (0.09, 0.18), (0.0, 0.2)], (0.2, my - 0.4, 12.1), "M_Light", seg=8)
# gallows: arm from the post sloping down forward, bend, leg to the deck; brace from the arm up to the post
arm = [V((0, my + 0.15, 8.9))]
for k in range(1, 6):
    t = k / 5
    arm.append(V((0, my + 0.15 + 3.4 * t, 8.9 - 1.9 * t)))
c0 = arm[-1]
for k in range(1, 5):                                     # 0.5 radius bend down
    a = math.radians(30 + 60 * k / 4)
    arm.append(c0 + V((0, 0.5 * (math.sin(a) - math.sin(math.radians(30))), -0.5 * (math.cos(math.radians(30)) - math.cos(a)))))
foot = V((0, arm[-1].y, fcsle_z(arm[-1].y)))
arm.append(foot)
FM.tube(arm, 0.1, "M_Fit", seg=10)
FM.cyl(arm[2], V((0, my + 0.15, 10.2)), 0.07, "M_Fit", seg=8)
for p in (arm[3], arm[4]):                                # hanging blocks
    FM.box(p - V((0, 0, 0.3)), (0.12, 0.18, 0.3), "M_Metal", bevel=0.03)
FM.build(parent=ROOT)
FMR = Part("Foremast_Fine")
rail(FMR, [(-0.65, my - 0.75, 10.76), (0.65, my - 0.75, 10.76), (0.65, my + 0.55, 10.76), (-0.65, my + 0.55, 10.76), (-0.65, my - 0.75, 10.76)],
     h=0.9, spacing=0.65, m="M_Fit", wires=(0.5,))
for k in range(int((10.6 - mz0) / 0.3)):                  # ladder rungs on the after face
    z = mz0 + 0.3 + k * 0.3
    FMR.cyl((-0.2, my - 0.3, z), (0.2, my - 0.3, z), 0.016, "M_Fit", seg=4, cap0=False, cap1=False)
FMR.cyl((-0.2, my - 0.3, mz0), (-0.2, my - 0.3, 10.7), 0.025, "M_Fit", seg=4)
FMR.cyl((0.2, my - 0.3, mz0), (0.2, my - 0.3, 10.7), 0.025, "M_Fit", seg=4)
fine(FMR.build(parent=ROOT))
sl_post = V((0.4, my + 0.3, 10.76))
sl_base = sl_post + V((0, 0, 0.9))                  # on a post so the lamp clears the platform rail all round
SLB = Part("Searchlight_Fwd_Base")
SLB.cyl(sl_post, sl_base, 0.06, "M_Metal", seg=8)
SLB.cyl(sl_base - V((0, 0, 0.02)), sl_base + V((0, 0, 0.12)), 0.12, "M_Metal", seg=10)
SLB.build(parent=ROOT)
tr = empty("Searchlight_Fwd_Train", sl_base + V((0, 0, 0.12)), ROOT)
ST = Part("Searchlight_Fwd_Yoke")
for k in (-1, 1):
    ST.box(sl_base + V((k * 0.24, 0, 0.32)), (0.04, 0.08, 0.4), "M_Metal")
ST.cyl(sl_base + V((0, 0, 0.12)), sl_base + V((0, 0, 0.16)), 0.12, "M_Metal", seg=10)
ST.build(parent=tr, pivot=sl_base + V((0, 0, 0.12)))
ep = sl_base + V((0, 0, 0.42))
el = empty("Searchlight_Fwd_Elev", ep, tr)
SD = Part("Searchlight_Fwd_Drum")
SD.lathe([(0.0, -0.22), (0.16, -0.22), (0.2, -0.1), (0.2, 0.18), (0.21, 0.2), (0.0, 0.21)], ep, "M_Fit", seg=14, axis='Y', yaw=0)
SD.lathe([(0.0, 0.0), (0.18, 0.0), (0.0, 0.01)], ep + V((0, 0.205, 0)), "M_Light", seg=14, axis='Y')
SD.build(parent=el, pivot=ep)
fine(bpy.data.objects["Searchlight_Fwd_Drum"]); fine(bpy.data.objects["Searchlight_Fwd_Yoke"])

# ================================================================== well deck: hatches (rigged lids), vents, hydrants, bitts
HC = Part("Hatch_Coamings")
for k, hy in ((1, 10.5), (2, 6.6)):          # spec -1.5 put hatch 2 under the veranda (lid hit it)
    z0 = deck_z(hy) - 0.02
    poly = round_rect(-1.5, 1.5, hy - 1.5, hy + 1.5, 0.15, 2)
    inner = round_rect(-1.38, 1.38, hy - 1.38, hy + 1.38, 0.1, 2)
    HC.rings([[(x, y, z0) for x, y in poly], [(x, y, z0 + 0.6) for x, y in poly]], "M_HullFit", cap0=False, cap1=False)
    HC.rings([[(x, y, z0 + 0.6) for x, y in poly], [(x, y, z0 + 0.6) for x, y in inner]], "M_HullFit", cap0=False, cap1=False)
    HC.rings([[(x, y, z0 + 0.6) for x, y in inner], [(x, y, z0 - 0.9) for x, y in inner]], "M_Interior", cap0=False, cap1=True)
    lip = round_rect(-1.55, 1.55, hy - 1.55, hy + 1.55, 0.18, 2)                              # flat-bar lip round the coaming top
    HC.rings([[(x, y, z0 + 0.52) for x, y in poly], [(x, y, z0 + 0.52) for x, y in lip], [(x, y, z0 + 0.58) for x, y in lip],
              [(x, y, z0 + 0.58) for x, y in poly]], "M_HullFit", closed=True, cap0=False, cap1=False)
    for d in (-0.9, 0.0, 0.9):                                                                 # coaming stiffening brackets
        for sx in (-1, 1):
            HC.box((sx * 1.53, hy + d, z0 + 0.27), (0.06, 0.05, 0.5), "M_HullFit")
            HC.box((d, hy + sx * 1.53, z0 + 0.27), (0.05, 0.06, 0.5), "M_HullFit")
    # lid: hinged on the starboard top edge (cover rotates about its local X = ship Y), opens 85 deg to starboard, away
    # from the crane boom on the port side
    hp = V((1.58, hy, z0 + 0.78))
    cv = cover(f"Hatch_{k}_Cover_1", hp, 90, 85, rate=0.25)
    LD = Part(f"Hatch_{k}_Lid")
    LD.box((0, hy, z0 + 0.7), (3.1, 3.1, 0.16), "M_DeckGreen", bevel=0.04)
    for d in (-0.9, 0.0, 0.9):
        LD.box((0, hy + d, z0 + 0.8), (3.0, 0.08, 0.05), "M_DeckGreen")
    for d in (-0.9, 0.9):
        LD.cyl((1.58, hy + d - 0.2, z0 + 0.74), (1.58, hy + d + 0.2, z0 + 0.74), 0.06, "M_Metal", seg=8)
    for cx_ in (-1.35, 1.35):                                                                  # lifting lugs at the corners
        for cy_ in (-1.35, 1.35):
            LD.box((cx_, hy + cy_, z0 + 0.82), (0.04, 0.14, 0.1), "M_Metal", bevel=0.015)
    for d in (-0.8, 0.8):                                                                      # quick-acting cleats on the free side
        LD.box((-1.56, hy + d, z0 + 0.66), (0.08, 0.1, 0.14), "M_Metal", bevel=0.015)
    under(LD.build(pivot=hp), cv)
HC.build(parent=ROOT)
WD = Part("Well_Fittings")
for x in (-2.6, 2.6):
    z = deck_z(13.6)
    WD.cyl((x, 13.6, z), (x, 13.6, z + 0.75), 0.09, "M_Fit", seg=10)
    WD.lathe([(0.0, -0.05), (0.26, -0.05), (0.28, 0.08), (0.2, 0.2), (0.0, 0.22)], (x, 13.6, z + 0.78), "M_Fit", seg=14)   # mushroom vents
for s in (-1, 1):
    x = s * (hb_de(13.3) - 0.45); z = deck_z(13.3)
    WD.cyl((x, 13.3, z), (x, 13.3, z + 0.7), 0.07, "M_Red", seg=8)                              # hydrant
    WD.lathe([(0.0, -0.15), (0.32, -0.15), (0.32, -0.12), (0.2, -0.1), (0.2, 0.1), (0.32, 0.12), (0.32, 0.15), (0.0, 0.15)],
             (x, 12.7, z + 0.55), "M_Red", seg=14, axis='Y', yaw=90)                              # hose reel
    for by in (12.0, -3.8):                                                                       # double bitts
        bx = s * (hb_de(by) - 0.42); bz = deck_z(by)
        WD.box((bx, by, bz + 0.04), (0.35, 0.95, 0.08), "M_Black")
        for d in (-0.3, 0.3):
            WD.cyl((bx, by + d, bz), (bx, by + d, bz + 0.6), 0.13, "M_Black", seg=10)
            WD.cyl((bx, by + d, bz + 0.6), (bx, by + d, bz + 0.65), 0.17, "M_Black", seg=10)
WD.build(parent=ROOT)

# ================================================================== deck crane (rigged: Crane_Train, Crane_Elev, Crane_Slide_1)
CX, CY = SEEN * 1.5, 4.3
cz0 = deck_z(CY)
CP = Part("Crane_Pedestal")
CP.cyl((CX, CY, cz0), (CX, CY, 4.85), 0.45, "M_CraneBase", seg=24)
CP.cyl((CX, CY, cz0), (CX, CY, cz0 + 0.06), 0.7, "M_CraneBase", seg=24)                         # deck doubler
for k in range(4):                                                                             # base gussets
    a_ = math.radians(45 + 90 * k)
    d_ = V((math.cos(a_), math.sin(a_), 0))
    q = V((CX, CY, cz0 + 0.06)) + d_ * 0.44
    t_ = V((-d_.y, d_.x, 0)) * 0.015
    CP.rings([[q + t_, q + d_ * 0.24 + t_, q + V((0, 0, 0.6)) + t_], [q - t_, q + d_ * 0.24 - t_, q + V((0, 0, 0.6)) - t_]], "M_CraneBase", closed=True)
CP.cyl((CX, CY, 4.72), (CX, CY, 4.82), 0.56, "M_CraneBase", seg=24)                            # slewing ring flange
for k in range(20):                                                                            # bolt circle
    a_ = 2 * math.pi * k / 20
    p_ = V((CX + 0.51 * math.cos(a_), CY + 0.51 * math.sin(a_), 4.82))
    CP.cyl(p_, p_ + V((0, 0, 0.035)), 0.02, "M_Metal", seg=6)
CP.cyl((CX, CY, 4.82), (CX, CY, 4.9), 0.5, "M_Metal", seg=24)                                  # slewing bearing
CP.box((CX, CY - 0.95, 4.35), (1.0, 0.8, 0.06), "M_CraneBase")                               # operator platform
CP.build(parent=ROOT)
CPF = Part("Crane_Pedestal_Fine")
rail(CPF, [(CX - 0.5, CY - 0.6, 4.38), (CX - 0.5, CY - 1.35, 4.38), (CX + 0.5, CY - 1.35, 4.38), (CX + 0.5, CY - 0.6, 4.38)],
     h=0.9, spacing=0.5, m="M_CraneBase", wires=(0.5,))
for k in range(int((4.3 - cz0) / 0.3)):                                                     # access ladder
    z = cz0 + 0.3 + k * 0.3
    CPF.cyl((CX - 0.2, CY - 1.4, z), (CX + 0.2, CY - 1.4, z), 0.016, "M_CraneBase", seg=4, cap0=False, cap1=False)
for dx in (-0.2, 0.2):
    CPF.cyl((CX + dx, CY - 1.4, cz0), (CX + dx, CY - 1.4, 4.4), 0.025, "M_CraneBase", seg=4)
fine(CPF.build(parent=ROOT))
ctr = empty("Crane_Train", (CX, CY, 4.9), ROOT)
CH_ = Part("Crane_Head")
CH_.cyl((CX, CY, 4.9), (CX, CY, 5.0), 0.52, "M_CraneBase", seg=24)                           # slewing plate
for k in (-1, 1):                                                                              # boom foot cheek plates
    CH_.rings([[(CX + k * 0.2, CY - 0.45, 5.0), (CX + k * 0.2, CY + 0.55, 5.0), (CX + k * 0.2, CY + 0.5, 5.75), (CX + k * 0.2, CY + 0.05, 5.75),
                (CX + k * 0.2, CY - 0.45, 5.35)],
               [(CX + k * 0.28, CY - 0.45, 5.0), (CX + k * 0.28, CY + 0.55, 5.0), (CX + k * 0.28, CY + 0.5, 5.75), (CX + k * 0.28, CY + 0.05, 5.75),
                (CX + k * 0.28, CY - 0.45, 5.35)]], "M_CraneBase")
CH_.box((CX, CY - 0.3, 5.225), (0.38, 0.3, 0.45), "M_CraneBase", bevel=0.04)    # (inside the slewing plate radius: clears the platform rail)                    # hydraulic tank / valve block
for k in (-0.12, 0.12):
    CH_.cyl((CX + k, CY - 0.22, 5.43), (CX + k, CY - 0.05, 5.62), 0.03, "M_Chrome", seg=6)         # hoses
CH_.cyl((CX - 0.3, CY + 0.3, 5.45), (CX + 0.3, CY + 0.3, 5.45), 0.08, "M_Metal", seg=12)       # boom foot pin
CH_.build(parent=ctr, pivot=(CX, CY, 4.9))
EP = V((CX, CY + 0.3, 5.45))
cel = empty("Crane_Elev", EP, ctr)
R18 = rotm(pitch=10)        # stowed as in ref1: boom forward, raised ~10 deg (spec 18)


def bp(p):
    return EP + R18 @ V(p)


CB = Part("Crane_Boom")
rings = []
for t, w, h in ((-0.4, 0.34, 0.4), (0.3, 0.38, 0.4), (4.4, 0.3, 0.3)):
    rings.append([bp((-w / 2, t, -h / 2)), bp((w / 2, t, -h / 2)), bp((w / 2, t, h / 2)), bp((-w / 2, t, h / 2))])
CB.rings(rings, "M_Boom")
CB.cyl(bp((-0.25, 0, 0)), bp((0.25, 0, 0)), 0.12, "M_Metal", seg=10)                         # boom pivot pin
CB.cyl(bp((0, 0.2, -0.9)), bp((0, 1.5, -0.32)), 0.08, "M_Boom", seg=10)                      # luff cylinder barrel
CB.cyl(bp((0, 1.5, -0.32)), bp((0, 2.4, -0.18)), 0.045, "M_Chrome", seg=8)                   # rod
CB.build(parent=cel, pivot=EP)
sl = empty("Crane_Slide_1", EP, cel, rot=R18)
sl["fwd_m"] = 2.6
CI = Part("Crane_Inner")
CI.rings([[bp((-0.11, t, -0.1)), bp((0.11, t, -0.1)), bp((0.11, t, 0.1)), bp((-0.11, t, 0.1))] for t in (3.0, 6.8)], "M_Boom")
CI.box(bp((0, 6.85, -0.05)), (0.2, 0.25, 0.25), "M_Metal", pitch=10, bevel=0.04)             # sheave head
tip = bp((0, 6.9, -0.18))
CI.cyl(tip, tip - V((0, 0, 0.9)), 0.012, "M_Wire", seg=4)
CI.lathe([(0.0, 0.0), (0.12, 0.05), (0.14, 0.2), (0.1, 0.32), (0.0, 0.34)], tip - V((0, 0, 1.25)), "M_Yellow", seg=10)
CI.cyl(tip - V((0, 0, 1.28)), tip - V((0, 0, 1.4)), 0.05, "M_Metal", seg=6)
under(CI.build(pivot=EP), sl)        # slide empty is rotated: keep the world-built geometry

# ================================================================== main mast: four-leg tapered lattice
MY = -7.5
ML = Part("MainMast")
MLF = Part("MainMast_Bracing")


def leg(i, z):
    t = (z - COMPASS) / (15.8 - COMPASS)
    hy, hx = 1.4 + (0.4 - 1.4) * t, 1.1 + (0.4 - 1.1) * t
    sx = (-1, 1, 1, -1)[i]; sy = (-1, -1, 1, 1)[i]
    return V((sx * hx, MY + sy * hy, z))


for i in range(4):
    ML.cyl(leg(i, COMPASS), leg(i, 16.0), 0.07, "M_Fit", r1=0.06, seg=6)
    ML.cyl(leg(i, COMPASS), leg(i, COMPASS + 0.05), 0.15, "M_Fit", seg=8)
lv = [COMPASS, 10.0, 11.8, 13.4, 14.8, 15.9]
for z in lv[1:]:
    for i in range(4):
        ML.cyl(leg(i, z), leg((i + 1) % 4, z), 0.04, "M_Fit", seg=4, cap0=False, cap1=False)
for za, zb in zip(lv[:-1], lv[1:]):
    for i in range(4):
        j = (i + 1) % 4
        a, b = (leg(i, za), leg(j, zb)) if (i + int(za)) % 2 == 0 else (leg(j, za), leg(i, zb))
        MLF.cyl(a, b, 0.035, "M_Fit", seg=4, cap0=False, cap1=False)
# radar platform projecting forward, yardarm, monitor platform, pole topmast
ML.box((0, -5.7, 12.75), (1.6, 2.6, 0.08), "M_Fit")
for x in (-0.6, 0.6):
    ML.cyl(V((x, -4.6, 12.7)), leg(2 if x > 0 else 3, 11.8), 0.04, "M_Fit", seg=4)           # struts
ML.cyl((-2.2, MY + 0.55, 14.2), (2.2, MY + 0.55, 14.2), 0.045, "M_Fit", seg=6)
ML.box((0, MY, 15.95), (1.8, 1.6, 0.08), "M_Fit")
ML.cyl((0, -8.4, 16.0), (0, -8.4, 18.7), 0.06, "M_Fit", r1=0.04, seg=6)
ML.lathe([(0.0, 0.0), (0.08, 0.0), (0.08, 0.16), (0.0, 0.18)], (0, -8.4, 18.7), "M_Light", seg=8)
ML.cyl((0, MY + 0.1, COMPASS), (0, MY + 0.1, 15.95), 0.06, "M_Red", seg=8)                    # fire-main riser to the monitor
ML.lathe([(0.0, 0.0), (0.25, 0.0), (0.25, 0.12), (0.12, 0.2), (0.0, 0.2)], (0, MY, 15.99), "M_Red", seg=12)   # monitor seat flange
ML.build(parent=ROOT)
fine(MLF.build(parent=ROOT))
MRF = Part("MainMast_Fine")
rail(MRF, [(-0.8, -4.45, 12.79), (0.8, -4.45, 12.79), (0.8, -6.95, 12.79)], h=0.9, spacing=0.8, m="M_Fit", wires=(0.5,))
rail(MRF, [(-0.8, -6.95, 12.79), (-0.8, -4.45, 12.79)], h=0.9, spacing=0.8, m="M_Fit", wires=(0.5,))
rail(MRF, [(-0.9, MY - 0.8, 15.99), (0.9, MY - 0.8, 15.99), (0.9, MY + 0.8, 15.99), (-0.9, MY + 0.8, 15.99), (-0.9, MY - 0.8, 15.99)],
     h=1.0, spacing=0.9, m="M_Fit", wires=(0.5,))
MRF.box((-0.6, MY + 0.55, 16.25), (0.3, 0.25, 0.4), "M_Fit", bevel=0.04)                     # floodlight box
MRF.box((-0.6, MY + 0.69, 16.25), (0.24, 0.02, 0.3), "M_Light")
for z in np.arange(COMPASS + 0.3, 15.9, 0.3):                                                  # ladder up the middle
    MRF.cyl((-0.2, MY - 0.15, z), (0.2, MY - 0.15, z), 0.015, "M_Fit", seg=4, cap0=False, cap1=False)
for x in (-0.2, 0.2):
    MRF.cyl((x, MY - 0.15, COMPASS), (x, MY - 0.15, 15.95), 0.022, "M_Fit", seg=4)
for x in (-2.0, 2.0):                                                                          # yard lights, halyard blocks
    MRF.box((x, MY + 0.55, 14.35), (0.12, 0.12, 0.2), "M_LampRed" if x < 0 else "M_LampGreen")
MRF.dome((2.1, MY + 0.55, 14.25), 0.17, 0.25, "M_Radome", seg=12, rings=4, skirt=0.05)
fine(MRF.build(parent=ROOT))
# nav radar on the platform (visual spin only)
RB = Part("NavRadar_Pedestal")
RB.box((0, -5.4, 12.99), (0.45, 0.45, 0.4), "M_Fit", bevel=0.05)
RB.build(parent=ROOT)
nr = empty("NavRadar_Rot", (0, -5.4, 13.2), ROOT)
RS = Part("NavRadar")
RS.cyl((0, -5.4, 13.2), (0, -5.4, 13.32), 0.12, "M_Fit", seg=10)
RS.box((0, -5.4, 13.42), (1.8, 0.16, 0.2), "M_Fit", bevel=0.05)
RS.build(parent=nr, pivot=(0, -5.4, 13.2))
# PRC flag on a gaff off the pole
FL = Part("Flag")
gp = V((0, -8.4, 17.6))
FG = Part("Flag_Gaff")     # own part: finish.py maps the flag UV over the part's bounds (gaff inside them hid the stars, mm1)
FG.cyl(gp, gp + V((0, -1.0, 0.45)), 0.025, "M_Fit", seg=4)
fine(FG.build(parent=ROOT))
pts = []
for k in range(7):
    t = k / 6
    pts.append((0.11 * math.sin(t * 5.0) * t ** 0.5, gp.y - 1.0 - 1.2 * t))   # drape grows toward the fly
FL.rings([[V((x, y, 18.03)) for x, y in pts], [V((x, y, 18.83)) for x, y in pts]], "M_Flag", closed=False)
fine(FL.build(parent=ROOT, recalc=False))

# ================================================================== compass deck: seats for the covered mounts (sockets below), aerials
CD = Part("Compass_Pedestals")
for x, y in ((-2.6, -3.6), (2.6, -3.6), (0.0, -5.0)):
    CD.lathe([(0.0, 0.0), (0.3, 0.0), (0.3, 0.06), (0.2, 0.08), (0.2, 0.44), (0.27, 0.44), (0.27, 0.5), (0.0, 0.5)], (x, y, COMPASS), "M_Fit", seg=14)
    CD.cyl((x + 0.12, y - 0.3, COMPASS), (x + 0.12, y - 0.3, COMPASS + 0.35), 0.05, "M_Red", seg=6)
CD.build(parent=ROOT)
WH = Part("Whips")
for x, y, z, l in ((SEEN * 3.4, CF + 0.1, COMPASS, 3.5), (-SEEN * 3.4, CF + 0.1, COMPASS, 3.5), (SEEN * 3.0, -11.7, COMPASS, 4.0),
                   (-SEEN * 2.9, -12.3, COMPASS, 4.0), (-SEEN * 1.0, -20.5, FUNNEL_DK, 6.5), (SEEN * 3.0, -23.5, FUNNEL_DK, 3.0)):
    WH.cyl((x, y, z), (x, y, z + 0.3), 0.06, "M_Fit", seg=6)
    WH.cyl((x, y, z + 0.3), (x, y, z + l), 0.025, "M_Fit", r1=0.01, seg=4)
fine(WH.build(parent=ROOT))

# ================================================================== funnels: louvred intake grilles, gooseneck exhausts, Exhaust empties
FG = Part("Funnel_Gear")
F_RAKE, F_TOP_F, F_TOP_A = 0.25, 10.25, 10.7          # as build_super.py (raked casings, sloped tops)


def funnel_top(y):
    return F_TOP_F + (F_TOP_A - F_TOP_F) * (FY + 1.3 - y) / 2.6


zl = 8.85
fr = (zl - (FUNNEL_DK - 0.02)) / (F_TOP_F - FUNNEL_DK + 0.02)
FH = F_TOP_F - (FUNNEL_DK - 0.02)                                                             # casing height at the front
nfw = V((0, FH, F_RAKE)).normalized()                                                        # raked forward face normal
for s in (-1, 1):
    x = s * FX
    yf = FY + 1.3 - F_RAKE * fr                                                               # forward face at the louvre
    # intake grille: louvre plate set back in a 0.08 deep frame of flat bars (reads recessed), drip hood above
    plate(FG, (x, yf + 0.005, zl), nfw, sq(1.2, 2.2), 0.02, "M_Louvre")
    for (w, h, dx, dz) in ((1.36, 0.08, 0, 1.14), (1.36, 0.08, 0, -1.14), (0.08, 2.36, 0.64, 0), (0.08, 2.36, -0.64, 0)):
        plate(FG, (x + dx, yf + 0.005 - dz * F_RAKE / FH, zl + dz), nfw, sq(w, h), 0.08, "M_Super")
    FG.box((x, yf + 0.1 - 1.24 * F_RAKE / FH, zl + 1.24), (1.44, 0.22, 0.04), "M_Super", pitch=-12)                # drip hood
    base = V((x, FY - 0.6, funnel_top(FY - 0.6 + F_RAKE) - 0.05))
    FG.cyl(base, base + V((0, 0, 0.1)), 0.32, "M_Exhaust", seg=16)                            # deck collar on the casing top
    path = [base, base + V((0, 0, 0.55))]
    for k in range(1, 7):
        a_ = math.radians(90 * k / 6)
        path.append(base + V((0, -0.45 * (1 - math.cos(a_)), 0.55 + 0.45 * math.sin(a_))))
    path.append(path[-1] + V((0, -0.3, 0)))
    for a_, b_ in zip(path[:-1], path[1:]):
        FG.cyl(a_, b_, 0.22, "M_Exhaust", seg=16, cap0=False, cap1=False)
    FG.cyl(path[-1] + V((0, 0.06, 0)), path[-1], 0.25, "M_Exhaust", seg=16, cap0=True, cap1=False)   # flange at the mouth
    FG.lathe([(0.25, 0.0), (0.25, 0.04), (0.2, 0.04), (0.19, -0.3), (0.0, -0.3)], path[-1], "M_Soot", seg=16,
             axis='Y', yaw=180, caps=False)                                                    # sooted lip and throat
    for k in (2, 5):
        FG.cyl(path[k] + (path[k + 1] - path[k]).normalized() * -0.03, path[k] + (path[k + 1] - path[k]).normalized() * 0.03,
               0.245, "M_Exhaust", seg=16)                                                     # pipe joint flanges
    ex = empty("Exhaust_" + ("P" if s < 0 else "S"), path[-1] + V((0, -0.1, 0)), ROOT, rot=rotm(yaw=180))
# engine-room vent: mushroom head on a trunk, cowl gap under the head, flanged foot (was a cylinder on a plate)
vc = V((0, FY + 0.3, FUNNEL_DK))
FG.lathe([(0.0, 0.0), (0.55, 0.0), (0.55, 0.05), (0.36, 0.06), (0.34, 0.62), (0.3, 0.66), (0.0, 0.66)], vc, "M_Grey", seg=24)
FG.lathe([(0.0, 0.72), (0.52, 0.72), (0.62, 0.79), (0.6, 0.88), (0.48, 0.99), (0.28, 1.06), (0.0, 1.09)], vc, "M_Grey", seg=24)   # domed head
for k in range(4):
    a_ = math.radians(45 + 90 * k)
    FG.box(vc + V((0.42 * math.cos(a_), 0.42 * math.sin(a_), 0.69)), (0.05, 0.05, 0.1), "M_Grey")     # head stays
# storage locker: body, lid overhanging 3 cm with a lip, hinges, hasp, feet (was a bevelled cube)
lc = V((0, FY - 1.6, FUNNEL_DK))
for dx in (-0.5, 0.5):
    for dy in (-0.32, 0.32):
        FG.box(lc + V((dx, dy, 0.03)), (0.1, 0.1, 0.06), "M_Metal")
FG.box(lc + V((0, 0, 0.5)), (1.2, 0.8, 0.88), "M_Fit", bevel=0.025)
FG.box(lc + V((0, 0, 0.98)), (1.26, 0.86, 0.08), "M_Fit", bevel=0.02)
for dx in (-0.35, 0.35):
    FG.cyl(lc + V((dx - 0.08, -0.44, 0.93)), lc + V((dx + 0.08, -0.44, 0.93)), 0.025, "M_Metal", seg=8)     # hinges (aft)
FG.box(lc + V((0, 0.43, 0.88)), (0.08, 0.03, 0.14), "M_Metal")                                # hasp
FG.box(lc + V((-0.3, 0.41, 0.55)), (0.4, 0.02, 0.04), "M_Fit")                               # stiffeners on the door face
FG.box(lc + V((0.3, 0.41, 0.55)), (0.4, 0.02, 0.04), "M_Fit")
FG.build(parent=ROOT)
LR = Part("Liferafts")
for s in (-1, 1):
    c = V((s * 2.6, -20.0, FUNNEL_DK + 0.55))
    # GRP canister: two half-shells with a raised flange at the joint, domed ends
    LR.lathe([(0.0, -0.66), (0.18, -0.64), (0.27, -0.58), (0.3, -0.5), (0.3, -0.03), (0.33, -0.02), (0.33, 0.02),
              (0.3, 0.03), (0.3, 0.5), (0.27, 0.58), (0.18, 0.64), (0.0, 0.66)], c, "M_White", seg=16, axis='Y', yaw=0)
    for d in (-0.32, 0.32):                                                                   # lashing straps
        LR.lathe([(0.305, -0.025), (0.315, -0.025), (0.315, 0.025), (0.305, 0.025)], c + V((0, d, 0)), "M_Black", seg=16,
                 axis='Y', yaw=0, caps=False)
    # cradle: two curved saddles on legs, angled frame to the deck
    for d in (-0.38, 0.38):
        sad = []
        for k in range(9):
            a_ = math.radians(-60 + 120 * k / 8)
            sad.append((c.x + 0.33 * math.sin(a_), c.y + d, c.z - 0.33 * math.cos(a_)))
        LR.rings([[(px, py - 0.04, pz) for px, py, pz in sad], [(px, py + 0.04, pz) for px, py, pz in sad]], "M_Metal", closed=False)
        for k in (-1, 1):
            LR.cyl((c.x + k * 0.28, c.y + d, c.z - 0.18), (c.x + k * 0.36, c.y + d, FUNNEL_DK), 0.03, "M_Metal", seg=6)
    LR.box(c + V((-s * 0.0, 0.0, -0.5)), (0.12, 0.2, 0.1), "M_Black")                         # hydrostatic release
LR.build(parent=ROOT)



def frame_bars(part, c, n, w, h, bar=0.06, thick=0.04, m="M_Fit"):
    """Raised window frame as four flat bars round a w x h opening (a full plate would cover the glass)."""
    c = V(c); n = V(n).normalized()
    t = V((0, 0, 1)).cross(n).normalized(); up = n.cross(t).normalized()
    for (dw, dh, ox, oz) in ((w + 2 * bar, bar, 0, h / 2 + bar / 2), (w + 2 * bar, bar, 0, -h / 2 - bar / 2),
                             (bar, h, w / 2 + bar / 2, 0), (bar, h, -w / 2 - bar / 2, 0)):
        plate(part, c + t * ox + up * oz, n, sq(dw, dh), thick, m)

# ================================================================== windows, doors, portholes, pipes, house fittings
GL = Part("Glass")
FR = Part("Window_Frames")
nf = V((0, math.cos(math.radians(8)), -math.sin(math.radians(8)))).normalized()
for k in range(5):
    x = (k - 2) * 1.3
    zc = 6.95
    y = CF + (zc - 6.4) * T8 + 0.005
    plate(GL, (x, y, zc), nf, sq(1.0, 0.9), 0.02, "M_Glass")
    plate(FR, (x, y - 0.005, zc), nf, [(-0.55, -0.5), (0.55, -0.5), (0.55, -0.45), (-0.55, -0.45)], 0.04, "M_Fit")
    plate(FR, (x, y - 0.005, zc), nf, [(-0.55, 0.45), (0.55, 0.45), (0.55, 0.5), (-0.55, 0.5)], 0.04, "M_Fit")
for s in (-1, 1):
    for y in (-5.4, -6.8):                                                                    # C sides (ref1 via fitted camera)
        plate(GL, (s * (CW + 0.005), y, 6.95), (s, 0, 0), sq(0.75, 0.9), 0.02, "M_Glass")
        frame_bars(FR, (s * (CW + 0.004), y, 6.95), (s, 0, 0), 0.75, 0.9)                     # raised frame round the pane
    plate(GL, (s * (CW + 0.005), -9.6, 5.9), (s, 0, 0), sq(0.35, 0.6), 0.02, "M_Glass")
    for y in (-15.5, -22.0):                                                                  # D sides
        plate(GL, (s * (CW + 0.005), y, 5.8), (s, 0, 0), round_rect(-0.2, 0.2, -0.35, 0.35, 0.08, 2), 0.02, "M_Glass")
        frame_bars(FR, (s * (CW + 0.004), y, 5.8), (s, 0, 0), 0.4, 0.7, bar=0.05)
for x in (-1.2, 1.2):                                                                         # C rear, over the funnel deck
    plate(GL, (x, -13.0 + 0.0, 6.95), (0, -1, 0), sq(0.75, 0.6), 0.02, "M_Glass")
for x in (-1.5, 1.5):                                                                         # D rear (mm1 critic: blank from astern)
    plate(GL, (x, -24.5 - 0.005, 5.8), (0, -1, 0), round_rect(-0.4, 0.4, -0.35, 0.35, 0.08, 2), 0.02, "M_Glass")
    frame_bars(FR, (x, -24.5 - 0.004, 5.8), (0, -1, 0), 0.8, 0.7)
GL.build(parent=ROOT)
fine(FR.build(parent=ROOT))
DR = Part("Doors")
DF = Part("Door_Fittings")


def door(c, n, w=0.7, h=1.8, m="M_Door"):
    """Weathertight door: leaf, raised frame, three hinges, two dog levers, sill (critic 3: flat slabs read as primitives)."""
    c = V(c); n = V(n).normalized()
    plate(DR, c, n, sq(w, h), 0.05, m)
    t = V((0, 0, 1)).cross(n).normalized()
    up = V((0, 0, 1))
    for (dw, dh, ox, oz) in ((w + 0.16, 0.08, 0, h / 2 + 0.04), (0.08, h + 0.16, w / 2 + 0.04, 0), (0.08, h + 0.16, -w / 2 - 0.04, 0)):
        plate(DF, c + t * ox + up * oz, n, sq(dw, dh), 0.07, "M_Super")
    plate(DF, c - up * (h / 2 + 0.08), n, sq(w + 0.16, 0.16), 0.1, "M_Super")                 # sill
    for k in (-0.6, 0.0, 0.6):                                                                # hinges on one side
        DF.cyl(c + t * (-w / 2 + 0.02) + up * (k * h / 2) + n * 0.06 - up * 0.07, c + t * (-w / 2 + 0.02) + up * (k * h / 2) + n * 0.06 + up * 0.07,
               0.025, "M_Metal", seg=8)
    for k in (-0.35, 0.35):                                                                   # dog levers
        DF.box(c + t * (w / 2 - 0.08) + up * (k * h) + n * 0.07, (0.03, 0.03, 0.14), "M_Metal")

for x in (-1.2, 1.2):                                                                         # house A front, under the veranda
    door((x, -5.0 + 0.004, 3.2), (0, 1, 0))
def cabinet(c, n, w, h, d):
    """Wall cabinet: body, proud door leaf with a gap, two hinges, a handle and a sloped rain top (was a red slab)."""
    c = V(c); n = V(n).normalized(); t = V((0, 0, 1)).cross(n).normalized()
    plate(DR, c, n, sq(w, h), d, "M_Red")
    plate(DR, c + n * d, n, sq(w - 0.06, h - 0.06), 0.015, "M_Red")
    for oz in (-h * 0.3, h * 0.3):
        DR.box(c + n * (d + 0.01) - t * (w / 2 - 0.04) + V((0, 0, oz)), (0.03, 0.03, 0.07), "M_Metal")
    DR.cyl(c + n * (d + 0.015) + t * (w / 2 - 0.09), c + n * (d + 0.05) + t * (w / 2 - 0.09), 0.015, "M_Metal", seg=6)
    plate(DR, c + n * (d / 2 + 0.01) + V((0, 0, h / 2 + 0.015)), (V((0, 0, 1)) + n * 0.25).normalized(), sq(w + 0.04, d + 0.04), 0.02, "M_Red")


cabinet((SEEN * 2.6, -5.0 + 0.004, 2.75), (0, 1, 0), 0.7, 0.7, 0.15)                         # fire hose cabinet
for s in (-1, 1):
    door((s * (CW + 0.004), -8.9, 5.35), (s, 0, 0))                                          # C side doors
    DR.box((s * (CW + 0.22), -8.9, 6.4), (0.45, 0.9, 0.04), "M_Fit")                          # drip canopy
    door((s * (CW + 0.004), -18.5, 5.25), (s, 0, 0))                                         # D side doors
    cabinet((s * (CW + 0.004), -11.5, 5.0), (s, 0, 0), 0.6, 0.6, 0.12)                         # fire box
door((0, -25.0 - 0.004, 3.15), (0, -1, 0))                                                    # house A aft door
DR.box((SEEN * (CW + 0.2), -10.3, 5.6), (0.35, 0.6, 0.4), "M_Grey", bevel=0.03)              # air-conditioner box
DR.build(parent=ROOT)
fine(DF.build(parent=ROOT))
PH = Part("Portholes")
for s in (-1, 1):
    for y in (-7.5, -9.5, -12.5, -15.0, -17.5, -21.0, -23.5):
        n = wall_n(y, 3.2, s)
        c = V((s * hb_de(y), y, 3.2)) + n * 0.005
        x_, y_, n_ = n.cross(V((0, 0, 1))).normalized(), V((0, 0, 1)), n
        ring = lambda r, d: [c + (x_ * math.cos(a) + y_ * math.sin(a)) * r + n_ * d for a in np.linspace(0, 2 * math.pi, 21)[:-1]]     # 20 sides: round, not octagonal
        PH.rings([ring(0.24, 0.0), ring(0.24, 0.05), ring(0.18, 0.05), ring(0.18, 0.02)], "M_Fit", cap0=False, cap1=False)
        PH.rings([ring(0.18, 0.02), ring(0.0, 0.02)], "M_Glass", cap0=False, cap1=False)
    for x in (-1.6, 1.6):
        c = V((x, -25.0 - 0.005, 3.3))
        PH.lathe([(0.0, 0.0), (0.2, 0.0), (0.2, 0.04), (0.0, 0.04)], c, "M_Glass", seg=20, axis='Y', yaw=180)
fine(PH.build(parent=ROOT))
PP = Part("Fire_Main")
for s in (-1, 1):
    for y in (-9.6, -16.5):
        x = s * (hb_de(y) + 0.06)
        PP.cyl((x, y, BLUE_TOP + 0.1), (x, y, BOAT - 0.12), 0.04, "M_Red", seg=6)
    PP.cyl((s * (hb_de(-6.0) + 0.06), -5.4, BOAT - 0.12), (s * (hb_de(-20.0) + 0.06), -20.0, BOAT - 0.12), 0.04, "M_Red", seg=6)
fine(PP.build(parent=ROOT))
LB = Part("Lifesaving")
for s in (-1, 1):
    c = V((s * (hb_de(-22.7) - 0.02), -22.7, BOAT + 0.6))
    rings = []
    for a in np.linspace(0, 2 * math.pi, 13):
        ring = []
        for b in np.linspace(0, 2 * math.pi, 7)[:-1]:
            r = 0.32 + 0.06 * math.cos(b)
            ring.append(c + V((s * 0.06 * math.sin(b), r * math.cos(a), r * math.sin(a))))
        rings.append(ring)
    LB.rings(rings, "M_Orange", cap0=False, cap1=False, smooth=True)
    # buoyant apparatus in its rack: rounded GRP float, black lashing straps, steel cradle on feet (was a bare box)
    fc = V((s * 3.6, 0.8 if s == SEEN else -4.6, BOAT + 0.95))
    LB.box(fc, (0.38, 0.86, 0.7), "M_Orange", bevel=0.12)
    for dy in (-0.25, 0.25):
        LB.box(fc + V((0, dy, 0)), (0.41, 0.05, 0.73), "M_Black")                                   # lashing straps
    for dy in (-0.38, 0.38):
        LB.box(fc + V((0, dy, -0.38)), (0.46, 0.05, 0.06), "M_Grey")                                # cradle cross bars
        for dx in (-0.2, 0.2):
            LB.box(fc + V((dx, dy, -0.47)), (0.05, 0.05, 0.16), "M_Grey")                           # feet
LB.build(parent=ROOT)
NB_ = Part("Name_Boards")
for s in (-1, 1):
    plate(NB_, (s * (CW + 0.1), -11.6, COMPASS + 0.78), (s, 0, 0), sq(2.2, 0.55), 0.06, "M_NameBoard")
    frame_bars(NB_, V((s * (CW + 0.1) + s * 0.035, -11.6, COMPASS + 0.78)), V((s, 0, 0)), 2.26, 0.61, 0.04, 0.03)   # edge frame
NB_.build(parent=ROOT)

# inclined ladder from the well deck up to the veranda front (seen side)
LD_ = Part("Ladder_Well")
lx = SEEN * 2.9
a0, a1 = V((lx, 3.2, WELL)), V((lx, 1.35, BOAT))
for k in (-1, 1):
    LD_.box((a0 + a1) / 2 + V((k * 0.33, 0, 0.0)), (0.05, (a1 - a0).length, 0.18), "M_Fit", pitch=math.degrees(math.atan2(a1.z - a0.z, a0.y - a1.y)) * -1)
    LD_.tube([a0 + V((k * 0.36, 0, 0.9)), a1 + V((k * 0.36, 0, 0.9))], 0.025, "M_Fit", seg=4)
    for p in (a0, a1):
        LD_.cyl(p + V((k * 0.36, 0, 0.0)), p + V((k * 0.36, 0, 0.9)), 0.025, "M_Fit", seg=4)
for k in range(1, 11):
    p = a0.lerp(a1, k / 11)
    LD_.box(p + V((0, 0, 0.02)), (0.62, 0.18, 0.03), "M_Grating")
fine(LD_.build(parent=ROOT))
VS = Part("Veranda_Stanchions")
for x in (-3.4, 3.4):
    for y in (1.0, -2.0):
        VS.cyl((x, y, WELL), (x, y, BOAT - 0.1), 0.06, "M_Fit", seg=8)
VS.build(parent=ROOT)

# ================================================================== aft mooring deck
AF = Part("Aft_Deck")
z = deck_z(-26.5)
AF.lathe([(0.0, 0.0), (0.35, 0.0), (0.3, 0.1), (0.25, 0.15), (0.25, 0.55), (0.32, 0.6), (0.32, 0.66), (0.0, 0.7)], (0, -26.6, z), "M_Black", seg=14)
for s in (-1, 1):
    bx = s * 2.6
    AF.box((bx, -26.2, z + 0.04), (0.35, 0.95, 0.08), "M_Black")
    for d in (-0.3, 0.3):
        AF.cyl((bx, -26.2 + d, z), (bx, -26.2 + d, z + 0.55), 0.12, "M_Black", seg=10)
    # closed fairleads in the quarter bulwark
    fy = -27.4
    AF.box((s * (hb_de(fy) - 0.05), fy, shell_z(fy) - 0.35), (0.22, 0.6, 0.35), "M_Black", bevel=0.08)
AF.cyl((0, -25.25, BOAT), (0, -25.25, BOAT + 1.6), 0.04, "M_Fit", seg=6)                     # stern light post
AF.lathe([(0.0, 0.0), (0.08, 0.0), (0.08, 0.16), (0.0, 0.18)], (0, -25.25, BOAT + 1.6), "M_Light", seg=8)
coil = []
for a in np.linspace(0, 2 * math.pi, 15):
    coil.append([V((1.2 + (0.35 + 0.07 * math.cos(b)) * math.cos(a), -27.0 + (0.35 + 0.07 * math.cos(b)) * math.sin(a), z + 0.07 + 0.07 * math.sin(b)))
                 for b in np.linspace(0, 2 * math.pi, 7)[:-1]])
AF.rings(coil, "M_Rope", cap0=False, cap1=False, smooth=True)
AF.build(parent=ROOT)

# ================================================================== bow monitor pedestal (inferred) and the empty mount sockets
BP = Part("Bow_Pedestal")
bz = fcsle_z(25.0)
BP.lathe([(0.0, 0.0), (0.42, 0.0), (0.42, 0.06), (0.24, 0.1), (0.22, 0.8), (0.3, 0.82), (0.3, 0.88), (0.0, 0.88)], (0, 25.0, bz), "M_Fit", seg=14)
BP.cyl((0.1, 24.6, bz), (0.1, 24.6, bz + 0.6), 0.06, "M_Red", seg=6)
BP.build(parent=ROOT)
socket("WaterCannon_Mast", (0, MY, 16.19), "water_cannon_monitor", 180, ROOT, preview=False)   # seen trained aft in ref1
socket("WaterCannon_Bridge_P", (-2.6, -3.6, COMPASS + 0.5), "water_cannon_monitor", 0, ROOT, preview=False)
socket("WaterCannon_Bridge_S", (2.6, -3.6, COMPASS + 0.5), "water_cannon_monitor", 0, ROOT, preview=False)
socket("WaterCannon_Bow", (0, 25.0, bz + 0.88), "water_cannon_monitor", 0, ROOT, preview=False)
socket("Searchlight_Bridge", (0, -5.0, COMPASS + 0.5), "searchlight_large", 0, ROOT, preview=False)
WB = Part("Workboat_Chocks")
for d in (-1.3, 1.3):
    WB.box((-SEEN * 2.4, -21.8 + d, FUNNEL_DK + 0.15), (1.6, 0.25, 0.3), "M_Black", bevel=0.05)
WB.build(parent=ROOT)
socket("Workboat", (-SEEN * 2.4, -21.8, FUNNEL_DK + 0.3), "workboat_small", 180, ROOT, preview=False)

# ================================================================== sea masks over the open decks
# mm1: in a seaway the ocean surface drew straight through the low well deck (freeboard 1.3 m, bulwark top 2.2).
# ModelRig registers WaterMask_* empties with Water.Ocean (the surface is discarded inside each box; half sizes in
# Godot local axes x = starboard, up, fwd = bow). Each box starts just under its deck and is no wider than the hull
# side at that height or the bulwark's inner face, so open sea beside the hull is never cut away.
def sea_mask(name, y0, y1, top=3.0):
    ys = [y0 + (y1 - y0) * i / 12 for i in range(13)]
    z0 = min(deck_z(y) for y in ys) - 0.03
    hx = min(min(side_x(y, z0), hb_de(y) - BW) for y in ys) - 0.04
    wm = empty("WaterMask_" + name, (0.0, 0.5 * (y0 + y1), 0.5 * (z0 + top)), ROOT)
    wm["half_x"] = round(hx, 3)
    wm["half_up"] = round(0.5 * (top - z0), 3)
    wm["half_fwd"] = round(0.5 * (y1 - y0), 3)
    print("sea mask", name, "y %.2f..%.2f z %.2f..%.2f half_x %.2f" % (y0, y1, z0, top, hx))
sea_mask("Well_A", -5.0, 9.0)
sea_mask("Well_B", 9.0, 12.5)
sea_mask("Well_C", 12.5, 14.53)
sea_mask("AftDeck", -28.0, -25.3)
print("fittings done")
