# RAM Mk 49 launcher (21 cells), spec docs/specs/mount_modules_spec.md section 1; refs docs/reference/mounts/ram/.
# Module frame: origin = base centre on deck, +Y stowed heading, trunnion axis X through (0, 0, 1.95).
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, plate_uv, sect_loft, chamfer_rect, face_uv, fillet, bolt_ring

R = root()
TZ = 1.95                      # trunnion height
BOX_W, BOX_H = 1.06, 1.40
Y_REAR, Y_FRONT = -1.05, 1.95     # trunnion well aft of mid-length (ref1, ref2: about 0.65 of the box from the front)

# ------------------------------------------------------------------ foundation (fixed): stepped ring with lip and groove
b = Part("MOUNT_Base")
b.lathe([(1.32, 0.0), (1.32, 0.035), (1.30, 0.045), (1.27, 0.045), (1.27, 0.07), (1.24, 0.08), (1.21, 0.08), (1.21, 0.11),
         (1.19, 0.12), (1.0, 0.12)], (0, 0, 0), "M_Paint", seg=64)
b.build(parent=R)
bb = Part("MOUNT_BaseBolts")
for k in range(24):
    a = 2 * math.pi * (k + 0.5) / 24
    x, y = 1.255 * math.cos(a), 1.255 * math.sin(a)
    bb.cyl((x, y, 0.078), (x, y, 0.10), 0.018, "M_Paint", seg=6, smooth=False)
bolt_ring(bb, (0, 0, 0.19), (0, 0, 1), 1.12, 36, 0.016, 0.022)          # turntable clamp ring bolts
fine(bb.build(parent=R))

# ------------------------------------------------------------------ train: turntable, yoke uprights, saddle
t = Part("MOUNT_Train")
t.lathe([(1.17, 0.12), (1.17, 0.17), (1.15, 0.19), (1.06, 0.19), (1.06, 0.225), (1.03, 0.235), (0.85, 0.28), (0.5, 0.30), (0.0, 0.30)],
        (0, 0, 0), "M_Paint", seg=64)
plate_uv(t, (-0.55, 0.62, 0.285), (1, 0, 0), (0, 1, 0), 0.32, 0.26, 0.02, "M_Door")          # bolted cover plate, port-forward

def upright(s):
    """Tapered box column with a splayed, gusseted foot; s = +1 starboard, -1 port. Outer face vertical at x = 1.10."""
    xi, xo = 0.72, 1.10
    rings = []
    for z, d in ((0.30, 1.10), (0.42, 1.04), (0.75, 0.80), (2.10, 0.58), (2.25, 0.55)):
        hd = d / 2
        ring = [(s * xi, -hd, z), (s * xo, -hd, z), (s * xo, hd, z), (s * xi, hd, z)]
        if s < 0:
            ring = ring[::-1]
        rings.append(ring)
    # sloped top: inner edge lower
    top = rings[-1]
    for i, p in enumerate(top):
        if abs(abs(p[0]) - xi) < 1e-6:
            top[i] = (p[0], p[1], 2.17)
    t.rings(rings, "M_Paint")
    for gy in (-1, 1):                    # triangular gussets front and rear of the foot, on the outer half
        x0 = s * 0.80; x1 = s * 1.02
        for x in (x0, x1):
            pass
        g = [(s * 0.80, gy * 0.55, 0.30), (s * 0.80, gy * 0.80, 0.30), (s * 0.80, gy * 0.40, 0.95)]
        g2 = [(s * 1.02, p[1], p[2]) for p in g]
        t.rings([g, g2], "M_Paint")
    # access doors on the outer face (bolt border + gasket in the door map), D-handles
    for zc, h in ((0.62, 0.42), (1.10, 0.42), (1.55, 0.36)):
        plate_uv(dr, (s * (xo + 0.018), 0.0, zc), (0, s, 0), (0, 0, 1), 0.40, h, 0.036, "M_Door")
    # trunnion flange and cap on the outer face
    t.lathe([(0.0, 0.0), (0.23, 0.0), (0.23, 0.03), (0.215, 0.04), (0.165, 0.04), (0.165, 0.075), (0.15, 0.085), (0.0, 0.085)],
            (s * xo, 0, TZ), "M_Paint", seg=40, yaw=90 * s, axis='Y')
    bolt_ring(t, (s * (xo + 0.04), 0, TZ), (s, 0, 0), 0.195, 10, 0.015, 0.018)
    bolt_ring(t, (s * (xo + 0.085), 0, TZ), (s, 0, 0), 0.115, 6, 0.013, 0.015, phase=0.0)

