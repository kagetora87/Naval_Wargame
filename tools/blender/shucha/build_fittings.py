# Shucha II fittings (spec 2-5): wheelhouse glazing and roof gear, block windows and doors, forward side bays, lattice
# mast, funnel top well and uptakes, lifeboats on davits, RHIBs with knuckle cranes in the boat wells, water monitors
# (rigged Monitor_P/S _Train/_Elev/_Muzzle), roll-up shutter in the aft tower (Hangar_Slide_NN, opening cut in post.py),
# open stern structure under the flight deck (portal pillars, beams, mooring winches), forecastle gear, anchors, stairs,
# rails, jack and ensign staffs with flags (no dress-ship flag lines, Takeru 2026-12-08), emitters and the helo spot.
# Rig conventions (ships/ModelRig.cs): X_Slide_* slides (lift_m along local up, win0..win1); X_Train/X_Elev mounts.
import math
import numpy as np
from mathutils import Vector
import bpy
from shlib import (Part, empty, deck_z, z01, hb_de, side_x, kx, rotm, fine, plate, sq, rail, frame_from_normal, under,
                   offset_poly, round_rect, D01, D02, D03, D04, MAIN, WELL_Y0, WELL_Y1, STRIP, FD_SLAB, Y_STERN, ROOTNAME)

ROOT = bpy.data.objects[ROOTNAME]
def door(part, c, n, w=0.7, h=1.9, m="M_Fit"):
    """Watertight door: plate with a raised rim, lever handle and dogs, small red-and-white sign."""
    plate(part, c, n, sq(w, h), 0.03, m)
    x, y, nn = frame_from_normal(n)
    c = Vector(c)
    for cu, cv, fw, fh in ((0, h / 2, w + 0.1, 0.05), (0, -h / 2, w + 0.1, 0.05), (w / 2, 0, 0.05, h), (-w / 2, 0, 0.05, h)):
        plate(part, c + x * cu + y * cv, n, sq(fw, fh), 0.06, "M_Super")
    part.box(c + nn * 0.06 + x * (w / 2 - 0.13), (0.05, 0.05, 0.16), "M_Metal")
    for dv in (-h / 2 + 0.3, h / 2 - 0.3):
        part.box(c + nn * 0.05 + y * dv - x * (w / 2 - 0.06), (0.05, 0.07, 0.1), "M_Metal")
    plate(part, c + y * (h / 2 - 0.45) + nn * 0.035, n, sq(0.18, 0.18), 0.01, "M_Red")


def lifebuoy(part, c, n, R=0.32, r=0.06):
    x, y, nn = frame_from_normal(n)
    c = Vector(c) + nn * (r + 0.01)
    for q in range(4):
        rings = []
        for k in range(5):
            a = (q + k / 4) * math.pi / 2 + math.pi / 4
            ctr = c + (x * math.cos(a) + y * math.sin(a)) * R
            rad = x * math.cos(a) + y * math.sin(a)
            rings.append([ctr + (rad * math.cos(b) + nn * math.sin(b)) * r for b in [2 * math.pi * j / 10 for j in range(10)]])
        part.rings(rings, "M_Orange" if q % 2 else "M_White", cap0=False, cap1=False, smooth=True)


def raft(part, x, y, z, along_y=True):
    """Life raft canister (white, 1.3 x 0.6, two bands) in a cradle."""
    d = Vector((0, 1, 0)) if along_y else Vector((1, 0, 0))
    c = Vector((x, y, z))
    part.box(c + Vector((0, 0, 0.08)), (0.7, 1.2, 0.16) if along_y else (1.2, 0.7, 0.16), "M_Fit")
    part.cyl(c + Vector((0, 0, 0.45)) - d * 0.65, c + Vector((0, 0, 0.45)) + d * 0.65, 0.3, "M_White", seg=14)
    for t in (-0.32, 0.32):
        p = c + Vector((0, 0, 0.45)) + d * t
        part.cyl(p - d * 0.03, p + d * 0.03, 0.315, "M_Red", seg=14)
    for t in (-0.66, 0.66):
        part.lathe([(0.3, 0.0), (0.15, 0.06), (0.0, 0.07)], c + Vector((0, 0, 0.45)) + d * t, "M_White", seg=14,
                   axis='Y', yaw=0 if along_y else 90, pitch=0 if t > 0 else 180)


def whip(part, x, y, z, L, r=0.05):
    part.cyl((x, y, z), (x, y, z + 0.35), 0.12, "M_Fit", seg=8)
    part.cyl((x, y, z + 0.35), (x, y, z + L), r, "M_Fit", r1=0.018, seg=6)


def bar(part, a, b, w, d, m, side=Vector((1, 0, 0))):
    """Square-section bar from a to b; `side` sets the width direction."""
    a, b = Vector(a), Vector(b)
    t = (b - a).normalized()
    u = (side - t * side.dot(t)).normalized(); v = t.cross(u)
    sec = [u * w / 2 + v * d / 2, -u * w / 2 + v * d / 2, -u * w / 2 - v * d / 2, u * w / 2 - v * d / 2]
    part.rings([[a + q for q in sec], [b + q for q in sec]], m)


def ladder(part, a, b, w=0.45, out=Vector((0, -1, 0))):
    a, b = Vector(a), Vector(b)
    side = out.cross(Vector((0, 0, 1))).normalized()
    for s in (-1, 1):
        part.cyl(a + side * s * w / 2, b + side * s * w / 2, 0.03, "M_Fit", seg=5)
    n = int((b - a).length / 0.3)
    for k in range(1, n):
        p = a.lerp(b, k / n)
        part.cyl(p - side * w / 2, p + side * w / 2, 0.018, "M_Fit", seg=4, cap0=False, cap1=False)


def ring_mark(part, x, y, z, r, w=0.15, m="M_Yellow"):
    """Painted deck ring, 1 cm proud (flat annulus; caps off so it stays a ring)."""
    part.lathe([(r - w / 2, 0.012), (r + w / 2, 0.012)], (x, y, z), m, seg=64, caps=False, smooth=False)




def win(part, frm, c, n, w, h, m="M_Glass", up=Vector((0, 0, 1))):
    """Window: glass pane 2 cm proud with a dark rubber frame."""
    plate(part, c, n, sq(w, h), 0.02, m, up)
    x, y, nn = frame_from_normal(n, up)
    for cu, cv, fw, fh in ((0, h / 2, w + 0.08, 0.05), (0, -h / 2, w + 0.08, 0.05), (w / 2, 0, 0.05, h), (-w / 2, 0, 0.05, h)):
        plate(frm, Vector(c) + x * cu + y * cv, n, sq(fw, fh), 0.035, "M_FitDark", up)


def stair(part, a, b, w=0.8):
    """Inclined ladder (stair) from a (foot) to b (head): stringers, treads every 0.25 m rise, handrails."""
    a, b = Vector(a), Vector(b)
    d = b - a
    side = Vector((-d.y, d.x, 0)).normalized()
    for s in (-1, 1):
        o = side * s * w / 2
        bar(part, a + o, b + o, 0.04, 0.22, "M_Fit", side=side)
        part.cyl(a + o + Vector((0, 0, 0.9)), b + o + Vector((0, 0, 0.9)), 0.022, "M_Fit", seg=5)
        for t in (0.0, 0.5, 1.0):
            p = a.lerp(b, t) + o
            part.cyl(p, p + Vector((0, 0, 0.9)), 0.02, "M_Fit", seg=4, cap0=False)
    n = max(2, int(d.z / 0.25))
    for k in range(1, n):
        p = a.lerp(b, k / n)
        part.box(p, (w - 0.05, 0.22, 0.03), "M_Fit", yaw=math.degrees(math.atan2(d.x, d.y)))


