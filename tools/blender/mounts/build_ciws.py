# Mk 15 Phalanx CIWS Block 1B, spec docs/specs/ciws_module_spec.md; refs docs/reference/mounts/ciws/.
# Module frame: origin = base centre on deck, +Y stowed heading (gun forward), trunnion axis X through (0, 0, 1.95).
# Radome, cradle, gun, drum and FLIR elevate; turntable and yoke columns train. MOUNT_Barrels spins about its local Y.
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, plate_uv, face_uv, bolt_ring, fillet, smooth_path

R = root()
TZ = 1.95
RR = 0.60                       # radome radius (critic 1: was 0.525, too slim vs the cradle)
XI, XO = 0.62, 1.02             # yoke column inner / outer face


def curved_plate(part, a0, a1, z0, z1, r, t, m, seg=8):
    """Closed door/panel shell on a vertical cylinder of radius r (angles from +Y toward +X, a0 < a1); the outer face is
    mapped 0..1 in m, the rest is paint. Wound outward by hand: build without normal recalculation."""
    P = lambda a, rr, z: (rr * math.sin(math.radians(a)), rr * math.cos(math.radians(a)), z)
    angs = [a0 + (a1 - a0) * k / seg for k in range(seg + 1)]
    for k in range(seg):
        aa, ab = angs[k], angs[k + 1]
        face_uv(part, [P(aa, r + t, z1), P(ab, r + t, z1), P(ab, r + t, z0), P(aa, r + t, z0)],
                [(1 - k / seg, 1), (1 - (k + 1) / seg, 1), (1 - (k + 1) / seg, 0), (1 - k / seg, 0)], m).smooth = True
        part.face([P(ab, r, z1), P(aa, r, z1), P(aa, r, z0), P(ab, r, z0)], "M_Paint")
        part.face([P(aa, r + t, z0), P(ab, r + t, z0), P(ab, r, z0), P(aa, r, z0)], "M_Paint")
        part.face([P(aa, r, z1), P(ab, r, z1), P(ab, r + t, z1), P(aa, r + t, z1)], "M_Paint")
    part.face([P(a0, r, z1), P(a0, r + t, z1), P(a0, r + t, z0), P(a0, r, z0)], "M_Paint")
    part.face([P(a1, r + t, z1), P(a1, r, z1), P(a1, r, z0), P(a1, r + t, z0)], "M_Paint")


def u_handle(part, p, out, up, w=0.16, d=0.06, r=0.011, m="M_Paint", bracket=False):
    """U-shaped grab handle standing d proud of a surface at p (out = surface normal, up = handle's long direction).
    bracket: the yoke step handles sit on a triangular gusset under the rung (ref1)."""
    p, out, up = Vector(p), Vector(out).normalized(), Vector(up).normalized()
    pts = [p - up * w / 2, p - up * w / 2 + out * d, p + up * w / 2 + out * d, p + up * w / 2]
    part.tube(smooth_path(pts, 3), r, m, seg=8)
    if bracket:
        side = out.cross(up).normalized()
        for sg in (-1, 1):
            q = p + up * sg * (w / 2 - 0.01)
            tri0 = [q + side * 0.05, q + side * 0.05 + out * d, q - side * 0.07]
            tri1 = [v + up * sg * -0.012 for v in tri0]
            part.rings([tri0, tri1], m)

# ------------------------------------------------------------------ foundation (fixed)
b = Part("MOUNT_Base")
b.lathe([(1.05, 0.0), (1.05, 0.04), (1.03, 0.05), (1.00, 0.05), (1.00, 0.12), (0.98, 0.15), (0.0, 0.15)], (0, 0, 0), "M_Paint", seg=64)
b.build(parent=R)
bb = Part("MOUNT_BaseBolts")
bolt_ring(bb, (0, 0, 0.05), (0, 0, 1), 1.02, 24, 0.016, 0.02)
fine(bb.build(parent=R))

# ------------------------------------------------------------------ train: turntable, yoke columns, saddle
t = Part("MOUNT_Train")
t.lathe([(0.975, 0.15), (0.975, 0.30), (0.95, 0.33), (0.85, 0.35), (0.0, 0.35)], (0, 0, 0), "M_Paint", seg=64)
# yoke column side profile (y, z): critic 1 -> deep faceted plates (about the radome's width fore-aft), broad chamfered
# foot, top falling aft (ref2)
prof = [(-0.82, 0.35), (0.82, 0.35), (0.84, 0.44), (0.62, 0.90), (0.60, 2.08), (0.50, 2.18), (0.05, 2.18), (-0.55, 1.62),
        (-0.60, 0.90), (-0.84, 0.44)]


