# Type 054B fittings (spec 4): rigged weapons and sensors (origin on each axis, built facing the bow; the game
# rig's StowYaw turns the ones that stow another way), VLS lids, doors, masts, stack, boats, deck gear, rails, nets.
# Rig conventions (ships/ModelRig.cs): X > X_Train (about up) > X_Elev (about across); X_Rot spinners;
# X_Cover_* hinged covers open about their local X by the "open_deg" custom property (group = X);
# X_Slide_* sliding doors move along their local X by "slide_m".
import math
import json
import numpy as np
from mathutils import Vector, Matrix
import bpy
from jklib import Part, empty, deck_z, HB_KN, hull_hb, rotm, offset_poly, LEAN, transom_y

ROOT = bpy.data.objects["Type054B"]
TL = math.tan(math.radians(LEAN))
FINE = []


def fine(ob):
    ob["fine"] = 1
    FINE.append(ob.name)
    return ob


def wall_x(y, z):
    return float(HB_KN(y)) - 0.004 - TL * max(0.0, z - deck_z(y))


def frame_from_normal(n, up=Vector((0, 0, 1))):
    n = Vector(n).normalized()
    x = up.cross(n)
    if x.length < 1e-6:
        x = Vector((1, 0, 0))
    x.normalize()
    y = n.cross(x).normalized()
    return x, y, n


def plate(part, c, n, poly, thick, m, up=Vector((0, 0, 1))):
    x, y, nn = frame_from_normal(n, up)
    c = Vector(c)
    back = [c + x * u + y * v for u, v in poly]
    front = [p + nn * thick for p in back]
    part.rings([back, front], m)


def rrect(w, h, r, k=3):
    """Rounded rectangle outline (CCW) centred on 0."""
    out = []
    for cx, cy, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for i in range(k + 1):
            a = math.radians(a0 + 90 * i / k)
            out.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return out


def wall_frame(s, y, z):
    """Point on the flush side wall and its outward normal / up vector (wall leans inboard by LEAN)."""
    n = Vector((s * math.cos(math.radians(LEAN)), 0, math.sin(math.radians(LEAN))))
    up = Vector((-s * math.sin(math.radians(LEAN)), 0, math.cos(math.radians(LEAN))))
    return Vector((s * wall_x(y, z), y, z)), n, up


def cover(name, pivot, parent, yaw, open_deg):
    """Hinged cover pivot: local X along the hinge, positive rotation opens it (yaw turns local X in plan)."""
    e = empty(name, pivot, parent)
    e.rotation_mode = 'XYZ'
    e.rotation_euler = (0, 0, math.radians(yaw))
    e["open_deg"] = float(open_deg)
    bpy.context.view_layer.update()
    return e


def build_in(part, e):
    """Build a part (world coordinates) under a rotated empty, keeping its world position."""
    ob = part.build(parent=None, pivot=e.matrix_world.translation)
    ob.parent = e
    ob.matrix_parent_inverse = e.matrix_world.inverted() @ Matrix.Translation(Vector(ob.location)) @ Matrix.Translation(-Vector(ob.location))
    ob.matrix_world = Matrix.Translation(e.matrix_world.translation)
    return ob


def lifeline(part, pts, h=1.1, spacing=2.0):
    seg = []
    for a, b in zip(pts[:-1], pts[1:]):
        a = Vector(a); b = Vector(b)
        n = max(1, int((b - a).length / spacing))
        for k in range(n):
            seg.append(a.lerp(b, k / n))
    seg.append(Vector(pts[-1]))
    for p in seg:
        part.cyl(p, p + Vector((0, 0, h)), 0.025, "M_Fit", seg=4, cap0=False)
    for frac in (0.36, 0.68, 1.0):
        for a, b in zip(seg[:-1], seg[1:]):
            part.cyl(a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac)), 0.014 if frac < 1 else 0.022,
                     "M_Fit", seg=4, cap0=False, cap1=False)


# ================================================================== 100 mm gun (spec 4.1)
GY = 49.0; GZ = deck_z(GY) + 0.10
gun = empty("Gun100", (0, GY, GZ), ROOT)
tr = Part("Gun100_Train")
tr.lathe([(1.7, -0.08), (1.7, 0.12), (1.78, 0.12), (1.78, 0.2), (1.6, 0.22), (1.6, 0.35), (0.0, 0.35)], (0, GY, GZ), "M_Fit", seg=40)
for k in range(24):                                                   # flange bolts
    a = 2 * math.pi * k / 24
    tr.cyl((1.7 * math.cos(a), GY + 1.7 * math.sin(a), GZ + 0.2), (1.7 * math.cos(a), GY + 1.7 * math.sin(a), GZ + 0.25), 0.035, "M_Metal", seg=6)
ZB, ZT, R = 0.30, 3.25, 1.35


TY, TZ = GY + 0.9, GZ + 1.9          # trunnion axis: 0.9 m ahead of the train axis, 1.9 m above the deck
SLOT, ZF = 0.45, 1.0                   # cradle slot half-width and slot floor height above the base
SLOT_Y0 = -0.2                         # slot runs from here (on the roof) forward and down the front face


def cupola_ring(yl, w, zt, r, notch):
    """Cross-section: flat vertical sides, rounded roof corners of radius r, and the cradle slot cut
    down through the roof to ZF (notch False collapses the slot onto the roof line)."""
    r = min(r, w * 0.95, zt - ZB - 0.05, w - SLOT - 0.04)
    ring = [(-w, GY + yl, GZ + ZB), (w, GY + yl, GZ + ZB)]
    for i in range(7):
        a = (math.pi / 2) * i / 6
        ring.append((w - r + r * math.cos(a), GY + yl, GZ + zt - r + r * math.sin(a)))
    zf = GZ + (ZF if notch else zt)
    ring += [(SLOT, GY + yl, GZ + zt), (SLOT, GY + yl, zf), (-SLOT, GY + yl, zf), (-SLOT, GY + yl, GZ + zt)]
    for i in range(7):
        a = math.pi / 2 + (math.pi / 2) * i / 6
        ring.append((-w + r + r * math.cos(a), GY + yl, GZ + zt - r + r * math.sin(a)))
    return ring


rings = []
for i in range(9):                     # rounded back: roof curves down into the back face
    a = (math.pi / 2) * (1 - i / 8)
    yl = -1.0 - 1.4 * math.sin(a)
    zt = ZT - 1.4 * (1 - math.cos(a))
    rings.append(cupola_ring(yl, 1.7, zt, 0.55, False))
rings.append(cupola_ring(SLOT_Y0, 1.7, ZT, 0.55, False))   # back wall of the slot (welded)
for yl in (SLOT_Y0, 0.0, 0.7):
    rings.append(cupola_ring(yl, 1.7, ZT, 0.55, True))
for i, yl in enumerate((1.2, 1.65, 2.0)):  # two front facets closing on the slot cheeks
    w = 1.7 - (yl - 0.7) * (1.7 - 0.6) / 1.3
    rings.append(cupola_ring(yl, w, ZT - 0.08 * (i + 1), 0.5, True))