# ================================================================== wheelhouse glazing (spec 2.1): 7 front panes + 1 per corner facet,
# 4 each side, 2 aft; band recessed 0.1 (build_super), panes leaning 12 deg with the front
from shlib import kx as _kx
T12 = math.tan(math.radians(12))
WH = kx(5.0)
gl = Part("Bridge_Glass")
fr = Part("Window_Frames")
ZW = 12.45 + 0.55                                    # sh1 critic: taller panes (ref12)
fy = 3.6 + T12 * (ZW - D03) - 0.1
nf = Vector((0, 1, T12)).normalized()
upf = Vector((0, -T12, 1)).normalized()
cw = WH - 0.1 - 1.7
for k in range(7):
    x = -cw + (2 * cw) * (k + 0.5) / 7
    gap = 0.12 if k not in (2, 4) else 0.35
    win(gl, fr, Vector((x, fy + 0.012, ZW)), nf, (2 * cw) / 7 - gap, 1.1, up=upf)
for s in (-1, 1):
    a = Vector((s * (WH - 0.1), fy - 1.7, ZW)); b = Vector((s * cw, fy, ZW))
    t = (b - a).normalized(); n = Vector((s * abs(t.y), abs(t.x), 0)).normalized()
    win(gl, fr, a.lerp(b, 0.5) + n * 0.012, (n + Vector((0, 0, T12 * 0.7))).normalized(), 1.1, 1.1)
    for y in (2.2, 0.8, -0.3, -1.4):                                    # side windows: one, gap, then three (ref8)
        win(gl, fr, Vector((s * (WH - 0.1 + 0.012), y, ZW - 0.05)), Vector((s, 0, 0)), 0.95, 1.0)
for x in (-1.2, 1.2):
    win(gl, fr, Vector((x, -3.7 - 0.012, ZW - 0.05)), Vector((0, -1, 0)), 1.0, 1.0)
gl.build(parent=ROOT)
fine(fr.build(parent=ROOT))

# ================================================================== block windows, portholes in the blocks, doors (spec 3 side lights)
bw = Part("Block_Windows")
bf = Part("Block_Window_Frames")
for k in range(7):                                                      # C front, 7 square windows at Z 10.3
    x = -4.2 * 1.08 + k * 1.4 * 1.08
    win(bw, bf, Vector((x, 8.65 + 0.012, 10.3)), Vector((0, 1, 0)), 0.6, 0.6, m="M_Portal")
for s in (-1, 1):
    for y in (6.6, 5.2, 2.9, 1.6, -0.6, -2.6, -4.6):                     # C sides, 03 level
        win(bw, bf, Vector((s * (hb_de(y) + 0.008), y, 10.3)), Vector((s, 0, 0)), 0.5, 0.7, m="M_Portal")
    for y in (3.9, 2.7, 0.3, -1.0, -3.4, -5.4, -9.0, -10.4, -12.6):     # C / C2 sides, 02 level (first two clear of the boat bay)
        win(bw, bf, Vector((s * (hb_de(y) + 0.008), y, 7.6)), Vector((s, 0, 0)), 0.5, 0.7, m="M_Portal")
    for y in (19.6, 15.0):                                              # A sides: two rectangular windows
        win(bw, bf, Vector((s * (kx(4.2) + 0.008), y, 7.8)), Vector((s, 0, 0)), 0.6, 0.6, m="M_Portal")
    for x in (1.2, 3.0):                                                # A front
        win(bw, bf, Vector((s * x, 21.3 + 0.012, 7.9)), Vector((0, 1, 0)), 0.6, 0.6, m="M_Portal")
    for y in (-19.0, -21.6):                                            # control cabin sides + chamfer panes
        win(bw, bf, Vector((s * (kx(2.3) + 0.008), y, 13.0)), Vector((s, 0, 0)), 1.1, 1.0)
    win(bw, bf, Vector((s * 0.95, -22.9 - 0.012, 13.0)), Vector((0, -1, 0)), 1.6, 1.0)
    for y in (-8.4, -11.2):                                             # funnel casing sides, 03 level under the deck
        win(bw, bf, Vector((s * (kx(2.5) + 0.008), y, 10.3)), Vector((s, 0, 0)), 0.5, 0.6, m="M_Portal")
bw.build(parent=ROOT)
fine(bf.build(parent=ROOT))

dr = Part("Doors")
for s in (-1, 1):
    door(dr, Vector((s * (kx(4.2) + 0.004), 17.4, D01 + 0.98)), Vector((s, 0, 0)), 0.8, 1.9)        # A sides
    door(dr, Vector((s * (kx(5.0) + 0.004), -2.6, D03 + 0.98)), Vector((s, 0, 0)), 0.75, 1.85)       # wheelhouse wings
    door(dr, Vector((s * (kx(2.6) + 0.004), -20.6, D01 + 0.98)), Vector((s, 0, 0)), 0.8, 1.9)        # aft tower
    door(dr, Vector((s * (kx(4.2) + 0.004), -15.6, MAIN + 0.98)), Vector((s, 0, 0)), 0.8, 1.9)       # covered 01 space (main deck)
    door(dr, Vector((s * (kx(2.5) + 0.004), -15.6, D02 + 0.98)), Vector((s, 0, 0)), 0.75, 1.85)      # funnel casing
    # shell door recess (spec 2.5): grey door set into the hull side, frame proud
    y0, y1 = -13.4, -11.5
    x = hb_de(-12.4)
    plate(dr, Vector((s * (x - 0.3), -12.45, 7.6)), Vector((s, 0, 0)), sq(1.9, 2.4), 0.02, "M_Shell")
    for yy in (y0, y1):
        dr.box((s * (x - 0.15), yy, 7.6), (0.3, 0.06, 2.4), "M_Super")
    for zz in (6.4, 8.8):
        dr.box((s * (x - 0.15), -12.45, zz), (0.3, 1.96, 0.06), "M_Super")
door(dr, Vector((0, 21.3 + 0.004, D01 + 0.98)), Vector((0, 1, 0)), 0.8, 1.9)
fine(dr.build(parent=ROOT))

# ================================================================== forward side bays (spec 2.6): recess cut in post.py, stacked panels, frame
sb = Part("Side_Bay")
bb = Part("Bay_Boats")
BAY_D = 3.0                                                             # matches post.py (Takeru 2026-12-08: a rescue boat in each bay)
BY0, BY1 = 4.8, 12.9                                                    # inside the full-beam link/main blocks (closed fwd end, ref4)
BYC = (BY0 + BY1) / 2


