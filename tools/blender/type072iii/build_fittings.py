# Type 072-III deck fittings (spec 4, 10): forecastle gear (windlasses, capstans, reels, bollards, hawse, forecastle
# break recess and ladders), cargo deck (deck ramp well, cargo hatch, twin jib cranes, mushroom vents, rafts,
# accommodation ladders), boats in gooseneck davits, helideck tubs and drum racks, anchors, rails, ladders, lifebuoys,
# plinths with the weapon sockets (modules made elsewhere), helicopter / boat / effect attach points.
import math
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, fine, root, socket, empty, spot, rail
from shipkit import fittings as F
from type072iiilib import H, deck_z, hb_de, Z_MAIN, Z_01, Y_STERN, Y_RAISED, Y_FCSL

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


def chain(part, a, b, link=0.36, w=0.13):
    """Stud-link anchor cable a -> b: alternating flat and upright bevelled links (r1 critic: a tube read as a rod)."""
    a, b = Vector(a), Vector(b)
    d = (b - a); L = d.length; d.normalize()
    yaw = math.degrees(math.atan2(d.x, d.y)); pitch = math.degrees(math.asin(max(-1.0, min(1.0, d.z))))
    for k in range(int(L / (link * 0.78))):
        c = a + d * (k + 0.5) * link * 0.78
        roll = 90.0 if k % 2 else 0.0
        part.box(c, (w, link, w * 0.38), "M_Chain", yaw=yaw, pitch=pitch, roll=roll, bevel=0.03)


