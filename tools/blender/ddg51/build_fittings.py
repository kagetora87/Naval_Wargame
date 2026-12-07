# DDG-51 Flight IIA fittings (spec 4): weapons and sensors as rigged pivot parts, mast, stacks, boats,
# deck gear, lifelines, nets, anchors. Every moving part has its origin on its axis; mounts are built
# facing the bow (+Y) and the game rig's StowYaw turns the ones that stow another way.
import math
import numpy as np
from mathutils import Vector, Matrix
import bpy
from ddglib import Part, empty, deck_z, HB_DE, hull_hb, rotm, offset_poly

ROOT = bpy.data.objects["DDG51"]
T10 = math.tan(math.radians(10))
FINE = []          # names of small parts the game hides beyond 450 m (stored as custom property)


def fine(ob):
    ob["fine"] = 1
    FINE.append(ob.name)
    return ob


def frame_from_normal(n, up=Vector((0, 0, 1))):
    n = Vector(n).normalized()
    x = up.cross(n)
    if x.length < 1e-6:
        x = Vector((1, 0, 0))
    x.normalize()
    y = n.cross(x).normalized()
    return x, y, n


def plate(part, c, n, poly, thick, m, up=Vector((0, 0, 1)), m_edge=None):
    """Flat panel lying on a plane (centre c, outward normal n), outline poly in local (u, v) metres."""
    x, y, nn = frame_from_normal(n, up)
    c = Vector(c)
    back = [c + x * u + y * v for u, v in poly]
    front = [p + nn * thick for p in back]
    part.rings([back, front], m)


def octagon(across):
    a = across / 2; b = a * math.tan(math.pi / 8)
    return [(b, -a), (a, -b), (a, b), (b, a), (-b, a), (-a, b), (-a, -b), (-b, -a)]


def mount(name, base, parent=ROOT):
    return empty(name, base, parent)


def chamfer_face(y_a, x_a, y_b, x_b, z0, z1, lean=10.0, side=1):
    """Plane of a deckhouse chamfer face between base corners (x_a, y_a) and (x_b, y_b), walls leaning
    inward by `lean` (normal to the wall line in plan). Returns (point at base mid, outward normal)."""
    A = Vector((side * x_a, y_a, z0)); B = Vector((side * x_b, y_b, z0))
    e = (B - A).normalized()
    out = Vector((e.y, -e.x, 0)) if side > 0 else Vector((-e.y, e.x, 0))
    if out.dot(Vector((side * 1.0, 0, 0))) < 0 and abs(out.x) > 1e-3:
        out = -out
    t = math.tan(math.radians(lean))
    # the deckhouse loft moves every wall's top inboard in x only (ylr), so a chamfer face leans along x,
    # not along its own normal; follow that plane or the top half of a panel sinks into the wall
    up = Vector((-side * t, 0, 1)).normalized()
    n = e.cross(up).normalized()
    if n.dot(out) < 0:
        n = -n
    return (A + B) / 2, n, up, e


# ================================================================== Mk 45 Mod 4 5"/62 gun
gy = 56.0; gz = deck_z(gy) + 0.12
mount("Mk45", (0, gy, gz))
tr = Part("Mk45_Train")
tr.lathe([(1.55, 0.0), (1.55, 0.25), (1.45, 0.32), (1.45, 0.8), (0.0, 0.8)], (0, gy, gz), "M_Fit", seg=32)
# faceted low-observable shield, lofted fore-aft: vertical lower sides, inward chamfers, flat roof
def shield_ring(yl, w, zb, zt, chin=0.0):
    h = zt - zb
    return [(-w, gy + yl, gz + zb), (w, gy + yl, gz + zb), (w, gy + yl, gz + zb + h * 0.42),
            (w * 0.62, gy + yl, gz + zt), (-w * 0.62, gy + yl, gz + zt), (-w, gy + yl, gz + zb + h * 0.42)]
tr.rings([shield_ring(-2.35, 1.55, 1.25, 3.25), shield_ring(-2.1, 1.65, 0.8, 3.3), shield_ring(0.9, 1.65, 0.8, 3.3),
          shield_ring(1.75, 1.3, 0.85, 2.85), shield_ring(2.3, 0.62, 1.05, 2.05)], "M_Fit")
# access door with hinges and handle on the port side (ref3)
dx = -1.66
tr.box((dx - 0.02, gy - 0.6, gz + 1.55), (0.04, 0.75, 1.1), "M_Fit")
for hz in (0.85, 1.25, 1.65):
    tr.cyl((dx - 0.05, gy - 0.98, gz + hz + 0.24), (dx - 0.05, gy - 0.98, gz + hz + 0.36), 0.035, "M_Fit", seg=6)
tr.box((dx - 0.07, gy - 0.3, gz + 1.55), (0.05, 0.06, 0.22), "M_Black")
# rear overhang lip and breech hatch outline
tr.box((0, gy - 2.36, gz + 2.3), (2.2, 0.05, 1.2), "M_Fit")
tr.build(parent=bpy.data.objects["Mk45"], pivot=(0, gy, gz))
el = Part("Mk45_Elev")
ty, tz = gy + 1.2, gz + 1.85
el.lathe([(0.0, 0.0), (0.22, 0.0), (0.22, 1.6), (0.2, 1.65), (0.2, 4.5), (0.17, 7.8), (0.185, 7.82), (0.185, 7.95), (0.13, 7.95), (0.13, 7.9)],
         (0, ty, tz), "M_Fit", seg=16, axis='Y')
el.lathe([(0.0, -0.2), (0.32, -0.2), (0.32, 1.1), (0.24, 1.25), (0.0, 1.25)], (0, ty, tz), "M_Metal", seg=16, axis='Y')
elob = el.build(parent=bpy.data.objects["Mk45_Train"], pivot=(0, ty, tz))
empty("Mk45_Muzzle", (0, ty + 7.95, tz), elob)

