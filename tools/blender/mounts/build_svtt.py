# Mark 32 triple 324 mm SVTT. Origin at deck flange, +Y forward, train about Z.
# Build through run_mount.py / build.sh; refs docs/reference/mounts/svtt/.
import json
import math
import bpy
from mathutils import Vector
from mountlib import Part, empty, fine, root, bolt_ring, smooth_path

R = root()
Y0, Y1 = -1.65, 1.75
R_TUBE = 0.20
TUBES = [(-0.34, 1.04), (0.34, 1.04), (0.0, 1.43)]


def beam(part, p0, p1, width=0.045, depth=None, material="M_Paint"):
    p0, p1 = Vector(p0), Vector(p1)
    axis = (p1 - p0).normalized()
    x_axis = axis.orthogonal().normalized()
    y_axis = axis.cross(x_axis).normalized()
    hw = width * 0.5
    hd = hw if depth is None else depth * 0.5
    offsets = [x_axis * hw + y_axis * hd, -x_axis * hw + y_axis * hd,
               -x_axis * hw - y_axis * hd, x_axis * hw - y_axis * hd]
    part.rings([[p0 + offset for offset in offsets], [p1 + offset for offset in offsets]], material)


def radial_gusset(part, angle, r0, r1, z0, z1, thickness=0.012, material="M_Paint"):
    radial = Vector((math.cos(angle), math.sin(angle), 0))
    tangent = Vector((-math.sin(angle), math.cos(angle), 0)) * thickness * 0.5
    tri = [radial * r0 + Vector((0, 0, z0)), radial * r1 + Vector((0, 0, z1)),
           radial * (r0 - 0.055) + Vector((0, 0, z0))]
    part.rings([[p - tangent for p in tri], [p + tangent for p in tri]], material)


def safety_grip(part, center, width=0.10, height=0.065, radius=0.008):
    x, y, z = center
    points = [(x - width / 2, y, z), (x - width / 2, y, z + height * 0.75),
              (x - width * 0.35, y, z + height), (x + width * 0.35, y, z + height),
              (x + width / 2, y, z + height * 0.75), (x + width / 2, y, z)]
    part.tube(smooth_path(points, sub=4), radius, "M_SafetyRed", seg=8)


# Fixed flared foundation and radial plate ribs.
b = Part("MOUNT_Base")
b.lathe([(0.575, 0.0), (0.575, 0.040), (0.555, 0.060), (0.510, 0.090),
         (0.435, 0.510), (0.460, 0.535), (0.460, 0.600), (0.0, 0.600)],
        (0, 0, 0), "M_Paint", seg=48)
b.lathe([(0.460, 0.545), (0.466, 0.552), (0.466, 0.575), (0.460, 0.582)],
        (0, 0, 0), "M_PaintDark", seg=48)
for k in range(16):
    radial_gusset(b, 2 * math.pi * k / 16, 0.545, 0.438, 0.075, 0.510)
b.cyl((0, -0.40, 0.34), (0, -0.50, 0.34), 0.052, "M_PaintDark", seg=20)
b.cyl((0, -0.50, 0.34), (0, -0.535, 0.34), 0.036, "M_Rubber", seg=20)
b.build(parent=R)

bf = Part("MOUNT_BaseHardware")
bolt_ring(bf, (0, 0, 0.058), (0, 0, 1), 0.525, 16, 0.014, 0.018, m="M_Rod")
for k in range(16):
    a = 2 * math.pi * (k + 0.5) / 16
    x, y = 0.525 * math.cos(a), 0.525 * math.sin(a)
    bf.cyl((x, y, 0.051), (x, y, 0.059), 0.022, "M_PaintDark", seg=16)
fine(bf.build(parent=R))

# Rotating bearing, cradle, and positive structural support into all three tubes.
c = Part("MOUNT_Cradle")
c.lathe([(0.455, 0.600), (0.475, 0.615), (0.500, 0.660), (0.500, 0.705),
         (0.465, 0.725), (0.0, 0.725)], (0, 0, 0), "M_Paint", seg=48)
