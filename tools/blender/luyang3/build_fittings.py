# Type 052D fittings (spec 1-4): Type 346A array faces, bridge glazing and roof gear, mast platforms, yardarm and pole
# mast, funnel louvres and emitters, aft radar house gear, both VLS fields with rigged lids, mount sockets (no weapon or
# big-sensor geometry: modules are fitted in game), working roll-up hangar door with the hangar room, boat bays with
# roll-up shutters and RHIBs, hinged torpedo doors, bulwark, rails, nets, deck gear, anchors, emitters and spots.
# Rig conventions (ships/ModelRig.cs): X_Cover_* hinged lids (open_deg, group X); X_Slide_* slides (lift_m along
# local up, win0..win1 = part of the group's 0-1 value it moves over).
import math
import numpy as np
from mathutils import Vector, Matrix
import bpy
from lylib import (Part, empty, deck_z, hb_de, wall_x, rotm, LEAN, TL, transom_y, hull_hb, fine, plate, sq, rail,
                   frame_from_normal, under, bridge_half, T8, S2, UPPER_DECK, FLIGHT_DECK, HANGAR_FACE, HANGAR, HDOOR,
                   BOAT, TORP)
from mountlib import socket

ROOT = bpy.data.objects["Luyang3"]
T6 = math.tan(math.radians(6))
ROOF = 18.3
LOW_TOP = 11.1


def cover(name, pivot, parent, yaw, open_deg, **extras):
    e = empty(name, pivot, parent)
    e.rotation_mode = 'XYZ'
    e.rotation_euler = (0, 0, math.radians(yaw))
    e["open_deg"] = float(open_deg)
    for k, v in extras.items():
        e[k] = float(v)
    bpy.context.view_layer.update()
    return e


def door(part, c, n, w=0.8, h=1.8):
    plate(part, c, n, sq(w, h), 0.03, "M_Fit")
    x, y, nn = frame_from_normal(n)
    part.box(c + nn * 0.05 + x * (w / 2 - 0.15), (0.06, 0.06, 0.18), "M_Metal")
    for dv in (-h / 2 + 0.25, h / 2 - 0.25):
        part.box(c + nn * 0.045 + y * dv - x * (w / 2 - 0.05), (0.05, 0.08, 0.12), "M_Metal")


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
        part.rings(rings, "M_Red" if q % 2 else "M_White", cap0=False, cap1=False, smooth=True)


def raft(part, x, y, z, along_y=True):
    """Life raft canister (white, 1.4 x 0.6) in a cradle."""
    if along_y:
        part.box((x, y, z + 0.08), (0.75, 1.3, 0.16), "M_Fit")
        part.cyl((x, y - 0.68, z + 0.5), (x, y + 0.68, z + 0.5), 0.33, "M_White", seg=14)
        for dy in (-0.35, 0.35):
            part.cyl((x, y + dy - 0.03, z + 0.5), (x, y + dy + 0.03, z + 0.5), 0.345, "M_FitDark", seg=14)
    else:
        part.box((x, y, z + 0.08), (1.3, 0.75, 0.16), "M_Fit")
        part.cyl((x - 0.68, y, z + 0.5), (x + 0.68, y, z + 0.5), 0.33, "M_White", seg=14)


def whip(part, x, y, z, L, r=0.05):
    part.cyl((x, y, z), (x, y, z + 0.4), 0.11, "M_Fit", seg=8)
    part.cyl((x, y, z + 0.4), (x, y, z + L), r, "M_Fit", r1=0.02, seg=6)


# ================================================================== Type 346A array faces (spec 2.2)
ar = Part("Arrays")
arf = Part("Array_Frames")


def aplate(c, n, size):
    """Flat array face 0.05 proud inside a 6 cm dark frame (Renhai lesson: flush faces vanish at RTS range unless
    they are a shade lighter and smoother and framed)."""
    plate(ar, c, n, sq(size), 0.12, "M_Array")                        # critic 2: 12 cm proud, 0.22 m raised frame in wall paint
    f = 0.22
    x, y, nn = frame_from_normal(n)
    for cu, cv, fw, fh in ((0, size / 2 + f / 2, size + 2 * f, f), (0, -size / 2 - f / 2, size + 2 * f, f),
                           (size / 2 + f / 2, 0, f, size), (-size / 2 - f / 2, 0, f, size)):
        plate(arf, Vector(c) + x * cu + y * cv, n, sq(fw, fh), 0.16, "M_Super")


ZA = 13.65
AS = 4.8                                                               # critic 1: arrays nearly fill the diagonal (ref17)
hb = bridge_half(ZA)
for s in (-1, 1):
    # forward diagonal: from the front corner to the forward side corner
    a = Vector((hb[-1][0], hb[-1][1], ZA)); b = Vector((hb[-2][0], hb[-2][1], ZA))
    c = (a + b) / 2; c.x *= s
    n = Vector((s * 1.0, 1.0, T8 * S2)).normalized()
    aplate(c + n * 0.003, n, AS)
    # aft diagonal: from the aft corner to the aft side corner
    a = Vector((hb[0][0], hb[0][1], ZA)); b = Vector((hb[1][0], hb[1][1], ZA))
    c = (a + b) / 2; c.x *= s
    n = Vector((s * 1.0, -1.0, T8 * S2)).normalized()
    aplate(c + n * 0.003, n, AS)
ar.build(parent=ROOT)
arf.build(parent=ROOT)

# ================================================================== bridge glazing in the recessed band (spec 2.2)
gl = Part("Bridge_Glass")
ZG, HG = 17.4, 1.0
bg = bridge_half(ZG, 0.25)
fx, fy = bg[-1]
nfront = Vector((0, 1.0, T8)).normalized()
for k in range(7):
    x = -fx + (k + 0.5) * (2 * fx) / 7
    plate(gl, Vector((x, fy + 0.004, ZG)), nfront, sq(2 * fx / 7 - 0.14, HG), 0.02, "M_Glass")
for s in (-1, 1):
    a = Vector((s * fx, fy, ZG)); b = Vector((s * bg[-2][0], bg[-2][1], ZG))
    nd = Vector((s * 1.0, 1.0, T8 * S2)).normalized()
    L = (b - a).length
    for k in range(3):
        p = a.lerp(b, (k + 0.5) / 3)
        plate(gl, p + nd * 0.004, nd, sq(L / 3 - 0.16, HG), 0.02, "M_Glass")
    ns = Vector((s * 1.0, 0, T8)).normalized()
    for k in range(2):
        y = bg[-2][1] - 0.9 - k * 1.3
        plate(gl, Vector((s * (wall_x(y, ZG) - 0.25 + 0.004), y, ZG)), ns, sq(1.0, HG), 0.02, "M_Glass")
gl.build(parent=ROOT)

# bridge wings: small railed platforms either side at the band foot (Z 16.3, Y 15 .. 19)
bwg = Part("Bridge_Wings")
bwr = Part("Bridge_Wing_Rails")
for s in (-1, 1):
    xw = wall_x(17.0, 16.3)
    bwg.box((s * (xw + 0.55), 17.0, 16.24), (1.2, 4.0, 0.12), "M_DeckTop")
    for y in (15.3, 18.7):
        bwg.box((s * (xw + 0.35), y, 15.85), (0.7, 0.1, 0.7), "M_Super", pitch=0, roll=s * 45)
    rail(bwr, [(s * xw, 15.0, 16.3), (s * (xw + 1.1), 15.0, 16.3), (s * (xw + 1.1), 19.0, 16.3), (s * xw, 19.0, 16.3)], h=1.0)
