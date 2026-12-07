# LHA island (spec 3.1-3.3, positions revised from ref4/ref8/ref9): faceted blocks, pilot house with window
# bands, PriFly booth, two leaning faceted stacks with black exhaust elbows, two masts (SPS-48G on the forward,
# SPS-49 / SPQ-9B / TACAN on the taller aft mast), upturned cone platforms, domes, platforms and rails.
import math
import numpy as np
import bpy
from mathutils import Vector
from lhalib import Part, empty, fine, rail, plate, round_rect, Z_FD, EMB_X, EMB_Y0, EMB_Y1, EMB_Z0, EMB_Z1, ISL_Y1 as WH_Y1

ROOT = bpy.data.objects["LHA"]


def chamf(x0, x1, y0, y1, cf=0.0, ca=0.0, cfs=None):
    """CCW plan rectangle with 45-degree chamfers cf on the forward corners and ca on the aft corners."""
    cfs = cf if cfs is None else cfs
    pts = []
    pts += [(x0 + ca, y0), (x1 - ca, y0)] if ca else [(x0, y0), (x1, y0)]
    if ca:
        pts += [(x1, y0 + ca)]
    pts += [(x1, y1 - cfs), (x1 - cfs, y1)] if cfs else [(x1, y1)]
    pts += [(x0 + cf, y1), (x0, y1 - cf)] if cf else [(x0, y1)]
    if ca:
        pts += [(x0, y0 + ca)]
    return pts


isl = Part("Island")
# low forward weapons house, main block, aft house, top level, pilot house
isl.prism(chamf(9.5, 17.5, 9.0, WH_Y1, cf=2.0), Z_FD - 0.05, 24.0, "M_Super")   # forward weapons house (ref9/ref7: ~33 m)
isl.prism(chamf(8.5, 17.5, -40.0, 9.0), Z_FD - 0.05, 28.5, "M_Super")
isl.prism(chamf(10.0, 17.5, -47.0, -39.9, ca=1.0), Z_FD - 0.05, 25.0, "M_Super")
isl.prism(chamf(9.5, 17.0, -40.0, -4.0), 28.45, 30.5, "M_Super")
isl.prism(chamf(8.5, 18.0, -4.0, 9.0, cf=1.5), 28.45, 33.5, "M_Super")
isl.prism(chamf(9.0, 17.5, -3.6, 8.6, cf=1.3), 33.45, 33.75, "M_Super")          # roof coaming
# PriFly booth: five-sided, standing proud of the port face at the aft corner, windows lean outward
pf = [(10.0, -39.0), (10.0, -32.0), (8.3, -32.6), (7.4, -34.2), (7.4, -36.8), (8.3, -38.4)]
isl.prism(pf, 28.45, 29.6, "M_Super")
isl.prism(pf, 31.0, 31.6, "M_Super")
fwd_open = [(x, y) for x, y in pf]
isl.box((8.9, -35.5, 30.3), (2.6, 6.0, 1.4), "M_Glass")
# starboard overhang platforms on raking brackets (Sponson_Island_S)
for z, y0, y1 in ((24.0, -40.0, 8.0), (28.0, -36.0, 6.0)):
    isl.box((19.0, (y0 + y1) / 2, z - 0.15), (3.0, y1 - y0, 0.3), "M_Super")
    for y in np.arange(y0 + 1.0, y1, 4.0):
        isl.rings([[(17.5, y - 0.06, z - 0.3), (20.4, y - 0.06, z - 0.3), (17.5, y - 0.06, z - 2.8)],
                   [(17.5, y + 0.06, z - 0.3), (20.4, y + 0.06, z - 0.3), (17.5, y + 0.06, z - 2.8)]], "M_Super")
