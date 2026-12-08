# Type 056A fittings (spec 3-6): pilothouse glazing, doors and roof gear, mast tower platforms, cruciform yards, pole
# mast, nav radars (spinners), funnel louvres and uptakes, aft bulkhead with the two roll-up torpedo shutters and the
# torpedo compartments (fixed triple tubes facing outboard through top-hinged hull flaps), aft roof gear, mount sockets
# (no weapon or big-sensor geometry: modules are fitted in game), fixed decoy tube clusters, boat bay shutters, transom
# VDS opening, grilles, forecastle gear, rails, flight deck nets, anchor, emitters and spots.
# Rig conventions (ships/ModelRig.cs): X_Cover_* hinged (open_deg about local X, group X); X_Slide_* slides (lift_m along
# local up, win0..win1 = part of the group's 0-1 value it moves over); X_Rot spinners.
import math
import numpy as np
from mathutils import Vector
import bpy
from jdlib import (Part, empty, deck_z, hb_de, wall_x, rotm, LEAN, TL, transom_y, hull_hb, fine, plate, sq, rail,
                   frame_from_normal, under, cover, FLIGHT_DECK, WELL_DECK, BRIDGE_DECK, AFT_ROOF, BULKHEAD, AFT_FRONT,
                   TORP_BAY, TDOOR, TPORT, TUBE, BOATBAY, PILOT_ROOF, a_front_y, a_side_end, A_BASE, A_CX, T32)
from mountlib import socket

ROOT = bpy.data.objects["Jiangdao"]
T8 = math.tan(math.radians(8))
from jdlib import FUN_TOP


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


def navradar(name, base, bar_len=1.8, post=0.5):
    """Small navigation radar: gearbox on a post, slotted white bar spinning about up (X_Rot)."""
    e = empty(name, base, ROOT)
    p = Part(name + "_Base")
    p.cyl(base, Vector(base) + Vector((0, 0, post)), 0.16, "M_Fit", seg=12)
    p.box(Vector(base) + Vector((0, 0, post + 0.12)), (0.45, 0.4, 0.24), "M_Fit", bevel=0.04)
    fine(p.build(parent=e, pivot=base))
    rot = empty(name + "_Rot", Vector(base) + Vector((0, 0, post + 0.24)), e)
    q = Part(name + "_Bar")
    c = Vector(base) + Vector((0, 0, post + 0.38))
    q.box(c, (bar_len, 0.22, 0.26), "M_White", bevel=0.05)
    q.box(c + Vector((0, 0.115, 0)), (bar_len * 0.95, 0.02, 0.18), "M_FitDark")
    q.cyl(c - Vector((0, 0, 0.13)), c - Vector((0, 0, 0.15)), 0.1, "M_Fit", seg=10)
    fine(q.build(parent=rot, pivot=Vector(base) + Vector((0, 0, post + 0.24))))


# ================================================================== pilothouse glazing (spec 5): band Z 8.25 .. 9.62 (critic 1: taller panes, ref10)
PB = [(-3.9, 14.5), (3.9, 14.5), (3.4, 19.5), (2.2, 22.2), (-2.2, 22.2), (-3.4, 19.5)]
from jdlib import offset_poly
ZG = 8.82
band = offset_poly(PB, T8 * (8.25 - BRIDGE_DECK) + 0.14)
gl = Part("Bridge_Glass")
fr_ = Part("Bridge_Window_Frames")


def window(c, n, w, h):
    plate(gl, c, n, sq(w, h), 0.02, "M_Glass")
    x, y, nn = frame_from_normal(n)
    for cu, cv, fw, fh in ((0, h / 2, w + 0.08, 0.04), (0, -h / 2, w + 0.08, 0.04), (w / 2, 0, 0.04, h), (-w / 2, 0, 0.04, h)):
        plate(fr_, Vector(c) + x * cu + y * cv, n, sq(fw, fh), 0.035, "M_Rubber")
    plate(fr_, Vector(c) + nn * 0.03 + x * (w * 0.15) - y * 0.1, n, sq(0.03, h * 0.6), 0.02, "M_Black")    # wiper


def seg_windows(a, b, nwin, w, h, z=ZG):
    a = Vector((a[0], a[1], z)); b = Vector((b[0], b[1], z))
    t = (b - a); L = t.length; t.normalize()
    n = Vector((t.y, -t.x, 0)).normalized()                          # outward for a CCW ring
    for k in range(nwin):
        window(a.lerp(b, (k + 0.5) / nwin) + n * 0.015, n, min(w, L / nwin - 0.18), h)


seg_windows(band[3], band[4], 5, 1.3, 1.0)                           # front
seg_windows(band[2], band[3], 1, 1.3, 1.0)                           # starboard corner facet
seg_windows(band[4], band[5], 1, 1.3, 1.0)
for s in (-1, 1):                                                       # 2 on each side forward of the door
    a = band[2] if s > 0 else band[5]
    b = band[1] if s > 0 else band[0]
    aa = Vector(a); bb = Vector(b); d = (bb - aa).normalized()
    p0 = aa + d * 0.8; p1 = aa + d * 2.9
    seg_windows(p0 if s > 0 else p1, p1 if s > 0 else p0, 2, 1.3, 1.0)
gl.build(parent=ROOT)
fine(fr_.build(parent=ROOT))

# eyebrow over the window band
eb = Part("Bridge_Eyebrow")
top = offset_poly(PB, T8 * (9.4 - BRIDGE_DECK) - 0.16)
eb.rings([[(x, y, 9.4) for x, y in top], [(x, y, 9.4) for x, y in offset_poly(top, -0.12)],
          [(x, y, 9.28) for x, y in offset_poly(top, -0.12)]], "M_Super", cap0=False, cap1=False)
eb.build(parent=ROOT)

# ================================================================== doors, ladders, wall gear on the bridge and tower
dr = Part("Doors")
for s in (-1, 1):
    # pilothouse side doors at Y 16
    p0 = Vector(PB[1]) if s > 0 else Vector(PB[0]); p1 = Vector(PB[2]) if s > 0 else Vector(PB[5])
    t = (p1 - p0).normalized(); n2 = Vector((s * abs(t.y), -s * abs(t.x) if s > 0 else s * abs(t.x), 0))
    yd = 16.0; f = (yd - p0.y) / (p1.y - p0.y); xd = p0.x + (p1.x - p0.x) * f - s * T8 * 1.0
    n = Vector((s * 1.0, -(p1.x - p0.x) * s / (p1.y - p0.y) * 0 + 0.0, T8)).normalized()
    door(dr, Vector((xd + s * 0.004, yd, BRIDGE_DECK + 1.0)), n, 0.7, 1.8)
    # lower forward deckhouse corner facet doors (ref9, ref10)
    z = A_BASE + 1.05
    xs, ys = a_side_end(z)
    yf = a_front_y(z)
    c = Vector(((A_CX + xs) / 2 * s, (yf + ys) / 2, z))
    nn = Vector((s * (yf - ys), xs - A_CX, (xs - A_CX) * T32)).normalized()
    door(dr, c + nn * 0.004, nn, 0.7, 1.8)
    # tower: door at the well deck on each side aft
    door(dr, Vector((s * (2.6 - math.tan(math.atan(1.0 / 6.3)) * 1.0 + 0.01), 9.0, WELL_DECK + 1.0)), Vector((s * 6.3, 0, 1.0)).normalized(), 0.7, 1.8)
    # aft deckhouse front face in the well, one each side (ref4)
    door(dr, Vector((s * 3.6, AFT_FRONT + 0.004, WELL_DECK + 0.98)), Vector((0, 1, 0)), 0.7, 1.8)