def column(s):
    rings = []
    for x, ins in ((XI, 0.0), (XO - 0.04, 0.0), (XO, 0.04)):
        cy, cz = 0.0, 1.25
        ring = []
        for y, z in prof:
            yy = y + (cy - y) * ins / 0.80
            zz = z if z < 0.36 else z + (cz - z) * ins / 0.9
            xx = x + (0.10 * max(0.0, 0.62 - z) / 0.27 if x >= XO - 0.04 else 0.0)      # outer face splays out at the foot
            ring.append((s * xx, yy, zz))
        rings.append(ring)
    t.rings(rings, "M_Paint")
    # trunnion bearing cap, bolted
    t.lathe([(0.0, 0.0), (0.17, 0.0), (0.17, 0.025), (0.16, 0.032), (0.12, 0.032), (0.12, 0.08), (0.11, 0.09), (0.0, 0.09)],
            (s * XO, 0, TZ), "M_Paint", seg=40, yaw=90 * s, axis='Y')
    bolt_ring(t, (s * (XO + 0.032), 0, TZ), (s, 0, 0), 0.145, 10, 0.012, 0.015)
    # connector box on the outer face (ref2)
    t.box((s * (XO + 0.05), 0.42, 0.80), (0.10, 0.20, 0.16), "M_Paint", bevel=0.015)


for s in (-1, 1):
    column(s)
t.box((0, 0.0, 0.45), (1.24, 1.40, 0.20), "M_PaintDark", bevel=0.03, taper=(1.0, 0.85))      # saddle between the column feet
tob = t.build(parent=R, pivot=(0, 0, 0))

dr = Part("MOUNT_Doors")            # explicit winding (see build_ram.py)
for s in (-1, 1):
    for zc, h in ((1.02, 0.52), (1.58, 0.40)):
        plate_uv(dr, (s * (XO + 0.016), 0.10, zc), (0, s, 0), (0, 0, 1), 0.62, h, 0.032, "M_Door")
dr.build(parent=tob, pivot=(0, 0, 0), recalc=False)

tf = Part("MOUNT_TrainFittings")
for s in (-1, 1):
    for z in (1.05, 1.35, 1.65, 1.95):                             # step handles on gussets up the front edges (ref1)
        u_handle(tf, (s * 0.82, 0.60 + 0.005, z), (0, 1, 0), (1, 0, 0), w=0.24, d=0.10, r=0.022, bracket=True)
    for z in (1.05, 1.35):                                          # and the rear edges
        u_handle(tf, (s * 0.82, -0.60 - 0.005, z), (0, -1, 0), (1, 0, 0), w=0.24, d=0.10, r=0.022, bracket=True)
    for zc, h in ((1.02, 0.52), (1.58, 0.40)):                     # door dogs and hinges
        x = s * (XO + 0.04)
        tf.box((x, 0.38, zc), (0.02, 0.05, 0.06), "M_Paint", bevel=0.006)
        for dz in (-h / 3, h / 3):
            tf.cyl((x, -0.18, zc + dz - 0.04), (x, -0.18, zc + dz + 0.04), 0.012, "M_Paint", seg=8)
pl = Part("MOUNT_Placards")
plate_uv(pl, (-0.82, 0.452, 0.68), (-1, 0, 0), (0, -0.42, 0.907), 0.26, 0.20, 0.006, "M_Caution")   # port column foot (ref1)
fine(tf.build(parent=tob, pivot=(0, 0, 0)))
fine(pl.build(parent=tob, pivot=(0, 0, 0)))

# ------------------------------------------------------------------ elevating assembly (pivot on the trunnion)
e = Part("MOUNT_Elev")
# trunnion shafts into the columns
for s in (-1, 1):
    e.cyl((s * 0.50, 0, TZ), (s * XI, 0, TZ), 0.10, "M_PaintDark", seg=20)