# open bridge wings at Z 31.0
for x0, x1 in ((6.5, 8.55), (17.95, 20.0)):
    isl.box(((x0 + x1) / 2, 6.5, 30.85), (x1 - x0, 5.0, 0.3), "M_Super")
    isl.rings([[(x0 if x0 < 8 else x1, 4.0 + 0.0, 30.7), (8.5 if x0 < 8 else 18.0, 4.0, 30.7), (8.5 if x0 < 8 else 18.0, 4.0, 29.0)],
               [(x0 if x0 < 8 else x1, 9.0, 30.7), (8.5 if x0 < 8 else 18.0, 9.0, 30.7), (8.5 if x0 < 8 else 18.0, 9.0, 29.0)]], "M_Super")
# port-face walkway at the main block top
isl.box((8.0, -18.0, 28.35), (1.1, 44.0, 0.2), "M_Super")
isl.build(parent=ROOT)

# ---- pilot house windows (front 9 panes + chamfer panes + 6 per side) and the lower front band, as glass plates
gl = Part("Bridge_Glass")


def pane_row(p0, p1, n, z0, z1, normal, gap=0.2):
    p0 = Vector(p0); p1 = Vector(p1)
    L = (p1 - p0).length; d = (p1 - p0).normalized()
    w = (L - gap * (n + 1)) / n
    for k in range(n):
        a = p0 + d * (gap + k * (w + gap)); b = a + d * w
        q = [Vector((a.x, a.y, z0)), Vector((b.x, b.y, z0)), Vector((b.x, b.y, z1)), Vector((a.x, a.y, z1))]
        q = [v + Vector(normal) * 0.03 for v in q]
        gl.face(q, "M_Glass")


pane_row((10.0, 9.0, 0), (16.5, 9.0, 0), 9, 31.6, 32.9, (0, 1, 0))
pane_row((8.5, 7.5, 0), (10.0, 9.0, 0), 1, 31.6, 32.9, (-0.7, 0.7, 0))
pane_row((16.5, 9.0, 0), (18.0, 7.5, 0), 1, 31.6, 32.9, (0.7, 0.7, 0))
pane_row((8.5, -3.6, 0), (8.5, 7.3, 0), 6, 31.6, 32.9, (-1, 0, 0))
pane_row((18.0, 7.3, 0), (18.0, -3.6, 0), 6, 31.6, 32.9, (1, 0, 0))
gl.build(parent=ROOT, recalc=False)
# window brow
bw = Part("Bridge_Brow")
for (a, b) in (((8.2, 7.5), (10.0, 9.3)), ((10.0, 9.3), (16.5, 9.3)), ((16.5, 9.3), (18.3, 7.5)), ((8.2, -3.6), (8.2, 7.5)), ((18.3, 7.5), (18.3, -3.6))):
    bw.box(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, 33.05), (math.hypot(b[0] - a[0], b[1] - a[1]) + 0.1, 0.35, 0.12), "M_Super",
           yaw=-math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])))
bw.build(parent=ROOT)