tr.rings(rings, "M_Fit", smooth=False)
# trunnion bearing housings on the slot cheeks (inside faces), seen through the slot
for s in (-1, 1):
    tr.cyl((s * SLOT, TY, TZ), (s * (SLOT - 0.025), TY, TZ), 0.26, "M_Metal", seg=20)
    tr.cyl((s * (SLOT - 0.025), TY, TZ), (s * (SLOT - 0.035), TY, TZ), 0.16, "M_Metal", seg=16)
# access door outline (port side), hand rail and sighting hood
tr.box((-1.72, GY - 0.4, GZ + 1.5), (0.04, 0.8, 1.2), "M_Fit", bevel=0.06)
tr.box((-1.75, GY - 0.05, GZ + 1.5), (0.05, 0.05, 0.25), "M_Metal")
tr.box((-0.9, GY - 0.9, GZ + ZT + 0.02), (0.7, 1.2, 0.06), "M_Fit", bevel=0.03)
gtr = tr.build(parent=gun, pivot=(0, GY, GZ), weld=0.0005)
# elevating mass: trunnion drum between the cheeks, cradle body, recuperator, mantlet shield, barrel
el = Part("Gun100_Elev")
el.cyl((-0.40, TY, TZ), (0.40, TY, TZ), 0.40, "M_Fit", seg=28)                       # trunnion drum
for s in (-1, 1):
    el.cyl((s * 0.40, TY, TZ), (s * 0.408, TY, TZ), 0.15, "M_Metal", seg=16)          # trunnion pins
el.box((0, TY + 0.35, TZ + 0.03), (0.70, 1.9, 0.56), "M_Fit", bevel=0.08)            # cradle body
el.cyl((0, TY - 0.45, TZ + 0.36), (0, TY + 1.05, TZ + 0.36), 0.10, "M_Metal", seg=12)   # recuperator
el.cyl((-0.2, TY - 0.3, TZ - 0.24), (-0.2, TY + 1.0, TZ - 0.24), 0.07, "M_Metal", seg=10)  # recoil buffers
el.cyl((0.2, TY - 0.3, TZ - 0.24), (0.2, TY + 1.0, TZ - 0.24), 0.07, "M_Metal", seg=10)
el.lathe([(0.0, 0.0), (0.42, 0.0), (0.42, 0.25), (0.40, 0.45), (0.33, 0.80), (0.27, 0.95), (0.24, 1.0), (0.0, 1.0)],
         (0, TY + 1.1, TZ + 0.03), "M_Fit", seg=28, axis='Y')                       # rounded mantlet
el.lathe([(0.0, 0.0), (0.21, 0.0), (0.21, 1.5), (0.20, 1.55), (0.18, 4.6), (0.15, 5.6), (0.19, 5.7), (0.19, 6.3), (0.14, 6.4), (0.11, 6.4), (0.11, 6.35)],
         (0, TY + 0.6, TZ), "M_Fit", seg=18, axis='Y')
eob = el.build(parent=gtr, pivot=(0, TY, TZ))
empty("Gun100_Muzzle", (0, TY + 7.0, TZ), eob)


# ================================================================== VLS (spec 4.2): 32 lids hinged fore-aft
vls = empty("VLS", (0, 39.0, 7.0), ROOT)
pl = Part("VLS_Plinth")
z0 = deck_z(35.0) - 0.1
plp = [(-3.3, 35.0), (3.3, 35.0), (3.3, 43.0), (-3.3, 43.0)]
pl.rings([[(x, y, z0) for x, y in plp], [(x, y, 6.88) for x, y in offset_poly(plp, -0.06)],
          [(x, y, 7.0) for x, y in offset_poly(plp, 0.06)]], "M_VLS")
# vent strips with gratings between each module's two columns
for xc in (-1.6, 1.6):
    for yc in (41.1, 36.9):
        pl.box((xc, yc, 7.0), (0.68, 3.7, 0.05), "M_LouvreDark")
        for k in range(9):
            pl.box((xc, yc - 1.7 + k * 0.425, 7.03), (0.66, 0.05, 0.04), "M_Metal")
# cell pits and canister caps (seen when the lids open)
COLS = (-2.45, -0.75, 0.75, 2.45)
ROWS = (42.525, 41.575, 40.625, 39.675, 38.325, 37.375, 36.425, 35.475)
for y in ROWS:
    for x in COLS:
        q = [(x - 0.4, y - 0.38), (x + 0.4, y - 0.38), (x + 0.4, y + 0.38), (x - 0.4, y + 0.38)]
        pl.rings([[(a, b, 7.002) for a, b in q], [(a, b, 6.0) for a, b in q]], "M_Interior", cap0=False, cap1=True)
        pl.lathe([(0.3, 6.0), (0.3, 6.08), (0.0, 6.1)], (x, y, 0), "M_FitDark", seg=12)
pl.build(parent=vls, pivot=(0, 39.0, 7.0), recalc=False)
n = 0
for r, y in enumerate(ROWS):
    for c, x in enumerate(COLS):
        n += 1
        hx = x - 0.475 if x in (-2.45, 0.75) else x + 0.475            # hinge edge away from the vent strip
        hx = {-2.45: -2.925, -0.75: -0.275, 0.75: 0.275, 2.45: 2.925}[x]
        swing = -1 if x in (-2.45, 0.75) else 1                          # -1 = lid swings toward -X
        # local X along the hinge: toward -Y for -X swings, +Y for +X swings (positive rotation lifts the free edge)
        e = cover(f"VLS_Cover_{n:02d}", (hx, y, 7.0), vls, -90 if swing < 0 else 90, 90)
        lid = Part(f"VLS_Lid_{n:02d}")
        # lid in world coordinates (closed), built then parented to the hinge pivot
        lid.box((x, y, 7.055), (0.93, 0.84, 0.08), "M_VLS", bevel=0.025)
        lid.box((x, y, 7.1), (0.78, 0.68, 0.025), "M_VLS")
        for dy in (-0.25, 0.25):                                          # hinge lugs on the hinge edge
            lid.box((hx - swing * 0.055, y + dy, 7.07), (0.08, 0.12, 0.1), "M_Metal")
        lid.box((x + swing * 0.3, y, 7.115), (0.05, 0.36, 0.03), "M_Metal")   # actuator strut fairing
        ob = lid.build(parent=None, pivot=(hx, y, 7.0))
        ob.parent = e
        ob.matrix_parent_inverse = e.matrix_world.inverted()
        empty(f"VLS_Cell_{n:02d}", (x, y, 7.0), vls)


# ================================================================== Type 1130 CIWS (spec 4.3)
CB = Vector((0, 25.5, 9.4))
ciws = empty("CIWS", CB, ROOT)
t = Part("CIWS_Train")
t.lathe([(1.3, -0.05), (1.3, 0.18), (1.18, 0.25), (1.18, 0.4), (0.0, 0.4)], CB, "M_Fit", seg=32)
for s in (-1, 1):
    # side housing with the big bolted drum cover on its outer face
    t.box((s * 1.05, CB.y - 0.1, CB.z + 1.3), (1.0, 2.4, 1.85), "M_Fit", bevel=0.12)
