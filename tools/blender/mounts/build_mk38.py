# Mk 38 Mod 2 25 mm gun (M242 on the Typhoon mount, Toplite EO head), spec docs/specs/mount_modules_spec.md section 3;
# refs docs/reference/mounts/mk38/. Module frame: origin = flange centre on deck, +Y stowed heading,
# trunnion axis X through (0, 0.10, 1.30).
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, plate_uv, face_uv, bolt_ring, fillet, smooth_path

R = root()
TY, TZ = 0.10, 1.30

# ------------------------------------------------------------------ fixed pedestal: flange, finned drum, side boxes
b = Part("MOUNT_Base")
b.lathe([(0.575, 0.0), (0.575, 0.04), (0.47, 0.045), (0.46, 0.06), (0.46, 0.30), (0.475, 0.31), (0.475, 0.35), (0.46, 0.36),
         (0.46, 0.58), (0.0, 0.58)], (0, 0, 0), "M_Paint", seg=48)
for k in range(12):                                   # triangular gusset fins up the drum
    a = 2 * math.pi * (k + 0.5) / 12
    c, s = math.cos(a), math.sin(a)
    tri0 = [(0.455 * c, 0.455 * s, 0.04), (0.57 * c, 0.57 * s, 0.04), (0.455 * c, 0.455 * s, 0.17)]
    n = Vector((-s, c, 0)) * 0.006
    b.rings([[tuple(Vector(p) - n) for p in tri0], [tuple(Vector(p) + n) for p in tri0]], "M_Paint")
# junction box with two round connectors (front-port) and a rectangular box (starboard)
b.box((-0.30, 0.39, 0.30), (0.24, 0.10, 0.30), "M_Paint", yaw=-38, bevel=0.02)
for dz in (0.24, 0.36):
    b.cyl((-0.32, 0.43, dz), (-0.34, 0.46, dz), 0.035, "M_PaintDark", seg=12)
b.box((0.50, -0.05, 0.42), (0.10, 0.34, 0.20), "M_Paint", bevel=0.02)
b.build(parent=R)

# ------------------------------------------------------------------ train: platter, faceted cradle housing, sensor arm
t = Part("MOUNT_Train")
t.lathe([(0.47, 0.58), (0.60, 0.60), (0.60, 0.68), (0.57, 0.70), (0.0, 0.70)], (0, 0, 0), "M_Paint", seg=48)

def cheek(s):
    """Welded-plate cheek: side profile (y, z) lofted across x from the slot (0.18) to the outer face (0.40, inset 0.07
    above Z 1.1 so the upper panels slope in). s = +1 starboard, -1 port."""
    prof = [(-0.50, 0.70), (0.45, 0.70), (0.45, 0.98), (0.30, 1.22), (0.22, 1.47), (-0.30, 1.47), (-0.50, 1.20)]
    rings = []
    for x, ins in ((0.18, 0.0), (0.41, 0.0), (0.45, 0.04)):     # outer ring set in: chamfered outer edges
        cen_y, cen_z = -0.02, 1.05
        ring = []
        for y, z in prof:
            xx = x - (0.06 if z > 1.1 and x > 0.3 else 0.0)     # upper panels slope in (ref1)
            yy = y + (cen_y - y) * ins / 0.5; zz = z + (cen_z - z) * ins / 0.4
            ring.append((s * xx, yy, zz if z > 0.71 else z))
        rings.append(ring)
    t.rings(rings, "M_Paint")
    # sloped lower front facet carrying the instruction plates (ref1), a weld bead along its top
    t.rings([[(s * 0.20, 0.45, 0.70), (s * 0.20, 0.58, 0.70), (s * 0.20, 0.45, 0.98)],
             [(s * 0.44, 0.45, 0.70), (s * 0.44, 0.58, 0.70), (s * 0.44, 0.45, 0.98)]], "M_Paint")
    # trunnion bearing flange and cap on the outer face
    xo = 0.385
    t.lathe([(0.0, 0.0), (0.16, 0.0), (0.16, 0.025), (0.15, 0.032), (0.115, 0.032), (0.115, 0.085), (0.105, 0.095), (0.05, 0.095),
             (0.05, 0.115), (0.0, 0.115)], (s * xo, TY, TZ), "M_Paint", seg=36, yaw=90 * s, axis='Y')
    bolt_ring(t, (s * (xo + 0.032), TY, TZ), (s, 0, 0), 0.135, 8, 0.011, 0.014)
    bolt_ring(t, (s * (xo + 0.095), TY, TZ), (s, 0, 0), 0.08, 6, 0.009, 0.012, phase=0.0)

for s in (-1, 1):
    cheek(s)