door(dr, Vector((1.0 + 0.004, -14.5, AFT_ROOF + 1.0)), Vector((1, 0, 0.12)).normalized(), 0.6, 1.6)   # radar pylon
fine(dr.build(parent=ROOT))

lb = Part("Ladders")
for s in (-1, 1):
    ladder(lb, (s * 3.0, 14.3, WELL_DECK), (s * 3.0, 14.3, PILOT_ROOF + 0.9), out=Vector((0, -1, 0)))
ladder(lb, (-1.0, 11.0, PILOT_ROOF), (-1.0, 11.0, 12.3 + 0.9), out=Vector((0, 1, 0)))
ladder(lb, (4.1, AFT_FRONT + 0.25, WELL_DECK), (4.1, AFT_FRONT + 0.25, AFT_ROOF + 0.9), out=Vector((0, 1, 0)))
ladder(lb, (0.0, 6.0, 12.3), (0.0, 6.6, 16.8 + 0.9), out=Vector((0, -1, 0)))
fine(lb.build(parent=ROOT))

# wall boxes, vent plates, extinguishers on the tower, funnel and front of block A (critic lesson: bare walls read as obelisks)
wb = Part("Wall_Boxes")
rng = np.random.default_rng(56)
for s in (-1, 1):
    for k in range(7):
        y = 6.2 + k * 1.15; z = WELL_DECK + 1.2 + (k % 3) * 0.9
        hx = 2.6 - (z - WELL_DECK) * (1.0 / 6.3)
        w, h = (0.5, 0.6) if k % 2 else (0.7, 0.45)
        plate(wb, Vector((s * (hx + 0.004), y, z)), Vector((s * 6.3, 0, 1.0)).normalized(), sq(w, h), 0.08,
              "M_Louvre" if k % 3 == 1 else "M_Fit")
    for k in range(4):
        y = -6.0 + k * 1.4; z = WELL_DECK + 1.3 + (k % 2) * 0.8
        from jdlib import funnel_rect, funnel_normals
        hx = funnel_rect(z)[2]; _n = funnel_normals()[0]
        plate(wb, Vector((s * (hx + 0.004), y, z)), Vector((s * _n.x, 0, _n.z)), sq(0.55, 0.5), 0.07,
              "M_Louvre" if k == 1 else "M_Fit")
    wb.cyl((s * 2.0, 0.7, WELL_DECK), (s * 2.0, 0.7, WELL_DECK + 0.75), 0.13, "M_Red", seg=10)
    wb.lathe([(0.13, 0), (0.08, 0.1), (0.0, 0.12)], (s * 2.0, 0.7, WELL_DECK + 0.75), "M_Red", seg=10)
    for k in range(3):
        z = A_BASE + 0.9 + k * 0.9
        y = a_front_y(z) + 0.004
        plate(wb, Vector((s * (0.4 + 0.45 * k), y, z)), Vector((0, 1.0, T32)).normalized(), sq(0.45, 0.4), 0.06,
              "M_Red" if k == 0 else "M_Fit")
fine(wb.build(parent=ROOT))

# ================================================================== pilothouse roof gear, railings (spec 6)
pr = Part("Pilothouse_Roof_Gear")
pr.cyl((0, 18.3, PILOT_ROOF), (0, 18.3, PILOT_ROOF + 0.4), 0.18, "M_Fit", seg=12)
pr.cyl((0, 18.3, PILOT_ROOF + 0.4), (0, 18.3, PILOT_ROOF + 1.0), 0.55, "M_Radome", seg=28)
pr.lathe([(0.55, PILOT_ROOF + 1.0), (0.42, PILOT_ROOF + 1.14), (0.0, PILOT_ROOF + 1.18)], (0, 18.3, 0), "M_Radome", seg=28)
for x, y in ((-1.6, 20.6), (1.6, 20.6), (-2.6, 16.0)):
    pr.cyl((x, y, PILOT_ROOF), (x, y, PILOT_ROOF + 0.3), 0.08, "M_Fit", seg=8)
    pr.dome((x, y, PILOT_ROOF + 0.3), 0.2, 0.22, "M_Radome", seg=16, skirt=0.05)
for s in (-1, 1):                                                       # searchlights on posts
    x, y = s * 2.3, 16.2
    pr.cyl((x, y, PILOT_ROOF), (x, y, PILOT_ROOF + 1.2), 0.07, "M_Fit", seg=8)
    pr.cyl((x, y - 0.2, PILOT_ROOF + 1.4), (x, y + 0.25, PILOT_ROOF + 1.4), 0.2, "M_Fit", seg=14)
    pr.cyl((x, y + 0.25, PILOT_ROOF + 1.4), (x, y + 0.27, PILOT_ROOF + 1.4), 0.17, "M_Glass", seg=14)
    pr.box((s * 1.2, 21.6, PILOT_ROOF + 1.08), (0.22, 0.2, 0.18), "M_Fit")    # floodlight / camera on the front rail
for x, y, L in ((-3.0, 15.0, 4.0), (3.0, 15.0, 4.0), (-1.9, 21.4, 2.5), (1.9, 21.4, 2.5), (-3.1, 19.0, 6.0), (3.1, 19.0, 3.0)):
    whip(pr, x, y, PILOT_ROOF, L)
fine(pr.build(parent=ROOT))

rl = Part("Rails")
rt = offset_poly(PB, T8 * (PILOT_ROOF - BRIDGE_DECK) + 0.25)
rail(rl, [(x, y, PILOT_ROOF) for x, y in rt[1:] + rt[:1]], h=1.0, spacing=1.5)
for s in (-1, 1):
    # side walk on the bridge deck either side of the pilothouse
    rail(rl, [(s * (wall_x(y, BRIDGE_DECK) - 0.12), y, BRIDGE_DECK) for y in np.linspace(13.2, 20.0, 5)], h=1.0, spacing=1.5)
    # forecastle sides from the bridge front to the end of the bulwark
    rail(rl, [(s * (wall_x(y, deck_z(y) + 0.95) - 0.1), y, deck_z(y) + 0.95) for y in (24.4, 25.6, 26.6)], h=0.4, spacing=1.2, wires=())
    # aft deckhouse roof edges
    rail(rl, [(s * (wall_x(y, AFT_ROOF) - 0.12), y, AFT_ROOF) for y in np.linspace(-22.2, -8.8, 7)], h=1.1, spacing=1.5)
    # shoulder platform
    rail(rl, [(s * 1.5, 11.1, 12.3), (s * 1.5, 14.2, 12.3)], h=1.0, spacing=1.0)
    # well side tops
    rail(rl, [(s * (wall_x(y, BRIDGE_DECK) - 0.1), y, BRIDGE_DECK) for y in np.linspace(-7.2, 12.8, 9)], h=0.45, spacing=1.6, wires=())
rail(rl, [(-1.5, 14.2, 12.3), (1.5, 14.2, 12.3)], h=1.0, spacing=1.0)
rail(rl, [(-3.6, AFT_FRONT + 0.1, AFT_ROOF), (-3.2, AFT_FRONT + 0.1, AFT_ROOF)], h=1.1)
rail(rl, [(2.6, AFT_FRONT + 0.1, AFT_ROOF), (3.7, AFT_FRONT + 0.1, AFT_ROOF)], h=1.1)
fine(rl.build(parent=ROOT))

