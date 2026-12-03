# LCS 2 weapons, sensors, mast, deck fittings, emitters. Exec after build_hull.py / build_super.py
# in the same namespace (uses ST / interp from build_hull) with lcs2lib imported.
import math
from mathutils import Vector
from lcs2lib import Part, empty, clear, G, rot, xf, build_hinged

DARK = "M_FitDark"
BRONZE = "M_Bronze"
PAINT, DECK, BLACK, METAL, GLASS, DOME, WHITE, ORANGE, RED, NET, HAZARD, LOUVRE = (
    "M_Fit", "M_Deck", "M_Black", "M_Metal", "M_Glass", "M_Radome", "M_White", "M_Orange", "M_Red", "M_Net", "M_Hazard", "M_Louvre")

def deck_hb(z):
    return interp([(s[0], s[4]) for s in ST], z)[0]

def deck_y(z):
    return interp([(s[0], s[5]) for s in ST], z)[0]

root = empty("LCS2", (0, 0, 0))

# ---------------------------------------------------------------- Mk 110 57 mm
# Shape from Takeru's Mk 110 photo: round pedestal with a toothed training ring, a skirt band floating 0.4 m above the
# deck, then a truncated asymmetric wedge (steep front, small flat roof forward of centre, long rear slope, two-plane
# sides with a knuckle). A wide recessed slot in the front face with an arched gun shield; the fire-control director
# is a short drum inside the slot beside the barrel root.
GZ = -30.0   # forward-most mount, ~34 m aft of the stem (ref4)
gun = empty("Mk110", (0, 7.0, GZ), root)
p = Part("Mk110_Base")
p.cyl((0, 6.95, GZ), (0, 7.35, GZ), 1.0, PAINT, seg=28)                                  # pedestal, 2.0 m x 0.4 m
p.cyl((0, 6.965, GZ), (0, 7.07, GZ), 1.08, BLACK, seg=28)                                 # toothed training ring at the deck
for i in range(32):
    a = 2 * math.pi * i / 32
    p.box((1.1 * math.cos(a), 7.01, GZ + 1.1 * math.sin(a)), (0.05, 0.1, 0.09), BLACK, yaw=-math.degrees(a))
p.build(gun, (0, 7.0, GZ))

tr = Part("Mk110_Train")
O = Vector((0, 7.35, GZ))
def gring(y, pts):
    full = pts + [(-x, z) for x, z in reversed(pts[1:-1])]
    return [O + Vector((x, y, z)) for x, z in full]
sk = [(0, -2.0), (0.9, -2.0), (1.5, -1.35), (1.5, 1.6), (0, 1.6)]                         # skirt plan, 3.6 x 3.0 m
mid = [(0, -1.56), (0.7, -1.56), (1.2, -1.05), (1.05, 0.6), (0, 0.6)]                     # knuckle line
top = [(0, -1.2), (0.35, -1.2), (0.4, -1.1), (0.4, -0.2), (0, -0.2)]                      # flat roof, forward of centre
tr.loft_rings([gring(0.06, sk), gring(0.36, sk)], PAINT)                                   # skirt band, 0.3 m, overhangs the pedestal
tr.cyl(O + Vector((0, -0.02, 0)), O + Vector((0, 0.06, 0)), 0.98, BLACK, seg=24)         # training bearing / seal
# recessed slot: dark floor, grey side walls standing out of the front face, arched shield in the upper part
fy0, fz0, fy1, fz1 = 0.36, -2.0, 1.3, -1.56
fd = Vector((0, fy1 - fy0, fz1 - fz0)).normalized()
fn = Vector((0, -fd.z, fd.y))
def fpt(t, x, off):
    return O + Vector((x, fy0, fz0)) + fd * t + fn * off
L_ = (Vector((0, fy1 - fy0, fz1 - fz0))).length
fd2 = Vector((0, 2.06 - 1.3, -1.2 + 1.56)).normalized()
fn2 = Vector((0, -fd2.z, fd2.y))
def fpt2(t, x, off):
    return O + Vector((x, 1.3, -1.56)) + fd2 * t + fn2 * off
L2 = (Vector((0, 2.06 - 1.3, -1.2 + 1.56))).length
# slot lip (black band) and dark void below the barrel; the 0.75 m recess itself is cut in run_all.py
RT = O + Vector((0, 1.11, -1.649))                    # barrel root on the face plane (train frame)
FN = Vector((0, 0.468, -1.0)).normalized()             # face outward normal
def fp(x, yr, off):
    return RT + Vector((x, yr, yr * 0.468)) + FN * off
for x0, x1 in ((-0.405, -0.375), (0.375, 0.405)):
    tr.prism([fp(x0, 0.1, -0.01), fp(x1, 0.1, -0.01), fp(x1, 0.1, 0.02), fp(x0, 0.1, 0.02)],
             [fp(x0, 0.93, -0.01), fp(x1, 0.93, -0.01), fp(x1, 0.93, 0.02), fp(x0, 0.93, 0.02)], BLACK)
tr.box(RT + Vector((0, -0.3, 0.585)), (0.74, 0.62, 0.02), BLACK)                       # deep black below the barrel
tr.box(O + Vector((0, 0.95, 0.99)), (0.9, 1.0, 0.06), PAINT, pitch=-43)                  # access door on the rear slope
gtr = tr.build(gun, (0, 7.0, GZ))
cu = Part("Mk110_Cupola")                                                                  # wedge on its own, closed, so the slot can be cut cleanly
cu.loft_rings([gring(0.36, sk), gring(1.3, mid), gring(2.06, top)], PAINT)
cu.build(gtr, (0, 7.0, GZ))

el = Part("Mk110_Elev")
E = O + Vector((0, 1.11, -1.0))                                                           # exit about 0.75 m above the skirt
el.cyl(E + Vector((-0.3, 0, 0)), E + Vector((0.3, 0, 0)), 0.28, PAINT, seg=12)           # trunnion cradle
el.cyl(E, E + Vector((0, 0, -0.6)), 0.14, PAINT, seg=20)                                  # recoil jacket
R0 = E + Vector((0, 0, -0.649))                                                             # barrel root on the slot plane
el.cyl(R0 + Vector((0, 0, 0.6)), R0 + Vector((0, 0, 0.28)), 0.07, BLACK, seg=16)               # dark neck, 0.14 m
el.cyl(R0 + Vector((0, 0, 0.3)), E + Vector((0, 0, -1.1)), 0.1, PAINT, r1=0.075, seg=20)     # sleeve from inside the recess
el.cyl(R0 + Vector((0, 0, 0.32)), R0 + Vector((0, 0, 0.31)), 0.085, PAINT, seg=20)            # rounded end (shoulder)
# bronze elevation weather shield: convex cylinder face, R 1.05, axis athwartships at (y +0.5, z +1.432), filling
# the slot from y +0.12 to the top, recessed 0.1-0.4 m behind the face plane
# bronze elevation shield: a cylinder concentric with the trunnion (R 0.68 about E), so it slides over itself as the
# gun elevates instead of swinging through the cupola; it runs from just above the barrel round the top into the mount
def arc_pts(a0, a1, N=24):
    out = []
    for k in range(N + 1):
        ph = math.radians(a0 + (a1 - a0) * k / N)                                            # 0 = straight ahead, 90 = up
        n = Vector((0, math.sin(ph), -math.cos(ph)))
        out.append((E + n * 0.68, n))
    return out
