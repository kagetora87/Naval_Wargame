# LHA fittings (spec 4, positions revised with the island layout): RAM x2, ESSM x2, Phalanx x2, Mk 38 x3, twin .50 x7
# as rigged mounts (X > X_Train > X_Elev > X_Muzzle, origin on each axis, built facing the bow; the game rig's
# StowYaw turns mounts that stow another way); rotating radars (SPS-48G, SPS-49, SPQ-9B, SPN-43, two nav radars);
# sponson and catwalk domes, SLQ-32, Nulka packs, tilting whip antennas, anchors, mooring gear, boats and davit;
# aircraft handling empties: Spot_*, Park_*, Lane_*, Hangar_Spot_*, Hangar_Park_*, Hangar_Lane_* (+Y of each empty =
# parked or travel heading; Godot -Z).
import math
import numpy as np
import bpy
from mathutils import Vector, Matrix
from lhalib import (Part, empty, fine, rail, rotm, round_rect, hull_hb, ELEV_S_Y, ELEV_P_Y, ELEV_X0, ELEV_X1, Z_FD, HANGAR_Z)

ROOT = bpy.data.objects["LHA"]


def mount(name, base, parent=ROOT):
    return empty(name, base, parent)


def cover(name, pivot, parent, yaw, open_deg):
    e = empty(name, pivot, parent)
    e.rotation_mode = 'XYZ'
    e.rotation_euler = (0, 0, math.radians(yaw))
    e["open_deg"] = float(open_deg)
    bpy.context.view_layer.update()
    return e


# ================================================================== RAM Mk 49 (21 cells)
def ram(name, base):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(0.8, 0.0), (0.8, 0.35), (0.62, 0.45), (0.55, 1.0), (0.0, 1.0)], base, "M_Fit", seg=24)
    for s in (-1, 1):
        t.box((bx + s * 0.88, by, bz + 1.3), (0.22, 0.9, 1.8), "M_Fit", bevel=0.06)      # trunnion cheeks seated on the base shoulder
    t.box((bx, by - 0.75, bz + 1.0), (1.2, 0.5, 0.6), "M_FitDark", bevel=0.06)            # cable drum / electronics
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 1.9
    e.box((bx, by + 0.3, pz), (1.4, 3.0, 1.5), "M_Fit", bevel=0.18)
    e.cyl((bx - 0.82, by, pz), (bx + 0.82, by, pz), 0.18, "M_Fit", seg=12)                 # trunnion
    for k in range(4):                                                                      # ribs
        e.box((bx, by - 0.8 + 0.6 * k, pz), (1.46, 0.08, 1.56), "M_Fit")
    rows = (3, 4, 5, 4, 3, 2)
    fy = by + 1.8
    for r, n in enumerate(rows):
        z = pz + 0.55 - r * 0.22
        for k in range(n):
            x = bx + (k - (n - 1) / 2) * 0.24
            e.cyl((x, fy - 0.02, z), (x, fy + 0.03, z), 0.1, "M_Fit", seg=10)
            e.cyl((x, fy + 0.03, z), (x, fy + 0.035, z), 0.075, "M_FitDark", seg=10)
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    empty(name + "_Muzzle", (bx, fy, pz), eob)


# ================================================================== ESSM Mk 29 (2 x 4 cells)
def essm(name, base, ph=2.4):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(1.1, 0.0), (1.1, 0.3), (0.95, 0.35), (0.7, 0.45), (0.0, 0.45)], base, "M_Fit", seg=28)
    t.box((bx, by - 0.1, bz + (ph - 0.9) / 2 + 0.4), (0.8, 1.0, ph - 0.9), "M_Fit", bevel=0.12)                  # carriage
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + ph
    e.cyl((bx - 0.8, by, pz), (bx + 0.8, by, pz), 0.2, "M_Fit", seg=12)
    muzzles = []
    for s in (-1, 1):
        cx = bx + s * 1.35
        e.box((cx, by + 0.3, pz), (1.3, 3.9, 1.3), "M_Fit", bevel=0.06)
        for gy in (-0.9, 0.5):                                       # stiffening bands
            e.box((cx, by + gy, pz), (1.36, 0.12, 1.36), "M_Fit")
        for i in (-1, 1):
            for j in (-1, 1):
                x = cx + i * 0.31; z = pz + j * 0.31
                e.box((x, by + 2.27, z), (0.56, 0.04, 0.56), "M_Fit")
                e.cyl((x, by + 2.29, z), (x, by + 2.31, z), 0.2, "M_Red", seg=14)
                e.cyl((x, by + 2.31, z), (x, by + 2.32, z), 0.15, "M_White", seg=14)
                muzzles.append((x, by + 2.3, z))
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    for k, m in enumerate(muzzles):
        empty("%s_Muzzle_%d" % (name, k + 1), m, eob)


