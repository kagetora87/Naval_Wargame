# T-AOE-6 fittings (spec 4, 6, 7, 8): UNREP kingposts with sliding padeyes, fuelling rigs with inclined stair girders,
# hinged outriggers, saddles and stowed hose bights, 4 cargo booms (train/luff rigs), radomes, lattice foremast with
# turning nav radars, pole mainmast with ensign, RHIBs on slewing davits, liferafts, forecastle gear and anchors,
# rails, flight deck nets and VERTREP / UNREP attach points, empty weapon sockets.
import math, sys, os
import numpy as np
import bpy
from mathutils import Vector, Matrix
from tolib import (Part, empty, ROOTNAME, hb_de, hull_hb, shell_z, deck_z, fcsle_z, rail, fine, plate, sq, round_rect, rotm,
                   cover, under, spot, lane, FD_Z, UN_Z, BR_Z, Y_STERN, transom_y)
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "mounts"))
from mountlib import socket

ROOT = bpy.data.objects[ROOTNAME]
V = Vector
PX = 12.0                    # post centre |x|


# ================================================================== kingposts (spec 4.2)
def post(name, s, y, top, girder=False, platform=True):
    """Box-section kingpost 2.2 x 2.2 on the UNREP deck with a padeye track on the outboard face, a bracket
    platform, and a railed top platform."""
    x = s * PX
    P = Part(name)
    P.box((x, y, (UN_Z - 0.1 + top) / 2), (2.2, 2.2, top - UN_Z + 0.1), "M_Super", bevel=0.2)
    for dy in (-0.3, 0.3):                                                    # padeye track: two raised guide rails
        P.box((x + s * 1.14, y + dy, 18.5), (0.12, 0.14, 13.0), "M_Metal", bevel=0.03)
    P.box((x + s * 1.11, y, 18.5), (0.04, 0.46, 13.0), "M_Fit")
    for z in (12.2, 24.8):
        P.box((x + s * 1.2, y, z), (0.3, 0.9, 0.25), "M_Fit", bevel=0.05)      # track end stops
    P.box((x, y + 1.6, 16.0), (1.5, 1.0, 0.2), "M_Super")                     # bracket platform on the fore side
    P.box((x, y + 1.6, 15.4), (0.2, 1.0, 1.0), "M_Super")
    P.box((x, y, 17.3), (2.3, 2.3, 0.6), "M_Yellow", bevel=0.2)              # yellow band
    P.box((x, y, 19.1), (2.3, 2.3, 0.2), "M_Red", bevel=0.2)                # red line
    P.box((x, y, top + 0.1), (3.0, 3.0, 0.2), "M_Super")                      # top platform
    P.box((x, y, UN_Z + 0.45), (2.0, 1.8, 0.9), "M_Fit", bevel=0.08)          # winch box at the post foot (outboard)
    P.build(parent=ROOT)
    R = Part(name + "_Rails")
    h = 1.5
    rail(R, [(x - h, y - h, top + 0.2), (x + h, y - h, top + 0.2), (x + h, y + h, top + 0.2), (x - h, y + h, top + 0.2),
             (x - h, y - h + 0.6, top + 0.2)], h=1.0, spacing=1.0)
    R.cyl((x - s * 0.6, y + 1.5, top + 1.2), (x + s * 0.6, y + 1.5, top + 1.2), 0.05, "M_Fit", seg=6)     # floodlight bar
    for k in (-0.4, 0.0, 0.4):
        R.box((x + s * k, y + 1.55, top + 1.05), (0.3, 0.2, 0.25), "M_Fit")
    for z in np.arange(UN_Z + 0.4, top, 0.35):                                # ladder rungs on the inboard face
        R.cyl((x - s * 1.15, y - 0.25, z), (x - s * 1.15, y + 0.25, z), 0.02, "M_Fit", seg=4)
    for dy in (-0.27, 0.27):
        R.cyl((x - s * 1.15, y + dy, UN_Z), (x - s * 1.15, y + dy, top), 0.03, "M_Fit", seg=4)
    fine(R.build(parent=ROOT))
    return x


def padeye(name, s, y, unrep=None):
    """Sliding padeye carriage riding the track (KP_n_Slide_1, lift 12 m); attach empties ride with it."""
    x = s * (PX + 1.25)
    e = empty(name + "_Slide_1", (x, y, 12.5), ROOT)
    e["lift_m"] = 12.0
    e["rate"] = 0.15
    p = Part(name + "_Padeye")
    p.box((x, y, 12.5), (0.6, 0.8, 1.0), "M_Metal", bevel=0.08)
    p.lathe([(0.25, -0.06), (0.25, 0.06), (0.12, 0.06), (0.12, -0.06)], (x + s * 0.33, y, 12.5), "M_Metal", seg=12, axis='Y', yaw=90,
            caps=False)
    p.build(parent=e, pivot=(x, y, 12.5))
    if unrep:
        empty("Unrep_%s_Span" % unrep, (x + s * 0.7, y, 12.5), e, rot=rotm(yaw=90 * s))
    return e


def radome(name, x, y, z):
    R = Part(name)
    R.lathe([(0.0, z), (0.55, z), (0.55, z + 1.2), (0.0, z + 1.2)], (x, y, 0), "M_Fit", seg=16)
    R.dome((x, y, z + 1.2), 1.2, 1.3, "M_Radome", seg=24, rings=7, skirt=0.4)
    R.build(parent=ROOT)


