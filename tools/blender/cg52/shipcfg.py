# USS Bunker Hill (CG-52) settings for the shared finish step (../shipkit/finish.py): materials, library slots, uv modes,
# far LOD.
import bpy
from shipkit.materials import standard_mats

NAME = "cg52"
ROOT = "CG52"
BOUNDS = (-87.0, 86.6, 41.6, -9.9)                       # y stern, y bow, z top, z bottom
FAR_TRIS = 6000
AO_SAMPLES = 48
# Navy-coloured texture sets -> shared library slots (assets/textures/ship/library.json); empty slots fall back to tex/
SLOTS = {"hull": "hull_haze_grey", "paint": "superstructure_haze_grey", "paintfit": "fittings_haze_grey"}
# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = standard_mats(**{
    "M_FlightDeck": ("flightdeck", "flightdeck", "fdeck", None, False),   # one map over the flight deck, markings
    "M_Fcsle": ("fcsle", "fcsle", "fcsle", None, False),                  # forecastle deck with the gun/VERTREP marks
    "M_SPY": ("spy", "spy", "plane", 3.7, False),                         # SPY-1 array face, element lattice
    "M_VLS": ("vls", "paintfit", "box", 2.4, False),                      # pale VLS hatch paint
    "M_Shutter": ("shutter", "shutter", "box", 2.4, False),               # hangar roller door slats
    "M_HangarFloor": ("hangarfloor", "hangarfloor", "box", 4.8, False),
    "M_Net": ("net", None, "box", 1.5, True),
    "M_Light": ("light", "paintfit", "box", 2.4, False),
})


def uv(mode, p, cen, n, tile, f, me, mw):
    if mode == "fdeck":                                   # flight deck: one 24 m square over X -12..12, Y -54..-30
        return (p.x + 12.0) / 24.0, (p.y + 54.0) / 24.0
    if mode == "fcsle":                                   # forecastle: one 24 m square over X -12..12, Y 46..70
        return (p.x + 12.0) / 24.0, (p.y - 46.0) / 24.0
    return None


def far_sources():
    """Parts joined into the far LOD (silhouette: hull, blocks, masts, domes, stacks; no rails or small fittings)."""
    names = ["Hull", "Hull_Dome", "Hull_Skeg", "Break_Deck", "Bulwark_Bow", "Fwd_Block_Low", "Fwd_Block", "Bridge",
             "Bridge_Roof", "Link_House_Low", "Link_House", "Mast_House", "CIWS_Platforms", "Fwd_Funnel_House",
             "Fwd_Stacks", "Aft_House_Low", "Hangar", "Aft_Block", "Aft_Funnel_House", "Aft_Stacks", "SPY_Arrays",
             "Flight_Deck", "Flight_Deck_House", "Foremast", "Mainmast", "Radomes", "Radome_Pedestals",
             "VLS_Fwd_Deck", "VLS_Aft_Deck", "Weapon_Pads", "Boats", "Glass"]
    return [n for n in names if n in bpy.data.objects]