# ================================================================== Phalanx 1B
def ciws(name, base):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.box((bx, by, bz + 0.45), (1.8, 1.8, 0.9), "M_Fit", bevel=0.15)                        # barbette
    t.lathe([(0.75, 0.9), (0.62, 1.0), (0.62, 1.2), (0.0, 1.2)], (bx, by, 0) if False else (bx, by, bz), "M_Fit", seg=20)
    for s in (-1, 1):
        t.box((bx + s * 0.62, by, bz + 1.85), (0.16, 0.8, 1.4), "M_Fit", bevel=0.05)
    t.box((bx - 0.55, by + 0.25, bz + 1.4), (0.4, 0.6, 0.5), "M_Fit", bevel=0.05)
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 2.2
    e.dome((bx, by - 0.15, pz + 0.55), 0.52, 0.85, "M_Radome", skirt=1.35, seg=24)
    e.box((bx, by - 0.2, pz - 0.95), (0.9, 1.3, 0.55), "M_Radome", bevel=0.12)
    e.cyl((bx, by + 0.2, pz - 0.35), (bx, by + 1.55, pz - 0.35), 0.17, "M_Fit", r1=0.15, seg=12)
    for k in range(6):
        a = 2 * math.pi * k / 6
        e.cyl((bx + 0.07 * math.cos(a), by + 1.5, pz - 0.35 + 0.07 * math.sin(a)), (bx + 0.07 * math.cos(a), by + 1.8, pz - 0.35 + 0.07 * math.sin(a)), 0.022, "M_Black", seg=5)
    e.box((bx - 0.6, by + 0.35, pz - 0.2), (0.24, 0.45, 0.32), "M_FitDark", bevel=0.03)
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    empty(name + "_Muzzle", (bx, by + 1.8, pz - 0.35), eob)


# ================================================================== Mk 38 Mod 2 and twin .50
def mk38(name, base):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(0.55, 0.0), (0.55, 0.12), (0.3, 0.2), (0.3, 1.05), (0.0, 1.05)], base, "M_Fit", seg=14)
    for s in (-1, 1):
        t.box((bx + s * 0.42, by, bz + 1.3), (0.1, 0.5, 0.6), "M_Fit")
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 1.35
    e.box((bx, by - 0.1, pz), (0.75, 1.3, 0.55), "M_Fit", bevel=0.1)
    e.cyl((bx, by + 0.6, pz), (bx, by + 2.6, pz), 0.045, "M_Black", seg=8)
    e.cyl((bx, by + 0.4, pz), (bx, by + 1.1, pz), 0.08, "M_Fit", seg=8)
    e.cyl((bx, by + 2.45, pz), (bx, by + 2.65, pz), 0.07, "M_Black", seg=8)
    e.box((bx + 0.5, by - 0.2, pz - 0.05), (0.3, 0.6, 0.4), "M_FitDark", bevel=0.05)
    e.dome((bx - 0.45, by + 0.15, pz + 0.25), 0.18, 0.18, "M_FitDark", skirt=0.12, seg=12)
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    empty(name + "_Muzzle", (bx, by + 2.65, pz), eob)