# fuelling rig: post + inclined stair girder from the spine roof edge to the post head, hinged outrigger with saddles,
# stowed hose bights hanging from fixed saddles on the post
def girder(G, s, y, z0=17.5, x0=4.5, top=26.0):
    a = V((s * x0, y, z0)); b = V((s * (PX - 1.1), y, top - 1.0))
    d = b - a; L = d.length; u = d.normalized()
    side = V((0, 1, 0)); nrm = u.cross(side) * (1 if s > 0 else -1)
    if nrm.z < 0:
        nrm = -nrm
    for dy in (-0.65, 0.65):                                                # two stringers
        c = (a + b) / 2 + V((0, dy, 0))
        G.rings([[a + V((0, dy - 0.08, -0.3)), a + V((0, dy + 0.08, -0.3)), a + V((0, dy + 0.08, 0.25)), a + V((0, dy - 0.08, 0.25))],
                 [b + V((0, dy - 0.08, -0.3)), b + V((0, dy + 0.08, -0.3)), b + V((0, dy + 0.08, 0.25)), b + V((0, dy - 0.08, 0.25))]],
                "M_Super")
    n = int(L / 0.35)
    for k in range(1, n):                                                    # stair treads
        c = a.lerp(b, k / n)
        G.box(c, (0.32, 1.15, 0.04), "M_Grating")
    return a, b


def rails_on(Rp, a, b, dy=0.65, h=1.0):
    for d in (-dy, dy):
        rail(Rp, [a + V((0, d, 0.25)), b + V((0, d, 0.25))], h=h, spacing=1.4)


def hose_bights(H, s, y, z_top, n=4, drop=None, x=None):
    """Stowed hose: n hanging loops (catenary bights) between saddles along the post outboard of the track."""
    x = s * (PX + 1.75) if x is None else x
    pts = []
    ys = [y - 1.5 + 3.0 * k / n for k in range(n + 1)]
    for k in range(n):
        ya, yb = ys[k], ys[k + 1]
        dz = (drop or 9.0) * (0.75 + 0.25 * ((k * 7) % 3) / 2)
        seg = []
        for j in range(13):
            t = j / 12
            zz = z_top - dz * (1 - (2 * t - 1) ** 2) ** 0.9
            seg.append(V((x + s * 0.35 * math.sin(math.pi * t), ya + (yb - ya) * t, zz)))
        pts += seg if not pts else seg[1:]
    H.tube(pts, 0.17, "M_Hose", seg=10)
    for yy in ys:                                                            # saddles on brackets off the post face
        H.box((x, yy, z_top + 0.12), (0.5, 0.5, 0.22), "M_Metal", bevel=0.05)
        H.box((x - s * 0.45, yy, z_top + 0.12), (0.5, 0.12, 0.12), "M_Metal")


