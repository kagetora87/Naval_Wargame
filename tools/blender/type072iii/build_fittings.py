# Type 072-III deck fittings (spec 4, 10): forecastle gear (windlasses, capstans, reels, bollards, hawse, forecastle
# break recess and ladders), cargo deck (deck ramp well, cargo hatch, twin jib cranes, mushroom vents, rafts,
# accommodation ladders), boats in gooseneck davits, helideck tubs and drum racks, anchors, rails, ladders, lifebuoys,
# plinths with the weapon sockets (modules made elsewhere), helicopter / boat / effect attach points.
import math
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, fine, root, socket, empty, spot, rail
from shipkit import fittings as F
from type072iiilib import deck_z, hb_de, Z_MAIN, Z_01, Y_STERN, Y_RAISED, Y_FCSL

ROOT = root()
Z02 = 10.6

# ------------------------------------------------------------------ rails
rails = Part("Deck_Rails")
for s in (-1, 1):
    F.lifeline(rails, [(s * (hb_de(y) - 0.12), y, Z_MAIN) for y in np.linspace(Y_RAISED + 0.3, 31.0, 14)])
    F.lifeline(rails, [(s * (hb_de(y) - 0.12), y, deck_z(y)) for y in np.linspace(Y_FCSL + 0.3, 57.5, 12)])
    F.lifeline(rails, [(s * (hb_de(y) - 0.14), y, Z_01) for y in np.linspace(Y_RAISED - 0.2, Y_STERN + 0.5, 22)])
    F.lifeline(rails, [(s * 2.3, 20.2, Z_MAIN), (s * 2.3, 35.6, Z_MAIN)], h=1.0)            # deck ramp well guards
F.lifeline(rails, [(hb_de(Y_STERN) - 0.5, Y_STERN + 0.14, Z_01), (-(hb_de(Y_STERN) - 0.5), Y_STERN + 0.14, Z_01)])
F.lifeline(rails, [(-(hb_de(Y_RAISED) - 0.2), Y_RAISED + 0.15, Z_01), (-2.6, Y_RAISED + 0.15, Z_01)])
F.lifeline(rails, [(2.6, Y_RAISED + 0.15, Z_01), (hb_de(Y_RAISED) - 0.2, Y_RAISED + 0.15, Z_01)])
F.lifeline(rails, [(-4.6, Y_FCSL - 0.15, deck_z(Y_FCSL + 0.1)), (-1.0, Y_FCSL - 0.15, deck_z(Y_FCSL + 0.1))])
F.lifeline(rails, [(1.0, Y_FCSL - 0.15, deck_z(Y_FCSL + 0.1)), (4.6, Y_FCSL - 0.15, deck_z(Y_FCSL + 0.1))])
fine(rails.build(parent=ROOT, recalc=False))

# ------------------------------------------------------------------ forecastle (spec 4.1)
gear = Part("Deck_Gear")
for s in (-1, 1):
    zw = deck_z(51.5)
    gear.box((s * 2.6, 51.5, zw + 0.35), (1.4, 1.6, 0.7), "M_Fit", bevel=0.1)                # windlass bed and gypsy
    gear.cyl((s * 2.6 - 0.75, 51.5, zw + 0.75), (s * 2.6 + 0.75, 51.5, zw + 0.75), 0.42, "M_Black", seg=14)
    gear.cyl((s * 2.6, 51.5, zw + 0.3), (s * 4.0, 46.2, deck_z(46.2) + 0.05), 0.07, "M_Chain", seg=6)   # chain to hawse
    gear.cyl((s * 4.0, 46.2, deck_z(46.2) - 0.05), (s * 4.0, 46.2, deck_z(46.2) + 0.12), 0.32, "M_Black", seg=12)
    zc = deck_z(44.0)
    gear.cyl((s * 1.5, 44.0, zc - 0.02), (s * 1.5, 44.0, zc + 0.8), 0.45, "M_Black", r1=0.38, seg=14)    # capstans
    gear.cyl((s * 1.5, 44.0, zc + 0.8), (s * 1.5, 44.0, zc + 0.92), 0.4, "M_Red", seg=14)
    zr = deck_z(39.5)                                                                          # cable reels
    gear.cyl((s * 3.0 - 0.6, 39.5, zr + 0.7), (s * 3.0 + 0.6, 39.5, zr + 0.7), 0.6, "M_Black", seg=14)
    gear.box((s * 3.0, 39.5, zr + 0.3), (1.4, 0.3, 0.6), "M_Fit")
    for y, x in ((55.5, 3.2), (44.5, 5.6)):
        F.bollard(gear, (s * x, y, deck_z(y)), yaw=0)
    for y in (34.0, 22.0, 4.0):
        F.bollard(gear, (s * 7.2, y, Z_MAIN))