def arc_slab(arc, x0, x1, t0, t1, m):
    el.loft_rings([[p + Vector((x0, 0, 0)) + n * t0, p + Vector((x1, 0, 0)) + n * t0,
                    p + Vector((x1, 0, 0)) + n * t1, p + Vector((x0, 0, 0)) + n * t1] for p, n in arc], m, smooth=True)
arc_slab(arc_pts(18, 175), -0.365, 0.365, -0.02, 0.0, BRONZE)
for sx_ in (-0.345, 0.345):
    arc_slab(arc_pts(19, 174), sx_ - 0.01, sx_ + 0.01, -0.005, 0.01, BLACK)                 # seal lines standing just proud
# drum: pale rounded pod, 0.32 m dia, sitting directly on the barrel root; short body, deep rounded face
DC = R0 + Vector((0, 0.27, 0))                                                             # pod stands in front of the bronze shield
rings = []
for zc, r in ((0.34, 0.12), (0.33, 0.15), (0.31, 0.16), (0.20, 0.16), (0.16, 0.152), (0.125, 0.13), (0.10, 0.095), (0.085, 0.05), (0.08, 0.0)):
    rr = max(r, 0.004)
    rings.append([DC + Vector((rr * math.cos(2 * math.pi * t / 24), rr * math.sin(2 * math.pi * t / 24), zc - 0.33)) for t in range(24)])
el.loft_rings(rings, PAINT, cap0=True, cap1=True, smooth=True)
el.box(R0 + Vector((0, 0.135, -0.05)), (0.16, 0.08, 0.22), DARK)                              # dark saddle between drum and cradle
# lower mechanism: dark, tucked flush under the barrel root
LB = R0 + Vector((0, -0.17, 0.12))
el.box(LB, (0.22, 0.15, 0.26), BLACK)
el.box(LB + Vector((0.08, -0.04, -0.14)), (0.05, 0.05, 0.04), DARK)
el.box(LB + Vector((-0.07, -0.02, -0.14)), (0.04, 0.08, 0.04), DARK)
el.cyl(E + Vector((0, 0, -1.1)), E + Vector((0, 0, -3.87)), 0.075, PAINT, r1=0.055, seg=20)   # barrel
el.cyl(E + Vector((0, 0, -3.87)), E + Vector((0, 0, -4.12)), 0.08, METAL, seg=20, cap1=False)  # muzzle collar, open end
mz = E + Vector((0, 0, -4.12))
ring_o = [mz + Vector((0.08 * math.cos(2 * math.pi * k / 20), 0.08 * math.sin(2 * math.pi * k / 20), 0)) for k in range(20)]
ring_i = [mz + Vector((0.03 * math.cos(2 * math.pi * k / 20), 0.03 * math.sin(2 * math.pi * k / 20), 0)) for k in range(20)]
el.loft_rings([ring_o, ring_i], METAL, cap0=False, cap1=False)                             # muzzle face with the bore opening
el.cyl(mz + Vector((0, 0, 0.6)), mz + Vector((0, 0, 0.3)), 0.03, BLACK, seg=20)           # 57 mm bore, recessed
gel = el.build(gtr, tuple(E))
empty("Mk110_Muzzle", tuple(E + Vector((0, 0, -4.12))), gel)

# ---------------------------------------------------------------- SSMM (Longbow Hellfire VLS)
# no raised platform: the foredeck is one level from the bow to the superstructure (Takeru, photos)
SZ, SY = -21.0, 7.0     # Hellfire VLS behind the gun, flush in the raised deck
ss = empty("SSMM", (0, SY, SZ), root)
sp = Part("SSMM_Box")
sp.box((0, SY + 0.0, SZ), (3.8, 0.1, 3.0), BLACK)                        # cell floor (dark pit)
for (cx, cz, sx_, sz_) in ((-1.85, 0, 0.1, 3.0), (1.85, 0, 0.1, 3.0), (0, -1.45, 3.6, 0.1), (0, 1.45, 3.6, 0.1)):
    sp.box((cx, SY + 0.17, SZ + cz), (sx_, 0.26, sz_), PAINT)               # raised coaming
for c in range(1, 6):
    sp.box(((c - 3) * 0.6, SY + 0.14, SZ), (0.04, 0.24, 2.8), BLACK)          # cell dividers
for r in range(1, 4):
    sp.box((0, SY + 0.14, SZ + (r - 2) * 0.7), (3.6, 0.22, 0.04), BLACK)   # lower than the crossing dividers: no shared faces
sp.box((0, SY + 0.1, SZ + 1.8), (1.4, 0.4, 0.6), PAINT)          # cable trunk aft
for sx in (-1, 1):
    for sz in (-1, 1):
        sp.cyl((sx * 1.85, SY + 0.3, SZ + sz * 1.1), (sx * 1.85, SY + 0.38, SZ + sz * 1.1), 0.04, METAL, seg=6)   # lifting eyes on the coaming
cells = []
for r in range(4):
    for c in range(6):
        x = (c - 2.5) * 0.6
        z = SZ + (r - 1.5) * 0.7
        sp.cyl((x, SY + 0.05, z), (x, SY + 0.16, z), 0.085, PAINT, seg=12)          # missile body top
        sp.dome((x, SY + 0.16, z), 0.085, WHITE, seg=12, rings=4, base_y=0.0)       # Hellfire seeker dome
        cells.append((x, SY + 0.35, z))
sp.build(ss, (0, SY, SZ))
for i, c in enumerate(cells):
    empty(f"SSMM_Cell_{i + 1:02d}", c, ss)
for nm, s in (("SSMM_Door_P", -1), ("SSMM_Door_S", 1)):
    d = Part(nm)
    d.box((s * 0.95, SY + 0.33, SZ), (1.88, 0.05, 2.96), PAINT)
    d.box((s * 0.95, SY + 0.37, SZ), (0.08, 0.04, 2.8), PAINT)                    # stiffener
    d.box((s * 0.5, SY + 0.37, SZ), (0.06, 0.03, 2.8), PAINT)
    d.cyl((s * 1.9, SY + 0.38, SZ - 1.4), (s * 1.9, SY + 0.38, SZ + 1.4), 0.04, METAL, seg=6)  # hinge pin (along Z)
    d.build(ss, (s * 1.9, SY + 0.38, SZ))