def rescue_boat(part, c, s, L=7.0, B=2.4):
    """Rescue boat along Y, bow forward: white rigid hull with a hard chine, dark fender band at the sheer (the dark
    line in ref4), small enclosed wheelhouse with dark windows, grab rail, towing post aft."""
    c = Vector(c)
    rings = []
    for k in range(15):
        t = k / 14                                                      # 0 = bow, 1 = transom
        y = c.y + L / 2 - L * t
        w = B / 2 * (math.sin(math.pi / 2 * min(1.0, 0.08 + t * 2.4)) ** 0.7)
        keel = 0.0 if t > 0.25 else (0.25 - t) * 1.6                    # forefoot sweeps up to the stem
        sheer = 0.85 + (0.25 - t) * 0.5 if t < 0.25 else 0.85
        rings.append([(c.x, y, c.z + keel), (c.x + w * 0.85, y, c.z + max(keel, 0.3)), (c.x + w, y, c.z + max(keel + 0.1, 0.55)),
                      (c.x + w, y, c.z + sheer), (c.x - w, y, c.z + sheer), (c.x - w, y, c.z + max(keel + 0.1, 0.55)),
                      (c.x - w * 0.85, y, c.z + max(keel, 0.3))])
    part.rings(rings, "M_BoatHull")
    # fender band all round at the sheer
    sh = [Vector(r[3]) for r in rings] + [Vector(r[4]) for r in reversed(rings)]
    for p0, p1 in zip(sh, sh[1:] + sh[:1]):
        part.cyl(p0 - Vector((0, 0, 0.08)), p1 - Vector((0, 0, 0.08)), 0.11, "M_Rubber", seg=8, cap0=False, cap1=False)
    # enclosed wheelhouse amidships-forward, sloped front, dark windows all round
    # (the bay is 2.3 m high: keel 6.7, sheer 7.55, cabin roof 8.2, davit trolley above at 8.28)
    wc = c + Vector((0, 0.4, 0.85))
    part.box(wc + Vector((0, 0, 0.3)), (1.6, 2.2, 0.6), "M_White", bevel=0.1)
    part.box(wc + Vector((0, 0, 0.62)), (1.7, 2.3, 0.06), "M_White", bevel=0.02)
    part.box(wc + Vector((0, 1.11, 0.36)), (1.3, 0.03, 0.3), "M_Glass")
    for sx in (-1, 1):
        part.box(wc + Vector((sx * 0.81, 0.2, 0.36)), (0.03, 1.4, 0.28), "M_Glass")
    # outboard engines at the transom, towing post aft
    for sx in (-1, 1):
        part.box(c + Vector((sx * 0.45, -L / 2 - 0.15, 0.75)), (0.45, 0.55, 0.8), "M_FitDark", bevel=0.08)
    part.cyl(c + Vector((0, -L / 2 + 0.8, 0.85)), c + Vector((0, -L / 2 + 0.8, 1.25)), 0.09, "M_Fit", seg=8)


for s in (-1, 1):
    xo = s * hb_de(BYC)                                                # outer hull face at the bay
    xb = xo - s * (0.35 + 1.2)                                          # boat centreline 0.35 inside the face
    sb.box((xo - s * BAY_D / 2, BYC, 6.55), (BAY_D - 0.05, BY1 - BY0 - 0.1, 0.1), "M_DeckLight")       # bay floor
    rescue_boat(bb, (xb, BYC, 6.7), s)
    for yy in (BYC - 2.4, BYC, BYC + 2.4):                                      # cradle: white chocks on a base beam
        sb.box((xb, yy, 6.64), (2.2, 0.25, 0.08), "M_White", bevel=0.02)
        for sx in (-1, 1):
            sb.box((xb + sx * 0.8, yy, 6.85), (0.25, 0.22, 0.4), "M_White", bevel=0.04)
    # overhead single-point davit: rail under the ceiling across the bay, trolley and hook over the boat
    sb.box((xo - s * BAY_D / 2, BYC, 8.62), (BAY_D - 0.1, 0.3, 0.3), "M_FitDark")
    sb.box((xb, BYC, 8.36), (0.5, 0.5, 0.16), "M_Fit", bevel=0.03)     # trolley, hook hoisted
    for y in (BY0, BY1):
        sb.box((s * (hb_de(y) - 0.02), y, 7.65), (0.12, 0.15, 2.3), "M_FitDark")
    for z in (6.5, 8.8):
        sb.box((s * (hb_de(BYC) - 0.02), BYC, z), (0.12, BY1 - BY0 + 0.15, 0.15), "M_FitDark")
sb.build(parent=ROOT)
bb.build(parent=ROOT)

# ================================================================== wheelhouse roof (spec 3): satcom radome, EO turrets, searchlights, small
# domes, LED name boards on both sides; fascia above the front windows
rg = Part("Roof_Gear")
R = D04


def radome(part, x, y, z0, d, drum_h):
    part.cyl((x, y, z0), (x, y, z0 + drum_h), d * 0.22, "M_Fit", seg=16)
    part.cyl((x, y, z0 + drum_h - 0.1), (x, y, z0 + drum_h), d * 0.42, "M_Fit", seg=24)
    part.dome((x, y, z0 + drum_h), d / 2, d * 0.62, "M_Radome", seg=32, rings=9, skirt=d * 0.12)


def searchlight(part, x, y, z0, post=1.5, d=0.6):
    part.cyl((x, y, z0), (x, y, z0 + post), 0.08, "M_Fit", seg=10)
    part.box((x, y, z0 + post + 0.05), (0.5, 0.3, 0.12), "M_Fit")
    c = Vector((x, y, z0 + post + 0.45))
    part.cyl(c - Vector((0, 0.35, 0)), c + Vector((0, 0.35, 0)), d / 2, "M_Fit", seg=18)
    part.cyl(c + Vector((0, 0.35, 0)), c + Vector((0, 0.37, 0)), d / 2 - 0.05, "M_Glass", seg=18)
    for s in (-1, 1):
        part.box(c + Vector((s * (d / 2 + 0.05), 0, -0.15)), (0.06, 0.12, 0.5), "M_Fit")


def eo_turret(part, x, y, z0, post=1.3):
    part.cyl((x, y, z0), (x, y, z0 + post), 0.1, "M_Fit", seg=10)
    part.box((x, y, z0 + post + 0.12), (0.35, 0.3, 0.25), "M_Fit", bevel=0.05)
    c = Vector((x, y, z0 + post + 0.5))
    part.lathe([(0.0, -0.25), (0.2, -0.2), (0.25, 0.0), (0.2, 0.2), (0.0, 0.25)], c, "M_Radome", seg=18)
    part.cyl(c + Vector((0, 0.18, 0.03)), c + Vector((0, 0.26, 0.03)), 0.09, "M_Glass", seg=12)
    part.cyl(c + Vector((0.12, 0.17, -0.07)), c + Vector((0.12, 0.24, -0.07)), 0.05, "M_Glass", seg=10)


radome(rg, kx(4.0), -0.6, R, 2.2, 0.9)
eo_turret(rg, kx(4.6), 2.6, R)
searchlight(rg, kx(3.2), 2.6, R)
searchlight(rg, kx(-3.0), 2.6, R)
eo_turret(rg, kx(-4.4), 2.6, R)
for x in (kx(4.2) - 0.6, 0.0, kx(-3.5)):
    rg.cyl((x, 2.0 - (0.6 if x > 3 else 0), R), (x, 2.0 - (0.6 if x > 3 else 0), R + 1.2), 0.07, "M_Fit", seg=8)
    rg.dome((x, 2.0 - (0.6 if x > 3 else 0), R + 1.2), 0.35, 0.4, "M_Radome", seg=20, skirt=0.08)
radome(rg, 0.0, -0.4, R, 1.4, 0.5)                                      # ahead of the mast foot
for x, y, L in ((kx(-4.6), -3.2, 4.5), (kx(4.7), -3.3, 3.5), (kx(-2.0), -3.4, 2.5)):
    whip(rg, x, y, R, L)
# LED name boards: black panel, red dot-matrix "中国海警 1301" (texture), each side on the roof edge, facing outboard
for s in (-1, 1):
    x = s * (WH + 0.15)
    rg.box((x - s * 0.08, -0.55, R + 0.375), (0.15, 6.3, 0.75), "M_FitDark")
    plate(rg, Vector((x, -0.55, R + 0.375)), Vector((s, 0, 0)), sq(6.1, 0.6), 0.005, "M_LedBoard")
    rg.box((x - s * 0.3, 1.6, R + 0.2), (0.06, 0.06, 0.4), "M_Fit")
    rg.box((x - s * 0.3, -2.7, R + 0.2), (0.06, 0.06, 0.4), "M_Fit")
# fascia over the front windows: plate carrying the characters (texture M_Fascia)
plate(rg, Vector((0, 3.6 + T12 * (D04 - 0.45 - D03) + 0.01, D04 - 0.45)), nf, sq(2 * cw + 0.4, 0.5), 0.02, "M_Fascia", upf)
fine(rg.build(parent=ROOT))
EO = None