gear.box((-3.2, 48.6, deck_z(48.6) + 0.25), (2.5, 0.5, 0.5), "M_Timber")                       # plank stack
gear.box((0, Y_FCSL - 0.02, Z_MAIN + 1.0), (7.0, 0.06, 2.0), "M_GalleryWall")                 # forecastle break recess face
fine(gear.build(parent=ROOT))
anc = Part("Anchors")
for s in (-1, 1):
    y = 45.2
    F.anchor(anc, (s * (hb_de(y) - 0.05), y, 4.0), Vector((s, 0, 0)), 14)
F.anchor(anc, (-5.6, Y_STERN - 0.25, 0.6), Vector((0, -1, 0)), 3)                              # stern kedge anchor
anc.build(parent=ROOT)

plinth = Part("Gun_Plinths")
SOCK = [("Gun37_Fwd", 0.0, 47.4, deck_z(47.4)), ("Gun37_P", -4.6, -7.3, Z_01), ("Gun37_S", 4.6, -7.3, Z_01)]
for nm, x, y, z in SOCK:
    plinth.cyl((x, y, z - 0.05), (x, y, z + 0.35), 1.5, "M_Super", seg=28, cap1=False)
    plinth.lathe([(1.5, 0.0), (1.2, 0.0), (0.0, 0.0)], (x, y, z + 0.35), "M_Deck", seg=28, caps=False)
    for k in range(16):
        a = 2 * math.pi * k / 16
        plinth.cyl((x + 1.3 * math.cos(a), y + 1.3 * math.sin(a), z + 0.34), (x + 1.3 * math.cos(a), y + 1.3 * math.sin(a), z + 0.39),
                   0.05, "M_Metal", seg=6)
plinth.build(parent=ROOT)
for nm, x, y, z in SOCK:
    socket(nm, (x, y, z + 0.35), "type76_37", 0, ROOT, preview=False)

# ------------------------------------------------------------------ cargo deck (spec 4.2)
cg = Part("Cargo_Deck")
cg.box((0, 28.0, Z_MAIN + 0.03), (4.6, 16.0, 0.06), "M_DeckTop")                              # deck ramp plate (raised, static)
for y in (20.0, 36.0):
    cg.box((0, y, Z_MAIN + 0.05), (4.7, 0.12, 0.1), "M_Black")
for sx in (-1, 1):
    cg.box((sx * 2.33, 28.0, Z_MAIN + 0.05), (0.12, 16.0, 0.1), "M_Black")
cg.box((0, 5.0, Z_MAIN + 0.1), (5.0, 8.0, 0.2), "M_DeckTop")                                    # cargo hatch, 4 panels
for k in range(1, 4):
    cg.box((0, 1.0 + 2.0 * k, Z_MAIN + 0.21), (5.0, 0.06, 0.03), "M_Black")
for s in (-1, 1):                                                                              # mushroom vents
    for x, y, r, h in ((3.6, 33.0, 0.8, 1.7), (5.6, 12.0, 0.45, 1.2)):
        cg.cyl((s * x, y, Z_MAIN - 0.02), (s * x, y, Z_MAIN + h - 0.3), r * 0.5, "M_Fit", seg=12)
        cg.lathe([(r, Z_MAIN + h - 0.45), (r, Z_MAIN + h - 0.1), (r * 0.6, Z_MAIN + h), (0.0, Z_MAIN + h + 0.03)], (s * x, y, 0),
                 "M_White", seg=16)