# ================================================================== mast: shoulder platform, top platform, cruciform yards, pole
mp = Part("Mast_Platforms")
mp.box((0, 7.9, 16.9), (2.6, 3.2, 0.2), "M_DeckTop")
mpr = Part("Mast_Rails")
rail(mpr, [(-1.3, 6.3, 17.0), (1.3, 6.3, 17.0), (1.3, 9.5, 17.0), (-1.3, 9.5, 17.0), (-1.3, 6.3, 17.0)], h=0.9, spacing=1.0)
YZ = 16.8
for s in (-1, 1):
    bar(mp, (s * 1.2, 7.9, YZ - 0.25), (s * 3.6, 7.9, YZ - 0.1), 0.3, 0.3, "M_Super", side=Vector((0, 1, 0)))
    mp.box((s * 2.4, 7.9, YZ - 0.02), (0.9, 0.9, 0.1), "M_DeckTop")     # radar platform on the yard
    for k in range(3):                                                   # upright dipoles at the tip
        mp.cyl((s * (3.3 + 0.1 * k), 7.9, YZ - 0.1), (s * (3.3 + 0.1 * k), 7.9, YZ + 1.0 + 0.2 * k), 0.025, "M_Fit", seg=5)
    mp.cyl((s * 3.6, 7.9, YZ - 1.2), (s * 3.6, 7.9, YZ - 0.1), 0.03, "M_Fit", seg=5)
for d in (-1, 1):                                                        # fore-and-aft yard
    bar(mp, (0, 7.9 + d * 1.4, YZ - 0.05), (0, 7.9 + d * 2.8, YZ - 0.05), 0.3, 0.3, "M_Super")
# side brackets with sensor heads at Z 13.5 .. 14.5 (ref8), red horn on the port side
for s in (-1, 1):
    hx = 1.45 - (13.8 - 12.25) * 0.55 / 4.55
    mp.box((s * (hx + 0.35), 8.6, 13.6), (0.7, 0.3, 0.12), "M_Super")
    mp.box((s * (hx + 0.55), 8.6, 13.95), (0.4, 0.45, 0.6), "M_Fit", bevel=0.06)
mp.box((-(1.45 - (13.8 - 12.25) * 0.55 / 4.55 + 0.55), 8.6, 14.38), (0.25, 0.3, 0.25), "M_Red", taper=(0.6, 0.6))
# shoulder platform gear: EO ball on a post (ref11)
mp.cyl((-1.1, 13.4, 12.3), (-1.1, 13.4, 12.9), 0.1, "M_Fit", seg=10)
mp.lathe([(0.0, -0.25), (0.18, -0.2), (0.25, 0.0), (0.18, 0.2), (0.0, 0.25)], (-1.1, 13.4, 13.15), "M_Fit", seg=18)
mp.cyl((-1.1, 13.6, 13.15), (-1.1, 13.66, 13.15), 0.08, "M_Glass", seg=12)
mp.build(parent=ROOT)
fine(mpr.build(parent=ROOT))
pm = Part("Pole_Mast")
pa, pb = Vector((0, 7.0, 16.8)), Vector((0, 7.0 - 6.7 * math.tan(math.radians(5)), 23.5))
pm.rings([[pa + Vector((x, y, 0)) for x, y in sq(0.5)], [pb + Vector((x, y, 0)) for x, y in sq(0.25)]], "M_Super")
for z, w in ((19.6, 1.2), (21.8, 0.9)):
    f = (z - 16.8) / 6.7
    c = pa.lerp(pb, f)
    pm.box(c, (w, 0.6, 0.08), "M_DeckTop")
    for s in (-1, 1):
        pm.cyl(c + Vector((s * (w / 2 - 0.1), 0.15, 0.04)), c + Vector((s * (w / 2 - 0.1), 0.15, 0.3)), 0.06, "M_LampRed" if s < 0 else "M_LampGreen", seg=8)
        pm.cyl(c + Vector((s * 0.3, -0.15, 0.04)), c + Vector((s * 0.3, -0.15, 0.45)), 0.1, "M_Radome", seg=10)
for z, w in ((18.4, 1.6), (20.7, 1.1), (22.7, 0.7)):                    # stepped crosstrees with stubs and lamps (critic 2, ref2/ref8)
    c = pa.lerp(pb, (z - 16.8) / 6.7)
    bar(pm, c + Vector((-w / 2, 0, 0)), c + Vector((w / 2, 0, 0)), 0.08, 0.08, "M_Super", side=Vector((0, 1, 0)))
    for s_ in (-1, 1):
        pm.cyl(c + Vector((s_ * (w / 2 - 0.05), 0, 0.04)), c + Vector((s_ * (w / 2 - 0.05), 0, 0.7)), 0.02, "M_Fit", seg=5)
    pm.box(c + Vector((0, 0.2, -0.15)), (0.18, 0.12, 0.18), "M_Red")
    pm.box(c + Vector((0, -0.16, 0)), (0.25, 0.06, 0.9), "M_Fit")              # ladder strip
pm.cyl(pb, pb + Vector((0, 0, 2.0)), 0.04, "M_Fit", r1=0.015, seg=6)
pm.cyl(pb + Vector((0, 0, -0.05)), pb + Vector((0, 0, 0.2)), 0.1, "M_Light", seg=8)
fine(pm.build(parent=ROOT))
# signal halyards from the yard arms down to the well deck aft of the tower (thin dark lines)
hl = Part("Halyards")
for s in (-1, 1):
    for k in range(7):
        a = Vector((s * (0.8 + 0.4 * k), 7.9, YZ - 0.15))
        b = Vector((s * (0.95 * (0.8 + 0.4 * k)), 2.0 - 0.12 * k, WELL_DECK + 1.2))   # critic 2: near-parallel sheet, not a fan
        hl.cyl(a, b, 0.02, "M_FitDark", seg=4, cap0=False, cap1=False)   # critic 1: 12 mm lines aliased into beads
    hl.box((s * 2.3, 0.6, WELL_DECK + 0.6), (0.9, 1.5, 0.12), "M_Fit")
fine(hl.build(parent=ROOT))
navradar("NavRadar_P", (-2.4, 7.9, YZ + 0.03), 1.8, 0.35)
navradar("NavRadar_S", (2.4, 7.9, YZ + 0.03), 1.8, 0.35)
navradar("NavRadar_Aft", (0, -14.5, 12.0), 2.6, 0.4)

# ================================================================== funnel: louvres, uptakes, emitters (spec 5)
fl = Part("Funnel_Louvres")
from jdlib import funnel_rect, funnel_normals
nS, nA, nF = funnel_normals()
for s in (-1, 1):
    ns = Vector((s * nS.x, nS.y, nS.z))
    for k in range(2):
        for j in range(2):
            y = -4.75 + k * 2.5; z = 11.45 + j * 1.25
            hx = funnel_rect(z)[2]
            plate(fl, Vector((s * (hx + 0.004), y, z)), ns, sq(1.2, 0.9), 0.03, "M_LouvreDark")
    plate(fl, Vector((s * (funnel_rect(8.2)[2] + 0.004), -3.4, 8.2)), ns, sq(0.6, 1.6), 0.03, "M_Louvre")