# ================================================================== Mk 41 VLS
def vls(prefix, cy, rows_mod, top_z, coaming=None):
    """rows_mod: modules fore-aft (each 2 cell rows), 2 modules abreast (8 cells across)."""
    p = Part(prefix + "_Deck")
    pitch = 0.78
    mod_w = 4 * pitch + 0.1; mod_l = 2 * pitch + 0.5
    W = 2 * mod_w + 0.2; L = rows_mod * mod_l + 0.2
    if coaming:
        z0 = deck_z(cy - L / 2 - 0.35) - 0.12
        pl = [(-W / 2 - 0.35, cy - L / 2 - 0.35), (W / 2 + 0.35, cy - L / 2 - 0.35), (W / 2 + 0.35, cy + L / 2 + 0.35), (-W / 2 - 0.35, cy + L / 2 + 0.35)]
        p.prism(pl, z0, top_z, "M_Fit", lean=4)
        # walkway lip and warning placard on the aft face (ref3)
        p.box((0, cy - L / 2 - 0.33, top_z - 0.45), (1.0, 0.04, 0.4), "M_Red")
    else:
        pl = [(-W / 2, cy - L / 2), (W / 2, cy - L / 2), (W / 2, cy + L / 2), (-W / 2, cy + L / 2)]
        p.prism(pl, top_z - 0.3, top_z, "M_Fit")
    n = 0
    cells = []
    for r in range(rows_mod):
        my = cy - L / 2 + 0.1 + mod_l * (r + 0.5)
        for mx in (-mod_w / 2 - 0.05, mod_w / 2 + 0.05):
            # uptake hatch strip between the two cell rows
            p.box((mx, my, top_z + 0.03), (4 * pitch - 0.1, 0.42, 0.06), "M_VLS", bevel=0.02)
            for rr, oy in ((0, -(pitch / 2 + 0.25)), (1, pitch / 2 + 0.25)):
                for k in range(4):
                    x = mx + (k - 1.5) * pitch
                    yy = my + oy
                    p.box((x, yy, top_z + 0.05), (0.68, 0.68, 0.1), "M_VLS", bevel=0.04, taper=(0.96, 0.96))
                    # hinge on the outboard edge, two lugs
                    p.box((x + math.copysign(0.36, mx), yy, top_z + 0.07), (0.05, 0.5, 0.08), "M_Metal")
                    cells.append((x, yy, top_z + 0.1))
    ob = p.build(parent=ROOT)
    cells.sort(key=lambda c: (-c[1], c[0]))
    for i, c in enumerate(cells):
        empty(f"{prefix}_Cell_{i + 1:02d}", c, ob)
    return ob

vls("VLS_Fwd", 45.2, 2, deck_z(45.2) + 0.6, coaming=deck_z(45.2) - 0.1)
vls("VLS_Aft", -42.0, 4, 9.45)

# ================================================================== SPY-1D(V) array faces on the SPY block chamfers
spy = Part("SPY_Faces")
C = 3.7
faces = [("FwdS", 29.3, 7.6, 33.0, 7.6 - C, 14.6, 1), ("FwdP", 29.3, 7.6, 33.0, 7.6 - C, 14.6, -1),
         ("AftS", 16.0 + C, 7.6, 16.0, 7.6 - C, 16.9, 1), ("AftP", 16.0 + C, 7.6, 16.0, 7.6 - C, 16.9, -1)]
for nm, ya, xa, yb, xb, zc, s in faces:
    base, n, up, e = chamfer_face(ya, xa, yb, xb, 11.9, 17.2, side=s)
    c = base + up * ((zc - 11.9) / up.z)
    oct8 = octagon(4.3)
    plate(spy, c, n, offset_poly(oct8, -0.15), 0.05, "M_Fit", up=up)
    plate(spy, c + n * 0.05, n, oct8, 0.06, "M_SPY", up=up)
spy.build(parent=ROOT)

# ================================================================== CIWS (Phalanx 1B)
def ciws(name, base):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(0.75, 0.0), (0.75, 0.55), (0.62, 0.62), (0.62, 0.9), (0.0, 0.9)], base, "M_Fit", seg=20)
    for s in (-1, 1):   # cradle side arms
        t.box((bx + s * 0.62, by, bz + 1.55), (0.16, 0.8, 1.4), "M_Fit", bevel=0.05)
    t.box((bx - 0.55, by + 0.25, bz + 1.0), (0.4, 0.6, 0.5), "M_Fit", bevel=0.05)           # electronics enclosure
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 1.9
    e.dome((bx, by - 0.15, pz + 0.55), 0.52, 0.85, "M_Radome", skirt=1.35, seg=20)               # white radome over the search radar
    e.box((bx, by - 0.2, pz - 0.95), (0.9, 1.3, 0.55), "M_White", bevel=0.12)                    # ammo drum housing
    e.cyl((bx, by + 0.2, pz - 0.35), (bx, by + 1.55, pz - 0.35), 0.17, "M_Fit", r1=0.15, seg=12)  # barrel shroud
    for k in range(6):
        a = 2 * math.pi * k / 6
        e.cyl((bx + 0.07 * math.cos(a), by + 1.5, pz - 0.35 + 0.07 * math.sin(a)), (bx + 0.07 * math.cos(a), by + 1.75, pz - 0.35 + 0.07 * math.sin(a)), 0.022, "M_Metal", seg=5)
    e.box((bx - 0.6, by + 0.35, pz - 0.2), (0.24, 0.45, 0.32), "M_FitDark", bevel=0.03)           # FLIR
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    empty(name + "_Muzzle", (bx, by + 1.75, pz - 0.35), eob)

