# ESSM / NSSM Mk 29 launcher (2 x 4 cells), spec docs/specs/mount_modules_spec.md section 2; ref docs/reference/mounts/essm/.
# Module frame: origin = flange centre on deck, +Y stowed heading, trunnion axis X through (0, 0, 2.10).
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, plate_uv, face_uv

R = root()
TZ = 2.10
BX0, BX1 = 0.58, 1.93                 # box inner / outer x
BH = 0.68                             # half box height
YR, YF = -1.85, 2.15                  # box rear / front faces
DR = 0.55                             # drum radius

# ------------------------------------------------------------------ flange (fixed)
b = Part("MOUNT_Base")
b.lathe([(0.95, 0.0), (0.95, 0.08), (0.70, 0.08), (0.70, 0.10), (0.0, 0.10)], (0, 0, 0), "M_Paint", seg=64)
b.build(parent=R)
bb = Part("MOUNT_BaseBolts")
for k in range(24):
    a = 2 * math.pi * (k + 0.5) / 24
    x, y = 0.86 * math.cos(a), 0.86 * math.sin(a)
    bb.cyl((x, y, 0.075), (x, y, 0.11), 0.03, "M_Paint", seg=6)
fine(bb.build(parent=R))

# ------------------------------------------------------------------ train: waisted pedestal and the saddle cupping the drum
t = Part("MOUNT_Train")
t.lathe([(0.54, 0.10), (0.54, 0.16), (0.51, 0.20), (0.48, 0.40), (0.44, 0.75), (0.43, 1.05), (0.47, 1.30), (0.53, 1.45), (0.0, 1.45)],
        (0, 0, 0), "M_Paint", seg=48)
# saddle: two cheeks cupping the drum's lower half (open on top), inside x +/-0.50
saddle = []
for i in range(17):
    a = math.pi + math.pi * i / 16                   # lower half circle, radius DR + 0.04
    saddle.append((math.cos(a) * (DR + 0.04), math.sin(a) * (DR + 0.04)))
outer = [(0.62, -0.10), (0.62, -0.70)]
for sx in (-0.50, 0.50):
    pass
ring_in = [(x, TZ + z) for x, z in saddle]
for xs in ((-0.50, -0.32), (0.32, 0.50)):
    # cheek plate: arc on top, flat bottom at the pedestal top
    prof = ring_in + [(DR + 0.04, 1.42), (-(DR + 0.04), 1.42)]
    # build as a loft along X of the (y, z) profile
    rings = []
    for x in xs:
        rings.append([(x, y, z) for y, z in [(p[0], p[1]) for p in ring_in] + [(DR + 0.16, TZ - 0.05), (DR + 0.16, 1.42), (-(DR + 0.16), 1.42), (-(DR + 0.16), TZ - 0.05)]])
    t.rings(rings, "M_Paint")
t.box((0, 0, 1.47), (1.0, 1.30, 0.06), "M_Paint", bevel=0.02)                   # saddle bed
for s in (-1, 1):                                                               # bearing caps outboard of the cheeks
    t.cyl((s * 0.50, 0, TZ), (s * 0.53, 0, TZ), 0.30, "M_Paint", seg=32)
# hydraulic power unit box at the back of the pedestal
t.box((0, -0.50, 0.70), (0.42, 0.20, 0.55), "M_Paint", bevel=0.03)
tob = t.build(parent=R, pivot=(0, 0, 0))

# ------------------------------------------------------------------ elevating group: drum, two boxes, struts
e = Part("MOUNT_Elev")
pn = Part("MOUNT_ElevPanels")          # single-sided panels wound by hand (no normal recalculation)
# drum with end flanges and a bulged centre band
e.lathe([(0.0, -0.58), (DR + 0.03, -0.58), (DR + 0.03, -0.53), (DR, -0.52), (DR, -0.18), (DR + 0.03, -0.12), (DR + 0.03, 0.12),
         (DR, 0.18), (DR, 0.52), (DR + 0.03, 0.53), (DR + 0.03, 0.58), (0.0, 0.58)], (0, 0, TZ), "M_Paint", seg=48, yaw=90, axis='Y')