t.build(parent=ciws, pivot=CB)
ctr = bpy.data.objects["CIWS_Train"]
# bolted drum covers on the outer faces (axis along X)
dr = Part("CIWS_Drums")
for s in (-1, 1):
    c = Vector((s * 1.56, CB.y + 0.15, CB.z + 1.35))
    prof = [(0.0, 0.0), (0.76, 0.0), (0.76, 0.1), (0.72, 0.15), (0.2, 0.2), (0.0, 0.2)]
    rings = []
    for r_, h in prof:
        rings.append([c + Vector((s * h, r_ * math.cos(2 * math.pi * i / 28), r_ * math.sin(2 * math.pi * i / 28))) for i in range(28)])
    dr.rings(rings, "M_Fit", cap0=False, cap1=False, smooth=True)
    for k in range(16):                                                    # rim bolts
        a = 2 * math.pi * k / 16
        p = c + Vector((s * 0.11, 0.7 * math.cos(a), 0.7 * math.sin(a)))
        dr.cyl(p, p + Vector((s * 0.04, 0, 0)), 0.025, "M_Metal", seg=5)
    dr.box((c.x + s * 0.2, c.y - 0.3, c.z - 0.25), (0.04, 0.35, 0.3), "M_Fit")  # small hatch
dr.build(parent=ctr, pivot=CB)
# on-mount tracking radar (port rear) and EO director (starboard rear): posts turn with the mount
sp = Part("CIWS_SensorPosts")
sp.lathe([(0.32, 0.0), (0.28, 0.5), (0.2, 0.55), (0.0, 0.55)], (-0.95, CB.y - 0.95, CB.z + 2.2), "M_Fit", seg=16)
sp.lathe([(0.25, 0.0), (0.18, 0.13), (0.0, 0.15)], (0.95, CB.y - 0.95, CB.z + 2.2), "M_Fit", seg=16)
sp.build(parent=ctr, pivot=CB)
rd = Part("CIWS_Radar_Elev")
rc = Vector((-0.95, CB.y - 0.95, CB.z + 3.0))
rd.box(rc + Vector((0, -0.25, 0)), (0.35, 0.45, 0.5), "M_Fit", bevel=0.06)
dish = []
for r_, h in ((0.0, 0.55), (0.25, 0.5), (0.6, 0.32), (0.6, 0.22), (0.58, 0.18), (0.0, 0.18)):
    dish.append([rc + Vector((r_ * math.cos(2 * math.pi * i / 28), h, r_ * math.sin(2 * math.pi * i / 28))) for i in range(28)])
rd.rings(dish, "M_Radome", cap0=False, cap1=False, smooth=True)
rd.build(parent=ctr, pivot=rc)
eo = Part("CIWS_EO_Elev")
ec = Vector((0.95, CB.y - 0.95, CB.z + 2.68))
eo.lathe([(0.0, -0.35), (0.2, -0.33), (0.3, -0.2), (0.35, 0.0), (0.3, 0.2), (0.2, 0.33), (0.0, 0.35)], ec, "M_Fit", seg=20, axis='Y')
eo.box(ec + Vector((0, 0.33, 0)), (0.3, 0.06, 0.24), "M_Glass")
eo.build(parent=ctr, pivot=ec)
ce = Part("CIWS_Elev")
TZc = CB.z + 1.25
TP = Vector((0, CB.y, TZc))
ce.box(TP + Vector((0, 0.0, 0)), (1.0, 1.4, 0.9), "M_Fit", bevel=0.15)              # cradle body
# tapered open lattice shroud: triangulated plate frame round the rear half of the barrels
sh_y0, sh_y1 = CB.y + 0.6, CB.y + 1.75
for k in range(6):
    a = 2 * math.pi * k / 6
    a2 = 2 * math.pi * (k + 1) / 6
    p0 = Vector((0.5 * math.cos(a), sh_y0, TZc + 0.5 * math.sin(a)))
    p1 = Vector((0.34 * math.cos(a), sh_y1, TZc + 0.34 * math.sin(a)))
    q1 = Vector((0.34 * math.cos(a2), sh_y1, TZc + 0.34 * math.sin(a2)))
    ce.cyl(p0, p1, 0.035, "M_Fit", seg=4)
    ce.cyl(p0, q1, 0.03, "M_Fit", seg=4)
for yy, rr in ((sh_y0, 0.5), (sh_y1, 0.34)):
    ce.lathe([(rr, -0.04), (rr, 0.04), (rr - 0.06, 0.04), (rr - 0.06, -0.04)], (0, yy, TZc), "M_Fit", seg=16, axis='Y')
for k in range(11):                                                       # 11 barrels in a 0.42 m ring
    a = 2 * math.pi * k / 11
    ce.cyl((0.16 * math.cos(a), CB.y + 0.5, TZc + 0.16 * math.sin(a)), (0.16 * math.cos(a), CB.y + 2.75, TZc + 0.16 * math.sin(a)), 0.032, "M_Black", seg=6)
for yy in (CB.y + 2.0, CB.y + 2.6):                                       # clamp discs
    ce.lathe([(0.23, -0.04), (0.23, 0.04), (0.0, 0.04)], (0, yy, TZc), "M_Black", seg=16, axis='Y')
ceo = ce.build(parent=ctr, pivot=TP)
empty("CIWS_Muzzle", (0, CB.y + 2.75, TZc), ceo)


# ================================================================== HHQ-10 (spec 4.4) built facing the bow, stowed aft by StowYaw 180
HB = Vector((0, -44.5, 11.0))
hq = empty("HHQ10", HB, ROOT)
ht = Part("HHQ10_Train")
oc = [(x * 0.95, y * 0.95) for x, y in [(math.cos(math.pi / 8 + k * math.pi / 4), math.sin(math.pi / 8 + k * math.pi / 4)) for k in range(8)]]
ht.rings([[(x, HB.y + y, HB.z) for x, y in oc], [(x * 1.05, HB.y + y * 1.05, HB.z + 0.25) for x, y in oc],
          [(x * 0.9, HB.y + y * 0.9, HB.z + 0.5) for x, y in oc]], "M_Fit")
# single side arm on the launcher's own right (starboard when facing forward) with three access panels
ht.box((1.25, HB.y - 0.1, HB.z + 1.55), (0.9, 1.6, 2.1), "M_Fit", bevel=0.06)
ht.box((1.25, HB.y - 0.1, HB.z + 2.62), (0.96, 1.66, 0.06), "M_Fit")
for k, (zz, hh) in enumerate(((1.2, 0.55), (1.85, 0.6), (2.45, 0.35))):
    ht.box((1.71, HB.y - 0.1, HB.z + zz), (0.03, 0.75, hh), "M_Fit", bevel=0.01)
    ht.box((1.73, HB.y - 0.1, HB.z + zz), (0.03, 0.04, hh * 0.45), "M_Metal")
ht.box((0.97, HB.y - 0.1, HB.z + 0.78), (0.42, 1.3, 0.5), "M_Fit", bevel=0.05)   # yoke foot, outboard of the launcher swing
htr = ht.build(parent=hq, pivot=HB)
he = Part("HHQ10_Elev")
EP = Vector((0, HB.y, HB.z + 2.2))
# octagonal launcher box with the notch at the bottom middle, 2.6 long x 1.9 wide x 1.7 high
sec = [(-0.95, -0.55), (-0.62, -0.85), (-0.22, -0.85), (-0.22, -0.62), (0.22, -0.62), (0.22, -0.85), (0.62, -0.85),
       (0.95, -0.55), (0.95, 0.55), (0.62, 0.85), (-0.62, 0.85), (-0.95, 0.55)]