ciws("CIWS_Aft", (0, -32.8, 12.8))
# forward CIWS (DDG-80 fit) on a pedestal at the front of the 02 level
ped = Part("CIWS_Fwd_Pedestal")
ped.rings([[(-1.7, y, 11.9), (1.7, y, 11.9), (1.45, y, 14.4), (-1.45, y, 14.4)] for y in (33.1, 36.4)], "M_Super")
plan = [(x, y + 35.0) for x, y in octagon(3.6)]
ped.rings([[(x, y, 14.3) for x, y in plan], [(x, y, 14.5) for x, y in plan]], "M_Super")
ped.build(parent=ROOT)
ciws("CIWS_Fwd", (0, 35.0, 14.5))

# ================================================================== SPG-62 illuminators
def spg62(name, base, stow_aft=False):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(0.65, 0.0), (0.65, 0.2), (0.45, 0.35), (0.4, 1.6), (0.0, 1.6)], base, "M_Fit", seg=16)
    for s in (-1, 1):
        t.box((bx + s * 0.95, by, bz + 2.1), (0.14, 0.45, 1.1), "M_Fit", bevel=0.04)          # yoke arms
    t.box((bx, by, bz + 1.6), (2.05, 0.45, 0.16), "M_Fit")
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 2.3
    prof = []
    for k in range(9):
        r = 1.15 * k / 8
        prof.append((r, 0.35 * (r / 1.15) ** 2))
    prof = [(0.0, 0.0)] + prof[1:]
    # dish: front surface (paraboloid) and a ribbed back
    e.lathe([(r, h + 0.0) for r, h in prof] + [(1.15, 0.43), (0.25, 0.0 - 0.15), (0.0, -0.18)], (bx, by - 0.1, pz), "M_Fit", seg=24, axis='Y')
    for k in range(4):
        a = 2 * math.pi * k / 4 + math.pi / 4
        e.cyl((bx + 1.05 * math.cos(a), by + 0.25, pz + 1.05 * math.sin(a)), (bx, by + 1.15, pz), 0.025, "M_Fit", seg=5)
    e.box((bx, by + 1.2, pz), (0.2, 0.25, 0.2), "M_Fit", bevel=0.03)                             # feed horn
    e.cyl((bx - 0.88, by - 0.1, pz), (bx + 0.88, by - 0.1, pz), 0.09, "M_Fit", seg=8)            # trunnion
    e.build(parent=tob, pivot=(bx, by, pz))

spg62("SPG62_Fwd", (0, 24.4, 21.2))
spg62("SPG62_Aft_P", (0, -27.45, 19.0))      # forward, upper of the tandem pair
spg62("SPG62_Aft_S", (0, -29.95, 16.8))      # aft, lower

# forward director pedestal on the bridge roof
dp = Part("Director_Fwd_Pedestal")
dp.rings([[(-2.3, y, 19.8), (2.3, y, 19.8), (2.0, y, 21.2), (-2.0, y, 21.2)] for y in (22.0, 26.8)], "M_Super")
dp.build(parent=ROOT)

# ================================================================== mast (aft-raked tripod)
RAKE = math.radians(12)
def pole_at(z, foot=Vector((0, 14.6, 20.5))):
    return Vector((0, foot.y - (z - foot.z) * math.tan(RAKE), z))