# gun cradle: dark inner box, X-truss side frames (ref1), solid front with the barrel port, top deck under the radome
CW, CY0, CY1, CZ0, CZ1 = 0.50, -0.55, 0.55, 1.60, 2.30
e.box((0, 0, (CZ0 + CZ1) / 2), (2 * CW - 0.34, CY1 - CY0 - 0.04, CZ1 - CZ0 - 0.04), "M_PaintDark")     # inner box set deep behind the truss
for s in (-1, 1):
    x = s * (CW - 0.025)
    fr = [(CY0, CZ0), (CY1, CZ0), (CY1, CZ1), (CY0, CZ1)]
    for (y0, z0), (y1, z1) in zip(fr, fr[1:] + fr[:1]):                 # perimeter bars
        e.box((x, (y0 + y1) / 2, (z0 + z1) / 2), (0.05, abs(y1 - y0) + 0.06, abs(z1 - z0) + 0.06), "M_Paint")
    ym = (CY0 + CY1) / 2
    for (ya, za), (yb, zb) in (((CY0, CZ0), (CY1, CZ1)), ((CY0, CZ1), (CY1, CZ0))):   # X diagonals
        L = math.hypot(yb - ya, zb - za); ang = math.degrees(math.atan2(zb - za, yb - ya))
        e.box((x, (ya + yb) / 2, (za + zb) / 2), (0.05, L, 0.06), "M_Paint", pitch=ang)
    e.box((x, ym, (CZ0 + CZ1) / 2), (0.05, 0.06, CZ1 - CZ0), "M_Paint")
FY = CY1 + 0.015                                                                                         # front face: X-braced truss too (ref1)
for (x0, z0), (x1, z1) in (((-CW, CZ0), (CW, CZ0)), ((-CW, CZ1), (CW, CZ1)), ((-CW, CZ0), (-CW, CZ1)), ((CW, CZ0), (CW, CZ1))):
    e.box(((x0 + x1) / 2, FY, (z0 + z1) / 2), (abs(x1 - x0) + 0.06, 0.05, abs(z1 - z0) + 0.06), "M_Paint")
for (xa, za), (xb, zb) in (((-CW, CZ0), (CW, CZ1)), ((-CW, CZ1), (CW, CZ0))):
    L = math.hypot(xb - xa, zb - za); ang = math.degrees(math.atan2(zb - za, xb - xa))
    e.box(((xa + xb) / 2, FY, (za + zb) / 2), (L, 0.05, 0.06), "M_Paint", roll=-ang)
e.lathe([(0.0, 0.0), (0.20, 0.0), (0.20, 0.035), (0.185, 0.06), (0.13, 0.06), (0.13, 0.10), (0.0, 0.10)], (0, CY1 + 0.03, TZ), "M_PaintDark", seg=40, axis='Y')   # bearing ring
bolt_ring(e, (0, CY1 + 0.065, TZ), (0, 1, 0), 0.16, 10, 0.011, 0.012, m="M_PaintDark")
e.box((0, 0, CZ1 + 0.02), (2 * CW + 0.04, CY1 - CY0 + 0.06, 0.04), "M_Paint", bevel=0.01)          # deck plate
e.box((0, 0, CZ0 - 0.02), (2 * CW, CY1 - CY0, 0.04), "M_Paint")
# radome: riveted barrel on a bolted flange, joint band, smooth dome
e.lathe([(RR + 0.05, CZ1 + 0.04), (RR + 0.05, CZ1 + 0.09), (RR + 0.01, CZ1 + 0.10), (RR + 0.01, CZ1 + 0.10)], (0, 0, 0), "M_Paint", seg=48)
rv = Part("MOUNT_RadomeSkin")       # riveted cylinder, explicit UVs (u around, v up), wound by hand
SEG = 48; Z0, Z1 = CZ1 + 0.10, 3.50
for k in range(SEG):
    a0 = 2 * math.pi * k / SEG; a1 = 2 * math.pi * (k + 1) / SEG
    p = lambda a, z: (RR * math.sin(a), RR * math.cos(a), z)
    face_uv(rv, [p(a1, Z0), p(a0, Z0), p(a0, Z1), p(a1, Z1)], [((k + 1) / SEG * 2, 0), (k / SEG * 2, 0), (k / SEG * 2, 1), ((k + 1) / SEG * 2, 1)], "M_RivetCyl")
for f in rv.bm.faces:
    f.smooth = True
e.lathe([(RR + 0.012, 3.48), (RR + 0.012, 3.54), (RR, 3.55)], (0, 0, 0), "M_Paint", seg=48)              # joint band
prof_d = [(RR, 3.54), (RR, 4.15)]
for k in range(1, 13):
    a = (math.pi / 2) * k / 12
    prof_d.append((RR * math.cos(a) if k < 12 else 0.0, 4.15 + RR * math.sin(a)))
