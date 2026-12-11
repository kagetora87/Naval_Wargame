# Shared helpers for the USNS Supply (T-AOE-6) fast combat support ship build scripts (docs/specs/taoe_design_spec.md);
# Blender and fitting helpers come from the shared ship kit (tools/blender/shipkit).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from shipkit.geo import *            # noqa: F401,F403  shared helpers (docs/workflows/ship-kit.md)
from shipkit import geo as _geo

COLL = "TAOE_build"
ROOTNAME = "TAOE"
_geo.use(ROOTNAME, COLL)


# ------------------------------------------------------------------ hull (spec 2.1 station table)
# y, half-breadth at the waterline, at the deck edge, keel z
ST = [
    (-115.0, 11.5, 12.6, -1.0),
    (-108.0, 12.9, 13.8, -3.0),
    (-100.0, 14.1, 14.8, -5.2),
    (-90.0, 15.2, 15.7, -7.0),
    (-80.0, 15.9, 16.2, -9.0),
    (-65.0, 16.3, 16.3, -11.0),
    (-55.0, 16.3, 16.3, -11.9),
    (-30.0, 16.3, 16.3, -11.9),
    (5.0, 16.3, 16.3, -11.9),
    (35.0, 16.25, 16.3, -11.9),
    (40.0, 15.9, 16.3, -11.9),
    (55.0, 14.4, 16.1, -11.9),
    (68.0, 11.8, 15.0, -11.9),
    (80.0, 8.9, 13.3, -11.9),
    (90.0, 6.1, 10.9, -11.9),
    (96.0, 4.4, 9.0, -11.9),
    (100.0, 3.2, 7.7, -10.6),
    (104.0, 1.8, 6.3, -7.2),
    (106.0, 1.0, 5.5, -4.2),
    (108.0, 0.06, 4.6, 0.0),
    (112.0, 0.05, 2.3, 8.6),
    (115.0, 0.05, 0.4, 15.0),
]
_c = list(zip(*ST))
_HB_LO, _HB_DE, _KEEL = (pchip(_c[0], col) for col in _c[1:4])
Y_STERN, Y_BOW = -115.0, 115.0
STEM_WL = 108.0
BOOT = 0.8            # black boot-topping band Z 0 .. 0.8 (spec 2.3)
FD_Z = 11.5           # flight deck / hangar floor
UN_Z = 9.0            # UNREP (weather) deck
BR_Z = 16.5           # bridge block base
HANGAR_Y0, HANGAR_Y1 = -85.0, -66.0
FD_Y1 = -85.0


def hb_lo(y):
    return float(_HB_LO(y))


def hb_de(y):
    return float(_HB_DE(y))


def fcsle_z(y):
    t = max(0.0, (y - 83.5) / (Y_BOW - 83.5))
    return 13.5 + 1.5 * t ** 1.4


# deck inside the bulwarks: flight deck + hangar floor 11.5 aft, UNREP deck 9.0, bridge block base 16.5, forecastle
DECK_T = [(-200, FD_Z), (-66.0, UN_Z), (50.0, BR_Z), (83.0, None)]
# bulwark top (spec 2.2 stepped bulwark)
SHELL_T = [(-200, FD_Z + 0.02), (-86.0, 12.5), (-16.0, 10.5), (-4.0, 12.5), (14.0, 13.5), (33.0, 14.5), (50.0, 16.5),
           (83.0, None)]


def deck_z(y):
    if y > 83.1:
        return fcsle_z(y)
    if y > 82.9:
        return BR_Z + (fcsle_z(83.1) - BR_Z) * smooth01((y - 82.9) / 0.2)
    return steps(y, DECK_T[:3])


def shell_z(y):
    if y > 83.1:
        return fcsle_z(y) + 0.45
    if y > 82.9:
        return BR_Z + 0.5 + (fcsle_z(83.1) + 0.45 - BR_Z - 0.5) * smooth01((y - 82.9) / 0.2)
    if y > 49.9:
        return steps(y, [(-200, 14.5), (50.0, BR_Z + 0.5)])
    return steps(y, SHELL_T[:7])