mp = Part("Mast")
foot = Vector((0, 14.6, 20.5)); top = pole_at(40.0)
# main pole: rectangular, tapering, lofted along its axis
rings = []
for k in range(7):
    t = k / 6
    c = foot.lerp(top, t)
    w = 1.5 - 0.85 * t; d = 1.1 - 0.55 * t
    rings.append([c + Vector((sx * w, sy * d, 0)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
mp.rings(rings, "M_Super")
j30 = pole_at(30.0)
for s in (-1, 1):
    mp.cyl((s * 2.6, 19.2, 19.9), j30 + Vector((s * 0.6, 0.2, 0)), 0.55, "M_Super", r1=0.38, seg=14)
# platforms with railings
for z, (hx, fy, ay) in ((25.0, (1.6, 1.9, 1.2)), (30.0, (1.9, 2.2, 1.3)), (36.0, (1.3, 1.6, 1.0))):
    c = pole_at(z)
    plan = [(-hx, c.y - ay), (hx, c.y - ay), (hx, c.y + fy - 0.5), (hx - 0.5, c.y + fy), (-hx + 0.5, c.y + fy), (-hx, c.y + fy - 0.5)]
    mp.rings([[(x, y, z - 0.12) for x, y in plan], [(x, y, z) for x, y in plan]], "M_Super")
# yardarms: box trusses, swept slightly aft, with braces back to the pole
for z, span in ((30.0, 6.5), (36.0, 4.5)):
    c = pole_at(z)
    for s in (-1, 1):
        a = c + Vector((s * 0.4, 0, 0.35)); b = Vector((s * span, c.y - 0.4, z + 0.35))
        ya = -math.degrees(math.atan2((b - a).y, (b - a).x))
        mp.box(((a + b) / 2), ((b - a).length, 0.3, 0.26), "M_Super", yaw=ya)
        mp.box(((a + b) / 2) + Vector((0, 0, -0.55)), ((b - a).length, 0.2, 0.18), "M_Super", yaw=ya)
        for k in range(1, 5):
            t0 = (k - 1) / 4; t1 = k / 4
            p0 = a.lerp(b, t0) + Vector((0, 0, -0.55 if k % 2 else 0)); p1 = a.lerp(b, t1) + Vector((0, 0, 0 if k % 2 else -0.55))
            mp.cyl(p0, p1, 0.04, "M_Super", seg=5)
        mp.cyl(c + Vector((0, 0, -2.2)), b + Vector((0, 0, -0.5)), 0.07, "M_Super", seg=6)
        # ESM / IFF antenna pods at the tips
        mp.cyl(b + Vector((0, 0, 0.1)), b + Vector((0, 0, 0.9)), 0.12, "M_Fit", seg=8)
mob = mp.build(parent=ROOT)
# white radome on the forward face (ref1) and the TACAN drum at the masthead
mr = Part("Mast_Fittings")
c = pole_at(34.0)
mr.box((0, c.y + 0.9, 33.6), (0.5, 1.2, 0.2), "M_Super")
mr.dome((0, c.y + 1.3, 33.7), 0.7, 0.75, "M_Radome", skirt=0.4)
mt = pole_at(40.0)
mr.cyl(mt, mt + Vector((0, 0, 3.0)), 0.16, "M_Super", r1=0.12, seg=10)
mr.lathe([(0.55, 0.0), (0.55, 0.55), (0.45, 0.62), (0.0, 0.62)], mt + Vector((0, 0, 3.0)), "M_Fit", seg=20)
mr.cyl(mt + Vector((0, 0, 3.62)), mt + Vector((0, 0, 6.0)), 0.04, "M_Metal", r1=0.015, seg=5)
fine(mr.build(parent=ROOT))
# rotating radars on the forward platforms
def spinner(name, base, width, height, depth=0.25):
    bx, by, bz = base
    mount(name, base)
    r = Part(name + "_Rot")
    r.cyl((bx, by, bz), (bx, by, bz + 0.45), 0.2, "M_Fit", seg=10)
    r.box((bx, by + 0.1, bz + 0.38 + height / 2), (width, depth, height), "M_Fit", bevel=0.05)
    r.box((bx, by - 0.25, bz + 0.38 + height / 2), (width * 0.3, 0.45, height * 0.6), "M_Fit")
    r.build(parent=bpy.data.objects[name], pivot=base)
c = pole_at(31.5)
spinner("SPS67", (0, c.y + 1.4, 30.0), 2.1, 0.45)
c = pole_at(25.0)
spinner("NavRadar", (0, c.y + 1.4, 25.0), 1.8, 0.2, depth=0.18)
# signal halyards from the yardarm tips down to the bridge roof, whips
hy = Part("Mast_Rigging")
for s in (-1, 1):
    b = Vector((s * 6.5, pole_at(30).y - 0.4, 29.9))
    hy.cyl(b, Vector((s * 4.5, 23.0, 20.2)), 0.012, "M_Metal", seg=3)
    b2 = Vector((s * 4.5, pole_at(36).y - 0.4, 35.9))
    hy.cyl(b2, Vector((s * 3.5, 22.0, 20.2)), 0.012, "M_Metal", seg=3)
    hy.cyl((s * 6.5, pole_at(30).y - 0.4, 30.9), (s * 6.6, pole_at(30).y - 0.4, 37.5), 0.03, "M_Fit", r1=0.012, seg=4)
for x, y, z in ((2.6, 4.4, 20.6), (-2.6, 4.4, 20.6), (2.6, -22.8, 19.8), (-2.6, -22.8, 19.8), (4.2, -24.0, 14.45), (-4.2, -24.0, 14.45)):
    hy.cyl((x, y, z), (x, y, z + 8.0), 0.035, "M_Fit", r1=0.012, seg=4)
fine(hy.build(parent=ROOT))

# ================================================================== stacks: uptake clusters and louvred intakes
st = Part("Stacks")
def bell(part, c, r):
    """Flared, ribbed exhaust bell (refs: ribbed trumpet uptakes): hollow, dark inside."""
    prof = [(r, 0.0), (r * 0.9, 0.7), (r * 0.92, 1.4), (r * 1.05, 2.1), (r * 1.2, 2.55), (r * 1.24, 2.7),
            (r * 1.12, 2.7), (r * 0.98, 2.2), (r * 0.82, 1.4), (r * 0.78, 1.0), (0.0, 1.0)]
    part.lathe(prof, c, "M_Exhaust", seg=24)
    cx, cy, cz = c
    for k in range(10):
        a = 2 * math.pi * (k + 0.5) / 10
        ca, sa = math.cos(a), math.sin(a)
        pts = [(rr + 0.04, h) for rr, h in prof[:5]]
        for (r0, h0), (r1, h1) in zip(pts[:-1], pts[1:]):
            part.cyl((cx + r0 * ca, cy + r0 * sa, cz + h0), (cx + r1 * ca, cy + r1 * sa, cz + h1), 0.05, "M_Exhaust", seg=4)
EXH = []
for cy, top in ((6.7, 20.6), (-20.3, 19.8)):
    # fore-aft triple: two gas-turbine bells with the smaller generator bell between them
    for dy, r in ((2.3, 1.0), (0.0, 0.68), (-2.3, 1.0)):
        bell(st, (0.0, cy + dy, top + 0.25), r)
        if r > 0.9:
            EXH.append((0.0, cy + dy, top + 2.95))
    plan = [(-2.0, cy - 3.9), (2.0, cy - 3.9), (2.4, cy - 3.3), (2.4, cy + 3.3), (2.0, cy + 3.9), (-2.0, cy + 3.9), (-2.4, cy + 3.3), (-2.4, cy - 3.3)]
    st.prism(plan, top - 0.05, top + 0.3, "M_Super", lean=8)
# louvred intake panels on the stack house sides (leaning with the wall, proud 0.06): (y0, y1, z0, z1, xb, zb)
for (y0, y1, z0, z1, xb, zb) in ((3.6, 9.8, 13.6, 18.4, 5.4, 9.0), (-23.4, -17.4, 15.2, 18.6, 5.0, 14.3),
                                  (-24.5, -13.0, 10.4, 13.2, 5.8, 6.2)):
    n = 3 if y1 - y0 < 8 else 4
    for s in (-1, 1):
        for k in range(n):
            yc = y0 + (y1 - y0) * (k + 0.5) / n
            zc = (z0 + z1) / 2
            xw = xb - T10 * (zc - zb)
            st.box((s * (xw + 0.03), yc, zc), (0.06, (y1 - y0) / n - 0.25, z1 - z0), "M_Louvre", roll=-s * 10)
st.build(parent=ROOT)
for i, (x, y, z) in enumerate(EXH):
    empty(f"Exhaust_GT_{i + 1}", (x, y, z), ROOT)

# ================================================================== domes, EW, decoys
dm = Part("Domes")
for x, y, z, r, h in ((4.6, 18.3, 19.9, 0.75, 1.0), (-4.6, 18.3, 19.9, 0.75, 1.0), (3.0, -12.6, 14.4, 0.5, 0.6), (-3.0, -12.6, 14.4, 0.5, 0.6)):
    dm.lathe([(0.35, 0.0), (0.35, 0.7), (0.0, 0.7)], (x, y, z), "M_Fit", seg=12)
    dm.dome((x, y, z + 0.7 + 0.9), r, h, "M_Radome", skirt=0.9, seg=24)
dm.build(parent=ROOT)
ew = Part("SLQ32")
for s in (-1, 1):
    wall = 7.6 - T10 * (15.5 - 11.9)
    ew.box((s * (wall + 0.6), 21.0, 13.6), (1.2, 2.4, 0.2), "M_Super")             # sponson
    ew.cyl((s * (wall + 0.9), 21.0, 13.5), (s * (wall + 0.15), 21.0, 12.4), 0.08, "M_Super", seg=6)
    # faceted enclosure: front face slopes, chamfered edges
    ew.rings([[(s * (wall + 0.05), y, 13.7), (s * (wall + 1.45), y, 13.7), (s * (wall + 1.2), y, 15.6), (s * (wall + 0.05), y, 15.9)] for y in (20.0, 22.0)], "M_Fit")
    ew.box((s * (wall + 1.32), 21.0, 14.65), (0.04, 1.8, 1.5), "M_FitDark", roll=-s * 7)
ew.build(parent=ROOT)
sr = Part("SRBOC")
for s in (-1, 1):
    for y in (8.0, 10.6):
        x = s * 7.3; z = 9.1
        sr.box((x, y, z + 0.25), (1.1, 1.1, 0.5), "M_Fit", bevel=0.08)
        for k in range(6):
            row = k // 3; col = k % 3
            ang = 45 if row == 0 else 60
            bx = x + (col - 1) * 0.3; by = y + (row - 0.5) * 0.45
            d = Vector((s * math.cos(math.radians(ang)), 0, math.sin(math.radians(ang))))
            p0 = Vector((bx, by, z + 0.45)); p1 = p0 + d * 1.1
            sr.cyl(p0, p1, 0.075, "M_Fit", seg=8, cap1=False)
            sr.cyl(p1 - d * 0.02, p1, 0.06, "M_Black", seg=8, cap0=False)
fine(sr.build(parent=ROOT))

# ================================================================== boats, davit, life rafts
def rhib(part, cx, cy, cz, L=7.0, B=2.6):
    rings = []; coll = []
    for k in range(13):
        t = k / 12
        y = cy - L / 2 + L * t
        bow = max(0.0, (t - 0.72) / 0.28)
        w = B / 2 * (1 - 0.85 * bow ** 1.8)
        dz = 0.35 * bow ** 2
        rings.append([(cx - w * 0.15, y, cz + 0.05 + dz), (cx + w * 0.15, y, cz + 0.05 + dz), (cx + w * 0.75, y, cz + 0.35 + dz),
                      (cx + w * 0.75, y, cz + 0.75 + dz), (cx - w * 0.75, y, cz + 0.75 + dz), (cx - w * 0.75, y, cz + 0.35 + dz)])
        coll.append((cx, y, w, cz + 0.85 + dz))
    part.rings(rings, "M_Fit", smooth=True)
    # rubber collar: tube following the gunwale round the bow
    path = [(c[0] + c[2] * 0.82, c[1], c[3]) for c in coll] + [(coll[-1][0], coll[-1][1] + 0.25, coll[-1][3])] + \
           [(c[0] - c[2] * 0.82, c[1], c[3]) for c in reversed(coll)]
    for a, b in zip(path[:-1], path[1:]):
        part.cyl(a, b, 0.24, "M_Rubber", seg=10, cap0=False, cap1=False)
    part.box((cx, cy + 0.6, cz + 1.15), (0.7, 0.6, 0.75), "M_Fit", bevel=0.08)                 # console
    part.box((cx, cy - L / 2 - 0.1, cz + 0.7), (0.35, 0.4, 0.9), "M_Black", bevel=0.06)         # outboard leg
    for yy in (cy - 1.8, cy + 1.6):                                                              # cradle saddles
        part.box((cx, yy, cz - 0.25), (B * 0.8, 0.25, 0.5), "M_Fit")

bt = Part("Boats")
# two RHIBs in cradles on the starboard 01 deck beside the aft deckhouse, davit between them
rhib(bt, 7.6, -23.4, 6.55)
rhib(bt, 7.6, -14.6, 6.55)
# life raft canister racks (white capsules, 4 per rack)
for x, y, z, side in ((8.9, -2.0, 6.25, 1), (-8.9, -6.4, 6.25, -1), (-8.9, -9.8, 6.25, -1), (8.0, -46.0, 9.1, 1), (-8.0, -46.0, 9.1, -1)):
    bt.box((x, y, z + 0.15), (0.9, 2.9, 0.3), "M_Fit")
    for k in range(4):
        yy = y - 1.2 + 0.8 * k
        bt.lathe([(0.0, -0.6), (0.18, -0.58), (0.3, -0.45), (0.3, 0.45), (0.18, 0.58), (0.0, 0.6)], (x, yy, z + 0.6), "M_White", seg=12, axis='Y', yaw=90)
fine(bt.build(parent=ROOT))
DV = (8.7, -19.0, 6.25)
mount("Davit_S", DV)
dv = Part("Davit_S_Train")
dx, dy, dz = DV
dv.lathe([(0.38, 0.0), (0.38, 0.3), (0.22, 0.4), (0.18, 3.6), (0.0, 3.6)], DV, "M_Fit", seg=12)
# jib stows fore-aft along the deck edge (pointing forward over the forward boat); trains outboard 0..180
dv.box((dx, dy + 2.1, 3.55 + dz), (0.35, 4.6, 0.42), "M_Fit", bevel=0.06)
dv.cyl((dx, dy + 0.4, dz + 2.4), (dx, dy + 1.8, dz + 3.4), 0.1, "M_Fit", seg=6)                  # brace
dv.lathe([(0.2, -0.1), (0.2, 0.1), (0.0, 0.1)], (dx, dy + 4.3, dz + 3.3), "M_Fit", seg=10, axis='Y')  # sheave
dv.cyl((dx, dy + 4.3, dz + 3.2), (dx, dy + 4.3, dz + 1.6), 0.015, "M_Metal", seg=3)
dv.build(parent=bpy.data.objects["Davit_S"], pivot=DV)

# ================================================================== Mk 32 torpedo tubes and Mk 38 guns
def torpedo(name, base, s):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(0.6, 0.0), (0.6, 0.15), (0.3, 0.25), (0.25, 0.75), (0.0, 0.75)], base, "M_Fit", seg=14)
    for k, (ox, oz) in enumerate(((-0.2, 1.0), (0.2, 1.0), (0.0, 1.35))):
        p0 = Vector((bx + ox, by - 1.6, bz + oz)); p1 = Vector((bx + ox, by + 1.8, bz + oz))
        t.cyl(p0, p1, 0.19, "M_Fit", seg=12)
        t.lathe([(0.19, 0.0), (0.2, 0.05), (0.14, 0.18), (0.0, 0.22)], p1, "M_Fit", seg=12, axis='Y')
        t.cyl(p0 + Vector((0, 0.5, 0)), p0 + Vector((0, 0.7, 0)), 0.22, "M_Fit", seg=12)
    t.box((bx, by, bz + 0.85), (0.8, 1.2, 0.2), "M_Fit")
    t.build(parent=bpy.data.objects[name], pivot=base)

torpedo("Torpedo_P", (-7.0, -33.6, 9.1), -1)
torpedo("Torpedo_S", (7.0, -33.6, 9.1), 1)

def mk38(name, base):
    bx, by, bz = base
    mount(name, base)
    t = Part(name + "_Train")
    t.lathe([(0.55, 0.0), (0.55, 0.12), (0.3, 0.2), (0.3, 1.05), (0.0, 1.05)], base, "M_Fit", seg=14)
    for s in (-1, 1):
        t.box((bx + s * 0.42, by, bz + 1.3), (0.1, 0.5, 0.6), "M_Fit")
    tob = t.build(parent=bpy.data.objects[name], pivot=base)
    e = Part(name + "_Elev")
    pz = bz + 1.45
    e.box((bx, by - 0.1, pz), (0.7, 1.1, 0.5), "M_Fit", bevel=0.08)
    e.cyl((bx, by + 0.6, pz), (bx, by + 2.6, pz), 0.045, "M_Metal", seg=8)
    e.cyl((bx, by + 0.4, pz), (bx, by + 1.1, pz), 0.08, "M_Fit", seg=8)
    e.box((bx, by - 0.85, pz), (0.5, 0.4, 0.35), "M_FitDark", bevel=0.05)                         # ammo box
    e.dome((bx - 0.4, by + 0.15, pz + 0.25), 0.16, 0.16, "M_FitDark", skirt=0.12, seg=12)        # EO sensor
    eob = e.build(parent=tob, pivot=(bx, by, pz))
    empty(name + "_Muzzle", (bx, by + 2.6, pz), eob)

# Mk 38s on raised gun tubs in the midships well (clear the lifelines at full depression)
mp38 = Part("Mk38_Pedestals")
for bx, by in ((-8.2, -3.2), (8.2, -6.5)):
    mp38.lathe([(1.05, 0.0), (1.05, 0.55), (0.0, 0.55)], (bx, by, 6.25), "M_Super", seg=20)
mp38.build(parent=ROOT)
# Mk 38 Mod 2 guns are swappable mount modules (tools/blender/mounts, kind mk38) fitted in game at these sockets,
# stowed facing outboard; the old built-in mk38() above is kept only for reference.
import sys as _sys, os as _os
_sys.path.insert(0, _os.path.join(_os.path.dirname(_os.path.abspath(__file__)), "..", "mounts"))
from mountlib import socket as _socket
_socket("Mk38_P", (-8.2, -3.2, 6.8), "mk38", yaw=-90, parent=ROOT)
_socket("Mk38_S", (8.2, -6.5, 6.8), "mk38", yaw=90, parent=ROOT)

# ================================================================== forecastle gear: anchors, windlasses, chain, bollards, chocks
fc = Part("Forecastle")
def anchor(part, c, yaw=0.0, roll=0.0):
    R = rotm(yaw, 0, roll); c = Vector(c)
    P = lambda x, y, z: c + R @ Vector((x, y, z))
    part.box(P(0, 0, 0.3), (0.28, 0.32, 1.75), "M_Black", yaw=yaw, roll=roll, bevel=0.06)                 # shank
    part.rings([[P(-1.0, -0.25, -1.15), P(1.0, -0.25, -1.15), P(0.6, -0.25, -0.5), P(-0.6, -0.25, -0.5)],
                [P(-1.0, 0.25, -1.15), P(1.0, 0.25, -1.15), P(0.6, 0.25, -0.5), P(-0.6, 0.25, -0.5)]], "M_Black")  # crown
    for s in (-1, 1):
        part.rings([[P(s * 0.6, -0.2, -0.9), P(s * 1.0, -0.2, -1.1), P(s * 0.95, -0.2, 0.1), P(s * 0.75, -0.2, 0.15)],
                    [P(s * 0.6, 0.2, -0.9), P(s * 1.0, 0.2, -1.1), P(s * 0.95, 0.2, 0.1), P(s * 0.75, 0.2, 0.15)]], "M_Black")  # flukes
# stem anchor in the pocket below the deck at the stem head, port bow anchor in the hawse
yS = 75.2; anchor(fc, (0.0, yS, 7.8), yaw=0, roll=0)
xa = hull_hb(66.0, 6.6) + 0.05
anchor(fc, (-xa - 0.15, 66.0, 6.6), yaw=90 + 12, roll=-8)
for (x, y) in ((-1.25, 62.5), (1.25, 62.5)):
    z = deck_z(y) + 0.12
    fc.lathe([(0.6, 0.0), (0.6, 0.1), (0.42, 0.2), (0.38, 0.75), (0.48, 0.85), (0.48, 0.95), (0.2, 1.0), (0.0, 1.0)], (x, y, z), "M_Fit", seg=18)
    fc.box((x, y + 1.0, z + 0.2), (1.1, 1.0, 0.4), "M_Fit", bevel=0.08)                         # chain stopper
fine(fc.build(parent=ROOT))
ch = Part("AnchorChain")
for (x0, y0, x1, y1) in ((-1.25, 62.5, 0.0, 74.0), (-1.25, 62.5, -2.7, 67.0)):
    n = int(math.hypot(x1 - x0, y1 - y0) / 0.42)
    for k in range(n):
        t = (k + 0.5) / n
        x = x0 + (x1 - x0) * t; y = y0 + (y1 - y0) * t
        z = deck_z(y) + 0.2
        yaw = math.degrees(math.atan2(x1 - x0, y1 - y0))
        if k % 2:
            ch.box((x, y, z), (0.08, 0.42, 0.28), "M_Metal", yaw=yaw, bevel=0.035)
        else:
            ch.box((x, y, z), (0.28, 0.42, 0.08), "M_Metal", yaw=yaw, bevel=0.035)
fine(ch.build(parent=ROOT))
bo = Part("Bollards")
for y in (66.0, 52.0, 40.5, -58.0, -71.0):
    for s in (-1, 1):
        x = s * (HB_DE(y) - 0.9) if y > 0 else s * (HB_DE(y) - 1.0)
        z = deck_z(y) + 0.02 + 0.10 * (1 - abs(x) / HB_DE(y))
        bo.box((x, y, z + 0.05), (0.6, 1.4, 0.1), "M_Fit")
        for dy in (-0.4, 0.4):
            bo.lathe([(0.2, 0.0), (0.2, 0.5), (0.26, 0.55), (0.26, 0.62), (0.0, 0.62)], (x, y + dy, z + 0.1), "M_Fit", seg=12)
        # closed chock in the gunwale beside each bollard
        xc = s * (HB_DE(y) - 0.25)
        bo.box((xc, y, z + 0.25), (0.25, 0.9, 0.5), "M_Fit", bevel=0.1)
fine(bo.build(parent=ROOT))

# ================================================================== lifelines (three wires on stanchions), flight deck nets
ll = Part("Lifelines")
def lifeline(pts, h=1.1, spacing=2.0):
    """pts: polyline of deck-edge points; stanchions every `spacing`, three wires."""
    seg = []
    for a, b in zip(pts[:-1], pts[1:]):
        a = Vector(a); b = Vector(b)
        n = max(1, int((b - a).length / spacing))
        for k in range(n):
            seg.append(a.lerp(b, k / n))
    seg.append(Vector(pts[-1]))
    for p in seg:
        ll.cyl(p, p + Vector((0, 0, h)), 0.025, "M_Fit", seg=4, cap0=False)
    for frac in (0.33, 0.66, 1.0):
        for a, b in zip(seg[:-1], seg[1:]):
            ll.cyl(a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac)), 0.012, "M_Metal", seg=3, cap0=False, cap1=False)