# aft: satcom on the control cabin roof, small dome on the aft tower roof, cabin roof rails
ag = Part("Aft_Gear")
radome(ag, 0.5, -20.7, 14.2, 1.9, 0.8)
ag.cyl((kx(-3.0), -17.2, D03), (kx(-3.0), -17.2, D03 + 0.9), 0.07, "M_Fit", seg=8)
ag.dome((kx(-3.0), -17.2, D03 + 0.9), 0.35, 0.4, "M_Radome", seg=20, skirt=0.08)
whip(ag, -1.4, -22.6, 14.2, 3.0)
fine(ag.build(parent=ROOT))

# ================================================================== mast (spec 2.3): four-leg lattice raked aft, rungs, braces, platforms
mt = Part("Mast_Lattice")
base = [Vector((x, y, D04)) for x, y in ((-1.1, -1.2), (1.1, -1.2), (1.1, -3.4), (-1.1, -3.4))]
head = [Vector((x, y, 22.5)) for x, y in ((-0.45, -6.05), (0.45, -6.05), (0.45, -6.95), (-0.45, -6.95))]


def leg(i, z):
    return base[i].lerp(head[i], (z - D04) / (22.5 - D04))


for i in range(4):
    mt.cyl(base[i], head[i], 0.09, "M_Fit", seg=8)
zs = list(np.arange(D04 + 0.9, 22.5, 0.9))
for z in zs:
    for i, j in ((0, 1), (1, 2), (2, 3), (3, 0)):
        mt.cyl(leg(i, z), leg(j, z), 0.04, "M_Fit", seg=5, cap0=False, cap1=False)
for z0, z1 in zip([D04] + zs[:-1], zs):
    for i, j in ((1, 2), (3, 0)):                                       # side face diagonals
        mt.cyl(leg(i, z0), leg(j, z1), 0.035, "M_Fit", seg=4, cap0=False, cap1=False)
mpl = Part("Mast_Platforms")
mrl = Part("Mast_Rails")
for z, w, l in ((16.4, 1.6, 1.6), (19.0, 6.0, 1.6), (20.9, 1.4, 1.4)):
    c = (leg(0, z) + leg(2, z)) / 2
    mpl.box(c - Vector((0, 0, 0.06)), (w, l, 0.12), "M_Grating")
    pts = [c + Vector((x, y, 0)) for x, y in ((-w / 2, -l / 2), (w / 2, -l / 2), (w / 2, l / 2), (-w / 2, l / 2), (-w / 2, -l / 2))]
    rail(mrl, pts, h=1.0, spacing=0.8, m="M_Fit")
    if w > 3:                                                           # yard: lamps and signal blocks at the tips
        for s in (-1, 1):
            mpl.cyl(c + Vector((s * (w / 2 - 0.2), 0.3, 0.0)), c + Vector((s * (w / 2 - 0.2), 0.3, 0.3)), 0.07,
                    "M_LampRed" if s < 0 else "M_LampGreen", seg=8)
            bar(mpl, c + Vector((s * 0.5, -0.6, -0.12)), c + Vector((s * (w / 2), -0.6, -0.12)), 0.12, 0.14, "M_Fit")
ct = (leg(0, 22.5) + leg(2, 22.5)) / 2
mpl.box(ct, (1.2, 1.2, 0.12), "M_Grating")
cage = [ct + Vector((x, y, 0)) for x, y in ((-0.6, -0.6), (0.6, -0.6), (0.6, 0.6), (-0.6, 0.6), (-0.6, -0.6))]
rail(mrl, cage, h=1.5, spacing=0.6, m="M_Fit", wires=(0.33, 0.66))
mpl.cyl(ct + Vector((0, 0, 0.1)), ct + Vector((0, 0, 3.0)), 0.07, "M_Fit", r1=0.03, seg=8)
mpl.cyl(ct + Vector((0, 0, 1.6)), ct + Vector((0, 0, 1.75)), 0.12, "M_Light", seg=10)
for s in (-1, 1):
    mpl.cyl(ct + Vector((s * 0.5, 0.4, 1.5)), ct + Vector((s * 0.5, 0.4, 3.0)), 0.03, "M_Fit", r1=0.015, seg=6)
fine(mt.build(parent=ROOT))
mpl.build(parent=ROOT)
fine(mrl.build(parent=ROOT))

# ================================================================== funnel (spec 2.2): black top well, two uptakes, louvre strip, emitters
fg = Part("Funnel_Top")
FW = kx(2.3)
p_fwd, p_aft = Vector((0, -8.2, 16.2)), Vector((0, -13.0, 16.9))
d = (p_aft - p_fwd)
L = d.length; d.normalize()
nrm = Vector((0, -d.z, d.y))
if nrm.z < 0:
    nrm = -nrm
ring_o = [p_fwd + Vector((x, 0, 0)) + d * t for x, t in ((-FW + 0.15, 0.15), (FW - 0.15, 0.15), (FW - 0.15, L - 0.15), (-FW + 0.15, L - 0.15))]
ring_i = [p + nrm * 0.01 for p in ring_o]
fg.rings([ring_o, [p - nrm * 0.4 for p in ring_o]], "M_FunnelBlack", cap0=False, cap1=True)
fg.rings([[p + nrm * 0.005 for p in ring_o], [p + nrm * 0.005 + Vector((0, 0, 0)) for p in
          [p_fwd + Vector((x, 0, 0)) + d * t for x, t in ((-FW, 0.0), (FW, 0.0), (FW, L), (-FW, L))]]], "M_FunnelBlack", cap0=False, cap1=False)
for x in (-0.55, 0.55):
    c = p_fwd + d * 1.0 + Vector((x, 0, 0)) - nrm * 0.4
    fg.box(c + nrm * 0.55, (0.9, 1.2, 0.9), "M_Exhaust", pitch=math.degrees(math.atan2(d.z, -d.y)))
plate(fg, Vector((0, -7.4 - 0.8 * 0.55 + 0.01, 13.9)), Vector((0, 1, 0.18)).normalized(), sq(0.35, 2.6), 0.03, "M_LouvreDark")
fg.build(parent=ROOT)
for i, x in enumerate((-0.55, 0.55)):
    empty(f"Exhaust_{i + 1}", tuple(p_fwd + d * 1.0 + Vector((x, 0, 0)) + nrm * 0.6), ROOT)
cr = Part("Crest")
for s in (-1, 1):
    plate(cr, Vector((s * (FW + 0.004), -9.7, 14.3)), Vector((s, 0, 0)),
          [(0.7 * math.cos(2 * math.pi * k / 32), 0.7 * math.sin(2 * math.pi * k / 32)) for k in range(32)], 0.01, "M_Crest")   # sh1 critic: no backing square
cr.build(parent=ROOT)