ring = lambda yy, k=1.0: [EP + Vector((x * k - 0.25, yy, z * k)) for x, z in sec]
he.rings([ring(-1.3, 0.97), ring(-1.22), ring(1.22), ring(1.3, 0.97)], "M_Fit")
for row in range(6):                                                    # 24 tube mouths with red covers (front)
    for col in range(4):
        x = -0.25 + (col - 1.5) * 0.36 + (0.18 if row % 2 else 0)
        z = (row - 2.5) * 0.24
        if row % 2 and col == 3:
            x -= 0.36 * 4
        if abs(z) < 0.3 and abs(x + 0.25) < 0.25:
            continue
        he.cyl(EP + Vector((x, 1.29, z)), EP + Vector((x, 1.33, z)), 0.11, "M_Red", seg=14)
eh = he.build(parent=htr, pivot=EP)
empty("HHQ10_Muzzle", EP + Vector((-0.25, 1.33, 0)), eh)


# ================================================================== YJ-83 quad launchers in the missile well (spec 4.5): fixed
def yj83(name, yc, side):
    """Four canisters, 2 x 2, 6 m, athwartships pointing to `side` (-1 port, +1 starboard), raised 15 deg."""
    p = Part(name)
    floor = deck_z(yc) + 0.11
    a = math.radians(15)
    d = Vector((side * math.cos(a), 0, math.sin(a)))                        # canister axis (forward = muzzle)
    up = Vector((-side * math.sin(a), 0, math.cos(a)))
    rear = Vector((-side * 3.0 * math.cos(a), yc, floor + 0.5))
    muzzles = []
    for i, dy in enumerate((-0.41, 0.41)):
        for j, du in enumerate((0.41, 1.23)):
            c0 = rear + Vector((0, dy, 0)) + up * du
            sq = [(-0.4, -0.4), (0.4, -0.4), (0.4, 0.4), (-0.4, 0.4)]
            side_v = Vector((0, 1, 0))
            rings_ = []
            for L, k in ((0.0, 0.97), (0.06, 1.0), (5.9, 1.0), (6.0, 0.95)):
                rings_.append([c0 + d * L + side_v * (u * k) + up * (v * k) for u, v in sq])
            p.rings(rings_, "M_Fit")
            for L in np.arange(0.8, 5.6, 0.8):                             # stiffening ribs
                p.rings([[c0 + d * L + side_v * (u * 1.03) + up * (v * 1.03) for u, v in sq],
                         [c0 + d * (L + 0.06) + side_v * (u * 1.03) + up * (v * 1.03) for u, v in sq]], "M_Fit")
            # domed square front cover
            dome = [c0 + d * (6.0 + 0.18 * (1 - kk * kk)) + side_v * (u * (0.95 - 0.25 * kk)) + up * (v * (0.95 - 0.25 * kk))
                    for kk in (0.0,) for u, v in sq]
            p.rings([[c0 + d * 6.0 + side_v * (u * 0.95) + up * (v * 0.95) for u, v in sq],
                     [c0 + d * 6.14 + side_v * (u * 0.8) + up * (v * 0.8) for u, v in sq],
                     [c0 + d * 6.2 + side_v * (u * 0.5) + up * (v * 0.5) for u, v in sq]], "M_Fit")
            muzzles.append(c0 + d * 6.2)
    p.build(parent=ROOT)
    # open lattice cradle of welded tube under the pack
    cr = Part(name + "_Cradle")
    for L in (0.6, 3.0, 5.4):
        top = rear + d * L
        for dy in (-0.75, 0.75):
            tp = top + Vector((0, dy, 0))
            ft = Vector((tp.x, tp.y, floor))
            cr.cyl(ft, tp, 0.07, "M_Fit", seg=6)
        cr.cyl(top + Vector((0, -0.75, 0)), top + Vector((0, 0.75, 0)), 0.06, "M_Fit", seg=6)
    for dy in (-0.75, 0.75):
        a0 = rear + d * 0.6 + Vector((0, dy, 0)); a1 = rear + d * 5.4 + Vector((0, dy, 0))
        cr.cyl(a0, a1, 0.06, "M_Fit", seg=6)
        cr.cyl(Vector((a0.x, a0.y, floor)), a1, 0.05, "M_Fit", seg=5)
        cr.cyl(Vector((a1.x, a1.y, floor)), Vector((a0.x, a0.y, floor)), 0.05, "M_Fit", seg=5)
    fine(cr.build(parent=ROOT))
    for i, m in enumerate(muzzles):
        e = empty(f"{name}_Muzzle_{i + 1}", m, ROOT)
    # blast deflector behind the pack
    bd = Part(name + "_Deflector")
    bx = -side * 3.6
    bd.rings([[(bx - 0.02, yc - 1.1, floor), (bx + 0.02, yc - 1.1, floor), (bx + side * 0.9 + 0.02, yc - 1.1, floor + 1.6), (bx + side * 0.9 - 0.02, yc - 1.1, floor + 1.6)],
              [(bx - 0.02, yc + 1.1, floor), (bx + 0.02, yc + 1.1, floor), (bx + side * 0.9 + 0.02, yc + 1.1, floor + 1.6), (bx + side * 0.9 - 0.02, yc + 1.1, floor + 1.6)]], "M_Fit")
    bd.build(parent=ROOT)


yj83("YJ83_P", -4.5, -1)
yj83("YJ83_S", -10.5, 1)


# ================================================================== forward mast: main radar head, arrays, roof sensors (spec 4.6)
ar = Part("Mast_Fwd_Arrays")
for (c, n) in (((0, 1.75, 20.8), (0, -1, 0)), ((0, 6.25, 20.8), (0, 1, 0)), ((2.0, 4.0, 20.8), (1, 0, 0)), ((-2.0, 4.0, 20.8), (-1, 0, 0))):
    nn = Vector(n)
    # collar faces lean in: (0.3 m over 2.4 m) -> tilt the panel normal up a little
    nv = (nn + Vector((0, 0, 0.125))).normalized()
    up = Vector((0, 0, 1)) - nv * nv.z
    up.normalize()
    plate(ar, Vector(c) + nn * 0.03, nv, [(-0.7, -0.7), (0.7, -0.7), (0.7, 0.7), (-0.7, 0.7)], 0.05, "M_Array", up=up)
ar.build(parent=ROOT)
rm = empty("Radar_Main", (0, 4.0, 22.1), ROOT)
rh = Part("Radar_Main_Rot")
RC = Vector((0, 4.0, 22.1))
rh.lathe([(1.25, 0.0), (1.25, 0.25), (1.1, 0.25), (1.1, 0.3), (0.0, 0.3)], RC, "M_Fit", seg=32)     # bearing ring
zb, ztp = RC.z + 0.3, 25.8
L0, W0, L1, W1 = 3.4, 3.0, 1.8, 2.6
rh.rings([[(x, RC.y + y, zb) for x, y in ((-W0 / 2, -L0 / 2), (W0 / 2, -L0 / 2), (W0 / 2, L0 / 2), (-W0 / 2, L0 / 2))],
          [(x, RC.y + y, ztp) for x, y in ((-W1 / 2, -L1 / 2), (W1 / 2, -L1 / 2), (W1 / 2, L1 / 2), (-W1 / 2, L1 / 2))]], "M_Fit")