for s in (-1, 1):
    # forecastle, deckhouse front to the stem
    pts = [(s * (HB_DE(y) - 0.12), y, deck_z(y) + 0.05) for y in np.arange(35.0, 76.5, 3.0)]
    lifeline(pts)
    # 01 level walkway between the masses (top edge of the midships block)
    for y0, y1 in ((-52.6, -25.0), (0.0, 14.2)):
        pts = [(s * (HB_DE(y) - 0.2 - T10 * 2.85 - 0.08), y, 9.1) for y in np.linspace(y0, y1, int((y1 - y0) / 3) + 1)]
        lifeline(pts)
    # main deck edge along the midships well, and across the well ends on the 01 deck
    pts = [(s * (HB_DE(y) - 0.12), y, deck_z(y) + 0.05) for y in np.linspace(-25.0, 0.0, 9)]
    lifeline(pts)
    for y in (-25.08, 0.08):
        lifeline([(s * 6.2, y, 9.1), (s * (HB_DE(y) - 0.2 - T10 * 2.85 - 0.1), y, 9.1)])
    # 02 level ledge round the forward deckhouse
    pts = [(s * (HB_DE(y) - 0.2 - T10 * (12.15 - deck_z(y)) - 0.08), y, 12.0) for y in np.arange(14.6, 31.2, 3.0)]
    lifeline(pts, h=1.0)
    lifeline([(s * (7.4 - T10 * 3.0 - 0.08), y, 12.0) for y in np.linspace(1.8, 14.2, 5)], h=1.0)
