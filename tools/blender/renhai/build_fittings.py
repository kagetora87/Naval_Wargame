# Type 055 fittings (spec 4-8, 11): flush arrays, mast head, bridge glazing and roof sensors, VLS fields with rigged lids,
# mount sockets (no weapon geometry: modules are fitted in game), working roll-up hangar and boat bay doors with
# interiors, exhaust uptake grilles, louvres, domes, rails, nets, deck gear, boats, emitters and spots.
# Rig conventions (ships/ModelRig.cs): X_Rot spinners; X_Cover_* hinged lids (open_deg, group X);
# X_Slide_* slides (lift_m along local up, win0..win1 = part of the group's 0-1 value it moves over).
import math
import json
import numpy as np
from mathutils import Vector, Matrix
import bpy
from rhlib import Part, empty, deck_z, HB_DE, HB_KN, wall_x, rotm, LEAN, TL, transom_y, hull_hb
from mountlib import socket

ROOT = bpy.data.objects["Renhai"]
FINE = []
T6, T8 = math.tan(math.radians(6)), math.tan(math.radians(8))


def fine(ob):
    ob["fine"] = 1
    FINE.append(ob.name)
    return ob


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


def sq(w, h=None):
    h = w if h is None else h
    return [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]


def cover(name, pivot, parent, yaw, open_deg):
    e = empty(name, pivot, parent)
    e.rotation_mode = 'XYZ'
    e.rotation_euler = (0, 0, math.radians(yaw))
    e["open_deg"] = float(open_deg)
    bpy.context.view_layer.update()
    return e


def under(ob, e):
    """Re-parent a world-placed object under empty e, keeping its world transform."""
    mw = ob.matrix_world.copy()
    ob.parent = e
    ob.matrix_world = mw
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


# ================================================================== flush arrays and apertures (spec 4)
# Tower diagonal plane (one plane from the deck to the bridge roof): x + y = 31.7 - 0.2503 (z - 6.9)
ar = Part("Arrays")
arf = Part("Array_Frames")


def aplate(c, n, poly):
    """Flush array face 0.03 proud, inside a 6 cm dark frame 0.018 proud (critic 1: the faces vanished into the wall
    tone at RTS range; ref2/ref3 show a crisp lighter square with a dark edge)."""
    plate(ar, c, n, poly, 0.03, "M_Array")
    w = poly[1][0] - poly[0][0]; h = poly[2][1] - poly[1][1]; f = 0.06
    for cu, cv, fw, fh in ((0, h / 2 + f / 2, w + 2 * f, f), (0, -h / 2 - f / 2, w + 2 * f, f),
                           (w / 2 + f / 2, 0, f, h), (-w / 2 - f / 2, 0, f, h)):
        x, y, nn = frame_from_normal(n)
        plate(arf, Vector(c) + x * cu + y * cv, n, sq(fw, fh), 0.018, "M_FitDark")


def on_diag(s, x, z):
    y = 31.7 - 0.2503 * (z - 6.9) - x
    return Vector((s * x, y, z))


for s in (-1, 1):
    n = Vector((s, 1, 0.2503 * math.sqrt(2) / math.sqrt(2) * 1.0)).normalized()
    n = Vector((s * 1.0, 1.0, 0.2503)).normalized()
    aplate( on_diag(s, 4.95, 12.4) + n * 0.002, n, sq(4.6))
    # aft pair on the shoulders: face line (3.2, 9.0)-(6.9, 12.8) at Z 13, leaning 12 deg, normal at bearing 135/225
    d = math.tan(math.radians(12)) * (16.2 - 13.0) / math.sqrt(2)
    c = Vector((s * (5.05 - d), 10.9 + d, 16.2))
    n2 = Vector((s * 0.7071 * math.cos(math.radians(12)), -0.7071 * math.cos(math.radians(12)), math.sin(math.radians(12))))
    aplate( c + n2 * 0.002, n2, sq(4.6))
# mast faces: front y = 16.2 - 1.8 t, aft y = 8.4 + 1.3 t, sides x = 3.3 - 1.7 t, t = (z - 18.4) / 9.1
for z, w, h, tag in ((23.7, 2.0, 2.0, "X"), (26.1, 1.3, 1.5, "Up")):
    t = (z - 18.4) / 9.1
    nf = Vector((0, 9.1, 1.8)).normalized(); na = Vector((0, -9.1, 1.3)).normalized()
    aplate( Vector((0, 16.2 - 1.8 * t + 0.002, z)), nf, sq(w, h))
    aplate( Vector((0, 8.4 + 1.3 * t - 0.002, z)), na, sq(w, h))
    for s in (-1, 1):
        ns = Vector((s * 9.1, 0, 1.7)).normalized()
        aplate( Vector((s * (3.3 - 1.7 * t + 0.002), 12.3, z)), ns, sq(w, h))
# front panel on the tower front, above the CIWS house
aplate( Vector((0, 28.1 - T8 * (11.5 - 6.9) + 0.002, 11.5)), Vector((0, 1, T8)).normalized(), sq(3.0))
ar.build(parent=ROOT)
arf.build(parent=ROOT)

# ================================================================== mast head (spec 3.2 Mast_Top .. Mast_Pole)
mh = Part("Mast_Head")
mh.prism([(-2.0, 9.3), (2.0, 9.3), (2.0, 14.8), (-2.0, 14.8)], 27.45, 28.0, "M_Super")
for s in (-1, 1):                                             # yardarms, 0.35 m box section, two pods each
    mh.box((s * 3.5, 12.0, 27.3), (3.2, 0.35, 0.35), "M_Super", bevel=0.05)
    for xx in (3.6, 4.7):
        mh.lathe([(0.0, -0.3), (0.2, -0.25), (0.25, 0.0), (0.2, 0.25), (0.0, 0.3)], (s * xx, 12.0, 26.9), "M_Radome", seg=12)
