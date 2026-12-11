# Type 815G after the builders: hull materials by height and face direction (loft, stern box, midbody strake,
# bulwark), then the kit's standard tail (block bevels + top/soffit rule, smooth shading with hard edges by angle,
# Fine_ names).
import bpy
from shipkit.post import assign, standard
from type815lib import BOOT, hb_de, Y_STERN


def hull_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if c.z < -0.02:
        return "M_Antifoul"
    if c.z < BOOT - 0.02 and abs(n.z) < 0.9:
        return "M_BootTop"
    if n.z > 0.6 and abs(c.x) < hb_de(c.y) - 0.05:
        return "M_Deck"
    if n.z < -0.6:
        return "M_Soffit"
    if n.y < -0.8 and c.y < Y_STERN + 1.0:
        return "M_Transom"
    return "M_Hull"


def shell_rule(f, cur, mw):
    """Pierced walls: outer face hull paint, inboard faces and reveals house paint, tops deck."""
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.z > 0.6:
        return "M_HullFit"
    if n.z < -0.6:
        return "M_Soffit"
    hb = hb_de(c.y)
    if abs(c.x) < hb - 0.1 and c.y > Y_STERN + 0.15:
        return "M_Bulwark"                                  # inboard faces (into slots / mooring deck / bulwark inside)
    return "M_Hull"


assign(bpy.data.objects["Hull"], hull_rule)
for nm in ("Hull_Stern", "Hull_Strake", "Bulwark_Bow"):
    assign(bpy.data.objects[nm], shell_rule)
standard(("Fwd_House", "Fwd_House_Low", "Bridge", "Bridge_Roof", "Mast_House", "Funnel_P", "Funnel_S", "Service_Block",
          "Aft_House", "Hangar", "Radome_Aft_Pedestal"))