fine(ll.build(parent=ROOT))
nt = Part("FlightDeck_Nets")
for s in (-1, 1):
    ys = np.arange(-57.0, -77.0, -3.0)
    for y0, y1 in zip(ys[:-1], ys[1:]):
        xa = HB_DE(y0) - 0.05; xb = HB_DE(y1) - 0.05
        out = Vector((s * math.sin(math.radians(15)), 0, math.cos(math.radians(15))))
        a = Vector((s * xa, y0, 3.65)); b = Vector((s * xb, y1, 3.65))
        nt.face([a, b, b + out * 1.5, a + out * 1.5], "M_Net")
        nt.cyl(a, a + out * 1.55, 0.04, "M_Fit", seg=5)
        nt.cyl(a + out * 1.5, b + out * 1.5, 0.03, "M_Fit", seg=4)
# stern edge
xs = np.linspace(-8.0, 8.0, 7)
for x0, x1 in zip(xs[:-1], xs[1:]):
    from ddglib import transom_y
    yt = transom_y(3.7) + 0.05
    out = Vector((0, -math.sin(math.radians(15)), math.cos(math.radians(15))))
    a = Vector((x0, yt, 3.65)); b = Vector((x1, yt, 3.65))
    nt.face([a, b, b + out * 1.5, a + out * 1.5], "M_Net")
    nt.cyl(a, a + out * 1.55, 0.04, "M_Fit", seg=5)
    nt.cyl(a + out * 1.5, b + out * 1.5, 0.03, "M_Fit", seg=4)