def fuel_rig(name, unrep, s, ys, radome_on=True):
    """Fuel STREAM station: one or two posts sharing a head girder, inclined stair girder(s), outrigger(s)."""
    top = 27.0
    for y in ys:
        post(name + ("" if len(ys) == 1 else ("_A" if y == ys[0] else "_B")), s, y, top)
    G = Part(name + "_Girder"); Rg = Part(name + "_GirderRails")
    for y in ys:
        a, b = girder(G, s, y)
        rails_on(Rg, a, b)
    if len(ys) == 2:                                                         # head girder joining the two posts
        G.box((s * PX, sum(ys) / 2, top - 0.6), (1.2, abs(ys[0] - ys[1]) - 2.0, 1.2), "M_Super", bevel=0.1)
    G.build(parent=ROOT); fine(Rg.build(parent=ROOT))
    Hs = Part(name + "_Hoses")
    for k, y in enumerate(ys):
        hose_bights(Hs, s, y, 22.2, n=3, drop=7.6 - 1.2 * k)
    Hs.build(parent=ROOT)
    if radome_on:
        radome(name + "_Radome", s * PX, ys[0], top + 0.2)
    # telescoping outrigger per post (STREAM-style hose boom): hinged at the post head outboard face, 0 = upright along
    # the post, rig 0..0.55 swings it 85 deg outboard, 0.55..1 runs the inner section 6 m out of the outer one; a hose
    # trolley with the hose drop and probe hangs from the tip on its own pivot, turned back by the same angle so it
    # always hangs plumb. Rigged: arm reaches ~11 m past the ship side with the probe hanging at the end.
    for k, y in enumerate(ys):
        hp = V((s * (PX + 1.9), y, 23.0))
        sfx = "" if k == 0 else "B"
        OUT, IN_, TRAV = 7.0, 6.3, 6.0
        cv = cover(name + "_Cover_%d" % (k + 1), hp, 90, 85.0 * s, rate=0.12, win0=0.0, win1=0.55)
        HB = Part(name + "_Hinge%s" % ("" if k == 0 else "B"))
        for dy in (-0.72, 0.72):
            HB.box((s * (PX + 1.45), y + dy, 23.0), (1.1, 0.14, 0.9), "M_Super", bevel=0.04)
        HB.build(parent=ROOT)
        A = Part(name + "_Arm%s" % sfx)                                         # outer box section with stiffener bands
        A.box(hp + V((0, 0, OUT / 2)), (0.8, 0.8, OUT), "M_Super", bevel=0.08)
        for zz in (1.6, 3.4, 5.2):
            A.box(hp + V((0, 0, zz)), (0.86, 0.86, 0.14), "M_Super", bevel=0.03)
        A.box(hp + V((0, 0, OUT - 0.35)), (0.9, 0.9, 0.2), "M_Yellow", bevel=0.03)
        A.cyl(hp + V((0, -0.6, 0)), hp + V((0, 0.6, 0)), 0.3, "M_Metal", seg=12)   # hinge pin
        for zz in (2.5, 4.6):                                                  # hose saddles riding on the outboard face
            A.box(hp + V((s * 0.5, 0, zz)), (0.2, 0.9, 0.35), "M_Metal", bevel=0.04)
        under(A.build(pivot=hp), cv)
        sl = under(empty(name + "_Slide_%d" % (k + 1), hp, ROOT), cv)          # inner section telescopes along the arm
        sl["lift_m"] = TRAV; sl["win0"] = 0.55; sl["win1"] = 1.0
        I = Part(name + "_ArmIn%s" % sfx)
        I.box(hp + V((0, 0, OUT - IN_ / 2 + 0.25)), (0.56, 0.56, IN_), "M_Fit", bevel=0.05)
        I.box(hp + V((0, 0, OUT + 0.3)), (0.7, 0.7, 0.3), "M_Metal", bevel=0.05)   # head block
        under(I.build(pivot=hp), sl)
        tip = hp + V((0, 0, OUT + 0.3))
        tr = cover(name + "_Cover_%d" % (k + 3), tip, 90, -85.0 * s, win0=0.0, win1=0.55)
        under(tr, sl)
        T = Part(name + "_Trolley%s" % sfx)                                    # plumb: block, hose drop, probe
        o = tip + V((s * 1.0, 0, 0))
        T.cyl(tip + V((s * 0.3, 0, 0)), o + V((s * 0.15, 0, 0)), 0.09, "M_Metal", seg=8)
        T.box(o + V((0, 0, -0.35)), (0.45, 0.7, 0.6), "M_Metal", bevel=0.06)
        T.lathe([(0.0, -0.3), (0.28, -0.3), (0.28, 0.3), (0.0, 0.3)], o + V((0, 0, -0.35)), "M_Fit", seg=14, axis='Y', caps=True)
        pts = [o + V((s * 0.05 * math.sin(math.pi * t), 0.25 * math.sin(2 * math.pi * t), -0.7 - 2.6 * t)) for t in np.linspace(0, 1, 9)]
        T.tube(pts, 0.16, "M_Hose", seg=10)
        pb = o + V((0, 0, -3.3))
        T.lathe([(0.0, 0.0), (0.24, 0.0), (0.24, -0.3), (0.34, -0.35), (0.34, -0.9), (0.2, -1.2), (0.12, -1.6), (0.0, -1.75)],
                pb, "M_Yellow", seg=14)                                        # probe body, nose down
        T.lathe([(0.35, -0.45), (0.35, -0.75), (0.0, -0.75)], pb, "M_Black", seg=14, caps=False)
        under(T.build(pivot=tip), tr)
        tag = unrep if k == 0 else unrep + "B"
        under(empty("Unrep_%s_Span" % tag, o + V((0, 0, 0.1)), ROOT, rot=rotm(yaw=90 * s)), tr)
        under(empty("Unrep_%s_Hose" % tag, pb - V((0, 0, 1.75)), ROOT, rot=rotm(yaw=90 * s)), tr)


for s in (1, -1):
    sn = lambda odd: str(odd if s > 0 else odd + 1)
    fuel_rig("Rig_" + sn(1), sn(1), s, [48.0])
    fuel_rig("Rig_" + sn(5), sn(5), s, [-8.0, -16.0])
    post("KP_" + sn(3), s, 30.0, 27.0)
    padeye("KP_" + sn(3), s, 30.0, unrep=sn(3))
    empty("Unrep_%s_Load" % sn(3), (s * 14.0, 30.0, UN_Z), ROOT)
    post("KP_" + sn(3) + "B", s, 12.0, 25.0)
    padeye("KP_" + sn(3) + "B", s, 12.0, unrep=sn(3) + "B")
    post("KP_" + sn(7), s, -39.0, 26.0)
    padeye("KP_" + sn(7), s, -39.0, unrep=sn(7))
    Hs = Part("KP_%s_Hoses" % sn(3))                                        # cargo station: highline wire coils (reels) at the foot
    Hs.lathe([(0.0, -0.9), (0.9, -0.9), (0.9, -0.75), (0.6, -0.75), (0.6, 0.75), (0.9, 0.75), (0.9, 0.9), (0.0, 0.9)],
             (s * 9.9, 30.0, UN_Z + 1.2), "M_Metal", seg=16, axis='Y', caps=True)
    Hs.lathe([(0.62, -0.74), (0.85, -0.74), (0.85, 0.74), (0.62, 0.74)], (s * 9.9, 30.0, UN_Z + 1.2), "M_Wire", seg=16, axis='Y', caps=False)
    for dy in (-0.95, 0.95):
        Hs.box((s * 9.9, 30.0 + dy, UN_Z + 0.6), (1.8, 0.12, 1.2), "M_Fit")
    Hs.build(parent=ROOT)
    for yy in (-12.0, 30.0 - 4.5):                                          # control cabs on the shoulders
        C = Part("Cab_%s_%d" % ("S" if s > 0 else "P", int(yy)))
        C.box((s * 8.2, yy, 13.0 + 1.1), (1.6, 1.6, 2.2), "M_Fit", bevel=0.08)
        C.box((s * 8.2, yy, 15.25), (1.9, 1.9, 0.1), "M_Fit")
        C.build(parent=ROOT)
    spot("Unrep_Lane_" + ("S" if s > 0 else "P"), s * 56.0, 0.0, 0.0)


