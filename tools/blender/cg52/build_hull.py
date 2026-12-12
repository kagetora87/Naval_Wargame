# USS Bunker Hill (CG-52) hull (spec 1): station-table loft with the stepped sheer, the raised main deck carried to the
# break bulkhead, SQS-53 bow sonar dome, bow bulwark with stiffener brackets, skeg, bilge keels, twin shafts with
# I- and V-struts, rigged CRP-style propellers (Prop_P/S_Rot), spade rudders, transom and anchor recesses.
import math
import numpy as np
from mathutils import Vector
from shipkit.hullform import propeller, rudder, bilge_keels, skeg, shaft
from shipkit.geo import Part, empty, fine
from cg52lib import (H, ROOTNAME, hb_de, deck_z, keel_z, Y_STERN, Y_BREAK, Y_SWEEP0, Z_MAIN, Z_FANT, STEP_YS, crect,
                     transom_y)

ROOT = empty(ROOTNAME, (0, 0, 0))
H.build(ROOT, extra_stations=STEP_YS)

# ------------------------------------------------------------------ raised main deck aft of the sweep (spec 1.3)
# The hull side sweeps down from Y -63; the main deck itself runs on to the break bulkhead at Y -67.5, full width at
# Y -63, corners cut back 2 m at 45 deg to a 9 m centre face.
bd = Part("Break_Deck")
y0, y1 = Y_BREAK, Y_SWEEP0 + 0.4
hw0 = 4.5
plan = [(-hw0, y0), (hw0, y0), (hb_de(y0 + 2.6) - 0.06, y0 + 2.6), (hb_de(y1) - 0.06, y1), (-(hb_de(y1) - 0.06), y1),
        (-(hb_de(y0 + 2.6) - 0.06), y0 + 2.6)]
bd.rings([[(x, y, Z_FANT - 0.1) for x, y in plan], [(x, y, Z_MAIN + 0.02) for x, y in plan],
          [(x * 0.5, y, Z_MAIN + 0.1) for x, y in plan]], "M_Super", cap1=True)
bd.build(parent=ROOT)

# ------------------------------------------------------------------ SQS-53 bow sonar dome (spec 1.5)
dome = Part("Hull_Dome")
Y_D0, Y_D1, RX, RZ = 63.5, 79.0, 2.75, 1.9
rings = []
for t in np.linspace(0.0, 1.0, 26):
    y = Y_D0 + (Y_D1 - Y_D0) * t
    if t > 0.72:
        f = math.sqrt(max(0.0, 1 - ((t - 0.72) / 0.28) ** 2))
    else:
        f = 0.28 + 0.72 * math.sin(math.pi / 2 * t / 0.72) ** 0.8
    zc = -7.9 + 1.1 * (1 - min(1.0, t / 0.55)) ** 2           # aft end rises into the keel
    rx, rz = max(0.02, RX * f), max(0.02, RZ * f)
    rings.append([(rx * math.cos(a), y, zc + rz * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 24, endpoint=False)])
dome.rings(rings, "M_Antifoul", cap0=True, cap1=False, smooth=True)
dome.build(parent=ROOT, weld=0.001)

# ------------------------------------------------------------------ bow bulwark (spec 1.2): Y +64.7 -> stem, inner brackets
bw = Part("Bulwark_Bow")
br = Part("Bulwark_Brackets")
ys = list(np.linspace(64.7, 85.6, 40))


def bw_h(y):
    return 1.0 * min(1.0, (y - 64.7) / 2.0) ** 0.8 + 0.1 * max(0.0, (y - 66.7) / 19.0)


