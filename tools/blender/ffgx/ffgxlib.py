# Kit test frigate (scaffold dry run): dimensions and helpers for the build scripts (shared ship kit, docs/workflows/ship-kit.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
# SPEC: replace the station table with values read off the reference profile and plan (Fable spec section "hull").
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from shipkit.geo import *            # noqa: F401,F403  Part, empty, rail, spot, cover, slide, socket, fine, ...
from shipkit import geo as _geo
from shipkit.hullform import StationHull

ROOTNAME = "Ffgx"
_geo.use(ROOTNAME, ROOTNAME + "_build")

LOA, BEAM, DRAFT, FREEBOARD = 151.0, 19.8, 5.4, 6.5
Y_STERN, Y_BOW = -LOA / 2, LOA / 2
BOOT = 0.6                                   # boot-top band Z 0 .. BOOT

# (y, half-breadth at the waterline, half-breadth at the deck edge, keel z), stern -> bow. Template warship lines.
_F = [(0.0, .72, .86, -.25), (0.05, .82, .90, -.55), (0.15, .93, .97, -.90), (0.30, 1.0, 1.0, -1.0), (0.60, 1.0, 1.0, -1.0),
      (0.75, .90, .97, -1.0), (0.85, .66, .86, -1.0), (0.92, .38, .68, -.90), (0.96, .14, .45, -.55), (0.975, .01, .32, -.08),
      (1.0, .01, .04, None)]


def deck_z(y):
    """Deck edge height: FREEBOARD amidships, sheer rising forward of 0.6 L."""
    f = (y - Y_STERN) / LOA
    t = min(1.0, max(0.0, (f - 0.6) / 0.4))
    return FREEBOARD * (1.0 + 0.28 * t ** 1.6)


ST = [(Y_STERN + f * LOA, wl * BEAM / 2, de * BEAM / 2, (k * DRAFT) if k is not None else deck_z(Y_BOW) - 0.4)
      for f, wl, de, k in _F]
H = StationHull(ST, deck=deck_z, boot=BOOT, bulwark=0.0, transom_rake=6.0, flare_from=0.55 * Y_BOW, deck_camber=0.15,
                bilge=(3.0, 2.0, 2.4))
hb_lo, hb_de, keel_z, section, hull_hb, transom_y = H.hb_lo, H.hb_de, H.keel_z, H.section, H.hull_hb, H.transom_y