# slot floor between the cheeks (Z 0.76 so the cradle tail clears at +40) and the lower front block with the ejection slot
t.box((0, -0.10, 0.73), (0.36, 0.80, 0.06), "M_Paint")
t.box((0, 0.38, 0.79), (0.36, 0.14, 0.18), "M_Paint", bevel=0.02)
plate_uv(t, (0, 0.452, 0.79), (-1, 0, 0), (0, 0, 1), 0.30, 0.10, 0.012, "M_PaintDark")
# hinged box lid with a third plate on the port cheek (ref1), starboard equipment box
t.box((-0.48, -0.12, 0.88), (0.08, 0.32, 0.30), "M_Paint", bevel=0.015)
t.box((0.49, -0.25, 0.86), (0.08, 0.28, 0.24), "M_Paint", bevel=0.015)
# sensor arm at aft-starboard: faceted column to a drum collar
t.box((0.35, -0.45, 1.10), (0.16, 0.18, 0.80), "M_Paint", bevel=0.03, taper=(0.85, 0.85))
t.lathe([(0.19, 1.46), (0.19, 1.52), (0.178, 1.53), (0.178, 1.55), (0.19, 1.56), (0.19, 1.62), (0.175, 1.64), (0.0, 1.64)],
        (0.35, -0.45, 0.0), "M_Paint", seg=40)
tob = t.build(parent=R, pivot=(0, 0, 0))

# Toplite EO head (fixed to the train, looks along the gun line at rest): drum with a rounded top, flat face, windows
h = Part("MOUNT_EOHead")
hc = Vector((0.35, -0.45, 1.64))
prof = [(0.175, 0.0), (0.175, 0.02), (0.17, 0.025), (0.17, 0.27)]
for k in range(1, 10):                                     # smooth hemispherical cap
    a = (math.pi / 2) * k / 9
    prof.append((0.17 * math.cos(a) if k < 9 else 0.0, 0.27 + 0.17 * math.sin(a)))
h.lathe(prof, hc, "M_PaintEO", seg=48)
# window panel: a shallow flat chord on the front of the cylinder, one large window and a small rangefinder port
pan = fillet([(-0.10, -0.11), (0.10, -0.11), (0.10, 0.11), (-0.10, 0.11)], 0.03, seg=3)
h.rings([[hc + Vector((x, 0.135, 0.25 + z)) for x, z in pan], [hc + Vector((x, 0.165, 0.25 + z)) for x, z in pan]], "M_PaintEO")
h.cyl(hc + Vector((-0.02, 0.163, 0.27)), hc + Vector((-0.02, 0.172, 0.27)), 0.058, "M_PaintDark", seg=28)
h.cyl(hc + Vector((-0.02, 0.165, 0.27)), hc + Vector((-0.02, 0.174, 0.27)), 0.048, "M_Glass", seg=28)
h.cyl(hc + Vector((0.06, 0.165, 0.19)), hc + Vector((0.06, 0.173, 0.19)), 0.022, "M_Glass", seg=16)
h.box(hc + Vector((0.195, -0.03, 0.17)), (0.07, 0.20, 0.24), "M_PaintEO", bevel=0.02)          # electronics box, starboard
plate_uv(h, hc + Vector((0.0, 0.05, 0.40)), (1, 0, 0), (0, 0.6, 0.8), 0.12, 0.05, 0.004, "M_Caution")
h.build(parent=tob, pivot=(0, 0, 0))

# instruction plates on the port cheek, perforated catch basket at the front (fine)
fp = Part("MOUNT_Plates")
# white instruction placards (ref1's most recognisable detail): port cheek side, port box, both sloped front facets
plate_uv(fp, (-0.452, 0.26, 0.87), (0, -1, 0), (0, 0, 1), 0.16, 0.22, 0.004, "M_Instr")
plate_uv(fp, (-0.452, 0.08, 0.87), (0, -1, 0), (0, 0, 1), 0.14, 0.22, 0.004, "M_Instr")
plate_uv(fp, (-0.522, -0.12, 0.88), (0, -1, 0), (0, 0, 1), 0.12, 0.18, 0.004, "M_Instr")
plate_uv(fp, (0.532, -0.25, 0.86), (0, 1, 0), (0, 0, 1), 0.14, 0.16, 0.004, "M_Instr")
for sx in (-1, 1):
    plate_uv(fp, (sx * 0.32, 0.5165, 0.8401), (-1, 0, 0), (0, -0.42, 0.907), 0.14, 0.18, 0.004, "M_Instr")    # lower facet
    plate_uv(fp, (sx * 0.27, 0.3773, 1.1017), (-1, 0, 0), (0, -0.53, 0.848), 0.13, 0.17, 0.004, "M_Instr")    # upper facet