mh.lathe([(1.0, 27.98), (1.0, 28.1), (0.6, 30.4), (0.3, 30.5), (0.3, 33.4), (0.0, 33.4)], (0, 12.0, 0), "M_Super", seg=32)
for zr in (31.2, 32.3):                                       # ring antennas
    mh.lathe([(0.3, zr - 0.25), (0.65, zr - 0.2), (0.65, zr + 0.2), (0.3, zr + 0.25)], (0, 12.0, 0), "M_Radome", seg=24)
mh.cyl((0, 12.0, 32.8), (0, 9.6, 33.6), 0.05, "M_Fit", seg=6)  # gaff aft for the ensign
mh.build(parent=ROOT)
mr = Part("Mast_Rails")
lifeline(mr, [(-1.95, 9.35, 28.0), (1.95, 9.35, 28.0), (1.95, 14.75, 28.0), (-1.95, 14.75, 28.0), (-1.95, 9.35, 28.0)], h=0.9, spacing=1.4)
fine(mr.build(parent=ROOT))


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


navradar("NavRadar_Top", (0, 12.0, 33.4), 2.4, 0.2)

# ================================================================== bridge: glazing, brow, roof sensors (spec 3.4)
B0 = [(3.2, 8.4), (3.2, 9.1), (6.9, 12.9), (6.9, 23.28), (2.93, 27.25)]
B1 = [(3.3, 8.4), (3.3, 10.85), (6.33, 13.88), (6.33, 22.53), (2.36, 26.5)]


def bh(z, i):
    t = (z - 13.0) / 5.4
    a, b = B0[i], B1[i]
    return Vector((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, z))


gl = Part("Bridge_Glass")
ZG = 17.2; HG = 1.2
nfront = Vector((0, 5.4, 0.75)).normalized()
nside = Vector((5.4, 0, 0.57)).normalized()
for s in (-1, 1):
    fc = bh(ZG, 4); dc = bh(ZG, 3)
    fc.x *= s; dc.x *= s
    nd = Vector((s, 1, 0.2503)).normalized()
    for k in range(5):                                       # diagonal: 5 panes
        p = dc.lerp(fc, (k + 0.5) / 5)
        plate(gl, p + nd * 0.004, nd, sq(0.92, HG), 0.02, "M_Glass")
    for k in range(3):                                       # sides back to Y 19
        y = 22.4 - k * 1.15
        p = Vector((s * (6.9 - (6.9 - 6.33) * (ZG - 13.0) / 5.4) + s * 0.004, y, ZG))
        plate(gl, p, Vector((s * nside.x, 0, nside.z)), sq(0.95, HG), 0.02, "M_Glass")
fc = bh(ZG, 4)
for k in range(7):                                           # front: 7 panes across the narrow front face
    x = -fc.x + (k + 0.5) * (2 * fc.x) / 7
    plate(gl, Vector((x, fc.y + 0.004, ZG)), nfront, sq(2 * fc.x / 7 - 0.12, HG), 0.02, "M_Glass")
gl.build(parent=ROOT)

rf = Part("Bridge_Roof")
for s in (-1, 1):                                            # four slim flush-faced housings on the diagonal edges
    for i0, i1 in ((3, 4), (1, 2)):
        a = bh(18.4, i0); b = bh(18.4, i1)
        a.x *= s; b.x *= s
        m = (a + b) / 2; dv = (b - a); L = min(4.5, dv.length - 0.6)
        yaw = -math.degrees(math.atan2(dv.x, dv.y))
        inward = Vector((-dv.y, dv.x, 0)).normalized() * (0.75 * (1 if s > 0 else -1) * (1 if i0 == 3 else -1))
        rf.box(m + inward + Vector((0, 0, 18.95 - 18.4)), (0.9, L, 1.1), "M_Super", yaw=yaw, bevel=0.06)
for x, y, r in ((-2.2, 24.2, 0.55), (2.2, 24.2, 0.55), (-4.6, 19.0, 0.7), (4.6, 19.0, 0.7), (-4.3, 15.4, 0.5), (4.3, 15.4, 0.5)):
    rf.cyl((x, y, 18.4), (x, y, 19.1), r * 0.55, "M_Fit", seg=14)
    rf.dome((x, y, 19.1), r, r * 1.05, "M_Radome", seg=24, rings=7, skirt=0.15)
for s in (-1, 1):                                            # optical directors on pedestals
    x, y = s * 1.6, 21.2
    rf.cyl((x, y, 18.4), (x, y, 19.4), 0.22, "M_Fit", seg=12)
    rf.box((x, y, 19.75), (0.7, 0.6, 0.6), "M_Fit", bevel=0.1)
    rf.cyl((x, y + 0.3, 19.85), (x, y + 0.36, 19.85), 0.17, "M_Glass", seg=12)
rf.build(parent=ROOT)
navradar("NavRadar_Fwd", (0, 24.0, 18.4), 1.8, 2.0)
br_r = Part("Bridge_Rails")
for s in (-1, 1):
    lifeline(br_r, [(s * (wall_x(y, 13.0) - 0.15), y, 13.0) for y in np.linspace(7.8, 21.4, 6)], h=1.0)
lifeline(br_r, [(-4.1, 36.0, 9.6), (-4.1, 27.6, 9.6)], h=1.0)
lifeline(br_r, [(4.1, 27.6, 9.6), (4.1, 36.0, 9.6), (-4.1, 36.0, 9.6)], h=1.0)
fine(br_r.build(parent=ROOT))

# ================================================================== exhaust wells: uptake grilles, emitters (spec 3.3)
ex = Part("Stack_Grilles")
for uy in (-4.4, -17.4):
    for x in (-1.75, 1.75):
        z = 17.8 - 0.9 + 0.02
        for k in range(-4, 5):
            ex.box((x + k * 0.25, uy, z + 0.08), (0.05, 2.2 - abs(k) * 0.12, 0.16), "M_Black")
        ex.box((x, uy, z + 0.07), (2.2, 0.06, 0.13), "M_Black")
        empty(f"Exhaust_{'Fwd' if uy > -10 else 'Aft'}_{'P' if x < 0 else 'S'}", (x, uy, 17.5), ROOT)
