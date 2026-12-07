# ESSM / NSSM Mk 29 launcher (2 x 4 cells), spec docs/specs/mount_modules_spec.md section 2; ref docs/reference/mounts/essm/.
# Module frame: origin = flange centre on deck, +Y stowed heading, trunnion axis X through (0, 0, 2.10).
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, plate_uv, face_uv, bolt_ring

R = root()
TZ = 2.10
BX0, BX1 = 0.58, 1.93                 # box inner / outer x
BH = 0.68                             # half box height
YR, YF = -1.85, 2.15                  # box rear / front faces
DR = 0.66                             # drum radius (critic 1: drum ~25% larger)

# ------------------------------------------------------------------ flange (fixed)
b = Part("MOUNT_Base")
b.lathe([(1.40, 0.0), (1.40, 0.07), (1.38, 0.085), (0.80, 0.085), (0.80, 0.10), (0.0, 0.10)], (0, 0, 0), "M_Paint", seg=72)
b.build(parent=R)
bb = Part("MOUNT_BaseBolts")
bolt_ring(bb, (0, 0, 0.08), (0, 0, 1), 1.27, 32, 0.034, 0.045)
bolt_ring(bb, (0, 0, 0.08), (0, 0, 1), 0.98, 20, 0.028, 0.04, phase=0.0)
fine(bb.build(parent=R))