c.lathe([(0.472, 0.605), (0.482, 0.615), (0.482, 0.635), (0.472, 0.645)],
        (0, 0, 0), "M_Barrel", seg=48)
for y in (-1.03, 0.95):
    c.box((0, y, 0.790), (1.01, 0.18, 0.17), "M_Paint", bevel=0.018)
    for x in (-0.38, 0.38):
        c.box((x, y, 0.800), (0.075, 0.16, 0.24), "M_Paint", bevel=0.010)
        beam(c, (x, y, 0.86), (0, y, 1.245), width=0.050, depth=0.040)
    c.box((0, y, 1.005), (0.12, 0.16, 0.55), "M_Paint", bevel=0.012)
    for side in (-1, 1):
        tri = [(side * 0.06, y - 0.075, 0.86), (side * 0.29, y - 0.075, 0.86),
               (side * 0.06, y - 0.075, 1.20)]
        c.rings([tri, [(x, y + 0.075, z) for x, _, z in tri]], "M_Paint")
c.box((0, -0.10, 0.77), (0.64, 2.15, 0.10), "M_Paint", bevel=0.016)
train = empty("MOUNT_Train", (0, 0, 0), R)
c.build(parent=train)

# Pressure tubes, domed closures, reinforcement bands, and recognizable door grips.
t = Part("MOUNT_Tubes")
for tube_index, (x, z) in enumerate(TUBES):
    t.cyl((x, Y0, z), (x, Y1, z), R_TUBE, "M_Paint", seg=48, cap0=False, cap1=False)
    t.lathe([(0.200, 0.0), (0.198, 0.025), (0.182, 0.070), (0.145, 0.120),
             (0.085, 0.155), (0.0, 0.175)], (x, Y0, z), "M_Paint", seg=48, axis='Y', yaw=180)
    t.lathe([(0.215, 0.0), (0.215, 0.030), (0.202, 0.060), (0.180, 0.105),
             (0.135, 0.150), (0.070, 0.180), (0.0, 0.195)],
            (x, Y1 + 0.025, z), "M_PaintDark", seg=48, axis='Y')
    t.lathe([(0.205, -0.075), (0.224, -0.065), (0.224, 0.040), (0.205, 0.050)],
            (x, Y1, z), "M_Paint", seg=48, axis='Y')
    t.lathe([(0.211, 0.043), (0.216, 0.048), (0.216, 0.057), (0.211, 0.062)],
            (x, Y1, z), "M_Rubber", seg=48, axis='Y')
    for band_y in (-1.12, 0.63):
        t.lathe([(0.201, 0.0), (0.214, 0.006), (0.214, 0.043), (0.201, 0.050)],
                (x, band_y, z), "M_Paint", seg=48, axis='Y')
    t.box((x, Y0 - 0.176, z), (0.24, 0.045, 0.040), "M_PaintDark", bevel=0.006)
    for side in (-1, 1):
        t.box((x + side * 0.105, Y0 - 0.145, z), (0.032, 0.075, 0.080),
              "M_Paint", bevel=0.005)
    for angle_deg in (0, 60, 120, 180, 240, 300):
        a = math.radians(angle_deg)
        gx, gz = x + 0.120 * math.sin(a), z + 0.120 * math.cos(a)
        t.box((gx, Y1 + 0.172, gz), (0.034, 0.026, 0.072), "M_Paint",
              roll=angle_deg, bevel=0.006)
    t.cyl((x, Y1 + 0.213, z), (x, Y1 + 0.245, z), 0.035, "M_Barrel", seg=24)
    t.cyl((x, Y1 + 0.244, z), (x, Y1 + 0.253, z), 0.020, "M_Rod", seg=20)
    t.cyl((x - 0.224, Y1 - 0.005, z - 0.090), (x - 0.224, Y1 - 0.005, z + 0.090),
          0.015, "M_Rod", seg=16)
    t.box((x + 0.224, Y1 + 0.005, z), (0.028, 0.055, 0.105), "M_PaintDark", bevel=0.005)