ex.build(parent=ROOT)

# louvre panels: Stack_Fwd sides (3 at Z 14.0..15.2), Stack_Aft sides (2 x 3), Mid_Slope (2 x 6), Mid_A strip
lv = Part("Louvres")


def side_panel(s, y, z, w, h, hx0, hx1, z0, z1):
    x = hx0 + (hx1 - hx0) * (z - z0) / (z1 - z0)
    n = Vector((s * (z1 - z0), 0, (hx0 - hx1))).normalized()
    plate(lv, Vector((s * (x + 0.003), y, z)), n, [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], 0.02, "M_Louvre")


for s in (-1, 1):
    for y in (-3.0, -4.4, -5.8):
        side_panel(s, y, 14.6, 1.1, 1.2, 4.5, 4.1, 11.75, 17.8)
    for y in (-16.0, -17.4, -18.8):
        for z in (12.6, 13.95):
            side_panel(s, y, z, 1.0, 1.1, 5.0, 4.1, 6.55, 17.8)
    for y in (0.0, 2.2, 4.4, 6.6):
        side_panel(s, y, 13.0, 1.6, 0.7, 4.5, 4.1, 11.75, 16.5)
nsl = Vector((0, -5.5, 2.8)).normalized()
for r, z in enumerate((12.0, 13.4)):
    yz = -19.82 - (15.7 - z) * 2.8 / 5.5
    for k in range(6):
        plate(lv, Vector((-3.25 + k * 1.3, yz - 0.004, z)), nsl, sq(1.0, 1.1), 0.02, "M_Louvre")
lv.build(parent=ROOT)

# ================================================================== VLS fields (spec 5): the 054B lid, modules turned 90 deg
COLS = (-3.95, -2.85, -1.75, -0.65, 0.65, 1.75, 2.85, 3.95)


def vls_field(tag, ycs, ztop, y0, y1):
    root = empty(f"VLS_{tag}", (0, (y0 + y1) / 2, ztop), ROOT)
    pl = Part(f"VLS_{tag}_Plinth")
    zb = deck_z(y0) - 0.15
    plp = [(-4.9, y0), (4.9, y0), (4.9, y1), (-4.9, y1)]
    co = [(-5.35, y0 - 0.45), (5.35, y0 - 0.45), (5.35, y1 + 0.45), (-5.35, y1 + 0.45)]
    pl.rings([[(x, y, min(zb, deck_z(y) - 0.15)) for x, y in co], [(x, y, max(deck_z(y) + 0.04, ztop - 0.25)) for x, y in co],
              [(x, y, ztop) for x, y in plp]], "M_Deck", cap1=False)
    rows = []
    for yc in ycs:
        rows += [yc + 0.85, yc - 0.85]
    # top plate as a grid with the cell openings left open (critic 1: open lids showed a flat floor)
    xs = sorted({-4.9, 4.9} | {x + d for x in COLS for d in (-0.38, 0.38)})
    ys = sorted({y0, y1} | {y + d for y in rows for d in (-0.4, 0.4)})
    cells = {(round(x, 3), round(y, 3)) for x in COLS for y in rows}
    for xa, xb in zip(xs[:-1], xs[1:]):
        for ya, yb in zip(ys[:-1], ys[1:]):
            if (round((xa + xb) / 2, 3), round((ya + yb) / 2, 3)) in cells:
                continue
            pl.face([(xa, ya, ztop), (xb, ya, ztop), (xb, yb, ztop), (xa, yb, ztop)], "M_Deck")
    rows = []
    for yc in ycs:
        pl.box((0, yc, ztop + 0.004), (8.85, 0.7, 0.02), "M_LouvreDark")             # vent strip between the module's rows
        for k in range(17):
            pl.box((-4.2 + k * 0.525, yc, ztop + 0.025), (0.04, 0.66, 0.03), "M_Metal")
        rows += [yc + 0.85, yc - 0.85]
    for y in rows:
        for x in COLS:
            q = [(x - 0.38, y - 0.4), (x + 0.38, y - 0.4), (x + 0.38, y + 0.4), (x - 0.38, y + 0.4)]
            pl.rings([[(a, b, ztop) for a, b in q], [(a, b, ztop - 1.0) for a, b in q]], "M_FitDark", cap0=False, cap1=True)
            # canister top: frangible cover ring and cap 0.35 m down
            pl.lathe([(0.375, ztop - 0.47), (0.375, ztop - 0.36), (0.32, ztop - 0.34), (0.3, ztop - 0.37), (0.0, ztop - 0.36)], (x, y, 0), "M_VLS", seg=16)
    pl.build(parent=root, pivot=(0, (y0 + y1) / 2, ztop), recalc=False)
    n = 0
    for r, y in enumerate(rows):
        fwd_row = (r % 2 == 0)                                     # forward row of a module swings forward
        hy = y + 0.475 if fwd_row else y - 0.475
        for x in COLS:
            n += 1
            # local X along the hinge; yaw 180 lifts a lid lying aft of its hinge, yaw 0 one lying forward of it
            e = cover(f"VLS_{tag}_Cover_{n:02d}", (x, hy, ztop), root, 180 if fwd_row else 0, 90)
            lid = Part(f"VLS_{tag}_Lid_{n:02d}")
            lid.box((x, y, ztop + 0.055), (0.84, 0.93, 0.08), "M_VLS", bevel=0.025)
            lid.box((x, y, ztop + 0.1), (0.68, 0.78, 0.025), "M_VLS")
            sg = 1 if fwd_row else -1
            for dx in (-0.25, 0.25):
                lid.box((x + dx, hy - sg * 0.055, ztop + 0.07), (0.12, 0.08, 0.1), "M_Metal")
            lid.box((x, y - sg * 0.3, ztop + 0.115), (0.36, 0.05, 0.03), "M_Metal")
            ob = lid.build(parent=None, pivot=(x, hy, ztop))
            ob.parent = e
            ob.matrix_parent_inverse = e.matrix_world.inverted()
            empty(f"VLS_{tag}_Cell_{n:02d}", (x, y, ztop), root)
    return n