for s in (-1, 1):
    zw = deck_z(51.5)
    gx = s * 2.6
    # anchor windlass (r1 critic K5): bedplate, gear case with domed cover, gypsy wheel with whelps, brake band,
    # warping end outboard
    gear.box((gx, 51.5, zw + 0.08), (2.2, 1.9, 0.16), "M_Fit", bevel=0.04)
    gear.box((gx - s * 0.55, 51.5, zw + 0.55), (0.8, 1.3, 0.8), "M_Fit", bevel=0.12)
    gear.lathe([(0.55, 0.0), (0.55, 0.25), (0.35, 0.45), (0.0, 0.5)], (gx - s * 0.55, 51.5, zw + 0.95), "M_Fit", seg=16)
    gear.lathe([(0.25, -0.3), (0.52, -0.3), (0.52, -0.24), (0.42, -0.2), (0.42, 0.2), (0.52, 0.24), (0.52, 0.3), (0.25, 0.3)],
               (gx + s * 0.25, 51.5, zw + 0.75), "M_Black", seg=20, axis='Y', yaw=90)
    for k in range(5):                                         # whelps on the gypsy
        t = 2 * math.pi * k / 5
        gear.box((gx + s * 0.25, 51.5 + 0.44 * math.cos(t), zw + 0.75 + 0.44 * math.sin(t)), (0.3, 0.1, 0.1), "M_Black",
                 pitch=math.degrees(t))
    gear.lathe([(0.13, -0.08), (0.5, -0.08), (0.5, 0.08), (0.13, 0.08)], (gx + s * 0.62, 51.5, zw + 0.75), "M_Red", seg=20,
               axis='Y', yaw=90)                                                          # brake drum on the shaft
    gear.lathe([(0.12, 0.0), (0.34, 0.05), (0.26, 0.2), (0.26, 0.45), (0.36, 0.52), (0.0, 0.55)],
               (gx + s * 0.68, 51.5, zw + 0.75), "M_Black", seg=16, axis='Y', yaw=-90 * s)         # warping drum
    gear.cyl((gx + s * 0.25, 51.5, zw + 0.25), (gx + s * 0.25, 51.5, zw + 0.75), 0.18, "M_Fit", seg=10)   # gypsy pedestal
    gear.cyl((gx - s * 0.2, 51.5, zw + 0.75), (gx + s * 0.85, 51.5, zw + 0.75), 0.13, "M_Metal", seg=12)  # main shaft
    chain(gear, (gx + s * 0.25, 51.5 - 0.48, zw + 0.75), (s * 3.9, 46.6, deck_z(46.6) + 0.1))        # to the hawse pipe
    gear.cyl((s * 4.0, 46.2, deck_z(46.2) - 0.05), (s * 4.0, 46.2, deck_z(46.2) + 0.12), 0.34, "M_Black", seg=14)
    gear.lathe([(0.34, 0.12), (0.4, 0.14), (0.0, 0.16)], (s * 4.0, 46.2, deck_z(46.2)), "M_Black", seg=14)
    chain(gear, (gx + s * 0.25, 51.5 + 0.48, zw + 0.75), (gx + s * 0.25, 52.4, zw + 0.02))         # down the spurling pipe
    gear.cyl((gx + s * 0.25, 52.4, zw - 0.02), (gx + s * 0.25, 52.4, zw + 0.1), 0.24, "M_Black", seg=12)
    # warping capstans: waisted barrel with whelp ribs, cap and base flange, dark grey (no red top)
    zc = deck_z(44.0)
    gear.lathe([(0.55, 0.0), (0.55, 0.08), (0.4, 0.14), (0.32, 0.45), (0.36, 0.7), (0.44, 0.78), (0.44, 0.86), (0.2, 0.92),
                (0.0, 0.94)], (s * 1.5, 44.0, zc - 0.01), "M_Black", seg=18)
    for k in range(8):
        t = 2 * math.pi * k / 8
        gear.box((s * 1.5 + 0.34 * math.cos(t), 44.0 + 0.34 * math.sin(t), zc + 0.45), (0.06, 0.06, 0.55), "M_Black",
                 yaw=math.degrees(t))
    # mooring rope reels: flanged drum on two A-frame stands, rope wound on (tan)
    zr = deck_z(39.5)
    rx = s * 3.0
    gear.lathe([(0.3, -0.6), (0.62, -0.6), (0.62, -0.55), (0.3, -0.55)], (rx, 39.5, zr + 0.75), "M_Fit", seg=18, axis='Y', yaw=90)
    gear.lathe([(0.3, 0.55), (0.62, 0.55), (0.62, 0.6), (0.3, 0.6)], (rx, 39.5, zr + 0.75), "M_Fit", seg=18, axis='Y', yaw=90)
    gear.lathe([(0.5, -0.55), (0.53, -0.45), (0.53, 0.45), (0.5, 0.55)], (rx, 39.5, zr + 0.75), "M_Rope", seg=18, axis='Y', yaw=90,
               caps=False)
    gear.cyl((rx - 0.7, 39.5, zr + 0.75), (rx + 0.7, 39.5, zr + 0.75), 0.08, "M_Metal", seg=8)
    for dx in (-0.66, 0.66):
        for dy in (-0.35, 0.35):
            gear.cyl((rx + dx, 39.5 + dy, zr), (rx + dx, 39.5, zr + 0.78), 0.05, "M_Fit", seg=6)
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