e.lathe(prof_d, (0, 0, 0), "M_Radome", seg=48)
# barrel doors and a bolted panel on the starboard side of the radome barrel (ref2)
cp = Part("MOUNT_RadomeDoors")
curved_plate(cp, 60, 98, 2.50, 3.38, RR + 0.001, 0.012, "M_Door", seg=6)
curved_plate(cp, 102, 140, 2.50, 3.38, RR + 0.001, 0.012, "M_Door", seg=6)
# ammo drum under the cradle, axis fore-aft, with bands; exit unit and feed chute up to the gun
DC = Vector((0, -0.05, 1.12))      # critic 2: fatter, deeper drum (r 0.455) nearly filling the yoke gap
drum = [(0.0, -0.45), (0.33, -0.45), (0.35, -0.43), (0.35, -0.30), (0.36, -0.29), (0.36, -0.26), (0.35, -0.25), (0.35, 0.25),
        (0.36, 0.26), (0.36, 0.29), (0.35, 0.30), (0.35, 0.43), (0.33, 0.45), (0.0, 0.45)]
drum = [(r * 1.3, h * 1.1) for r, h in drum]
drum[1] = (drum[1][0], drum[1][1]); drum.insert(1, (0.40, -0.495))   # rounded end-cap edge
drum.insert(-1, (0.40, 0.495))
e.lathe(drum, DC, "M_Paint", seg=48, axis='Y')
e.box(DC + Vector((0.08, 0.55, 0.16)), (0.34, 0.16, 0.40), "M_Paint", bevel=0.05, taper=(0.7, 0.8))     # exit unit / feed housing (faceted)
bolt_ring(e, DC + Vector((0.08, 0.63, 0.16)), (0, 1, 0), 0.07, 4, 0.016, 0.02, m="M_PaintDark", phase=0.0)
bolt_ring(e, DC + Vector((0, 0.495, 0)), (0, 1, 0), 0.34, 10, 0.014, 0.012, m="M_PaintDark")
# FLIR (critic 1: shaped housings, large upper lens over a smaller lower one set forward, bracket arm and brace, ref1)
FC = Vector((-0.90, 0.04, 2.86))
e.box((-0.70, 0.02, 2.70), (0.22, 0.12, 0.10), "M_Paint", bevel=0.02)                                    # bracket arm off the radome
e.box((-0.68, 0.02, 2.55), (0.20, 0.06, 0.05), "M_Paint", pitch=0, roll=-35)                             # diagonal brace
e.box((-0.86, 0.00, 2.60), (0.26, 0.30, 0.16), "M_Flir", bevel=0.04)                                     # electronics box
up = FC + Vector((0, 0, 0.13))
e.lathe([(0.0, -0.24), (0.10, -0.24), (0.15, -0.20), (0.17, -0.14), (0.17, 0.12), (0.185, 0.14), (0.185, 0.20), (0.17, 0.205),
         (0.0, 0.205)], up, "M_Flir", seg=32, axis='Y')                                                   # upper sensor: domed back, hood
e.lathe([(0.0, 0.0), (0.155, 0.0), (0.145, 0.03), (0.0, 0.03)], up + Vector((0, 0.175, 0)), "M_PaintDark", seg=32, axis='Y')   # bezel
e.cyl(up + Vector((0, 0.17, 0)), up + Vector((0, 0.19, 0)), 0.135, "M_Glass", seg=32, smooth=False)                        # lens
lo = FC + Vector((0.03, 0.10, -0.15))
e.lathe([(0.0, -0.20), (0.07, -0.20), (0.10, -0.16), (0.105, 0.10), (0.115, 0.12), (0.115, 0.17), (0.0, 0.17)], lo, "M_Flir", seg=28, axis='Y')
e.cyl(lo + Vector((0, 0.15, 0)), lo + Vector((0, 0.165, 0)), 0.09, "M_Glass", seg=28, smooth=False)
e.box(FC + Vector((0.17, 0.02, -0.01)), (0.06, 0.30, 0.42), "M_Flir", bevel=0.025)                       # gimbal side plate (inboard)
e.box(FC + Vector((-0.17, 0.02, -0.01)), (0.05, 0.26, 0.34), "M_Flir", bevel=0.02)                      # outboard plate
e.cyl(FC + Vector((-0.20, 0.02, -0.01)), FC + Vector((-0.23, 0.02, -0.01)), 0.07, "M_PaintDark", seg=20)  # gimbal motor cap
eob = e.build(parent=tob, pivot=(0, 0, TZ))
rv.build(parent=eob, pivot=(0, 0, TZ), recalc=False, weld=0.0005)   # weld: faces shared verts -> smooth, no facet stripes
cp.build(parent=eob, pivot=(0, 0, TZ), recalc=False, weld=0.0005)

ef = Part("MOUNT_ElevFittings")
for z in (2.50, 2.95, 3.38):                         # U-handles round the radome barrel, clear of the column faces
    for a in (25, 155, 205, 335):
        ar = math.radians(a)
        n = Vector((math.sin(ar), math.cos(ar), 0))
        u_handle(ef, n * RR + Vector((0, 0, z)), n, (0, 0, 1), w=0.14, d=0.05, r=0.009)