dr = Part("MOUNT_Doors")           # explicit winding: recalculating normals with the upright flipped the top door inward
for s in (-1, 1):
    upright(s)
# saddle: dark sloped wedge between the uprights, under the box sweep (top below Z 0.45)
t.box((0, 0.05, 0.37), (1.40, 0.95, 0.14), "M_PaintDark", bevel=0.03, taper=(1.0, 0.7))
tob = t.build(parent=R, pivot=(0, 0, 0))
dr.build(parent=tob, pivot=(0, 0, 0), recalc=False)

tf = Part("MOUNT_TrainFittings")
for s in (-1, 1):
    xo = 1.10
    for zc, h in ((0.62, 0.42), (1.10, 0.42), (1.55, 0.36)):           # D-handles
        x = s * (xo + 0.045)
        tf.tube([(x, -0.06, zc - 0.08), (s * (xo + 0.09), -0.06, zc - 0.06), (s * (xo + 0.09), -0.06, zc + 0.06), (x, -0.06, zc + 0.08)], 0.012, "M_Paint", seg=6)
    for y in (-0.36, 0.36):                                              # padeyes at the foot and below the cap
        for z in (0.55, 1.62):
            yy = y if z < 1 else y * 0.85
            tf.box((s * 0.98, yy + (0.03 if y > 0 else -0.03), z), (0.06, 0.06, 0.12), "M_Paint", bevel=0.02)
            tf.cyl((s * 0.95, yy + (0.03 if y > 0 else -0.03), z + 0.02), (s * 1.01, yy + (0.03 if y > 0 else -0.03), z + 0.02), 0.022, "M_PaintDark", seg=8)
    tf.tube([(s * 0.80, 0.40, 1.80), (s * 0.80, 0.46, 1.82), (s * 1.0, 0.46, 1.82), (s * 1.0, 0.40, 1.80)], 0.012, "M_Paint", seg=6)   # grab handle
    tf.tube([(s * 1.11, -0.25, 0.20), (s * 1.24, -0.25, 0.20), (s * 1.24, 0.25, 0.20), (s * 1.11, 0.25, 0.20)], 0.012, "M_Paint", seg=6)  # step rail
# placards: yellow CAUTION low on the port upright's front face, red/white warning on the starboard one
pl = Part("MOUNT_Placards")
plate_uv(pl, (-0.91, 0.371, 1.15), (-1, 0, 0), (0, 0, 1), 0.30, 0.36, 0.006, "M_Caution")      # on the upright face above the gusset
plate_uv(pl, (0.91, 0.367, 1.20), (-1, 0, 0), (0, 0, 1), 0.18, 0.12, 0.006, "M_Warning")
fine(tf.build(parent=tob, pivot=(0, 0, 0)))
fine(pl.build(parent=tob, pivot=(0, 0, 0)))