for x in (-0.6, 0.6):
    plate(fl, Vector((x, funnel_rect(12.2)[0] - 0.004, 12.2)), nA, sq(1.1, 0.9), 0.02, "M_Portal")
    plate(fl, Vector((x, funnel_rect(11.1)[0] - 0.004, 11.1)), nA, sq(1.1, 0.9), 0.03, "M_LouvreDark")
for k in range(4):
    x = -1.65 + k * 1.1
    plate(fl, Vector((x, funnel_rect(9.2)[0] - 0.004, 9.2)), nA, sq(0.85, 1.6), 0.03, "M_Louvre")
fl.build(parent=ROOT)
up = Part("Funnel_Uptakes")
for x in (-0.8, 0.8):
    a = Vector((x, -3.4, FUN_TOP - 1.25)); b = Vector((x, -3.9, FUN_TOP + 0.15))
    up.cyl(a, b, 0.5, "M_Exhaust", seg=24)
    up.cyl(b - Vector((0, 0, 0.02)), b + Vector((0, -0.02, 0.01)), 0.42, "M_Soot", seg=24)
up.build(parent=ROOT)
for i, x in enumerate((-0.8, 0.8)):
    empty(f"Exhaust_{i + 1}", (x, -3.9, FUN_TOP + 0.1), ROOT)

# ================================================================== mount sockets (spec 4); weapons/sensors made elsewhere
GUN_Z = deck_z(28.0) + 0.45
gp = Part("Mount_Seats")
gp.lathe([(1.7, deck_z(28.0) - 0.05), (1.7, GUN_Z - 0.08), (1.62, GUN_Z), (0.0, GUN_Z)], (0, 28.0, 0), "M_GunPlinth", seg=48)
gp.lathe([(1.3, AFT_ROOF), (1.3, AFT_ROOF + 0.12), (0.0, AFT_ROOF + 0.12)], (0, -19.8, 0), "M_Fit", seg=40)
for x, y in ((-3.0, -9.8), (3.2, -10.6)):
    gp.lathe([(0.45, AFT_ROOF), (0.45, AFT_ROOF + 0.5), (0.0, AFT_ROOF + 0.5)], (x, y, 0), "M_Fit", seg=24)
for s in (-1, 1):
    gp.lathe([(0.75, WELL_DECK), (0.75, WELL_DECK + 0.25), (0.0, WELL_DECK + 0.25)], (s * 3.7, 9.6, 0), "M_Fit", seg=28)
gp.lathe([(0.85, 12.3), (0.85, 12.6), (0.0, 12.6)], (0, 12.6, 0), "M_Fit", seg=28)
gp.cyl((0, 8.6, 17.0), (0, 8.6, 17.7), 0.5, "M_Fit", seg=20)              # search radar pedestal
for y in (3.8, 1.6):                                                      # missile canister frame footings
    for s in (-1, 1):
        gp.box((s * 2.2, y, WELL_DECK + 0.15), (0.5, 1.4, 0.3), "M_Fit")
gp.build(parent=ROOT)
ym = Part("Deck_Rings")
ring_mark(ym, 0, 28.0, deck_z(28.0), 3.0)
ring_mark(ym, 0, -19.8, AFT_ROOF, 2.2)
for x, y, r in ((-3.1, -17.6, 0.7), (3.3, -13.2, 0.7), (0.6, -11.5, 1.3)):
    ring_mark(ym, x, y, AFT_ROOF, r)
fine(ym.build(parent=ROOT))

socket("Gun76", (0, 28.0, GUN_Z), "ak176", 0, ROOT)                                  # 76 mm (AK-176M module stands in for H/PJ-26)
socket("HHQ10", (0, -19.8, AFT_ROOF + 0.12), "hhq10", 180, ROOT)                     # refs show the 8-cell launcher
socket("YJ83_Fwd", (0, 3.8, WELL_DECK + 0.3), "yj83_twin", 270, ROOT, preview=False)
socket("YJ83_Aft", (0, 1.6, WELL_DECK + 0.3), "yj83_twin", 90, ROOT, preview=False)
socket("Gun30_P", (-3.7, 9.6, WELL_DECK + 0.25), "hpj17", 0, ROOT, preview=False)
socket("Gun30_S", (3.7, 9.6, WELL_DECK + 0.25), "hpj17", 0, ROOT, preview=False)
socket("Radar_Search", (0, 8.6, 17.7), "type360", 0, ROOT, preview=False)
socket("Director_FC", (0, 12.6, 12.6), "tr47c", 0, ROOT, preview=False)
socket("Satcom_P", (-3.0, -9.8, AFT_ROOF + 0.5), "satcom_dome", 0, ROOT, preview=False)
socket("Satcom_S", (3.2, -10.6, AFT_ROOF + 0.5), "satcom_dome", 0, ROOT, preview=False)

# ================================================================== fixed decoy tube clusters in the well (ref4, ref8)
dc = Part("Decoy_Clusters")
for s in (-1, 1):
    # low cluster: 2 x 3 tubes, 0.25 diameter x 1.6, near level, firing aft-outboard (heading 135 / 225)
    c0 = Vector((s * 3.9, -7.6, WELL_DECK + 0.55))
    d = Vector((s * 0.7071, -0.7071, 0.1)).normalized()
    side = Vector((0, 0, 1)).cross(d).normalized()
    dc.box(c0 - Vector((0, 0, 0.3)), (0.7, 0.7, 0.5), "M_Fit")
    for i in range(3):
        for j in range(2):
            p = c0 + side * (i - 1) * 0.27 + Vector((0, 0, (j - 0.5) * 0.27))
            dc.cyl(p - d * 0.8, p + d * 0.8, 0.125, "M_Fit", seg=12, cap1=False)
            dc.cyl(p + d * 0.78, p + d * 0.79, 0.1, "M_Black", seg=12)
    for t in (-0.4, 0.4):
        dc.box(c0 + d * t, (0.1, 0.1, 0.7) if False else (0.95, 0.95, 0.06), "M_White", yaw=-s * 45)
    # high cluster: 8 thin tubes at 50 deg elevation, firing abeam (heading 090 / 270)
    c1 = Vector((s * 4.0, -1.6, WELL_DECK + 0.5))
    d = Vector((s * math.cos(math.radians(50)), 0, math.sin(math.radians(50))))
    dc.box(c1 - Vector((0, 0, 0.25)), (0.6, 0.9, 0.4), "M_Fit")
    for i in range(4):
        for j in range(2):
            p = c1 + Vector((0, (i - 1.5) * 0.16, 0)) + Vector((-s * math.sin(math.radians(50)), 0, math.cos(math.radians(50)))) * (j - 0.5) * 0.16
            dc.cyl(p - d * 0.65, p + d * 0.65, 0.065, "M_Fit", seg=8, cap1=False)
            dc.cyl(p + d * 0.63, p + d * 0.64, 0.05, "M_Black", seg=8)
fine(dc.build(parent=ROOT))

# ================================================================== life rafts, lifebuoys (spec 6)
lr = Part("Life_Rafts")
for k in range(3):
    raft(lr, -(wall_x(5.0, WELL_DECK) - 0.75), 3.8 + k * 1.4, WELL_DECK)
for k in range(2):
    raft(lr, wall_x(5.0, WELL_DECK) - 0.75, 4.3 + k * 1.4, WELL_DECK)