# ---- stacks (spec 3.2): vertical lower trunk, cranked aft 25 deg and outboard 12 deg, widening; louvres; black elbows
def stack(name, y0, y1, z_emerge, z_crank, z_top, fwd_exh):
    p = Part(name)
    L = y1 - y0
    da = math.tan(math.radians(25)); do = math.tan(math.radians(12))
    rings = []
    for z, wid, sh_y, sh_x in ((z_emerge, 4.5, 0, 0), (z_crank, 4.5, 0, 0), (z_top, 6.0, -(z_top - z_crank) * da, (z_top - z_crank) * do)):
        x1 = 18.05 + sh_x; x0 = x1 - wid      # 5 cm proud of the island side (no coplanar faces)
        ya = y0 + sh_y; yb = y1 + sh_y - (z - z_emerge) * 0.12        # sloped forward face
        rings.append([(x0, ya, z), (x1, ya, z), (x1, yb, z), (x0, yb, z)])
    p.rings(rings, "M_Super")
    top = rings[-1]
    cx = sum(v[0] for v in top) / 4; cy = sum(v[1] for v in top) / 4
    # coaming and black grating well, two black exhaust elbows (rise 1.5 m, bend toward aft-outboard)
    p.prism(chamf(top[0][0] + 0.15, top[1][0] - 0.15, top[0][1] + 0.15, top[2][1] - 0.15), z_top - 0.05, z_top + 0.35, "M_Super")
    p.prism(chamf(top[0][0] + 0.4, top[1][0] - 0.4, top[0][1] + 0.4, top[2][1] - 0.4), z_top + 0.3, z_top + 0.4, "M_Deck")      # grey grating (critic r2: black hole from above)
    for dy in (-1.6, 1.6):
        c = Vector((cx, cy + dy, z_top + 0.3))
        p.cyl(c, c + Vector((0, 0, 1.3)), 0.45, "M_Exhaust", seg=16, cap0=False, cap1=False)
        pts = []
        for k in range(7):
            a = math.radians(70 * k / 6)
            r = 1.0
            pts.append(c + Vector((0.35 * (1 - math.cos(a)) * r, -0.94 * (1 - math.cos(a)) * r, 1.3 + math.sin(a) * r)))
        for a_, b_ in zip(pts[:-1], pts[1:]):
            p.cyl(a_, b_, 0.45, "M_Exhaust", seg=16, cap0=False, cap1=False)
        dd = (pts[-1] - pts[-2]).normalized()
        p.cyl(pts[-1] - dd * 0.25, pts[-1], 0.53, "M_Exhaust", seg=16)          # rolled rim
        p.cyl(pts[-1] - dd * 0.6, pts[-1] - dd * 0.55, 0.44, "M_Black", seg=16)  # sooty bore
        e = empty("Exhaust_GT_%d" % (fwd_exh + (0 if dy < 0 else 1)), pts[-1], ROOT)
        d = (pts[-1] - pts[-2]).normalized()
        e.rotation_mode = 'QUATERNION'; e.rotation_quaternion = d.to_track_quat('Z', 'Y')
    p.build(parent=ROOT)
    # louvre panels on the outboard face: a lower grid and an upper row
    lv = Part(name + "_Louvres")
    x_out = 18.05
    for zr in (z_emerge + 1.3, z_emerge + 2.9):          # on the outboard face, which leans out 12 deg above the crank
        zs = max(0.0, zr - z_crank)
        for k in range(3):
            y = y0 - zs * da + 1.6 + k * (L - 3.2 - zs * 0.12) / 2
            lv.box((x_out + zs * do + 0.02, y, zr), (0.06, 1.0, 1.4), "M_Louvre", roll=12)
    zz = z_top - 1.2
    sh_y = -(zz - z_crank) * da; sh_x = (zz - z_crank) * do
    for k in range(4):
        y = y0 + sh_y + 1.4 + k * (L - 2.8) / 3
        lv.box((18.05 + sh_x + 0.02, y, zz), (0.06, 1.0, 1.0), "M_Louvre", roll=12)
    lv.build(parent=ROOT)


stack("Stack_Fwd", -2.0, 7.0, 28.4, 29.0, 38.5, 1)
stack("Stack_Aft", -27.0, -15.0, 28.4, 29.0, 37.5, 3)

# ---- cone platforms (inverted ribbed cones on pedestals) with domes
cn = Part("Cones")
for (cx, cy, z0, z1, rb, rt, domes) in ((11.5, -8.5, 30.4, 34.4, 1.5, 3.5, ((-1.4, 0.0, 0.8), (1.6, -0.6, 0.8))),
                                         (13.5, -37.0, 30.4, 33.6, 1.4, 3.0, ((-1.2, 0.5, 0.7), (1.2, -0.5, 0.7)))):
    cn.lathe([(rb, z0), (rb, z1 - 1.6), (rt, z1 - 0.15), (rt, z1), (0.0, z1)], (cx, cy, 0), "M_Super", seg=32)
    for k in range(16):
        a = 2 * math.pi * k / 16
        ca, sa = math.cos(a), math.sin(a)
        cn.rings([[(cx + ca * rb, cy + sa * rb, z1 - 1.65), (cx + ca * (rt - 0.1), cy + sa * (rt - 0.1), z1 - 0.2), (cx + ca * rb, cy + sa * rb, z1 - 0.25)],
                  [(cx + ca * rb + sa * 0.05, cy + sa * rb - ca * 0.05, z1 - 1.65), (cx + ca * (rt - 0.1) + sa * 0.05, cy + sa * (rt - 0.1) - ca * 0.05, z1 - 0.2),
                   (cx + ca * rb + sa * 0.05, cy + sa * rb - ca * 0.05, z1 - 0.25)]], "M_Super")
    for dx, dy, r in domes:
        cn.cyl((cx + dx, cy + dy, z1), (cx + dx, cy + dy, z1 + 0.6), r * 0.7, "M_Fit", seg=16)
        cn.dome((cx + dx, cy + dy, z1 + 0.6), r, r * 1.05, "M_Radome", skirt=0.3, seg=28, rings=8)
