# LHA flight deck (spec 2.3): deck slab with rounded bow corners, chamfered stern corners and the elevator
# cut-outs; bow round-down fairing; deck-edge catwalk rails, nets and life raft racks; sponsons (spec 4.8).
import math
import numpy as np
import bpy
from mathutils import Vector
from lhalib import ELEV_S_Y, ELEV_P_Y, ELEV_HL, ELEV_X0, Part, fine, rail, round_rect, hull_hb, FD_HW, Y_FD0, Y_FD1, Z_FD

ROOT = bpy.data.objects["LHA"]
ZB = 18.8                      # deck slab underside
CUT_S = (ELEV_S_Y - ELEV_HL - 0.05, ELEV_S_Y + ELEV_HL + 0.05)   # starboard elevator cut-out (X 16.4..18)
CUT_P = (ELEV_P_Y - ELEV_HL - 0.05, ELEV_P_Y + ELEV_HL + 0.05)   # port elevator cut-out
XC = ELEV_X0


def deck_outline():
    """CCW plan outline of the flight deck, starting at the starboard stern chamfer."""
    W = FD_HW; r = 1.5; c = 4.0
    pts = [(W - c, Y_FD0), (W, Y_FD0 + c), (W, CUT_S[0]), (XC, CUT_S[0]), (XC, CUT_S[1]), (W, CUT_S[1])]
    for i in range(5):                                       # starboard bow corner
        a = math.radians(0 + 90 * i / 4)
        pts.append((W - r + r * math.cos(a), Y_FD1 - r + r * math.sin(a)))
    for i in range(5):                                       # port bow corner
        a = math.radians(90 + 90 * i / 4)
        pts.append((-W + r + r * math.cos(a), Y_FD1 - r + r * math.sin(a)))
    pts += [(-W, CUT_P[1]), (-XC, CUT_P[1]), (-XC, CUT_P[0]), (-W, CUT_P[0]), (-W, Y_FD0 + c), (-W + c, Y_FD0)]
    return pts


fd = Part("FlightDeck")
o = deck_outline()
fd.rings([[(x, y, ZB) for x, y in o], [(x, y, Z_FD) for x, y in o]], "M_FlightDeck")
fd.build(parent=ROOT)

# rounded edge lip all round the slab (a half-round 0.25 m bead just under the deck line)
lip = Part("FlightDeck_Lip")
for (xa, ya), (xb, yb) in zip(o, o[1:] + o[:1]):
    a = Vector((xa, ya, Z_FD - 0.3)); b = Vector((xb, yb, Z_FD - 0.3))
    d = (b - a)
    if d.length < 0.05:
        continue
    n = Vector((d.y, -d.x, 0)).normalized() * 0.12
    lip.cyl(a + n, b + n, 0.16, "M_Hull", seg=8, cap0=False, cap1=False)
lip.build(parent=ROOT)

# bow round-down fairing under the forward deck edge (quarter round, 1.6 m) with a row of small fittings
rd = Part("Bow_Fairing")
rings = []
for k in range(7):
    a = math.radians(90 * k / 6)
    y = Y_FD1 - 1.6 + 1.6 * math.cos(a) - 0.05
    z = ZB - 1.6 * math.sin(a) + 0.02
    rings.append([(x, y, z) for x in (-FD_HW + 1.6, FD_HW - 1.6)])
for r0, r1 in zip(rings[:-1], rings[1:]):
    rd.face([r0[0], r0[1], r1[1], r1[0]], "M_Hull", smooth=True)
# underside plate behind the fairing and closing end plates
rd.face([(-FD_HW + 1.6, Y_FD1 - 1.65, ZB - 1.58), (FD_HW - 1.6, Y_FD1 - 1.65, ZB - 1.58), (FD_HW - 1.6, Y_FD1 - 1.65, ZB), (-FD_HW + 1.6, Y_FD1 - 1.65, ZB)], "M_Hull")
for x in (-FD_HW + 1.6, FD_HW - 1.6):
    pts = [(x, Y_FD1 - 1.65, ZB)] + [(x, rr[0][1], rr[0][2]) for rr in rings]
    rd.face(pts if x > 0 else list(reversed(pts)), "M_Hull")
rd.build(parent=ROOT)
rf = Part("Bow_Fairing_Fittings")
for k in range(20):
    x = -15.2 + 30.4 * k / 19
    rf.box((x, Y_FD1 - 0.75, ZB - 1.25), (0.35, 0.3, 0.35), "M_Fit", bevel=0.05)
fine(rf.build(parent=ROOT))

# ---- catwalk rails and nets along the deck edges (the soffit top is the catwalk floor, Z ~18.55)
CAT_GAPS = {1: [(ELEV_S_Y - 7.4, ELEV_S_Y + 7.4), (-47.5, 9.5), (-126.5, -104.0), (27.0, 33.5), (45.5, 50.5)],
            -1: [(ELEV_P_Y - 7.4, ELEV_P_Y + 7.4), (-126.5, -117.0), (-98.5, -91.5), (93.4, 98.6)]}


def runs(s, y0=-125.5, y1=120.5):
    out = []; y = y0
    for a, b in sorted(CAT_GAPS[s]):
        if a > y:
            out.append((y, a))
        y = max(y, b)
    out.append((y, y1))
    return [(a, b) for a, b in out if b - a > 2.0]