STEP_YS = [-86.0, -66.0, -16.0, -4.0, 14.0, 33.0, 50.0, 83.0]


def keel_z(y):
    return float(_KEEL(y))


def flare_k(y):
    return min(1.0, max(0.0, (y - 38.0) / 20.0))


def side_x(y, z):
    """Hull side half-breadth at height z (z >= 0) up to the shell top; concave flare forward of Y +40."""
    w, d = hb_lo(y), hb_de(y)
    z1 = max(sum(shell_z(y + d) for d in (-8.0, -4.0, 0.0, 4.0, 8.0)) / 5.0, 1.0)   # ramped, so sheer steps don't kink the side
    t = min(1.0, max(0.0, z / z1))
    k = flare_k(y)
    return w + (d - w) * ((1 - k) * t + k * t ** 1.5)


NB = 9                # bottom points: keel .. waterline
NS = 9                # side points: boot top .. shell top
BW = 0.25             # bulwark plate thickness (cap)


def section(y):
    """Half section (x >= 0): keel round the bilge to the waterline, boot-top line, up the side to the bulwark top,
    inboard over the cap, down the inner face to the deck, deck to the centre. Constant point count."""
    zb = keel_z(y)
    zt = shell_z(y)
    dz = deck_z(y)
    pts = []
    if zb < -0.05:
        hw = max(0.05, hb_lo(y))
        # bilge: rounder amidships (p high = boxy), finer at the ends
        if y > 30:
            p = 4.0 + (2.0 - 4.0) * min(1.0, (y - 30) / 60.0)
        elif y < -55:
            p = 4.0 + (2.4 - 4.0) * min(1.0, (-55 - y) / 50.0)
        else:
            p = 4.0
        e = 2.0 / p
        for k in range(NB):
            t = (math.pi / 2) * k / (NB - 1)
            pts.append((hw * max(0.0, math.sin(t)) ** e, 0.0 + zb * max(0.0, math.cos(t)) ** e))
        z0 = 0.0
    else:                                 # stem above water: thin stem bar
        for k in range(NB):
            pts.append((0.06 * k / (NB - 1), zb + 0.02 * k / (NB - 1)))
        z0 = zb + 0.02
    zs = [BOOT] if z0 < BOOT - 0.1 else []
    n_rest = NS - len(zs)
    za = zs[0] if zs else z0
    # side points on fixed heights up to ZF (below every shell top), only the top two follow the stepped shell: the
    # sheer steps then stretch the bulwark band only, instead of sliding every side row (tr3: crease + dark sliver at Y +50)
    ZF = 10.0 if za < 9.0 else za + (zt - za) * 0.75
    nf = n_rest - 2
    zs += [za + (ZF - za) * k / nf for k in range(1, nf + 1)] + [(ZF + zt) / 2, zt]
    for z in zs:
        if zb >= -0.05:
            t = (z - z0) / max(0.05, zt - z0)
            x = pts[NB - 1][0] + (hb_de(y) - pts[NB - 1][0]) * t ** 1.5
        else:
            x = side_x(y, z)
        pts.append((max(0.03, x), z))
    hd = pts[-1][0]
    xi = max(0.02, hd - BW)
    pts.append((xi, zt))
    pts.append((xi, max(dz, zt - 1.2) if zt - dz > 0.01 else zt - 0.005))
    pts.append((xi * 0.985, dz))
    pts.append((xi * 0.5, dz + 0.0))
    pts.append((0.0, dz))
    return pts


TRANSOM_RAKE = math.tan(math.radians(8.0))


def transom_y(z):
    """Flat transom raked 8 deg: Y -115 at the flight deck edge, foot at Z -1.0."""
    return Y_STERN + (FD_Z - z) * TRANSOM_RAKE


def hull_hb(y, z):
    s = section(y)
    for (x0, z0), (x1, z1) in zip(s[:NB + NS - 1], s[1:NB + NS]):
        if z0 <= z <= z1 and z1 > z0:
            return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    return s[NB + NS - 1][0]