cn.build(parent=ROOT)
cr = Part("Cone_Rails")
for (cx, cy, z1, rt) in ((11.5, -8.5, 34.4, 3.5), (13.5, -37.0, 33.6, 3.0)):
    rail(cr, [(cx + (rt - 0.1) * math.cos(2 * math.pi * k / 16), cy + (rt - 0.1) * math.sin(2 * math.pi * k / 16), z1) for k in range(17)], h=1.0, spacing=1.4)
fine(cr.build(parent=ROOT))


# ---- masts
def lattice_leg(part, a, b, r=0.12):
    part.cyl(a, b, r, "M_Super", seg=8)


mf = Part("Mast_Fwd")
MF = Vector((13.0, -11.5, 30.45)); MF_TOP = 43.0
mf.cyl(MF, Vector((MF.x, MF.y, MF_TOP)), 0.6, "M_Super", r1=0.45, seg=16)
for dx, dy in ((-2.2, -2.2), (2.2, -2.2), (-2.2, 2.2), (2.2, 2.2)):
    a = MF + Vector((dx, dy, 0)); b = Vector((MF.x + dx * 0.25, MF.y + dy * 0.25, MF_TOP - 1.0))
    lattice_leg(mf, a, b, 0.14)
    for z in (34.0, 38.5):
        t = (z - MF.z) / (MF_TOP - 1.0 - MF.z)
        p = a.lerp(b, t)
        mf.cyl(p, Vector((MF.x, MF.y, z)), 0.06, "M_Super", seg=6)
for z, hw in ((34.0, 2.4), (38.5, 1.9)):
    mf.prism(chamf(MF.x - hw, MF.x + hw, MF.y - hw, MF.y + hw, cf=0.5, ca=0.5), z - 0.15, z, "M_Super")
mf.box((MF.x, MF.y, 38.9), (9.0, 0.3, 0.25), "M_Super")                      # yardarm
mf.prism(chamf(MF.x - 2.5, MF.x + 2.5, MF.y - 2.5, MF.y + 2.5, cf=0.6, ca=0.6), MF_TOP - 0.3, MF_TOP, "M_Super")
mf.cyl((MF.x, MF.y, MF_TOP), (MF.x, MF.y, MF_TOP + 0.6), 0.9, "M_Fit", seg=20)  # turntable
mf.build(parent=ROOT)
mfr = Part("Mast_Fwd_Rails")
for z, hw in ((34.0, 2.3), (38.5, 1.8), (MF_TOP, 2.4)):
    rail(mfr, [(MF.x - hw, MF.y - hw, z), (MF.x + hw, MF.y - hw, z), (MF.x + hw, MF.y + hw, z), (MF.x - hw, MF.y + hw, z), (MF.x - hw, MF.y - hw, z)], h=1.0, spacing=1.2)
for s in (-1, 1):
    mfr.cyl((MF.x + s * 4.4, MF.y, 39.0), (MF.x + s * 4.4, MF.y, 40.8), 0.05, "M_Fit", r1=0.02, seg=5)
fine(mfr.build(parent=ROOT))

ma = Part("Mast_Aft")
MA = Vector((12.0, -31.0, 30.45)); MA_TOP = 53.0
for z0, z1, r0, r1 in ((MA.z, 42.5, 0.7, 0.55), (42.5, 48.5, 0.5, 0.4), (48.5, MA_TOP, 0.35, 0.25)):
    ma.cyl((MA.x, MA.y, z0), (MA.x, MA.y, z1), r0, "M_Super", r1=r1, seg=16)
