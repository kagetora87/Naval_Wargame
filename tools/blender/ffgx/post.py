# Kit test frigate (scaffold dry run) after the builders: hull materials by height and face direction, then the kit's standard tail
# (block bevels + top/soffit rule, smooth shading with hard edges by angle, Fine_ names).
import bpy
from shipkit.post import assign, standard
from ffgxlib import BOOT, hb_de


def hull_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if c.z < -0.02:
        return "M_Antifoul"
    if c.z < BOOT - 0.02 and abs(n.z) < 0.9:
        return "M_BootTop"
    if n.z > 0.6 and abs(c.x) < hb_de(c.y) - 0.05:
        return "M_Deck"
    return "M_Hull"


assign(bpy.data.objects["Hull"], hull_rule)
standard(("Fwd_House", "Bridge", "Funnel"))