nf = vls_field("F", (51.5, 48.5, 45.5, 42.5), 7.95, 40.6, 53.4)
na = vls_field("A", (-31.4, -34.4, -37.4), 6.95, -39.2, -29.6)
print("VLS cells", nf, na)

# ================================================================== mount sockets (spec 6): seats only, modules fitted in game
st = Part("Mount_Seats")
st.lathe([(2.3, deck_z(59.5) - 0.2), (2.3, 7.9), (2.25, 7.95), (0.0, 7.95)], (0, 59.5, 0), "M_Deck", seg=48)
for x, y, r in ((0, -58.7, 1.2), (-6.8, -44.3, 0.8), (6.8, -44.3, 0.8), (-6.8, -49.4, 0.8), (6.8, -49.4, 0.8)):
    st.lathe([(r, 10.58), (r, 10.63), (r - 0.03, 10.65), (0.0, 10.65)], (x, y, 0), "M_Deck", seg=32)
st.build(parent=ROOT)
socket("Gun", (0, 59.5, 7.95), "hpj38", 0, ROOT)
socket("CIWS_Fwd", (0, 33.0, 9.6), "type1130", 0, ROOT)
socket("HHQ10", (0, -58.7, 10.65), "hhq10", 180, ROOT)
socket("Decoy_1", (-6.8, -44.3, 10.65), "type726", 270, ROOT)
socket("Decoy_2", (6.8, -44.3, 10.65), "type726", 90, ROOT)
socket("Decoy_3", (-6.8, -49.4, 10.65), "type726", 270, ROOT)
socket("Decoy_4", (6.8, -49.4, 10.65), "type726", 90, ROOT)


# ================================================================== roll-up doors (spec 7): slatted curtain in panels
def slat_panel(name, x0, x1, ztop, h, nslat, plane_y, outward, bottom_bar=False):
    """Curtain panel in a plane y = plane_y(z) (hangar face), slats bulging toward `outward` (-1 = -Y)."""
    p = Part(name)
    prof = []
    sh = h / nslat
    prof.append((ztop, 0.0))                 # flat: slats are in the slat normal map (critic 2: moire from above)
    prof.append((ztop - h, 0.0))
    back = [(ztop - h, -0.035), (ztop, -0.035)]
    ring = [(z, d) for z, d in prof] + back
    rings = []
    for x in (x0, x1):
        rings.append([(x, plane_y(z) + outward * d, z) for z, d in ring])
    p.rings(rings, "M_Slat")
    if bottom_bar:
        zb = ztop - h
        p.box((0.5 * (x0 + x1) + 0.003, plane_y(zb + 0.08) + outward * 0.012, zb + 0.085), (x1 - x0 - 0.02, 0.09, 0.15), "M_Metal")
        p.box((0.5 * (x0 + x1) + 0.006, plane_y(zb + 0.02) + outward * 0.014, zb + 0.005), (x1 - x0 - 0.04, 0.07, 0.03), "M_Rubber")
    return p


HZ0, HZ1 = 4.96, 9.4                      # curtain bottom on the sill coaming / lintel
NP, PH = 9, 0.5                            # 9 panels of 5 slats (0.10 m)
face_y = lambda z: -63.7 + T6 * (z - 4.8)
curt_y = lambda z: face_y(z) + 0.30
for s, tag in ((-1, "P"), (1, "S")):
    xa, xb = sorted((s * 1.72, s * 7.28))
    for i in range(NP):
        ztop = HZ1 - i * PH
        lift = (i + 1) * PH + 0.06
        e = empty(f"HangarDoor_{tag}_Slide_{i + 1:02d}", (0.5 * (xa + xb), curt_y(ztop), ztop), ROOT)
        e.rotation_mode = 'XYZ'; e.rotation_euler = (math.radians(-6), 0, 0)
        e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (NP * PH + 0.06)
        bpy.context.view_layer.update()
        ob = slat_panel(f"HangarDoor_{tag}_Panel_{i + 1:02d}", xa, xb, ztop, PH - 0.002, 5, curt_y, -1, bottom_bar=(i == NP - 1)).build()
        under(ob, e)
    # guide rails, roll drum housing (closed box: the rolled curtain disappears into it)
    rl = Part(f"Hangar_Rails_{tag}")
    for xr in (xa + 0.02, xb - 0.02):
        for z0, z1 in ((HZ0, HZ1),):
            for dy in (-0.075, 0.075):
                rl.rings([[(xr - 0.07, curt_y(z0) + dy - 0.015, z0), (xr + 0.07, curt_y(z0) + dy - 0.015, z0), (xr + 0.07, curt_y(z0) + dy + 0.015, z0), (xr - 0.07, curt_y(z0) + dy + 0.015, z0)],
                          [(xr - 0.07, curt_y(z1) + dy - 0.015, z1), (xr + 0.07, curt_y(z1) + dy - 0.015, z1), (xr + 0.07, curt_y(z1) + dy + 0.015, z1), (xr - 0.07, curt_y(z1) + dy + 0.015, z1)]], "M_Metal")
    rl.build(parent=ROOT)
    dr = Part(f"Hangar_Drum_{tag}")                                        # closed housing: the rolled curtain goes in here
    yc = curt_y(9.8)
    dr.box((0.5 * (xa + xb), yc + 0.25, 9.81), (xb - xa + 0.3, 1.0, 0.92), "M_Interior")
    dr.cyl((xa - 0.1, yc + 0.25, 9.81), (xb + 0.1, yc + 0.25, 9.81), 0.38, "M_Metal", seg=20)
    dr.build(parent=ROOT)