for dx, dy in ((-2.0, 1.8), (2.0, 1.8), (0.0, -2.4)):
    lattice_leg(ma, MA + Vector((dx, dy, 0)), Vector((MA.x, MA.y, 40.0)), 0.18)
for z, hw, hl in ((37.0, 2.0, 2.4), (42.5, 2.6, 2.2), (48.5, 1.9, 1.6)):
    ma.prism(chamf(MA.x - hw, MA.x + hw, MA.y - hl, MA.y + hl, cf=0.5, ca=0.5), z - 0.15, z, "M_Super")
ma.box((MA.x, MA.y, 48.8), (12.0, 0.35, 0.3), "M_Super")                      # main yardarm
ma.box((MA.x, MA.y, 43.0), (7.0, 0.3, 0.25), "M_Super")
# SPS-49 bracket platform projecting aft
ma.prism(chamf(MA.x - 1.8, MA.x + 1.8, MA.y - 5.6, MA.y - 2.0, ca=0.5), 37.0, 37.25, "M_Super")
ma.cyl((MA.x, MA.y - 2.2, 37.0), (MA.x, MA.y - 4.6, 35.0), 0.12, "M_Super", seg=8)
# SPQ-9B bracket forward of the pole
ma.box((MA.x, MA.y + 1.5, 50.25), (1.4, 2.4, 0.25), "M_Super")
ma.build(parent=ROOT)
mar = Part("Mast_Aft_Rails")
for z, hw, hl in ((37.0, 1.9, 2.3), (42.5, 2.5, 2.1), (48.5, 1.8, 1.5)):
    rail(mar, [(MA.x - hw, MA.y - hl, z), (MA.x + hw, MA.y - hl, z), (MA.x + hw, MA.y + hl, z), (MA.x - hw, MA.y + hl, z), (MA.x - hw, MA.y - hl, z)], h=1.0, spacing=1.2)
for s in (-1, 1):
    for k in range(3):
        x = MA.x + s * (2.5 + 1.6 * k)
        mar.cyl((x, MA.y, 48.95), (x, MA.y, 51.0 - 0.3 * k), 0.045, "M_Fit", r1=0.015, seg=5)
    # signal halyards from the yardarm down to the island top
    mar.cyl((MA.x + s * 5.8, MA.y, 48.8), (MA.x + s * 3.5, MA.y + 9.0, 30.6), 0.012, "M_Metal", seg=3)
    mar.cyl((MA.x + s * 5.8, MA.y, 48.8), (MA.x + s * 3.0, MA.y - 7.0, 30.6), 0.012, "M_Metal", seg=3)
# TACAN on the masthead with lightning rod; flag gaff
mar.cyl((MA.x, MA.y, MA_TOP), (MA.x, MA.y, MA_TOP + 0.4), 0.5, "M_Fit", seg=16)
mar.lathe([(0.65, 0.0), (0.65, 1.4), (0.5, 1.6), (0.0, 1.62)], (MA.x, MA.y, MA_TOP + 0.4), "M_Radome", seg=24)
mar.cyl((MA.x, MA.y, MA_TOP + 2.0), (MA.x, MA.y, MA_TOP + 4.0), 0.04, "M_Metal", r1=0.015, seg=5)
mar.cyl((MA.x, MA.y - 0.5, 38.0), (MA.x, MA.y - 3.0, 39.2), 0.05, "M_Super", seg=5)
fine(mar.build(parent=ROOT))

# ---- island domes (SATCOM on the forward and aft houses, small domes on platforms, outrigger domes)
dm = Part("Island_Domes")


def dome_on_drum(c, r, drum_h=1.2, h=None):
    c = Vector(c)
    dm.cyl(c, c + Vector((0, 0, drum_h)), r * 0.62, "M_Fit", seg=20)
    dm.dome(c + Vector((0, 0, drum_h)), r, r * 1.0 if h is None else h, "M_Radome", skirt=r * 0.35, seg=32, rings=10)