# twin jib cranes (spec 4.2; r1 critic K5: box posts read as primitives): tapered round post on a flanged pedestal,
# slewing head, tapered hexagonal-section jib stowed forward 12 deg inboard on a crutch, luffing ram with rod,
# tip sheave, wire and hook block
cr = Part("Cranes")
for s in (-1, 1):
    px, py = s * 4.6, -3.0
    cr.lathe([(0.95, 0.0), (0.95, 0.12), (0.62, 0.2), (0.55, 0.55)], (px, py, Z_MAIN - 0.02), "M_Fit", seg=20)
    cr.lathe([(0.55, 0.55), (0.42, 8.3 - Z_MAIN), (0.5, 8.4 - Z_MAIN), (0.5, 8.5 - Z_MAIN)], (px, py, Z_MAIN), "M_Fit", seg=20,
             caps=False)
    cr.box((px, py - 0.1, 8.85), (1.3, 1.6, 0.8), "M_Fit", bevel=0.25)                             # slewing head
    cr.box((px, py - 0.82, 8.85), (0.9, 0.3, 0.6), "M_FitDark", bevel=0.1)                         # drive housing
    yaw = math.radians(12) * s
    d = Vector((-math.sin(yaw), math.cos(yaw), 0)); side = d.cross(Vector((0, 0, 1)))
    root_ = Vector((px, py, 8.95)) + d * 0.4; tip = root_ + d * 9.0 + Vector((0, 0, 0.3))

    def hexsec(c, w, h):
        return [c + side * (x * w) + Vector((0, 0, z * h)) for x, z in ((-0.5, -0.5), (0.5, -0.5), (0.62, 0.0), (0.5, 0.5),
                                                                       (-0.5, 0.5), (-0.62, 0.0))]
    cr.rings([hexsec(root_, 0.62, 0.7), hexsec(root_ + (tip - root_) * 0.5, 0.48, 0.52), hexsec(tip, 0.34, 0.36)], "M_Fit")
    cr.lathe([(0.0, -0.08), (0.34, -0.08), (0.34, 0.08), (0.0, 0.08)], tip + d * 0.1, "M_Metal", seg=16, axis='Y',
             yaw=math.degrees(-yaw) + 90)                                                         # tip sheave
    base = Vector((px, py, Z_MAIN + 1.4)) + d * 0.5; top = root_ + d * 2.6 + Vector((0, 0, -0.3))
    cr.cyl(base, base + (top - base) * 0.55, 0.16, "M_Fit", seg=12)                                # luffing ram barrel
    cr.cyl(base + (top - base) * 0.5, top, 0.08, "M_Metal", seg=10)                                # ram rod
    cr.box(base - Vector((0, 0, 0.25)), (0.5, 0.5, 0.5), "M_Fit", bevel=0.08)                     # ram foot lug
    cr.cyl(tip + d * 0.1 + Vector((0, 0, -0.35)), tip + d * 0.1 + Vector((0, 0, -1.5)), 0.015, "M_Wire", seg=4)
    hb_ = tip + d * 0.1 + Vector((0, 0, -1.7))
    cr.box(hb_, (0.3, 0.22, 0.4), "M_Yellow", bevel=0.06)                                          # hook block
    cr.lathe([(0.04, 0.0), (0.04, -0.15), (0.12, -0.25), (0.14, -0.33), (0.0, -0.36)], hb_ - Vector((0, 0, 0.2)), "M_Black", seg=10)
    cb = Vector((tip.x, tip.y, Z_MAIN)) - d * 0.8                                                  # crutch: post + cradle
    cr.cyl(cb, cb + Vector((0, 0, tip.z - Z_MAIN - 0.33)), 0.1, "M_Fit", seg=10)
    cr.box(cb + Vector((0, 0, tip.z - Z_MAIN - 0.28)), (0.7, 0.25, 0.12), "M_Fit")
cr.build(parent=ROOT)

# ------------------------------------------------------------------ boats in gravity davits (spec 4.3; r1 critic K6)
# Landing-craft type boats (refs 009, 003): round-bilge hull, red below the boot line, grey topsides, open well with a
# coaming, bow ramp, coxswain shelter aft with windows; curved davit arms (tube along an arc) with falls.
bt = Part("Boats")
L_B, B_B = 11.0, 2.6