lifebuoy(lr, Vector((2.2 + 0.03, 11.5, WELL_DECK + 1.6)), Vector((1, 0, 0.16)).normalized())
# (critic 2: no lifebuoy on the bulkhead - it hung over the port shutter opening)
fine(lr.build(parent=ROOT))

# ================================================================== aft bulkhead: windows, torpedo shutter frames, clutter
bf = Part("Bulkhead_Fittings")
nb = Vector((0, -1, 0))
BY = BULKHEAD - 0.004
for x in (-0.65, 0.65):
    plate(bf, Vector((x, BY, 7.05)), nb, sq(1.15, 0.9), 0.03, "M_Glass")
    plate(bf, Vector((x, BY, 7.6)), nb, sq(1.3, 0.12), 0.25, "M_Bulkhead")          # visor strip
    for cu, cv, fw, fh in ((0, 0.47, 1.25, 0.06), (0, -0.47, 1.25, 0.06), (0.6, 0, 0.06, 0.9), (-0.6, 0, 0.06, 0.9)):
        plate(bf, Vector((x + cu, BY, 7.05 + cv)), nb, sq(fw, fh), 0.06, "M_Bulkhead")
for s in (-1, 1):
    xc = s * (TDOOR["x0"] + TDOOR["x1"]) / 2; w = TDOOR["x1"] - TDOOR["x0"]
    for cu, cv, fw, fh in ((0, TDOOR["z1"] + 0.06, w + 0.24, 0.12), (w / 2 + 0.06, -0.0, 0.12, TDOOR["z1"] - TDOOR["z0"]),
                           (-w / 2 - 0.06, 0, 0.12, TDOOR["z1"] - TDOOR["z0"])):
        plate(bf, Vector((xc + cu, BY, (TDOOR["z0"] + TDOOR["z1"]) / 2 + cv if cv == 0 else cv)), nb, sq(fw, fh), 0.1, "M_Bulkhead")
    bf.box((s * 4.45, BY - 0.12, 7.9), (0.22, 0.22, 0.18), "M_Red", bevel=0.02)     # top-corner red alarm boxes (unlit, critic 1)
    bf.box((s * 1.35, BY - 0.12, 6.4), (0.25, 0.2, 0.3), "M_Red", bevel=0.02)
    bf.box((s * 1.6, BY - 0.12, 7.75), (0.3, 0.2, 0.25), "M_Red", bevel=0.02)       # hose boxes (ref3)
    bf.box((s * 4.45, BY - 0.1, 5.75), (0.4, 0.16, 0.35), "M_Fit", bevel=0.03)
    bf.box((s * 1.4, BY - 0.08, 6.9), (0.2, 0.12, 0.26), "M_Fit", bevel=0.02)      # junction boxes / sockets
    bf.cyl((s * 1.25, BY, 5.95), (s * 1.25, BY, 7.6), 0.03, "M_Fit", seg=6)         # conduit
    bf.box((s * 1.35, BY - 0.1, 5.85), (0.35, 0.18, 0.45), "M_Fit", bevel=0.03)     # junction boxes
    bf.box((s * 4.45, BY - 0.1, 6.2), (0.3, 0.18, 0.5), "M_Fit", bevel=0.03)
    bf.cyl((s * 4.45, BY, 7.4), (s * 4.45, BY - 0.35, 7.4), 0.03, "M_Fit", seg=6)  # camera arm
    bf.box((s * 4.45, BY - 0.42, 7.35), (0.14, 0.22, 0.12), "M_Black")
bf.box((0, BY - 0.06, 8.15), (5.8, 0.1, 0.12), "M_Metal")                         # cable tray
bf.cyl((0.0, BY, 7.85), (0.0, BY - 0.32, 7.85), 0.05, "M_Fit", seg=8)                 # loudhailer horn on its arm (ref3)
bf.cyl((0.0, BY - 0.32, 7.85), (0.0, BY - 0.36, 7.7), 0.04, "M_Fit", seg=8)
bf.cyl((0.0, BY - 0.36, 7.68), (0.0, BY - 0.62, 7.6), 0.05, "M_Red", r1=0.16, seg=16, cap1=False)
fine(bf.build(parent=ROOT))

# light sill gear: floodlights, slatted light boxes, red horn (spec 6, block I)
ls = Part("Light_Sill_Gear")
for s in (-1, 1):
    ls.cyl((s * 3.0, BULKHEAD + 0.2, AFT_ROOF + 0.5), (s * 3.0, BULKHEAD + 0.2, AFT_ROOF + 0.7), 0.06, "M_Fit", seg=8)
    ls.cyl((s * 3.0, BULKHEAD + 0.3, AFT_ROOF + 0.85), (s * 3.0, BULKHEAD - 0.05, AFT_ROOF + 0.85), 0.16, "M_Fit", seg=12)
    ls.cyl((s * 3.0, BULKHEAD - 0.05, AFT_ROOF + 0.85), (s * 3.0, BULKHEAD - 0.07, AFT_ROOF + 0.85), 0.13, "M_Light", seg=12)
    ls.box((s * 1.4, BULKHEAD + 0.15, AFT_ROOF + 1.05), (0.8, 0.5, 1.1), "M_Fit", bevel=0.04)
    plate(ls, Vector((s * 1.4, BULKHEAD - 0.1 - 0.004, AFT_ROOF + 1.05)), nb, sq(0.65, 0.95), 0.02, "M_Louvre")   # light grey vent stacks (ref3)
ls.box((0, BULKHEAD - 0.05, AFT_ROOF + 0.62), (0.25, 0.35, 0.25), "M_Red", taper=(1.4, 1.0))
fine(ls.build(parent=ROOT))

# ================================================================== torpedo shutters: roll-up curtains in panels (spec 5)
NP = 12
PH = (TDOOR["z1"] - TDOOR["z0"]) / NP                # 0.2 m panels; slats are in the slat normal map
CY = BULKHEAD + 0.2                                  # curtain plane, just behind the 0.15 bulkhead
for s, tag in ((-1, "P"), (1, "S")):
    XA, XB = s * (TDOOR["x0"] - 0.05), s * (TDOOR["x1"] + 0.05)
    if s < 0:
        XA, XB = XB, XA
    for i in range(NP):
        ztop = TDOOR["z1"] - i * PH
        lift = (i + 1) * PH + 0.06
        e = empty(f"TorpDoor_{tag}_Slide_{i + 1:02d}", (s * 3.0, CY, ztop), ROOT)
        e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (NP * PH + 0.06); e["rate"] = 0.2
        p = Part(f"TorpDoor_{tag}_Panel_{i + 1:02d}")
        zb = ztop - PH + 0.002
        p.rings([[(x, CY, ztop), (x, CY, zb), (x, CY + 0.03, zb), (x, CY + 0.03, ztop)] for x in (XA, XB)], "M_Slat")
        if i == NP - 1:
            p.box(((XA + XB) / 2, CY - 0.012, zb + 0.06), (XB - XA - 0.02, 0.07, 0.1), "M_Metal")
        under(p.build(), e)
    hs = Part(f"TorpDoor_{tag}_Housing")                    # closed drum housing inside the bay over the opening
    hs.box(((XA + XB) / 2, CY + 0.15, 7.98), (XB - XA + 0.3, 0.42, 0.36), "M_Interior")
    hs.cyl((XA - 0.1, CY + 0.15, 7.98), (XB + 0.1, CY + 0.15, 7.98), 0.16, "M_Metal", seg=14)
    for xr in (XA - 0.02, XB + 0.02):
        hs.box((xr, CY + 0.015, (TDOOR["z0"] + TDOOR["z1"]) / 2), (0.08, 0.1, TDOOR["z1"] - TDOOR["z0"]), "M_Metal")
    hs.build(parent=ROOT)