fine(nt.build(parent=ROOT))

# ================================================================== hangar roller doors (origin on the top edge) and frames
hd = Part("Hangar_Frames")
for s in (-1, 1):
    cx = s * 6.6
    hd.box((cx, -53.12, 8.6), (5.6, 0.25, 0.5), "M_Fit")
    for dx in (-2.8, 2.8):
        hd.box((cx + dx, -53.12, 6.1), (0.3, 0.25, 4.9), "M_Fit")
    for dx in (-1.6, 0.0, 1.6):
        hd.box((cx + dx, -53.1, 8.95), (0.5, 0.2, 0.16), "M_White")                              # flood lights
hd.box((0, -53.05, 7.0), (2.4, 0.1, 0.9), "M_Glass")                                             # LSO station window
hd.build(parent=ROOT)
for s, nm in ((-1, "Hangar_Door_P_Roll"), (1, "Hangar_Door_S_Roll")):
    cx = s * 6.6
    d = Part(nm)
    for k in range(7):
        z1 = 8.35 - k * 0.675; z0 = z1 - 0.66
        d.box((cx, -52.75, (z0 + z1) / 2), (5.0, 0.12, 0.66), "M_Fit", bevel=0.03)
    d.build(parent=ROOT, pivot=(cx, -52.75, 8.35))