bwg.build(parent=ROOT)
fine(bwr.build(parent=ROOT))


# ================================================================== bridge roof and fire-control house (spec 2.2)
def navradar(name, base, bar=2.4, post=0.6):
    e = empty(name, base, ROOT)
    p = Part(name + "_Base")
    p.cyl(base, Vector(base) + Vector((0, 0, post)), 0.22, "M_Fit", seg=12)
    p.box(Vector(base) + Vector((0, 0, post + 0.15)), (0.55, 0.5, 0.3), "M_Fit", bevel=0.05)
    fine(p.build(parent=e, pivot=base))
    rot = empty(name + "_Rot", Vector(base) + Vector((0, 0, post + 0.3)), e)
    q = Part(name + "_Bar")
    c = Vector(base) + Vector((0, 0, post + 0.45))
    q.box(c, (bar, 0.25, 0.3), "M_Fit", bevel=0.06)
    q.box(c + Vector((0, 0.13, 0)), (bar * 0.96, 0.02, 0.22), "M_FitDark")
    fine(q.build(parent=rot, pivot=Vector(base) + Vector((0, 0, post + 0.3))))


rf = Part("Bridge_Roof_Gear")
for s in (-1, 1):
    x, y = s * 3.3, 14.2                                              # drum antennas
    rf.cyl((x, y, ROOF), (x, y, ROOF + 0.4), 0.25, "M_Fit", seg=12)
    rf.cyl((x, y, ROOF + 0.4), (x, y, ROOF + 1.8), 0.45, "M_Radome", seg=24)
    rf.lathe([(0.45, ROOF + 1.8), (0.3, ROOF + 1.95), (0.0, ROOF + 1.98)], (x, y, 0), "M_Radome", seg=24)
    x, y = s * 2.4, 20.6                                              # optical directors on pedestals
    rf.cyl((x, y, ROOF), (x, y, ROOF + 1.0), 0.22, "M_Fit", seg=12)
    rf.box((x, y, ROOF + 1.35), (0.7, 0.6, 0.6), "M_Fit", bevel=0.1)
    rf.cyl((x, y + 0.3, ROOF + 1.45), (x, y + 0.36, ROOF + 1.45), 0.17, "M_Glass", seg=12)
    for xx, yy in ((s * 4.6, 17.5), (s * 5.4, 12.6)):                   # small ESM domes
        rf.cyl((xx, yy, ROOF), (xx, yy, ROOF + 0.55), 0.18, "M_Fit", seg=10)
        rf.dome((xx, yy, ROOF + 0.55), 0.38, 0.4, "M_Radome", seg=18, skirt=0.1)
rf.lathe([(1.7, ROOF), (1.7, ROOF + 0.35), (1.6, ROOF + 0.4), (0.0, ROOF + 0.4)], (0, 17.3, 0), "M_Fit", seg=40)  # 366 seat drum
rf.build(parent=ROOT)
navradar("NavRadar_Fwd", (0, 21.3, ROOF), 1.8, 0.9)

fh = Part("FC_House_Details")
for s in (-1, 1):
    door(fh, Vector((s * (2.2 - 0.25 * 0.4 / 2.1 + 0.004), 11.2, ROOF + 1.0)), Vector((s * 2.1, 0, 0.25)))
fh.lathe([(1.15, 20.4), (1.15, 20.62), (0.0, 20.62)], (0, 12.0, 0), "M_Fit", seg=32)           # 344 seat
fine(fh.build(parent=ROOT))


# ================================================================== mast (spec 2.3)
def mast_rect_y(z):
    t = max(0.0, (z - ROOF) / (27.0 - ROOF))
    return 4.94 + 0.5 * t, 10.0 - 1.5 * t, 2.5 - 1.6 * t


mp = Part("Mast_Platforms")
mpr = Part("Mast_Rails")
for z, w, kind in ((21.5, 3.6, "dome"), (23.5, 2.8, "horn"), (25.5, 2.2, "dome")):
    y0, y1, hx = mast_rect_y(z)
    mp.box((0, y1 + 0.65, z - 0.06), (w, 1.3, 0.12), "M_DeckTop")
    for s in (-1, 1):
        mp.box((s * (w / 2 - 0.2), y1 + 0.35, z - 0.45), (0.1, 0.7, 0.7), "M_Super", pitch=-45)
    if kind == "dome":
        for s in (-1, 1):
            mp.cyl((s * w * 0.3, y1 + 0.8, z), (s * w * 0.3, y1 + 0.8, z + 0.3), 0.12, "M_Fit", seg=8)
            mp.dome((s * w * 0.3, y1 + 0.8, z + 0.3), 0.36, 0.38, "M_Radome", seg=18, skirt=0.1)
    else:
        for s in (-1, 0, 1):
            mp.box((s * 0.9, y1 + 0.85, z + 0.35), (0.35, 0.5, 0.5), "M_Fit", taper=(0.6, 0.6), pitch=0)
    rail(mpr, [(-w / 2, y1, z), (-w / 2, y1 + 1.3, z), (w / 2, y1 + 1.3, z), (w / 2, y1, z)], h=0.9, spacing=1.2)
    for s in (-1, 1):                                                  # side horn antennas on brackets
        xx = s * (hx + 0.35)
        mp.box((xx, (y0 + y1) / 2, z - 0.4), (0.5, 0.25, 0.25), "M_Fit")
        mp.box((xx + s * 0.15, (y0 + y1) / 2, z - 0.1), (0.3, 0.4, 0.4), "M_Fit", taper=(0.7, 0.7))
# yardarm platform Z 27.0 .. 27.15 with swept-back arms and tip antennas (spec 2.3)
YT = 27.0
mp.box((0, 7.6, YT + 0.07), (4.4, 5.2, 0.14), "M_DeckTop")
mp.box((0, 7.6, YT - 0.25), (2.2, 3.0, 0.5), "M_Super")
for s in (-1, 1):
    a = Vector((s * 1.9, 7.4, YT + 0.1)); b = Vector((s * 5.0, 5.6, YT + 0.45))
    d = b - a
    yaw = -math.degrees(math.atan2(d.x, d.y))
    mp.box((a + b) / 2, (0.32, d.length, 0.32), "M_Super", yaw=yaw, bevel=0.04)
    mp.cyl(b, b + Vector((0, 0, 2.6)), 0.05, "M_Fit", r1=0.025, seg=6)
    mp.cyl(b - Vector((0, 0, 1.6)), b, 0.035, "M_Fit", seg=6)
    for k in range(3):                                                 # dipoles along the arm
        p = a.lerp(b, 0.3 + 0.25 * k)
        mp.cyl(p, p + Vector((0, 0, 1.0)), 0.03, "M_Fit", seg=5)
rail(mpr, [(-2.15, 5.05, YT + 0.14), (2.15, 5.05, YT + 0.14), (2.15, 10.15, YT + 0.14), (-2.15, 10.15, YT + 0.14), (-2.15, 5.05, YT + 0.14)], h=0.9, spacing=1.3)


