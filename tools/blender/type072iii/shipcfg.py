# Type 072-III settings for the shared finish step (../shipkit/finish.py): materials, uv modes, far LOD.
import bpy
from shipkit.materials import standard_mats

NAME = "type072iii"
ROOT = "Type072iii"
BOUNDS = (-60.3, 64.5, 27.0, -3.0)                       # y stern, y bow (ramp toe stowed inside), z top, z bottom
FAR_TRIS = 4000
AO_SAMPLES = 48
SLOTS = {"hull": "hull_plan_grey", "paint": "superstructure_plan_grey"}
# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = standard_mats(**{
    "M_TankDeck": ("tankdeck", "tankdeck", "tdeck", None, False),     # one 9.6 m wide strip: lanes, edge lines, tie-downs
    "M_DockFloor": ("dockfloor", "tankdeck", "box", 4.8, False),
    "M_HoldWall": ("holdwall", "holdwall", "hold", None, False),      # v = height: grey below 1.6, white above
    "M_HoldFrame": ("holdwall", "holdwall", "hold", None, False),
    "M_DoorIn": ("doorin", "doorin", "box", 2.4, False),             # door / frame inner faces: stiffener grid
    "M_Timber": ("timber", "timber", "box", 2.4, False),
    "M_HeloDeck": ("helodeck", "helodeck", "hdeck", None, False),     # one map over the helideck with its markings
    "M_GalleryWall": ("gallery", "gallery", "box", 2.4, False),       # dark inner walls seen through the colonnade
    "M_Awning": ("awning", "awning", "box", 3.0, False),
    "M_BoatHull": ("boathull", "paintfit", "box", 2.4, False),
    "M_BoatBottom": ("antifoul", "paintfit", "box", 2.4, False),     # boats' red lower hull
    "M_Rope": ("rope", "rope", "box", 0.6, False),                    # mooring rope on the reels
})


def uv(mode, p, cen, n, tile, f, me, mw):
    if mode == "tdeck":                                   # across the 9.6 m hold, 4.8 m repeat along it
        return (p.x + 4.8) / 9.6, p.y / 4.8
    if mode == "hold":                                    # along the wall (9.6 m repeat) x height (0 .. 5.2 m)
        along = p.y if abs(n.x) >= abs(n.y) else p.x
        return along / 9.6, (p.z - 0.0) / 5.2
    if mode == "hdeck":                                   # helideck: one 23 m square over X -11.5..11.5, Y -60.5..-37.5
        return (p.x + 11.5) / 23.0, (p.y + 60.5) / 23.0
    return None


def far_sources():
    """Parts joined into the far LOD (doors shut, no interior, no rails or small fittings)."""
    names = ["Hull", "Bow_Door_P", "Bow_Door_S", "Stern_Door", "Hull_AftWall", "Hull_Swoop", "Helideck", "Deck01",
             "Gallery_House", "House_02", "Mast_House", "Wheelhouse", "Bridge_Wings", "Awning", "Aft_House", "Funnel",
             "Funnel_Cap", "Mainmast", "Foremast", "Fcsl_Drum", "Satcom", "Cranes", "Boats", "Gun_Plinths", "Glass"]
    return [n for n in names if n in bpy.data.objects]