def boat_sec(cx, y, t, ck, z0, z1, M=8):
    """Section ring of the boat between heights z0..z1 at station t (0 stern): the half profile (keel, round bilge,
    flared topside) resampled to M points by arc length so every ring has the same count, mirrored port/starboard."""
    hw = B_B / 2 * (1.0 if t < 0.72 else max(0.5, math.cos((t - 0.72) / 0.28 * math.pi / 2) ** 0.6))
    kz = ck + (((t - 0.7) / 0.3) ** 2 * 0.9 if t > 0.7 else 0.0) + (0.25 * (1 - t / 0.12) if t < 0.12 else 0.0)
    prof = [(hw * math.sin(math.pi / 2 * k / 24), kz + (1 - math.cos(math.pi / 2 * k / 24)) * min(0.75, ck + 1.5 - kz))
            for k in range(25)]
    prof.append((hw * 1.02, ck + 1.6))
    z0 = max(z0, prof[0][1]); z1 = max(min(z1, prof[-1][1]), z0 + 0.002)   # forefoot above the boot line: thin sliver
    pts = [_interp(prof, z0)] + [p for p in prof if z0 < p[1] < z1] + [_interp(prof, z1)]
    cum = [0.0]
    for p, q in zip(pts[:-1], pts[1:]):
        cum.append(cum[-1] + math.hypot(q[0] - p[0], q[1] - p[1]))
    out = []
    for k in range(M):
        u = cum[-1] * k / (M - 1)
        i = max(0, min(len(cum) - 2, next((j for j in range(len(cum) - 1) if cum[j + 1] >= u), len(cum) - 2)))
        f = (u - cum[i]) / max(1e-9, cum[i + 1] - cum[i])
        out.append((pts[i][0] + (pts[i + 1][0] - pts[i][0]) * f, pts[i][1] + (pts[i + 1][1] - pts[i][1]) * f))
    return [(cx - x, y, z) for x, z in reversed(out)] + [(cx + x, y, z) for x, z in out[1:]]


def _interp(pts, z):
    for (x0, z0), (x1, z1) in zip(pts[:-1], pts[1:]):
        if z0 <= z <= z1 and z1 > z0:
            u = (z - z0) / (z1 - z0)
            return (x0 + (x1 - x0) * u, z)
    return pts[0] if z <= pts[0][1] else pts[-1]


for s in (-1, 1):
    cx, cy, ck = s * 6.0, -31.0, 9.0                            # premerge: clear of the 02 house corner
    zs = ck + 0.55                                              # boot line: red below, grey above
    lo, hi = [], []
    for k in range(13):
        t = k / 12
        y = cy - L_B / 2 + L_B * t
        lo.append(boat_sec(cx, y, t, ck, -99, zs)); hi.append(boat_sec(cx, y, t, ck, zs, ck + 1.6))
    bt.rings(lo, "M_BoatBottom", smooth=True)
    bt.rings(hi, "M_BoatHull", cap0=True, cap1=True, smooth=True)
    gz = ck + 1.6
    # open well: dark floor plate and a coaming round it (forward two thirds)
    bt.box((cx, cy + 0.9, gz + 0.02), (B_B - 0.5, 6.4, 0.04), "M_DeckTop")
    for sx in (-1, 1):
        bt.box((cx + sx * (B_B / 2 - 0.18), cy + 0.9, gz + 0.32), (0.14, 6.6, 0.6), "M_BoatHull")
    bt.box((cx, cy - 2.4, gz + 0.32), (B_B - 0.2, 0.14, 0.6), "M_BoatHull")
    bt.box((cx, cy + L_B / 2 - 0.55, gz + 0.55), (B_B * 0.8, 0.22, 1.2), "M_BoatHull", pitch=-12)   # bow ramp, raised
    bt.cyl((cx - 0.9, cy + L_B / 2 - 0.75, gz + 0.02), (cx + 0.9, cy + L_B / 2 - 0.75, gz + 0.02), 0.08, "M_Metal", seg=8)
    # coxswain shelter with a raked windscreen, engine hatch
    bt.box((cx, cy - 3.6, gz + 0.65), (1.9, 1.8, 1.3), "M_BoatHull", bevel=0.18)
    bt.box((cx, cy - 2.69, gz + 0.95), (1.5, 0.04, 0.45), "M_Glass", pitch=-15)
    for sx in (-1, 1):
        bt.box((cx + sx * 0.96, cy - 3.4, gz + 0.95), (0.04, 0.8, 0.4), "M_Glass")
    bt.box((cx, cy - 4.9, gz + 0.12), (1.6, 0.9, 0.24), "M_FitDark", bevel=0.06)
    # gravity davit arms: curved tube rising outboard of the boat, pivoting at the 01 deck edge
    for y in (-34.6, -27.4):
        arc = []
        for k in range(10):
            a = math.pi * 0.55 * k / 9
            arc.append(Vector((s * (7.7 - 1.7 * math.sin(a)), y, Z_01 + 0.2 + 2.8 * (1 - math.cos(a)) * 0.9 + 1.2 * math.sin(a))))
        bt.lathe([(0.3, 0.0), (0.3, 0.1), (0.18, 0.4), (0.0, 0.42)], (s * 7.7, y, Z_01), "M_Fit", seg=12)      # pivot foot
        for p0, p1 in zip(arc[:-1], arc[1:]):
            bt.cyl(p0, p1, 0.15 if p0.z < Z_01 + 2 else 0.12, "M_Fit", seg=10)
        bt.cyl(arc[-1], arc[-1] + Vector((0, 0, -0.25)), 0.16, "M_Metal", seg=10)                         # head sheave
        bt.cyl(arc[-1] + Vector((0, 0, -0.25)), Vector((cx, y, gz + 0.4)), 0.015, "M_Wire", seg=4)         # fall
        bt.box(Vector((cx, y, gz + 0.3)), (0.25, 0.2, 0.3), "M_Yellow", bevel=0.05)                       # hook