# ================================================================== fuel / water pipe runs on the shoulder roofs (critic 2)
PR = Part("Pipe_Runs")
for s in (1, -1):
    for k, (xo, r) in enumerate(((5.25, 0.16), (5.7, 0.16), (6.15, 0.11))):
        PR.cyl((s * xo, -19.0, 13.0 + 0.45), (s * xo, 49.0, 13.0 + 0.45), r, "M_Fit" if k < 2 else "M_Metal", seg=12)
    for y in np.arange(-18.0, 49.0, 3.0):                                       # pipe stools
        PR.box((s * 5.7, y, 13.0 + 0.2), (1.4, 0.2, 0.4), "M_Metal")
    for y in (48.0, -8.0, -16.0):                                                # risers to the fuel rig girders
        PR.cyl((s * 5.25, y + 0.9, 13.45), (s * 5.25, y + 0.9, 17.2), 0.14, "M_Fit", seg=10)
    for y in (40.0, 20.0, 0.0):                                                  # valve wheels
        PR.lathe([(0.0, -0.03), (0.3, -0.03), (0.3, 0.03), (0.0, 0.03)], (s * 5.25, y, 13.75), "M_Red", seg=12, axis='Y')
PR.build(parent=ROOT)


# ================================================================== cargo booms (spec 4.3): Boom_X_Train / Boom_X_Elev
def boom(nm, s, gx, gy, gz, length, yaw, elev0, crutch=None):
    g = V((s * gx, gy, gz))
    tr = empty(nm + "_Train", g, ROOT, rot=rotm(yaw=yaw))
    T = Part(nm + "_Gooseneck")
    T.cyl(g + V((0, 0, -0.5)), g + V((0, 0, 0.2)), 0.35, "M_Metal", seg=12)
    pd = -1 if yaw == 0 else 1                                                # gooseneck bracket back to the post face
    T.box(g + V((0, pd * 0.35, -0.6)), (0.8, 0.75, 0.3), "M_Super", bevel=0.05)
    T.box(g + V((0, pd * 0.35, 0.3)), (0.8, 0.75, 0.25), "M_Super", bevel=0.05)
    for k in (-1, 1):
        T.box(g + V((k * 0.3, 0, 0.35)), (0.08, 0.6, 0.6), "M_Metal")
    under(T.build(pivot=g), tr)
    el = under(empty(nm + "_Elev", g + V((0, 0, 0.35)), ROOT, rot=rotm(yaw=yaw)), tr)
    R = rotm(yaw=yaw, pitch=elev0)
    B = Part(nm + "_Boom")
    o = g + V((0, 0, 0.35))
    B.cyl(o - R @ V((0, 0.3, 0)), o + R @ V((0, length * 0.55, 0)), 0.3, "M_Fit", r1=0.3, seg=14)
    B.cyl(o + R @ V((0, length * 0.55, 0)), o + R @ V((0, length, 0)), 0.3, "M_Fit", r1=0.2, seg=14, cap0=False)
    B.cyl(o - R @ V((0.32, 0, 0)), o + R @ V((0.32, 0, 0)), 0.12, "M_Metal", seg=10)               # heel pin
    h = o + R @ V((0, length, 0))
    B.box(h, (0.5, 0.5, 0.5), "M_Metal", yaw=yaw, pitch=elev0, bevel=0.08)                       # head block
    B.cyl(h, h - V((0, 0, 1.6)), 0.03, "M_Wire", seg=4)                                          # cargo whip
    B.lathe([(0.0, -0.2), (0.15, -0.15), (0.12, 0.0), (0.0, 0.05)], h - V((0, 0, 1.65)), "M_Yellow", seg=8)   # hook block
    under(B.build(pivot=o), el)
    under(empty(nm + "_Hook", h - V((0, 0, 1.9)), ROOT), el)
    if crutch:
        C = Part(nm + "_Crutch")
        cx, cy, cz, zb = crutch
        C.box((s * cx, cy, (zb + cz - 0.3) / 2), (0.3, 0.3, cz - 0.3 - zb), "M_Super")
        C.box((s * cx, cy, cz - 0.3), (0.9, 0.3, 0.2), "M_Super")
        for k in (-1, 1):
            C.box((s * cx + k * 0.4, cy, cz - 0.05), (0.1, 0.3, 0.5), "M_Super")
        C.build(parent=ROOT)
    return tr, el


for s, tag in ((1, "S"), (-1, "P")):
    # forward booms stowed forward at 34 deg, heads resting on a crutch beside KP_3/4
    boom("Boom_F" + tag, s, PX, 13.65, 12.0, 17.0, 0, 34.0)
    boom("Boom_A" + tag, s, PX, -40.65, 14.0, 14.0, 180, 0.0, crutch=(PX, -54.4, 14.05, UN_Z))