fine(fp.build(parent=tob, pivot=(0, 0, 0)))
bk = Part("MOUNT_BasketNet")
for p0, p1, p2, p3 in (
        ((-0.37, 0.62, 0.42), (0.37, 0.62, 0.42), (0.37, 0.62, 0.12), (-0.37, 0.62, 0.12)),    # back
        ((-0.37, 1.02, 0.42), (-0.37, 0.62, 0.42), (-0.37, 0.62, 0.12), (-0.37, 1.02, 0.12)),  # port side
        ((0.37, 0.62, 0.42), (0.37, 1.02, 0.42), (0.37, 1.02, 0.12), (0.37, 0.62, 0.12)),      # starboard side
        ((-0.37, 0.62, 0.12), (0.37, 0.62, 0.12), (0.37, 1.02, 0.18), (-0.37, 1.02, 0.18)),    # floor
        ((0.37, 1.02, 0.42), (-0.37, 1.02, 0.42), (-0.37, 1.02, 0.18), (0.37, 1.02, 0.18))):   # front
    w = (Vector(p1) - Vector(p0)).length; hh = (Vector(p2) - Vector(p1)).length
    face_uv(bk, [p0, p1, p2, p3], [(0, hh / 0.10), (w / 0.10, hh / 0.10), (w / 0.10, 0), (0, 0)], "M_Net")
bko = bk.build(parent=tob, pivot=(0, 0, 0), recalc=False)
fine(bko)
bf = Part("MOUNT_BasketFrame")
for x in (-0.37, 0.37):                                   # bracket arms bolted to the pedestal drum
    bf.box((x * 0.6, 0.50, 0.30), (0.06, 0.12, 0.10), "M_Paint", bevel=0.01)
    bf.tube([(x * 0.6, 0.48, 0.30), (x, 0.62, 0.30)], 0.014, "M_Paint", seg=6)
    bf.tube([(x, 0.47, 0.62), (x, 0.62, 0.42), (x, 1.02, 0.42), (x, 1.02, 0.18), (x, 0.62, 0.12), (x, 0.62, 0.42)], 0.012, "M_Paint", seg=6)
for x in (-0.20, 0.20):
    bf.box((x, 1.025, 0.30), (0.04, 0.008, 0.26), "M_Strap")
    bf.box((x, 0.82, 0.425), (0.04, 0.40, 0.008), "M_Strap")
fine(bf.build(parent=tob, pivot=(0, 0, 0)))

# ------------------------------------------------------------------ elevating gun group (pivot on the trunnion)
e = Part("MOUNT_Elev")
# receiver cover: flat-topped box with a sloped front, running back past the trunnion
cov = [(-0.15, -0.14), (0.15, -0.14), (0.15, 0.10), (0.12, 0.14), (-0.12, 0.14), (-0.15, 0.10)]
rings = []
for y, k in ((TY - 0.60, 1.0), (TY + 0.45, 1.0), (TY + 0.65, 0.72)):
    rings.append([(x * k, y, TZ + z * k - (0.02 if k < 1 else 0)) for x, z in cov])
e.rings(rings, "M_Paint")
e.cyl((-0.16, TY, TZ), (0.16, TY, TZ), 0.09, "M_Paint", seg=24)                              # trunnion drum between the cheeks
# barrel shroud, barrel, muzzle brake, case ejection tube
e.lathe([(0.105, 0.0), (0.105, 0.05), (0.098, 0.06), (0.085, 0.20), (0.066, 0.38), (0.06, 0.40), (0.06, 0.43), (0.05, 0.45), (0.045, 0.46), (0.0, 0.46)],
        (0, TY + 0.55, TZ - 0.02), "M_Paint", seg=32, axis='Y')
e.cyl((0, TY + 0.98, TZ - 0.02), (0, TY + 1.92, TZ - 0.02), 0.032, "M_Barrel", r1=0.028, seg=16)
brk = [(0.0, 0.0), (0.03, 0.0)]
for k in range(4):                                          # four baffle rings with flutes between them (slots)
    y0 = 0.015 + k * 0.04
    brk += [(0.03, y0), (0.042, y0 + 0.004), (0.042, y0 + 0.024), (0.03, y0 + 0.028)]
brk += [(0.03, 0.18), (0.04, 0.183), (0.04, 0.195), (0.022, 0.195), (0.022, 0.188), (0.0, 0.188)]
e.lathe(brk, (0, TY + 1.92, TZ - 0.02), "M_Brake", seg=20, axis='Y')
for a in (0, 90, 180, 270):                                 # side ports through the brake (dark slots)
    ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
    for k in range(3):
        y = TY + 1.92 + 0.05 + k * 0.04
        e.box((0.043 * ca, y, TZ - 0.02 + 0.043 * sa), (0.008 if a % 180 == 0 else 0.03, 0.012, 0.03 if a % 180 == 0 else 0.008), "M_PaintDark")