# Distinctive long manual latch lever on the lower-starboard closure.
t.cyl((0.575, Y1 + 0.005, 0.93), (0.610, Y1 + 0.015, 0.55), 0.013, "M_Rod", seg=16)
t.cyl((0.610, Y1 + 0.015, 0.55), (0.635, Y1 + 0.020, 0.51), 0.018, "M_Barrel", seg=16)
t.build(parent=train)

# Gauges, valve blocks, electronics enclosures, handles, and smooth cable looms.
e = Part("MOUNT_Equipment")
for index, (x, z) in enumerate(TUBES):
    # Gauge supports grow directly out of the forward collar.
    for dx in (-0.045, 0.045):
        e.cyl((x + dx, Y1 + 0.025, z + 0.195), (x + dx, Y1 + 0.135, z + 0.285),
              0.009, "M_PaintDark", seg=12)
    e.cyl((x, Y1 + 0.105, z + 0.315), (x, Y1 + 0.215, z + 0.315),
          0.052, "M_Barrel", seg=28)
    e.cyl((x, Y1 + 0.212, z + 0.315), (x, Y1 + 0.225, z + 0.315),
          0.047, "M_Rod", seg=28)
    e.cyl((x, Y1 + 0.225, z + 0.315), (x, Y1 + 0.228, z + 0.315),
          0.040, "M_PaintEO", seg=28)
    handle = [(x - 0.070, Y1 + 0.12, z + 0.255), (x - 0.078, Y1 + 0.13, z + 0.405),
              (x + 0.078, Y1 + 0.13, z + 0.405), (x + 0.070, Y1 + 0.12, z + 0.255)]
    e.tube(smooth_path(handle, sub=5), 0.009, "M_PaintDark", seg=8)

    # Rounded electronics box with a separate lid and red safety grip.
    e.box((x, 0.93, z + 0.245), (0.255, 0.43, 0.145), "M_Paint", bevel=0.024)
    e.box((x, 0.93, z + 0.323), (0.272, 0.445, 0.035), "M_PaintDark", bevel=0.012)
    safety_grip(e, (x + 0.065, 1.055, z + 0.343), width=0.10, height=0.050, radius=0.007)
    for dy in (-0.14, 0.14):
        e.cyl((x - 0.145, 0.93 + dy, z + 0.265), (x - 0.165, 0.93 + dy, z + 0.265),
              0.021, "M_PaintDark", seg=16)

    # Paired pneumatic valve housings and T-handles farther down the tube.
    e.box((x, 0.12, z + 0.215), (0.26, 0.58, 0.085), "M_PaintDark", bevel=0.015)
    for dy in (-0.16, 0.16):
        e.cyl((x, 0.12 + dy, z + 0.245), (x, 0.12 + dy, z + 0.370),
              0.040, "M_Paint", seg=20)
        e.cyl((x - 0.065, 0.12 + dy, z + 0.373), (x + 0.065, 0.12 + dy, z + 0.373),
              0.013, "M_Rod", seg=16)
    safety_grip(e, (x + 0.095, 0.27, z + 0.235), width=0.075, height=0.065, radius=0.007)

    # Smooth upper cable loom, terminating at real fittings on the equipment platform.
    cable = [(x - 0.11, 1.04, z + 0.27), (x - 0.17, 0.63, z + 0.35),
             (x - 0.17, -0.23, z + 0.33), (x - 0.10, -0.52, z + 0.20)]
    e.tube(smooth_path(cable, sub=7), 0.012, "M_Rubber", seg=8)
    for dy in (0.61, -0.22):
        e.box((x - 0.17, dy, z + 0.315), (0.040, 0.030, 0.035), "M_PaintDark", bevel=0.004)