# ================================================================== lifeboats (spec 3): totally enclosed, orange, on hinged davit arms
def lifeboat(part, c, L=5.6, B=2.1, H=2.3):
    """Enclosed lifeboat along Y: hull lofted from round-bilge sections, canopy with a raised helm cupola aft."""
    c = Vector(c)
    rings = []
    for k in range(13):
        t = k / 12
        y = c.y + L / 2 - L * t
        w = B / 2 * (math.sin(math.pi * (0.06 + 0.94 * t)) ** 0.45)
        w = max(0.05, w * (1.0 if t > 0.2 else 0.75 + 1.25 * t))
        hk = 0.9 * (math.sin(math.pi * (0.04 + 0.96 * t)) ** 0.3)
        ring = []
        for j in range(16):
            a = 2 * math.pi * j / 16
            ca, sa = math.cos(a), math.sin(a)
            if sa < 0:                                                   # hull: round bilge
                ring.append((c.x + w * ca, y, c.z + hk * 0.0 + (H * 0.38) * (1 + sa) - 0.0 + (sa * 0.0)))
            else:                                                       # canopy: flatter arch
                ring.append((c.x + w * 0.92 * ca, y, c.z + H * 0.38 + (H * 0.42) * sa * (0.85 + 0.15 * math.sin(math.pi * t))))
        rings.append(ring)
    # bottom: pull the lowest points down to the keel line
    for ring in rings:
        for j in range(16):
            a = 2 * math.pi * j / 16
            if math.sin(a) < -0.3:
                x, y, z = ring[j]
                ring[j] = (x, y, c.z + (H * 0.38) * (1 + math.sin(a)) * 0.6)
    part.rings(rings, "M_Orange", smooth=True)
    # sh1 critic: read as a plain pill. Raised helm cupola with a dark window band all round, fender line at the sheer
    cz = H * 0.8 + 0.3
    part.box(c + Vector((0, -L / 2 + 1.3, cz)), (1.2, 1.5, 0.75), "M_Orange", bevel=0.18)
    part.box(c + Vector((0, -L / 2 + 1.3, cz + 0.42)), (0.95, 1.2, 0.12), "M_Orange", bevel=0.05)
    part.box(c + Vector((0, -L / 2 + 1.3 + 0.76, cz + 0.08)), (0.9, 0.02, 0.26), "M_Glass")
    part.box(c + Vector((0, -L / 2 + 1.3 - 0.76, cz + 0.08)), (0.9, 0.02, 0.26), "M_Glass")
    sheer = [rings[k][0] for k in range(13)] + [rings[k][8] for k in reversed(range(13))]
    for p0, p1 in zip(sheer, sheer[1:] + sheer[:1]):
        part.cyl(p0, p1, 0.07, "M_FitDark", seg=6, cap0=False, cap1=False)
    for y in (c.y + 1.4, c.y - 0.1):                                    # boarding hatches on the canopy top
        part.box(c + Vector((0, y - c.y, H * 0.8 + 0.02)), (0.7, 0.9, 0.06), "M_OrangeDark", bevel=0.02)
    for s in (-1, 1):
        part.box(c + Vector((s * 0.61, -L / 2 + 1.3, cz + 0.08)), (0.02, 1.3, 0.26), "M_Glass")
        for k in range(7):                                              # grab-line loops along the sheer
            y = c.y + L / 2 - 0.8 - k * 0.65
            part.cyl((c.x + s * (B / 2 + 0.02), y - 0.25, c.z + H * 0.33), (c.x + s * (B / 2 + 0.05), y, c.z + H * 0.28), 0.015, "M_Fit", seg=4)
            part.cyl((c.x + s * (B / 2 + 0.05), y, c.z + H * 0.28), (c.x + s * (B / 2 + 0.02), y + 0.25, c.z + H * 0.33), 0.015, "M_Fit", seg=4)
        part.box(c + Vector((s * (B / 2 - 0.05), 0.3, H * 0.55)), (0.04, 0.9, 0.7), "M_OrangeDark")   # side hatch
    part.cyl(c + Vector((0, -L / 2 + 0.2, 0.25)), c + Vector((0, -L / 2 - 0.2, 0.25)), 0.32, "M_FitDark", seg=14)  # nozzle


lbp = Part("Lifeboats")
lbd = Part("Lifeboat_Davits")
for s in (-1, 1):
    xc = s * kx(5.0)
    lifeboat(lbp, (xc, -10.7, 10.2))
    for yd in (-8.4, -13.0):                                            # hinged davit arms (white) with the hook on the boat ends
        foot = Vector((s * kx(5.9) - s * 0.6, yd, D02))
        top = Vector((xc + s * 0.2, yd, 12.6))
        bar(lbd, foot, foot + Vector((0, 0, 0.5)), 1.4, 0.35, "M_White", side=Vector((0, 1, 0)))            # sh1 critic: A-frame davits (ref8/9)
        for dy in (-0.55, 0.55):
            bar(lbd, foot + Vector((0, dy, 0.4)), top, 0.18, 0.2, "M_White", side=Vector((0, 1, 0)))
        lbd.cyl(top, Vector((xc, yd + (0.4 if yd > -10 else -0.4), 12.3)), 0.06, "M_White", seg=8)
        lbd.cyl(Vector((xc, yd + (0.4 if yd > -10 else -0.4), 12.3)), Vector((xc, yd + (0.4 if yd > -10 else -0.4), 12.1)), 0.02, "M_Fit", seg=4)
    lbd.box((s * kx(5.9) - s * 0.6, -10.7, D02 + 0.35), (0.6, 0.9, 0.7), "M_White", bevel=0.05)      # winch box
lbp.build(parent=ROOT)
fine(lbd.build(parent=ROOT))


# ================================================================== RHIBs in the boat wells with knuckle-boom cranes (spec 3)
def rhib(part, c, L=5.6, B=2.1, tube="M_Rubber"):
    c = Vector(c)
    rings = []
    for k in range(11):
        t = k / 10
        y = c.y + L / 2 - L * t
        w = B / 2 - 0.25
        w *= (math.sin(math.pi * min(1.0, 0.1 + 0.9 * t * 1.6)) ** 0.5) if t < 0.5 else 1.0
        rings.append([(c.x + w * 0.0, y, c.z), (c.x + w, y, c.z + 0.35), (c.x + w, y, c.z + 0.6), (c.x - w, y, c.z + 0.6), (c.x - w, y, c.z + 0.35)])
    part.rings(rings, "M_BoatHull")
    tp = []
    for k in range(25):                                                 # tube: U loop round the bow, open at the transom
        a = math.pi * k / 24
        tp.append(Vector((c.x + (B / 2 - 0.25) * math.cos(a), c.y + L / 2 - 1.2 + 1.2 * math.sin(a), c.z + 0.72)))
    tp = [Vector((c.x + B / 2 - 0.25, c.y - L / 2 + 0.2, c.z + 0.72))] + tp + [Vector((c.x - B / 2 + 0.25, c.y - L / 2 + 0.2, c.z + 0.72))]
    for a, b in zip(tp[:-1], tp[1:]):
        part.cyl(a, b, 0.25, tube, seg=10)
    part.box(c + Vector((0, 0.2, 1.0)), (0.6, 0.6, 0.8), "M_White", bevel=0.08)              # console
    part.box(c + Vector((0, 0.45, 1.5)), (0.6, 0.05, 0.3), "M_Glass")
    part.box(c + Vector((0, -L / 2 + 0.05, 0.9)), (0.4, 0.5, 0.8), "M_FitDark", bevel=0.08)  # outboard motor
    part.box(c + Vector((0, -L / 2 - 0.05, 0.2)), (0.12, 0.2, 0.8), "M_FitDark")


rb = Part("RHIB_Boats")
rc = Part("RHIB_Cradles")
for s in (-1, 1):
    xc = s * kx(5.3)
    rhib(rb, (xc, -20.5, MAIN + 0.55), tube="M_Rubber")                     # sh2 critic: ref4 port boat has dark tubes too
    for yy in (-19.0, -22.0):                                           # cradle
        rc.box((xc, yy, MAIN + 0.27), (1.6, 0.25, 0.54), "M_White")
    # knuckle-boom crane at the forward end of the well, boom folded aft over the boat
    pc = Vector((s * kx(4.3), -18.3, MAIN))
    rc.cyl(pc, pc + Vector((0, 0, 1.6)), 0.28, "M_White", seg=14)
    rc.box(pc + Vector((0, 0, 1.85)), (0.7, 0.8, 0.5), "M_White", bevel=0.08)
    j = pc + Vector((0, -0.3, 3.0))
    bar(rc, pc + Vector((0, 0, 1.9)), j, 0.3, 0.35, "M_White")
    bar(rc, j, j + Vector((s * 0.6, -3.2, -0.5)), 0.24, 0.28, "M_White")
    rc.cyl(j + Vector((s * 0.6, -3.2, -0.5)), j + Vector((s * 0.6, -3.2, -1.3)), 0.02, "M_Fit", seg=4)
    rc.box(j + Vector((s * 0.6, -3.2, -1.4)), (0.15, 0.15, 0.2), "M_Yellow")