HR = RR + 0.045
hr = [(HR * math.sin(math.radians(a)), HR * math.cos(math.radians(a)), 3.61) for a in range(-150, 151, 15)]
ef.tube(hr, 0.007, "M_Paint", seg=6)                  # handrail wire on stand-offs at the joint band
for a in range(-150, 151, 30):
    ar = math.radians(a)
    ef.cyl((RR * math.sin(ar), RR * math.cos(ar), 3.61), ((HR + 0.005) * math.sin(ar), (HR + 0.005) * math.cos(ar), 3.61), 0.008, "M_Paint", seg=6)
# linked belt from the exit unit up into the cradle: brass rounds on dark links (ref1, the mount's colour accent)
belt = smooth_path([(0.05, 0.55, 1.42), (0.10, 0.67, 1.52), (0.12, 0.60, 1.64)], 8)
L = [0.0]
for p0, p1 in zip(belt[:-1], belt[1:]):
    L.append(L[-1] + (Vector(p1) - Vector(p0)).length)
k = 0
while k * 0.042 < L[-1]:
    d = k * 0.042
    i = max(j for j in range(len(L) - 1) if L[j] <= d)
    f = (d - L[i]) / max(L[i + 1] - L[i], 1e-6)
    c = Vector(belt[i]).lerp(Vector(belt[i + 1]), f)
    ef.cyl(c + Vector((-0.085, 0, 0)), c + Vector((0.075, 0, 0)), 0.015, "M_Brass", seg=10)
    ef.cyl(c + Vector((0.075, 0, 0)), c + Vector((0.095, 0, 0)), 0.010, "M_Brass", r1=0.004, seg=8)      # tip
    ef.cyl(c + Vector((-0.06, 0, 0)), c + Vector((-0.03, 0, 0)), 0.019, "M_PaintDark", seg=8)            # link
    ef.cyl(c + Vector((0.02, 0, 0)), c + Vector((0.05, 0, 0)), 0.019, "M_PaintDark", seg=8)
    k += 1
# FLIR cable
ef.tube(smooth_path([(-0.80, -0.14, 2.56), (-0.70, -0.30, 2.48), (-0.60, -0.26, 2.44)], 6), 0.012, "M_Rubber", seg=8)
fine(ef.build(parent=eob, pivot=(0, 0, TZ)))

# barrel cluster (spins about its own axis): six barrels, mid clamp, perforated muzzle restraint sleeve
bc = Part("MOUNT_Barrels")
BY0, BY1 = 0.60, 2.20
for k in range(6):
    a = 2 * math.pi * k / 6
    x, z = 0.055 * math.cos(a), TZ + 0.055 * math.sin(a)
    bc.cyl((x, BY0, z), (x, 1.50, z), 0.016, "M_Barrel", seg=10)
bc.cyl((0, BY0, TZ), (0, 0.72, TZ), 0.10, "M_Barrel", seg=24)                                            # rotor housing
for y in (0.95, 1.25):
    bc.cyl((0, y, TZ), (0, y + 0.04, TZ), 0.082, "M_Barrel", seg=24)                                    # clamps
bc.lathe([(0.0, 0.0), (0.10, 0.0), (0.10, 0.70), (0.095, 0.72), (0.08, 0.72), (0.08, 0.715), (0.0, 0.715)], (0, 1.48, TZ), "M_Brake", seg=32, axis='Y')
for k in range(6):                                                                                       # bores in the face
    a = 2 * math.pi * k / 6
    bc.cyl((0.055 * math.cos(a), 2.20, TZ + 0.055 * math.sin(a)), (0.055 * math.cos(a), 2.203, TZ + 0.055 * math.sin(a)), 0.014, "M_Glass", seg=10)
for ring in range(5):                                                                                    # perforations (dark ports)
    y = 1.60 + ring * 0.11
    for k in range(6):
        a = 2 * math.pi * (k + 0.5 * (ring % 2)) / 6
        bc.cyl((0.098 * math.cos(a), y, TZ + 0.098 * math.sin(a)), (0.103 * math.cos(a), y, TZ + 0.103 * math.sin(a)), 0.016, "M_PaintDark", seg=8)
bco = bc.build(parent=eob, pivot=(0, 0.60, TZ))
empty("MOUNT_Muzzle_01", (0, 2.22, TZ), eob)

R["limits"] = "[-150, 150, -25, 85]"
R["preview_h"] = 2.2
R["preview_d"] = 12.0