dome_on_drum((13.2, 14.6, 24.0), 1.9)                     # Dome_SATCOM_Fwd: on the house roof just ahead of the bulkhead (ref7/ref9)
dome_on_drum((12.0, -44.0, 25.0), 1.8)                    # Dome_SATCOM_Aft_1
dome_on_drum((15.8, -43.5, 25.0), 1.6)                    # Dome_SATCOM_Aft_2
for c, r in (((10.3, -14.0, 30.5), 0.8), ((15.5, -14.0, 30.5), 0.8), ((9.2, -25.0, 28.5), 0.9), ((9.2, -5.0, 28.5), 0.9),
             ((10.0, -28.5, 30.5), 0.7), ((15.0, -33.5, 30.5), 0.7)):
    dome_on_drum(c, r, drum_h=0.6)
# tall necked radome outboard of the island just aft of the aft stack, on its own platform
dm.box((19.8, -30.0, 26.85), (3.0, 3.0, 0.3), "M_Super")
dm.lathe([(0.6, 27.0), (0.6, 28.0), (1.0, 28.6), (1.0, 30.2), (0.7, 30.9), (0.0, 31.2)], (19.8, -30.0, 0), "M_Radome", seg=28)
dm.rings([[(17.5, -31.2, 26.7), (21.2, -31.2, 26.7), (17.5, -31.2, 24.2)], [(17.5, -28.8, 26.7), (21.2, -28.8, 26.7), (17.5, -28.8, 24.2)]], "M_Super")
# outrigger dome on a strutted platform at the island's aft end
dm.box((20.6, -45.0, 22.35), (3.6, 3.6, 0.3), "M_Super")
for dy in (-1.3, 1.3):
    dm.cyl((17.6, -45.0 + dy, 19.6), (21.6, -45.0 + dy, 22.2), 0.1, "M_Super", seg=8)
dome_on_drum((20.6, -45.0, 22.5), 1.5, drum_h=0.5)
HALF_DECKS = ((10.9, 28.45), (15.9, 28.45))      # half-decks on the bulkhead below the bridge: centre X, deck top Z
for hx, hz in HALF_DECKS:
    dome_on_drum((hx, 9.85, hz), 0.75, drum_h=0.5)
dm.build(parent=ROOT)

# ---- island face detail (critic r1: blank slabs): port gallery at Z 24, flag-bridge window band, watertight
# doors at each level, lockers, vertical cable/pipe runs, roller-door recess on the forward house
dt = Part("Island_Details")
# (no window band: Takeru 2026-12-06, the real port face is plain except the number, emblem, doors and pipe runs)
def door(x, y, z, side):
    """Watertight door on a fore-aft wall (side -1 = port face, +1 = starboard face): frame, leaf, dogs."""
    dt.box((x + side * 0.03, y, z + 1.0), (0.06, 1.05, 2.0), "M_Fit")
    dt.box((x + side * 0.07, y, z + 0.98), (0.04, 0.82, 1.75), "M_FitDark")
    for dz in (0.5, 1.45):
        dt.box((x + side * 0.1, y + 0.33, z + dz), (0.04, 0.12, 0.05), "M_Metal")
for y in (-36.0, -28.0, -6.0, 8.0):     # none under the numeral (Y -24.5..-18.5) or the emblem (Takeru r4)
    door(8.5, y, Z_FD, -1)                                                    # flight-deck level, port face
for y in (-34.0, -14.0, 2.0):
    door(17.5, y, 24.0, 1)                                                    # starboard platforms
door(10.0, -44.0, Z_FD, -1)            # (the forward house has sliding doors now)
for y in (-31.0, -8.0, 1.0):                                                   # lockers / fire stations on the port face
    dt.box((8.3, y, Z_FD + 0.75), (0.4, 1.4, 1.5), "M_Super", bevel=0.05)
    dt.box((8.09, y, Z_FD + 1.2), (0.03, 0.5, 0.35), "M_Red")