# sill coamings (0.1 m proud of the deck crown) under the curtains
sc = Part("Hangar_Sills")
for s in (-1, 1):
    sc.box((s * 4.5, curt_y(4.9), 4.9), (5.6, 0.5, 0.12), "M_Metal", bevel=0.02)
sc.build(parent=ROOT)

# hangar face details: centre pier window, flood lights, frames round the openings, doors' warning stripes are texture
hf = Part("Hangar_Face")
nface = Vector((0, -1, T6)).normalized()
plate(hf, Vector((0, face_y(8.6) - 0.004, 8.6)), nface, sq(1.2, 0.9), 0.02, "M_Glass")
for x in (-4.5, 4.5):
    hf.box((x, face_y(10.15) - 0.12, 10.15), (0.6, 0.22, 0.16), "M_Radome")
hf.build(parent=ROOT)

# hangar interiors (spec 7.1): wall frames, pipe run, lockers, fire station, ceiling beams, strip lights
hi = Part("Hangar_Interior")
lights = Part("Hangar_Lights")
for s in (-1, 1):
    xi, xo = 1.3, 7.5
    for y in np.arange(-62.0, -45.5, 1.2):
        for x in (xi + 0.05, xo - 0.05):
            hi.box((s * x, y, 7.55), (0.1, 0.15, 5.4), "M_Interior")
    for x in (xi + 0.12, xo - 0.12):
        hi.cyl((s * x, -62.8, 7.8), (s * x, -45.3, 7.8), 0.07, "M_Metal", seg=8)
    for y in np.arange(-62.0, -45.4, 2.4):
        hi.box((s * 4.4, y, 10.1), (6.1, 0.2, 0.35), "M_Interior")
    for k in range(4):
        y = -60.5 + k * 4.0
        for x in (3.2, 5.6):
            lights.box((s * x, y, 10.27), (0.15, 1.2, 0.06), "M_HangarLight")
    hi.box((s * 4.4, -45.25, 6.0), (3.0, 0.45, 2.2), "M_Fit", bevel=0.03)                       # locker bank, end wall
    hi.box((s * (xo - 0.2), -50.0, 6.3), (0.25, 0.6, 0.8), "M_Red", bevel=0.03)                 # fire station
    hi.box((s * 4.5, -54.0, 4.93), (0.2, 17.0, 0.01), "M_Yellow")                              # guide line on the floor
    empty(f"Hangar_Spot_{tag if False else ('P' if s < 0 else 'S')}_1", (s * 4.4, -54.0, 4.8), ROOT)
fine(hi.build(parent=ROOT))
fine(lights.build(parent=ROOT))

# ================================================================== boat bays (spec 7.2): roll-up curtain flush with the wall
BY0, BY1, BZ0, BZ1 = -1.9, 7.45, 7.3, 10.7
for s, tag in ((-1, "P"), (1, "S")):
    nb = 7; ph = (BZ1 - BZ0) / nb
    for i in range(nb):
        ztop = BZ1 - i * ph
        lift = (i + 1) * ph + 0.06
        xw = wall_x(3.0, ztop) - 0.05
        e = empty(f"BoatBay_{tag}_Slide_{i + 1:02d}", (s * xw, 0.5 * (BY0 + BY1), ztop), ROOT)
        e.rotation_mode = 'XYZ'; e.rotation_euler = (0, math.radians(-s * LEAN), 0)
        e["lift_m"] = lift; e["win0"] = 0.0; e["win1"] = lift / (BZ1 - BZ0 + 0.06)
        bpy.context.view_layer.update()
        p = Part(f"BoatBay_{tag}_Panel_{i + 1:02d}")
        # flush panel: the slats are in the slathull normal map (critic 1: 0.1 m geometric slats shimmered as moire
        # at range on the hull-flush door); slat joints line up with the panel edges (5 per panel, v tile 2.4 / 24)
        prof = [(ztop, 0.0)]
        prof.append((ztop - ph + 0.002, 0.0))
        ring = prof + [(ztop - ph + 0.002, -0.03), (ztop, -0.03)]
        xs = lambda z, d: s * (wall_x(3.0, z) - 0.05 + d)
        p.rings([[(xs(z, d), y, z) for z, d in ring] for y in ((BY1, BY0) if s > 0 else (BY0, BY1))], "M_SlatHull")
        under(p.build(), e)
    # bay interior: cradles, the RHIB, launch beam with hoist, strip light
    bi = Part(f"BoatBay_{tag}_Interior")
    xin = wall_x(3.0, 9.0) - 3.6
    for yy in (0.6, 5.0):
        bi.box((s * (xin + 1.8), yy, 7.55), (1.6, 0.3, 0.45), "M_FitDark")
    bi.box((s * (xin + 2.0), 2.8, 10.5), (0.3, 9.0, 0.3), "M_Metal")
    bi.box((s * (xin + 2.0), 2.8, 10.2), (0.5, 0.6, 0.35), "M_Yellow")
    bi.box((s * (xin + 0.4), 2.8, 10.68), (0.15, 3.0, 0.05), "M_HangarLight")
    fine(bi.build(parent=ROOT))
    empty(f"BoatBay_Spot_{tag}", (s * 7.0, 3.0, 7.3), ROOT)


