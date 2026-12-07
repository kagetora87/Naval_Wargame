# Mk 38 Mod 2 25 mm gun (M242 on the Typhoon mount, Toplite EO head), spec docs/specs/mount_modules_spec.md section 3;
# refs docs/reference/mounts/mk38/. Module frame: origin = flange centre on deck, +Y stowed heading,
# trunnion axis X through (0, 0.10, 1.30).
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, plate_uv, face_uv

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
b.box((-0.30, 0.38, 0.30), (0.24, 0.16, 0.30), "M_Paint", yaw=-38, bevel=0.02)
for dz in (0.24, 0.36):
    b.cyl((-0.36, 0.45, dz), (-0.40, 0.50, dz), 0.035, "M_PaintDark", seg=12)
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
    for x in (0.18, 0.40):
        ring = []
        for y, z in prof:
            xx = x
            if x > 0.3 and z > 1.1:
                xx = x - 0.07
            ring.append((s * xx, y, z))
        rings.append(ring)
    t.rings(rings, "M_Paint")
    # trunnion bearing flange and cap on the outer face
    xo = 0.33
    t.cyl((s * xo, TY, TZ), (s * (xo + 0.03), TY, TZ), 0.15, "M_Paint", seg=32)
    t.cyl((s * (xo + 0.03), TY, TZ), (s * (xo + 0.09), TY, TZ), 0.11, "M_Paint", seg=32)
    t.cyl((s * (xo + 0.09), TY, TZ), (s * (xo + 0.12), TY, TZ), 0.045, "M_Paint", seg=16)

for s in (-1, 1):
    cheek(s)
# slot floor between the cheeks (Z 0.76 so the cradle tail clears at +40) and the lower front block with the ejection slot
t.box((0, -0.10, 0.73), (0.36, 0.80, 0.06), "M_Paint")
t.box((0, 0.38, 0.79), (0.36, 0.14, 0.18), "M_Paint", bevel=0.02)
plate_uv(t, (0, 0.452, 0.79), (1, 0, 0), (0, 0, 1), 0.30, 0.10, 0.012, "M_PaintDark")
# hinged box lid with a third plate on the port cheek (ref1), starboard equipment box
t.box((-0.43, -0.12, 0.88), (0.08, 0.32, 0.30), "M_Paint", bevel=0.015)
t.box((0.44, -0.25, 0.86), (0.08, 0.28, 0.24), "M_Paint", bevel=0.015)
# sensor arm at aft-starboard: faceted column to a drum collar
t.box((0.30, -0.45, 1.10), (0.16, 0.18, 0.80), "M_Paint", bevel=0.03, taper=(0.85, 0.85))
t.lathe([(0.17, 1.50), (0.17, 1.62), (0.15, 1.64), (0.0, 1.64)], (0.30, -0.45, 0.0), "M_Paint", seg=32)
tob = t.build(parent=R, pivot=(0, 0, 0))

# Toplite EO head (fixed to the train, looks along the gun line at rest): drum with a rounded top, flat face, windows
h = Part("MOUNT_EOHead")
hc = Vector((0.30, -0.45, 1.64))
h.lathe([(0.18, 0.0), (0.18, 0.26), (0.17, 0.32), (0.14, 0.40), (0.09, 0.45), (0.0, 0.465)], hc, "M_PaintEO", seg=40)
h.box(hc + Vector((0, 0.12, 0.22)), (0.30, 0.12, 0.34), "M_PaintEO", bevel=0.03)                 # flat face block
for s in (-1, 1):
    h.box(hc + Vector((s * 0.19, -0.02, 0.18)), (0.05, 0.22, 0.26), "M_PaintEO", bevel=0.015)     # side cheeks
h.cyl(hc + Vector((-0.04, 0.18, 0.26)), hc + Vector((-0.04, 0.186, 0.26)), 0.065, "M_Glass", seg=24)
h.cyl(hc + Vector((0.08, 0.18, 0.30)), hc + Vector((0.08, 0.186, 0.30)), 0.03, "M_Glass", seg=16)
h.cyl(hc + Vector((0.08, 0.18, 0.20)), hc + Vector((0.08, 0.186, 0.20)), 0.03, "M_Glass", seg=16)
plate_uv(h, hc + Vector((0.0, 0.05, 0.40)), (1, 0, 0), (0, 0.6, 0.8), 0.12, 0.05, 0.004, "M_Caution")
h.build(parent=tob, pivot=(0, 0, 0))