# critic 1: the mast's side and aft faces read as a bare obelisk -> aft-face ladder and platforms, side cable trays,
# junction boxes and stiffener bands (ref6, ref17)
def bar(part, a, b, w, d, m, side=Vector((1, 0, 0))):
    """Square-section bar from a to b; `side` sets the width direction."""
    a, b = Vector(a), Vector(b)
    t = (b - a).normalized()
    u = (side - t * side.dot(t)).normalized(); v = t.cross(u)
    sec = [u * w / 2 + v * d / 2, -u * w / 2 + v * d / 2, -u * w / 2 - v * d / 2, u * w / 2 - v * d / 2]
    part.rings([[a + q for q in sec], [b + q for q in sec]], m)


md = Part("Mast_Detail")
Z0, Z1 = ROOF + 0.05, YT - 0.3
def aft_y(z):
    return mast_rect_y(z)[0]
def side_x(z):
    return mast_rect_y(z)[2]
for xs in (-0.28, 0.28):                                                 # aft-face ladder stiles
    bar(md, (xs, aft_y(Z0) - 0.28, Z0), (xs, aft_y(Z1) - 0.28, Z1), 0.06, 0.06, "M_Fit")
z = Z0 + 0.3
while z < Z1:
    yy = aft_y(z) - 0.28
    bar(md, (-0.28, yy, z), (0.28, yy, z), 0.035, 0.035, "M_Fit", side=Vector((0, 1, 0)))
    for xs in (-0.28, 0.28):
        bar(md, (xs, yy, z), (xs, aft_y(z) - 0.01, z), 0.04, 0.04, "M_Fit", side=Vector((0, 0, 1)))
    z += 0.6
for zp, w in ((21.0, 2.2), (24.2, 1.8)):                                 # aft platforms with gratings and rails
    ya = aft_y(zp)
    md.box((0, ya - 0.6, zp - 0.06), (w, 1.2, 0.12), "M_DeckTop")
    for xs in (-w / 2 + 0.15, w / 2 - 0.15):
        md.box((xs, ya - 0.35, zp - 0.45), (0.1, 0.7, 0.7), "M_Super", pitch=45)
    rail(mpr, [(-w / 2, ya, zp), (-w / 2, ya - 1.2, zp), (-0.45, ya - 1.2, zp)], h=0.9, spacing=1.0)
    rail(mpr, [(0.45, ya - 1.2, zp), (w / 2, ya - 1.2, zp), (w / 2, ya, zp)], h=0.9, spacing=1.0)
    md.box((w / 2 - 0.4, ya - 0.35, zp + 0.4), (0.5, 0.4, 0.7), "M_Fit", bevel=0.03)   # equipment box
for s in (-1, 1):
    for yc in (6.6, 8.4):                                                # vertical cable trays on each side
        bar(md, (s * (side_x(Z0) + 0.06), yc, Z0), (s * (side_x(Z1) + 0.06), yc + (0.4 if yc < 7 else -0.9), Z1),
            0.32, 0.1, "M_FitDark", side=Vector((0, 1, 0)))
    for zj in (19.6, 22.6, 25.4):                                        # junction boxes and brackets
        md.box((s * (side_x(zj) + 0.18), 7.4, zj), (0.3, 0.6, 0.5), "M_Fit", bevel=0.03)
    for zb in (20.2, 23.0, 25.8):                                        # stiffener bands round the side
        t = Vector((0, 0, 1))
        ya, yf, hx = mast_rect_y(zb)
        bar(md, (s * (hx + 0.03), ya + 0.1, zb), (s * (hx + 0.03), yf - 0.1, zb), 0.12, 0.06, "M_Super", side=Vector((0, 0, 1)))
fine(md.build(parent=ROOT))
mp.build(parent=ROOT)
fine(mpr.build(parent=ROOT))

pm = Part("Pole_Mast")
pm.cyl((0, 5.0, YT), (0, 5.0, 38.2), 0.2, "M_Super", r1=0.07, seg=12)
for z, w in ((32.0, 2.6), (35.2, 1.6)):
    pm.box((0, 5.0, z), (w, 0.12, 0.12), "M_Super")
    for s in (-1, 1):
        pm.cyl((s * w / 2, 5.0, z - 0.6), (s * w / 2, 5.0, z), 0.03, "M_Fit", seg=5)
pm.cyl((0, 5.0, 38.2), (0, 5.0, 38.5), 0.12, "M_Fit", seg=8)
for k in range(3):                                                    # anemometer cups
    a = 2 * math.pi * k / 3
    pm.cyl((0, 5.0, 38.45), (0.35 * math.cos(a), 5.0 + 0.35 * math.sin(a), 38.45), 0.015, "M_Fit", seg=4)
    pm.dome((0.35 * math.cos(a), 5.0 + 0.35 * math.sin(a), 38.4), 0.07, 0.07, "M_Fit", seg=8, rings=3)
pm.cyl((0, 5.0, 33.4), (0, 2.6, 34.2), 0.05, "M_Fit", seg=6)           # gaff aft for the ensign
fine(pm.build(parent=ROOT))
navradar("NavRadar_Mast", (0, 5.0, 30.0), 2.2, 0.15)
ROOT_NAV = bpy.data.objects["NavRadar_Mast_Base"]
pl = Part("NavRadar_Mast_Shelf")
pl.box((0, 5.3, 29.94), (1.2, 1.4, 0.12), "M_DeckTop")
fine(pl.build(parent=ROOT))

# signal halyards and wire antennas from the yardarm tips down to the funnel and the radar house
hy = Part("Halyards")
for s in (-1, 1):
    tip = Vector((s * 5.0, 5.6, YT + 0.4))
    for end in ((s * 3.6, -4.2, 15.2), (s * 3.8, -12.0, 15.2), (s * 4.9, -15.6, 11.0), (s * 1.8, -20.0, 15.7)):
        hy.cyl(tip, Vector(end), 0.012, "M_Black", seg=3, cap0=False, cap1=False)
fine(hy.build(parent=ROOT))

# ================================================================== uptake house and funnel (spec 2.4)
lv = Part("Louvres")
ud = Part("Uptake_Details")
FUN_TOP = 15.2
for s in (-1, 1):
    # funnel side: plane x = 4.3 - T6 (z - 8.8), Y -3.0 - 1.0 t .. -13.3 + 0.9 t
    n = Vector((s * 1.0, 0, T6)).normalized()
    for y in (-4.9, -6.8, -8.7, -10.6):
        z = 12.75
        plate(lv, Vector((s * (4.3 - T6 * (z - UPPER_DECK) + 0.004), y, z)), n, sq(1.6, 3.4), 0.03, "M_Louvre")
    # uptake house sides: doors, red locker, pipe
    nu = Vector((s * 1.0, 0, T6)).normalized()
    door(ud, Vector((s * (4.5 - T6 * 0.95 + 0.004), 1.6, UPPER_DECK + 0.95)), nu)
    ud.box((s * (4.5 - T6 * 0.6 + 0.2), -1.2, UPPER_DECK + 0.6), (0.35, 0.8, 1.2), "M_Red", bevel=0.04)
    ud.cyl((s * (4.5 - 0.1 + 0.15), 3.2, UPPER_DECK), (s * (4.5 - 0.35 + 0.15), 3.2, 11.3), 0.1, "M_Fit", seg=8)
    plate(lv, Vector((s * (4.5 - T6 * (10.6 - UPPER_DECK) + 0.004), -0.8, 10.6)), nu, sq(2.6, 1.2), 0.03, "M_Louvre")