# ---------------------------------------------------------------- NSM quad launchers (trainable)
def nsm(side):
    nm = "NSM_" + ("S" if side > 0 else "P")
    piv = (side * 1.6, 7.0, -14.6 if side > 0 else -12.0)   # photo 1: forward rack (stbd) fires to port, aft rack (port) to starboard
    base = empty(nm, piv, root)
    ped = Part(nm + "_Pedestal")
    ped.cyl((piv[0], piv[1] - 0.05, piv[2]), (piv[0], piv[1] + 0.25, piv[2]), 0.9, PAINT, seg=16)
    ped.cyl((piv[0], piv[1] + 0.25, piv[2]), (piv[0], piv[1] + 0.33, piv[2]), 0.8, BLACK, seg=16)
    ped.build(base, piv)
    t = Part(nm + "_Rack")     # fixed: NSM launchers do not train
    yaw = -side * 80.0
    pitch = 22.0
    P0 = Vector(piv) + Vector((0, 0.33, 0))
    # A-frame cradle: base plate + two triangular trusses each side
    t.box(P0 + Vector((0, 0.15, 0)), (1.7, 0.3, 1.7), PAINT, chamfer=0.1)      # 0.3 m plinth
    R = rot(yaw, 0, 0)
    for sx in (-0.95, 0.95):
        a = P0 + R @ Vector((sx, 0.1, 1.2))
        b = P0 + R @ Vector((sx, 0.1, -1.4))
        cpt = P0 + R @ Vector((sx, 1.0 + 0.6, 0.9))   # rear upright top
        t.tube([a, cpt, b, a], 0.11, DARK, seg=4)                                 # plated A-frame legs
        t.tube([P0 + R @ Vector((sx, 0.3, 0.0)), P0 + R @ Vector((sx, 1.2, 0.3))], 0.08, DARK, seg=4)
    # 2 x 2 canister stack on a 25 deg cradle, centred over the pivot
    Rc = rot(yaw, pitch, 0)
    C0 = P0 + Vector((0, 1.6, 0))
    launch = []
    noses = []
    for i, (cx, cy) in enumerate(((-0.42, -0.42), (0.42, -0.42), (-0.42, 0.42), (0.42, 0.42))):
        cc = C0 + Rc @ Vector((cx, cy, 0))
        t.box(cc + Rc @ Vector((0, 0, 0.17)), (0.8, 0.8, 3.86), PAINT, yaw=yaw, pitch=pitch, chamfer=0.06)   # body; front 0.34 m is an open cell
        t.box(cc + Rc @ Vector((0, 0, -1.755)), (0.66, 0.66, 0.02), BLACK, yaw=yaw, pitch=pitch)         # dark cell back
        for wx, wy, sx_, sy_ in ((0.37, 0, 0.06, 0.8), (-0.37, 0, 0.06, 0.8), (0, 0.37, 0.68, 0.06), (0, -0.37, 0.68, 0.06)):
            t.box(cc + Rc @ Vector((wx, wy, -1.93)), (sx_, sy_, 0.34), PAINT, yaw=yaw, pitch=pitch)      # cell walls (rim)
            t.box(cc + Rc @ Vector((wx * 0.9, wy * 0.9, -1.93)), (sx_ * (0.4 if wx else 1) if wx else sx_ - 0.1, sy_ * (0.4 if wy else 1) if wy else sy_ - 0.1, 0.32), BLACK, yaw=yaw, pitch=pitch)   # dark lining
        noses.append((cc + Rc @ Vector((0, 0, -1.76)), cc + Rc @ Vector((0, 0, -2.04))))     # NSM nose: own object, hidden at launch     # NSM nose
        for bz in (-1.4, 0.0, 1.4):     # reinforcing bands
            t.box(cc + Rc @ Vector((0, 0, bz)), (0.86, 0.86, 0.1), PAINT, yaw=yaw, pitch=pitch, chamfer=0.07)
        t.box(cc + Rc @ Vector((0, 0, 2.12)), (0.68, 0.68, 0.04), BLACK, yaw=yaw, pitch=pitch)      # rear blast cover
        t.box(cc + Rc @ Vector((0.24, -0.24, 2.15)), (0.14, 0.14, 0.06), ORANGE, yaw=yaw, pitch=pitch)  # connector safety cap
        launch.append(cc + Rc @ Vector((0, 0, -2.15)))
    tr_ob = t.build(base, piv)   # fixed rack: NSM launchers do not train
    for i, (n0, n1) in enumerate(noses):
        rd_ = Part(f"{nm}_Round_{i + 1}")
        rd_.cyl(n0, n1, 0.27, WHITE, r1=0.04, seg=14)
        rd_.build(base, tuple(n0))
    for i, (cx, cy) in enumerate(((-0.42, -0.42), (0.42, -0.42), (-0.42, 0.42), (0.42, 0.42))):
        cc = C0 + Rc @ Vector((cx, cy, 0))
        hp = cc + Rc @ Vector((0, 0.4, -2.12))                     # hinge along the top edge of the cell mouth
        cv = Part(f"{nm}_Cover_{i + 1}")
        cv.box(hp + Rc @ Vector((0, -0.4, -0.02)), (0.8, 0.8, 0.04), DARK, yaw=yaw, pitch=pitch)
        cv.box(hp + Rc @ Vector((0, -0.4, -0.045)), (0.5, 0.5, 0.015), PAINT, yaw=yaw, pitch=pitch)   # stiffener plate
        build_hinged(cv, base, tuple(hp), Rc)
    for i, lp in enumerate(launch):
        empty(f"{nm}_{i + 1}", tuple(lp), tr_ob)

nsm(1)
nsm(-1)

# ---------------------------------------------------------------- SeaRAM on hangar roof aft
sr = empty("SeaRAM", (0, 15.5, 29.5), root)
p = Part("SeaRAM_Pedestal")
p.box((0, 15.65, 29.5), (2.4, 0.3, 2.4), PAINT, chamfer=0.3)
p.cyl((0, 15.8, 29.5), (0, 16.7, 29.5), 0.8, PAINT, seg=20)
p.build(sr, (0, 15.5, 29.5))
t = Part("SeaRAM_Train")
t.cyl((0, 16.7, 29.5), (0, 16.78, 29.5), 0.86, BLACK, seg=20)   # training bearing
t.cyl((0, 16.78, 29.5), (0, 17.0, 29.5), 0.9, PAINT, seg=20)
for sx in (-0.75, 0.75):
    t.box((sx, 17.7, 29.5), (0.22, 1.5, 1.0), PAINT, chamfer=0.08)          # yoke arms
    t.cyl((sx * 1.0, 18.1, 29.5), (sx * 1.25, 18.1, 29.5), 0.26, PAINT, seg=14)  # trunnion bearing housing
t.box((0, 17.4, 30.35), (1.2, 0.9, 0.6), PAINT, chamfer=0.1)               # electronics boxes on back
t.box((0, 17.25, 30.75), (0.9, 0.6, 0.25), LOUVRE)
str_ob = t.build(sr, (0, 15.5, 29.5))
ram_tubes = []
e = Part("SeaRAM_Elev")
A = Vector((0, 18.1, 29.5))
e.cyl(A + Vector((-0.65, 0, 0)), A + Vector((0.65, 0, 0)), 0.18, PAINT, seg=10)
for k in range(11):
    row = 0 if k < 4 else (1 if k < 8 else 2)
    col = [k, k - 4, k - 8][row]
    ncol = [4, 4, 3][row]
    x = (col - (ncol - 1) / 2) * 0.24
    y = 0.28 - row * 0.24
    ram_tubes.append((x, y))
e.cyl(A + Vector((0, 0.5, 0.1)), A + Vector((0, 1.6, 0.1)), 0.5, DOME, seg=20)   # radome body
e.dome(A + Vector((0, 1.6, 0.1)), 0.5, DOME, seg=20, rings=6)
e.box(A + Vector((-0.62, 0.9, -0.1)), (0.25, 0.3, 0.45), PAINT, chamfer=0.04)    # FLIR box
e.box(A + Vector((-0.62, 0.9, -0.33)), (0.18, 0.18, 0.02), GLASS)
for _sx in (-1, 1):                                      # two stiffening ribs along each side of the box
    for _ry in (0.35, -0.25):
        e.box(A + Vector((_sx * 0.556, _ry, -0.2)), (0.03, 0.05, 1.8), PAINT, chamfer=0.008)