def rhib(part, cx, cy, cz, L=8.5, B=2.7):
    rings = []
    for k in range(13):
        t = k / 12
        y = cy - L / 2 + L * t
        hw = B / 2 * (1.0 if t < 0.65 else math.cos((t - 0.65) / 0.35 * math.pi / 2) ** 0.7 + 0.02)
        zk = cz - 0.55 + 0.35 * max(0, t - 0.6) ** 2 * 4
        rings.append([(cx, y, zk), (cx + hw * 0.7, y, cz - 0.25), (cx + hw, y, cz + 0.25), (cx - hw, y, cz + 0.25), (cx - hw * 0.7, y, cz - 0.25)])
    part.rings(rings, "M_Fit", smooth=True)
    # one continuous collar tube: aft end of one side, round the bow, aft end of the other side, end cones
    path = []
    yb = cy + L / 2 - 1.6; rb = B / 2 - 0.15
    for k in range(9):
        path.append(Vector((cx - rb, cy - L / 2 + 0.25 + (yb - cy + L / 2 - 0.25) * k / 8, cz + 0.35)))
    for k in range(1, 12):
        a = math.pi - math.pi * k / 12
        path.append(Vector((cx + rb * math.cos(a), yb + 1.45 * math.sin(a), cz + 0.35 + 0.18 * math.sin(a))))
    for k in range(9):
        path.append(Vector((cx + rb, yb - (yb - cy + L / 2 - 0.25) * k / 8, cz + 0.35)))
    rings = []
    t_prev = None; nrm = Vector((0, 0, 1))
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        sd = t.cross(nrm).normalized(); up_ = sd.cross(t).normalized()
        rr = 0.3 if 0 < i < len(path) - 1 else 0.22
        rings.append([p + (sd * math.cos(2 * math.pi * j / 12) + up_ * math.sin(2 * math.pi * j / 12)) * rr for j in range(12)])
    part.rings(rings, "M_Rubber", smooth=True)
    # console with windscreen, seat, engine cowl, A-frame
    part.box((cx, cy + 0.2, cz + 0.55), (0.9, 0.8, 0.7), "M_Fit", bevel=0.1)
    part.box((cx, cy + 0.62, cz + 1.0), (0.85, 0.05, 0.35), "M_Glass", pitch=-25)
    part.box((cx, cy - 0.9, cz + 0.45), (0.7, 0.9, 0.5), "M_FitDark", bevel=0.12)
    part.box((cx, cy - L / 2 + 0.1, cz + 0.55), (0.55, 0.7, 0.75), "M_FitDark", bevel=0.15)
    for s_ in (-1, 1):
        part.cyl((cx + s_ * 0.9, cy - L / 2 + 1.0, cz + 0.4), (cx + s_ * 0.35, cy - L / 2 + 1.2, cz + 2.0), 0.04, "M_Metal", seg=6)
    part.cyl((cx - 0.35, cy - L / 2 + 1.2, cz + 2.0), (cx + 0.35, cy - L / 2 + 1.2, cz + 2.0), 0.04, "M_Metal", seg=6)


bt = Part("RHIBs")
for s in (-1, 1):
    rhib(bt, s * (wall_x(3.0, 8.0) - 2.0), 2.8, 8.35)
fine(bt.build(parent=ROOT))

def lifebuoy(part, c, n, R=0.32, r=0.06):
    """Ring buoy flat against a wall (normal n): torus with red / white quarters (critic 2: read as a ball)."""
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


def door(part, c, n, w=0.8, h=1.75):
    plate(part, c, n, sq(w, h), 0.03, "M_Fit")
    x, y, nn = frame_from_normal(n)
    part.box(c + nn * 0.05 + x * (w / 2 - 0.15), (0.06, 0.06, 0.18), "M_Metal")
    for dv in (-h / 2 + 0.25, h / 2 - 0.25):
        part.box(c + nn * 0.045 + y * dv - x * (w / 2 - 0.05), (0.05, 0.08, 0.12), "M_Metal")


# ================================================================== decks: fittings, rafts, domes, whips, crane (spec 8)
fc = Part("Deck_Fittings")
for x in (-1.6, 1.6):                                            # capstans
    y = 79.0; z = deck_z(y) + 0.1
    fc.lathe([(0.45, -0.1), (0.45, 0.1), (0.3, 0.2), (0.27, 0.6), (0.35, 0.68), (0.35, 0.8), (0.0, 0.82)], (x, y, z), "M_Fit", seg=18)
for k in range(14):                                              # chain on the centreline to the stem hawse
    y = 80.0 + k * 0.5
    fc.box((0, y, deck_z(y) + 0.16), (0.12 if k % 2 else 0.3, 0.45, 0.3 if k % 2 else 0.12), "M_Black")
fc.lathe([(0.5, -0.1), (0.5, 0.06), (0.32, 0.1), (0.0, 0.1)], (0, 87.2, deck_z(87.2)), "M_Fit", seg=16)
fc.cyl((0, 88.5, deck_z(88.5)), (0, 88.5, deck_z(88.5) + 5.0), 0.06, "M_Fit", r1=0.03, seg=6)     # jackstaff
for y in (72.0, 62.0, 48.0, 33.0, -17.0, -26.0, -69.0, -84.0):
    for s in (-1, 1):
        z = deck_z(y)
        x = s * (float(HB_DE(y)) - 0.9)
        for dy in (-0.38, 0.38):
            fc.lathe([(0.2, -0.05), (0.2, 0.45), (0.26, 0.5), (0.26, 0.57), (0.0, 0.57)], (x, y + dy, z + 0.05), "M_Fit", seg=12)
        fc.box((s * (float(HB_DE(y)) - 0.2), y, z + 0.2), (0.22, 0.8, 0.42), "M_Fit", bevel=0.08)
for y in (66.0, 56.0):                                           # low hatches
    fc.box((0, y, deck_z(y) + 0.13), (1.0, 1.2, 0.12), "M_Fit", bevel=0.04)