def mg(name, base):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.cyl(base, (bx, by, bz + 1.25), 0.07, "M_Fit", seg=8)
    t.lathe([(0.25, 0.0), (0.25, 0.08), (0.0, 0.08)], base, "M_Fit", seg=10)
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 1.35
    e.box((bx, by - 0.1, pz), (0.45, 0.9, 0.25), "M_FitDark", bevel=0.03)
    for s in (-1, 1):
        e.cyl((bx + s * 0.12, by + 0.3, pz + 0.02), (bx + s * 0.12, by + 1.45, pz + 0.02), 0.025, "M_Black", seg=6)
        e.cyl((bx + s * 0.12, by + 0.3, pz + 0.02), (bx + s * 0.12, by + 0.75, pz + 0.02), 0.045, "M_Black", seg=6)
    e.box((bx, by + 0.2, pz + 0.35), (0.9, 0.05, 0.55), "M_Fit", pitch=-8)                    # shield
    e.cyl((bx - 0.1, by - 0.6, pz - 0.05), (bx - 0.1, by - 0.75, pz - 0.05), 0.03, "M_Black", seg=5)
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    empty(name + "_Muzzle", (bx, by + 1.45, pz), eob)


# ---- forward weapons house roof (Z 24): RAM forward-most, then ESSM between blast plates (ref9, stern spec 2);
# CIWS on the pilot house roof
ram("RAM_Fwd", (12.2, 30.9, 24.0))
essm("ESSM_Fwd", (13.5, 22.66, 24.0))
ciws("CIWS_Fwd", (10.6, 5.2, 33.75))
# ---- stern (lha_stern_spec 2): ESSM on the gallery balcony plinth, RAM on the port-quarter sponson, CIWS at the
# starboard bulwark notch of the open fantail, Mk 38s on the fantail
essm("ESSM_Aft", (0.0, -125.8, 17.4), ph=1.9)       # 0.3 m clear of the deck edge when trained abeam
ram("RAM_Aft", (-14.5, -125.55, 17.1))   # 2.27 m from the aft bulwark: RAM module swing 2.14 m
ciws("CIWS_Aft", (11.8, -127.2, 14.0))
mk38("Mk38_Aft_C", (0.0, -127.6, 14.0))
mk38("Mk38_Aft_S", (6.0, -127.6, 14.0))
# port bow Mk 38 on a widened catwalk platform
pp = Part("Mk38_Fwd_Platform")
pp.prism(round_rect(-21.6, -18.0, 93.6, 98.4, 0.8), 18.25, 18.55, "M_Hull")
pp.rings([[(-18.0, 93.8, 18.25), (-21.4, 93.8, 18.25), (-18.0, 93.8, 16.4)], [(-18.0, 98.2, 18.25), (-21.4, 98.2, 18.25), (-18.0, 98.2, 16.4)]], "M_Hull")
pp.build(parent=ROOT)
mk38("Mk38_Fwd_P", (-20.0, 96.0, 18.55))
# twin .50 cal mounts on catwalk platforms (built facing the bow; StowYaw turns them outboard)
for i, (x, y, z) in enumerate(((-19.1, 116.0, 18.55), (19.1, 116.0, 18.55), (-19.1, 40.0, 18.55), (19.1, 70.0, 18.55),
                               (-19.1, -76.0, 18.55), (19.1, -100.0, 18.55), (-5.0, -124.6, 17.1))):
    mg("MG_%d" % (i + 1), (x, y, z))


# ================================================================== rotating radars
def sps48(base):
    bx, by, bz = base
    mount("SPS48", base)
    r = Part("SPS48_Rot")
    r.cyl((bx, by, bz), (bx, by, bz + 0.6), 0.5, "M_Fit", seg=16)
    r.box((bx, by, bz + 0.9), (2.6, 1.0, 0.6), "M_Fit", bevel=0.1)
    tilt = 15.0
    c = Vector((bx, by + 0.3, bz + 3.85))
    R = rotm(0, -tilt)            # face forward, leaning back
    hw, hh = 2.75, 2.6
    face = [c + R @ Vector((x, 0.25, z)) for x, z in ((-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh))]
    back = [c + R @ Vector((x, -0.25, z)) for x, z in ((-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh))]
    r.rings([back, face], "M_Fit")
    r.face([c + R @ Vector((x, 0.27, z)) for x, z in ((-hw + 0.15, -hh + 0.15), (hw - 0.15, -hh + 0.15), (hw - 0.15, hh - 0.15), (-hw + 0.15, hh - 0.15))], "M_Array")
    for k in range(5):                                       # back ribs
        x = -hw + 0.4 + k * (2 * hw - 0.8) / 4
        r.box(c + R @ Vector((x, -0.45, 0)), (0.12, 0.4, 2 * hh - 0.2), "M_Fit", pitch=-tilt)
    r.box(c + R @ Vector((0, -0.9, -0.6)), (1.4, 0.8, 1.6), "M_Fit", pitch=-tilt, bevel=0.08)    # feed box
    r.box(c + R @ Vector((0, 0.1, hh + 0.25)), (4.6, 0.35, 0.35), "M_Fit", pitch=-tilt)          # IFF bar
    for s in (-1, 1):
        r.cyl((bx + s * 1.0, by, bz + 1.2), c + R @ Vector((s * 1.4, -0.3, -hh + 0.2)), 0.12, "M_Fit", seg=8)
    r.build(parent=bpy.data.objects["SPS48"], pivot=base)