import math as _math
for (_tx, _ty) in ram_tubes:                             # raised rim round every tube mouth (the cover sits inside it)
    _c = A + Vector((_tx, 0.05 + _ty, -1.2))
    _ring = [tuple(_c + Vector((0.112 * _math.cos(_math.tau * _i / 24), 0.112 * _math.sin(_math.tau * _i / 24), 0))) for _i in range(24)]
    e.tube(_ring + [_ring[0]], 0.007, PAINT, seg=6)
sre = e.build(str_ob, tuple(A))
# The 11-cell launcher box is built on its own, bored, then merged into SeaRAM_Elev (a boolean on the whole
# part would also "solve" the open radome dome against its cylinder and drop the cylinder).
bx = Part("SeaRAM_BoxTmp")
bx.box(A + Vector((0, 0.05, -0.2)), (1.1, 0.9, 2.0), PAINT, chamfer=0.08)
box_ob = bx.build(str_ob, tuple(A))
# Real tube bores: each of the 11 tubes is cut 0.5 m into the box front (boolean), so a fired cell is a dark hole
# with depth. The bore walls and back go black.
TUBE_R, TUBE_DEPTH = 0.1, 0.5
import bpy as _bpy, bmesh as _bmesh
from lcs2lib import mat as _mat
for k, (x, y) in enumerate(ram_tubes):
    c0 = G(A + Vector((x, 0.05 + y, -1.4)))
    c1 = G(A + Vector((x, 0.05 + y, -1.2 + TUBE_DEPTH)))
    _me = _bpy.data.meshes.new("ram_cut"); _b = _bmesh.new()
    _bmesh.ops.create_cone(_b, cap_ends=True, segments=16, radius1=TUBE_R, radius2=TUBE_R, depth=(c1 - c0).length)
    _bmesh.ops.rotate(_b, verts=_b.verts, cent=(0, 0, 0), matrix=__import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "X"))
    _bmesh.ops.translate(_b, verts=_b.verts, vec=(c0 + c1) / 2)
    _bmesh.ops.recalc_face_normals(_b, faces=_b.faces)
    _b.to_mesh(_me); _b.free()
    _co = _bpy.data.objects.new("ram_cut", _me); _bpy.context.scene.collection.objects.link(_co)
    _bpy.context.view_layer.update()
    _m = box_ob.modifiers.new("cut", 'BOOLEAN'); _m.operation = 'DIFFERENCE'; _m.solver = 'EXACT'; _m.object = _co
    _bpy.context.view_layer.objects.active = box_ob
    _bpy.ops.object.modifier_apply(modifier=_m.name)
    _bpy.data.objects.remove(_co, do_unlink=True); _bpy.data.meshes.remove(_me)
for _i, _mm in enumerate(box_ob.data.materials):           # the boolean can leave an empty slot from the cutter
    if _mm is None:
        box_ob.data.materials[_i] = _mat("M_Black")
if "M_Black" not in [m.name for m in box_ob.data.materials]:
    box_ob.data.materials.append(_mat("M_Black"))
_bi = [m.name for m in box_ob.data.materials].index("M_Black")
_face_y = -(A.z - 1.2)                                   # Blender y of the box front face
for _p in box_ob.data.polygons:
    _c = box_ob.matrix_world @ _p.center
    if _c.y < _face_y - 0.004 and _c.y > _face_y - TUBE_DEPTH - 0.01 and abs(_c.x) < 0.5 and 18.1 - 0.4 < _c.z < 18.1 + 0.5:
        if any((Vector((_c.x - tx, _c.z - (18.15 + ty))).length < TUBE_R + 0.004) for tx, ty in ram_tubes):
            _p.material_index = _bi
# merge the bored box into SeaRAM_Elev (same origin), remapping material slots by name
_names = [m.name for m in sre.data.materials]
for _mm in box_ob.data.materials:
    if _mm.name not in _names:
        sre.data.materials.append(_mm); _names.append(_mm.name)
_map = [_names.index(m.name) for m in box_ob.data.materials]
_bmj = _bmesh.new(); _bmj.from_mesh(sre.data); _n0 = len(_bmj.faces)
_bmj.from_mesh(box_ob.data); _bmj.faces.ensure_lookup_table()
for _f in _bmj.faces[_n0:]:
    _f.material_index = _map[_f.material_index]
_bmj.to_mesh(sre.data); _bmj.free()
_bpy.data.objects.remove(box_ob, do_unlink=True)
# The round in each tube: seeker dome and the first of the body, its own object so a fired cell can hide it.
for k, (x, y) in enumerate(ram_tubes):
    c = A + Vector((x, 0.05 + y, 0))
    rd_ = Part(f"SeaRAM_Round_{k + 1:02d}")
    prof = [(-0.80, 0.063), (-1.02, 0.063), (-1.06, 0.060), (-1.10, 0.052), (-1.13, 0.040), (-1.15, 0.022), (-1.158, 0.006)]
    for (z0, r0), (z1, r1) in zip(prof[:-1], prof[1:]):
        rd_.cyl(c + Vector((0, 0, z0)), c + Vector((0, 0, z1)), r0, WHITE, r1=r1, seg=14, cap0=z0 == prof[0][0], cap1=z1 == prof[-1][0])
    for sx in (-1, 1):                                    # the two forward antenna probes beside the dome
        rd_.cyl(c + Vector((sx * 0.05, 0, -1.04)), c + Vector((sx * 0.05, 0, -1.17)), 0.006, DARK, seg=6)
    rd_.build(sre, tuple(c + Vector((0, 0, -1.0))))
for k, (x, y) in enumerate(ram_tubes):
    hp = A + Vector((x, 0.05 + y + 0.105, -1.205))
    cv = Part(f"SeaRAM_Cover_{k + 1:02d}")
    cv.cyl(hp + Vector((0, -0.105, 0)), hp + Vector((0, -0.105, -0.02)), 0.105, WHITE, seg=28)
    build_hinged(cv, sre, tuple(hp), rot(0, 0, 0))
    empty(f"SeaRAM_{k + 1:02d}", tuple(A + Vector((x, 0.05 + y, -1.2))), sre)
empty("SeaRAM_Muzzle", tuple(A + Vector((0, 0.05, -1.25))), sre)