e.cyl((-0.10, TY + 0.50, TZ + 0.07), (-0.10, TY + 1.02, TZ + 0.07), 0.045, "M_Paint", seg=16)
e.cyl((-0.10, TY + 1.02, TZ + 0.07), (-0.10, TY + 1.06, TZ + 0.07), 0.052, "M_Paint", r1=0.05, seg=16)
# feed chute at the rear, port side
chute = fillet([(-0.035, -0.07), (0.035, -0.07), (0.035, 0.07), (-0.035, 0.07)], 0.012, seg=2)
rings = []
for k in range(7):
    a = (math.pi / 2) * k / 6
    cy = TY - 0.18 - 0.18 * math.sin(a); cz = TZ - 0.02 - 0.24 * (1 - math.cos(a))
    rings.append([(-0.135 + x, cy - z * math.sin(a), cz + z * math.cos(a)) for x, z in chute])
e.rings(rings, "M_PaintDark", smooth=True)
for k in (1, 3, 5):                                         # link-belt ribs on the chute
    r_ = rings[k]
    e.rings([[(p[0] * 1.0, p[1], p[2]) for p in r_], [(p[0], p[1] - 0.012, p[2] - 0.004) for p in r_]], "M_PaintDark")
eob = e.build(parent=tob, pivot=(0, TY, TZ))
ef = Part("MOUNT_GunFittings")
ef.box((0.0, TY + 0.05, TZ + 0.18), (0.10, 0.30, 0.05), "M_Paint")                               # sight bracket
ef.cyl((0.06, TY - 0.05, TZ + 0.24), (0.06, TY + 0.35, TZ + 0.24), 0.025, "M_Paint", seg=10)     # boresight tube
ef.tube([(0.12, TY - 0.55, TZ - 0.05), (0.22, TY - 0.60, TZ - 0.25), (0.28, TY - 0.50, TZ - 0.50)], 0.018, "M_Rubber", seg=6)
fine(ef.build(parent=eob, pivot=(0, TY, TZ)))
cb = Part("MOUNT_Cables")
cb.tube(smooth_path([(0.52, -0.46, 1.74), (0.585, -0.40, 1.64), (0.57, -0.30, 1.46), (0.52, -0.24, 1.26), (0.49, -0.21, 1.08), (0.49, -0.20, 0.985)]), 0.009, "M_Rubber", seg=8)
cb.tube(smooth_path([(0.35, -0.545, 1.42), (0.40, -0.60, 1.28), (0.47, -0.52, 1.12), (0.50, -0.36, 1.02), (0.50, -0.33, 0.985)]), 0.008, "M_Rubber", seg=8)
for z in (1.32, 1.10):
    cb.box((0.435, -0.45, z), (0.03, 0.06, 0.03), "M_Paint")             # cable clamps on the arm
fine(cb.build(parent=tob, pivot=(0, 0, 0)))
bx = Part("MOUNT_BoxFittings")
for (x, y, z, sy, sz, s_) in ((-0.48, -0.12, 0.88, 0.32, 0.30, -1), (0.49, -0.25, 0.86, 0.28, 0.24, 1)):
    xo = x + s_ * 0.04
    bx.box((xo + s_ * 0.004, y, z + sz / 2 - 0.035), (0.008, sy - 0.02, 0.008), "M_PaintDark")        # lid seam
    for dy in (-sy / 3, sy / 3):
        bx.cyl((x, y + dy - 0.03, z + sz / 2 + 0.008), (x, y + dy + 0.03, z + sz / 2 + 0.008), 0.009, "M_Paint", seg=8)   # hinges
    bx.box((xo + s_ * 0.012, y, z - 0.02), (0.016, 0.05, 0.04), "M_Paint", bevel=0.005)                  # latch
    bx.cyl((xo, y + sy / 2 - 0.06, z - sz / 2 + 0.06), (xo + s_ * 0.03, y + sy / 2 - 0.06, z - sz / 2 + 0.06), 0.02, "M_PaintDark", seg=10)   # connector
fine(bx.build(parent=tob, pivot=(0, 0, 0)))
empty("MOUNT_Muzzle_01", (0, TY + 2.10, TZ - 0.02), eob)

R["limits"] = "[-165, 165, -20, 40]"
R["preview_h"] = 1.0
R["preview_d"] = 6.0