lean = math.atan2((L0 - L1) / 2, ztp - zb)
for s in (-1, 1):                                                         # the two array faces (fore/aft), framed
    n = Vector((0, s * math.cos(lean), math.sin(lean)))
    up = Vector((0, -s * math.sin(lean), math.cos(lean)))
    mid = Vector((0, RC.y + s * (L0 + L1) / 4, (zb + ztp) / 2))
    plate(rh, mid, n, [(-1.38, -1.62), (1.38, -1.62), (1.38, 1.62), (-1.38, 1.62)], 0.06, "M_Fit", up=up)
    plate(rh, mid + n * 0.06, n, [(-1.3, -1.5), (1.3, -1.5), (1.3, 1.5), (-1.3, 1.5)], 0.04, "M_Array", up=up)
    side_n = Vector((s, 0, 0))
    plate(rh, Vector((s * (W0 + W1) / 4, RC.y, (zb + ztp) / 2)), Vector((s * 1, 0, (W0 - W1) / 2 / (ztp - zb))).normalized(),
          [(-0.4, -0.6), (0.4, -0.6), (0.4, 0.6), (-0.4, 0.6)], 0.03, "M_Fit")
rh.build(parent=rm, pivot=RC)
wk = Part("Radar_Main_Whiskers")
for sx in (-1, 1):
    for sy in (-1, 1):
        p0 = Vector((sx * W1 / 2 * 0.9, RC.y + sy * L1 / 2 * 0.9, ztp))
        wk.cyl(p0, p0 + Vector((sx * 0.35, sy * 0.3, 1.3)), 0.025, "M_Fit", r1=0.012, seg=5)
fine(wk.build(parent=bpy.data.objects["Radar_Main_Rot"], pivot=RC))

RZ = 14.5                                                                # bridge roof top
dirn = empty("Director_Fwd", (0, 11.5, RZ), ROOT)
dt = Part("Director_Fwd_Train")
dt.lathe([(0.55, 0.0), (0.45, 1.2), (0.5, 1.3), (0.5, 1.6), (0.0, 1.6)], (0, 11.5, RZ), "M_Fit", seg=20)
for s in (-1, 1):
    dt.box((s * 0.55, 11.5, RZ + 1.95), (0.14, 0.5, 0.9), "M_Fit", bevel=0.04)
dtr = dt.build(parent=dirn, pivot=(0, 11.5, RZ))
de = Part("Director_Fwd_Elev")
DC = Vector((0, 11.5, RZ + 2.0))
de.box(DC + Vector((0, -0.35, 0)), (0.9, 0.7, 0.7), "M_Fit", bevel=0.1)
rings = []
for r_, h in ((0.0, 0.6), (0.3, 0.55), (0.7, 0.32), (0.7, 0.2), (0.66, 0.0), (0.4, -0.08), (0.0, -0.1)):
    rings.append([DC + Vector((r_ * math.cos(2 * math.pi * i / 28), h, r_ * math.sin(2 * math.pi * i / 28))) for i in range(28)])
de.rings(rings, "M_Radome", cap0=False, cap1=False, smooth=True)
de.build(parent=dtr, pivot=DC)


def navradar(name, base, post=1.6):
    e = empty(name, base, ROOT)
    p = Part(name + "_Post")
    p.lathe([(0.2, 0.0), (0.16, post - 0.2), (0.25, post - 0.15), (0.25, post), (0.0, post)], base, "M_Fit", seg=12)
    fine(p.build(parent=e, pivot=base))
    r = Part(name + "_Rot")
    c = Vector(base) + Vector((0, 0, post))
    r.box(c + Vector((0, 0, 0.18)), (0.35, 0.3, 0.3), "M_Fit", bevel=0.05)
    r.box(c + Vector((0, 0.05, 0.45)), (1.8, 0.16, 0.24), "M_Fit", bevel=0.04)
    r.box(c + Vector((0, 0.135, 0.45)), (1.7, 0.01, 0.12), "M_FitDark")
    r.build(parent=e, pivot=c)


navradar("NavRadar_Fwd", (0, 14.2, RZ))
rf = Part("Roof_Fwd")
for s in (-1, 1):
    rf.lathe([(0.12, 0.0), (0.12, 1.2), (0.0, 1.2)], (s * 4.0, 10.0, RZ), "M_Fit", seg=10)
    rf.dome((s * 4.0, 10.0, RZ + 1.2), 0.65, 0.75, "M_Radome", skirt=0.25)
    # SATCOM domes on the forward deckhouse top either side of the mast
    rf.lathe([(1.0, 0.0), (1.0, 0.25), (0.0, 0.25)], (s * 5.4, 1.5, 11.6), "M_Fit", seg=24)
    rf.dome((s * 5.4, 1.5, 11.85), 1.1, 1.2, "M_Radome", skirt=1.15, seg=32)
rf.build(parent=ROOT)
lr = Part("LifeRafts")
for s in (-1, 1):
    for k in range(4):
        y = -0.3 + k * 1.75
        c = Vector((s * 6.75, y, 11.6 + 0.45))
        lr.box(c + Vector((0, 0, -0.3)), (0.5, 1.3, 0.12), "M_Fit")
        lr.cyl(c + Vector((0, -0.65, 0)), c + Vector((0, 0.65, 0)), 0.3, "M_Radome", seg=14)
        for dy in (-0.35, 0.35):
            lr.cyl(c + Vector((0, dy, 0)), c + Vector((0, dy + 0.04, 0)), 0.31, "M_Fit", seg=14)
fine(lr.build(parent=ROOT))
# whip antennas at the bridge-roof corners and flag gaff on the mast shaft
wa = Part("Whips_Fwd")
for x, y in ((-6.5, 8.0), (6.5, 8.0), (-5.0, 15.0), (5.0, 15.0)):
    wa.cyl((x, y, RZ), (x, y, RZ + 6.0), 0.05, "M_Fit", r1=0.015, seg=5)
wa.cyl((1.9, 3.5, 20.0), (3.1, 3.5, 20.6), 0.05, "M_Fit", seg=5)
fine(wa.build(parent=ROOT))


# ================================================================== aft mast, EW sponsons, stack (spec 4.7)
am = Part("Mast_Aft_Top")
AX, AY = 0.0, -19.0
am.lathe([(0.3, 24.0), (0.3, 24.15), (0.15, 31.5), (0.0, 31.5)], (AX, AY, 0), "M_Fit", seg=14)
am.box((0, AY, 24.6), (7.0, 0.35, 0.25), "M_Fit", bevel=0.06, taper=(0.9, 1.0))
for s in (-1, 1):
    am.cyl((s * 3.0, AY, 24.62), (s * 3.0, AY, 25.6), 0.04, "M_Fit", seg=5)
    am.cyl((s * 2.2, AY, 24.62), (s * 2.2, AY, 25.3), 0.03, "M_Fit", seg=5)
