# Kit test frigate (scaffold dry run) settings for the shared finish step (../shipkit/finish.py): materials, library slots, far LOD.
import bpy
from shipkit.materials import standard_mats

NAME = "ffgx"
ROOT = "Ffgx"
BOUNDS = (-76.0, 76.0, 30.5, -5.9)                       # y stern, y bow, z top, z bottom
FAR_TRIS = 3775
# Navy-coloured texture sets -> shared library slots (assets/textures/ship/library.json); empty slots fall back to tex/
SLOTS = {"hull": "hull_haze_grey", "paint": "superstructure_haze_grey", "paintfit": "fittings_haze_grey"}
MATS = standard_mats()          # add ship-only materials here: "M_Name": (texture set, normal set, uv mode, tile m, alpha)


def far_sources():
    """Parts joined into the far LOD (silhouette only: hull, blocks, masts; no rails or small fittings)."""
    return ["Hull", "Hull_Skeg", "Fwd_House", "Bridge", "Funnel", "Foremast", "Glass"]
