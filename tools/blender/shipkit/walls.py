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

    def hole_at(u):
        for h in holes:
            if rrect_gap(u, h):
                return h
        return None

    def gap_end(h, u):
        """Gap of hole h at column end u, clamped just inside the hole (rounded corners follow the curve)."""
        return rrect_gap(min(max(u, h[0] + 1e-4), h[1] - 1e-4), h)

    prev_b = None
    for k in range(len(us) - 1):
        ua, ub = us[k], us[k + 1]
        um = 0.5 * (ua + ub)
        nx, ny = inward(um)
        out_n = (-nx, -ny, 0.0)
        segs = solid(um)
        h = hole_at(um)
        ga = gap_end(h, ua) if h else None
        gb = gap_end(h, ub) if h else None
        lo_a, hi_a, lo_b, hi_b = Z0(ua), Z1(ua), Z0(ub), Z1(ub)
        ends_a, ends_b = [], []
        for (sa, sb) in segs:
            # segment ends: the wall's own top/bottom follow z0/z1; hole edges follow the rounded corner at each end
            # (r1 critic, Type 072-III: one flat z per column read as stair-stepped corners)
            bot = sa <= Z0(um) + 1e-6
            top = sb >= Z1(um) - 1e-6
            za0 = lo_a if bot else max(lo_a, min(hi_a, ga[1]))
            zb0 = lo_b if bot else max(lo_b, min(hi_b, gb[1]))
            za1 = hi_a if top else max(lo_a, min(hi_a, ga[0]))
            zb1 = hi_b if top else max(lo_b, min(hi_b, gb[0]))
            ends_a.append((za0, za1)); ends_b.append((zb0, zb1))
            _qf(part, [P(ua, za0, 0), P(ub, zb0, 0), P(ub, zb1, 0), P(ua, za1, 0)], m, out_n)
            _qf(part, [P(ua, za0, 1), P(ub, zb0, 1), P(ub, zb1, 1), P(ua, za1, 1)], m, (nx, ny, 0))
            if not bot:                       # hole top edge = underside of this solid
                _qf(part, [P(ua, za0, 0), P(ub, zb0, 0), P(ub, zb0, 1), P(ua, za0, 1)], rm, (0, 0, -1))
            if not top:                       # hole bottom edge = sill top of this solid
                _qf(part, [P(ua, za1, 0), P(ub, zb1, 0), P(ub, zb1, 1), P(ua, za1, 1)], rm, (0, 0, 1))
            if caps and top:                  # wall top
                _qf(part, [P(ua, za1, 0), P(ub, zb1, 0), P(ub, zb1, 1), P(ua, za1, 1)], m, (0, 0, 1))
            if caps and bot:
                _qf(part, [P(ua, za0, 0), P(ub, zb0, 0), P(ub, zb0, 1), P(ua, za0, 1)], m, (0, 0, -1))
        # side reveals where the solid profile changes between neighbouring columns (compared at the shared station)
        if prev_b is not None:
            for lo, hi in _xor(prev_b, ends_a):
                tx, ty = _tangent(path, ua)
                inside_prev = any(a <= (lo + hi) / 2 <= b for a, b in prev_b)
                d = (tx, ty, 0) if inside_prev else (-tx, -ty, 0)
                _qf(part, [P(ua, lo, 0), P(ua, hi, 0), P(ua, hi, 1), P(ua, lo, 1)], rm, d)
        prev_b = ends_b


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