# ================================================================== masts (spec 7)
FM = Part("Foremast")
MY, MZ0, MZ1 = 56.0, 25.5, 37.5
legs = []
for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
    a = V((sx * 2.5, MY + sy * 2.5, MZ0)); b = V((sx * 1.0, MY + sy * 1.0, MZ1))
    FM.cyl(a, b, 0.17, "M_Fit", r1=0.13, seg=8)
    legs.append((a, b))
tiers = [0.0, 0.27, 0.52, 0.76, 1.0]
for i in range(4):
    for j in range(4):
        a0, b0 = legs[j]; a1, b1 = legs[(j + 1) % 4]
        p0 = a0.lerp(b0, tiers[i]); p1 = a1.lerp(b1, tiers[i + 1]); q0 = a1.lerp(b1, tiers[i]); q1 = a0.lerp(b0, tiers[i + 1])
        FM.cyl(p0, p1, 0.07, "M_Fit", seg=5); FM.cyl(q0, q1, 0.07, "M_Fit", seg=5)
        FM.cyl(p0, q0, 0.08, "M_Fit", seg=5)
FM.box((0, MY, MZ1), (3.4, 3.4, 0.2), "M_Fit")                               # top platform
FM.box((0, MY + 1.5, 35.4), (2.6, 2.0, 0.15), "M_Fit")                       # lower radar platform
FM.cyl((0, MY, MZ1), (0, MY, 43.0), 0.15, "M_Fit", r1=0.06, seg=8)
for a in (0, 90):                                                            # cross yard (the "star")
    R = rotm(yaw=a + 45)
    FM.cyl(V((0, MY, 40.0)) - R @ V((0, 3.0, 0)), V((0, MY, 40.0)) + R @ V((0, 3.0, 0)), 0.07, "M_Fit", seg=6)
FM.build(parent=ROOT)
FR = Part("Foremast_Rails")
rail(FR, [(-1.7, MY - 1.7, MZ1 + 0.1), (1.7, MY - 1.7, MZ1 + 0.1), (1.7, MY + 1.7, MZ1 + 0.1), (-1.7, MY + 1.7, MZ1 + 0.1),
          (-1.7, MY - 1.1, MZ1 + 0.1)], h=1.0, spacing=0.9)
fine(FR.build(parent=ROOT))


def nav_radar(nm, c, L):
    e = empty(nm, c, ROOT)
    TU = Part(nm + "_Pedestal")
    TU.box(V(c) - V((0, 0, 0.35)), (0.7, 0.9, 0.7), "M_Fit", bevel=0.06)
    TU.build(parent=ROOT)
    r = empty(nm + "_Rot", c, e)
    A = Part(nm + "_Array")
    A.box(V(c) + V((0, 0, 0.25)), (L, 0.28, 0.35), "M_Fit", bevel=0.08)
    A.box(V(c) + V((0, 0.15, 0.25)), (L - 0.1, 0.04, 0.22), "M_FitDark")
    A.cyl(V(c), V(c) + V((0, 0, 0.1)), 0.18, "M_Metal", seg=10)
    A.build(parent=r, pivot=c)


nav_radar("NavRadar_1", (0, MY, MZ1 + 1.2), 3.6)
nav_radar("NavRadar_2", (0, MY + 1.6, 35.9), 2.4)

MM = Part("Mainmast")
MMY = -28.6
MM.cyl((0, MMY, 19.9), (0, MMY, 40.0), 0.45, "M_Fit", r1=0.28, seg=12)
MM.cyl((0, MMY, 40.0), (0, MMY, 46.0), 0.28, "M_Fit", r1=0.08, seg=10, cap0=False)
MM.cyl((-3.0, MMY, 40.0), (3.0, MMY, 40.0), 0.08, "M_Fit", seg=6)           # yard
for z, w in ((30.0, 1.6), (35.0, 1.2)):                                       # small platforms / brackets
    MM.box((0, MMY, z), (w, w, 0.12), "M_Fit")
MM.cyl((0, MMY, 46.0), (0, MMY, 46.3), 0.12, "M_Light", seg=8)
MM.build(parent=ROOT)
FG = Part("Ensign_Gaff")
FG.cyl((0, MMY - 0.3, 39.0), (0, MMY - 3.2, 41.0), 0.06, "M_Fit", seg=6)
FG.build(parent=ROOT)
FL = Part("Flag")
pts = [(0.0, MMY - 3.2 + 0.0)] + [(0.18 * math.sin(k * 0.9), MMY - 3.2 - 2.9 * k / 8) for k in range(1, 9)]
FL.rings([[V((x, y, 39.35)) for x, y in pts], [V((x, y, 40.95)) for x, y in pts]], "M_Flag", closed=False)
FL.build(parent=ROOT)

# whip antennas, jackstaff, ensign staff
WA = Part("Whips")
for x in (-9.0, 9.0):
    WA.cyl((x, -62.0, 19.95), (x, -62.0, 30.0), 0.05, "M_Fit", r1=0.015, seg=5)
    WA.cyl((x, -62.0, 19.95), (x, -62.0, 20.4), 0.15, "M_Fit", seg=8)
WA.cyl((0, 66.0, 28.3), (0, 66.0, 34.3), 0.04, "M_Fit", r1=0.012, seg=5)
WA.cyl((0, 113.6, fcsle_z(113.6) - 0.05), (0, 113.6, fcsle_z(113.6) + 6.4), 0.06, "M_Fit", r1=0.03, seg=6)
WA.cyl((0, -114.0, FD_Z - 0.05), (0, -114.0, FD_Z + 2.5), 0.05, "M_Fit", r1=0.03, seg=6)
fine(WA.build(parent=ROOT))