def box(s):
    """One 2 x 2 box: riveted sides/top/bottom with mapped panels (M_Riveted), front frame + pyramid covers, rear panels."""
    xi, xo = s * BX0, s * BX1
    z0, z1 = TZ - BH, TZ + BH
    L = YF - YR
    # sides: u along the box (0 rear -> 1 front), v up
    def side(x):
        pts = [(x, YR, z0), (x, YF, z0), (x, YF, z1), (x, YR, z1)]
        uv = [(0, 0), (1, 0), (1, 1), (0, 1)]
        if (x < 0) == (abs(x) > BX0 + 0.01):          # wound so the normal points out of the box
            face_uv(pn, pts[::-1], uv[::-1], "M_Riveted")
        else:
            face_uv(pn, pts, uv, "M_Riveted")
    side(xo); side(xi)
    for z, up in ((z0, -1), (z1, 1)):
        pts = [(xi, YR, z), (xo, YR, z), (xo, YF, z), (xi, YF, z)]
        uv = [(0, 0), (0, 1), (1, 1), (1, 0)]
        if up * s < 0:
            pts, uv = pts[::-1], uv[::-1]
        face_uv(pn, pts, uv, "M_Riveted")
    # front: frame bars around and between the four covers, pyramid covers (X creases)
    xc = (xi + xo) / 2
    for dx in (-0.66, 0.0, 0.66):
        x = xc + dx * s if dx else xc
        e.box((x, YF + 0.025, TZ), (0.06, 0.05, 2 * BH), "M_Paint")
    for z in (z0 + 0.03, TZ, z1 - 0.03):
        e.box((xc, YF + 0.025, z), (BX1 - BX0, 0.05, 0.06), "M_Paint")
    for cx in (xc - 0.33, xc + 0.33):
        for cz in (TZ - 0.33, TZ + 0.33):
            c = [(cx - 0.29, cz - 0.29), (cx + 0.29, cz - 0.29), (cx + 0.29, cz + 0.29), (cx - 0.29, cz + 0.29)]
            apex = (cx, YF + 0.075, cz)
            for i in range(4):
                a = c[i]; bq = c[(i + 1) % 4]
                pn.face([apex, (bq[0], YF + 0.005, bq[1]), (a[0], YF + 0.005, a[1])], "M_Cover")
    # rear: flat blow-out panels in a plain frame
    for cx in (xc - 0.33, xc + 0.33):
        for cz in (TZ - 0.33, TZ + 0.33):
            e.box((cx, YR - 0.012, cz), (0.58, 0.024, 0.58), "M_Rim")
    # top rails (hat sections), cross bar near the front, small pads
    for dx in (-0.30, 0.30):
        e.box((xc + dx, (YR + YF) / 2, z1 + 0.03), (0.10, L - 0.30, 0.06), "M_Paint", bevel=0.02)
    e.box((xc, YF - 0.45, z1 + 0.03), (BX1 - BX0 - 0.20, 0.12, 0.06), "M_Paint", bevel=0.02)
    for py in (YR + 1.0, YF - 1.3):
        e.box((xc, py, z1 + 0.02), (0.30, 0.18, 0.04), "M_Paint")
    # end bands at front and rear (proud frame rings)
    for y in (YF - 0.06, YR + 0.06):
        e.box((xc, y, z1 + 0.012), (BX1 - BX0 + 0.04, 0.12, 0.024), "M_Paint")
        e.box((xc, y, z0 - 0.012), (BX1 - BX0 + 0.04, 0.12, 0.024), "M_Paint")
        e.box((xo + s * 0.012, y, TZ), (0.024, 0.12, 2 * BH + 0.04), "M_Paint")
    # placard on the outer side
    plate_uv(e, (xo + s * 0.004, 0.2, TZ + 0.1), (0, s, 0), (0, 0, 1), 0.26, 0.18, 0.006, "M_Warning")
    # small access panels on the outer side
    for py in (-0.9, 0.9):
        plate_uv(e, (xo + s * 0.012, py, TZ - 0.15), (0, s, 0), (0, 0, 1), 0.36, 0.40, 0.024, "M_Door")

for s in (-1, 1):
    box(s)
eob = e.build(parent=tob, pivot=(0, 0, TZ))
pn.build(parent=eob, pivot=(0, 0, TZ), recalc=False)

# ------------------------------------------------------------------ strut frame, rear hoop, cylinders, latches (fine)
f = Part("MOUNT_ElevStruts")
YS = 2.05
tl, tr = (-BX0, YS, TZ + 0.60), (BX0, YS, TZ + 0.60)
bl, br = (-BX0, YS, TZ - 0.60), (BX0, YS, TZ - 0.60)
for a, b2 in ((tl, tr), (bl, br), (tl, br)):
    f.cyl(a, b2, 0.04, "M_Paint", seg=10)
for p in (tl, tr, bl, br):                       # corner clevis brackets
    f.box((p[0], p[1], p[2]), (0.08, 0.10, 0.12), "M_Paint", bevel=0.02)
# rear hoop behind the drum, between the inner rear edges
hoop = []
for i in range(9):
    a = math.pi * i / 8
    hoop.append((-math.cos(a) * BX0, -0.95 - 0.25 * math.sin(a), TZ + 0.30 + 0.35 * math.sin(a)))
f.tube(hoop, 0.035, "M_Paint", seg=8)
for s in (-1, 1):                                # cylinders from the drum top to the inner top edges
    p0 = Vector((s * 0.20, -0.10, TZ + DR - 0.02)); p1 = Vector((s * (BX0 + 0.02), 0.45, TZ + BH - 0.05))
    d = (p1 - p0)
    f.cyl(p0, p0 + d * 0.55, 0.06, "M_Paint", seg=12)
    f.cyl(p0 + d * 0.55, p1, 0.03, "M_Rod", seg=10)
    f.cyl(p0 + d * 0.5, p0 + d * 0.6, 0.065, "M_Rubber", seg=12)
    # latch dogs (T-handles) on the outer front edge and hinges on the top edge of each cover row
    xo = s * BX1
    for z in (TZ - 0.33, TZ + 0.33):
        f.cyl((xo + s * 0.02, YF + 0.02, z), (xo + s * 0.07, YF + 0.02, z), 0.016, "M_PaintDark", seg=6)
        f.cyl((xo + s * 0.07, YF + 0.02, z - 0.05), (xo + s * 0.07, YF + 0.02, z + 0.05), 0.012, "M_PaintDark", seg=6)
    xc = s * (BX0 + BX1) / 2
    for cx in (xc - 0.33, xc + 0.33):
        for z in (TZ + 0.64, TZ + 0.0):
            f.cyl((cx - 0.08, YF + 0.06, z - 0.005), (cx + 0.08, YF + 0.06, z - 0.005), 0.018, "M_PaintDark", seg=8)
fine(f.build(parent=eob, pivot=(0, 0, TZ)))

k = 0
for s in (-1, 1):
    xc = s * (BX0 + BX1) / 2
    for cz in (TZ + 0.33, TZ - 0.33):
        for cx in sorted((xc - 0.33, xc + 0.33)):
            k += 1
            empty("MOUNT_Muzzle_%02d" % k, (cx, YF + 0.08, cz), eob)

R["limits"] = "[-180, 180, -5, 85]"
R["preview_h"] = 1.6
R["preview_d"] = 12.0