rb.build(parent=ROOT)
fine(rc.build(parent=ROOT))

# ================================================================== water monitors (spec 3, 5): rigged Monitor_P/S (_Train about up, _Elev about X)
for tag, s in (("P", -1), ("S", 1)):
    base = Vector((s * kx(5.7), 7.4, D03))
    ped = Part(f"Monitor_{tag}_Pedestal")
    ped.lathe([(0.3, 0.0), (0.3, 0.08), (0.18, 0.2), (0.14, 0.85), (0.0, 0.85)], base, "M_Orange", seg=16)
    ped.build(parent=ROOT)
    tr_ = empty(f"Monitor_{tag}_Train", base + Vector((0, 0, 0.85)), ROOT)
    tb_ = Part(f"Monitor_{tag}_Body")
    tb_.cyl(base + Vector((0, 0, 0.85)), base + Vector((0, 0, 1.1)), 0.17, "M_Orange", seg=14)
    tb_.box(base + Vector((0, 0, 1.15)), (0.36, 0.3, 0.22), "M_Orange", bevel=0.05)
    tb_.box(base + Vector((s * -0.25, -0.05, 1.1)), (0.14, 0.2, 0.2), "M_Orange")                # handwheel box
    under(tb_.build(), tr_)
    ep = base + Vector((0, 0, 1.25))
    el = empty(f"Monitor_{tag}_Elev", ep, tr_)
    bl = Part(f"Monitor_{tag}_Barrel")
    bl.cyl(ep, ep + Vector((0, 0.35, 0)), 0.15, "M_Orange", seg=14)
    bl.cyl(ep + Vector((0, 0.35, 0)), ep + Vector((0, 2.2, 0)), 0.125, "M_Orange", r1=0.075, seg=14)
    bl.cyl(ep + Vector((0, 2.2, 0)), ep + Vector((0, 2.35, 0)), 0.09, "M_Metal", seg=12)
    under(bl.build(), el)
    empty(f"Monitor_{tag}_Muzzle", ep + Vector((0, 2.36, 0)), el)

# ================================================================== aft tower roll-up shutter (spec 5, Hangar_Roll): 3.8 x 3.9 opening in the
# aft face (cut in post.py), 13 panels of 0.3 m (slats in the normal map) lifting into a 0.5 m header box inside
SD = dict(x=1.9, z0=D01, z1=D01 + 3.9, y=-23.7)
NP = 13
PH = (SD["z1"] - SD["z0"]) / NP
CY = SD["y"] + 0.2
for i in range(NP):
    ztop = SD["z1"] - i * PH
    lift = (i + 1) * PH + 0.05 - 0.2 * (i == NP - 1)                     # the bottom slat stays visible (spec 5)
    e = empty(f"Hangar_Slide_{i + 1:02d}", (0, CY, ztop), ROOT)
    e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (NP * PH + 0.05); e["rate"] = 0.25
    p = Part(f"Hangar_Panel_{i + 1:02d}")
    zb = ztop - PH + 0.002
    p.rings([[(x, CY, ztop), (x, CY, zb), (x, CY + 0.03, zb), (x, CY + 0.03, ztop)] for x in (-SD["x"] - 0.05, SD["x"] + 0.05)], "M_Shutter")
    if i == NP - 1:
        p.box((0, CY - 0.015, zb + 0.06), (2 * SD["x"], 0.07, 0.1), "M_Metal")
    under(p.build(), e)
hh = Part("Hangar_Housing")
hh.box((0, CY + 0.3, SD["z1"] + 0.3), (2 * SD["x"] + 0.4, 0.6, 0.55), "M_HangarWall")
hh.cyl((-SD["x"] - 0.1, CY + 0.3, SD["z1"] + 0.3), (SD["x"] + 0.1, CY + 0.3, SD["z1"] + 0.3), 0.22, "M_Metal", seg=14)
for xr in (-SD["x"] - 0.03, SD["x"] + 0.03):
    hh.box((xr, CY + 0.015, (SD["z0"] + SD["z1"]) / 2), (0.08, 0.1, SD["z1"] - SD["z0"]), "M_Metal")
# frame on the outside of the aft face
for xr in (-SD["x"] - 0.08, SD["x"] + 0.08):
    hh.box((xr, SD["y"] - 0.04, (SD["z0"] + SD["z1"]) / 2), (0.15, 0.08, SD["z1"] - SD["z0"] + 0.15), "M_Fit")
hh.box((0, SD["y"] - 0.04, SD["z1"] + 0.08), (2 * SD["x"] + 0.31, 0.08, 0.15), "M_Fit")
# store interior: racks, light, deck
hh.box((0, -20.3, SD["z1"] + 0.9), (2.0, 0.15, 0.08), "M_HangarLight")
for s in (-1, 1):
    for k in range(3):
        hh.box((s * (kx(2.6) - 0.45), -20.4, D01 + 0.5 + k * 1.0), (0.6, 4.6, 0.05), "M_Metal")
    hh.box((s * (kx(2.6) - 0.45), -20.4, D01 + 1.4), (0.06, 4.6, 2.8), "M_Metal")
    hh.box((s * (kx(2.6) - 0.5), -19.5, D01 + 1.05), (0.5, 0.8, 0.5), "M_Orange")                # stowed gear
hh.build(parent=ROOT)

# ================================================================== open stern structure under the flight deck (spec 2.9)
st = Part("Stern_Portals")
ZP0, ZP1 = MAIN, D01 - FD_SLAB
for s in (-1, 1):
    # side: 4 leaning openings 1.9 long with 0.6 pillars (top forward 25 deg), then 2 upright 0.9 openings with 0.5 posts
    y = WELL_Y0
    lean = math.tan(math.radians(25)) * (ZP1 - ZP0)
    posts = []
    yy = WELL_Y0 - 0.0
    for k in range(4):
        posts.append(("lean", yy, 0.6)); yy -= 0.6 + 1.9
    for k in range(2):
        posts.append(("up", yy, 0.5)); yy -= 0.5 + 0.9
    while yy > Y_STERN + 0.6:                                            # remaining length: more upright bays to the corner
        posts.append(("up", yy, 0.5)); yy -= 0.5 + 0.9
    posts.append(("up", Y_STERN + 0.4, 0.4))
    for kind, y0, w in posts:
        top_dy = lean if kind == "lean" else 0.0
        xo0, xo1 = side_x(y0, ZP0) - 0.005, side_x(y0, ZP1) - 0.005
        ring0 = [(s * (xo0 - 0.35), y0, ZP0 - 0.02), (s * xo0, y0, ZP0 - 0.02), (s * xo0, y0 - w, ZP0 - 0.02), (s * (xo0 - 0.35), y0 - w, ZP0 - 0.02)]
        ring1 = [(s * (xo1 - 0.35), y0 + top_dy, ZP1), (s * xo1, y0 + top_dy, ZP1), (s * xo1, y0 - w + top_dy, ZP1), (s * (xo1 - 0.35), y0 - w + top_dy, ZP1)]
        if s < 0:
            ring0, ring1 = ring0[::-1], ring1[::-1]
        st.rings([ring0, ring1], "M_Super")
# transom posts: centre 1.1, then 2.6 opening, 0.95 post, 2.1 opening, 0.4 corner (scaled to the published beam)
xe = side_x(Y_STERN + 0.2, ZP1)
xs_ = [(-0.55, 0.55)]
x = 0.55
for o, w in ((2.6 * 1.06, 0.95), (2.1 * 1.06, 0.4)):
    x += o
    xs_ += [(x, x + w), (-x - w, -x)]
    x += w