for s in (-1, 1):
    rr = []
    for y in ys:
        xo = hb_de(y) - 0.01; z0 = deck_z(y) - 0.05; h = max(0.02, bw_h(y))
        xi = max(0.02, xo - 0.14)
        rr.append([(s * xo, y, z0), (s * xo, y, z0 + h + 0.05), (s * xi, y, z0 + h + 0.05), (s * xi, y, z0)])
    bw.rings(rr, "M_Bulwark")
    for y in np.arange(66.0, 84.5, 1.2):                         # triangular stiffener brackets every 1.2 m
        xi = hb_de(y) - 0.15; z0 = deck_z(y); h = bw_h(y)
        br.face([(s * xi, y, z0), (s * xi, y, z0 + h * 0.9), (s * (xi - 0.45), y, z0)], "M_Bulwark")
        br.face([(s * (xi - 0.45), y + 0.012, z0), (s * xi, y + 0.012, z0 + h * 0.9), (s * xi, y + 0.012, z0)], "M_Bulwark")
# stem cap joining both sides at the stem head
ye = ys[-1]; xo = hb_de(ye); z0 = deck_z(ye) - 0.05; h = bw_h(ye) + 0.05
bw.rings([[(-xo, ye, z0), (-xo, ye, z0 + h), (xo, ye, z0 + h), (xo, ye, z0)],
          [(-0.02, 86.3, z0 + 0.1), (-0.02, 86.3, z0 + h + 0.05), (0.02, 86.3, z0 + h + 0.05), (0.02, 86.3, z0 + 0.1)]], "M_Bulwark")
bw.build(parent=ROOT)
fine(br.build(parent=ROOT, recalc=False))

# ------------------------------------------------------------------ running gear (spec 1.6)
skeg(H, -40.0, -62.0, depth=0.8)
bilge_keels(H, -25.0, 20.0, depth=0.9)
SX, PR = 4.4, 2.6
hub_y, hub_z = -75.0, -5.2
app = Part("Hull_Appendages")
for nm, s in (("P", -1), ("S", 1)):
    shaft(app, H, s * SX, -52.0, (s * SX, hub_y, hub_z), boss_r=0.75, shaft_r=0.3)
    # intermediate I-strut at Y -62 (spec 1.6)
    p0 = Vector((s * SX, -52.0, H.bot_z(s * SX, -52.0) - 0.15)); p1 = Vector((s * SX, hub_y + 0.9, hub_z))
    t = (-62.0 - p0.y) / (p1.y - p0.y)
    sp = p0.lerp(p1, t)
    top = Vector((sp.x, sp.y, H.bot_z(sp.x, sp.y) + 0.3))
    app.box(sp.lerp(top, 0.5), (0.28, 1.5, (top - sp).length), "M_Antifoul", bevel=0.1)
    app.cyl(sp + Vector((0, 0.9, 0)), sp - Vector((0, 0.9, 0)), 0.55, "M_Antifoul", seg=16)
    propeller("Prop_" + nm, (s * SX, hub_y, hub_z), PR, side=s, blades=5)
    rudder("Rudder_" + nm, (s * SX, -80.5, H.bot_z(SX, -80.5) - 0.05), chord=3.5, span=4.8, side=s)
app.build(parent=ROOT)

# ------------------------------------------------------------------ transom and bow recesses (spec 1.4, 7)
tr = Part("Hull_Recesses")
zt = 1.9
yt = transom_y(zt) - 0.02
tr.lathe([(0.0, 0.0), (0.4, 0.0), (0.4, 0.05), (0.0, 0.05)], (0, yt, zt), "M_FitDark", seg=20, axis='Y')      # towed-gear port
for x in (3.4, 4.2):
    z = 0.9
    tr.box((x, transom_y(z) - 0.02, z), (0.45, 0.06, 0.45), "M_FitDark")
# starboard anchor pocket (spec 7b): recessed dark box flush with the bow side, Y +78.2, Z 5.0
y = 78.2; z = 5.0
xs = H.hull_hb(y, z)
tr.box((xs - 0.05, y, z), (0.3, 2.4, 2.0), "M_FitDark", yaw=-20)
# stem hawse (spec 7a): small hawse pipe at Y +84 on the stem
y = 82.9; z = 6.3
tr.lathe([(0.0, 0.0), (0.38, 0.0), (0.38, 0.1), (0.0, 0.1)], (0.0, y, z), "M_FitDark", seg=16, axis='Y')
fine(tr.build(parent=ROOT))