def sps49(base):
    bx, by, bz = base
    mount("SPS49", base)
    r = Part("SPS49_Rot")
    r.cyl((bx, by, bz), (bx, by, bz + 0.7), 0.35, "M_Fit", seg=14)
    W, Hh = 7.3, 4.3
    # curved mesh reflector (parabolic cylinder, facing aft: built facing +Y), rounded-rectangle outline
    rows = []
    nx, nz = 14, 7
    for j in range(nz + 1):
        z = -Hh / 2 + Hh * j / nz
        row = []
        for i in range(nx + 1):
            x = -W / 2 + W * i / nx
            # round the corners by pulling the outline in
            ex = (abs(x) / (W / 2)) ** 4 + (abs(z) / (Hh / 2)) ** 4
            k = 1.0 if ex <= 1 else ex ** -0.25
            row.append(Vector((bx + x * k, by - 0.12 * (x * k) ** 2 / 4.0 + 0.6, bz + 2.9 + z * k)))
        rows.append(row)
    for j in range(nz):
        for i in range(nx):
            q = [rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]]
            r.face(q, "M_Mesh")     # one face: alpha materials export double-sided
    # truss back frame and feed horn boom
    for i in (0, nx // 3, 2 * nx // 3, nx):
        r.cyl(rows[0][i] - Vector((0, 0.09, 0)), rows[nz][i] - Vector((0, 0.09, 0)), 0.05, "M_Fit", seg=6)
    for j in (0, nz // 2, nz):
        for i in range(nx):
            r.cyl(rows[j][i] - Vector((0, 0.09, 0)), rows[j][i + 1] - Vector((0, 0.09, 0)), 0.045, "M_Fit", seg=5)
    hub = Vector((bx, by - 0.5, bz + 2.9))
    for c in (rows[0][0], rows[0][nx], rows[nz][0], rows[nz][nx], rows[nz // 2][0], rows[nz // 2][nx]):
        r.cyl(hub, c - Vector((0, 0.09, 0)), 0.05, "M_Fit", seg=5)
    r.cyl((bx, by, bz + 0.7), hub, 0.18, "M_Fit", seg=10)
    r.cyl((bx, by + 0.5, bz + 1.0), (bx, by + 2.6, bz + 1.6), 0.08, "M_Fit", seg=8)            # feed boom
    r.box((bx, by + 2.7, bz + 1.75), (0.45, 0.4, 0.35), "M_Fit", bevel=0.05)
    fine_r = r.build(parent=bpy.data.objects["SPS49"], pivot=base)


def slab_radar(name, base, w, h, d, m="M_Radome"):
    bx, by, bz = base
    mount(name, base)
    r = Part(name + "_Rot")
    r.cyl((bx, by, bz), (bx, by, bz + 0.5), 0.22, "M_Fit", seg=12)
    r.box((bx, by, bz + 0.5 + h / 2), (w, d, h), m, bevel=min(0.2, d * 0.4))
    r.build(parent=bpy.data.objects[name], pivot=base)


def bar_radar(name, base, L=2.4, post=0.8):
    bx, by, bz = base
    mount(name, base)
    r = Part(name + "_Rot")
    r.cyl((bx, by, bz), (bx, by, bz + post), 0.12, "M_Fit", seg=10)
    r.box((bx, by, bz + post + 0.15), (0.45, 0.45, 0.3), "M_Fit", bevel=0.05)
    r.box((bx, by + 0.05, bz + post + 0.42), (L, 0.18, 0.28), "M_Fit", bevel=0.06)
    r.build(parent=bpy.data.objects[name], pivot=base)


def spn43(base):
    bx, by, bz = base
    mount("SPN43", base)
    r = Part("SPN43_Rot")
    r.cyl((bx, by, bz), (bx, by, bz + 0.5), 0.2, "M_Fit", seg=12)
    rows = []
    for j in range(5):
        z = -0.9 + 1.8 * j / 4
        rows.append([Vector((bx + (-1.8 + 3.6 * i / 8), by + 0.25 * ((-1.8 + 3.6 * i / 8) / 1.8) ** 2 + 0.15 * (z / 0.9) ** 2, bz + 1.5 + z)) for i in range(9)])
    for j in range(4):
        for i in range(8):
            q = [rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]]
            r.face(q, "M_Mesh")     # one face: alpha materials export double-sided
    r.cyl((bx, by, bz + 0.5), (bx, by, bz + 1.5), 0.08, "M_Fit", seg=8)
    r.cyl((bx, by, bz + 0.6), (bx, by + 1.4, bz + 1.2), 0.05, "M_Fit", seg=6)
    r.box((bx, by + 1.45, bz + 1.25), (0.3, 0.25, 0.25), "M_Fit")
    r.build(parent=bpy.data.objects["SPN43"], pivot=base)


sps48((13.0, -11.5, 43.6))
sps49((12.0, -36.2, 37.25))
slab_radar("SPQ9B", (12.0, -29.2, 50.4), 2.4, 2.0, 0.5)
spn43((9.4, -31.0, 42.5))
bar_radar("NavRadar_1", (13.0, -8.9, 34.0), post=1.5)
bar_radar("NavRadar_2", (12.0, -28.4, 42.5), L=2.0, post=1.5)

# ================================================================== domes on sponsons and catwalks, SLQ-32, Nulka
dm = Part("Hull_Domes")


def dome(c, r, drum=0.8):
    c = Vector(c)
    dm.cyl(c, c + Vector((0, 0, drum)), r * 0.62, "M_Fit", seg=20)
    dm.dome(c + Vector((0, 0, drum)), r, r, "M_Radome", skirt=r * 0.35, seg=32, rings=10)


dome((20.0, 30.25, 15.0), 1.8)                 # Dome_Sponson_S_1
dome((19.0, 48.0, 16.5), 1.0)                  # Dome_Sponson_S_2
dome((-20.0, -95.0, 16.6), 1.8)                # Dome_Sponson_P (stern spec 1.7: top level with the flight deck)
dome((-20.0, ELEV_P_Y + 10.6, 18.4), 0.8, drum=0.4)   # Dome_Catwalk_P (forward corner of the port elevator)
dm.box((-20.0, ELEV_P_Y + 10.6, 18.3), (2.4, 2.4, 0.3), "M_Hull")
dm.build(parent=ROOT)

ew = Part("SLQ32")
for (x, y, z, s) in ((8.4, -1.0, 25.5, -1), (19.0, -10.0, 28.0, 1)):
    ew.rings([[(x, yy, z), (x + s * 1.6, yy, z), (x + s * 1.3, yy, z + 2.0), (x, yy, z + 2.2)] for yy in (y - 1.2, y + 1.2)][::(1 if s > 0 else -1)], "M_Fit")
    ew.box((x + s * 1.48, y, z + 1.0), (0.04, 2.0, 1.6), "M_FitDark", roll=-s * 8)
ew.build(parent=ROOT)

nk = Part("Nulka")
for nm, (x, y, z, s) in (("Nulka_P", (-19.1, 12.0, 18.55, -1)), ("Nulka_S", (19.1, 56.0, 18.55, 1))):
    nk.box((x, y, z + 0.2), (1.2, 1.6, 0.4), "M_Fit", bevel=0.05)
    for k in range(4):
        i, j = k % 2, k // 2
        d = Vector((s * math.cos(math.radians(45)), 0, math.sin(math.radians(45))))
        p0 = Vector((x + (j - 0.5) * 0.35 * s, y + (i - 0.5) * 0.55, z + 0.45))
        p1 = p0 + d * 1.4
        nk.cyl(p0, p1, 0.17, "M_Fit", seg=12)
        nk.cyl(p1 - d * 0.02, p1, 0.15, "M_Black", seg=12, cap0=False)
        empty("%s_Muzzle_%d" % (nm, k + 1), p1, ROOT)
fine(nk.build(parent=ROOT))

# ---- deck-edge whip antennas on tilting bases (4 per side), rigged as covers: open = 90 deg outboard
for s, side in ((-1, "P"), (1, "S")):
    grp = empty("Whips_" + side, (s * 19.95, 0, 18.4), ROOT)
    for k, y in enumerate((100.0, 62.0, -10.0, -108.0) if s > 0 else (104.0, 58.0, -20.0, -100.0)):
        e = cover("Whips_%s_Cover_%d" % (side, k + 1), (s * 19.95, y, 18.4), grp, 90, 90 * s)   # hinge fore-aft, tilts outboard
        w = Part("Whip_%s_%d" % (side, k + 1))
        w.box((s * 19.95, y, 18.6), (0.4, 0.5, 0.4), "M_Fit", bevel=0.05)
        w.box((s * 19.7, y, 18.3), (0.5, 0.3, 0.2), "M_Fit")
        w.cyl((s * 19.95, y, 18.8), (s * 19.95, y, 28.8), 0.06, "M_Fit", r1=0.02, seg=6)
        ob = w.build(parent=None, pivot=(s * 19.95, y, 18.4)); ob.parent = e; ob.matrix_parent_inverse = e.matrix_world.inverted()
        fine(ob)

# ================================================================== anchors on bolsters, bow pod, mooring gear
an = Part("Anchors")
for s in (-1, 1):
    y, z = 110.0, 11.5
    x = hull_hb(y, z)
    an.cyl((s * (x - 0.4), y, z), (s * (x + 1.2), y + 0.4, z - 0.2), 0.9, "M_Hull", seg=20)
    c = Vector((s * (x + 1.2), y + 0.42, z - 1.1))      # shank seated in the hawse pipe mouth
    an.box(c + Vector((0, 0, 0.6)), (0.35, 0.4, 2.2), "M_FitDark", bevel=0.08)
    an.rings([[c + Vector((-1.2, -0.25, -1.4)), c + Vector((1.2, -0.25, -1.4)), c + Vector((0.7, -0.25, -0.6)), c + Vector((-0.7, -0.25, -0.6))],
              [c + Vector((-1.2, 0.25, -1.4)), c + Vector((1.2, 0.25, -1.4)), c + Vector((0.7, 0.25, -0.6)), c + Vector((-0.7, 0.25, -0.6))]], "M_FitDark")
an.lathe([(0.0, -0.9), (0.7, -0.6), (0.8, 0.0), (0.7, 0.6), (0.0, 0.9)], (0.0, 124.7, 15.0), "M_Hull", seg=16, axis='Y')
an.build(parent=ROOT)
mo = Part("Mooring")
for (x, y) in ((-13.5, -127.6), (13.5, -126.0), (14.2, -124.2), (-6.5, -124.2)):
    mo.box((x, y, 14.05), (0.6, 1.4, 0.1), "M_Fit")
    for dy in (-0.4, 0.4):
        mo.lathe([(0.2, 0.0), (0.2, 0.5), (0.26, 0.55), (0.26, 0.62), (0.0, 0.62)], (x, y + dy, 14.1), "M_Fit", seg=12)
for x in (-9.5, 9.6):                                                               # capstans under canvas (ref2)
    mo.lathe([(0.55, 0.0), (0.55, 0.1), (0.4, 0.2), (0.35, 0.8), (0.45, 0.9), (0.45, 1.0), (0.0, 1.0)], (x, -125.5, 14.0), "M_Fit", seg=18)
for x in (-14.0, -9.2, 9.2, 14.0):                                                  # oval chocks in the aft bulwark
    mo.lathe([(0.34, 0.0), (0.34, 0.3), (0.24, 0.3), (0.24, 0.05), (0.0, 0.05)], (x, -128.52, 14.6), "M_Fit", seg=14, axis='Y', yaw=180)
mo.cyl((-10.1, -128.6, 12.1), (-10.1, -128.6, 15.6), 0.05, "M_Yellow", seg=8)      # stern ladder davit post
for dx in (-0.25, 0.25):
    mo.cyl((-10.1 + dx, -128.58, 12.1), (-10.1 + dx, -128.58, 14.0), 0.03, "M_Fit", seg=5)
for k in range(6):
    mo.cyl((-10.35, -128.6, 12.3 + 0.3 * k), (-9.85, -128.6, 12.3 + 0.3 * k), 0.02, "M_Fit", seg=4)
mo.lathe([(0.35, -0.06), (0.35, 0.06), (0.22, 0.06), (0.22, -0.06)], (-2.5, -128.45, 14.9), "M_Orange" if False else "M_Red", seg=14, axis='Y')
fine(mo.build(parent=ROOT))
fr = Part("Fantail_Rails")
ZF, ZG = 14.0, 17.1
for x0, x1 in ((-12.9, -10.6), (-5.1, 5.1)):
    rail(fr, [(x0 + 0.06, -128.4, ZF), (x1 - 0.06, -128.4, ZF)], h=1.05, spacing=1.2)
rail(fr, [(10.4, -129.0, ZF), (13.1, -129.0, ZF)], h=0.9, spacing=1.0)            # CIWS notch
rail(fr, [(-7.0, -123.1, ZG), (-7.0, -125.4, ZG), (-3.6, -125.4, ZG), (-3.6, -126.9, ZG), (7.0, -126.9, ZG), (7.0, -124.8, ZG)], h=1.0, spacing=1.5)
rail(fr, [(-14.6, -127.9, ZG), (-20.4, -127.9, ZG), (-20.4, -123.1, ZG), (-17.5, -123.1, ZG)], h=1.05, spacing=1.5)   # RAM sponson
rail(fr, [(17.9, -123.0, 17.0), (17.9, -117.1, 17.0)], h=1.05, spacing=1.5)          # starboard quarter sponson
fine(fr.build(parent=ROOT))


# ================================================================== boats: starboard boat bay (davit + RHIB), port boat platform
def rhib(part, cx, cy, cz, L=7.0, B=2.5, yaw=0.0):
    rings = []
    for k in range(11):
        t = k / 10
        y = -L / 2 + L * t
        hw = B / 2 * (1.0 if t < 0.65 else math.cos((t - 0.65) / 0.35 * math.pi / 2) ** 0.7 + 0.02)
        zk = -0.55 + 0.35 * max(0, t - 0.6) ** 2 * 4
        rings.append([(0, y, zk), (hw * 0.7, y, -0.25), (hw, y, 0.25), (-hw, y, 0.25), (-hw * 0.7, y, -0.25)])
    R = rotm(yaw)
    c = Vector((cx, cy, cz))
    part.rings([[c + R @ Vector(p) for p in r] for r in rings], "M_Fit", smooth=True)
    for s_ in (-1, 1):
        pts = [c + R @ Vector((s_ * (B / 2 - 0.15), -L / 2 + 0.2 + (L - 0.6) * k / 8, 0.35)) for k in range(9)]
        for a, b in zip(pts[:-1], pts[1:]):
            part.cyl(a, b, 0.28, "M_Rubber", seg=10)
    part.box(c + R @ Vector((0, 0.3, 0.68)), (0.8, 0.7, 0.9), "M_Fit", yaw=yaw, bevel=0.08)
    part.box(c + R @ Vector((0, -L / 2 - 0.25, 0.2)), (0.4, 0.5, 1.1), "M_FitDark", yaw=yaw, bevel=0.08)


bt = Part("Boats")
rhib(bt, 15.0, -62.2, 11.4, L=7.0, B=2.5)                 # inside the boat bay on its cradle (Y -67..-59.5)
for yy in (-64.0, -60.6):
    bt.box((15.0, yy, 10.75), (1.6, 0.25, 0.5), "M_FitDark")
rhib(bt, -14.8, 20.0, 14.2, L=7.0, B=2.5)                # port boat platform recess (Y +16..+24)
for yy in (18.2, 21.8):
    bt.box((-14.8, yy, 13.5), (1.6, 0.25, 0.5), "M_FitDark")
bt.box((-14.8, 20.0, 16.4), (0.3, 7.6, 0.7), "M_Fit")      # fixed gantry beam, welded to the recess overhead
fine(bt.build(parent=ROOT))
DV = (14.2, -66.2, 10.5)
mount("Davit_S", DV)
dv = Part("Davit_S_Train")
dx, dy, dz = DV
dv.lathe([(0.35, 0.0), (0.35, 0.3), (0.2, 0.4), (0.17, 4.6), (0.0, 4.6)], DV, "M_Fit", seg=12)
dv.box((dx + 1.0, dy + 0.5, dz + 4.5), (2.6, 0.3, 0.35), "M_Fit", bevel=0.05, yaw=-25)
dv.cyl((dx + 2.2, dy + 1.0, dz + 4.4), (dx + 2.2, dy + 1.0, dz + 1.7), 0.015, "M_Metal", seg=3)
dv.build(parent=bpy.data.objects["Davit_S"], pivot=DV)


# ================================================================== aircraft handling empties (spec 4.7)
def spot(name, x, y, z=Z_FD, yaw=0.0, parent=ROOT):
    return empty(name, (x, y, z), parent, rot=rotm(yaw))


for n, (x, y) in enumerate(((7.0, 96.0), (-7.5, 92.0), (7.0, 58.0), (-7.5, 58.0), (-7.5, 24.0), (-7.5, -10.0), (-7.5, -64.0), (6.0, -62.0), (-7.5, -98.0))):
    spot("Spot_%d" % (n + 1), x, y)
for k in range(7):
    spot("Park_Bow_S_%d" % (k + 1), 10.5, 118.0 - 10.0 * k, yaw=270)
    spot("Park_Bow_P_%d" % (k + 1), -11.0, 118.0 - 10.0 * k, yaw=90)
for k, (x, y) in enumerate(((9.0, -98.0), (11.0, -84.0), (12.5, -70.0), (14.0, -56.0))):
    spot("Park_Aft_S_%d" % (k + 1), x, y, yaw=345)
for k in range(5):
    spot("Park_Street_%d" % (k + 1), 5.5, -30.0 + 15.0 * k)
spot("Lane_STO_Start_Long", -9.5, -95.0)
spot("Lane_STO_Start_Mid", -9.5, -62.0)
spot("Lane_STO_Start_Short", -9.5, -25.0)
spot("Lane_STO_End", -9.5, 128.5)


def lane(name, pts, z=Z_FD):
    for i, (x, y) in enumerate(pts):
        if i + 1 < len(pts):
            dx, dy = pts[i + 1][0] - x, pts[i + 1][1] - y
        else:
            dx, dy = x - pts[i - 1][0], y - pts[i - 1][1]
        spot("%s_%d" % (name, i + 1), x, y, z, yaw=math.degrees(math.atan2(dx, dy)))


lane("Lane_ElevS", [(24.0, ELEV_S_Y), (11.0, ELEV_S_Y), (2.0, ELEV_S_Y - 5.0), (-6.0, -93.0), (-9.5, -95.0)])
lane("Lane_ElevS_Fwd", [(24.0, ELEV_S_Y), (11.0, ELEV_S_Y), (4.0, -70.0), (4.0, -50.0)])
lane("Lane_ElevP", [(-24.0, ELEV_P_Y), (-14.0, ELEV_P_Y), (-9.5, -62.0)])
lane("Lane_ElevP_Fwd", [(-24.0, ELEV_P_Y), (-13.0, ELEV_P_Y), (-9.5, -50.0)])
lane("Lane_Street", [(4.0, y) for y in (-60.0, -38.0, -16.0, 6.0, 28.0, 50.0)])
for s, side, yc in ((1, "S", ELEV_S_Y), (-1, "P", ELEV_P_Y)):
    spot("Hangar_Spot_%s_1" % side, s * 8.0, yc, HANGAR_Z, yaw=270 if s > 0 else 90)
    spot("Hangar_Spot_%s_2" % side, 0.0, yc, HANGAR_Z)
    spot("Hangar_Spot_%s_3" % side, -s * 7.0, yc, HANGAR_Z)
    lane("Hangar_Lane_" + side, [(s * 8.0, yc), (s * ELEV_X0, yc)], z=HANGAR_Z)
k = 0
for y in (-99.0, -72.0, -40.0, -24.0, -8.0):
    for x in (-7.0, 7.0):
        k += 1
        spot("Hangar_Park_%d" % k, x, y, HANGAR_Z)