# ================================================================== torpedo compartments: frames, light, fixed triple tubes, hull flaps
tb = Part("Torpedo_Bay")
tl = Part("Torpedo_Bay_Lights")
tt = Part("Torpedo_Tubes")
B = TORP_BAY
for s, tag in ((-1, "P"), (1, "S")):
    for y in np.arange(B["y0"] + 0.9, B["y1"], 1.2):
        tb.box((s * (B["x0"] + 0.05), y, (B["z0"] + B["z1"]) / 2), (0.1, 0.14, B["z1"] - B["z0"]), "M_Interior")
        tb.box((s * (B["x0"] + B["x1"]) / 2, y, B["z1"] - 0.1), (B["x1"] - B["x0"], 0.14, 0.2), "M_Interior")
    tl.box((s * 2.6, -19.0, B["z1"] - 0.05), (0.15, 1.6, 0.06), "M_HangarLight")
    tb.box((s * (B["x0"] + 0.3), -17.5, 6.2), (0.6, 0.5, 1.3), "M_Fit", bevel=0.04)        # control box, end wall
    # hose reel on a wall bracket (critic 1: was a bare red disc): flanged drum, wound hose, nozzle
    hx0 = s * (B["x0"] + 0.02)
    tb.box((hx0 + s * 0.04, -18.5, 7.0), (0.08, 0.5, 0.5), "M_Fit", bevel=0.02)
    tb.cyl((hx0 + s * 0.08, -18.5, 7.0), (hx0 + s * 0.12, -18.5, 7.0), 0.36, "M_Red", seg=20)
    tb.cyl((hx0 + s * 0.12, -18.5, 7.0), (hx0 + s * 0.30, -18.5, 7.0), 0.27, "M_Rubber", seg=20)
    tb.cyl((hx0 + s * 0.30, -18.5, 7.0), (hx0 + s * 0.34, -18.5, 7.0), 0.36, "M_Red", seg=20)
    tb.cyl((hx0 + s * 0.34, -18.5, 7.0), (hx0 + s * 0.40, -18.5, 7.0), 0.06, "M_Metal", seg=10)
    tb.tube([Vector((hx0 + s * 0.2, -18.5, 6.73)), Vector((hx0 + s * 0.25, -18.2, 6.4)), Vector((hx0 + s * 0.25, -18.1, 6.1))], 0.035, "M_Rubber", seg=6)
    # fixed triple 324 mm tubes on a pedestal, pointing straight outboard; mouths 0.3 m inside the shell
    xi, xo = TUBE["x"] - 1.35, wall_x(TUBE["y"], TUBE["z"]) - 0.3
    # turntable base: bolted foot ring, pedestal, bearing ring, cradle plate with saddles (critic 1: was a bare post)
    tt.lathe([(0.62, B["z0"]), (0.62, B["z0"] + 0.06), (0.4, B["z0"] + 0.08), (0.3, B["z0"] + 0.25), (0.3, 5.75),
              (0.48, 5.78), (0.48, 5.9), (0.0, 5.9)], (s * TUBE["x"], TUBE["y"], 0), "M_Fit", seg=24)
    for k in range(8):
        a_ = k * math.pi / 4
        tt.cyl((s * TUBE["x"] + 0.54 * math.cos(a_), TUBE["y"] + 0.54 * math.sin(a_), B["z0"] + 0.06),
               (s * TUBE["x"] + 0.54 * math.cos(a_), TUBE["y"] + 0.54 * math.sin(a_), B["z0"] + 0.1), 0.03, "M_Metal", seg=6)
    tt.box((s * TUBE["x"], TUBE["y"], 5.96), (1.5, 0.9, 0.12), "M_Fit", bevel=0.02)
    for xs in (TUBE["x"] - 1.0, TUBE["x"] - 0.1, TUBE["x"] + 0.8):          # saddles under the lower pair
        tt.box((s * xs, TUBE["y"], 6.12), (0.1, 0.86, 0.2), "M_Fit")
    for xs in (xi + 0.12, xo - 0.15):                                         # tie frames round the three tubes
        tt.box((s * xs, TUBE["y"], 6.5), (0.06, 0.92, 0.12), "M_Fit")
        tt.box((s * xs, TUBE["y"], 6.96), (0.06, 0.94, 0.1), "M_Fit")
        for dy in (-0.44, 0.44):
            tt.box((s * xs, TUBE["y"] + dy, 6.6), (0.06, 0.06, 0.85), "M_Fit", roll=0.0)
    for k, (dy, dz) in enumerate(((-0.22, 0.32), (0.22, 0.32), (0.0, 0.7))):
        a = Vector((s * xi, TUBE["y"] + dy, 6.0 + dz)); b = Vector((s * xo, TUBE["y"] + dy, 6.0 + dz))
        tt.cyl(a, b, 0.2, "M_TubeGreen", seg=16, cap1=False)
        tt.cyl(b - Vector((s * 0.05, 0, 0)), b - Vector((s * 0.045, 0, 0)), 0.199, "M_Black", seg=16)
        tt.cyl(b - Vector((s * 0.12, 0, 0)), b, 0.235, "M_TubeGreen", seg=20, cap0=True, cap1=False)       # muzzle flange
        tt.cyl(a + Vector((s * 0.02, 0, 0)), a + Vector((s * 0.16, 0, 0)), 0.235, "M_TubeGreen", seg=20)     # breech ring
        tt.lathe([(0.2, 0.0), (0.14, 0.12), (0.0, 0.16)], a, "M_TubeGreen", seg=16, axis='Y', yaw=90 * s + 180)
        for f in (0.25, 0.7):
            p = a.lerp(b, f)
            tt.cyl(p - Vector((0.04, 0, 0)), p + Vector((0.04, 0, 0)), 0.215, "M_Metal", seg=16)
        empty(f"Torpedo_{tag}_Muzzle_{k + 1}", b, ROOT)
fine(tb.build(parent=ROOT))
fine(tl.build(parent=ROOT))
tt.build(parent=ROOT)

for s, tag in ((-1, "P"), (1, "S")):
    zt, zb = TPORT["z1"], TPORT["z0"]
    yc = 0.5 * (TPORT["y0"] + TPORT["y1"])
    xt, xb = wall_x(yc, zt), wall_x(yc, zb)
    e = cover(f"TorpPort_{tag}_Cover_1", (s * (xt + 0.01), yc, zt + 0.02), -90 if s > 0 else 90, 95, rate=0.3)
    p = Part(f"TorpPort_{tag}_Leaf")
    y0, y1 = TPORT["y0"] + 0.02, TPORT["y1"] - 0.02
    outer = [(s * (xt + 0.012), y0, zt - 0.01), (s * (xt + 0.012), y1, zt - 0.01), (s * (xb + 0.012), y1, zb + 0.01), (s * (xb + 0.012), y0, zb + 0.01)]
    inner = [(x - s * 0.05, y, z) for x, y, z in outer]
    p.rings([outer, inner], "M_Super")
    for yh in (y0 + 0.3, y1 - 0.3):
        p.cyl((s * (xt + 0.05), yh - 0.15, zt - 0.03), (s * (xt + 0.05), yh + 0.15, zt - 0.03), 0.05, "M_Metal", seg=8)
    under(p.build(), e)