# ================================================================== rescue boats between the double fuel rig posts (spec 7, moved:
# the spec's Y -10 / X 12.9 boat sat inside the Rig_5/6 posts); slewing davit by the bulwark, stowed over the boat
for s, tag in ((1, "S"), (-1, "P")):
    bc = V((s * 12.3, -12.0, UN_Z + 1.25))
    CR = Part("Boat_Cradle_" + tag)
    for yy in (-14.0, -10.0):
        CR.box((bc.x, yy, UN_Z + 0.45), (2.0, 0.3, 0.9), "M_Fit")
    CR.build(parent=ROOT)
    B = Part("RHIB_" + tag)
    rings = []
    for k in range(9):
        t = k / 8; yy = bc.y - 2.75 + 5.5 * t
        w = 1.1 * (1 - max(0.0, t - 0.65) ** 1.4 * 2.2)
        zb = bc.z - 0.5 + 0.25 * max(0.0, t - 0.7) * 3
        rings.append([(bc.x - w * 0.5, yy, zb), (bc.x + w * 0.5, yy, zb), (bc.x + w, yy, bc.z), (bc.x + w, yy, bc.z + 0.2),
                      (bc.x - w, yy, bc.z + 0.2), (bc.x - w, yy, bc.z)])
    B.rings(rings, "M_Fit", smooth=True)
    tube = [V((bc.x + 0.92 * math.cos(a), bc.y + 2.6 * math.sin(a) - 0.15, bc.z + 0.3)) for a in np.linspace(0, 2 * math.pi, 25)]
    B.tube(tube, 0.24, "M_Rubber", seg=10)
    B.box(bc + V((0, -0.5, 0.6)), (0.8, 0.9, 0.8), "M_Fit", bevel=0.1)         # console
    B.build(parent=ROOT)
    base = V((s * 14.9, -12.0, UN_Z))
    PD = Part("Davit_" + tag + "_Pedestal")
    PD.cyl(base, base + V((0, 0, 2.4)), 0.4, "M_Fit", seg=14)
    PD.build(parent=ROOT)
    tr = empty("Davit_" + tag + "_Train", base + V((0, 0, 2.4)), ROOT)
    D = Part("Davit_" + tag + "_Arm")
    pts = [base + V((0, 0, 2.4)), base + V((0, 0, 3.8)), base + V((-s * 0.7, 0, 4.6)), base + V((-s * 2.6, 0, 4.8))]
    D.tube(pts, 0.2, "M_Fit", seg=10)
    D.cyl(base + V((0, 0, 2.4)), base + V((0, 0, 2.7)), 0.32, "M_Fit", seg=12)
    D.cyl(pts[-1], pts[-1] - V((0, 0, 1.6)), 0.03, "M_Wire", seg=4)
    D.build(parent=tr, pivot=base + V((0, 0, 2.4)))

# ================================================================== liferafts (spec 7)
LR = Part("Liferafts")
def raft(x, y, z, yaw=0):
    LR.lathe([(0.0, -0.65), (0.25, -0.6), (0.3, -0.45), (0.3, 0.45), (0.25, 0.6), (0.0, 0.65)], (x, y, z), "M_White", seg=12, axis='Y', yaw=yaw)
    LR.box((x, y, z - 0.33), (0.5, 1.1, 0.08), "M_Fit")
for s in (-1, 1):
    for k in range(2):
        for j in range(2):
            raft(s * (15.0 - 0.7 * j), 48.6 + 1.5 * k, 16.5 + 0.7 + 0.0, 0)
    for k in range(2):
        raft(s * 12.6, 81.5 - 1.6 * k, 17.0 + 0.4, 0)
    for k in range(2):
        raft(s * 15.3, -84.0 + 1.5 * k, 15.0 + 0.4, 0)
LR.build(parent=ROOT)

# ================================================================== forecastle gear and anchors
FC = Part("Fcsle_Gear")
for x in (-2.6, 2.6):
    for y in (99.0, 95.0):
        z0 = fcsle_z(y)
        FC.lathe([(0.0, z0), (0.75, z0), (0.75, z0 + 0.3), (0.5, z0 + 0.45), (0.45, z0 + 0.9), (0.6, z0 + 1.05), (0.6, z0 + 1.15),
                  (0.0, z0 + 1.15)], (x, y, 0), "M_Metal", seg=20)
    FC.box((x, 97.0, fcsle_z(97.0) + 0.5), (1.2, 2.0, 1.0), "M_Fit", bevel=0.1)          # windlass gear case
for s in (-1, 1):
    for y in (92.0, 103.0):
        z0 = fcsle_z(y)
        for dy in (-0.45, 0.45):
            FC.lathe([(0.0, z0), (0.3, z0), (0.3, z0 + 0.7), (0.38, z0 + 0.75), (0.38, z0 + 0.82), (0.0, z0 + 0.82)],
                     (s * 6.0, y + dy, 0), "M_Metal", seg=12)
        FC.box((s * 6.0, y, z0 + 0.06), (0.9, 1.6, 0.12), "M_Metal")
    # chain from the windlass to the hawse pipe
    a = V((s * 2.6, 99.0, fcsle_z(99.0) + 0.35)); b = V((s * 4.6, 102.0, fcsle_z(102.0) + 0.1))
    FC.cyl(a, b, 0.14, "M_Chain", seg=6)
    FC.lathe([(0.45, -0.1), (0.45, 0.15), (0.3, 0.15), (0.3, -0.1)], (s * 4.6, 102.0, fcsle_z(102.0)), "M_Metal", seg=14, caps=False)
