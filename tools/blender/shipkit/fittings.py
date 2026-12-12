# Shared ship kit: deck fittings that every ship carries (docs/workflows/ship-kit.md). Each one is the most
# critic-tested copy found in the ship builders (source named per function); sizes are real-world defaults in metres.
# Materials are the kit's standard names (M_Fit, M_FitDark, M_Metal, M_Black, M_Rubber, M_Red, M_White, M_Glass), so
# a ship's finish config only has to map them (shipkit/materials.py has defaults for all of them).
import math
import numpy as np
from mathutils import Vector
from .geo import Part, empty, fine, frame_from_normal, plate, sq, rail, root


def lifeline(part, pts, h=1.1, spacing=2.0, m="M_Fit"):
    """Deck-edge guard rail: stanchions, two wires, top rail (rail() with the thinner renhai sizes)."""
    seg = []
    for a, b in zip(pts[:-1], pts[1:]):
        a = Vector(a); b = Vector(b)
        n = max(1, int((b - a).length / spacing))
        for k in range(n):
            seg.append(a.lerp(b, k / n))
    seg.append(Vector(pts[-1]))
    for p in seg:
        part.cyl(p, p + Vector((0, 0, h)), 0.025, m, seg=4, cap0=False)
    for frac in (0.36, 0.68, 1.0):
        for a, b in zip(seg[:-1], seg[1:]):
            part.cyl(a + Vector((0, 0, h * frac)), b + Vector((0, 0, h * frac)), 0.014 if frac < 1 else 0.022,
                     m, seg=4, cap0=False, cap1=False)


def ladder(part, x, y, z0, z1, n, m="M_Fit"):
    """Vertical rung ladder on a wall (outward normal n), with stand-off brackets and grab rails 1 m above the top
    (taoe build_super)."""
    n = Vector(n); t = Vector((0, 0, 1)).cross(n).normalized()
    b = Vector((x, y, 0)) + n * 0.2
    for d in (-0.22, 0.22):
        part.cyl(b + t * d + Vector((0, 0, z0)), b + t * d + Vector((0, 0, z1 + 1.0)), 0.03, m, seg=6)
        for z in (z0 + 0.6, z1 - 0.4):
            part.cyl(b + t * d + Vector((0, 0, z)), b + t * d - n * 0.2 + Vector((0, 0, z)), 0.025, m, seg=4)
    for z in np.arange(z0 + 0.3, z1, 0.3):
        part.cyl(b - t * 0.22 + Vector((0, 0, z)), b + t * 0.22 + Vector((0, 0, z)), 0.018, m, seg=4)


def stair(part, p0, p1, width=0.8, m="M_Fit", rails=True):
    """Inclined ship's ladder (stair) from foot p0 to head p1: stringers, treads every 0.25 m rise, hand rails."""
    p0, p1 = Vector(p0), Vector(p1)
    run = Vector((p1.x - p0.x, p1.y - p0.y, 0))
    fwd = run.normalized() if run.length > 1e-6 else Vector((0, 1, 0))
    side = fwd.cross(Vector((0, 0, 1))).normalized()
    for s in (-1, 1):
        o = side * s * width / 2
        part.cyl(p0 + o, p1 + o, 0.04, m, seg=6)
        if rails:
            part.cyl(p0 + o + Vector((0, 0, 0.9)), p1 + o + Vector((0, 0, 0.9)), 0.025, m, seg=6)
            for q in (p0, p1):
                part.cyl(q + o, q + o + Vector((0, 0, 0.9)), 0.025, m, seg=6, cap0=False)
    n = max(2, int((p1.z - p0.z) / 0.25))
    for k in range(1, n):
        c = p0.lerp(p1, k / n)
        part.cyl(c - side * width / 2, c + side * width / 2, 0.035, m, seg=4)


def door(leaf, frame, c, n, w=0.7, h=1.8, m="M_Door", frame_m="M_Super"):
    """Weathertight door on a wall (outward normal n): leaf, raised frame, sill, three hinges, two dog levers
    (militia build_fittings; critic 3 there: flat slabs read as primitives). leaf/frame are Parts."""
    c = Vector(c); n = Vector(n).normalized()
    plate(leaf, c, n, sq(w, h), 0.05, m)
    t = Vector((0, 0, 1)).cross(n).normalized()
    up = Vector((0, 0, 1))
    for (dw, dh, ox, oz) in ((w + 0.16, 0.08, 0, h / 2 + 0.04), (0.08, h, w / 2 + 0.04, 0), (0.08, h, -w / 2 - 0.04, 0)):   # jambs butt the head (no overlap: cg52 geom check)
        plate(frame, c + t * ox + up * oz, n, sq(dw, dh), 0.07, frame_m)
    plate(frame, c - up * (h / 2 + 0.08), n, sq(w + 0.16, 0.16), 0.1, frame_m)
    for k in (-0.6, 0.0, 0.6):
        frame.cyl(c + t * (-w / 2 + 0.02) + up * (k * h / 2) + n * 0.06 - up * 0.07,
                  c + t * (-w / 2 + 0.02) + up * (k * h / 2) + n * 0.06 + up * 0.07, 0.025, "M_Metal", seg=8)
    for k in (-0.35, 0.35):
        frame.box(c + t * (w / 2 - 0.08) + up * (k * h) + n * 0.07, (0.03, 0.03, 0.14), "M_Metal")


