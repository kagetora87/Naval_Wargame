# LHA hangar bay interior (spec 3.4) and the two working deck-edge elevators (spec 3.5).
# post.py cuts the hangar volume and the side openings out of the hull; this file adds the overhead beams,
# girders, lights, sprinkler mains, wall stiffeners, step bulkhead, props and bridge cranes, and the elevators:
#   Elevator_S > Elevator_S_Slide_Lift (platform, truss, nets, Elevator_S_Attach) travels 9.5 m down (extras lift_m),
#   Elevator_S_Slide_Guard rises out of the deck while the platform is away (window 0-0.08),
#   Elevator_S_Slide_Sill drops into the sill when the platform arrives (window 0.92-1),
#   HangarDoor_S_Slide_Upper / _Lower: weather door leaves, open (in their pockets) at rest, deploy 1 closes.
# ModelRig moves X_Slide_* by extras slide_m (local X), lift_m (local up), fwd_m (local forward), each within its
# window win0..win1 of the group's 0-1 value; group = the name before "_Slide_".
import math
import numpy as np
import bpy
from mathutils import Vector
from lhalib import (Part, empty, fine, rail, round_rect, ELEV_S_Y, ELEV_P_Y, ELEV_HL, ELEV_X0, ELEV_X1, HANGAR, HANGAR_Z,
                    HANGAR_TOP, HIGHBAY_TOP, HIGHBAY_Y, OPEN_HW, OPEN_TOP, Z_FD)

ROOT = bpy.data.objects["LHA"]
X0, X1, Y0, Y1 = HANGAR
TRAVEL = Z_FD - HANGAR_Z


def top_at(y):
    return HIGHBAY_TOP if y < HIGHBAY_Y else HANGAR_TOP


# ---- overhead structure: transverse deep beams every 4 m, fore-aft girders, sprinkler mains, step bulkhead
ov = Part("Hangar_Overhead")
for y in np.arange(Y0 + 2.0, Y1 - 0.5, 4.0):
    zt = top_at(y)
    ov.box((0, y, zt - 0.45), (X1 - X0 - 0.02, 0.3, 0.9), "M_HangarWhite")
    ov.box((0, y, zt - 0.88), (X1 - X0 - 0.02, 0.5, 0.06), "M_HangarWhite")           # bottom flange
for x in (-6.5, 6.5):
    for (ya, yb) in ((Y0 + 0.02, HIGHBAY_Y), (HIGHBAY_Y, Y1 - 0.02)):
        zt = top_at((ya + yb) / 2)
        ov.box((x, (ya + yb) / 2, zt - 0.6), (0.35, yb - ya, 1.2), "M_HangarWhite")
for x in (-3.0, 3.0):
    for (ya, yb) in ((Y0 + 0.02, HIGHBAY_Y), (HIGHBAY_Y, Y1 - 0.02)):
        zt = top_at((ya + yb) / 2)
        ov.cyl((x, ya, zt - 1.1), (x, yb, zt - 1.1), 0.1, "M_Red", seg=8, cap0=False, cap1=False)
# step bulkhead between the normal bay and the high bay (white face), fire-curtain track below it
ov.box((0, HIGHBAY_Y, (HANGAR_TOP - 0.05 + HIGHBAY_TOP) / 2), (X1 - X0 - 0.02, 0.3, HIGHBAY_TOP - HANGAR_TOP + 0.05), "M_HangarWhite")
ov.box((0, HIGHBAY_Y + 0.4, HANGAR_TOP - 0.25), (X1 - X0 - 0.02, 0.35, 0.5), "M_FitDark")
ov.build(parent=ROOT)

# ---- light fittings (emissive), two per bay between beams
lt = Part("Hangar_Lights")
for y in np.arange(Y0 + 4.0, Y1 - 1.0, 4.0):
    zt = top_at(y)
    for x in (-9.5, -3.5, 3.5, 9.5):
        lt.box((x, y, zt - 0.95), (1.2, 0.4, 0.12), "M_Light")
        for dx in (-0.45, 0.45):                         # hanger rods up to the deck overhead
            lt.cyl((x + dx, y, zt - 0.9), (x + dx, y, zt + 0.02), 0.012, "M_FitDark", seg=4, cap0=False, cap1=False)
fine(lt.build(parent=ROOT))