nfr = Vector((0, 6.4, 1.0)).normalized()                               # funnel front face
for x in (-1.6, 1.6):
    z = 13.0
    t = (z - UPPER_DECK) / (FUN_TOP - UPPER_DECK)
    plate(lv, Vector((x, -3.0 - 1.0 * t + 0.004, z)), nfr, sq(2.2, 2.6), 0.03, "M_Louvre")
lv.build(parent=ROOT)
fine(ud.build(parent=ROOT))
for x in (-1.5, 1.5):
    empty(f"Exhaust_{'P' if x < 0 else 'S'}", (x, -6.2, 17.0), ROOT)
fa = Part("Funnel_Antennas")
for s in (-1, 1):
    fa.cyl((s * 2.6, -11.3, FUN_TOP), (s * 2.6, -11.3, FUN_TOP + 6.5), 0.09, "M_Black", r1=0.05, seg=8)
    whip(fa, s * 3.4, -9.6, FUN_TOP, 6.0)
    # lattice HF frame antenna on the deck at the funnel's aft corners
    x0 = s * 5.3; y0 = -13.2
    for dx in (-0.55, 0.55):
        fa.cyl((x0 + dx, y0, UPPER_DECK), (x0 + dx, y0, UPPER_DECK + 5.0), 0.04, "M_Fit", seg=5)
    for k in range(9):
        z = UPPER_DECK + 0.3 + k * 0.58
        fa.cyl((x0 - 0.55, y0, z), (x0 + 0.55, y0, z + 0.25), 0.025, "M_Fit", seg=4, cap0=False, cap1=False)
fine(fa.build(parent=ROOT))

# ================================================================== aft radar house (spec 2.5)
rh = Part("Radar_House_Gear")
for s in (-1, 1):                                                     # SATCOM radomes on drums at the forward corners
    x, y = s * 3.9, -17.2
    rh.cyl((x, y, 11.0), (x, y, 12.1), 0.6, "M_Fit", seg=16)
    rh.lathe([(1.25, 12.1), (1.25, 13.3)], (x, y, 0), "M_Radome", seg=32, caps=False)
    rh.dome((x, y, 13.3), 1.25, 1.3, "M_Radome", seg=32, rings=8)
    rh.lathe([(1.3, 12.0), (1.3, 12.12), (0.0, 12.12)], (x, y, 0), "M_Fit", seg=32)
for x, y, r in ((-2.6, -25.6, 0.7), (0.0, -26.8, 0.6), (2.6, -25.6, 0.8)):
    rh.cyl((x, y, 11.0), (x, y, 11.7), 0.2, "M_Fit", seg=10)
    rh.dome((x, y, 11.7), r, r * 1.05, "M_Radome", seg=22, skirt=0.15)
rh.box((0, -20.95, 15.76), (3.8, 4.1, 0.12), "M_DeckTop")               # tower platform
rh.cyl((0, -21.0, 15.8), (0, -21.0, 17.5), 0.55, "M_Fit", seg=20)         # 517 pedestal
rh.lathe([(0.8, 17.3), (0.8, 17.5), (0.0, 17.5)], (0, -21.0, 0), "M_Fit", seg=24)
for s in (-1, 1):
    nh = Vector((s * 1.0, 0, T6)).normalized()
    for yd in (-19.0, -25.5):
        door(rh, Vector((s * (5.5 - T6 * 0.95 + 0.004), yd, UPPER_DECK + 0.95)), nh)
    plate(rh, Vector((s * (5.5 - T6 * 1.2 + 0.004), -22.3, UPPER_DECK + 1.2)), nh, sq(2.0, 1.0), 0.03, "M_Louvre")
    plate(rh, Vector((s * (1.6 - 0.4 * 2.4 / 4.7 + 0.004), -21.0, 13.4)), Vector((s * 4.7, 0, 0.4)).normalized(), sq(2.0, 2.4), 0.03, "M_Louvre")
fine(rh.build(parent=ROOT))
rr = Part("Radar_House_Rails")
rail(rr, [(-1.85, -23.0, 15.82), (1.85, -23.0, 15.82), (1.85, -18.9, 15.82), (-1.85, -18.9, 15.82), (-1.85, -23.0, 15.82)], h=0.9, spacing=1.3)
for s in (-1, 1):
    rail(rr, [(s * 5.2, -27.6, 11.0), (s * 5.2, -17.2, 11.0), (s * 3.3, -15.4, 11.0)], h=1.0)
fine(rr.build(parent=ROOT))

# ================================================================== VLS fields (spec 2.1, 2.6): 8 across x 4 along, two modules
COLS = (-3.5, -2.5, -1.5, -0.5, 0.5, 1.5, 2.5, 3.5)


def vls_field(tag, ycs, ztop, y0, y1, zdeck):
    root = empty(f"VLS_{tag}", (0, (y0 + y1) / 2, ztop), ROOT)
    pl = Part(f"VLS_{tag}_Plinth")
    hx = 4.3
    plp = [(-hx, y0), (hx, y0), (hx, y1), (-hx, y1)]
    co = [(-hx - 0.4, y0 - 0.4), (hx + 0.4, y0 - 0.4), (hx + 0.4, y1 + 0.4), (-hx - 0.4, y1 + 0.4)]
    pl.rings([[(x, y, zdeck(y) - 0.2) for x, y in co], [(x, y, ztop - 0.2) for x, y in co],
              [(x, y, ztop) for x, y in plp]], "M_Deck", cap1=False)
    rows = []
    for yc in ycs:
        rows += [yc + 0.85, yc - 0.85]
    xs = sorted({-hx, hx} | {x + d for x in COLS for d in (-0.37, 0.37)})
    ys = sorted({y0, y1} | {y + d for y in rows for d in (-0.4, 0.4)})
    cells = {(round(x, 3), round(y, 3)) for x in COLS for y in rows}
    for xa, xb in zip(xs[:-1], xs[1:]):
        for ya, yb in zip(ys[:-1], ys[1:]):
            if (round((xa + xb) / 2, 3), round((ya + yb) / 2, 3)) in cells:
                continue
            pl.face([(xa, ya, ztop), (xb, ya, ztop), (xb, yb, ztop), (xa, yb, ztop)], "M_Deck")
    for yc in ycs:
        pl.box((0, yc, ztop + 0.004), (7.9, 0.7, 0.02), "M_LouvreDark")
        for k in range(15):
            pl.box((-3.68 + k * 0.525, yc, ztop + 0.025), (0.04, 0.66, 0.03), "M_Metal")
    pl.box((0, (y0 + y1) / 2, ztop + 0.03), (0.12, y1 - y0 - 0.2, 0.06), "M_Metal")        # centre spine
    for y in rows:
        for x in COLS:
            q = [(x - 0.37, y - 0.4), (x + 0.37, y - 0.4), (x + 0.37, y + 0.4), (x - 0.37, y + 0.4)]
            pl.rings([[(a, b, ztop) for a, b in q], [(a, b, ztop - 1.0) for a, b in q]], "M_FitDark", cap0=False, cap1=True)
            pl.lathe([(0.36, ztop - 0.47), (0.36, ztop - 0.36), (0.31, ztop - 0.34), (0.29, ztop - 0.37), (0.0, ztop - 0.36)], (x, y, 0), "M_VLS", seg=16)
    pl.build(parent=root, pivot=(0, (y0 + y1) / 2, ztop), recalc=False)
    n = 0
    for r, y in enumerate(rows):
        fwd_row = (r % 2 == 0)
        hy = y + 0.475 if fwd_row else y - 0.475
        for x in COLS:
            n += 1
            e = cover(f"VLS_{tag}_Cover_{n:02d}", (x, hy, ztop), root, 180 if fwd_row else 0, 90)
            lid = Part(f"VLS_{tag}_Lid_{n:02d}")
            lid.box((x, y, ztop + 0.055), (0.82, 0.93, 0.08), "M_VLS", bevel=0.025)
            lid.box((x, y, ztop + 0.1), (0.66, 0.78, 0.025), "M_VLS")
            sg = 1 if fwd_row else -1
            for dx in (-0.24, 0.24):
                lid.box((x + dx, hy - sg * 0.055, ztop + 0.07), (0.12, 0.08, 0.1), "M_Metal")
            lid.box((x, y - sg * 0.3, ztop + 0.115), (0.36, 0.05, 0.03), "M_Metal")
            ob = lid.build(parent=None, pivot=(x, hy, ztop))
            ob.parent = e
            ob.matrix_parent_inverse = e.matrix_world.inverted()
            empty(f"VLS_{tag}_Cell_{n:02d}", (x, y, ztop), root)
    return n