for y in (-38.2, -4.6, 7.6):                                                  # vertical cable / pipe runs
    for dy in (0.0, 0.25):
        dt.cyl((8.45, y + dy, Z_FD), (8.45, y + dy, 28.45), 0.06, "M_Super", seg=6, cap0=False, cap1=False)
fine(dt.build(parent=ROOT))
# ---- forward weapons house (ref9/ref7, Takeru 2026-12-07): the RAM at the forward edge of the roof, a blast
# barrier just aft of it, then the ESSM; the SATCOM dome on the roof by the bulkhead. Two roll-up doors on the port
# face (openings cut in post.py) roll up into the house: deploy group "WpnHouseDoor" (ModelRig X_Roll, origin on
# the leaf's top edge, the rig shrinks it upward into the coil housing inside the head).
WH_DOORS = (27.3, 15.6)                          # opening centre Y (ref9 yellow-banded panels)
DW = 5.2                                         # opening width (2.6 m doubled, Takeru); openings 2.4 m high
WH_HEAD = 22.4                                   # clear opening top; coil housing above it inside the house
BX, BW = 12.3, 5.25                              # barrier centre X / width (7.0 m shortened by a quarter, Takeru)
bb = Part("WpnHouse_Barrier")
yb0 = 27.13                                      # barrier face: RAM (Y 30.9) 3.77 m forward, ESSM (Y 22.66) 4.47 m aft
bb.box((BX, yb0 + 0.05, 24.0 + 1.45), (BW, 0.1, 2.9), "M_Super")
for dx in (-2.4, -1.2, 0.0, 1.2, 2.4):                                         # stiffeners on the RAM side
    bb.box((BX + dx, yb0 + 0.235, 25.45), (0.12, 0.29, 2.86), "M_Super")
bb.box((BX, yb0 + 0.12, 26.96), (BW + 0.1, 0.3, 0.08), "M_Super")              # top flange
for dx in (-2.4, 2.4):                                                         # raking back stays to the roof
    bb.cyl((BX + dx, yb0 + 0.2, 26.2), (BX + dx, yb0 + 1.1, 24.02), 0.08, "M_Super", seg=8)
bb.build(parent=ROOT)
for k, yc in enumerate(WH_DOORS, 1):
    dr = Part("WpnHouse_Door_%d_Frame" % k)
    dr.box((9.45, yc, WH_HEAD + 0.08), (0.1, DW + 0.4, 0.16), "M_Fit")              # head frame
    for dy in (-(DW / 2 + 0.08), DW / 2 + 0.08):
        dr.box((9.45, yc + dy, 21.2), (0.1, 0.12, 2.4), "M_Fit")              # jambs
        dr.box((9.85, yc + (dy / abs(dy)) * (DW / 2 - 0.03), 21.2), (0.16, 0.06, 2.4), "M_Metal")    # guide channels inside the jambs
    dr.cyl((10.15, yc - DW / 2 + 0.005, 22.55), (10.15, yc + DW / 2 - 0.005, 22.55), 0.2, "M_Fit", seg=16)  # door coil in its pocket
    fine(dr.build(parent=ROOT))
    lf = Part("WpnHouseDoor_%d_Roll" % k)
    top = WH_HEAD - 0.05
    n = 8
    for j in range(n):                                                         # slats
        z1 = top - j * (top - Z_FD) / n; z0 = z1 - (top - Z_FD) / n + 0.015
        lf.box((9.85, yc, (z0 + z1) / 2), (0.06, DW - 0.14, z1 - z0), "M_Super", bevel=0.01)
    lf.box((9.81, yc, Z_FD + 0.16), (0.03, DW - 0.14, 0.3), "M_Yellow")              # kick band (ref9)
    for dy in (-DW / 4, DW / 4):
        lf.box((9.80, yc + dy, Z_FD + 0.42), (0.04, 0.4, 0.06), "M_Metal")     # lift handles
    lf.build(parent=ROOT, pivot=(9.85, yc, top))