for x0, x1 in xs_:
    x0 = max(-xe, x0); x1 = min(xe, x1)
    st.box(((x0 + x1) / 2, Y_STERN + 0.2, (ZP0 + ZP1) / 2), (x1 - x0, 0.4, ZP1 - ZP0 + 0.04), "M_Super")
# ceiling beams every 1.2 m under the flight deck, back wall details
for k in range(int((WELL_Y0 - Y_STERN) / 1.2)):
    y = WELL_Y0 - 0.6 - k * 1.2
    w = side_x(y, ZP1) - 0.4
    st.box((0, y, ZP1 - 0.15), (2 * w, 0.15, 0.3), "M_Super")
st.build(parent=ROOT)
sw = Part("Stern_Winches")
for s in (-1, 1):
    c = Vector((s * 4.9, Y_STERN + 1.5, MAIN))
    for dx in (-0.7, 0.7):                                              # A-frame
        sw.cyl(c + Vector((dx, 0.4, 0)), c + Vector((dx, 0, 1.1)), 0.06, "M_FitDark", seg=6)
        sw.cyl(c + Vector((dx, -0.4, 0)), c + Vector((dx, 0, 1.1)), 0.06, "M_FitDark", seg=6)
    sw.cyl(c + Vector((-0.6, 0, 0.75)), c + Vector((0.6, 0, 0.75)), 0.25, "M_FitDark", seg=16)
    sw.cyl(c + Vector((-0.5, 0, 0.75)), c + Vector((0.5, 0, 0.75)), 0.28, "M_Wire", seg=16)
    sw.box(c + Vector((s * -1.1, 0, 0.3)), (0.5, 0.6, 0.6), "M_FitDark")
    for y in (-40.0, -44.5):                                            # bitts under the flight deck
        sw.cyl((s * 5.8, y, MAIN), (s * 5.8, y, MAIN + 0.6), 0.17, "M_Black", seg=12)
        sw.cyl((s * 5.8, y + 0.6, MAIN), (s * 5.8, y + 0.6, MAIN + 0.6), 0.17, "M_Black", seg=12)
fine(sw.build(parent=ROOT))

# ================================================================== forecastle (spec 3): windlass, mooring winches, stoppers, bollards, fairleads, vents
fd = Part("Deck_Fittings")


def bollard(part, x, y, z):
    part.box((x, y, z + 0.04), (0.55, 1.3, 0.08), "M_Black")
    for dy in (-0.35, 0.35):
        part.cyl((x, y + dy, z), (x, y + dy, z + 0.6), 0.175, "M_Black", seg=14)
        part.cyl((x, y + dy, z + 0.6), (x, y + dy, z + 0.66), 0.22, "M_Black", seg=14)


def drum_winch(part, c, d=1.5, w=1.5, wire=True):
    c = Vector(c)
    for s in (-1, 1):
        part.cyl(c + Vector((s * w / 2 - 0.04, 0, 0)), c + Vector((s * w / 2 + 0.04, 0, 0)), d / 2, "M_Black", seg=24)
        part.box(c + Vector((s * (w / 2 + 0.2), 0, -d / 2 + 0.35)), (0.3, 1.0, 0.8), "M_Black")
    part.cyl(c + Vector((-w / 2, 0, 0)), c + Vector((w / 2, 0, 0)), d / 2 - 0.2, "M_Wire" if wire else "M_Black", seg=24)
    part.box(c + Vector((0, 0, -d / 2 + 0.06)), (w + 0.8, 1.2, 0.12), "M_Black")


zf = z01(35.9)
c = Vector((0, 35.9, zf + 0.75))                                        # windlass: two gypsies with warping heads, motor box
fd.box(c + Vector((0, 0, -0.5)), (2.6, 1.6, 0.5), "M_Black")
for s in (-1, 1):
    fd.cyl(c + Vector((s * 0.55, 0, 0)), c + Vector((s * 0.95, 0, 0)), 0.7, "M_Black", seg=20)
    fd.cyl(c + Vector((s * 0.95, 0, 0)), c + Vector((s * 1.3, 0, 0)), 0.4, "M_Black", r1=0.3, seg=16)
fd.box(c + Vector((0, -0.4, 0.05)), (0.9, 0.8, 0.9), "M_Black", bevel=0.1)
for s in (-1, 1):
    drum_winch(fd, (s * kx(2.4), 31.7, z01(31.7) + 0.85))
    fd.box((s * 1.7, 38.6, z01(38.6) + 0.15), (0.4, 0.9, 0.3), "M_Black")                     # chain stoppers
    fd.cyl((s * 1.7, 38.6, z01(38.6)), (s * 0.9, 36.2, zf + 0.3), 0.07, "M_Chain", seg=6)      # chain to the gypsy
    fd.cyl((s * 1.7, 38.6, z01(38.6) + 0.1), (s * 1.9, 40.2, z01(40.2) - 0.3), 0.07, "M_Chain", seg=6)
    for y, x in ((33.4, 4.0), (27.8, 4.4), (-38.0, 0.0)):
        if x:
            bollard(fd, s * kx(x), y, z01(y))
    for y, x in ((30.1, 4.1),):                                        # roller fairleads
        p = Vector((s * kx(x), y, z01(y)))
        fd.box(p + Vector((0, 0, 0.15)), (0.4, 0.9, 0.3), "M_Black")
        fd.cyl(p + Vector((0, -0.25, 0.35)), p + Vector((0, 0.25, 0.35)), 0.15, "M_Black", seg=10)
    for y, x in ((33.0, 2.8), (22.7, 5.2)):                             # mushroom vents
        p = Vector((s * kx(x), y, z01(y)))
        fd.cyl(p, p + Vector((0, 0, 0.5)), 0.12, "M_White", seg=10)
        fd.lathe([(0.0, 0.5), (0.25, 0.5), (0.27, 0.55), (0.18, 0.68), (0.0, 0.7)], p, "M_White", seg=14)
    for y in (24.0, 18.0, 12.0, 4.0, -6.0):                             # lockers on the 01/02 decks
        pass
bollard(fd, 0.0, 47.2, z01(47.2))                                       # bow fairlead pair
# forward pylon on the 02 deck (spec 3)
fd.box((0, 14.3, D02 + 1.3), (1.0, 0.8, 2.6), "M_White", taper=(0.5, 0.5))
for x, y, z in ((kx(3.4), 20.4, D02), (kx(-3.4), 20.4, D02), (kx(3.4), 14.0, D02), (kx(-3.4), 14.0, D02),
                (kx(5.6), -26.0, MAIN), (kx(-5.6), -26.0, MAIN), (kx(5.6), -30.5, MAIN), (kx(-5.6), -30.5, MAIN)):
    fd.box((x, y, z + 0.35), (0.8, 1.2, 0.7), "M_White", bevel=0.04)                             # lockers
    fd.box((x, y + 0.61, z + 0.35), (0.6, 0.02, 0.5), "M_Fit")
fine(fd.build(parent=ROOT))

# ================================================================== anchors in black square pockets (spec 3); pocket recess in the hull texture
an = Part("Anchors")
for s in (-1, 1):
    y = 32.7; z = 2.7
    x = side_x(y, z)
    n = Vector((s, 0.0, 0.0))
    an.box((s * (x + 0.08), y, z - 0.1), (0.12, 0.5, 1.0), "M_Black")                          # shank
    an.box((s * (x + 0.12), y, z - 0.6), (0.2, 1.2, 0.3), "M_Black", bevel=0.08)             # flukes
    an.box((s * (x + 0.03), y, z), (0.05, 1.45, 1.55), "M_Black")                             # pocket bolster
an.build(parent=ROOT)