def lifebuoy(part, c, n, R=0.32, r=0.06):
    """Ring buoy flat against a wall (normal n): torus with red / white quarters (renhai; critic 2: read as a ball)."""
    x, y, nn = frame_from_normal(n)
    c = Vector(c) + nn * (r + 0.01)
    for q in range(4):
        rings = []
        for k in range(5):
            a = (q + k / 4) * math.pi / 2 + math.pi / 4
            ctr = c + (x * math.cos(a) + y * math.sin(a)) * R
            rad = x * math.cos(a) + y * math.sin(a)
            rings.append([ctr + (rad * math.cos(b) + nn * math.sin(b)) * r for b in [2 * math.pi * j / 10 for j in range(10)]])
        part.rings(rings, "M_Red" if q % 2 else "M_White", cap0=False, cap1=False, smooth=True)


def raft(part, x, y, z, along_y=True):
    """Life raft canister (white, 1.3 x 0.6, two bands) in a cradle (shucha)."""
    d = Vector((0, 1, 0)) if along_y else Vector((1, 0, 0))
    c = Vector((x, y, z))
    part.box(c + Vector((0, 0, 0.08)), (0.7, 1.2, 0.16) if along_y else (1.2, 0.7, 0.16), "M_Fit")
    part.cyl(c + Vector((0, 0, 0.45)) - d * 0.65, c + Vector((0, 0, 0.45)) + d * 0.65, 0.3, "M_White", seg=14)
    for t in (-0.32, 0.32):
        p = c + Vector((0, 0, 0.45)) + d * t
        part.cyl(p - d * 0.03, p + d * 0.03, 0.315, "M_Red", seg=14)
    for t in (-0.66, 0.66):
        part.lathe([(0.3, 0.0), (0.15, 0.06), (0.0, 0.07)], c + Vector((0, 0, 0.45)) + d * t, "M_White", seg=14,
                   axis='Y', yaw=0 if along_y else 90, pitch=0 if t > 0 else 180)


def whip(part, x, y, z, L, r=0.05, m="M_Fit"):
    """Whip antenna on a short base (shucha)."""
    part.cyl((x, y, z), (x, y, z + 0.35), 0.12, m, seg=8)
    part.cyl((x, y, z + 0.35), (x, y, z + L), r, m, r1=0.018, seg=6)


def anchor(part, c, out, lean):
    """Stowed stockless anchor, crown down; c = shank foot, out = outward horizontal unit, lean = deg from vertical
    (renhai)."""
    up = Vector((0, 0, 1)); out = Vector(out); c = Vector(c)
    ax = (math.cos(math.radians(lean)) * up + math.sin(math.radians(lean)) * out).normalized()
    side = up.cross(out).normalized()
    top = c + ax * 1.35
    part.cyl(c, top, 0.13, "M_Black", r1=0.1, seg=10)
    part.lathe([(0.0, -0.06), (0.2, -0.06), (0.22, 0.06), (0.0, 0.08)], top + ax * 0.04, "M_Black", seg=12)
    part.cyl(c - side * 0.62, c + side * 0.62, 0.17, "M_Black", seg=12)
    for sg in (-1, 1):
        a = c + side * sg * 0.35
        b = c + side * sg * 0.78 + ax * 0.75
        part.cyl(a, b, 0.17, "M_Black", r1=0.05, seg=8)