# ---------------------------------------------------------------- Mast upper, radars, radomes
mast = empty("Mast", (0, 16.5, 12), root)
lat = Part("Mast_Lattice")
top_y, plat_y = 22.0, 25.0
legs0 = [(-3.9, 15.45, 9.6), (3.9, 15.45, 9.6), (3.9, 15.45, 14.6), (-3.9, 15.45, 14.6)]
legs1 = [(-0.85, plat_y, 11.2), (0.85, plat_y, 11.2), (0.85, plat_y, 12.8), (-0.85, plat_y, 12.8)]
def lerp3(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
for a, b in zip(legs0, legs1):
    lat.tube([a, b], 0.2, PAINT, seg=8)
    lat.cyl((a[0], 15.4, a[2]), (a[0], 15.6, a[2]), 0.38, PAINT, seg=8)          # foot plates
for t in (0.75,):                                                                 # ring brace above the enclosed mast
    ring = [lerp3(a, b, t) for a, b in zip(legs0, legs1)]
    lat.tube(ring + [ring[0]], 0.09, PAINT, seg=6)
for i, j in ((0, 3), (1, 2)):                                                     # side X-bracing (port, starboard)
    a0, a1 = legs0[i], legs1[i]
    b0, b1 = legs0[j], legs1[j]
    lat.tube([lerp3(a0, a1, 0.42), lerp3(b0, b1, 0.75)], 0.06, PAINT, seg=6)
    lat.tube([lerp3(b0, b1, 0.42), lerp3(a0, a1, 0.75)], 0.06, PAINT, seg=6)
lat.box((0, plat_y + 0.06, 12), (2.3, 0.12, 2.3), DECK)                          # radar platform
for (x, z) in ((-1.15, 10.85), (1.15, 10.85), (1.15, 13.15), (-1.15, 13.15)):
    lat.tube([(x, plat_y, z), (x, plat_y + 0.9, z)], 0.025, PAINT, seg=4)
lat.tube([(-1.15, plat_y + 0.9, 10.85), (1.15, plat_y + 0.9, 10.85), (1.15, plat_y + 0.9, 13.15), (-1.15, plat_y + 0.9, 13.15), (-1.15, plat_y + 0.9, 10.85)], 0.025, PAINT, seg=4)
# yardarm across the forward legs below the platform, whips raked outboard in V pairs (ref5)
ya, yz = plat_y + 0.9, 13.4
for x in (-1.0, 1.0):
    lat.cyl((x, plat_y + 0.1, 13.1), (x, ya, yz), 0.07, PAINT, seg=6)          # yard posts
lat.tube([(-5.75, ya, yz), (5.75, ya, yz)], 0.09, PAINT, seg=6)
for s in (-1, 1):
    lat.tube([(s * 5.75, ya, yz), (s * 1.0, plat_y + 0.1, 13.1)], 0.05, PAINT, seg=4)        # yard brace
    for x, rake in ((s * 5.3, s * 1.5), (s * 3.6, s * 0.7)):
        lat.cyl((x, ya, yz), (x + rake, ya + 4.5, yz), 0.07, BLACK, r1=0.03, seg=6)     # raked whips
    lat.cyl((s * 4.4, ya, yz), (s * 4.4, ya - 0.5, yz), 0.06, BLACK, seg=5)      # signal lights / halyard blocks
# LOS / datalink radome forward on a bracket
# pole mast aft with stacked antennas, wind sensor and masthead light
lat.cyl((0, plat_y, 14.0), (0, 32.0, 14.0), 0.1, PAINT, r1=0.07, seg=8)
lat.box((0, 31.0, 14.0), (1.6, 0.08, 0.1), PAINT)                                 # pole-top crossbar
for x in (-0.75, 0.75):
    lat.cyl((x, 31.0, 14.0), (x, 32.2, 14.0), 0.04, BLACK, r1=0.02, seg=5)
lat.tube([(-0.85, 24.0, 12.8), (0, 25.2, 14.0), (0.85, 24.0, 12.8)], 0.05, PAINT, seg=4)
for y, r in ((29.2, 0.45), (30.0, 0.38), (30.7, 0.3)):                            # stacked disc antennas
    lat.cyl((0, y, 14.0), (0, y + 0.18, 14.0), r, WHITE, seg=16)
lat.box((0, 31.4, 14.0), (0.9, 0.06, 0.08), PAINT)
lat.cyl((0.45, 31.4, 14.0), (0.45, 31.6, 14.0), 0.06, BLACK, seg=6)
lat.cyl((0, 32.0, 14.0), (0, 32.25, 14.0), 0.07, WHITE, seg=8)
# halyards / stays from the yardarm ends down to the hangar roof aft corners (ref5)
for s in (-1, 1):
    lat.cyl((s * 5.75, ya, yz), (s * 9.6, 15.6, 30.5), 0.03, BLACK, seg=4, cap0=False, cap1=False)
# raked whips at the mast base
for x in (-2.4, 2.4):
    lat.cyl((x, 15.45, 15.5), (x * 1.2, 21.0, 18.0), 0.07, BLACK, r1=0.03, seg=6)
# ESM panels on the lower mast top
for (x, z, yw) in ((1.05, 12, 90), (-1.05, 12, -90), (0, 13.3, 180)):
    lat.box((x, 19.78, z), (0.6, 0.6, 0.18), PAINT, yaw=yw, chamfer=0.04)   # ESM panels standing on the enclosed mast top
lat.build(mast, (0, 16.5, 12))

def spinner(name, pos, parent, builder):
    piv = empty(name, pos, parent)
    pp = Part(name + "_Rot")
    builder(pp, Vector(pos))
    return pp.build(piv, pos)

sg_base = Part("SeaGiraffe_Base")
sg_base.cyl((0, plat_y + 0.14, 12), (0, plat_y + 0.45, 12), 0.3, PAINT, seg=12)
sg_base.build(mast, (0, plat_y, 12))
def sg(pp, P):      # Sea Giraffe antenna, turning inside its radome
    pp.cyl(P + Vector((0, 0.45, 0)), P + Vector((0, 0.52, 0)), 0.28, PAINT, seg=12)
    pp.box(P + Vector((0, 0.7, -0.05)), (1.4, 0.45, 0.16), PAINT, pitch=-15, chamfer=0.04)
spinner("SeaGiraffe", (0, plat_y, 12), mast, sg)
rdm = Part("SeaGiraffe_Radome")
rdm.cyl((0, plat_y + 0.12, 12), (0, plat_y + 1.0, 12), 1.0, DOME, seg=28, cap0=False, cap1=False)
rdm.dome((0, plat_y + 1.0, 12), 1.0, DOME, seg=28, rings=8, base_y=0.0)
rdm.cyl((0, plat_y + 1.95, 12), (0, plat_y + 2.2, 12), 0.25, PAINT, seg=12)
rdm.dome((0, plat_y + 2.2, 12), 0.5, DOME, seg=20, rings=6, base_y=0.0)          # smaller dome above
rdm.build(mast, (0, plat_y, 12))

def navbar(L):
    def f(pp, P):
        pp.cyl(P, P + Vector((0, 0.25, 0)), 0.18, PAINT, seg=10)
        pp.box(P + Vector((0, 0.38, 0)), (L, 0.25, 0.16), PAINT, chamfer=0.05)
        pp.box(P + Vector((0, 0.38, -0.085)), (L - 0.1, 0.16, 0.02), BLACK)
    return f
nf = Part("NavRadar_Fwd_Pedestal")
nf.box((0, 17.0, 5.5), (0.6, 1.0, 0.6), PAINT, chamfer=0.08)
nf.build(root, (0, 16.5, 5.5))
spinner("NavRadar_Fwd", (0, 17.5, 5.5), root, navbar(2.4))
nm_ = Part("NavRadar_Mast_Bracket")
nm_.box((0, 22.75, 10.35), (0.4, 0.15, 0.9), PAINT)
nm_.build(mast, (0, 22.75, 10.3))
spinner("NavRadar_Mast", (0, 22.85, 9.95), mast, navbar(1.8))

# EO ball: train + elev
eo = empty("EO_Ball", (0, 16.9, 3.6), root)
br = Part("EO_Ball_Bracket")
br.cyl((0, 16.45, 3.6), (0, 16.9, 3.6), 0.25, PAINT, seg=12)   # pedestal
br.build(root, (0, 16.9, 3.6))
t = Part("EO_Ball_Train")
t.cyl((0, 16.92, 3.6), (0, 17.05, 3.6), 0.22, PAINT, seg=10)
t.cyl((0, 16.88, 3.6), (0, 16.92, 3.6), 0.26, BLACK, seg=12)       # training bearing
for sx in (-0.33, 0.33):
    t.box((sx, 17.35, 3.6), (0.08, 0.6, 0.25), PAINT)
    t.cyl((sx * 0.85, 17.4, 3.6), (sx * 1.15, 17.4, 3.6), 0.07, METAL, seg=8)   # trunnion
eot = t.build(eo, (0, 16.9, 3.6))
e = Part("EO_Ball_Elev")
e.dome((0, 17.4, 3.6), 0.28, PAINT, seg=16, rings=8, base_y=-0.27)
e.box((0.0, 17.45, 3.33), (0.22, 0.16, 0.03), GLASS)
e.box((0.12, 17.32, 3.35), (0.12, 0.12, 0.03), GLASS)
e.build(eot, (0, 17.4, 3.6))

# radomes
rd = Part("Radomes")
for x in (-7.2, 7.2):
    rd.cyl((x, 15.45, 14.5), (x, 16.6, 14.5), 1.5, PAINT, seg=24)
    rd.cyl((x, 16.6, 14.5), (x, 16.65, 14.5), 1.7, PAINT, seg=24)
    rd.dome((x, 18.35, 14.5), 2.2, DOME, seg=32, rings=12, base_y=-1.7)
rd.cyl((4.5, 16.45, 6.5), (4.5, 16.95, 6.5), 0.55, PAINT, seg=16)
rd.dome((4.5, 17.25, 6.5), 0.7, DOME, seg=24, rings=8, base_y=-0.3)
rd.dome((0, 19.65, 11.0), 0.5, DOME, seg=20, rings=6, base_y=-0.15)
for x in (-7.5, 7.5):
    rd.cyl((x, 15.45, 27.5), (x, 15.9, 27.5), 0.32, PAINT, seg=12)
    rd.dome((x, 16.0, 27.5), 0.4, DOME, seg=16, rings=6, base_y=-0.1)
rd.build(root, (0, 0, 0))

# ---------------------------------------------------------------- deck fittings, rails, clutter
fit = Part("Deck_Fittings")
rail = Part("Rails")
def rail_run(pts, y0, h=1.0, spacing=1.8):
    """pts: list of (x, z) along the deck edge at deck height y0 (number or function of z)."""
    yy = (lambda z: y0) if not callable(y0) else y0
    seg = []
    for (x0, z0), (x1, z1) in zip(pts[:-1], pts[1:]):
        L = math.hypot(x1 - x0, z1 - z0)
        n = max(1, int(L / spacing))
        for k in range(n):
            t = k / n
            seg.append((x0 + (x1 - x0) * t, z0 + (z1 - z0) * t))
    seg.append(pts[-1])
    for x, z in seg:
        rail.cyl((x, yy(z), z), (x, yy(z) + h, z), 0.02, PAINT, seg=5, cap0=False)
    for hh in (h, h * 0.66, h * 0.33):
        rail.tube([(x, yy(z) + hh, z) for x, z in seg], 0.009, BLACK, seg=4)

def edge_run(z0, z1):
    zs = [z0 + k * 1.6 for k in range(int((z1 - z0) / 1.6) + 1)]
    if z1 - zs[-1] > 0.3:
        zs.append(z1)
    return zs
fz_a = edge_run(-61.0, -57.6)                # bow, ahead of the scupper gap
fz_b = edge_run(-56.4, 31.6)                 # scupper gap at -57.6..-56.4, then unbroken to the flight deck
for s in (1, -1):
    for fz in (fz_a, fz_b):
        rail_run([(s * (deck_hb(z) - 0.15), z) for z in fz], lambda z: deck_y(z))
    
    # hangar roof edge and side-deck outboard edge
    rail_run([(s * 10.0, 11.2), (s * 10.0, 31.0)], 15.5)
    # bridge wing
    rail_run([(s * 10.4, 4.5), (s * 12.4, 4.5), (s * 12.4, 10.0)], 13.0)
rail_run([(-10.0, 31.8), (10.0, 31.8)], 15.5)
# bridge wing decks
for s in (1, -1):
    fit.box((s * 11.45, 12.9, 7.25), (2.1, 0.2, 5.6), DECK)
    fit.box((s * 11.45, 12.4, 7.25), (1.6, 0.8, 0.3), PAINT, chamfer=0.1)
# bollards and capstan
for s in (1, -1):
    for z in (-50.0, -48.8, -41.0, -39.8):
        fit.cyl((s * (deck_hb(z) - 0.8), 6.97 if z > -45 else 7.07, z), (s * (deck_hb(z) - 0.8), 7.45, z), 0.16, METAL, seg=10)
        fit.cyl((s * (deck_hb(z) - 0.8), 7.45, z), (s * (deck_hb(z) - 0.8), 7.5, z), 0.22, METAL, seg=10)
    fit.box((s * (deck_hb(-49.4) - 0.8), 7.04, -49.4), (0.5, 0.08, 1.8), METAL)
# anchor windlass: wire-rope drum on two side frames, driven from below deck
for sx in (-0.75, 0.75):
    fit.box((sx, 7.45, -53.5), (0.12, 0.9, 1.1), PAINT, chamfer=0.04)
fit.cyl((-0.68, 7.6, -53.5), (0.68, 7.6, -53.5), 0.42, METAL, seg=18)          # drum
for sx in (-0.62, 0.62):
    fit.cyl((sx, 7.6, -53.5), (sx + 0.04 * (1 if sx > 0 else -1), 7.6, -53.5), 0.55, METAL, seg=18)   # drum flanges
fit.box((0, 7.12, -52.6), (1.0, 0.24, 0.6), BLACK, chamfer=0.05)                 # drive housing
# deck pipe (hawse) at the stem head and a chain stopper
fit.cyl((0, 6.95, -60.6), (0, 7.12, -60.6), 0.26, METAL, seg=14)
fit.cyl((0, 7.12, -60.6), (0, 7.15, -60.6), 0.18, BLACK, seg=14)
fit.box((0, 7.08, -59.3), (0.42, 0.16, 0.7), METAL, chamfer=0.03)                # stopper base
fit.box((0, 7.3, -59.3), (0.08, 0.3, 0.5), METAL)                                 # pelican hook bar
# chain swivel shot lying on deck from the deck pipe to the stopper, swivel, then wire rope to the drum
def link(c, along_z, vertical, size=0.32, r=0.035):
    pts = []
    for k in range(10):
        a = 2 * math.pi * k / 10
        u, v = 0.5 * size * math.cos(a) * 1.0, 0.28 * size * math.sin(a)
        if vertical:
            pts.append(Vector(c) + Vector((0, v, u)))
        else:
            pts.append(Vector(c) + Vector((v, 0, u)))
    fit.tube(pts + [pts[0]], r, METAL, seg=5)
zc = -60.35
for k in range(5):
    link((0, 7.2, zc), True, k % 2 == 0)
    zc += 0.26
fit.cyl((0, 7.2, -58.9), (0, 7.2, -58.55), 0.07, METAL, seg=8)                    # swivel body
fit.cyl((0, 7.2, -58.95), (0, 7.2, -58.9), 0.1, METAL, seg=8)
fit.cyl((0, 7.2, -58.55), (0, 7.24, -53.9), 0.022, BLACK, seg=5, cap0=False, cap1=False)   # wire rope to the drum
fit.box((0, 7.03, -56.5), (0.35, 0.06, 4.0), METAL)        # wire trough

# life-raft canisters on the side decks, decoy launchers, ventilators
for s in (1, -1):
    for k, z in enumerate((19.6, 21.0, 22.4, 23.8, 26.6, 28.0)):
        fit.cyl((s * 13.8, 9.55, z - 0.5), (s * 13.8, 9.55, z + 0.5), 0.36, WHITE, seg=12)
        fit.box((s * 13.8, 9.15, z), (0.9, 0.3, 1.1), PAINT)
    for z in (8.0, 20.0, 26.0):
        fit.box((s * 6.0, 15.85, z), (1.6, 0.7, 1.2), PAINT, chamfer=0.1)
        fit.box((s * 6.0 + s * 0.81, 15.8, z), (0.02, 0.45, 1.0), LOUVRE)
# hangar aft face: roller doors, hazard stripe, pillar, drainpipes, personnel doors
for nm_, (x0, x1) in (("Hangar_Door_P", (-9.5, -0.9)), ("Hangar_Door_S", (-0.1, 5.1))):
    dr = Part(nm_ + "_Roll")                     # origin on the top edge: the rig shrinks it upward into the roll box
    dr.box(((x0 + x1) / 2, 11.75, 31.85), (x1 - x0, 5.5, 0.08), LOUVRE)
    dr.build(root, ((x0 + x1) / 2, 14.5, 31.85))
    fit.box(((x0 + x1) / 2, 14.35, 31.6), (x1 - x0, 0.3, 0.45), PAINT)          # roll box in the head of the opening
fit.box((-0.5, 14.75, 32.02), (15.0, 0.5, 0.06), HAZARD)
for x in (-0.75, -0.25):
    fit.cyl((x, 9.0, 32.2), (x, 15.5, 32.2), 0.1, WHITE, seg=8)
for x in (7.5,):
    fit.box((x, 10.1, 32.04), (0.9, 2.0, 0.08), PAINT)
for s in (1, -1):
    for z in (12.0, 15.0, 26.0):
        fit.box((s * 11.6, 11.6, z), (0.06, 1.6, 2.2), LOUVRE, roll=s * 9)
    fit.box((s * 11.8, 10.3, 21.5), (0.06, 2.4, 1.2), DARK, roll=s * 9)        # watertight door
    fit.box((s * 15.7, 6.5, 38.0), (0.06, 4.0, 6.0), DARK, roll=-s * 2.5)       # mission-bay side door
for s in (1, -1):
    fit.box((s * 3.5, 11.3, 0.4), (2.4, 0.05, 1.6), DARK, pitch=-51)        # glacis access panels
# GT exhaust outlets on the hangar roof-edge chamfer (starboard/port), louvred
for s in (1, -1):
    c = Vector((s * 10.72, 14.75, 20.0))
    n = Vector((s * 1.0, 0.75, 0)).normalized()
    u = Vector((0, 0, 1))
    w = n.cross(u).normalized()
    corners = [c + u * 1.1 * a + w * 0.7 * b for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    inner = [q - n * 0.6 for q in corners]
    fit.prism(inner, [q + n * 0.02 for q in corners], BLACK, cap=False)
    fit.face(inner if s > 0 else list(reversed(inner)), BLACK)
    for k in range(6):
        zz = -0.9 + k * 0.36
        fit.box(tuple(c + u * zz + n * 0.0), (0.06, 1.25, 0.06), LOUVRE, yaw=0)
# diesel/generator louvres on the hull sides above the knuckle
for s in (1, -1):
    for z in (30.0, 44.0):
        fit.box((s * 15.69, 6.2, z), (0.06, 1.0, 1.6), LOUVRE, roll=-s * 2.5)
# waterjet nozzles on the centre-hull transom
for x in (-4.0, -1.5, 1.5, 4.0):
    fit.cyl((x, -0.6, 63.5), (x, -0.6, 64.1), 0.55, BLACK, seg=16)
    fit.cyl((x, -0.6, 64.1), (x, -0.6, 64.12), 0.38, METAL, seg=16)
# transom detail: stern door, access doors, panel frames, mooring fairleads
fit.box((0, 6.0, 63.76), (7.0, 3.6, 0.08), LOUVRE)
for x in (-11.0, 11.0):
    fit.box((x, 6.3, 63.76), (1.0, 2.0, 0.08), PAINT)
    fit.box((x, 4.4, 63.78), (0.8, 0.5, 0.12), BLACK)
for x in (-7.0, 7.0):
    fit.box((x, 6.6, 63.75), (3.0, 2.2, 0.05), PAINT)
# flight deck safety nets on frames, all round the three open sides
def net_edge(a, b, outward):
    a, b, o = Vector(a), Vector(b), Vector(outward)
    a2, b2 = a + o * 1.2 + Vector((0, 0.2, 0)), b + o * 1.2 + Vector((0, 0.2, 0))
    fit.face([a, b, b2, a2], NET)
    L = (b - a).length
    n = max(1, int(L / 3.0))
    for k in range(n + 1):
        q = a + (b - a) * (k / n)
        fit.cyl(q, q + o * 1.2 + Vector((0, 0.2, 0)), 0.03, PAINT, seg=4, cap0=False, cap1=False)
    fit.tube([a2, b2], 0.03, PAINT, seg=4)
net_edge((15.8, 8.95, 33.0), (15.8, 8.95, 63.4), (1, 0, 0))
net_edge((-15.8, 8.95, 63.4), (-15.8, 8.95, 33.0), (-1, 0, 0))
net_edge((15.5, 8.95, 63.7), (-15.5, 8.95, 63.7), (0, 0, 1))
fit.build(root, (0, 0, 0))
rail.build(root, (0, 0, 0))

# ---------------------------------------------------------------- non-skid panels (photos: foredeck strip from the
# gun area to the superstructure, and the aft hangar roof; the painted shoulders, bridge roof and side decks have none)
ns = Part("NonSkid")
keep_out = [((-1.6, 1.6), (-31.6, -28.4)), ((-2.0, 2.0), (-22.6, -19.4)), ((5.0, 7.0), (7.3, 8.7)), ((5.0, 7.0), (19.3, 20.7)), ((5.0, 7.0), (25.3, 26.7)),
            ((-7.0, -5.0), (7.3, 8.7)), ((-7.0, -5.0), (19.3, 20.7)), ((-7.0, -5.0), (25.3, 26.7)), ((-1.3, 1.3), (28.2, 30.8)), ((-0.8, 0.8), (14.9, 16.6)), ((7.0, 8.0), (27.0, 28.0)), ((-8.0, -7.0), (27.0, 28.0))]
def free(x0, x1, z0, z1):
    for (a0, a1), (b0, b1) in keep_out:
        if x0 < a1 and x1 > a0 and z0 < b1 and z1 > b0:
            return False
    return True
def panels(z0, z1, half, y, pw=1.0, pl=1.5, gap=0.12):
    z = z0
    while z + pl <= z1:
        hw = half(z, z + pl)
        n = int((2 * hw + gap) // (pw + gap))
        if n >= 1:
            x = -(n * (pw + gap) - gap) / 2
            for k in range(n):
                if free(x, x + pw, z, z + pl):
                    ns.box((x + pw / 2, y + 0.012, z + pl / 2), (pw, 0.024, pl), DECK)
                x += pw + gap
        z += pl + gap
panels(-38.0, -3.2, lambda a, b: min(deck_hb(a), deck_hb(b), 6.2) - 0.45, 7.0)
panels(16.8, 31.0, lambda a, b: 8.8, 15.5)
ns.box((-1.9, 9.012, 22.3), (15.4, 0.024, 17.8), DECK)          # hangar bay floor
for z in [14.0 + 2.0 * k for k in range(9)]:
    ns.box((-9.7, 11.75, z), (0.2, 5.5, 0.25), PAINT)                   # wall frames
    ns.box((5.9, 11.75, z), (0.2, 5.5, 0.25), PAINT)
    ns.box((-1.9, 14.5, z), (15.6, 0.2, 0.25), PAINT)                   # deck beams
for x in (-6.0, 2.0):
    ns.box((x, 14.35, 22.0), (0.3, 0.1, 15.0), WHITE)                   # light fittings
ns.build(root, (0, 0, 0))

# ---------------------------------------------------------------- chaff launchers on the bridge-wing sponsons
def chaff(side):
    nm = "Chaff_" + ("S" if side > 0 else "P")
    base_c = Vector((side * 13.4, 9.0, 12.6))          # side-deck platform at the shoulder, below and aft of the bridge
    holder = empty(nm, tuple(base_c), root)
    cp = Part(nm + "_Launcher")
    for dx in (-0.35, 0.35):                            # dark open frame, 0.3 m high
        for dz in (-0.45, 0.45):
            cp.box(base_c + Vector((dx, 0.15, dz)), (0.08, 0.3, 0.08), DARK)
    cp.box(base_c + Vector((0, 0.32, 0)), (0.8, 0.05, 1.0), DARK)
    k = 0
    for bank, elev in ((0, 45.0), (1, 60.0)):
        for j in range(3):
            zoff = -0.17 + 0.17 * j
            root_p = base_c + Vector((side * (-0.2 + 0.35 * bank), 0.42 + 0.3 * bank, zoff))
            d = Vector((side * math.cos(math.radians(elev)), math.sin(math.radians(elev)), 0))
            mouth = root_p + d * 1.2
            cp.cyl(root_p, mouth, 0.08, PAINT, seg=12, cap1=False)                         # straight tube, open mouth
            cp.cyl(root_p + d * 0.02, mouth - d * 0.01, 0.065, BLACK, seg=12)              # dark bore
            ax = d.orthogonal().normalized(); bx = d.cross(ax).normalized()
            ro = [mouth + (ax * math.cos(2 * math.pi * t / 12) + bx * math.sin(2 * math.pi * t / 12)) * 0.08 for t in range(12)]
            ri = [mouth + (ax * math.cos(2 * math.pi * t / 12) + bx * math.sin(2 * math.pi * t / 12)) * 0.065 for t in range(12)]
            cp.loft_rings([ro, ri], PAINT, cap0=False, cap1=False)                          # muzzle face, bore open
            cp.box(root_p - Vector((0, 0.06, 0)), (0.16, 0.16, 0.16), DARK)                 # breech mount on the frame
            if bank == 1:
                cp.box(root_p - Vector((0, 0.24, 0)), (0.08, 0.3, 0.08), DARK)              # riser for the upper bank
            k += 1
            rd_ = Part(f"{nm}_Round_{k}")
            rd_.cyl(mouth - d * 0.4, mouth - d * 0.08, 0.06, LOUVRE, seg=10)
            rd_.build(holder, tuple(mouth - d * 0.08))
            empty(f"{nm}_Muzzle_{k}", tuple(mouth), holder)
    cp.build(holder, tuple(base_c))
chaff(1)
chaff(-1)

# ---------------------------------------------------------------- RHIB in its starboard recess
rh = Part("RHIB")
c = Vector((14.95, 7.65, 22.0))   # RHIB sits in a recess cut into the starboard side (run_all.py)
for s in (-1, 1):
    rh.cyl(c + Vector((s * 0.85, 0.3, -3.2)), c + Vector((s * 0.85, 0.3, 3.0)), 0.3, BLACK, seg=10)
rh.box(c + Vector((0, 0.05, 0)), (1.5, 0.6, 6.4), WHITE, chamfer=0.3)
rh.box(c + Vector((0, 0.8, 0.6)), (1.0, 0.9, 1.0), PAINT, chamfer=0.15)
rh.build(root, (0, 0, 0))


# ---------------------------------------------------------------- stem anchor (Navy stockless) housed at the stem head
an = Part("Anchor")
d = Vector((0, 0.84, 0.54)).normalized()          # shank axis: up and aft along the raked stem
crown = Vector((0, 6.35, -63.55))
top = crown + d * 0.9          # shank runs on into the hawse pipe
an.box(tuple(crown + d * 0.6), (0.16, 1.2, 0.13), DARK, pitch=-math.degrees(math.atan2(d.z, d.y)) * -1, chamfer=0.03)
an.box(tuple(crown), (0.95, 0.32, 0.42), DARK, chamfer=0.08)                       # crown / head
for s in (-1, 1):                                                                    # flukes hugging the stem
    base = crown + Vector((s * 0.38, 0.1, 0.05))
    tip = base + Vector((s * 0.12, 0.55, 0.4))
    an.prism([base + Vector((0, 0, -0.22)), base + Vector((0, 0, 0.22)), tip, tip + Vector((0, 0.05, -0.12))],
             [q + Vector((s * 0.08, 0, 0)) for q in (base + Vector((0, 0, -0.22)), base + Vector((0, 0, 0.22)), tip, tip + Vector((0, 0.05, -0.12)))], DARK)
an.build(root, (0, 0, 0))
# pocket recess behind the anchor and the hawse lip at the stem head
fit2 = Part("Anchor_Pocket")
fit2.box((0, 6.5, -63.05), (0.62, 0.9, 0.55), BLACK, pitch=-28)       # hawse pocket
fit2.cyl((0, 6.55, -63.0), (0, 7.05, -62.2), 0.3, PAINT, seg=12, cap0=False)      # rounded hawse lip / pipe
fit2.build(root, (0, 0, 0))

# ---------------------------------------------------------------- emitters
EM = [
    ("Exhaust_GT_S", (11.2, 14.6, 20.0)), ("Exhaust_GT_P", (-11.2, 14.6, 20.0)),
    ("Exhaust_Diesel_S", (15.75, 6.2, 30.0)), ("Exhaust_Diesel_P", (-15.75, 6.2, 30.0)),
    ("Exhaust_Gen_S", (15.75, 6.2, 44.0)), ("Exhaust_Gen_P", (-15.75, 6.2, 44.0)),
    ("Jet_1", (-4.0, -0.6, 64.1)), ("Jet_2", (-1.5, -0.6, 64.1)), ("Jet_3", (1.5, -0.6, 64.1)), ("Jet_4", (4.0, -0.6, 64.1)),
]
for n, pos in EM:
    empty(n, pos, root)
print("fittings ok")