# ---- wall stiffeners, fire stations, ladders on the inboard walls
wl = Part("Hangar_Walls")
for s in (-1, 1):
    for y in np.arange(Y0 + 1.0, Y1, 2.0):
        if (s > 0 and abs(y - ELEV_S_Y) < OPEN_HW + 0.4) or (s < 0 and abs(y - ELEV_P_Y) < OPEN_HW + 0.4):
            continue
        wl.box((s * (X1 - 0.08), y, (HANGAR_Z + top_at(y)) / 2), (0.16, 0.15, top_at(y) - HANGAR_Z - 0.02), "M_HangarWhite")
    for y in (-96.0, -60.0, -30.0, -8.0):
        if (s > 0 and abs(y - ELEV_S_Y) < OPEN_HW + 2) or (s < 0 and abs(y - ELEV_P_Y) < OPEN_HW + 2):
            continue
        wl.box((s * (X1 - 0.25), y, HANGAR_Z + 1.4), (0.5, 0.9, 1.2), "M_Red", bevel=0.05)
# conflagration-station window box high on the starboard wall
wl.box((X1 - 0.6, -30.0, HANGAR_TOP - 1.6), (1.2, 4.0, 1.6), "M_HangarWhite", bevel=0.1)
wl.box((X1 - 1.21, -30.0, HANGAR_TOP - 1.6), (0.02, 3.4, 0.9), "M_Glass")
# end walls' large fire-door outlines (raised frames)
for y, d in ((Y1 - 0.02, -1), (Y0 + 0.02, 1)):
    for x in (-6.0, 6.0):
        wl.box((x, y + d * 0.06, HANGAR_Z + 2.8), (0.25, 0.12, 5.6), "M_FitDark")
    wl.box((0, y + d * 0.06, HANGAR_Z + 5.6), (12.25, 0.12, 0.25), "M_FitDark")
wl.build(parent=ROOT)

# ---- props: four tow tractors and two maintenance stands along the port wall
pr = Part("Hangar_Props")


def tractor(x, y, yaw=0.0):
    pr.box((x, y, HANGAR_Z + 0.55), (1.9, 3.6, 0.6), "M_Yellow", yaw=yaw, bevel=0.12)
    pr.box((x, y - 0.9, HANGAR_Z + 1.05), (1.7, 1.2, 0.5), "M_Yellow", yaw=yaw, bevel=0.15)
    pr.box((x, y + 0.6, HANGAR_Z + 1.3), (1.5, 1.0, 0.9), "M_FitDark", yaw=yaw, bevel=0.08)
    for dx in (-0.95, 0.95):
        for dy in (-1.2, 1.2):
            pr.cyl((x + dx - 0.18, y + dy, HANGAR_Z + 0.42), (x + dx + 0.18, y + dy, HANGAR_Z + 0.42), 0.42, "M_Rubber", seg=14)


for y in (-98.0, -92.0, -40.0, -20.0):
    tractor(-11.0, y)
for y in (-30.0, -14.0):
    pr.box((-11.4, y, HANGAR_Z + 1.2), (1.6, 3.0, 0.15), "M_Yellow")
    for dx in (-0.7, 0.7):
        for dy in (-1.3, 1.3):
            pr.cyl((-11.4 + dx, y + dy, HANGAR_Z), (-11.4 + dx, y + dy, HANGAR_Z + 1.15), 0.06, "M_Yellow", seg=6)
    pr.box((-11.4, y + 1.3, HANGAR_Z + 2.2), (1.6, 0.1, 1.9), "M_Yellow")
fine(pr.build(parent=ROOT))


# ---- overhead bridge cranes in the high bay (yellow twin box girders on wall rails, trolley, hook block)
rl = Part("Hangar_CraneRails")
for s in (-1, 1):
    rl.box((s * (X1 - 0.35), (Y0 + HIGHBAY_Y) / 2, HIGHBAY_TOP - 2.65), (0.5, HIGHBAY_Y - Y0 - 0.1, 0.4), "M_FitDark")
rl.build(parent=ROOT)
for n, yc in ((1, -98.0), (2, -78.0)):
    zc = HIGHBAY_TOP - 2.0
    br = empty("Hangar_Crane_%d" % n, (0, yc, zc), ROOT)
    bridge = empty("Hangar_Crane_%d_Slide_Bridge" % n, (0, yc, zc), br)
    bridge["fwd_m"] = 14.0 if n == 1 else 6.0
    cp = Part("Hangar_Crane_%d_Girders" % n)
    for dy in (-0.9, 0.9):
        cp.box((0, yc + dy, zc), (X1 - X0 - 1.0, 0.5, 0.75), "M_Yellow")
    for s in (-1, 1):
        cp.box((s * (X1 - 0.6), yc, zc), (0.7, 2.6, 0.9), "M_Yellow", bevel=0.08)
    cp.build(parent=bridge, pivot=(0, yc, zc))
    tro = empty("Hangar_Crane_%d_Slide_Trolley" % n, (0, yc, zc), bridge)
    tro["slide_m"] = -8.0 if n == 1 else 8.0
    tp = Part("Hangar_Crane_%d_TrolleyBody" % n)
    tp.box((0, yc, zc + 0.5), (1.8, 2.6, 0.5), "M_Yellow", bevel=0.08)
    tp.cyl((-0.6, yc, zc + 0.15), (0.6, yc, zc + 0.15), 0.35, "M_FitDark", seg=12)
    tp.build(parent=tro, pivot=(0, yc, zc))
    hk = empty("Hangar_Crane_%d_Slide_Hook" % n, (0, yc, zc), tro)
    hk["lift_m"] = -3.0
    hp = Part("Hangar_Crane_%d_HookBlock" % n)
    for dy in (-0.15, 0.15):
        hp.cyl((0, yc + dy, zc - 0.1), (0, yc + dy, zc - 2.0), 0.025, "M_Metal", seg=4)
    hp.box((0, yc, zc - 2.3), (0.45, 0.35, 0.6), "M_Yellow", bevel=0.06)
    hp.lathe([(0.06, 0.0), (0.06, 0.3), (0.0, 0.32)], (0, yc, zc - 2.9), "M_Metal", seg=8)
    hp.build(parent=hk, pivot=(0, yc, zc))


