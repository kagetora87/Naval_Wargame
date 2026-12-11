# Test boat "800" (8 m orange rigid-hull workboat, twin outboards): dimensions and helpers for the build scripts
# (shared ship kit, docs/workflows/ship-kit.md; spec docs/specs/test_boat_design_spec.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 waterline at rest.
# The spec measures stations as s = metres forward of the transom face; Y = s - 4.0 (origin at hull mid-length).
# The kit's StationHull is a round-bilge ship section, so the deep-V hull, chine, spray strakes and the fixed
# D-section collar (swept round the blunt nose) are lofted here with the kit's Part.
import os, sys, math
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from mathutils import Vector
from shipkit.geo import *            # noqa: F401,F403  Part, empty, cover, fine, round_rect, ...
from shipkit import geo as _geo
from shipkit.geo import pchip

ROOTNAME = "TestBoat"
_geo.use(ROOTNAME, ROOTNAME + "_build")

LOA, BEAM, DRAFT, FREEBOARD = 8.0, 2.85, 0.36, 0.70
S0 = 4.0                       # s of the origin (Y = s - S0)
S_TIP = 8.02                   # nose of the collar
HB_MAX = BEAM / 2              # collar outer half-breadth
COLLAR_W, COLLAR_H = 0.45, 0.50
OVERHANG = 0.20                # collar outer face outboard of the hull topside
DECK = 0.20                    # deck sole height
BAND_TOP, BAND_H = 0.22, 0.20  # rubbing band: top edge this far below the collar top, height


def Y(s):
    return s - S0


def S(y):
    return y + S0


# ref3 (near-level side view): collar top ~0.95 m above the keel aft, rising ~0.65 m to the nose, mostly forward
_sheer = pchip([-0.3, 0.0, 2.0, 4.0, 5.5, 6.5, 7.4, 8.2], [0.62, 0.62, 0.66, 0.76, 0.89, 1.02, 1.16, 1.27])


def sheer(s):
    """Collar top height at station s."""
    return float(_sheer(s))


def hbo(s):
    """Collar outer half-breadth: parallel to s 4.5, then a blunt superellipse nose ending at S_TIP."""
    if s <= 4.5:
        return HB_MAX
    t = min(1.0, (s - 4.5) / (S_TIP - 4.5))
    return HB_MAX * max(0.0, 1.0 - t ** 2.2) ** 0.56


def keel(s):
    if s <= 4.5:
        return -DRAFT
    return min(collar_bot(s) - 0.02, -DRAFT + 1.12 * ((s - 4.5) / 3.45) ** 2.0)


def collar_bot(s):
    return sheer(s) - COLLAR_H


def deadrise(s):
    """Bottom deadrise (deg): 22 at the transom, 27 amidships, ~55 at the forefoot (spec section 2)."""
    return float(np.interp(s, [0.0, 4.0, 5.5, 6.8, 7.6, 8.0], [22.0, 27.0, 34.0, 48.0, 58.0, 62.0]))


def chine(s):
    """(half-breadth, z) of the hard chine: rises forward, keeps the deadrise, eases under the collar line."""
    a, b, k = -0.01 + 0.50 * (max(s, 0.0) / 7.2) ** 2.5, collar_bot(s) - 0.04, 0.10
    h = max(0.0, min(1.0, 0.5 + 0.5 * (b - a) / k))
    cz = a * h + b * (1 - h) - k * h * (1 - h)               # smooth min: the chine eases into the collar line
    cx = max(0.015, min(0.98, hbo(s) - 0.40))
    tn = math.tan(math.radians(deadrise(s)))
    kz = keel(s)
    if cz < kz + cx * tn:                                    # forefoot: chine must sit above the keel by the deadrise
        cz = min(kz + cx * tn, b)
        cx = max(0.015, min(cx, (cz - kz) / tn))
    return cx, cz


def strake_depth(s, end):
    return 0.03 * min(1.0, max(0.0, (end - s) / 1.0))


def hull_half(s):
    """Half section (x >= 0) keel -> bottom (2 spray strakes) -> chine -> topside -> under the collar -> deck."""
    kz = keel(s)
    cx, cz = chine(s)
    cb = collar_bot(s)
    st = max(cx + 0.05, hbo(s) - OVERHANG)
    xin = max(0.03, min(st - 0.06, hbo(s) - COLLAR_W))
    dk = min(max(DECK, kz + 0.10), cb - 0.012)
    pts = [(0.0, kz), (0.035, kz + 0.012)]
    a = Vector((0.035, kz + 0.012)); b = Vector((cx, cz))
    d = b - a
    nrm = Vector((d.y, -d.x)).normalized()        # outward-down normal of the bottom panel
    for f, strake in ((0.16, 0), (0.30, 0), (0.33, 1), (0.36, 0), (0.52, 0), (0.63, 0), (0.66, 2), (0.69, 0), (0.85, 0)):
        p = a + d * f
        if strake:
            p = p + nrm * strake_depth(s, 5.5 if strake == 1 else 6.5)
        pts.append((p.x, p.y))
    pts.append((cx, cz))
    pts.append((cx + 0.06, cz - 0.005))                       # chine flat, turned down
    flare = min(1.0, max(0.0, (s - 5.0) / 2.0))
    for k, t in enumerate((0.0, 0.5, 1.0)):
        z = (cz + 0.01) + (cb - 0.012 - (cz + 0.01)) * t
        x = (cx + 0.065) + (st - (cx + 0.065)) * (t if not flare else t ** (1.0 + 0.6 * flare))
        pts.append((x, z))
    pts.append((xin, cb - 0.012))                             # under the collar (hidden)
    pts.append((xin, dk))                                     # liner down to the deck (hidden by the collar face)
    pts.append((xin * 0.5, dk + 0.008))
    pts.append((0.0, dk + 0.01))                              # 1 deg camber
    return pts