fine(cg.build(parent=ROOT))
rf = Part("Rafts")
for s in (-1, 1):
    for y in (30.0, 14.0):
        for dx in (0.0, 0.8):
            F.raft(rf, s * (7.4 - dx), y, Z_MAIN)
    for y in (-23.0, -20.5, -18.0):
        F.raft(rf, s * 7.6, y, Z_01)
fine(rf.build(parent=ROOT))
acc = Part("Accommodation_Ladders")
for s in (-1, 1):
    acc.box((s * 8.32, 13.0, Z_MAIN + 0.5), (0.25, 8.0, 0.55), "M_Fit")
    for k in range(10):
        acc.box((s * 8.32, 9.4 + 0.8 * k, Z_MAIN + 0.5), (0.3, 0.06, 0.6), "M_Metal")
fine(acc.build(parent=ROOT))

# twin jib cranes (spec 4.2): post on a pedestal, box jib stowed forward 12 deg inboard on a crutch, luffing ram, hook
cr = Part("Cranes")
for s in (-1, 1):
    px, py = s * 4.6, -3.0
    cr.box((px, py, Z_MAIN + 0.4), (1.6, 1.6, 0.8), "M_Fit", bevel=0.1)
    cr.cyl((px, py, Z_MAIN + 0.8), (px, py, 8.6), 0.45, "M_Fit", seg=14)
    cr.cyl((px, py, 8.6), (px, py, 9.0), 0.55, "M_Fit", seg=14)
    yaw = math.radians(12) * s
    d = Vector((-math.sin(yaw), math.cos(yaw), 0))
    root_ = Vector((px, py, 8.75)); tip = root_ + d * 9.0
    jr = [root_ + Vector((0, 0, z)) + d.cross(Vector((0, 0, 1))) * x for x, z in ((-0.3, -0.3), (0.3, -0.3), (0.3, 0.3), (-0.3, 0.3))]
    jt = [tip + Vector((0, 0, z)) + d.cross(Vector((0, 0, 1))) * x for x, z in ((-0.18, -0.18), (0.18, -0.18), (0.18, 0.18), (-0.18, 0.18))]
    cr.rings([jr, jt], "M_Fit")
    cr.cyl(root_ + d * 1.2 + Vector((0, 0, -0.3)), Vector((px, py, Z_MAIN + 1.6)) + d * 0.3, 0.12, "M_Metal", seg=8)   # luffing ram
    cr.cyl(tip - d * 0.4 + Vector((0, 0, -0.2)), tip - d * 0.4 + Vector((0, 0, -1.4)), 0.015, "M_Wire", seg=4)
    cr.box(tip - d * 0.4 + Vector((0, 0, -1.55)), (0.25, 0.25, 0.3), "M_Yellow")
    cr.cyl(Vector((tip.x, tip.y, Z_MAIN)) - d * 0.8, tip - d * 0.8 + Vector((0, 0, -0.2)), 0.1, "M_Fit", seg=8)   # crutch post
cr.build(parent=ROOT)

# ------------------------------------------------------------------ boats in gooseneck davits (spec 4.3)
bt = Part("Boats")
for s in (-1, 1):
    cx, cy, ck = s * 6.0, -30.0, 9.0
    rings = []
    for k in range(9):                                                                         # landing-craft type boat
        t = k / 8
        y = cy - 5.5 + 11.0 * t
        hw = 1.3 if t < 0.85 else 1.3 - (t - 0.85) * 2.0
        zb = ck + (0.0 if t < 0.85 else (t - 0.85) * 4.0)
        rings.append([(cx - hw * 0.8, y, zb), (cx + hw * 0.8, y, zb), (cx + hw, y, ck + 1.4), (cx - hw, y, ck + 1.4)])
    bt.rings(rings, "M_BoatHull")
    bt.box((cx, cy - 3.6, ck + 1.6), (1.8, 2.2, 0.8), "M_Fit")                                  # coxswain shelter
    for y in (-33.5, -26.5):
        a = Vector((s * 7.6, y, Z_01)); b = Vector((s * 8.0, y, 11.2)); c = Vector((s * 6.4, y, 12.0))
        bt.cyl(a, b, 0.16, "M_Fit", seg=10); bt.cyl(b, c, 0.14, "M_Fit", seg=10)
        bt.cyl(c, Vector((s * 6.0, y, ck + 1.5)), 0.012, "M_Wire", seg=4)
        bt.cyl(Vector((s * 8.1, y, Z_MAIN + 0.4)), Vector((s * 8.1, y, Z_01 - 0.3)), 0.09, "M_Fit", seg=8)   # davit rails on the hull