# ================================================================== elevators
def elevator(side, yc):
    s = 1 if side == "S" else -1
    xin, xout = s * ELEV_X0, s * ELEV_X1
    xc = (xin + xout) / 2
    root = empty("Elevator_" + side, (xc, yc, Z_FD), ROOT)
    lift = empty("Elevator_%s_Slide_Lift" % side, (xc, yc, Z_FD), root)
    lift["lift_m"] = -TRAVEL
    # platform: deck plate 0.4 m with chamfered outboard corners
    pl = Part("Elevator_%s_Platform" % side)
    poly = [(min(xin, xout), yc - ELEV_HL), (max(xin, xout), yc - ELEV_HL), (max(xin, xout), yc + ELEV_HL), (min(xin, xout), yc + ELEV_HL)]
    poly = [(x, y) for x, y in poly]
    pl.rings([[(x, y, Z_FD - 0.4) for x, y in poly], [(x, y, Z_FD) for x, y in poly]], "M_Fit", cap1=False)   # grey edges (critic r2)
    pl.face([(x, y, Z_FD) for x, y in poly], "M_LiftDeck")
    # deep welded truss under the plate: six athwartships trusses 3.2 m deep at the hull side, 1.0 m outboard
    for k in range(6):
        y = yc - ELEV_HL + 0.5 + k * (2 * ELEV_HL - 1.0) / 5
        # open welded truss (critic r1: read as a solid wedge): top chord, sloping bottom chord, posts and diagonals
        xt = xin + s * 0.3
        xo = xout - s * 0.2
        pl.box(((xt + xo) / 2, y, Z_FD - 0.55), (abs(xo - xt), 0.35, 0.3), "M_Fit")
        zb = lambda x: Z_FD - 3.6 + 2.2 * (x - xt) / (xo - xt)
        pl.cyl((xt, y, zb(xt)), (xo, y, zb(xo)), 0.14, "M_Fit", seg=6)
        n = 5
        for i in range(n + 1):
            x = xt + (xo - xt) * i / n
            pl.cyl((x, y, zb(x)), (x, y, Z_FD - 0.6), 0.09, "M_Fit", seg=6)
            if i < n:
                x2 = xt + (xo - xt) * (i + 1) / n
                pl.cyl((x, y, zb(x)), (x2, y, Z_FD - 0.6), 0.07, "M_Fit", seg=6)
    for t in (0.06, 0.45, 1.0):                     # fore-aft bottom chords, butted between the end trusses
        x = xin + (xout - s * 0.3 - xin) * t
        zb = Z_FD - 3.6 + (2.2) * t
        pl.box((x, yc, zb + 0.2), (0.35, 2 * ELEV_HL - 1.2, 0.4), "M_Fit")
    # inboard carriage beam with four roller carriages riding the guide rails
    pl.box((xin + s * 0.25, yc, Z_FD - 2.0), (0.5, 2 * ELEV_HL + 0.2, 3.2), "M_Fit")
    for dy in (-1, 1):
        for dz in (-0.9, -3.0):
            pl.box((s * (ELEV_X0 - 0.05), yc + dy * (ELEV_HL + 0.35), Z_FD + dz), (0.7, 0.5, 0.9), "M_FitDark", bevel=0.08)
    pl.build(parent=lift, pivot=(xc, yc, Z_FD))
    # safety nets on the three open sides, frames angled 30 deg up, 1.8 m wide
    nt = Part("Elevator_%s_Nets" % side)
    xn = s * 21.0                                           # fore-aft nets only outboard of the catwalks and soffit
    edges = [((xout, yc - ELEV_HL), (xout, yc + ELEV_HL), (s, 0)), ((xn, yc - ELEV_HL), (xout, yc - ELEV_HL), (0, -1)),
             ((xout, yc + ELEV_HL), (xn, yc + ELEV_HL), (0, 1))]
    for a, b, (nx, ny) in edges:
        o = Vector((nx * 1.8 * math.cos(math.radians(30)), ny * 1.8 * math.cos(math.radians(30)), 1.8 * math.sin(math.radians(30))))
        pa = Vector((a[0], a[1], Z_FD - 0.3)); pb = Vector((b[0], b[1], Z_FD - 0.3))
        q = [pa, pb, pb + o, pa + o]
        nt.face(q, "M_Net")     # one face: alpha materials export double-sided
        nt.cyl(pa + o, pb + o, 0.04, "M_Fit", seg=5)
        for t in (0.0, 0.5, 1.0):
            p = pa.lerp(pb, t)
            nt.cyl(p, p + o, 0.035, "M_Fit", seg=5)
    fine(nt.build(parent=lift, pivot=(xc, yc, Z_FD), recalc=False))
    att = empty("Elevator_%s_Attach" % side, (xc, yc, Z_FD), lift)
    # guide rails on the hull (fixed), flared feet, sheave housings under the deck edge
    gr = Part("Elevator_%s_Guides" % side)
    for dy in (-1, 1):
        y = yc + dy * (ELEV_HL + 0.35)
        gr.box((s * 16.45, y, 12.25), (0.6, 0.6, 13.5), "M_Hull")
        gr.box((s * 16.5, y, 5.75), (0.9, 1.1, 0.5), "M_Hull", bevel=0.12)
        gr.box((s * 16.8, y, 18.5), (1.0, 1.2, 0.8), "M_Fit", bevel=0.1)
    gr.build(parent=ROOT)
    # deck-edge guard rail: sunk in its sockets while the platform is at deck level, rises 1.1 m once it leaves
    gx = s * (ELEV_X0 - 0.25)
    gd = empty("Elevator_%s_Slide_Guard" % side, (gx, yc, Z_FD - 1.13), root)
    gd["lift_m"] = 1.1; gd["win0"] = 0.0; gd["win1"] = 0.08
    gp = Part("Elevator_%s_GuardRail" % side)
    rail(gp, [(gx, yc - ELEV_HL + 0.2, Z_FD - 1.13), (gx, yc + ELEV_HL - 0.2, Z_FD - 1.13)], h=1.1, spacing=1.8, m="M_Yellow")
    fine(gp.build(parent=gd, pivot=(gx, yc, Z_FD - 1.13)))
    # hangar sill rail across the opening: up while the platform is away, drops into the sill when it arrives
    sx = s * 14.7
    sl = empty("Elevator_%s_Slide_Sill" % side, (sx, yc, HANGAR_Z), root)
    sl["lift_m"] = -1.15; sl["win0"] = 0.92; sl["win1"] = 1.0
    sp = Part("Elevator_%s_SillRail" % side)
    rail(sp, [(sx, yc - OPEN_HW + 0.15, HANGAR_Z), (sx, yc + OPEN_HW - 0.15, HANGAR_Z)], h=1.1, spacing=1.6, m="M_Yellow")
    fine(sp.build(parent=sl, pivot=(sx, yc, HANGAR_Z)))
    # weather door leaves in the opening passage: at rest in their pockets (open), deploy 1 closes the opening
    dx = s * 15.4
    hd = empty("HangarDoor_" + side, (dx, yc, HANGAR_Z), ROOT)
    for leaf, h, z_rest, mv in (("Upper", 2.0, OPEN_TOP + 0.05, -2.0), ("Lower", OPEN_TOP - HANGAR_Z - 2.0, HANGAR_Z - (OPEN_TOP - HANGAR_Z - 2.0) - 0.05,
                                                                       OPEN_TOP - HANGAR_Z - 2.0)):
        e = empty("HangarDoor_%s_Slide_%s" % (side, leaf), (dx, yc, z_rest), hd)
        e["lift_m"] = mv
        dp = Part("HangarDoor_%s_%sLeaf" % (side, leaf))
        dp.box((dx, yc, z_rest + h / 2), (0.25, 2 * OPEN_HW + 0.2, h - 0.02), "M_Super")
        for k in range(5):
            dp.box((dx + s * 0.14, yc - OPEN_HW + 0.4 + k * (2 * OPEN_HW - 0.8) / 4, z_rest + h / 2), (0.06, 0.18, h - 0.1), "M_Super")
        dp.build(parent=e, pivot=(dx, yc, z_rest))
    return att


elevator("S", ELEV_S_Y)
elevator("P", ELEV_P_Y)