YF = 39.55
nf = vls_field("F", (YF + 1.7, YF - 1.7), deck_z(YF) + 0.55, YF - 3.4, YF + 3.4, deck_z)
YA = -31.95
na = vls_field("A", (YA + 1.7, YA - 1.7), UPPER_DECK + 0.55, YA - 3.4, YA + 3.4, lambda y: UPPER_DECK)
print("VLS cells", nf, na)

# ================================================================== mount sockets (spec 4): seats only, modules fitted in game
st = Part("Mount_Seats")
GY = 49.5
GZ = deck_z(GY) + 0.11
st.lathe([(2.4, GZ - 0.25), (2.4, GZ + 0.1), (2.35, GZ + 0.15), (0.0, GZ + 0.15)], (0, GY, 0), "M_Deck", seg=48)
for x, y, z, r in ((0, 27.8, 11.0, 1.4), (0, -40.6, 13.6, 1.3), (-6.0, -44.6, 11.1, 0.8), (6.0, -44.6, 11.1, 0.8),
                   (-6.0, -47.8, 11.1, 0.8), (6.0, -47.8, 11.1, 0.8)):
    st.lathe([(r, z - 0.02), (r, z + 0.05), (r - 0.03, z + 0.07), (0.0, z + 0.07)], (x, y, 0), "M_Deck", seg=32)
st.build(parent=ROOT)
socket("Gun", (0, GY, GZ + 0.15), "hpj38", 0, ROOT)
socket("CIWS_Fwd", (0, 27.8, 11.07), "type1130", 0, ROOT)
socket("HHQ10", (0, -40.6, 13.67), "hhq10", 180, ROOT)
socket("Decoy_1", (-6.0, -44.6, 11.17), "type726", 270, ROOT)
socket("Decoy_2", (6.0, -44.6, 11.17), "type726", 90, ROOT)
socket("Decoy_3", (-6.0, -47.8, 11.17), "type726", 270, ROOT)
socket("Decoy_4", (6.0, -47.8, 11.17), "type726", 90, ROOT)
# no module exists yet for these (list for Takeru): empty sockets, filled automatically once assets/mounts/<kind> exists
socket("Radar_Targeting", (0, 17.3, ROOF + 0.4), "type366", 0, ROOT)
socket("Radar_GunFC", (0, 12.0, 20.62), "type344", 0, ROOT)
socket("Radar_Surface", (0, 7.6, YT + 0.14), "type364", 0, ROOT)
socket("Radar_Air", (0, -21.0, 17.5), "type517", 0, ROOT)
socket("Torpedo_P", (-(hull_hb(-68.0, 3.8) - TORP["depth"] + 0.3), -68.0, TORP["z0"]), "yu7_triple", 270, ROOT)
socket("Torpedo_S", (hull_hb(-68.0, 3.8) - TORP["depth"] + 0.3, -68.0, TORP["z0"]), "yu7_triple", 90, ROOT)

# ================================================================== roll-up hangar door (spec 3): curtain in panels
HZ0, HZ1 = HDOOR["z0"], HDOOR["z1"]
NP = 16
PH = (HZ1 - HZ0) / NP                       # 0.4 m panels of 4 slats each; slats are in the slat normal map
CY = HANGAR_FACE + 0.38                     # curtain plane, inside the 0.25 m face plating
XA, XB = -HDOOR["hx"] - 0.05, HDOOR["hx"] + 0.05
for i in range(NP):
    ztop = HZ1 - i * PH
    lift = (i + 1) * PH + 0.06
    e = empty(f"HangarDoor_Slide_{i + 1:02d}", (0, CY, ztop), ROOT)
    e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (NP * PH + 0.06)
    p = Part(f"HangarDoor_Panel_{i + 1:02d}")
    zb = ztop - PH + 0.002
    p.rings([[(x, CY, ztop), (x, CY, zb), (x, CY + 0.035, zb), (x, CY + 0.035, ztop)] for x in (XA, XB)], "M_Slat")
    if i == NP - 1:
        p.box((0, CY - 0.012, zb + 0.085), (XB - XA - 0.02, 0.09, 0.15), "M_Metal")
        p.box((0, CY - 0.014, zb + 0.005), (XB - XA - 0.04, 0.07, 0.03), "M_Rubber")
    under(p.build(), e)
rl = Part("HangarDoor_Rails")
for xr in (XA - 0.02, XB + 0.02):
    for dy in (-0.075, 0.11):
        rl.box((xr, CY + dy, (HZ0 + HZ1) / 2 + 0.2), (0.14, 0.03, HZ1 - HZ0 + 0.4), "M_Metal")
rl.build(parent=ROOT)
dr = Part("Hangar_Drum")                                              # closed housing: the rolled curtain goes in here
dr.box((0, CY + 0.35, 12.3), (XB - XA + 0.5, 1.05, 0.9), "M_Interior")
dr.cyl((XA - 0.15, CY + 0.35, 12.3), (XB + 0.15, CY + 0.35, 12.3), 0.36, "M_Metal", seg=20)
dr.build(parent=ROOT)
sc = Part("Hangar_Sill")
sc.box((0, CY, FLIGHT_DECK + 0.05), (XB - XA + 0.3, 0.45, 0.1), "M_Metal", bevel=0.02)
sc.build(parent=ROOT)

# hangar face: proud frame round the opening, personnel doors, dark side passage doorways, floodlights, hose box,
# flight-control cab on the starboard step (spec 3)
hf = Part("Hangar_Face")
nb = Vector((0, -1.0, 0))
FY = HANGAR_FACE - 0.004
for cx, cz, w, h in ((0, HZ1 + 0.15, 2 * HDOOR["hx"] + 0.6, 0.3), (-HDOOR["hx"] - 0.15, (HZ0 + HZ1) / 2, 0.3, HZ1 - HZ0),
                     (HDOOR["hx"] + 0.15, (HZ0 + HZ1) / 2, 0.3, HZ1 - HZ0)):
    plate(hf, Vector((cx, FY, cz)), nb, sq(w, h), 0.25, "M_Super")
