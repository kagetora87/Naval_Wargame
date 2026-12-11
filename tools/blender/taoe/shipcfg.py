# T-AOE-6 settings for the shared finish step (../shipkit/finish.py): materials, uv modes, far LOD.
import bpy
import weather                     # noqa: F401  (finish uses this ship's weather.py)

NAME = "taoe"
ROOT = "TAOE"
BOUNDS = (-115.5, 115.5, 17.5, -12.0)          # y stern, y bow, z top, z bottom
AO_SAMPLES = 48
FAR_TRIS = 10000

TINTS = (("black", (24, 24, 25), 0.75, 0.0), ("metal", (95, 97, 98), 0.45, 0.85), ("white", (226, 228, 224), 0.5, 0.0),
         ("red", (168, 34, 28), 0.5, 0.0), ("bronze", (176, 141, 60), 0.35, 1.0), ("soot", (30, 28, 26), 0.85, 0.2),
         ("yellow", (226, 180, 22), 0.6, 0.0), ("light", (250, 244, 225), 0.3, 0.0), ("fitdark", (40, 42, 44), 0.7, 0.2),
         ("funnelblack", (24, 25, 26), 0.8, 0.0), ("rubber", (52, 56, 58), 0.8, 0.0), ("wire", (70, 70, 70), 0.6, 0.6),
         ("chain", (60, 50, 44), 0.7, 0.6), ("hulldark", (100, 104, 106), 0.6, 0.0))

# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = {
    "M_Hull": ("hull", "hull", "box", 9.6, False),
    "M_Transom": ("hull", "hull", "box", 9.6, False),
    "M_BootTop": ("boottop", "boottop", "box", 9.6, False),
    "M_Antifoul": ("antifoul", "antifoul", "box", 9.6, False),
    "M_Bulwark": ("paint", "paint", "box", 7.2, False),
    "M_HullFit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_HullDark": ("hulldark", "paintfit", "box", 2.4, False),
    "M_Super": ("paint", "paint", "box", 7.2, False),
    "M_Soffit": ("soffit", "paint", "box", 7.2, False),
    "M_Fit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_FitDark": ("fitdark", "paintfit", "box", 2.4, False),
    "M_Deck": ("deck", "deck", "box", 4.8, False),
    "M_DeckTop": ("decktop", "decktop", "box", 4.8, False),
    "M_RoofLight": ("rooflight", "paint", "box", 4.8, False),
    "M_FlightDeck": ("flightdeck", "flightdeck", "fdeck", None, False),
    "M_HangarFloor": ("hangarfloor", "hangarfloor", "box", 4.8, False),
    "M_HangarInt": ("hangarint", "hangarint", "box", 4.8, False),
    "M_Hazard": ("hazard", "hazard", "box", 2.4, False),
    "M_Shutter": ("shutter", "shutter", "box", 2.4, False),
    "M_Funnel": ("funnel", "funnel", "zband", 9.6, False),
    "M_FunnelBlack": ("funnelblack", "paintfit", "box", 2.4, False),
    "M_Glass": ("glass", "glass", "glass", 1.5, False),
    "M_Radome": ("radome", "radome", "box", 4.0, False),
    "M_Louvre": ("louvre", "louvre", "box", 0.6, False),
    "M_Grating": ("grating", "grating", "box", 0.6, False),
    "M_Net": ("net", None, "box", 1.5, True),
    "M_Hose": ("hose", "hose", "box", 2.4, False),
    "M_Cargo": ("cargo", "cargo", "box", 2.4, False),
    "M_Wood": ("wood", "wood", "box", 2.4, False),
    "M_Interior": ("interior", "interior", "box", 2.4, False),
    "M_Soot": ("soot", "paintfit", "box", 2.4, False),
    "M_Black": ("black", "paintfit", "box", 2.4, False),
    "M_Metal": ("metal", "paintfit", "box", 2.4, False),
    "M_Red": ("red", "paintfit", "box", 2.4, False),
    "M_Bronze": ("bronze", "paintfit", "box", 2.4, False),
    "M_White": ("white", "paintfit", "box", 2.4, False),
    "M_Yellow": ("yellow", "paintfit", "box", 2.4, False),
    "M_Light": ("light", "paintfit", "box", 2.4, False),
    "M_Rubber": ("rubber", "paintfit", "box", 2.4, False),
    "M_Wire": ("wire", "paintfit", "box", 2.4, False),
    "M_Chain": ("chain", "paintfit", "box", 2.4, False),
    "M_Flag": ("flag", None, "flag", None, False),
}


def uv(mode, p, cen, n, tile, f, me, mw):
    if mode == "fdeck":                            # flight deck markings: one 32 m square over the deck
        return (p.x + 16.0) / 32.0, (p.y + 115.0) / 32.0
    if mode == "zband":                            # funnel bands
        return (p.x + p.y) / tile, (p.z - 19.9) / 6.6
    return None


def far_sources():
    return ["Hull", "Hull_Bulb", "Hull_Skeg", "Fwd_House", "Bridge_Lower", "Bridge_Top", "Bridge_Galleries", "Pilot_Top", "Spine",
            "Shoulders", "Aft_House", "Elevator_Trunk", "Aft_Upper", "Intakes", "Funnel_Fwd", "Funnel_Aft", "Hangar", "Wing_Decks",
            "Helo_Control", "Foremast", "Mainmast", "Glass"] + [o.name for o in bpy.data.objects if o.type == 'MESH' and (
            o.name.startswith(("Rig_", "KP_")) and not o.name.endswith(("_Rails", "_GirderRails")) and "Padeye" not in o.name
            and "_Arm" not in o.name) or o.name.endswith("_Radome") or o.name.endswith("_Boom")]