def rhib(part, cx, cy, cz, L=8.5, B=2.7):
    """Rigid-hull inflatable boat on its chocks, bow +Y: hull, one continuous collar tube, console with windscreen,
    seat, engine cowl, A-frame (renhai)."""
    rings = []
    for k in range(13):
        t = k / 12
        y = cy - L / 2 + L * t
        hw = B / 2 * (1.0 if t < 0.65 else math.cos((t - 0.65) / 0.35 * math.pi / 2) ** 0.7 + 0.02)
        zk = cz - 0.55 + 0.35 * max(0, t - 0.6) ** 2 * 4
        rings.append([(cx, y, zk), (cx + hw * 0.7, y, cz - 0.25), (cx + hw, y, cz + 0.25), (cx - hw, y, cz + 0.25), (cx - hw * 0.7, y, cz - 0.25)])
    part.rings(rings, "M_Fit", smooth=True)
    path = []
    yb = cy + L / 2 - 1.6; rb = B / 2 - 0.15
    for k in range(9):
        path.append(Vector((cx - rb, cy - L / 2 + 0.25 + (yb - cy + L / 2 - 0.25) * k / 8, cz + 0.35)))
    for k in range(1, 12):
        a = math.pi - math.pi * k / 12
        path.append(Vector((cx + rb * math.cos(a), yb + 1.45 * math.sin(a), cz + 0.35 + 0.18 * math.sin(a))))
    for k in range(9):
        path.append(Vector((cx + rb, yb - (yb - cy + L / 2 - 0.25) * k / 8, cz + 0.35)))
    rings = []
    nrm = Vector((0, 0, 1))
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        sd = t.cross(nrm).normalized(); up_ = sd.cross(t).normalized()
        rr = 0.3 if 0 < i < len(path) - 1 else 0.22
        rings.append([p + (sd * math.cos(2 * math.pi * j / 12) + up_ * math.sin(2 * math.pi * j / 12)) * rr for j in range(12)])
    part.rings(rings, "M_Rubber", smooth=True)
    part.box((cx, cy + 0.2, cz + 0.55), (0.9, 0.8, 0.7), "M_Fit", bevel=0.1)
    part.box((cx, cy + 0.62, cz + 1.0), (0.85, 0.05, 0.35), "M_Glass", pitch=-25)
    part.box((cx, cy - 0.9, cz + 0.45), (0.7, 0.9, 0.5), "M_FitDark", bevel=0.12)
    part.box((cx, cy - L / 2 + 0.1, cz + 0.55), (0.55, 0.7, 0.75), "M_FitDark", bevel=0.15)
    for s_ in (-1, 1):
        part.cyl((cx + s_ * 0.9, cy - L / 2 + 1.0, cz + 0.4), (cx + s_ * 0.35, cy - L / 2 + 1.2, cz + 2.0), 0.04, "M_Metal", seg=6)
    part.cyl((cx - 0.35, cy - L / 2 + 1.2, cz + 2.0), (cx + 0.35, cy - L / 2 + 1.2, cz + 2.0), 0.04, "M_Metal", seg=6)


def navradar(name, base, bar_len=1.8, post=0.5, parent=None):
    """Small navigation radar: gearbox on a post, slotted white bar spinning about up (<name>_Rot) (jiangdao)."""
    e = empty(name, base, parent or root())
    p = Part(name + "_Base")
    p.cyl(base, Vector(base) + Vector((0, 0, post)), 0.16, "M_Fit", seg=12)
    p.box(Vector(base) + Vector((0, 0, post + 0.12)), (0.45, 0.4, 0.24), "M_Fit", bevel=0.04)
    fine(p.build(parent=e, pivot=base))
    rot = empty(name + "_Rot", Vector(base) + Vector((0, 0, post + 0.24)), e)
    q = Part(name + "_Bar")
    c = Vector(base) + Vector((0, 0, post + 0.38))
    q.box(c, (bar_len, 0.22, 0.26), "M_White", bevel=0.05)
    q.box(c + Vector((0, 0.115, 0)), (bar_len * 0.95, 0.02, 0.18), "M_FitDark")
    q.cyl(c - Vector((0, 0, 0.13)), c - Vector((0, 0, 0.15)), 0.1, "M_Fit", seg=10)
    fine(q.build(parent=rot, pivot=Vector(base) + Vector((0, 0, post + 0.24))))
    return e


def bollard(part, c, r=0.22, h=0.55, gap=0.75, yaw=0.0, m="M_Black"):
    """Double mooring bitt on a base plate."""
    c = Vector(c); a = math.radians(-yaw)
    ax = Vector((math.cos(a), math.sin(a), 0))
    part.box(c + Vector((0, 0, 0.04)), (gap + 2.6 * r, 2.6 * r, 0.08), m, yaw=yaw)
    for s in (-1, 1):
        p = c + ax * s * gap / 2
        part.lathe([(r, 0.08), (r, h * 0.8), (r * 1.25, h * 0.85), (r * 1.25, h), (0.0, h)], p, m, seg=14)   # on the plate
