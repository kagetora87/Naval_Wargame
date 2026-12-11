# Test boat after the builders: non-skid on walking surfaces, smooth shading with hard edges by angle, Fine_ names.
import bpy
from shipkit.post import assign, harden_all, apply_fine
from test_boatlib import collar_inner, S


def deck_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.z > 0.9 and 0.15 < c.z < 0.30 and abs(c.x) < collar_inner(S(c.y)) - 0.01:
        return "M_NonSkid"
    return cur


def top_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    return "M_NonSkid" if (cur == "M_Gel" and n.z > 0.97) else cur


assign(bpy.data.objects["Hull"], deck_rule)
for nm in ("Aft_Lockers", "Fwd_Seat", "Bow_Locker", "Transom"):
    assign(bpy.data.objects[nm], top_rule)
harden_all(hull_deg=32, other_deg=40)
apply_fine()