bt.build(parent=ROOT)
for nm, s in (("P", -1), ("S", 1)):
    empty("Davit_" + nm, (s * 6.0, -30.0, 12.0), ROOT)
    empty("Boat_" + nm, (s * 6.0, -30.0, 9.0), ROOT)
    empty("Boat_Water_" + nm, (s * 10.5, -30.0, 0.0), ROOT)

# ------------------------------------------------------------------ helideck corners: tubs with drum covers, drum racks
hd = Part("Helideck_Gear")
for s in (-1, 1):
    hd.cyl((s * 5.6, -39.5, Z_01), (s * 5.6, -39.5, Z_01 + 0.6), 1.0, "M_Fit", seg=16)
    hd.cyl((s * 5.6, -39.5, Z_01 + 0.6), (s * 5.6, -39.5, Z_01 + 1.3), 0.8, "M_White", seg=16)
    for k in range(4):
        hd.cyl((s * 6.9, -41.5 + k * 0.7, Z_01), (s * 6.9, -41.5 + k * 0.7, Z_01 + 0.9), 0.29, "M_Yellow", seg=10)
fine(hd.build(parent=ROOT))

bu = Part("Lifebuoys")
for s in (-1, 1):
    for y in (-50.0, -20.0):
        F.lifebuoy(bu, (s * (hb_de(y) - 0.14), y, Z_01 + 0.6), Vector((s, 0, 0)))
    F.lifebuoy(bu, (s * 5.5, -14.0, Z02 + 0.6), Vector((s, 0, 0)))
    F.lifebuoy(bu, (s * 3.9, Y_FCSL - 0.2, deck_z(Y_FCSL + 0.1) - 0.9), Vector((0, -1, 0)))
fine(bu.build(parent=ROOT))

lad = Part("Ladders")
for s in (-1, 1):
    F.stair(lad, (s * 2.2, Y_RAISED + 3.0, Z_MAIN), (s * 2.2, Y_RAISED + 0.2, Z_01))            # cargo deck to gun deck
    F.stair(lad, (s * 4.4, Y_FCSL - 2.4, Z_MAIN), (s * 4.4, Y_FCSL - 0.1, deck_z(Y_FCSL + 0.1)))  # up to the forecastle
    F.stair(lad, (s * 2.6, -39.4, Z_01), (s * 2.6, -36.9, Z02))                                 # helideck to aft house roof
fine(lad.build(parent=ROOT, recalc=False))

# ------------------------------------------------------------------ attach points
spot("Helipad", 0, -50.0, Z_01, 0.0)
empty("Wake_Bow", (0, 53.25, 0.0), ROOT)
empty("Wake_Stern", (0, Y_STERN, 0.0), ROOT)
empty("Flag_Jack", (0, 58.8, 10.6), ROOT)
jk = Part("Jackstaff")
jz = deck_z(58.8)
for a in (0, 120, 240):
    r = math.radians(a)
    jk.cyl((0.5 * math.cos(r), 58.8 + 0.5 * math.sin(r), jz), (0, 58.8, jz + 1.4), 0.03, "M_Fit", seg=4)
jk.cyl((0, 58.8, jz + 1.3), (0, 58.8, jz + 2.6), 0.04, "M_Fit", seg=6)
fine(jk.build(parent=ROOT))
