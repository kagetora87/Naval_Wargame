# Type 072-III after the builders: hull materials by height and face direction (hold and dock cavity faces keep the
# materials their cutters gave them), door shells, aft wall / swoop shells, then the kit's standard tail.
import bpy
from shipkit.post import assign, standard
from type072iiilib import hb_de, Y_STERN

KEEP = ("M_TankDeck", "M_DockFloor", "M_HoldWall", "M_HoldFrame", "M_DoorIn", "M_GalleryWall")


def hull_rule(f, cur, mw):
    if cur in KEEP:
        return cur
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if c.z < -0.02:
        return "M_Antifoul"
    if n.z > 0.6 and abs(c.x) < hb_de(c.y) - 0.05:
        return "M_Deck"
    if n.z < -0.85:                   # r3: at -0.6 the flared bow plating flipped hull/soffit per triangle (zigzag)
        return "M_Soffit"
    return "M_Hull"


def shell_rule(f, cur, mw):
    """Pierced walls: outer face hull paint, inboard faces and reveals house paint, tops deck."""
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.z > 0.6:
        return "M_HullFit"
    if n.z < -0.6:
        return "M_Soffit"
    if abs(c.x) < hb_de(c.y) - 0.1 and c.y > Y_STERN + 0.15:
        return "M_Bulwark"
    return "M_Hull"


for nm in ("Hull", "Bow_Door_P", "Bow_Door_S"):
    assign(bpy.data.objects[nm], hull_rule)
for nm in ("Hull_AftWall", "Hull_Swoop"):
    assign(bpy.data.objects[nm], shell_rule)
standard(("House_02", "Mast_House", "Wheelhouse", "Aft_House"))