# ================================================================== hull side: boat bay shutters (fixed), panels, grilles, chocks
hs = Part("Hull_Side_Fittings")
for s in (-1, 1):
    ring = []
    for y in (BOATBAY["y0"], BOATBAY["y1"]):
        for z in (BOATBAY["z0"], BOATBAY["z1"]):
            pass
    ys = [BOATBAY["y0"], BOATBAY["y1"]]
    zs = [BOATBAY["z0"], BOATBAY["z1"]]
    for k in range(2):                                            # white roller shutter, 2 cm proud, rounded frame
        pass
    yy = np.linspace(BOATBAY["y0"], BOATBAY["y1"], 2)
    o = [(s * (wall_x(y, z) + 0.02), y, z) for y, z in ((ys[0], zs[0]), (ys[1], zs[0]), (ys[1], zs[1]), (ys[0], zs[1]))]
    i_ = [(s * (wall_x(y, z) - 0.03), y, z) for y, z in ((ys[0], zs[0]), (ys[1], zs[0]), (ys[1], zs[1]), (ys[0], zs[1]))]
    hs.rings([i_, o] if s > 0 else [o, i_], "M_ShutterWhite")
    for y in ys:                                                   # frame
        z0, z1 = zs[0] - 0.08, zs[1] + 0.08
        hs.rings([[(s * (wall_x(y + d, z) + e_), y + d, z) for d, e_ in ((-0.08, 0), (0.08, 0), (0.08, 0.05), (-0.08, 0.05))] for z in (z0, z1)][::s], "M_Super")
    for z in (zs[0] - 0.04, zs[1] + 0.04):
        hs.rings([[(s * (wall_x(y, z + d) + e_), y, z + d) for d, e_ in ((-0.05, 0), (0.05, 0), (0.05, 0.05), (-0.05, 0.05))] for y in (ys[0] - 0.08, ys[1] + 0.08)][::-s], "M_Super")
    # side panel outline (3 cm raised plate)
    yc = -27.95; zc = 4.4
    plate(hs, Vector((s * (wall_x(yc, zc) + 0.002), yc, zc)), Vector((s, 0, TL)).normalized(), sq(1.7, 1.0), 0.03, "M_Super")
    # mesh grilles aft on the sides (2 each side)
    for yc in (-42.9, -41.3):
        zc = 4.3
        plate(hs, Vector((s * (wall_x(yc, zc) + 0.002), yc, zc)), Vector((s, 0, TL)).normalized(), sq(1.35, 0.95), 0.04, "M_Super")
        plate(hs, Vector((s * (wall_x(yc, zc) + 0.03), yc, zc)), Vector((s, 0, TL)).normalized(), sq(1.2, 0.82), 0.02, "M_Grille")
    # closed chocks: black rounded rectangles through the plating
    for y, z in ((39.0, deck_z(39.0) + 0.5), (33.5, deck_z(33.5) + 0.5), (29.5, deck_z(29.5) + 0.5), (-2.5, WELL_DECK + 0.55),
                 (-38.5, 4.4), (-44.0, 3.3)):
        x = wall_x(y, z) + 0.004
        plate(hs, Vector((s * x, y, z)), Vector((s, 0, TL)).normalized(), [(u * 0.35, v * 0.22) for u, v in
              [(abs(math.cos(a)) ** 0.4 * (1 if math.cos(a) >= 0 else -1), abs(math.sin(a)) ** 0.4 * (1 if math.sin(a) >= 0 else -1))
               for a in [(2 * math.pi * k / 16) + 1e-3 for k in range(16)]]], 0.06, "M_Black")
fine(hs.build(parent=ROOT))

# transom: VDS opening gear (frame, drum, towed body in the cut recess), window port, grilles, chocks (spec 5, ref7)
tr = Part("Transom_Fittings")
ty = transom_y(3.0)
tr.box((-1.75, ty + 1.3, 1.5), (1.5, 2.4, 0.15), "M_Interior")
tr.cyl((-2.4, ty + 1.6, 2.6), (-1.1, ty + 1.6, 2.6), 0.45, "M_Metal", seg=18)
tr.lathe([(0.0, -0.9), (0.25, -0.75), (0.3, 0.0), (0.25, 0.7), (0.0, 0.8)], (-1.75, ty + 0.9, 1.9), "M_FitDark", seg=14, axis='Y')
for x in (-2.45, -1.05):
    bar(tr, (x, ty + 0.3, 1.45), (x, ty + 0.3, 4.5), 0.12, 0.12, "M_Metal")
bar(tr, (-2.45, ty + 0.3, 4.3), (-1.05, ty + 0.3, 3.6), 0.1, 0.1, "M_Metal")
tr.box((-1.75, ty + 0.5, 1.75), (0.5, 0.6, 0.45), "M_Yellow")
for xc in (1.5, 3.2):
    plate(tr, Vector((xc, transom_y(4.07) - 0.002, 4.07)), Vector((0, -1, 0)), sq(1.35, 0.95), 0.03, "M_Super")
    plate(tr, Vector((xc, transom_y(4.07) - 0.025, 4.07)), Vector((0, -1, 0)), sq(1.2, 0.82), 0.02, "M_Grille")
from jdlib import round_rect
for x, z in ((-3.6, 3.0), (-0.3, 4.0)):                                  # fairleads: dark opening in a raised rounded frame (critic 2)
    ty_ = transom_y(z)
    plate(tr, Vector((x, ty_ - 0.004, z)), Vector((0, -1, 0)), sq(0.62, 0.38), 0.01, "M_Portal")
    outer = round_rect(-0.38, 0.38, -0.26, 0.26, 0.1); inner = round_rect(-0.3, 0.3, -0.18, 0.18, 0.06)
    fo = [Vector((x - u, ty_ - 0.08, z + v)) for u, v in outer]; fi = [Vector((x - u, ty_ - 0.08, z + v)) for u, v in inner]
    tr.rings([[p + Vector((0, 0.08, 0)) for p in fo], fo, fi, [p + Vector((0, 0.08, 0)) for p in fi]], "M_FitDark", closed=True, cap0=False, cap1=False)
# stern light: small lens on a bracket at the transom top (critic 2: the centreline staff stood in the flight deck)
tr.box((0.0, transom_y(FLIGHT_DECK) - 0.1, FLIGHT_DECK - 0.15), (0.12, 0.2, 0.06), "M_Fit")
tr.cyl((0.0, transom_y(FLIGHT_DECK) - 0.16, FLIGHT_DECK - 0.12), (0.0, transom_y(FLIGHT_DECK) - 0.16, FLIGHT_DECK - 0.02), 0.06, "M_Light", seg=10)
fine(tr.build(parent=ROOT))