# two half-decks on the bulkhead (main block forward face, Y 9) below the bridge, each with a small dome (ref7)
hd = Part("Island_HalfDecks")
for hx, hz in HALF_DECKS:
    r = 1.6
    pts = [(hx + r * math.cos(t), 9.0 + r * math.sin(t)) for t in np.linspace(0, math.pi, 17)]
    hd.prism(pts, hz - 0.25, hz, "M_Super")
    for dx in (-0.9, 0.9):                                                     # knee brackets to the bulkhead
        hd.rings([[(hx + dx - 0.06, 8.98, hz - 0.25), (hx + dx - 0.06, 10.3, hz - 0.25), (hx + dx - 0.06, 8.98, hz - 1.6)],
                  [(hx + dx + 0.06, 8.98, hz - 0.25), (hx + dx + 0.06, 10.3, hz - 0.25), (hx + dx + 0.06, 8.98, hz - 1.6)]], "M_Super")
hd.build(parent=ROOT)
# horizontal pipe runs on hangers along the port face, above the emblem and above the doors (ref10)
pr = Part("Island_PortPipes")
NUM_GAP = (-25.0, -18.0)        # lower run breaks around the hull numeral (IslandStation -21.5 in lha_markings.tres)
for z in (28.15, 22.55):
    spans = [(-40.0, 9.0)] if z > 28.0 else [(-40.0, NUM_GAP[0]), (NUM_GAP[1], 9.0)]
    for a, b in spans:
        pr.cyl((8.33, a, z), (8.33, b, z), 0.07, "M_Super", seg=8)
    for y in np.arange(-39.0, 9.0, 2.5):
        if any(a <= y <= b for a, b in spans):
            pr.box((8.42, y, z), (0.18, 0.08, 0.06), "M_Super")
fine(pr.build(parent=ROOT))
em = Part("Island_Emblem")
em.face([(EMB_X, EMB_Y1, EMB_Z0), (EMB_X, EMB_Y0, EMB_Z0), (EMB_X, EMB_Y0, EMB_Z1), (EMB_X, EMB_Y1, EMB_Z1)], "M_Emblem")
em.build(parent=ROOT)

# ---- island rails (house roofs, bridge wings, starboard platforms) and ladders
ir = Part("Island_Rails")
rail(ir, [(9.6, 9.1, 24.0), (9.6, WH_Y1 - 2.0, 24.0), (11.5, WH_Y1 - 0.1, 24.0), (15.5, WH_Y1 - 0.1, 24.0), (17.4, WH_Y1 - 2.0, 24.0), (17.4, 9.1, 24.0)])
for hx, hz in HALF_DECKS:
    rail(ir, [(hx + 1.5 * math.cos(t), 9.0 + 1.5 * math.sin(t), hz) for t in np.linspace(0.08, math.pi - 0.08, 9)])
rail(ir, [(10.1, -39.9, 25.0), (10.1, -46.0, 25.0), (11.0, -46.9, 25.0), (17.4, -46.9, 25.0), (17.4, -40.0, 25.0)])
for x0, x1 in ((6.5, 8.5), (18.0, 20.0)):
    xo = x0 + 0.05 if x0 < 8 else x1 - 0.05
    rail(ir, [(xo + (2.0 if x0 < 8 else -2.0), 4.05, 31.0), (xo, 4.05, 31.0), (xo, 8.95, 31.0), (xo + (2.0 if x0 < 8 else -2.0), 8.95, 31.0)])
for z, y0, y1 in ((24.0, -40.0, 8.0), (28.0, -36.0, 6.0)):
    rail(ir, [(17.6, y0, z), (20.45, y0, z), (20.45, y1, z), (17.6, y1, z)])
rail(ir, [(7.5, -40.0, 28.45), (7.5, 4.0, 28.45)])
rail(ir, [(9.55, -39.9, 30.5), (9.55, -4.1, 30.5)])
rail(ir, [(9.1, -3.5, 33.75), (17.4, -3.5, 33.75), (17.4, 8.4, 33.75)])
# (no inclined ladders on the port face: ref10 shows it plain)
fine(ir.build(parent=ROOT))
