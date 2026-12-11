# Type 815G Dongdiao settings for the shared finish step (../shipkit/finish.py): materials, uv modes, far LOD.
import bpy
from shipkit.materials import standard_mats

NAME = "type815"
ROOT = "Type815"
BOUNDS = (-65.3, 65.0, 37.3, -6.6)                       # y stern, y bow, z top, z bottom
FAR_TRIS = 4000
AO_SAMPLES = 48
# Navy-coloured texture sets -> shared library slots (assets/textures/ship/library.json); empty slots fall back to tex/
SLOTS = {"hull": "hull_plan_grey", "paint": "superstructure_plan_grey"}
# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = standard_mats(**{
    "M_HeloDeck": ("helodeck", "helodeck", "hdeck", None, False),     # one map over the helideck with its markings
    "M_GalleryWall": ("gallery", "gallery", "box", 2.4, False),       # dark inner wall of the side galleries
    "M_Shutter": ("shutter", "shutter", "box", 2.4, False),           # hangar roller door slats
    "M_Radome": ("radome", "radome", "box", 3.2, False),              # GRP with geodesic panel seams
})


def uv(mode, p, cen, n, tile, f, me, mw):
    if mode == "hdeck":                                   # helideck: one 18 m square over X -9..9, Y -65.5..-47.5
        return (p.x + 9.0) / 18.0, (p.y + 65.5) / 18.0
    return None


def far_sources():
    """Parts joined into the far LOD (silhouette: hull, blocks, radomes, mast; no rails or small fittings)."""
    names = ["Hull", "Hull_Bulb", "Hull_Skeg", "Hull_Stern", "Hull_Strake", "Deck01", "Hull_AftBulkhead", "Gallery",
             "Helideck", "Bulwark_Bow", "Fwd_House_Low", "Fwd_House", "Bridge", "Bridge_Roof", "Mast_House", "Mainmast",
             "Funnel_P", "Funnel_S", "Funnel_Cap_P", "Funnel_Cap_S", "Service_Block", "Aft_House", "Hangar",
             "Radome_Mid", "Radome_Mid_Pedestal", "Radome_Aft", "Radome_Aft_Pedestal", "Radome_Bridge", "Domes_Small",
             "Dome_Fore", "Boats", "Glass"]
    return [n for n in names if n in bpy.data.objects]
