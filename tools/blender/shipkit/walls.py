# Shared ship kit: pierced walls (shell plate along a plan path with real rounded-rectangle openings: gallery slots,
# colonnades, transom openings). First written for the Type 815 (type815lib.py, which keeps its own copy); see
# docs/workflows/ship-model-blender.md "Thirteenth ship".
import math
from mathutils import Vector


# ------------------------------------------------------------------ pierced walls
def rrect_gap(u, hole):
    """Open z interval of a rounded-rectangle opening at path position u, or None."""
    u0, u1, z0, z1, r = hole
    if u <= u0 or u >= u1:
        return None
    r = min(r, (u1 - u0) / 2, (z1 - z0) / 2)
    d = min(u - u0, u1 - u)
    e = r - math.sqrt(max(0.0, r * r - (r - d) ** 2)) if d < r else 0.0
    return (z0 + e, z1 - e)


def _qf(part, pts, m, want):
    """Quad with its normal turned towards `want`."""
    a, b, c = (Vector(p) for p in pts[:3])
    n = (b - a).cross(c - a)
    if n.dot(Vector(want)) < 0:
        pts = list(reversed(pts))
    part.face(pts, m)


def pierced_wall(part, path, inward, us, z0, z1, holes, t=0.2, m="M_Hull", reveal_m=None, caps=True):
    """Shell plate along a plan path with rounded-rect openings cut through it.
    path(u) -> (x, y) outer face, inward(u) -> unit (nx, ny) into the ship, us = sorted stations along u (fine near
    opening corners), z0/z1 = numbers or functions of u, holes = [(u0, u1, za, zb, r)]."""
    Z0 = z0 if callable(z0) else (lambda u: z0)
    Z1 = z1 if callable(z1) else (lambda u: z1)
    rm = reveal_m or m

    def P(u, z, inner):
        x, y = path(u)
        if inner:
            nx, ny = inward(u); x += nx * t; y += ny * t
        return (x, y, z)

    def solid(u):
        lo, hi = Z0(u), Z1(u)
        g = None
        for h in holes:
            g = rrect_gap(u, h) or g
        if g is None or g[0] >= hi or g[1] <= lo:
            return [(lo, hi)]
        out = []
        if g[0] > lo:
            out.append((lo, g[0]))
        if g[1] < hi:
            out.append((g[1], hi))
        return out

    prev = None
    for k in range(len(us) - 1):
        ua, ub = us[k], us[k + 1]
        um = 0.5 * (ua + ub)
        nx, ny = inward(um)
        out_n = (-nx, -ny, 0.0)
        segs = solid(um)
        lo_a, hi_a, lo_b, hi_b = Z0(ua), Z1(ua), Z0(ub), Z1(ub)
        for (sa, sb) in segs:
            # outer and inner faces; segment ends that are the wall's own top/bottom follow z0/z1 at each end
            za0 = lo_a if sa <= Z0(um) + 1e-6 else sa
            zb0 = lo_b if sa <= Z0(um) + 1e-6 else sa
            za1 = hi_a if sb >= Z1(um) - 1e-6 else sb
            zb1 = hi_b if sb >= Z1(um) - 1e-6 else sb
            _qf(part, [P(ua, za0, 0), P(ub, zb0, 0), P(ub, zb1, 0), P(ua, za1, 0)], m, out_n)
            _qf(part, [P(ua, za0, 1), P(ub, zb0, 1), P(ub, zb1, 1), P(ua, za1, 1)], m, (nx, ny, 0))
            if sa > Z0(um) + 1e-6:            # hole top edge = underside of this solid
                _qf(part, [P(ua, sa, 0), P(ub, sa, 0), P(ub, sa, 1), P(ua, sa, 1)], rm, (0, 0, -1))
            if sb < Z1(um) - 1e-6:            # hole bottom edge = sill top of this solid
                _qf(part, [P(ua, sb, 0), P(ub, sb, 0), P(ub, sb, 1), P(ua, sb, 1)], rm, (0, 0, 1))
            if caps and sb >= Z1(um) - 1e-6:  # wall top
                _qf(part, [P(ua, za1, 0), P(ub, zb1, 0), P(ub, zb1, 1), P(ua, za1, 1)], m, (0, 0, 1))
            if caps and sa <= Z0(um) + 1e-6:
                _qf(part, [P(ua, za0, 0), P(ub, zb0, 0), P(ub, zb0, 1), P(ua, za0, 1)], m, (0, 0, -1))
        # side reveals where the solid profile changes between neighbouring columns
        if prev is not None:
            pa = _cover(prev); pb = _cover(segs)
            for lo, hi in _xor(pa, pb):
                tx, ty = _tangent(path, ua)
                inside_prev = any(a <= (lo + hi) / 2 <= b for a, b in prev)
                d = (tx, ty, 0) if inside_prev else (-tx, -ty, 0)
                _qf(part, [P(ua, lo, 0), P(ua, hi, 0), P(ua, hi, 1), P(ua, lo, 1)], rm, d)
        prev = segs


def _cover(segs):
    return sorted(segs)


def _xor(a, b):
    """Symmetric difference of two interval lists (z ranges)."""
    pts = sorted(set([p for s in a + b for p in s]))
    out = []
    for lo, hi in zip(pts[:-1], pts[1:]):
        m = 0.5 * (lo + hi)
        ia = any(x <= m <= y for x, y in a); ib = any(x <= m <= y for x, y in b)
        if ia != ib and hi - lo > 1e-4:
            if out and abs(out[-1][1] - lo) < 1e-6:
                out[-1] = (out[-1][0], hi)
            else:
                out.append((lo, hi))
    return out


def _tangent(path, u, e=0.01):
    x0, y0 = path(u - e); x1, y1 = path(u + e)
    L = math.hypot(x1 - x0, y1 - y0) or 1.0
    return (x1 - x0) / L, (y1 - y0) / L


def stations_for(u0, u1, holes, step=1.0, fine=0.12):
    """Path stations: `step` apart, finer round opening corners and exactly on opening ends."""
    us = set()
    n = max(1, int(math.ceil((u1 - u0) / step)))
    us.update(u0 + (u1 - u0) * k / n for k in range(n + 1))
    for h0, h1, za, zb, r in holes:
        for a, b in ((h0, h0 + r), (h1 - r, h1)):
            m = max(2, int(math.ceil(r / fine)))
            us.update(a + (b - a) * k / m for k in range(m + 1))
        us.add(h0 + 1e-3); us.add(h1 - 1e-3)
    return sorted(u for u in us if u0 <= u <= u1)