# ================================================================== forecastle: bulwark stiffeners, capstan + chain, bollards, vents
fc = Part("Deck_Fittings")
for s in (-1, 1):
    for y in np.arange(28.4, 43.0, 1.8):
        x0 = wall_x(y, deck_z(y) + 0.5) - 0.15
        fc.box((s * (x0 - 0.15), y, deck_z(y) + 0.45), (0.3, 0.05, 0.85), "M_Super", taper=(0.25, 1.0))
    for y in (37.0, 31.0, 25.6):
        x = s * (wall_x(y, deck_z(y)) - 0.75)
        for dy in (-0.3, 0.3):
            fc.lathe([(0.17, -0.03), (0.17, 0.5), (0.23, 0.55), (0.23, 0.62), (0.0, 0.62)], (x, y + dy, deck_z(y)), "M_FitDark", seg=12)
        fc.box((x, y, deck_z(y) + 0.02), (0.5, 1.1, 0.05), "M_FitDark", bevel=0.015)   # critic 1: grey bitts on base plates
    for y in (-26.6, -43.2):                                     # flight deck corner bollards
        x = s * (wall_x(y, FLIGHT_DECK) - 0.6)
        for dy in (-0.25, 0.25):
            fc.lathe([(0.14, -0.03), (0.14, 0.4), (0.19, 0.45), (0.19, 0.5), (0.0, 0.5)], (x, y + dy, FLIGHT_DECK), "M_FitDark", seg=12)
        fc.box((x, y, FLIGHT_DECK + 0.02), (0.42, 0.95, 0.05), "M_FitDark", bevel=0.015)
    plate(fc, Vector((s * (wall_x(35.0, deck_z(35.0) + 0.55) - 0.15 - 0.004), 35.0, deck_z(35.0) + 0.55)), Vector((-s, 0, TL)).normalized(), sq(0.9, 0.7), 0.03, "M_Grille")
# capstan, chain, stopper, deck pipe (ref10)
cy, cx = 34.5, -0.6
fc.lathe([(0.45, -0.05), (0.45, 0.1), (0.3, 0.2), (0.27, 0.62), (0.36, 0.7), (0.36, 0.8), (0.0, 0.82)], (cx, cy, deck_z(cy)), "M_Black", seg=20)
for k in range(15):
    yy = cy + 0.6 + k * 0.42
    xx = cx * (1 - k / 14)
    fc.box((xx, yy, deck_z(yy) + 0.12), (0.12 if k % 2 else 0.26, 0.4, 0.26 if k % 2 else 0.12), "M_Chain")
fc.lathe([(0.35, -0.03), (0.35, 0.1), (0.25, 0.15), (0.0, 0.15)], (0, 41.2, deck_z(41.2)), "M_Black", seg=16)
fc.box((cx * 0.5, 37.6, deck_z(37.6) + 0.2), (0.4, 0.7, 0.35), "M_Black")
fc.cyl((cx * 0.5 + 0.2, 37.6, deck_z(37.6) + 0.3), (cx * 0.5 + 0.3, 37.6, deck_z(37.6) + 0.3), 0.18, "M_Red", seg=12)
for x, y in ((-1.3, 30.0), (1.3, 30.0), (1.0, 33.0)):                 # mushroom vents
    z = deck_z(y)
    fc.cyl((x, y, z), (x, y, z + 0.45), 0.1, "M_White", seg=10)
    fc.lathe([(0.25, 0.45), (0.25, 0.5), (0.18, 0.6), (0.0, 0.62)], (x, y, z), "M_White", seg=14)
fc.box((-1.4, 31.5, deck_z(31.5) + 0.5), (0.5, 0.6, 1.0), "M_Fit", bevel=0.04)       # pedestal locker
fc.box((-1.6, 25.4, deck_z(25.4) + 0.02), (1.3, 0.9, 0.05), "M_Black")               # hatches
fc.box((0.6, -17.4, AFT_ROOF + 0.02), (1.3, 0.9, 0.05), "M_Black")
# stem anchor on a projecting bolster (ref2, ref9, ref13)
az = 2.9
ay = 41.5 + az * 4.6 / (44.5 - 41.5) * 0 + az * (44.5 - 41.5) / 4.6
fc.box((0, ay + 0.35, az), (0.55, 1.2, 0.35), "M_Hull", bevel=0.08)
fc.box((0, ay + 0.95, az - 0.05), (1.1, 0.25, 0.3), "M_Black")
fc.box((0, ay + 0.6, az + 0.12), (0.18, 0.9, 0.18), "M_Black")
fc.cyl((0, 43.9, deck_z(43.9)), (0, 43.9, 6.4), 0.05, "M_Fit", r1=0.03, seg=6)              # jackstaff
# aft roof gear (spec 6)
for x, y, L in ((-3.4, -17.2, 9.0), (3.5, -11.6, 9.0), (-4.0, -43.6, 4.0)):
    whip(fc, x, y, AFT_ROOF if y > -23 else FLIGHT_DECK, L)
for x, y in ((-3.1, -17.6), (3.3, -13.2)):
    fc.cyl((x, y, AFT_ROOF), (x, y, AFT_ROOF + 0.3), 0.08, "M_Fit", seg=8)
    fc.dome((x, y, AFT_ROOF + 0.3), 0.2, 0.22, "M_Radome", seg=16, skirt=0.05)
fc.box((0.6, -11.5, AFT_ROOF + 0.4), (0.6, 0.6, 0.8), "M_Fit", bevel=0.04)
fc.cyl((0.6, -11.5, AFT_ROOF + 0.8), (0.6, -11.5, AFT_ROOF + 1.2), 0.12, "M_Fit", seg=10)
fc.box((2.2, -8.9, AFT_ROOF + 0.3), (1.2, 0.8, 0.6), "M_Fit", bevel=0.04)
fc.tube([Vector((4.0, -21.8, AFT_ROOF)), Vector((4.0, -21.8, AFT_ROOF + 0.7)), Vector((4.0, -21.55, AFT_ROOF + 0.95)), Vector((4.0, -21.3, AFT_ROOF + 0.85))], 0.09, "M_Fit", seg=10)
fine(fc.build(parent=ROOT))

# ================================================================== flight deck nets (spec 6): frames 2 m long, raised
nt = Part("FlightDeck_Nets")
for s in (-1, 1):
    ys = np.arange(-27.2, -44.5, -2.03)   # clear of the side-fin toe (critic 1)
    for y0, y1 in zip(ys[:-1], ys[1:]):
        xa = hb_de(y0) - 0.03; xb = hb_de(y1) - 0.03
        a = Vector((s * xa, y0 - 0.02, FLIGHT_DECK)); b = Vector((s * xb, y1 + 0.02, FLIGHT_DECK)); o = Vector((s * 0.12, 0, 1.0))
        nt.face([a, b, b + o, a + o] if s > 0 else [a, a + o, b + o, b], "M_Net")
        nt.cyl(a, a + o, 0.03, "M_Fit", seg=5)
        nt.cyl(a + o, b + o, 0.025, "M_Fit", seg=4)
        nt.cyl(a, b, 0.025, "M_Fit", seg=4)
xs_ = np.linspace(-4.4, 4.4, 5)
for x0, x1 in zip(xs_[:-1], xs_[1:]):
    yt = transom_y(FLIGHT_DECK) + 0.05
    a = Vector((x0, yt, FLIGHT_DECK)); b = Vector((x1, yt, FLIGHT_DECK)); o = Vector((0, -0.12, 1.0))
    nt.face([a, a + o, b + o, b], "M_Net")
    nt.cyl(a, a + o, 0.03, "M_Fit", seg=5)
    nt.cyl(a + o, b + o, 0.025, "M_Fit", seg=4)
    nt.cyl(a, b, 0.025, "M_Fit", seg=4)
fine(nt.build(parent=ROOT))

# ================================================================== spots
empty("Spot_1", (0, -36.0, FLIGHT_DECK), ROOT)
print("fittings done")