# Additional outer electronics enclosures on the two lower tubes.
for side in (-1, 1):
    x = side * 0.34 + side * 0.205
    e.box((x, 0.77, 1.13), (0.13, 0.40, 0.19), "M_Paint", bevel=0.020)
    e.box((x + side * 0.072, 0.77, 1.13), (0.025, 0.41, 0.20), "M_PaintDark", bevel=0.008)
e.build(parent=train)

# Fine geometry: repeated fasteners, lid screws, gauge needles, and dial ticks.
f = Part("MOUNT_Detail")
for index, (x, z) in enumerate(TUBES):
    bolt_ring(f, (x, Y1 + 0.085, z), (0, 1, 0), 0.211, 16, 0.0075, 0.012, m="M_Rod")
    for angle_deg in (45, 135, 225, 315):
        a = math.radians(angle_deg)
        radial = Vector((math.cos(a), 0, math.sin(a)))
        for step in range(15):
            y = Y0 + 0.20 + step * 0.215
            p = Vector((x, y, z)) + radial * 0.200
            f.cyl(p, p + radial * 0.006, 0.0055, "M_PaintDark", seg=6)
    for dx in (-0.105, 0.105):
        for dy in (-0.175, 0.175):
            f.cyl((x + dx, 0.93 + dy, z + 0.338), (x + dx, 0.93 + dy, z + 0.348),
                  0.007, "M_Rod", seg=6)
    gauge_center = Vector((x, Y1 + 0.232, z + 0.315))
    f.cyl(gauge_center, gauge_center + Vector((0.019, 0, 0.022)), 0.0022, "M_SafetyRed", seg=6)
    for tick in range(10):
        a = math.radians(-125 + tick * 250 / 9)
        p = gauge_center + Vector((0.032 * math.sin(a), 0, 0.032 * math.cos(a)))
        q = gauge_center + Vector((0.036 * math.sin(a), 0, 0.036 * math.cos(a)))
        f.cyl(p, q, 0.0015, "M_Barrel", seg=6)
fine(f.build(parent=train))

# Existing TorpedoLauncher looks up un-padded suffixes _1..3.
for index, (x, z) in enumerate(TUBES):
    empty(f"MOUNT_Muzzle_{index + 1}", (x, Y1 + 0.265, z), train)

# Purpose-built far silhouettes: automatic decimation is unreliable on the many small closed fittings.
fb = Part("MOUNT_BaseLod_Far")
fb.lathe([(0.575, 0.0), (0.575, 0.04), (0.51, 0.09), (0.435, 0.51),
          (0.46, 0.55), (0.46, 0.60), (0.0, 0.60)], (0, 0, 0), "M_Paint", seg=12)
fb.build(parent=R)
ft = Part("MOUNT_TrainLod_Far")
ft.lathe([(0.46, 0.60), (0.50, 0.66), (0.50, 0.72), (0.0, 0.72)], (0, 0, 0), "M_Paint", seg=12)
ft.box((0, -0.04, 0.79), (1.0, 2.20, 0.16), "M_Paint")
ft.box((0, -0.04, 1.00), (0.12, 2.10, 0.48), "M_Paint")
for x, z in TUBES:
    ft.cyl((x, Y0, z), (x, Y1, z), R_TUBE, "M_Paint", seg=10, cap0=False, cap1=False)
    ft.lathe([(0.20, 0.0), (0.14, 0.11), (0.0, 0.175)], (x, Y0, z),
             "M_Paint", seg=10, axis='Y', yaw=180)
    ft.lathe([(0.215, 0.0), (0.14, 0.12), (0.0, 0.20)], (x, Y1, z),
             "M_PaintDark", seg=10, axis='Y')
ft.build(parent=train)

R["limits"] = json.dumps([-90, 90, 0, 0])
R["preview_h"] = 0.92
R["preview_d"] = 7.0