FC.cyl((-3.0, 105.0, fcsle_z(105.0)), (-3.0, 105.0, fcsle_z(105.0) + 1.1), 0.25, "M_Fit", seg=12)     # cowl vent
FC.lathe([(0.25, 0.0), (0.42, 0.3), (0.42, 0.55), (0.0, 0.6)], (-3.0, 105.0, fcsle_z(105.0) + 1.1), "M_Fit", seg=12, pitch=70)
FC.build(parent=ROOT)
AN = Part("Anchors")
for s in (-1, 1):
    y, z = 100.0, 8.5
    xh = hull_hb(y, z)
    ny = (hull_hb(y + 0.5, z) - hull_hb(y - 0.5, z))
    n = V((s, -ny * s, 0.0)).normalized() if s > 0 else V((s, ny, 0)).normalized()
    plate(AN, (s * (xh - 0.05), y, z), n, round_rect(-1.4, 1.4, -1.6, 1.6, 0.6, 3), 0.12, "M_HullDark")       # recessed pocket
    c = V((s * (xh + 0.18), y, z - 0.35))                                  # stockless anchor (critic 1): shank, crown, 2 flukes
    t = s * 0.0
    AN.rings([[c + V((dx, dy, 0.0)) for dx, dy in ((-0.17, -0.2), (0.17, -0.2), (0.17, 0.2), (-0.17, 0.2))],
              [c + V((dx, dy, 2.0)) for dx, dy in ((-0.12, -0.14), (0.12, -0.14), (0.12, 0.14), (-0.12, 0.14))]], "M_Black")
    AN.box(c + V((0, 0, -0.05)), (0.42, 1.3, 0.42), "M_Black", bevel=0.14)                              # crown
    for sy in (-1, 1):
        b0 = [c + V((dx, sy * 0.45 + dy, -0.15)) for dx, dy in ((-0.17, -0.3), (0.17, -0.3), (0.17, 0.3), (-0.17, 0.3))]
        b1 = [c + V((dx * 0.5, sy * 0.95 + dy * 0.35, 1.15)) for dx, dy in ((-0.17, -0.3), (0.17, -0.3), (0.17, 0.3), (-0.17, 0.3))]
        AN.rings([b0, b1], "M_Black")
    ring = [c + V((0, 0.22 * math.cos(a), 2.25 + 0.22 * math.sin(a))) for a in np.linspace(0, 2 * math.pi, 13)]
    AN.tube(ring, 0.06, "M_Black", seg=6)                                                               # shackle
    AN.lathe([(0.55, 0.0), (0.55, 0.25), (0.42, 0.25), (0.42, 0.0)], V((s * (hull_hb(y, z + 2.25) - 0.1), y, z + 2.25)), "M_Metal", seg=16,
             axis='Y', yaw=90, caps=False)                                                              # hawse lip
AN.build(parent=ROOT)

# ================================================================== rails (spec 7: 3-bar rails on decks and roofs)
RL = Part("Rails")
def rrect(x0, x1, y0, y1, z, gaps=()):
    rail(RL, [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z), (x0, y0, z)], h=1.1, spacing=1.6)
rail(RL, [(-16.2, 50.2, 25.5), (-16.2, 73.8, 25.5), (-11.0, 77.4, 25.5), (11.0, 77.4, 25.5), (16.2, 73.8, 25.5), (16.2, 50.2, 25.5),
          (-16.2, 50.2, 25.5)], h=1.1, spacing=1.6)                                   # bridge roof
rrect(-5.4, 5.4, 60.1, 70.0, 28.3)                                                  # pilot-house top
for s in (-1, 1):
    rail(RL, [(s * 4.35, -19.8, 17.5), (s * 4.35, 49.8, 17.5)], h=1.1, spacing=1.8)  # spine roof edges
    rail(RL, [(s * 9.35, -19.6, 13.0), (s * 9.35, 49.5, 13.0)], h=1.1, spacing=1.8)  # shoulders
    rail(RL, [(s * 15.9, 52.0, 19.5), (s * 15.9, 75.0, 19.5)], h=1.1, spacing=1.6)   # level-2 galleries
    rail(RL, [(s * 16.2, -85.8, 15.0), (s * 16.2, -62.2, 15.0), (s * 10.1, -62.2, 15.0)], h=1.1, spacing=1.6)   # wing decks
    rail(RL, [(s * 10.8, -65.9, 20.0), (s * 10.8, -20.5, 20.0)], h=1.1, spacing=1.8)  # aft house roof edges
rail(RL, [(-9.9, -84.9, 18.5), (9.9, -84.9, 18.5)], h=1.1, spacing=1.6)              # hangar roof aft edge
rail(RL, [(-4.9, 87.9, 17.0), (4.9, 87.9, 17.0)], h=1.1, spacing=1.6)                # forward house
fine(RL.build(parent=ROOT))