bt.build(parent=ROOT)
for nm, s in (("P", -1), ("S", 1)):
    empty("Davit_" + nm, (s * 6.0, -31.0, 12.0), ROOT)
    empty("Boat_" + nm, (s * 6.0, -31.0, 9.0), ROOT)
    empty("Boat_Water_" + nm, (s * 10.5, -31.0, 0.0), ROOT)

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
fine(bu.build(parent=ROOT))

lad = Part("Ladders")
for s in (-1, 1):
    F.stair(lad, (s * 2.2, Y_RAISED + 3.0, Z_MAIN), (s * 2.2, Y_RAISED + 0.2, Z_01))            # cargo deck to gun deck
    F.stair(lad, (s * 4.4, Y_FCSL - 2.4, Z_MAIN), (s * 4.4, Y_FCSL - 0.1, deck_z(Y_FCSL + 0.1)))  # up to the forecastle
    F.stair(lad, (s * 2.6, -39.4, Z_01), (s * 2.6, -36.9, Z02))                                 # helideck to aft house roof
fine(lad.build(parent=ROOT, recalc=False))

# ------------------------------------------------------------------ portholes (r1 critic K7; refs 0000-1, 003, 011)
# Row along the wing spaces below the main deck, a second row in the forecastle sides: bronze-rimmed scuttles with
# dark glass, set on the local hull surface.
ph = Part("Hull_Portholes")
rows = [(y, 3.6) for y in np.arange(-48.0, 32.0, 3.2) if not (-33.8 < y < -26.0)] + [(y, 6.4) for y in np.arange(37.8, 46.0, 2.4)]
for s in (-1, 1):
    for y, z in rows:
        x = H.hull_hb(y, z)
        e = 0.05
        dx = (H.hull_hb(y + e, z) - H.hull_hb(y - e, z)) / (2 * e)        # side slope along y (forward taper)
        n = Vector((s, -s * dx, 0)).normalized()
        c = Vector((s * x, y, z))
        ph.cyl(c - n * 0.03, c + n * 0.035, 0.24, "M_Metal", seg=16)
        ph.cyl(c + n * 0.035, c + n * 0.045, 0.18, "M_Glass", seg=16)
fine(ph.build(parent=ROOT))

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