# ------------------------------------------------------------------ elevating cell box (pivot on the trunnion)
e = Part("MOUNT_Elev")
RB = [0.17, 0.06, 0.06, 0.06, 0.06, 0.17]           # fillets: rounded bottom, softened chamfer edges (ref1, ref2)
full = fillet(chamfer_rect(BOX_W, BOX_H, 0.30), RB, seg=4)
waist = fillet(chamfer_rect(BOX_W - 0.28, BOX_H - 0.02, 0.22), [0.12, 0.05, 0.05, 0.05, 0.05, 0.12], seg=4)   # set in behind the rib grids
Y_G0, Y_G1 = 0.22, 1.02          # rib grid just forward of the uprights (ref1, ref2)
sect_loft(e, [(x * 0.95, z * 0.95) for x, z in full], Y_REAR - 0.06, Y_REAR, "M_Paint", cz=TZ)     # slightly bulged rear
sect_loft(e, full, Y_REAR, Y_G0, "M_Paint", cz=TZ)   # rear part (trunnion inside it)
sect_loft(e, waist, Y_G0, Y_G1, "M_Paint", cz=TZ)
sect_loft(e, full, Y_G1, Y_FRONT, "M_Paint", cz=TZ)
# rib grids (egg-crate pockets) on both sides of the waist, 4 columns x 6 rows
for s in (-1, 1):
    x0, x1 = s * (BOX_W / 2 - 0.14), s * (BOX_W / 2 - 0.05)       # ribs stay inside the box skin: a recessed egg-crate
    xc = (x0 + x1) / 2
    for k in range(5):
        y = Y_G0 + (Y_G1 - Y_G0) * k / 4
        e.box((xc, y, TZ - 0.07), (abs(x1 - x0), 0.028, 0.92), "M_Paint")   # ribs stop under the top chamfer
    for k in range(6):
        z = TZ - 0.52 + 0.90 * k / 5
        e.box((xc, (Y_G0 + Y_G1) / 2, z), (abs(x1 - x0), Y_G1 - Y_G0, 0.026), "M_Paint")
    # diagonal brace bar across the grid and the stow-lock cylinder at its front edge
    e.cyl((s * 0.50, Y_G0 + 0.05, TZ - 0.42), (s * 0.50, Y_G1 + 0.20, TZ + 0.30), 0.022, "M_Paint", seg=8)
    e.cyl((s * 0.555, Y_G0 - 0.04, TZ - 0.62), (s * 0.555, Y_G0 - 0.04, TZ - 0.05), 0.045, "M_Paint", seg=12)
    # trunnion shaft bridging the 0.19 gap to the upright
    e.cyl((s * (BOX_W / 2 - 0.02), 0, TZ), (s * 0.72, 0, TZ), 0.11, "M_PaintDark", seg=20)
# under-tray with stepped front lip
ZB = TZ - BOX_H / 2 + 0.06
cradle = [(0.47, 0.0), (0.47, -0.22), (0.42, -0.22), (0.42, -0.42), (-0.42, -0.42), (-0.42, -0.22), (-0.47, -0.22), (-0.47, 0.0)]   # stepped tray
rings = []
for y, k in ((-0.05, 1.0), (1.05, 1.0), (1.62, 0.62), (1.70, 0.50)):    # deep at the uprights, tapering to the nose
    rings.append([(x, y, ZB + z * k if z < 0 else ZB) for x, z in cradle])
e.rings([r[::-1] for r in rings], "M_Paint")
for y in (0.25, 0.65, 1.05):                                              # stiffener ribs on the cradle sides
    for s in (-1, 1):
        e.box((s * 0.43, y, ZB - 0.32), (0.03, 0.05, 0.20), "M_Paint")
        e.box((s * 0.48, y, ZB - 0.11), (0.03, 0.05, 0.20), "M_Paint")
e.box((0, 0.50, ZB - 0.43), (0.74, 0.70, 0.02), "M_PaintDark")  # under-tray access cover
# front face plate: narrower at the top (follows the 3-4-3-4-3-4 cells), bolt border in the face map
FW, FH = 1.10, 1.44
face = fillet(chamfer_rect(FW, FH, 0.34), [0.24, 0.06, 0.06, 0.06, 0.06, 0.24], seg=4)
sect_loft(e, face, Y_FRONT, Y_FRONT + 0.05, "M_Paint", cz=TZ)
YF = Y_FRONT + 0.05
CELLS = []
rows = ((3, 0.51), (4, 0.306), (3, 0.102), (4, -0.102), (3, -0.306), (4, -0.51))
for n, z in rows:
    xs = (-0.235, 0, 0.235) if n == 3 else (-0.3525, -0.1175, 0.1175, 0.3525)
    for x in xs:
        CELLS.append((x, z))