cr = Part("Catwalk_Rails")
nets = Part("Deck_Nets")
for s in (-1, 1):
    for y0, y1 in runs(s):
        rail(cr, [(s * 19.42, y0, 18.55), (s * 19.42, y1, 18.55)], h=1.05, spacing=2.5)
        for ya, yb in zip(np.arange(y0, y1 - 0.5, 6.0), np.append(np.arange(y0 + 6.0, y1, 6.0), y1)[:len(np.arange(y0, y1 - 0.5, 6.0))]):
            # net panel: from the deck edge (X 18, Z 19.85) out and up 20 deg to X 19.45
            pa = (s * 18.02, ya + 0.1, 19.85); pb = (s * 19.45, ya + 0.1, 20.37)
            pc = (s * 19.45, yb - 0.1, 20.37); pd = (s * 18.02, yb - 0.1, 19.85)
            nets.face([pa, pb, pc, pd] if s > 0 else [pd, pc, pb, pa], "M_Net")
            nets.face([pd, pc, pb, pa] if s > 0 else [pa, pb, pc, pd], "M_Net")
            nets.cyl(pb, pc, 0.03, "M_Fit", seg=4, cap0=False, cap1=False)
            nets.cyl(pa, pb, 0.03, "M_Fit", seg=4, cap0=False, cap1=False)
fine(cr.build(parent=ROOT))
fine(nets.build(parent=ROOT, recalc=False))

# ---- life raft canisters: white capsules in racks of 4 hung outside the catwalk rail (the dotted white line)
lr = Part("LifeRafts")
for s in (-1, 1):
    for y0, y1 in runs(s, -118.0, 100.0):
        for yg in np.arange(y0 + 3.0, y1 - 6.0, 13.0):
            lr.box((s * 19.75, yg + 3.1, 18.25), (0.12, 6.6, 0.12), "M_Fit")
            for k in range(4):
                c = Vector((s * 19.95, yg + 0.8 + 1.6 * k, 18.6))
                lr.lathe([(0.0, -0.72), (0.2, -0.68), (0.29, -0.55), (0.3, -0.3), (0.3, 0.3), (0.29, 0.55), (0.2, 0.68), (0.0, 0.72)],
                         c, "M_Raft", seg=10, axis='Y')
lr.build(parent=ROOT)

# ---- sponsons (spec 4.8)
sp = Part("Sponsons")


def sponson(x0, x1, y0, y1, z, r=1.0, under_to=None, s=1):
    """Platform (plate 0.3 m) with a plated underside sloping back to the shell."""
    poly = round_rect(x0, x1, y0, y1, r)
    sp.rings([[(x, y, z - 0.3) for x, y in poly], [(x, y, z) for x, y in poly]], "M_Hull")
    if under_to is not None:
        xin = x0 if s > 0 else x1
        xo = x1 if s > 0 else x0
        for y in (y0 + 0.4, y1 - 0.4):
            sp.rings([[(xin, y - 0.06, z - 0.3), (xo - s * 0.3, y - 0.06, z - 0.3), (xin, y - 0.06, under_to)],
                      [(xin, y + 0.06, z - 0.3), (xo - s * 0.3, y + 0.06, z - 0.3), (xin, y + 0.06, under_to)]], "M_Hull")
        sp.rings([[(xin, y0 + 0.4, under_to), (xo - s * 0.4, y0 + 0.4, z - 0.32), (xo - s * 0.4, y1 - 0.4, z - 0.32), (xin, y1 - 0.4, under_to)],
                  [(xin - s * 0.05, y0 + 0.4, under_to), (xo - s * 0.45, y0 + 0.4, z - 0.36), (xo - s * 0.45, y1 - 0.4, z - 0.36), (xin - s * 0.05, y1 - 0.4, under_to)]], "M_Hull")


sponson(-22.0, -15.9, -126.0, -117.0, 15.0, r=1.2, under_to=11.0, s=-1)       # Sponson_RAM_Aft (port quarter)
sponson(-23.2, -15.9, -98.5, -91.5, 15.5, r=2.4, under_to=11.5, s=-1)         # Sponson_Dome_P
sponson(15.9, 23.2, 27.0, 33.5, 15.0, r=2.4, s=1)                              # Sponson_Dome_S_1 (tube braced)
sponson(15.9, 21.6, 45.5, 50.5, 16.5, r=1.8, s=1)                              # Sponson_Dome_S_2
sponson(15.9, 19.6, -126.0, -104.0, 15.5, r=0.8, under_to=12.0, s=1)          # Sponson_Quarter_S
sp.build(parent=ROOT)
# open tube bracing under the starboard dome sponsons
tb = Part("Sponson_Bracing")
for (yc, z, xo) in ((30.25, 15.0, 22.6), (48.0, 16.5, 21.0)):
    for dy in (-1.8, 1.8):
        xs = hull_hb(yc + dy, z - 5.0) + 0.05
        tb.cyl((xs, yc + dy, z - 5.0), (xo - 0.6, yc + dy * 0.8, z - 0.35), 0.16, "M_Hull", seg=8)
        tb.cyl((hull_hb(yc + dy, z - 0.6) + 0.05, yc + dy, z - 0.6), (xo - 0.6, yc + dy * 0.8, z - 0.6), 0.12, "M_Hull", seg=8)
fine(tb.build(parent=ROOT))
# sponson rails
srl = Part("Sponson_Rails")
for x0, x1, y0, y1, z in ((-22.0, -15.9, -126.0, -117.0, 15.0), (-23.2, -15.9, -98.5, -91.5, 15.5), (15.9, 23.2, 27.0, 33.5, 15.0),
                          (15.9, 21.6, 45.5, 50.5, 16.5), (15.9, 19.6, -126.0, -104.0, 15.5)):
    s = 1 if x0 > 0 else -1
    xo = (x1 if s > 0 else x0) - s * 0.15
    pts = [(s * 16.3, y0 + 0.15, z), (xo, y0 + 0.15, z), (xo, y1 - 0.15, z), (s * 16.3, y1 - 0.15, z)]
    rail(srl, pts, h=1.05, spacing=1.8)
fine(srl.build(parent=ROOT))