for s in (-1, 1):
    door(hf, Vector((s * 3.9, FY, FLIGHT_DECK + 1.0)), nb, 0.8, 1.9)
    plate(hf, Vector((s * 7.25, FY, FLIGHT_DECK + 1.1)), nb, sq(1.3, 2.1), 0.01, "M_Portal")
    hf.box((s * 5.4, FY - 0.25, 10.0), (0.7, 0.35, 0.22), "M_Radome")
    hf.box((s * 5.4, FY - 0.1, 9.85), (0.08, 0.25, 0.3), "M_Fit")
    hf.box((s * 1.5, FY - 0.2, 12.9), (0.5, 0.3, 0.18), "M_Radome")
    plate(hf, Vector((s * 2.3, FY, 12.75)), nb, sq(0.9, 0.6), 0.02, "M_Louvre")
plate(hf, Vector((0, FY, 12.75)), nb, sq(2.6, 0.12), 0.06, "M_HangarLight")
hf.box((-5.2, FY - 0.22, FLIGHT_DECK + 1.3), (0.7, 0.4, 0.9), "M_Red", bevel=0.04)
# flight control cab: Y -55.7 .. -54.0, X 3.85 .. 5.35, Z 11.1 .. 12.6, glazed aft and outboard
hf.box((4.6, -54.85, 11.85), (1.5, 1.7, 1.5), "M_Super", bevel=0.05)
plate(hf, Vector((4.6, -55.7 - 0.004, 12.1)), nb, sq(1.3, 0.7), 0.02, "M_Glass")
plate(hf, Vector((5.35 + 0.004, -54.85, 12.1)), Vector((1, 0, 0)), sq(1.4, 0.7), 0.02, "M_Glass")
hf.build(parent=ROOT)

# hangar interior (spec 3): wall frames every 1.6 m, overhead beams, four light fittings, yellow centre line, hose reels
hi = Part("Hangar_Interior")
lights = Part("Hangar_Lights")
for y in np.arange(H0 := HANGAR["y0"] + 0.8, HANGAR["y1"], 1.6):
    for s in (-1, 1):
        hi.box((s * (HANGAR["hx"] - 0.06), y, 8.8), (0.12, 0.16, 6.6), "M_Interior")
    hi.box((0, y, HANGAR["z1"] - 0.18), (2 * HANGAR["hx"], 0.2, 0.36), "M_Interior")
for s in (-1, 1):
    hi.cyl((s * (HANGAR["hx"] - 0.15), HANGAR["y0"] + 0.4, 10.6), (s * (HANGAR["hx"] - 0.15), HANGAR["y1"] - 0.2, 10.6), 0.07, "M_Metal", seg=8)
    hi.cyl((s * (HANGAR["hx"] - 0.25), -45.0, 7.2), (s * (HANGAR["hx"] - 0.05), -45.0, 7.2), 0.42, "M_Red", seg=16)   # hose reel
    door(hi, Vector((s * (HANGAR["hx"] - 0.004), -42.0, FLIGHT_DECK + 1.0)), Vector((-s, 0, 0)), 0.8, 1.9)
    for k in range(2):
        lights.box((s * 1.4, -52.0 + k * 7.5, HANGAR["z1"] - 0.4), (0.18, 1.4, 0.07), "M_HangarLight")
hi.box((0, (HANGAR["y0"] + HANGAR["y1"]) / 2, FLIGHT_DECK + 0.12), (0.18, HANGAR["y1"] - HANGAR["y0"] - 0.4, 0.01), "M_Yellow")
hi.box((0, HANGAR["y1"] + 0.25, 7.0), (3.5, 0.5, 2.6), "M_Fit", bevel=0.03)                          # locker bank, end wall
fine(hi.build(parent=ROOT))
fine(lights.build(parent=ROOT))
empty("Hangar_Spot_1", (0, -47.5, FLIGHT_DECK), ROOT)

# ================================================================== boat bays (spec 1.6): roll-up shutters flush with the plating
BY0, BY1, BZ0, BZ1 = BOAT["y0"] + 0.1, BOAT["y1"] - 0.1, BOAT["z0"], BOAT["z1"] - 0.05
for s, tag in ((-1, "P"), (1, "S")):
    nb_ = 7; ph = (BZ1 - BZ0) / nb_
    for i in range(nb_):
        ztop = BZ1 - i * ph
        lift = (i + 1) * ph + 0.06
        xw = wall_x(-47.6, ztop) - 0.06
        e = empty(f"BoatBay_{tag}_Slide_{i + 1:02d}", (s * xw, 0.5 * (BY0 + BY1), ztop), ROOT)
        e.rotation_mode = 'XYZ'; e.rotation_euler = (0, math.radians(-s * LEAN), 0)
        e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (BZ1 - BZ0 + 0.06)
        bpy.context.view_layer.update()
        p = Part(f"BoatBay_{tag}_Panel_{i + 1:02d}")
        ring = [(ztop, 0.0), (ztop - ph + 0.002, 0.0), (ztop - ph + 0.002, -0.03), (ztop, -0.03)]
        xs = lambda z, d: s * (wall_x(-47.6, z) - 0.06 + d)
        p.rings([[(xs(z, d), y, z) for z, d in ring] for y in ((BY1, BY0) if s > 0 else (BY0, BY1))], "M_SlatHull")
        under(p.build(), e)
    # drum housing at the top of the bay (inside the plating), cradles, launch beam with hoist, strip light
    bi = Part(f"BoatBay_{tag}_Interior")
    xin = wall_x(-47.6, 7.0) - BOAT["depth"]
    bi.box((s * (wall_x(-47.6, 8.4) - 0.45), -47.65, 8.05), (0.6, BOAT["y1"] - BOAT["y0"] - 0.3, 0.7), "M_Interior")
    for yy in (-49.6, -45.7):
        bi.box((s * (xin + 2.2), yy, BZ0 + 0.22), (1.6, 0.3, 0.45), "M_FitDark")
    bi.box((s * (xin + 2.2), -47.65, BZ1 - 0.35), (0.3, 6.2, 0.25), "M_Metal")
    bi.box((s * (xin + 2.2), -47.65, BZ1 - 0.6), (0.5, 0.6, 0.3), "M_Yellow")
    bi.box((s * (xin + 0.4), -47.65, BZ1 - 0.15), (0.15, 3.0, 0.05), "M_HangarLight")
    fine(bi.build(parent=ROOT))
    empty(f"BoatBay_Spot_{tag}", (s * (xin + 2.2), -47.65, BZ0), ROOT)