def deck_z(s):
    return min(max(DECK, keel(s) + 0.10), collar_bot(s) - 0.012)


def hull_bottom_z(x, s):
    """Height of the hull's outer bottom at half-breadth |x| (keel -> chine -> topside), for parts sitting in the bow."""
    h = hull_half(s)[:15]
    ax = abs(x)
    for (x0, z0), (x1, z1) in zip(h[:-1], h[1:]):
        if min(x0, x1) <= ax <= max(x0, x1) and abs(x1 - x0) > 1e-6:
            return z0 + (z1 - z0) * (ax - x0) / (x1 - x0)
    return h[-1][1]


def full_ring(s):
    h = hull_half(s)
    full = h + [(-x, z) for x, z in reversed(h[1:-1])]
    return [(x, Y(s), z) for x, z in full]


# ------------------------------------------------------------------ collar path (plan U round the nose)
def _collar_path():
    """Starboard aft -> nose -> port aft: points (x, s) on the collar's outer face line, outward normals, widths."""
    ss = np.concatenate([np.linspace(-0.10, 4.5, 400, endpoint=False), np.linspace(4.5, S_TIP, 4000)])
    xs = np.array([hbo(s) for s in ss])
    P = np.stack([xs, ss], 1)
    seg = np.linalg.norm(np.diff(P, axis=0), axis=1)
    arc = np.concatenate([[0], np.cumsum(seg)])
    # variable spacing: 0.25 m aft, 0.10 m on the taper, 0.035 m round the nose
    picks, a = [], 0.0
    while a < arc[-1]:
        picks.append(a)
        s = np.interp(a, arc, ss)
        a += 0.25 if s < 4.3 else (0.10 if s < 7.4 else 0.035)
    picks.append(arc[-1])
    half = np.stack([np.interp(picks, arc, P[:, 0]), np.interp(picks, arc, P[:, 1])], 1)
    half[-1, 0] = 0.0
    full = np.concatenate([half, (half[-2::-1] * np.array([-1, 1]))], 0)
    T = np.gradient(full, axis=0)
    T /= np.linalg.norm(T, axis=1, keepdims=True)
    N = np.stack([T[:, 1], -T[:, 0]], 1)                       # outward: right of travel
    # radius of curvature -> collar width (no fold-over round the nose)
    ang = np.unwrap(np.arctan2(T[:, 1], T[:, 0]))
    ds = np.linalg.norm(np.gradient(full, axis=0), axis=1)
    k = np.abs(np.gradient(ang)) / np.maximum(ds, 1e-6)
    R = 1.0 / np.maximum(k, 1e-6)
    W = np.minimum(COLLAR_W, 0.8 * R)
    for _ in range(25):                                         # smooth the width change
        W = np.minimum(W, np.convolve(np.pad(W, 3, mode='edge'), np.ones(7) / 7, mode='valid'))
    W = np.convolve(np.pad(W, 4, mode='edge'), np.ones(9) / 9, mode='valid')
    return full, N, W


PATH, PATH_N, PATH_W = _collar_path()


def collar_w(s):
    """Collar width at station s (starboard half of the path)."""
    n = len(PATH) // 2 + 1
    return float(np.interp(s, PATH[:n, 1], PATH_W[:n]))


def collar_inner(s):
    """Half-breadth of the collar's flat inner face at station s (approximate near the nose)."""
    return hbo(s) - collar_w(s)


