import math
# Type 072-III Yuting I (hull 939 Putuo Shan): dimensions and helpers for the build scripts (shared ship kit,
# docs/workflows/ship-kit.md; spec docs/specs/type072iii_design_spec.md).
# Coordinates are Blender = spec: metres, +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
#
# The hull loft runs to the main deck (5.1) over its whole length aft of the forecastle and to the forecastle deck
# (7.4 -> 8.0) forward of Y +37. The high aft hull side (main deck -> 01 deck/helideck at 8.0, colonnade openings and
# transom openings) is a pierced wall on the loft (type815lib.pierced_wall). The vehicle deck and the stern dock are
# boolean cavities in the hull; the bow below the visor (Z 5.8) forward of the raked bow frame becomes the two doors.
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from mathutils import Vector
from shipkit.geo import *            # noqa: F401,F403  Part, empty, rail, spot, cover, slide, socket, fine, ...
from shipkit import geo as _geo
from shipkit.geo import pchip
from shipkit.hullform import StationHull

ROOTNAME = "Type072iii"
_geo.use(ROOTNAME, ROOTNAME + "_build")

LOA, BEAM, DRAFT = 119.5, 16.4, 2.8
Y_STERN, Y_BOW = -59.75, 59.75
FREEBOARD = 5.1
BOOT = 0.3                                   # waterline grime band (no black boot top on this ship, spec 1.4)

Z_TANK, Z_MAIN, Z_01 = 0.6, 5.1, 8.0         # tank deck, main (cargo) deck, 01 deck / helideck (spec 1.1)
Z_HEAD = 5.0                                 # hold deckhead plate underside
Y_RAISED = -5.0                              # forward end of the raised 01 deck
Y_FCSL = 37.0                                # forecastle break
Y_DOCK = -32.0                               # stern dock forward end / hold aft end
Y_FRAME_WL = 47.16                           # bow frame plane at the tank deck sill (Z 0.6)

# station table (spec 1.2): (y, hb at WL, hb at deck edge, keel z)
ST = [(-59.75, 6.9, 7.5, -0.3), (-54.0, 7.3, 7.7, -1.0), (-48.0, 7.7, 7.9, -1.8), (-42.0, 8.0, 8.1, -2.6),
      (-36.0, 8.2, 8.2, -2.8), (-20.0, 8.2, 8.2, -2.8), (20.0, 8.2, 8.2, -2.8), (28.0, 7.9, 8.2, -2.8),
      (36.0, 6.9, 7.95, -2.7), (42.0, 5.3, 7.5, -2.3), (46.0, 4.0, 6.9, -1.7), (50.0, 2.2, 6.1, -0.9),
      (53.25, 0.02, 5.6, 0.0), (57.0, 0.01, 4.3, 4.5), (59.75, 0.01, 1.0, None)]   # full, blunt bow (spec 1.3)

_FC = pchip([37.0, 45.0, 52.0, 59.75], [7.4, 7.6, 7.8, 8.0])


def deck_z(y):
    """Top of the hull loft at y: main deck 5.1, step up to the forecastle at Y +37 (0.1 m ramp), sheer to 8.0."""
    if y < Y_FCSL - 0.05:
        return Z_MAIN
    if y < Y_FCSL + 0.05:
        t = (y - (Y_FCSL - 0.05)) / 0.1
        return Z_MAIN + (float(_FC(Y_FCSL)) - Z_MAIN) * t
    return float(_FC(min(y, Y_BOW)))


ST_K = [(y, wl, de, k if k is not None else 7.6) for y, wl, de, k in ST]
H = StationHull(ST_K, deck=deck_z, boot=BOOT, bulwark=0.0, transom_rake=0.0, flare_from=None, deck_camber=0.0,
                bilge=(6.0, 2.2, 3.0))
hb_lo, hb_de, keel_z, section, hull_hb, transom_y = H.hb_lo, H.hb_de, H.keel_z, H.section, H.hull_hb, H.transom_y
STEP_YS = [Y_FCSL - 0.05, Y_FCSL + 0.05, Y_DOCK, Y_RAISED, 31.0]


def top_z(y):
    """Weather-deck height a block stands on (01 deck aft of Y -5, main deck, forecastle)."""
    if y < Y_RAISED:
        return Z_01
    return deck_z(y)


# ------------------------------------------------------------------ bow frame and doors (spec 5)
# The bow frame is a plane through the two raked hinge lines, 41.5 deg above horizontal, containing the X axis.
FRAME_P = Vector((0.0, 44.8, -1.5))
FRAME_D = Vector((0.0, 8.2, 7.3)).normalized()                  # up the frame (along the hinge, in profile)
FRAME_N = Vector((0.0, FRAME_D.z, -FRAME_D.y))                   # forward/down normal (points into the door region)
Z_VISOR = 5.8                                                    # doors below, fixed visor above
# Door sill: the doors stop at a plane through the frame at Z_SILL0 sloping 12 deg down forward; the forefoot below it
# stays fixed hull (refs 09-11: the doors are above the cutwater, not down to the keel), clear of the deployed ramp.
Z_SILL0 = -0.3
SILL_SLOPE = math.radians(12.0)
SILL_P = Vector((0.0, 0.0, Z_SILL0))                              # y filled in below (frame_y needs defining first)
SILL_N = Vector((0.0, math.sin(SILL_SLOPE), math.cos(SILL_SLOPE)))   # up/forward normal (points into the door region)


def frame_y(z):
    """Y of the bow frame plane at height z."""
    return FRAME_P.y + (z - FRAME_P.z) * FRAME_D.y / FRAME_D.z


SILL_P.y = frame_y(Z_SILL0)


def sill_z(y):
    """Height of the door sill plane at y."""
    return Z_SILL0 - (y - SILL_P.y) * math.tan(SILL_SLOPE)


# hold plan (spec 6.1): X +/-4.8 from the dock to Y +36, tapering to +/-3.0 at the frame
def hold_hb(y):
    if y <= 36.0:
        return 4.8
    t = min(1.0, (y - 36.0) / (Y_FRAME_WL - 36.0))
    return 4.8 + (3.0 - 4.8) * t


DOCK_HB = 3.8                                                    # stern dock half width (spec 8)


def dock_floor(y):
    """Dock floor: 0.6 at Y -32 falling to 0.2 at the transom."""
    t = min(1.0, max(0.0, (Y_DOCK - y) / (Y_DOCK - Y_STERN)))
    return Z_TANK - 0.4 * t


# ballast (stern-down trim, spec 8): 1.2 deg by the stern about Y -3 floods the whole dock floor
BALLAST_TRIM = 1.2
BALLAST_PIVOT_Y = -3.0
BALLAST_SETTLE = -BALLAST_PIVOT_Y * math.sin(math.radians(BALLAST_TRIM)) * -1.0   # sinkage at the origin (m, + = down)