fc.cyl((-1.5, -89.4, 4.85), (-1.5, -89.4, 8.85), 0.05, "M_Fit", r1=0.03, seg=6)                 # ensign staff
fc.cyl((-1.5, -89.2, 8.6), (-1.5, -86.0, 4.85), 0.012, "M_Fit", seg=4)
# life rafts: 8 per side in the galleries, 4 at the foot of the tower front
for s in (-1, 1):
    for k in range(8):
        y = -5.6 + k * 1.6
        x = s * (wall_x(y, 12.3) - 0.85)
        fc.box((x, y, 11.87), (0.8, 1.2, 0.12), "M_Fit")
        fc.cyl((x, y - 0.65, 12.25), (x, y + 0.65, 12.25), 0.35, "M_White", seg=14)
    for k in range(2):
        x = s * (4.0 + k * 0.9)
        fc.cyl((x, 27.0 - (x * s - 3.6) - 1.0, 7.35), (x, 27.0 - (x * s - 3.6) - 2.3, 7.35), 0.35, "M_White", seg=14)
# hose reels and lifebuoys on the side deck walls
for s in (-1, 1):
    for y, xw in ((-18.0, 5.0 - 0.9 * (8.0 - 6.55) / (17.8 - 6.55)), (-26.0, 5.9 - 0.3 * (8.0 - 6.55) / 3.65)):
        fc.cyl((s * (xw - 0.02), y, 8.0), (s * (xw + 0.2), y, 8.0), 0.4, "M_Red" if y != -18.0 else "M_Fit", seg=14)
    for y in (16.0, 20.0):
        c = Vector((s * (wall_x(y, 12.0) + 0.02), y, 12.0))
        lifebuoy(fc, c, Vector((s, 0, 0)))
for s in (-1, 1):
    nd = Vector((s * 1.0, 1.0, 0.2503)).normalized()
    p0 = Vector((s * 6.3, 31.7 - 0.2503 * (7.85 - 6.9) - 6.3, 7.85))
    door(fc, p0 + nd * 0.004, nd)
    lifebuoy(fc, Vector((s * 7.4, 31.7 - 0.2503 * (8.4 - 6.9) - 7.4, 8.4)) + nd * 0.004, nd)
fine(fc.build(parent=ROOT))

dm = Part("Domes")
for x, y in ((-2.3, -9.0), (2.3, -12.6)):                         # Mid_B roof
    dm.cyl((x, y, 15.6), (x, y, 16.1), 0.35, "M_Fit", seg=12)
    dm.dome((x, y, 16.1), 0.65, 0.75, "M_Radome", seg=24, skirt=0.15)
dm.lathe([(0.75, 14.55), (0.75, 14.95)], (0, -42.0, 0), "M_Fit", seg=24)
dm.dome((0, -42.0, 15.9), 1.1, 1.1, "M_Radome", seg=32, rings=8, skirt=1.0)
dm.build(parent=ROOT)

cr = Part("Crane_Mid")
cr.cyl((0, -10.5, 15.6), (0, -10.5, 16.2), 0.35, "M_Fit", seg=14)
cr.box((0, -10.5, 16.4), (0.7, 0.9, 0.5), "M_Fit", bevel=0.08)
cr.box((0, -12.4, 16.45), (0.3, 4.0, 0.3), "M_Fit", bevel=0.05, pitch=-3)
cr.box((0, -14.2, 16.25), (0.12, 0.3, 0.4), "M_Yellow")
fine(cr.build(parent=ROOT))

wp = Part("Whips")
for x, y, z, L in ((2.6, -44.5, 14.6, 10), (5.0, -27.0, 10.2, 10), (3.9, -12.0, 15.7, 7), (3.7, 3.0, 16.5, 7), (6.0, 21.0, 18.4, 7)):
    for s in (-1, 1):
        wp.cyl((s * x, y, z), (s * x, y, z + 0.4), 0.12, "M_Fit", seg=8)
        wp.cyl((s * x, y, z + 0.4), (s * x, y, z + L), 0.05, "M_Fit", r1=0.02, seg=6)
fine(wp.build(parent=ROOT))

# Mid_Aft windows (aft face 6, sides 4 each)
mw = Part("Mid_Aft_Glass")
for k in range(6):
    plate(mw, Vector((-3.75 + k * 1.5, -29.0 + 0.3 * (8.6 - 6.55) / 3.65 - 0.004, 8.6)), Vector((0, -3.65, 0.3)).normalized(), sq(0.8), 0.02, "M_Glass")
for s in (-1, 1):
    for k in range(4):
        y = -27.8 + k * 1.4
        x = 5.9 - 0.3 * (8.6 - 6.55) / (10.2 - 6.55)
        plate(mw, Vector((s * (x + 0.004), y, 8.6)), Vector((s * 3.65, 0, 0.3)).normalized(), sq(0.8), 0.02, "M_Glass")
mw.build(parent=ROOT)

# aft house and hangar roof (critic 1, ref7): doors, windows, roof rail, lockers, reels, more whips, hangar face hatches
ad = Part("AftHouse_Details")
L1 = 0.26 / 1.85; L2 = 0.31 / 2.25


zc = 11.45
for s in (-1, 1):
    for yd in (-50.6, -43.0):
        door(ad, Vector((s * (4.4 - L1 * (zc - 10.55) + 0.004), yd, zc)), Vector((s * 1.85, 0, 0.26)))
    for k in range(2):                                            # upper house side windows
        y = -44.8 + k * 1.6; z = 13.6
        plate(ad, Vector((s * (3.4 - L2 * (z - 12.35) + 0.004), y, z)), Vector((s * 2.25, 0, 0.31)), sq(0.9, 0.7), 0.02, "M_Glass")
    # hatch doors on the hangar face outer piers
    plate(ad, Vector((s * 8.35, face_y(6.0) - 0.004, 6.0)), nface, sq(0.85, 1.9), 0.03, "M_Fit")
door(ad, Vector((2.6, -52.0 + L1 * (zc - 10.55) - 0.004, zc)), Vector((0, -1.85, 0.26)))
for k in range(4):                                                # upper house aft windows
    x = -2.1 + k * 1.4; z = 13.6
    plate(ad, Vector((x, -46.0 + L2 * (z - 12.35) - 0.004, z)), Vector((0, -2.25, 0.31)), sq(0.9, 0.7), 0.02, "M_Glass")
