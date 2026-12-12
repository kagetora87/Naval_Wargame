# USS Bunker Hill (CG-52), Ticonderoga class (VLS group): dimensions and helpers for the build scripts (shared ship kit,
# docs/workflows/ship-kit.md; spec docs/specs/cg52_design_spec.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
#
# Hull loft: main deck Z 6.0 from the deck break to Y +35, sheer up to 8.9 at the stem; aft of Y -63 the deck edge
# sweeps down in a concave quarter curve to the fantail (Z 3.4). The raised main deck itself carries on to the break
# bulkhead at Y -67.5 as the Break_Deck block (build_hull), so only the hull side shows the sweep (spec 1.3).
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from mathutils import Vector
from shipkit.geo import *            # noqa: F401,F403  Part, empty, rail, spot, cover, slide, socket, fine, ...
from shipkit import geo as _geo
from shipkit.geo import pchip, smooth01
from shipkit.hullform import StationHull

ROOTNAME = "CG52"
_geo.use(ROOTNAME, ROOTNAME + "_build")

LOA, BEAM, DRAFT, FREEBOARD = 172.8, 16.8, 6.6, 6.0
Y_STERN, Y_BOW = -86.4, 86.4
BOOT = 0.8                                   # boot-top band Z -0.4 .. 0.8 (spec 1.7); hull rule paints up to BOOT

# deck levels (spec 2): main, 01, 02, 03, 04 (radar block tops), bridge roof; fantail
Z_MAIN, Z01, Z02, Z03, Z04, Z_BR = 6.0, 8.7, 11.4, 14.0, 17.0, 20.0
Z_FANT = 3.4
Y_BREAK = -67.5                              # break bulkhead (spec 1.3)
Y_SWEEP0, Y_SWEEP1 = -63.0, -68.5            # hull-side sheer sweep from the main deck down to the fantail

# station table (spec 1.1): (y, hb at WL, hb at deck edge, keel z); stem waterline at Y +76.5, stem raked ~45 deg
ST = [(-86.4, 5.6, 6.2, -0.9), (-80.0, 6.35, 6.85, -1.8), (-75.0, 6.9, 7.3, -2.6), (-67.5, 7.5, 7.8, -3.7),
      (-55.0, 8.0, 8.2, -4.8), (-40.0, 8.3, 8.4, -6.0), (-20.0, 8.4, 8.4, -6.6), (0.0, 8.4, 8.4, -6.6),
      (20.0, 8.1, 8.4, -6.6), (35.0, 6.9, 7.9, -6.6), (50.0, 4.9, 6.9, -6.6), (60.0, 3.3, 5.9, -6.5),
      (68.0, 1.9, 4.7, -6.0), (72.5, 0.9, 3.9, -4.2), (75.2, 0.3, 3.35, -1.6), (76.5, 0.02, 3.0, 0.0),
      (81.5, 0.01, 1.7, 5.0), (86.4, 0.01, 0.05, None)]

_SHEER = pchip([33.0, 50.0, 60.0, 65.0, 70.0, 76.5, 86.4], [6.0, 6.7, 7.3, 7.6, 7.9, 8.3, 8.9])


def deck_z(y):
    """Deck-edge height of the hull loft (spec 1.2, 1.3)."""
    if y > 33.0:
        return float(_SHEER(min(y, Y_BOW)))
    if y > Y_SWEEP0:
        return Z_MAIN
    if y > Y_SWEEP1:                          # concave quarter curve: steep near the main deck, flattening aft
        t = (Y_SWEEP0 - y) / (Y_SWEEP0 - Y_SWEEP1)
        return Z_MAIN - (Z_MAIN - Z_FANT) * (1 - (1 - t) ** 2) ** 0.85 if t < 1 else Z_FANT
    return Z_FANT


ST_K = [(y, wl, de, k if k is not None else 8.3) for y, wl, de, k in ST]
H = StationHull(ST_K, deck=deck_z, boot=BOOT, bulwark=0.0, transom_rake=5.0, flare_from=40.0, deck_camber=0.15,
                bilge=(3.2, 2.0, 2.6))
hb_lo, hb_de, keel_z, section, hull_hb, transom_y = H.hb_lo, H.hb_de, H.keel_z, H.section, H.hull_hb, H.transom_y
STEP_YS = [Y_SWEEP0 + d for d in (0.0, -0.6, -1.2, -1.9, -2.6, -3.4, -4.3, -5.5)] + [33.0, 46.5, 64.7, 69.5]


def top_z(y, x=0.0):
    """Weather-deck height a fitting stands on at (x, y): main deck (with camber), forecastle sheer, fantail."""
    if y < Y_BREAK:
        z = Z_FANT
    elif y < 33.0:
        z = Z_MAIN
    else:
        z = deck_z(y)
    hb = max(1.0, hb_de(y))
    return z + 0.15 * (1 - min(1.0, (x / hb) ** 2))


def crect(y0, y1, x, c=0.0, cf=None, ca=None, xc=0.0):
    """Plan ring (CCW from above) of a block y0..y1, half-width x about xc, corners chamfered c (front cf / aft ca)."""
    cf = c if cf is None else cf
    ca = c if ca is None else ca
    return [(xc - x + ca, y0), (xc + x - ca, y0), (xc + x, y0 + ca), (xc + x, y1 - cf), (xc + x - cf, y1),
            (xc - x + cf, y1), (xc - x, y1 - cf), (xc - x, y0 + ca)]


def xrect(y0, y1, x0, x1, c=0.0):
    """Plan ring for an off-centre block x0..x1, y0..y1, all corners chamfered c."""
    return [(x0 + c, y0), (x1 - c, y0), (x1, y0 + c), (x1, y1 - c), (x1 - c, y1), (x0 + c, y1), (x0, y1 - c), (x0, y0 + c)]


def lean_ring(plan, d):
    """Plan ring moved inward by d (for leaning walls); convex rings only."""
    return offset_poly(plan, d)