for zp, rr in ((26.5, 1.3), (28.5, 0.8)):
    am.lathe([(rr, -0.08), (rr, 0.0), (0.0, 0.0)], (AX, AY, zp), "M_Fit", seg=20)
am.lathe([(0.45, 31.5), (0.45, 32.4), (0.35, 32.75), (0.0, 33.0)], (AX, AY, 0), "M_Radome", seg=20)
am.cyl((0, AY, 33.0), (0, AY, 34.0), 0.03, "M_Metal", seg=4)
am.build(parent=ROOT)
amf = Part("Mast_Aft_Fine")
for zp, rr in ((26.5, 1.3), (28.5, 0.8)):
    pts = [(rr * math.cos(2 * math.pi * k / 10), AY + rr * math.sin(2 * math.pi * k / 10), zp) for k in range(11)]
    lifeline(amf, pts, h=0.9, spacing=1.0)
for s in (-1, 1):                                                         # signal halyards to the deck
    amf.cyl((s * 3.3, AY, 24.6), (s * 6.5, -24.0, 10.4), 0.01, "M_Metal", seg=3)
fine(amf.build(parent=ROOT))
navradar("NavRadar_Aft", (0, AY - 1.4, 26.5), post=0.75)
ew = Part("EW_Sponsons")
for s in (-1, 1):
    c = Vector((s * 2.9, AY, 17.7))
    h = 1.8; w = 1.2; L = 1.6
    t15 = math.tan(math.radians(15)) * h
    pts = lambda yy: [(s * (2.3), yy, 16.8), (s * 3.5, yy, 16.8), (s * (3.5 - t15), yy, 18.6), (s * 2.3, yy, 18.6)]
    ring0 = pts(AY - L / 2); ring1 = pts(AY + L / 2)
    if s < 0:
        ring0 = [ring0[1], ring0[0], ring0[3], ring0[2]]; ring1 = [ring1[1], ring1[0], ring1[3], ring1[2]]
    ew.rings([ring0, ring1], "M_Fit")
    nrm = Vector((s * math.cos(math.radians(15)), 0, math.sin(math.radians(15))))
    upv = Vector((-s * math.sin(math.radians(15)), 0, math.cos(math.radians(15))))
    plate(ew, Vector((s * (3.5 - t15 / 2), AY, 17.7)), nrm, [(-0.6, -0.7), (0.6, -0.7), (0.6, 0.7), (-0.6, 0.7)], 0.04, "M_Array", up=upv)
    # tapered bracket back to the pyramid face
    ew.rings([[(s * 1.2, AY - 0.5, 16.2), (s * 1.2, AY + 0.5, 16.2), (s * 1.2, AY + 0.5, 16.9), (s * 1.2, AY - 0.5, 16.9)],
              [(s * 2.35, AY - 0.3, 16.75), (s * 2.35, AY + 0.3, 16.75), (s * 2.35, AY + 0.3, 16.9), (s * 2.35, AY - 0.3, 16.9)]], "M_Fit")
ew.build(parent=ROOT)

sk = Part("Stack_Fittings")
for yy in (-25.5, -28.5):
    for xx in (-1.0, 1.0):
        sk.lathe([(0.6, 15.75), (0.6, 16.2), (0.66, 16.24), (0.66, 16.3), (0.5, 16.3), (0.5, 15.9), (0.0, 15.9)], (xx, yy, 0), "M_Exhaust", seg=24)
        empty(f"Exhaust_Diesel_{(2 if yy < -27 else 0) + (1 if xx < 0 else 2)}", (xx, yy, 16.3), ROOT)
# louvre panels: 2 rows x 4 on each side of the stack's upper casing (recessed look: dark panel + frame)
t12 = math.tan(math.radians(12))
for s in (-1, 1):
    for r_, zc in enumerate((13.6, 15.1)):
        for k in range(4):
            y = -30.0 + k * 1.75 + 0.6
            x = 3.4 - t12 * (zc - 10.4)
            n = Vector((s * math.cos(math.radians(12)), 0, math.sin(math.radians(12))))
            up = Vector((-s * math.sin(math.radians(12)), 0, math.cos(math.radians(12))))
            plate(sk, Vector((s * x, y, zc)), n, rrect(1.0, 1.4, 0.05, 1), 0.015, "M_Louvre", up=up)
sk.build(parent=ROOT)


# ================================================================== decoy launchers (spec 4.8): built facing the bow at the stowed +30 deg,
# StowYaw turns them to the beam
def decoy(name, x):
    base = Vector((x, -37.0, 10.4))
    e = empty(name, base, ROOT)
    t = Part(name + "_Train")
    t.lathe([(0.45, 0.0), (0.35, 0.9), (0.0, 0.9)], base, "M_Fit", seg=16)
    for sx in (-1, 1):
        t.box(base + Vector((sx * 0.86, 0, 1.15)), (0.12, 0.5, 0.75), "M_Fit", bevel=0.03)
    t.box(base + Vector((0, 0, 0.9)), (1.84, 0.5, 0.12), "M_Fit")
    tr_ = t.build(parent=e, pivot=base)
    el_ = Part(name + "_Elev")
    P = base + Vector((0, 0, 1.3))
    R = rotm(0, 30)
    pk = lambda v: P + R @ Vector(v)
    sq = [(-0.75, -0.5), (0.75, -0.5), (0.75, 0.5), (-0.75, 0.5)]
    el_.rings([[pk((u, -0.8, v)) for u, v in sq], [pk((u, 0.8, v)) for u, v in sq]], "M_Fit")
    for i in range(8):
        for j in range(3):
            c = pk(((i - 3.5) * 0.18, 0.8, (j - 1) * 0.3))
            el_.cyl(c - R @ Vector((0, 0.01, 0)), c + R @ Vector((0, 0.02, 0)), 0.075, "M_FitDark", seg=10)
    eo_ = el_.build(parent=tr_, pivot=P)
    empty(name + "_Muzzle", pk((0, 0.82, 0)), eo_)
    lk = Part(name + "_Locker")
    lk.box(base + Vector((0, 1.7 if x > 0 else 1.7, 0.45)), (1.2, 0.8, 0.9), "M_Fit", bevel=0.05)
    lk.build(parent=ROOT)


decoy("Decoy_P", -5.2)
decoy("Decoy_S", 5.2)


# ================================================================== doors (spec 4.9) and recesses' contents
# hangar door: one cover hinged at its head, swings inward and up under the ceiling
hy, hz = -48.0 + math.tan(math.radians(12)) * (9.4 - 5.0), 9.4
hdo = cover("Hangar_Cover_Door", (0, hy, hz), ROOT, 0, 84)
d = Part("Hangar_Door")
t12h = math.tan(math.radians(12))
for k in range(12):
    za = 9.4 - k * 4.2 / 12; zb2 = za - 4.2 / 12 + 0.02
    ya = -48.0 + t12h * (za - 5.0) + 0.05; yb = -48.0 + t12h * (zb2 - 5.0) + 0.05
    d.rings([[(-2.68, ya, za), (2.68, ya, za), (2.68, ya + 0.12, za), (-2.68, ya + 0.12, za)],
             [(-2.68, yb, zb2), (2.68, yb, zb2), (2.68, yb + 0.12, zb2), (-2.68, yb + 0.12, zb2)]], "M_Fit")