# ================================================================== watertight doors and hatches on the deckhouse walls
dr = Part("Doors")
def wall_door(s, y, xb, z0, zd, lean=10.0, w=0.9, h=1.85):
    """Door on a side wall leaning inboard by `lean`; xb = wall half-width at z0; zd = door sill height."""
    t = math.tan(math.radians(lean))
    zc = zd + h / 2
    x = xb - t * (zc - z0)
    n = Vector((s * math.cos(math.radians(lean)), 0, math.sin(math.radians(lean))))
    up = Vector((-s * math.sin(math.radians(lean)), 0, math.cos(math.radians(lean))))
    c = Vector((s * x, y, zc))
    r = 0.12
    rounded = []
    for cx, cy, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for k in range(3):
            a = math.radians(a0 + 45 * k)
            rounded.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    plate(dr, c, n, offset_poly(rounded, -0.07), 0.03, "M_Fit", up=up)          # frame
    plate(dr, c + n * 0.03, n, rounded, 0.03, "M_Fit", up=up)                     # leaf
    for dv in (-0.55, 0.0, 0.55):                                                 # dogs / handles
        hp = c + n * 0.06 + up * dv + Vector((0, 0.32, 0))
        dr.box(hp, (0.06, 0.16, 0.05), "M_Metal")
for s_ in (-1, 1):
    for y in (6.0, 24.0):
        dz = deck_z(y)
        wall_door(s_, y, HB_DE(y) - 0.20, dz - 0.15, dz + 0.25)
    for y in (-30.0, -33.0):
        wall_door(s_, y, HB_DE(y) - 0.20, 6.25, 6.6, w=0.85, h=1.75)
    wall_door(s_, -27.6, 5.8, 6.2, 9.2)
# hatch and ladder on the SPY block side up to the bridge wings
for s_ in (-1, 1):
    x = 7.6 - T10 * (13.0 - 11.9)
    for k in range(9):
        z = 12.4 + k * 0.5
        xw = 7.6 - T10 * (z - 11.9) + 0.18
        dr.cyl((s_ * xw, 22.3, z), (s_ * xw, 22.9, z), 0.025, "M_Metal", seg=5)
    for yy in (22.3, 22.9):
        dr.cyl((s_ * (7.6 - T10 * 0.5 + 0.18), yy, 12.2), (s_ * (7.6 - T10 * 4.6 + 0.18), yy, 16.6), 0.035, "M_Metal", seg=5)
dr.build(parent=ROOT)

import json
ROOT["fine_parts"] = json.dumps(FINE)
print("fittings done", len(FINE), "fine parts")