# instruction plates on the port cheek, perforated catch basket at the front (fine)
fp = Part("MOUNT_Plates")
plate_uv(fp, (-0.405, 0.05, 0.87), (0, -1, 0), (0, 0, 1), 0.16, 0.22, 0.004, "M_Instr")
plate_uv(fp, (-0.405, -0.15, 0.87), (0, -1, 0), (0, 0, 1), 0.14, 0.22, 0.004, "M_Instr")
plate_uv(fp, (-0.475, -0.12, 0.88), (0, -1, 0), (0, 0, 1), 0.12, 0.18, 0.004, "M_Instr")
fine(fp.build(parent=tob, pivot=(0, 0, 0)))
bk = Part("MOUNT_BasketNet")
for p0, p1, p2, p3 in (
        ((-0.37, 0.62, 0.42), (0.37, 0.62, 0.42), (0.37, 0.62, 0.12), (-0.37, 0.62, 0.12)),    # back
        ((-0.37, 1.02, 0.42), (-0.37, 0.62, 0.42), (-0.37, 0.62, 0.12), (-0.37, 1.02, 0.12)),  # port side
        ((0.37, 0.62, 0.42), (0.37, 1.02, 0.42), (0.37, 1.02, 0.12), (0.37, 0.62, 0.12)),      # starboard side
        ((-0.37, 0.62, 0.12), (0.37, 0.62, 0.12), (0.37, 1.02, 0.18), (-0.37, 1.02, 0.18)),    # floor
        ((0.37, 1.02, 0.42), (-0.37, 1.02, 0.42), (-0.37, 1.02, 0.18), (0.37, 1.02, 0.18))):   # front
    w = (Vector(p1) - Vector(p0)).length; hh = (Vector(p2) - Vector(p1)).length
    face_uv(bk, [p0, p1, p2, p3], [(0, hh / 0.3), (w / 0.3, hh / 0.3), (w / 0.3, 0), (0, 0)], "M_Net")
bko = bk.build(parent=tob, pivot=(0, 0, 0), recalc=False)
fine(bko)
bf = Part("MOUNT_BasketFrame")
for x in (-0.37, 0.37):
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
e.lathe([(0.10, 0.0), (0.10, 0.06), (0.08, 0.30), (0.06, 0.45), (0.045, 0.46), (0.0, 0.46)], (0, TY + 0.55, TZ - 0.02), "M_Paint", seg=24, axis='Y')
e.cyl((0, TY + 0.98, TZ - 0.02), (0, TY + 1.92, TZ - 0.02), 0.032, "M_Barrel", r1=0.028, seg=16)
e.lathe([(0.0, 0.0), (0.04, 0.0), (0.04, 0.17), (0.033, 0.18), (0.022, 0.18), (0.022, 0.172), (0.0, 0.172)], (0, TY + 1.92, TZ - 0.02), "M_Brake", seg=16, axis='Y')
e.cyl((-0.10, TY + 0.50, TZ + 0.07), (-0.10, TY + 1.02, TZ + 0.07), 0.045, "M_Paint", seg=16)
e.cyl((-0.10, TY + 1.02, TZ + 0.07), (-0.10, TY + 1.06, TZ + 0.07), 0.052, "M_Paint", r1=0.05, seg=16)
# feed chute at the rear, port side
e.box((-0.17, TY - 0.30, TZ - 0.02), (0.06, 0.40, 0.16), "M_PaintDark", bevel=0.015)
eob = e.build(parent=tob, pivot=(0, TY, TZ))
ef = Part("MOUNT_GunFittings")
ef.box((0.0, TY + 0.05, TZ + 0.18), (0.10, 0.30, 0.05), "M_Paint")                               # sight bracket
ef.cyl((0.06, TY - 0.05, TZ + 0.24), (0.06, TY + 0.35, TZ + 0.24), 0.025, "M_Paint", seg=10)     # boresight tube
ef.tube([(0.12, TY - 0.55, TZ - 0.05), (0.22, TY - 0.60, TZ - 0.25), (0.28, TY - 0.50, TZ - 0.50)], 0.018, "M_Rubber", seg=6)
fine(ef.build(parent=eob, pivot=(0, TY, TZ)))
empty("MOUNT_Muzzle_01", (0, TY + 2.10, TZ - 0.02), eob)

R["limits"] = "[-165, 165, -20, 40]"
R["preview_h"] = 1.0
R["preview_d"] = 6.0