for x, y in ((-2.6, -60.5), (2.6, -60.5), (-3.2, -55.5), (3.2, -55.5)):  # ready lockers on the hangar roof
    ad.box((x, y, 10.6 + 0.45), (1.1, 0.7, 0.9), "M_Fit", bevel=0.05)
    ad.box((x, y - 0.36, 10.6 + 0.55), (0.9, 0.02, 0.6), "M_Metal")
for x in (-1.6, 1.6):                                             # hose / cable reels
    ad.cyl((x - 0.35, -53.4, 11.2), (x + 0.35, -53.4, 11.2), 0.45, "M_Fit", seg=16)
    ad.box((x, -53.4, 10.85), (0.9, 0.5, 0.5), "M_FitDark", bevel=0.04)
fine(ad.build(parent=ROOT))
ar2 = Part("AftHouse_Rails")
r0 = [(-4.0, -51.6), (4.0, -51.6), (4.0, -40.8), (3.6, -40.8)]
lifeline(ar2, [(x, y, 12.4) for x, y in r0], h=1.0)
lifeline(ar2, [(-x, y, 12.4) for x, y in r0], h=1.0)
fine(ar2.build(parent=ROOT))
wp2 = Part("Whips_Aft")
for x, y, z, L in ((3.4, -51.0, 12.4, 9), (2.8, -41.2, 14.6, 8)):
    for s in (-1, 1):
        wp2.cyl((s * x, y, z), (s * x, y, z + 0.4), 0.12, "M_Fit", seg=8)
        wp2.cyl((s * x, y, z + 0.4), (s * x, y, z + L), 0.05, "M_Fit", r1=0.02, seg=6)
fine(wp2.build(parent=ROOT))

# ================================================================== rails and flight deck nets
rl = Part("Rails")
for s in (-1, 1):
    lifeline(rl, [(s * (float(HB_DE(y)) - 0.12), y, deck_z(y) + 0.06) for y in np.arange(22.6, 88.6, 3.0)] + [(s * 0.3, 89.2, deck_z(89.2) + 0.06)])
    lifeline(rl, [(s * (float(HB_DE(y)) - 0.12), y, deck_z(y) + 0.06) for y in np.arange(-39.4, -11.4, 2.8)])
    lifeline(rl, [(s * (wall_x(y, 10.6) - 0.12), y, 10.6) for y in np.linspace(-62.8, -40.9, 9)], h=1.0)
lifeline(rl, [(-8.7, -62.85, 10.6), (-2.0, -62.85, 10.6)], h=1.0)
lifeline(rl, [(2.0, -62.85, 10.6), (8.7, -62.85, 10.6)], h=1.0)
fine(rl.build(parent=ROOT))
nt = Part("FlightDeck_Nets")
for s in (-1, 1):
    ys = np.arange(-64.5, -89.6, -3.0)
    for y0, y1 in zip(ys[:-1], ys[1:]):
        xa = float(HB_DE(y0)) - 0.02; xb = float(HB_DE(y1)) - 0.02
        a = Vector((s * xa, y0, 4.75)); b = Vector((s * xb, y1, 4.75)); o = Vector((s * 1.2, 0, 0))
        nt.face([a, b, b + o, a + o] if s > 0 else [a, a + o, b + o, b], "M_Net")
        nt.cyl(a, a + o, 0.04, "M_Fit", seg=5)
        nt.cyl(a + o, b + o, 0.03, "M_Fit", seg=4)
xs_ = np.linspace(-8.0, 8.0, 7)
for x0, x1 in zip(xs_[:-1], xs_[1:]):
    yt = transom_y(4.8) + 0.02
    a = Vector((x0, yt, 4.75)); b = Vector((x1, yt, 4.75)); o = Vector((0, -1.2, 0))
    nt.face([a, a + o, b + o, b], "M_Net")
    nt.cyl(a, a + o, 0.04, "M_Fit", seg=5)
    nt.cyl(a + o, b + o, 0.03, "M_Fit", seg=4)
fine(nt.build(parent=ROOT))

# stem anchor in its pocket and the port bower anchor (critic 1: the bower now sits in a real pocket in the flared
# plating forward of the hull number, like ref2; stockless anchor: shank, crown, two flukes, shackle)
an = Part("Anchors")


def anchor(part, c, out, lean):
    """Stowed stockless anchor, crown down; c = shank foot, out = outward horizontal unit, lean = deg from vertical."""
    up = Vector((0, 0, 1)); ax = (math.cos(math.radians(lean)) * up + math.sin(math.radians(lean)) * out).normalized()
    side = up.cross(out).normalized()
    top = c + ax * 1.35
    part.cyl(c, top, 0.13, "M_Black", r1=0.1, seg=10)                                      # shank
    part.lathe([(0.0, -0.06), (0.2, -0.06), (0.22, 0.06), (0.0, 0.08)], top + ax * 0.04, "M_Black", seg=12)  # shackle boss
    part.cyl(c - side * 0.62, c + side * 0.62, 0.17, "M_Black", seg=12)                    # crown
    for sg in (-1, 1):                                                                        # flukes turned up
        a = c + side * sg * 0.35
        b = c + side * sg * 0.78 + ax * 0.75
        part.cyl(a, b, 0.17, "M_Black", r1=0.05, seg=8)


bz = 4.0; by = 79.2
anchor(an, Vector((0, 81.25, 2.75)), Vector((0, 1, 0)), 0)
anchor(an, Vector((-(float(hull_hb(by, bz)) - 0.05), by, bz)), Vector((-1, 0, 0)), 33)
an.build(parent=ROOT)

# spots
empty("Spot_1", (0, -78.0, 4.8), ROOT)

ROOT["fine_parts"] = json.dumps(FINE)
print("fittings done", len(FINE), "fine parts")