ob = d.build(parent=None, pivot=(0, hy, hz)); ob.parent = hdo; ob.matrix_parent_inverse = hdo.matrix_world.inverted()
hf = Part("Hangar_Frame")
F = lambda z: -48.0 + t12h * (z - 5.0)                                   # hangar face plane
for sx in (-1, 1):                                                       # side frames stand 0.25 m proud, outward
    hf.rings([[(sx * 2.7, F(5.0) - 0.25, 5.0), (sx * 3.0, F(5.0) - 0.25, 5.0), (sx * 3.0, F(9.9) - 0.25, 9.9), (sx * 2.7, F(9.9) - 0.25, 9.9)],
              [(sx * 2.7, F(5.0) + 0.02, 5.0), (sx * 3.0, F(5.0) + 0.02, 5.0), (sx * 3.0, F(9.9) + 0.02, 9.9), (sx * 2.7, F(9.9) + 0.02, 9.9)]], "M_Fit")
hf.rings([[(-3.0, F(9.6) - 0.25, 9.6), (3.0, F(9.6) - 0.25, 9.6), (3.0, F(9.9) - 0.25, 9.9), (-3.0, F(9.9) - 0.25, 9.9)],
          [(-3.0, F(9.6) - 0.01, 9.6), (3.0, F(9.6) - 0.01, 9.6), (3.0, F(9.9) + 0.02, 9.9), (-3.0, F(9.9) + 0.02, 9.9)]], "M_Fit")
hf.box((0, F(5.1) + 0.3, 5.1), (5.4, 0.7, 0.18), "M_Fit")              # door sill
for dx in (-1.8, 0, 1.8):                                                # flood lights over the door
    hf.box((dx, F(10.05) - 0.09, 10.05), (0.45, 0.2, 0.14), "M_Radome")
hf.box((-6.1, -47.62, 9.15), (1.3, 0.05, 0.7), "M_Glass")              # flight control cabin window
hf.build(parent=ROOT)

# boat bays: smooth sliding panel with a dark louvred strip at its forward edge, RHIB on a cradle inside
for s, nm in ((-1, "BoatBay_Slide_P"), (1, "BoatBay_Slide_S")):
    c, n, up = wall_frame(s, -26.75, 7.6)
    piv = empty(nm, c - n * 0.075, ROOT)
    piv.rotation_mode = 'XYZ'; piv.rotation_euler = (0, 0, math.radians(90)); piv["slide_m"] = 7.6
    bpy.context.view_layer.update()
    p = Part(nm + "_Panel")
    plate(p, c - n * 0.075, n, [(-3.74, -1.59), (3.74, -1.59), (3.74, 1.59), (-3.74, 1.59)], 0.055, "M_Super", up=up)
    ob = p.build(parent=None, pivot=piv.matrix_world.translation); ob.parent = piv; ob.matrix_parent_inverse = piv.matrix_world.inverted()
    # fixed louvred strip at the forward edge of the opening (Y -23.0 .. -22.2)
    ls = Part(nm.replace("_Slide", "") + "_Strip")
    c2, n2, up2 = wall_frame(s, -22.6, 7.6)
    plate(ls, c2 + n2 * 0.004, n2, [(-0.4, -1.6), (0.4, -1.6), (0.4, 1.6), (-0.4, 1.6)], 0.02, "M_Louvre", up=up2)
    ls.build(parent=ROOT)


def rhib(part, cx, cy, cz, L=7.0, B=2.5):
    rings = []
    for k in range(11):
        t = k / 10
        y = cy - L / 2 + L * t
        hw = B / 2 * (1.0 if t < 0.65 else math.cos((t - 0.65) / 0.35 * math.pi / 2) ** 0.7 + 0.02)
        zk = cz - 0.55 + 0.35 * max(0, t - 0.6) ** 2 * 4
        rings.append([(cx, y, zk), (cx + hw * 0.7, y, cz - 0.25), (cx + hw, y, cz + 0.25), (cx - hw, y, cz + 0.25), (cx - hw * 0.7, y, cz - 0.25)])
    part.rings(rings, "M_Fit", smooth=True)
    for s_ in (-1, 1):                                                    # buoyancy collar
        pts = [(cx + s_ * (B / 2 - 0.15), cy - L / 2 + 0.2 + (L - 0.6) * k / 8, cz + 0.35) for k in range(9)]
        for a, b in zip(pts[:-1], pts[1:]):
            part.cyl(a, b, 0.28, "M_Rubber", seg=10)
    part.box((cx, cy + 0.3, cz + 0.68), (0.8, 0.7, 0.9), "M_Fit", bevel=0.08)       # console
    part.box((cx, cy - L / 2 - 0.25, cz + 0.2), (0.4, 0.5, 1.1), "M_FitDark", bevel=0.08)  # outboard leg


bt = Part("Boats")
for s in (-1, 1):
    x = s * (wall_x(-26.75, 6.0) - 2.2)
    rhib(bt, x, -26.75, 6.6)
    for yy in (-28.5, -25.0):
        bt.box((x, yy, 6.15), (1.6, 0.25, 0.3), "M_FitDark")
    bt.box((s * (wall_x(-26.75, 9.0) - 3.8), -26.75, 9.05), (0.3, 5.0, 0.3), "M_Fit", bevel=0.05)  # folded davit arm, hung from the bay roof
fine(bt.build(parent=ROOT))

# torpedo doors (top hinge, outboard and up) and the fixed triple 324 mm tubes behind them
for s, nm in ((-1, "Torpedo_Cover_P"), (1, "Torpedo_Cover_S")):
    hc, n, up = wall_frame(s, -36.9, 7.5)
    e = cover(nm, hc, ROOT, 90 if s < 0 else -90, 100)
    p = Part(nm.replace("_Cover_", "_") + "_Hatch")
    plate(p, hc - up * 0.65 - n * 0.02, n, rrect(2.2, 1.3, 0.25), 0.05, "M_Super", up=up)
    ob = p.build(parent=None, pivot=hc); ob.parent = e; ob.matrix_parent_inverse = e.matrix_world.inverted()
    tb = Part(nm.replace("_Cover", "_Tubes"))
    xm = s * (wall_x(-36.9, 6.85) - 0.4)
    for k, (dy, dz) in enumerate(((-0.42, -0.2), (0.42, -0.2), (0.0, 0.2))):
        a = Vector((xm, -36.9 + dy, 6.85 + dz)); b = a - Vector((s * 2.9, 0, 0))
        tb.cyl(b, a, 0.2, "M_Fit", seg=16)
        tb.lathe([(0.0, 0.0), (0.2, 0.0), (0.18, 0.08), (0.0, 0.12)], a, "M_Fit", seg=16, yaw=-90 * s)
        empty(f"Torpedo_{'P' if s < 0 else 'S'}_Muzzle_{k + 1}", a, ROOT)
    tb.build(parent=ROOT)

# VDS door on the transom: top hinge across, swings aft and up
vy = transom_y(2.7) - 0.01
ve = cover("VDS_Cover_Door", (1.6, vy, 2.7), ROOT, 180, 95)
p = Part("VDS_Door")
p.box((1.6, vy + 0.03, 1.8), (2.0, 0.06, 1.8), "M_Hull", bevel=0.02)
ob = p.build(parent=None, pivot=(1.6, vy, 2.7)); ob.parent = ve; ob.matrix_parent_inverse = ve.matrix_world.inverted()