def rhib(part, cx, cy, cz, L=6.4, B=2.3):
    rings = []
    for k in range(13):
        t = k / 12
        y = cy - L / 2 + L * t
        hw = B / 2 * (1.0 if t < 0.65 else math.cos((t - 0.65) / 0.35 * math.pi / 2) ** 0.7 + 0.02)
        zk = cz - 0.5 + 0.35 * max(0, t - 0.6) ** 2 * 4
        rings.append([(cx, y, zk), (cx + hw * 0.7, y, cz - 0.22), (cx + hw, y, cz + 0.22), (cx - hw, y, cz + 0.22), (cx - hw * 0.7, y, cz - 0.22)])
    part.rings(rings, "M_White", smooth=True)
    path = []
    yb = cy + L / 2 - 1.3; rb = B / 2 - 0.13
    for k in range(9):
        path.append(Vector((cx - rb, cy - L / 2 + 0.25 + (yb - cy + L / 2 - 0.25) * k / 8, cz + 0.32)))
    for k in range(1, 12):
        a = math.pi - math.pi * k / 12
        path.append(Vector((cx + rb * math.cos(a), yb + 1.2 * math.sin(a), cz + 0.32 + 0.15 * math.sin(a))))
    for k in range(9):
        path.append(Vector((cx + rb, yb - (yb - cy + L / 2 - 0.25) * k / 8, cz + 0.32)))
    rings = []
    nrm = Vector((0, 0, 1))
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        sd = t.cross(nrm).normalized(); up_ = sd.cross(t).normalized()
        rr = 0.26 if 0 < i < len(path) - 1 else 0.19
        rings.append([p + (sd * math.cos(2 * math.pi * j / 12) + up_ * math.sin(2 * math.pi * j / 12)) * rr for j in range(12)])
    part.rings(rings, "M_Orange", smooth=True)
    part.box((cx, cy + 0.2, cz + 0.5), (0.8, 0.7, 0.6), "M_Fit", bevel=0.1)
    part.box((cx, cy + 0.58, cz + 0.9), (0.75, 0.05, 0.3), "M_Glass", pitch=-25)
    part.box((cx, cy - L / 2 + 0.1, cz + 0.5), (0.5, 0.6, 0.65), "M_FitDark", bevel=0.13)


bt = Part("RHIBs")
for s in (-1, 1):
    xin = wall_x(-47.6, 7.0) - BOAT["depth"]
    rhib(bt, s * (xin + 2.2), -47.65, BZ0 + 0.95)
fine(bt.build(parent=ROOT))

# ================================================================== torpedo doors (spec 1.4): hinged on top, open outward
for s, tag in ((-1, "P"), (1, "S")):
    zt, zb = TORP["z1"], TORP["z0"]
    xt, xb = hull_hb(-68.0, zt), hull_hb(-68.0, zb)
    e = cover(f"TorpDoor_{tag}_Cover_1", (s * (xt + 0.01), -68.0, zt), ROOT, -90 if s > 0 else 90, 100, rate=0.25)
    p = Part(f"TorpDoor_{tag}_Leaf")
    y0, y1 = TORP["y0"] + 0.03, TORP["y1"] - 0.03
    outer = [(s * (xt + 0.01), y0, zt - 0.02), (s * (xt + 0.01), y1, zt - 0.02), (s * (xb + 0.01), y1, zb + 0.02), (s * (xb + 0.01), y0, zb + 0.02)]
    inner = [(x - s * 0.06, y, z) for x, y, z in outer]
    p.rings([outer, inner], "M_Hull")
    for yh in (-69.3, -68.0, -66.7):
        p.cyl((s * (xt + 0.05), yh - 0.25, zt - 0.05), (s * (xt + 0.05), yh + 0.25, zt - 0.05), 0.07, "M_Metal", seg=8)
    under(p.build(), e)

# ================================================================== bow bulwark (spec 1.3), stem head, fairleads
bk = Part("Bulwark")
ys = list(np.arange(38.5, 77.4, 0.8)) + [77.45]
rings_o, rings_i = [], []
for y in ys:
    dz = deck_z(y)
    h = 0.8 + 0.2 * (y - 38.5) / 39.0
    x0 = hb_de(y) - 0.02
    fl = 0.12 * (y - 38.5) / 39.0                                    # flare carried on up
    rings_o.append((y, x0, dz, x0 + fl, dz + h))
for s in (-1, 1):
    rings = []
    for y, x0, z0, x1, z1 in rings_o:
        ring = [(x0, y, z0 - 0.05), (x1, y, z1), (x1 - 0.12, y, z1), (x0 - 0.12, y, z0 - 0.05)]
        if s < 0:
            ring = [(-x, yy, zz) for x, yy, zz in reversed(ring)]
        rings.append(ring)
    bk.rings(rings, "M_Hull")
    for y in np.arange(40.0, 76.0, 1.5):                               # inboard stiffener brackets
        x0 = hb_de(y) - 0.14
        bk.box((s * (x0 - 0.18), y, deck_z(y) + 0.38), (0.36, 0.06, 0.7), "M_Super", taper=(0.3, 1.0))
# stem head: wedge carrying the stem line from the deck (Y 77.5) up to 78.5, Z 8.6
bk.rings([[(-0.12, 77.2, 7.55), (0.12, 77.2, 7.55), (0.12, 77.2, 8.62), (-0.12, 77.2, 8.62)],
          [(-0.06, 78.5, 8.55), (0.06, 78.5, 8.55), (0.06, 78.5, 8.62), (-0.06, 78.5, 8.62)]], "M_Hull")
bk.build(parent=ROOT)
fl = Part("Fairleads")
for s in (-1, 1):
    for y in (64.8, 51.4):
        z = deck_z(y) + 0.45
        x = hb_de(y) + 0.06
        fl.lathe([(0.25, -0.06), (0.36, -0.06), (0.36, 0.06), (0.25, 0.08)], (s * x, y, z), "M_Black", seg=16, axis='Y', yaw=90 * s)
    for y, z in ((-10.8, 8.2), (-75.8, 2.9)):
        x = hull_hb(y, z) + 0.04
        fl.lathe([(0.22, -0.05), (0.32, -0.05), (0.32, 0.05), (0.22, 0.07)], (s * x, y, z), "M_Black", seg=16, axis='Y', yaw=90 * s)
fine(fl.build(parent=ROOT))

# ================================================================== deck fittings, rafts, lifebuoys, whips (spec 1.3, 2)
fc = Part("Deck_Fittings")
for x in (-1.6, 1.6):                                                  # capstans
    y = 61.0; z = deck_z(y) + 0.1
    fc.lathe([(0.45, -0.1), (0.45, 0.1), (0.3, 0.2), (0.27, 0.6), (0.35, 0.68), (0.35, 0.8), (0.0, 0.82)], (x, y, z), "M_Fit", seg=18)
    for k in range(16):                                                # chains to the hawse pipes
        yy = 62.0 + k * 0.45
        fc.box((x * (1 - k / 22), yy, deck_z(yy) + 0.13), (0.12 if k % 2 else 0.28, 0.42, 0.28 if k % 2 else 0.12), "M_Black")
    fc.lathe([(0.45, -0.05), (0.45, 0.06), (0.3, 0.1), (0.0, 0.1)], (x * 0.27, 69.5, deck_z(69.5)), "M_Fit", seg=16)
fc.cyl((0, 78.2, 8.6), (0, 78.2, 13.1), 0.06, "M_Fit", r1=0.03, seg=6)                     # jackstaff
for y in (72.0, 55.0, 44.5, 30.5, 12.0, -6.0, -30.0):     # critic 1: none on the flight deck
    for s in (-1, 1):
        z = deck_z(y)
        x = s * (hb_de(y) - 0.9)
        for dy in (-0.38, 0.38):
            fc.lathe([(0.18, -0.05), (0.18, 0.42), (0.24, 0.47), (0.24, 0.54), (0.0, 0.54)], (x, y + dy, z + 0.05), "M_Fit", seg=12)
for y in (66.0, 57.0, 45.0):
    fc.box((0, y, deck_z(y) + 0.13), (1.0, 1.2, 0.12), "M_Fit", bevel=0.04)
