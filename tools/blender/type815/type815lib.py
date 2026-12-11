# Type 815G Dongdiao (hull 853 Tianwangxing): dimensions and helpers for the build scripts (shared ship kit,
# docs/workflows/ship-kit.md; spec docs/specs/type815_design_spec.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
#
# The hull loft runs up to the LOWEST continuous deck at each station (spec 1.1): mooring deck 2.4 under the
# helideck, helideck level 5.4 beside the hangar, gallery deck 4.4 amidships, foredeck 4.4 -> 7.0 forward. The high
# hull sides above that (stern box with the helideck, midbody strake with the four gallery slots) are pierced walls
# built on the loft's deck edge by `pierced_wall`, so the openings are real holes with depth.
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from mathutils import Vector
from shipkit.geo import *            # noqa: F401,F403  Part, empty, rail, spot, cover, slide, socket, fine, ...
from shipkit import geo as _geo
from shipkit.geo import pchip
from shipkit.hullform import StationHull

ROOTNAME = "Type815"
_geo.use(ROOTNAME, ROOTNAME + "_build")

LOA, BEAM, DRAFT = 130.0, 16.4, 6.5
Y_STERN, Y_BOW = -65.0, 65.0
BOOT = 0.4                                   # boot-top band Z -0.1 .. 0.4 (spec 1.5)
FREEBOARD = 7.4                              # 01 deck amidships

Z_MOOR, Z_HELO, Z_GALL, Z_01 = 2.4, 5.4, 4.4, 7.4
Y_MOOR = -47.5                               # forward end of the mooring deck / helideck over it
Y_MID0, Y_MID1 = -38.0, 20.0                 # high midbody strake (01 deck)
Y_STEP1 = 23.9                               # foot of the sloped step down to the foredeck

# station table (spec 1.2): (y, hb at the waterline, hb at the deck edge, keel z); stem tip at Y +65, stem at WL +60.5
ST = [(-65.0, 6.6, 7.6, -0.8), (-58.5, 7.2, 7.8, -1.8), (-52.0, 7.6, 8.0, -3.2), (-39.0, 8.0, 8.2, -5.2),
      (-26.0, 8.2, 8.2, -6.3), (-13.0, 8.2, 8.2, -6.5), (13.0, 8.2, 8.2, -6.5), (21.0, 8.0, 8.2, -6.5),
      (26.0, 7.6, 8.15, -6.5), (39.0, 5.9, 7.9, -6.5), (52.0, 3.3, 6.4, -6.4), (58.5, 1.4, 4.6, -5.6),
      (60.5, 0.02, 3.6, -3.8), (63.0, 0.01, 2.2, 0.6), (65.0, 0.01, 0.08, None)]

_SHEER = pchip([20.0, 26.0, 39.0, 52.0, 58.5, 65.0], [4.4, 4.5, 4.9, 5.8, 6.4, 7.0])


def _ramp(y, y0, z0, z1, w=0.08):
    t = min(1.0, max(0.0, (y - y0) / w))
    return z0 + (z1 - z0) * t


def deck_z(y):
    """Top of the hull loft at y (stepped, spec 1.1)."""
    if y < Y_MOOR:
        return Z_MOOR
    if y < Y_MID0:
        return _ramp(y, Y_MOOR - 0.04, Z_MOOR, Z_HELO) if y < Y_MOOR + 0.1 else Z_HELO
    if y < Y_MID1:
        return _ramp(y, Y_MID0 - 0.04, Z_HELO, Z_GALL) if y < Y_MID0 + 0.1 else Z_GALL
    return float(_SHEER(min(y, Y_BOW)))


ST_K = [(y, wl, de, k if k is not None else deck_z(Y_BOW) - 0.6) for y, wl, de, k in ST]
H = StationHull(ST_K, deck=deck_z, boot=BOOT, bulwark=0.0, transom_rake=5.0, flare_from=38.0, deck_camber=0.08,
                bilge=(4.5, 2.2, 3.0))
hb_lo, hb_de, keel_z, section, hull_hb, transom_y = H.hb_lo, H.hb_de, H.keel_z, H.section, H.hull_hb, H.transom_y
STEP_YS = [Y_MOOR - 0.05, Y_MOOR + 0.05, Y_MID0 - 0.05, Y_MID0 + 0.05]


def top_z(y):
    """Weather-deck height a block stands on (01 deck amidships, helideck aft, sheer forward)."""
    if Y_MID0 <= y <= Y_MID1:
        return Z_01
    if y < Y_MID0:
        return Z_HELO
    return deck_z(y)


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


def side_path(s):
    """Hull side path at the deck edge, side s (+1 starboard), u = y."""
    return (lambda u: (s * hb_de(u), u)), (lambda u: (-s, 0.0))