# ================================================================== deck gear, rails, nets (spec 4.10)
fc = Part("Forecastle")
for x in (-0.9, 0.9):                                                   # capstans
    y = 64.5; z = deck_z(y) + 0.1
    fc.lathe([(0.45, 0.0), (0.45, 0.1), (0.3, 0.2), (0.27, 0.6), (0.35, 0.68), (0.35, 0.75), (0.0, 0.78)], (x, y, z), "M_Fit", seg=18)
fc.box((0, 66.8, deck_z(66.8) + 0.13), (1.0, 1.2, 0.06), "M_Fit", bevel=0.03)        # chain hatch
fc.cyl((0, 72.0, deck_z(72.0)), (0, 72.0, deck_z(72.0) + 4.0), 0.05, "M_Fit", r1=0.03, seg=6)   # jackstaff
for y in (66.0, 55.0, 44.0, 30.0, -70.0):
    for s in (-1, 1):
        x = s * (float(HB_KN(y)) - 0.9)
        z = deck_z(y) + 0.0
        fc.box((x, y, z + 0.04), (0.55, 1.3, 0.08), "M_Fit")
        for dy in (-0.38, 0.38):
            fc.lathe([(0.18, 0.0), (0.18, 0.45), (0.24, 0.5), (0.24, 0.57), (0.0, 0.57)], (x, y + dy, z + 0.08), "M_Fit", seg=12)
        fc.box((s * (float(HB_KN(y)) - 0.18), y, z + 0.21), (0.2, 0.8, 0.42), "M_Fit", bevel=0.08)   # closed chock
fc.cyl((0, -73.0, 5.1), (0, -73.0, 9.0), 0.05, "M_Fit", r1=0.03, seg=6)  # ensign staff
fine(fc.build(parent=ROOT))
# stem anchor in its pocket
an = Part("Anchor")
c = Vector((0, 72.2, 4.6))
an.box(c + Vector((0, 0, 0.2)), (0.25, 0.3, 1.4), "M_Black", bevel=0.05)
an.rings([[c + Vector((-0.8, -0.2, -0.6)), c + Vector((0.8, -0.2, -0.6)), c + Vector((0.5, -0.2, -0.1)), c + Vector((-0.5, -0.2, -0.1))],
          [c + Vector((-0.8, 0.2, -0.6)), c + Vector((0.8, 0.2, -0.6)), c + Vector((0.5, 0.2, -0.1)), c + Vector((-0.5, 0.2, -0.1))]], "M_Black")
an.build(parent=ROOT)

rl = Part("Rails")
for s in (-1, 1):
    lifeline(rl, [(s * (float(HB_KN(y)) - 0.12), y, deck_z(y) + 0.06) for y in np.arange(25.5, 72.0, 3.0)] + [(s * 0.3, 72.6, deck_z(72.6) + 0.06)])
    lifeline(rl, [(s * (wall_x(y, 11.6) - 0.1), y, 11.6) for y in np.linspace(-0.4, 7.4, 4)], h=1.0)        # forward deckhouse top
    lifeline(rl, [(s * (wall_x(y, 10.4) - 0.1), y, 10.4) for y in np.linspace(-46.5, -15.3, 11)], h=1.0)    # aft block top
    lifeline(rl, [(s * (wall_x(y, 8.6) - 0.15), y, 8.6) for y in np.linspace(-14.9, -1.1, 5)], h=1.0)       # well bulwarks
    lifeline(rl, [(s * (wall_x(11.0, RZ) - 0.15), y, RZ) for y in np.linspace(7.7, 14.0, 3)], h=1.0)        # bridge roof
    # CIWS house roof
    lifeline(rl, [(s * 4.15, 18.0, 9.4), (s * 4.15, 27.2, 9.4), (s * 1.3, 30.1, 9.4)], h=1.0)
lifeline(rl, [(-1.3, 30.1, 9.4), (1.3, 30.1, 9.4)], h=1.0)
fine(rl.build(parent=ROOT))
nt = Part("FlightDeck_Nets")
for s in (-1, 1):
    ys = np.arange(-51.0, -73.6, -3.0)
    for y0, y1 in zip(ys[:-1], ys[1:]):
        xa = float(HB_KN(y0)) - 0.02; xb = float(HB_KN(y1)) - 0.02
        a = Vector((s * xa, y0, 4.95)); b = Vector((s * xb, y1, 4.95))
        o = Vector((s * 1.2, 0, 0))
        nt.face([a, b, b + o, a + o] if s > 0 else [a, a + o, b + o, b], "M_Net")
        nt.cyl(a, a + o, 0.04, "M_Fit", seg=5)
        nt.cyl(a + o, b + o, 0.03, "M_Fit", seg=4)
xs = np.linspace(-7.0, 7.0, 6)
for x0, x1 in zip(xs[:-1], xs[1:]):
    yt = transom_y(5.0) + 0.02
    a = Vector((x0, yt, 4.95)); b = Vector((x1, yt, 4.95)); o = Vector((0, -1.2, 0))
    nt.face([a, a + o, b + o, b], "M_Net")
    nt.cyl(a, a + o, 0.04, "M_Fit", seg=5)
    nt.cyl(a + o, b + o, 0.03, "M_Fit", seg=4)
fine(nt.build(parent=ROOT))

# bridge windows: one band Z 12.4..13.6 (7 front, 1 per chamfer, 3 per side), dark glass with a brow
gl = Part("Bridge_Glass")
t8 = math.tan(math.radians(8))
zc = 13.0
yf = 16.0 - t8 * (zc - 11.6)
xw = wall_x(11.0, zc)
nf = Vector((0, math.cos(math.radians(8)), math.sin(math.radians(8))))
upf = Vector((0, -math.sin(math.radians(8)), math.cos(math.radians(8))))
for k in range(7):
    x = (k - 3) * 1.3 * ((xw - 1.5) * 2 / 9.4)
    plate(gl, Vector((x, yf + 0.005, zc)), nf, [(-0.55, -0.6), (0.55, -0.6), (0.55, 0.6), (-0.55, 0.6)], 0.02, "M_Glass", up=upf)
for s in (-1, 1):
    nc = Vector((s * 0.7, 0.7, 0.12)).normalized()
    plate(gl, Vector((s * (xw - 0.75), yf - 0.75, zc)) + nc * 0.005, nc, [(-0.5, -0.6), (0.5, -0.6), (0.5, 0.6), (-0.5, 0.6)], 0.02, "M_Glass")
    for k in range(3):
        y = 14.0 - k * 1.4
        c_, n_, up_ = wall_frame(s, 11.0, zc)
        c_ = Vector((s * (xw + 0.005), y, zc))
        plate(gl, c_, n_, [(-0.55, -0.6), (0.55, -0.6), (0.55, 0.6), (-0.55, 0.6)], 0.02, "M_Glass", up=up_)
gl.build(parent=ROOT)

ROOT["fine_parts"] = json.dumps(FINE)
print("fittings done", len(FINE), "fine parts")