for x, z in CELLS:
    # raised rim and a slightly recessed frangible disc with a small pull tab
    e.lathe([(0.083, -0.002), (0.098, 0.0), (0.098, 0.018), (0.090, 0.024), (0.083, 0.02), (0.083, 0.004)], (x, YF, TZ + z), "M_Rim", seg=20, axis='Y')
    e.cyl((x, YF + 0.001, TZ + z), (x, YF + 0.004, TZ + z), 0.083, "M_PaintDark", seg=20)            # dark seal gap
    e.cyl((x, YF + 0.002, TZ + z), (x, YF + 0.007, TZ + z), 0.074, "M_Frangible", seg=20)
    e.box((x, YF + 0.012, TZ + z + 0.066), (0.03, 0.008, 0.018), "M_Rim")
# rear face: flush blow-out discs in the mirrored pattern
for x, z in CELLS:
    e.cyl((-x, Y_REAR - 0.075, TZ + z), (-x, Y_REAR - 0.06, TZ + z), 0.09, "M_Rim", seg=16)
eob = e.build(parent=tob, pivot=(0, 0, TZ))

ef = Part("MOUNT_ElevFittings")
for s in (-1, 1):                         # face plate hinge lugs (port) and latches (starboard)
    for z in (0.40, -0.40):
        if s < 0:
            ef.box((-FW / 2 - 0.02, Y_FRONT + 0.02, TZ + z), (0.06, 0.10, 0.10), "M_Paint", bevel=0.015)
            ef.cyl((-FW / 2 - 0.05, Y_FRONT + 0.04, TZ + z - 0.06), (-FW / 2 - 0.05, Y_FRONT + 0.04, TZ + z + 0.06), 0.018, "M_PaintDark", seg=8)
        else:
            ef.box((FW / 2 + 0.015, Y_FRONT + 0.01, TZ + z), (0.04, 0.12, 0.14), "M_Paint", bevel=0.01)
            ef.box((FW / 2 + 0.035, Y_FRONT - 0.05, TZ + z), (0.02, 0.10, 0.06), "M_PaintDark")
# rear-face umbilical cables (black loops, ref2)
for x0, z0, x1, z1 in ((-0.30, -0.30, -0.42, -0.62), (0.25, -0.40, 0.30, -0.64)):
    ef.tube([(x0, Y_REAR - 0.08, TZ + z0), (x0 * 1.1, Y_REAR - 0.18, TZ + z0 - 0.15), (x1, Y_REAR - 0.12, TZ + z1)], 0.022, "M_Rubber", seg=6)
# drain pipes under the tray
for x in (-0.3, 0.3):
    ef.cyl((x, 1.45, ZB - 0.26), (x, 1.45, ZB - 0.32), 0.02, "M_Paint", seg=6)
# face plate border bolts (ref1: a bolt every ~0.1 m round the face plate)
for (x, z) in fillet(chamfer_rect(FW - 0.05, FH - 0.05, 0.32), [0.2, 0.0, 0.0, 0.0, 0.0, 0.2], seg=3)[::2]:
    ef.cyl((x, YF, TZ + z), (x, YF + 0.012, TZ + z), 0.011, "M_Paint", seg=6, smooth=False)
# lifting lugs on the box top and a grab handle on the rear
for y in (-0.70, 1.55):
    ef.box((0, y, TZ + BOX_H / 2 + 0.03), (0.04, 0.12, 0.08), "M_Paint", bevel=0.015)
ef.tube([(-0.20, Y_REAR - 0.06, TZ + 0.40), (-0.20, Y_REAR - 0.14, TZ + 0.40), (0.20, Y_REAR - 0.14, TZ + 0.40), (0.20, Y_REAR - 0.06, TZ + 0.40)], 0.014, "M_Paint", seg=6)
fine(ef.build(parent=eob, pivot=(0, 0, TZ)))

for k, (x, z) in enumerate(CELLS):
    empty("MOUNT_Muzzle_%02d" % (k + 1), (x, Y_FRONT + 0.06, TZ + z), eob)

# limits for the sweep check and the kind's default settings file
R["limits"] = "[-180, 180, -25, 80]"