# ------------------------------------------------------------------ train: waisted pedestal and the saddle cupping the drum
t = Part("MOUNT_Train")
t.lathe([(0.555, 0.10), (0.555, 0.16), (0.55, 0.19), (0.545, 0.28), (0.54, 0.45), (0.54, 0.90), (0.54, 1.12), (0.555, 1.22), (0.56, 1.28), (0.0, 1.28)],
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
        rings.append([(x, y, z) for y, z in [(p[0], p[1]) for p in ring_in] + [(DR + 0.10, TZ - 0.40), (DR + 0.10, 1.30), (-(DR + 0.10), 1.30), (-(DR + 0.10), TZ - 0.40)]])
    t.rings(rings, "M_Paint")
t.box((0, 0, 1.31), (1.0, 1.24, 0.06), "M_Paint", bevel=0.02)                   # saddle bed
for s in (-1, 1):                                                               # gussets under the saddle bed
    for y in (-0.45, 0.45):
        t.rings([[(s * 0.40, y - 0.025, 1.28), (s * 0.40, y - 0.025, 0.95), (s * 0.52, y - 0.025, 1.28)],
                 [(s * 0.40, y + 0.025, 1.28), (s * 0.40, y + 0.025, 0.95), (s * 0.52, y + 0.025, 1.28)]], "M_Paint")
for s in (-1, 1):                                                               # bearing caps outboard of the cheeks
    t.cyl((s * 0.50, 0, TZ), (s * 0.535, 0, TZ), 0.34, "M_Paint", seg=40)
    bolt_ring(t, (s * 0.535, 0, TZ), (s, 0, 0), 0.29, 12, 0.02, 0.02)
t.lathe([(0.54, 0.72), (0.558, 0.73), (0.558, 0.79), (0.54, 0.80)], (0, 0, 0), "M_Paint", seg=48)      # mid-height collar
for y in (-1, 1):                                                               # foot gussets fore and aft (clear of the box sweep)
    for dx in (-0.12, 0.12):
        t.rings([[(dx - 0.02, y * 0.54, 0.10), (dx - 0.02, y * 0.78, 0.10), (dx - 0.02, y * 0.54, 0.42)],
                 [(dx + 0.02, y * 0.54, 0.10), (dx + 0.02, y * 0.78, 0.10), (dx + 0.02, y * 0.54, 0.42)]], "M_Paint")
plate_uv(t, (0, 0.552, 0.50), (-1, 0, 0), (0, 0, 1), 0.30, 0.36, 0.025, "M_Door")          # access door on the pedestal front
t.cyl((-0.20, -0.56, 0.10), (-0.20, -0.56, 1.20), 0.035, "M_Paint", seg=10)             # cable conduit up the back
for z in (0.35, 0.95):
    t.box((-0.20, -0.53, z), (0.10, 0.05, 0.04), "M_Paint")
# hydraulic power unit box at the back of the pedestal
t.box((0, -0.62, 0.62), (0.42, 0.18, 0.50), "M_Paint", bevel=0.03)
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
    for dx in (-0.615, 0.0, 0.615):
        x = xc + dx * s if dx else xc
        e.box((x, YF + 0.04, TZ), (0.12, 0.08, 2 * BH + 0.04), "M_Paint", bevel=0.015)
    for z in (z0 + 0.04, TZ, z1 - 0.04):
        e.box((xc, YF + 0.04, z), (BX1 - BX0 + 0.04, 0.08, 0.12), "M_Paint", bevel=0.015)
    for cx in (xc - 0.33, xc + 0.33):
        for cz in (TZ - 0.33, TZ + 0.33):
            c = [(cx - 0.265, cz - 0.265), (cx + 0.265, cz - 0.265), (cx + 0.265, cz + 0.265), (cx - 0.265, cz + 0.265)]
            apex = (cx, YF + 0.17, cz)
            for i in range(4):
                a = c[i]; bq = c[(i + 1) % 4]
                pn.face([apex, (bq[0], YF + 0.03, bq[1]), (a[0], YF + 0.03, a[1])], "M_Cover")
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
        e.box((xo + s * 0.02, y, TZ), (0.04, 0.12, 2 * BH + 0.06), "M_Paint", bevel=0.01)
    # angle bars along the four long edges (the panels read as a welded box, not a sharp shell)
    for x, k in ((xi, 1), (xo, -1)):                     # the inner bars sit into the box (the pedestal passes close)
        for z in (z0, z1):
            e.box((x + s * k * 0.026, (YR + YF) / 2, z), (0.07, L, 0.07), "M_Paint", bevel=0.025)
    # transverse stiffener ribs under the box
    for y in (-1.3, -0.45, 0.6, 1.45):
        e.box((xc, y, z0 - 0.03), (BX1 - BX0 - 0.06, 0.06, 0.06), "M_Paint", bevel=0.012)
    e.box((xc, (YR + YF) / 2, z0 - 0.02), (0.08, L - 0.3, 0.04), "M_Paint")
    for y in (YR + 0.98, YR + 2.0, YR + 3.02):
        e.box((xo + s * 0.022, y, TZ), (0.044, 0.07, 2 * BH - 0.04), "M_Paint", bevel=0.012)
    # placard on the outer side
    plate_uv(e, (xo + s * 0.004, 1.66, TZ + 0.1), (0, s, 0), (0, 0, 1), 0.26, 0.18, 0.006, "M_Warning")
    # small access panels on the outer side
    for py in (-0.36, 0.66):
        plate_uv(e, (xo + s * 0.012, py, TZ - 0.10), (0, s, 0), (0, 0, 1), 0.36, 0.40, 0.024, "M_Door")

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
    f.cyl(a, b2, 0.055, "M_Paint", seg=12)
for p in (tl, tr, bl, br):                       # corner clevis brackets
    f.box((p[0], p[1], p[2]), (0.08, 0.10, 0.12), "M_Paint", bevel=0.02)
# rear hoop behind the drum, between the inner rear edges
hoop = []
for i in range(9):
    a = math.pi * i / 8
    hoop.append((-math.cos(a) * (BX0 + 0.04), -0.95 - 0.25 * math.sin(a), TZ + 0.30 + 0.35 * math.sin(a)))
f.tube(hoop, 0.05, "M_Paint", seg=10)
for s in (-1, 1):                                # cylinders from the drum top to the inner top edges
    p0 = Vector((s * 0.20, -0.10, TZ + DR - 0.02)); p1 = Vector((s * (BX0 + 0.02), 0.45, TZ + BH - 0.05))
    d = (p1 - p0)
    f.cyl(p0, p0 + d * 0.55, 0.08, "M_Paint", seg=16)
    f.cyl(p0 + d * 0.55, p1, 0.042, "M_Rod", seg=12)
    f.cyl(p0 + d * 0.5, p0 + d * 0.6, 0.087, "M_Rubber", seg=16)
    f.box(p1, (0.10, 0.12, 0.10), "M_Paint", bevel=0.02)                     # rod-end clevis
    # latch dogs (T-handles) on the outer front edge and hinges on the top edge of each cover row
    xo = s * BX1
    for z in (TZ - 0.33, TZ + 0.33):
        f.cyl((xo + s * 0.02, YF + 0.02, z), (xo + s * 0.07, YF + 0.02, z), 0.016, "M_Paint", seg=6)
        f.cyl((xo + s * 0.07, YF + 0.02, z - 0.05), (xo + s * 0.07, YF + 0.02, z + 0.05), 0.012, "M_Paint", seg=6)
    xc = s * (BX0 + BX1) / 2
    for cx in (xc - 0.33, xc + 0.33):
        for z in (TZ + 0.60, TZ - 0.06):
            f.cyl((cx - 0.20, YF + 0.10, z), (cx + 0.20, YF + 0.10, z), 0.022, "M_Paint", seg=10)          # hinge pin
            for hx in (-0.15, 0.0, 0.15):
                f.box((cx + hx, YF + 0.09, z - 0.02), (0.035, 0.03, 0.05), "M_Paint", bevel=0.008)        # hinge knuckles
        for z in (TZ - 0.60, TZ + 0.06):
            f.box((cx, YF + 0.095, z), (0.055, 0.035, 0.035), "M_Paint", bevel=0.008)                     # bottom latch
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