# ================================================================== flight deck: safety nets (fine), VERTREP gear, attach points
NT = Part("Deck_Nets")
for s in (-1, 1):
    pts = [(s * (hb_de(y) - 0.05), y) for y in np.linspace(-113.0, -87.0, 9)]
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        NT.face([(x0, y0, FD_Z - 0.2), (x1, y1, FD_Z - 0.2), (x1 + s * 1.5, y1, FD_Z - 0.05), (x0 + s * 1.5, y0, FD_Z - 0.05)], "M_Net")
    for x, y in pts:
        NT.cyl((x, y, FD_Z - 0.2), (x + s * 1.5, y, FD_Z - 0.05), 0.05, "M_Fit", seg=6)
    NT.tube([V((x + s * 1.5, y, FD_Z - 0.05)) for x, y in pts], 0.06, "M_Fit", seg=6)         # outer frame rail
    NT.tube([V((x, y, FD_Z - 0.22)) for x, y in pts], 0.07, "M_Fit", seg=6)                   # hinge bar
xs = np.linspace(-11.5, 11.5, 10)
for x0, x1 in zip(xs[:-1], xs[1:]):
    y0, y1 = transom_y(FD_Z) + 0.05, transom_y(FD_Z) + 0.05
    NT.face([(x1, y1, FD_Z - 0.2), (x0, y0, FD_Z - 0.2), (x0, y0 - 1.5, FD_Z - 0.05), (x1, y1 - 1.5, FD_Z - 0.05)], "M_Net")
    NT.cyl((x0, y0, FD_Z - 0.2), (x0, y0 - 1.5, FD_Z - 0.05), 0.05, "M_Fit", seg=6)
yt = transom_y(FD_Z) + 0.05
NT.cyl((-11.5, yt - 1.5, FD_Z - 0.05), (11.5, yt - 1.5, FD_Z - 0.05), 0.06, "M_Fit", seg=6)
NT.cyl((11.5, yt, FD_Z - 0.2), (11.5, yt - 1.5, FD_Z - 0.05), 0.05, "M_Fit", seg=6)
fine(NT.build(parent=ROOT))
PL = Part("Vertrep_Pallets")                                                    # staged cargo (netted pallets) forward row
for k, x in enumerate((-9.0, -5.5, 5.5, 9.0)):
    PL.box((x, -89.5, FD_Z + 0.08), (1.2, 1.0, 0.16), "M_Wood")
    PL.box((x, -89.5, FD_Z + 0.16 + 0.6), (1.15, 0.95, 1.2), "M_Cargo", bevel=0.1)
fine(PL.build(parent=ROOT))
FDL = Part("Deck_Lights")
for x in (-6.0, 6.0):
    FDL.box((x, -85.15, 17.95), (0.7, 0.3, 0.5), "M_Fit", bevel=0.04)                    # lamp housing on the fascia
    FDL.box((x, -85.31, 17.95), (0.5, 0.03, 0.3), "M_Light")                              # lens
    FDL.box((x, -85.25, 18.23), (0.8, 0.45, 0.06), "M_Fit")                               # hood
fine(FDL.build(parent=ROOT))

spot("Spot_1", 0.0, -100.0, FD_Z)
empty("Vertrep_Hover", (0.0, -103.0, FD_Z + 18.0), ROOT)
spot("Vertrep_Pickup", 0.0, -106.0, FD_Z)
for k, x in enumerate((-9.0, -5.5, -2.0, 2.0, 5.5, 9.0)):
    spot("Vertrep_Stage_%d" % (k + 1), x, -90.0, FD_Z)
for s, tag in ((-1, "P"), (1, "S")):
    for k, y in enumerate((-92.0, -96.0, -100.0)):
        spot("Vertrep_Stage_%s_%d" % (tag, k + 1), s * 13.0, y, FD_Z)
    lane("Lane_Hangar_" + tag, [(s * 4.7, -76.5, FD_Z), (s * 4.7, -90.0, FD_Z), (0.0, -100.0, FD_Z)])
    spot("Approach_" + tag, s * 40.0, -160.0, 30.0)
spot("Park_FD_S", 9.5, -93.0, FD_Z, yaw=-20)

# ================================================================== mooring deck interior behind the stern openings (dark room)
MI = Part("Mooring_Interior")
za, zb = 8.4, FD_Z - 0.05
ya, yb = -113.0, -88.0
xa = hb_de(-100.0) - 1.4
v = [(-xa, ya, za), (xa, ya, za), (xa, yb, za), (-xa, yb, za), (-xa, ya, zb), (xa, ya, zb), (xa, yb, zb), (-xa, yb, zb)]
for f in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
    MI.face([v[i] for i in reversed(f)], "M_Interior")
MI.build(parent=ROOT, recalc=False)

# ================================================================== weapon sockets (spec 8): empty unless the navy fit is wanted
for nm, pos, kind, yaw in (("NSSM_Fwd", (0, 85.5, 17.0), "essm", 0), ("CIWS_Fwd", (0, 74.5, 25.5), "ciws", 0),
                           ("CIWS_Aft", (5.5, -80.0, 18.5), "ciws", 180),
                           ("Decoy_FS", (14.5, 53.0, 25.5), "", 45), ("Decoy_FP", (-14.5, 53.0, 25.5), "", -45),
                           ("Decoy_AS", (9.5, -63.0, 20.0), "", 135), ("Decoy_AP", (-9.5, -63.0, 20.0), "", -135)):
    sk = socket(nm, pos, "", yaw, ROOT, preview=False)
    sk["navy_kind"] = kind or "mk36_srboc"