# D-section (outward n, up dz from the collar top), closed loop; m = material of the segment that starts at the point
def collar_section():
    sec = [(-1.0, -COLLAR_H, "M_Gel"),                   # inner bottom (n = -width)
           (-OVERHANG, -COLLAR_H, "M_Gel"),             # meets the hull topside
           (-0.07, -COLLAR_H + 0.015, "M_Gel"),
           (-0.02, -COLLAR_H + 0.045, "M_Gel"),          # orange lip under the band
           (-0.004, -BAND_TOP - BAND_H - 0.01, "M_Band")]
    for k in range(7):                                       # rubbing band, rounded bolster 25 mm proud
        t = k / 6
        z = -BAND_TOP - BAND_H + BAND_H * t
        sec.append((0.004 + 0.022 * math.sin(math.pi * t) ** 0.6, z, "M_Band" if k < 6 else "M_Gel"))
    sec += [(-0.002, -BAND_TOP + 0.012, "M_Gel"), (-0.012, -0.11, "M_Gel"), (-0.045, -0.045, "M_Gel"),
            (-0.10, -0.012, "M_Gel"), (-0.18, 0.0, "M_Gel"), (-0.30, -0.004, "M_Gel"),
            (-1.0 + 0.06, -0.018, "M_Gel"), (-1.0 + 0.015, -0.055, "M_Gel"), (-1.0, -0.10, "M_Gel")]
    return sec


def sweep_section(part, frames, section, cap=True, smooth=True):
    """Loft a closed section along frames [(origin Vector, outward Vector, up Vector, width)], n < -0.25 scaled by the
    width so narrow stretches keep the band shape. Per-segment materials from the section list."""
    vr = []
    for o, nn, up, w in frames:
        ring = []
        for n, dz, _m in section:
            if n <= -0.999:
                nv = -w
            elif n < -0.25:
                nv = -0.25 - (-n - 0.25) / (1.0 - 0.25) * max(0.0, w - 0.25)
            else:
                nv = n * min(1.0, w / 0.30)
            ring.append(part.v(o + nn * nv + up * dz))
        vr.append(ring)
    nsec = len(section)
    mis = [part._mi(m) for _n, _dz, m in section]
    for a, b in zip(vr[:-1], vr[1:]):
        for i in range(nsec):
            j = (i + 1) % nsec
            f = part.bm.faces.new((a[i], a[j], b[j], b[i]))
            f.material_index = mis[i]; f.smooth = smooth
    if cap:
        for r, rev in ((vr[0], True), (vr[-1], False)):
            f = part.bm.faces.new(list(reversed(r)) if rev else r)
            f.material_index = part._mi("M_Gel")
    return vr


# ------------------------------------------------------------------ tubes
def fillet(pts, r, k=6):
    """Polyline with rounded corners (radius r, k segments per bend)."""
    P = [Vector(p) for p in pts]
    out = [P[0]]
    for i in range(1, len(P) - 1):
        a, b, c = P[i - 1], P[i], P[i + 1]
        u = (a - b); v = (c - b)
        lu, lv = u.length, v.length
        u.normalize(); v.normalize()
        ang = u.angle(v)
        if ang > math.pi - 1e-3:
            out.append(b); continue
        t = min(r / math.tan(ang / 2), 0.45 * lu, 0.45 * lv)
        p0 = b + u * t; p1 = b + v * t
        for j in range(k + 1):                     # quadratic Bezier, close enough to an arc for a tube bend
            q = j / k
            out.append(p0 * (1 - q) ** 2 + b * 2 * q * (1 - q) + p1 * q * q)
    out.append(P[-1])
    return out


def sweep_tube(part, pts, r, m, seg=10, caps=True, closed=False):
    """Circle swept along a polyline with parallel-transport frames (one smooth tube through every bend)."""
    P = [Vector(p) for p in pts]
    if closed:
        P = P + [P[0]]
    T = []
    for i in range(len(P)):
        a = P[max(0, i - 1)]; b = P[min(len(P) - 1, i + 1)]
        if closed and (i == 0 or i == len(P) - 1):
            a, b = P[-2], P[1]
        T.append((b - a).normalized())
    nx = T[0].orthogonal().normalized()
    rings = []
    for i, p in enumerate(P):
        if i > 0:
            nx = (nx - T[i] * nx.dot(T[i])).normalized()
        ny = T[i].cross(nx)
        rings.append([p + (nx * math.cos(2 * math.pi * j / seg) + ny * math.sin(2 * math.pi * j / seg)) * r for j in range(seg)])
    if closed:
        rings[-1] = rings[0]
        vr = part.rings(rings[:-1] + [rings[0]], m, closed=True, cap0=False, cap1=False, smooth=True)
        return vr
    return part.rings(rings, m, closed=True, cap0=caps, cap1=caps, smooth=True)


def rblock(part, x0, x1, s0, s1, z0, z1, m, r=0.04, top_r=0.025, k=3):
    """Moulded box with rounded plan corners and a rounded top edge (lockers, seat bases)."""
    def plan(inset):
        return [(x, Y(s)) for x, s in round_rect(x0 + inset, x1 - inset, s0 + inset, s1 - inset, max(0.005, r - inset), k)]
    rings = [[(x, y, z0) for x, y in plan(0.0)]]
    for j in range(k + 1):
        a = (math.pi / 2) * j / k
        inset = top_r * (1 - math.cos(a))
        rings.append([(x, y, z1 - top_r + top_r * math.sin(a)) for x, y in plan(inset)])
    part.rings(rings, m, smooth=False)