fc.cyl((-1.5, -78.1, FLIGHT_DECK), (-1.5, -78.1, FLIGHT_DECK + 4.0), 0.05, "M_Fit", r1=0.03, seg=6)  # ensign staff
fc.box((-7.6, -77.9, FLIGHT_DECK + 0.7), (0.2, 0.2, 1.4), "M_Fit")                                     # light post
fc.dome((-7.6, -77.9, FLIGHT_DECK + 1.4), 0.15, 0.2, "M_Glass", seg=10, rings=3)
for s in (-1, 1):
    # rafts: two on the ledge outboard of the forward base, five on the walkway by the aft radar house
    for k in range(2):
        raft(fc, s * (wall_x(30.3, 8.8) - 0.75), 30.9 - k * 1.5, UPPER_DECK)
    for k in range(5):
        raft(fc, s * (wall_x(-22.0, 8.8) - 0.7), -16.4 - k * 2.4, UPPER_DECK)
    # rafts on the CIWS platform aft corners (ref5)
    raft(fc, s * 6.6, 25.2, 11.0, along_y=False)
    # lifebuoys on the hangar upper tier walls and the bridge sides
    lifebuoy(fc, Vector((s * (3.6 - T6 * 1.2 + 0.004), -46.0, 12.3)), Vector((s, 0, 0)))
    lifebuoy(fc, Vector((s * (wall_x(12.0, 12.0) + 0.004), 12.0, 12.0)), Vector((s, 0, T8)).normalized())
    # doors on the forward base front chamfers, red lockers
    door(fc, Vector((s * 5.2, 33.2 - T8 * 1.0 - (5.2 - 4.0) - 0.3, 7.95)), Vector((s * 1.0, 1.0, 0)).normalized())
    fc.box((s * 2.4, 33.2 - T8 * 0.7 + 0.2, 7.4), (0.8, 0.35, 1.1), "M_Red", bevel=0.04)
    # critic 2: doorways in the bridge's aft diagonal, inside the well behind the fairing (ref1, ref6)
    _bh = bridge_half(UPPER_DECK + 0.95)
    for f_ in (0.35, 0.7):
        xd = _bh[0][0] + (_bh[1][0] - _bh[0][0]) * f_; yd = _bh[0][1] + (_bh[1][1] - _bh[0][1]) * f_
        door(fc, Vector((s * xd + s * 0.004, yd - 0.004, UPPER_DECK + 0.95)), Vector((s * 1.0, -1.0, 0)).normalized())
for x, y, z, L in ((2.9, -54.6, 13.6, 7.0), (5.6, -36.4, 11.1, 9.0), (3.9, 4.2, 12.6, 7.0), (5.4, 29.6, 11.0, 6.0)):      # critic 1: the whip stood in front of the array
    for s in (-1, 1):
        whip(fc, s * x, y, z, L)
for x in (-2.0, 2.0):                                                  # small domes on the hangar roof aft edge
    fc.cyl((x, -54.3, 13.6), (x, -54.3, 14.0), 0.15, "M_Fit", seg=10)
    fc.dome((x, -54.3, 14.0), 0.4, 0.42, "M_Radome", seg=18, skirt=0.1)
for x, y in ((-2.3, -50.0), (2.3, -50.0)):                             # ready lockers on the hangar roof
    fc.box((x, y, 13.6 + 0.45), (1.1, 0.7, 0.9), "M_Fit", bevel=0.05)
fine(fc.build(parent=ROOT))

# ================================================================== rails and flight deck nets
rl = Part("Rails")
for s in (-1, 1):
    rail(rl, [(s * (hb_de(y) - 0.12), y, deck_z(y) + 0.06) for y in np.arange(33.6, 38.7, 1.6)])               # notch
    rail(rl, [(s * (hb_de(y) - 0.12), y, UPPER_DECK + 0.06) for y in np.arange(-31.0, 4.6, 2.9)])                 # upper deck, between the two side fairings
    rail(rl, [(s * (wall_x(y, LOW_TOP) - 0.12), y, LOW_TOP) for y in np.linspace(-55.5, -37.4, 7)], h=1.0)       # hangar steps
    rail(rl, [(s * 3.4, -55.5, 13.6), (s * 3.4, -38.2, 13.6)], h=1.0)                                         # hangar roof
    rail(rl, [(s * (wall_x(23.6, 11.0) - 0.12), 23.6, 11.0), (s * (wall_x(29.0, 11.0) - 0.12), 29.0, 11.0)], h=1.0)   # CIWS platform
rail(rl, [(-3.6, 32.6, 11.0), (3.6, 32.6, 11.0)], h=1.0)
fine(rl.build(parent=ROOT))
nt = Part("FlightDeck_Nets")
for s in (-1, 1):
    ys = np.arange(-59.8, -78.6, -2.7)
    for y0, y1 in zip(ys[:-1], ys[1:]):
        xa = hb_de(y0) - 0.02; xb = hb_de(y1) - 0.02
        a = Vector((s * xa, y0, FLIGHT_DECK)); b = Vector((s * xb, y1, FLIGHT_DECK)); o = Vector((s * 0.15, 0, 1.0))
        nt.face([a, b, b + o, a + o] if s > 0 else [a, a + o, b + o, b], "M_Net")
        nt.cyl(a, a + o, 0.035, "M_Fit", seg=5)
        nt.cyl(a + o, b + o, 0.028, "M_Fit", seg=4)
xs_ = np.linspace(-7.6, 7.6, 7)
for x0, x1 in zip(xs_[:-1], xs_[1:]):
    yt = transom_y(FLIGHT_DECK) + 0.05
    a = Vector((x0, yt, FLIGHT_DECK)); b = Vector((x1, yt, FLIGHT_DECK)); o = Vector((0, -0.15, 1.0))
    nt.face([a, a + o, b + o, b], "M_Net")
    nt.cyl(a, a + o, 0.035, "M_Fit", seg=5)
    nt.cyl(a + o, b + o, 0.028, "M_Fit", seg=4)
fine(nt.build(parent=ROOT))

# ================================================================== anchors: stem anchor and both bower anchors in their pockets
an = Part("Anchors")


def anchor(part, c, out, lean):
    up = Vector((0, 0, 1)); ax = (math.cos(math.radians(lean)) * up + math.sin(math.radians(lean)) * out).normalized()
    side = up.cross(out).normalized()
    top = c + ax * 1.3
    part.cyl(c, top, 0.13, "M_Black", r1=0.1, seg=10)
    part.lathe([(0.0, -0.06), (0.2, -0.06), (0.22, 0.06), (0.0, 0.08)], top + ax * 0.04, "M_Black", seg=12)
    part.cyl(c - side * 0.6, c + side * 0.6, 0.17, "M_Black", seg=12)
    for sg in (-1, 1):
        a = c + side * sg * 0.35
        b = c + side * sg * 0.76 + ax * 0.72
        part.cyl(a, b, 0.17, "M_Black", r1=0.05, seg=8)


sz = 4.0
anchor(an, Vector((0, 69.3 + sz * 7.45 / 8.2 + 0.25, sz - 0.7)), Vector((0, 1, 0)), 0)
for s in (-1, 1):
    anchor(an, Vector((s * (hull_hb(69.3, 4.0) - 0.15), 69.3, 3.85)), Vector((s, 0, 0)), 28)
an.build(parent=ROOT)

# ================================================================== spots
empty("Spot_1", (0, -68.3, FLIGHT_DECK), ROOT)
print("fittings done")