# ================================================================== stairs (spec 3)
sr = Part("Stairs")
stair(sr, (1.0, 23.4, D01), (1.0, 21.4, D02))                           # 01 -> 02 on the front of A
stair(sr, (kx(4.2) + 0.5, 23.0, D01), (kx(4.2) + 0.5, 20.6, D02))
stair(sr, (kx(2.2), 11.6, D02), (kx(2.2), 8.9, D03))                    # 02 -> 03 on the front of C
for s in (-1, 1):
    stair(sr, (s * kx(3.2), -17.2, D02), (s * kx(3.2), -14.4, D03))     # 02 -> 03 by the funnel casing
    stair(sr, (s * (kx(STRIP) - 0.7), -24.3, D01), (s * (kx(STRIP) - 0.7), -27.0, MAIN) if False else (s * (kx(STRIP) + 0.5), -27.2, MAIN))
    stair(sr, (s * (kx(2.6) + 0.5), -24.4, D01), (s * (kx(2.6) + 0.5), -21.6, D03 - 0.25))  # to the aft tower roof
fine(sr.build(parent=ROOT))

# ================================================================== rails (spec 3): 1.0 m stanchion rails; panel rails on forecastle and flight deck
rl = Part("Rails")


def panel_rail(part, pts, h=1.0, L=2.0):
    """Rounded-corner loop panels 2.0 long with two inner bars (forecastle, flight deck)."""
    seg = []
    for a, b in zip(pts[:-1], pts[1:]):
        a = Vector(a); b = Vector(b)
        n = max(1, int(round((b - a).length / L)))
        for k in range(n):
            seg.append((a.lerp(b, k / n), a.lerp(b, (k + 1) / n)))
    for a, b in seg:
        d = (b - a); ln = d.length; d.normalize()
        a2, b2 = a + d * 0.06, b - d * 0.06
        r = 0.15
        loop = []
        for cx, cz, a0 in ((1, 1, 0), (0, 1, 90), (0, 0, 180), (1, 0, 270)):
            for i in range(4):
                ang = math.radians(a0 + 90 * i / 3)
                base_ = (b2 - d * r) if cx else (a2 + d * r)
                loop.append(base_ + d * (r * math.cos(ang)) + Vector((0, 0, (h - r if cz else 0.05 + r) + r * math.sin(ang))))
        for p0, p1 in zip(loop, loop[1:] + loop[:1]):
            part.cyl(p0, p1, 0.035, "M_Fit", seg=5, cap0=False, cap1=False)
        for z in (0.4, 0.7):
            part.cyl(a2 + Vector((0, 0, z)), b2 + Vector((0, 0, z)), 0.022, "M_Fit", seg=4, cap0=False, cap1=False)
        part.cyl(a + Vector((0, 0, 0)), a + Vector((0, 0, 0.1)), 0.03, "M_Fit", seg=5)


for s in (-1, 1):
    # forecastle: from the bulwark end aft to block B
    pts = [(s * (hb_de(y) - 0.12), y, z01(y)) for y in np.linspace(45.8, 13.4, 17)]
    panel_rail(rl, pts)
    # flight deck edge and transom
    pts = [(s * (side_x(y, 5.8) - 0.12), y, D01) for y in np.linspace(WELL_Y0, Y_STERN + 0.15, 7)] + [(s * 0.3, Y_STERN + 0.15, D01)]
    panel_rail(rl, pts)
    # fillet edge and centre strip edges over the wells
    pts = [(s * (kx(STRIP) - 0.1), y, D01) for y in np.linspace(-24.0, -32.0, 5)]
    rail(rl, pts, h=1.0, spacing=1.5)
    # boat well outer edge (main deck hull top): rails only
    rail(rl, [(s * (side_x(y, MAIN) - 0.12), y, MAIN) for y in np.linspace(WELL_Y1 + 0.2, WELL_Y0, 9)], h=1.0, spacing=1.5)
    # 02 deck edges round A, the link and the platform; 03 deck edges; wheelhouse roof; aft tower roof; cabin roof
    rail(rl, [(s * (kx(4.2) - 0.1), 21.2, D02), (s * (kx(4.2) - 0.1), 13.4, D02), (s * (hb_de(13.3) - 0.1), 13.3, D02), (s * (hb_de(11.4) - 0.1), 11.4, D02)], h=1.0, spacing=1.5)
    rail(rl, [(s * (hw - 0.1), y, D03) for hw, y in ((hb_de(0) + 0.15, 8.8), (hb_de(0) + 0.15, -7.0))], h=1.0, spacing=1.5)
    rail(rl, [(s * (hb_de(y) - 0.1), y, D02) for y in (-13.9, -17.1)] + [(s * kx(2.6), -17.1, D02)], h=1.0, spacing=1.5)
    rail(rl, [(s * (kx(2.5) + 0.15), y, D03) for y in (-7.2, -17.1)], h=1.0, spacing=1.5)
    rail(rl, [(s * (kx(3.6) - 0.1), y, D03) for y in (-16.7, -23.9)], h=1.0, spacing=1.5)
    rail(rl, [(s * (kx(2.3) - 0.05), y, 14.2) for y in (-18.4, -22.8)], h=1.0, spacing=1.5)
    rail(rl, [(s * (WH + 0.1), y, D04) for y in (3.0, -3.8)], h=1.0, spacing=1.5)
rail(rl, [(-hb_de(0) - 0.05, 8.85, D03), (hb_de(0) + 0.05, 8.85, D03)], h=1.0, spacing=1.5)
rail(rl, [(-kx(4.2) + 0.1, 21.2, D02), (kx(4.2) - 0.1, 21.2, D02)], h=1.0, spacing=1.5)
rail(rl, [(-WH - 0.1, -3.8, D04), (WH + 0.1, -3.8, D04)], h=1.0, spacing=1.5)
rail(rl, [(-kx(3.6) + 0.1, -23.9, D03), (kx(3.6) - 0.1, -23.9, D03)], h=1.0, spacing=1.5)
fine(rl.build(parent=ROOT))

# ================================================================== staffs and flags (spec 3): jack staff at the stem, ensign staff at the stern
sf = Part("Staffs")


def flag(part, top, w, h, along=Vector((0, -1, 0))):
    """PRC flag: gently waving sheet flying from the staff (two-sided)."""
    top = Vector(top)
    rows = []
    for i in range(9):
        u = i / 8
        off = along * (w * u) + Vector((0.08 * math.sin(u * math.pi * 2.2) * u, 0, -0.05 * u))
        rows.append([top + off + Vector((0, 0, -h * v)) for v in (0.0, 0.5, 1.0)])
    for r0, r1 in zip(rows[:-1], rows[1:]):
        for j in range(2):
            part.face([r0[j], r1[j], r1[j + 1], r0[j + 1]], "M_Flag")
            part.face([r0[j + 1], r1[j + 1], r1[j], r0[j]], "M_Flag")


js = Vector((0, 48.3, z01(48.3) + 0.5))
sf.cyl(js, js + Vector((0, 0, 2.2)), 0.05, "M_Fit", r1=0.03, seg=8)
fl = Part("Flag_Jack")
flag(fl, js + Vector((0, 0, 2.15)), 0.9, 0.6)
fl.build(parent=ROOT)
es = Vector((0, Y_STERN + 0.4, D01))
sf.cyl(es, es + Vector((0, 0, 7.5)), 0.07, "M_Fit", r1=0.035, seg=8)
sf.lathe([(0.0, 0.0), (0.09, 0.0), (0.09, 0.08), (0.0, 0.12)], es + Vector((0, 0, 7.5)), "M_Yellow", seg=10)
fl = Part("Flag_Ensign")
flag(fl, es + Vector((0, 0, 7.4)), 2.9, 1.9)
fl.build(parent=ROOT)
fine(sf.build(parent=ROOT))

# ================================================================== helo spot, lanes
empty("Spot_1", (0, -40.8, D01), ROOT)
empty("Helo_Spot", (0, -40.8, D01), ROOT)
print("fittings done")
