# USS Bunker Hill (CG-52) after the builders: hull materials by height and face direction, sonar dome rubber window,
# flight deck surface, then the kit's standard tail (block bevels + top/soffit rule, smooth shading with hard edges by
# angle, Fine_ names).
import bpy
from shipkit.post import assign, standard
from cg52lib import BOOT, hb_de, Y_STERN, transom_y


def hull_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.y < -0.8 and c.y < Y_STERN + 1.0 and c.z > 0.0:                       # transom grey to the waterline (critic r1 K11)
        return "M_Transom"
    if c.z < -1.6:                                                                 # black boot top carried 1.6 m under the
        return "M_Antifoul"                                                        # waterline so red stays out of view (K2)
    if c.z < BOOT - 0.02 and abs(n.z) < 0.9:
        return "M_BootTop"
    if n.z > 0.6 and abs(c.x) < hb_de(c.y) - 0.05:
        return "M_Fcsle" if 46.5 < c.y < 69.5 else "M_Deck"
    if n.y < -0.8 and c.y < Y_STERN + 1.0:
        return "M_Transom"
    return "M_Hull"


def dome_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    return "M_Rubber" if (n.z < -0.35 and c.y > 66.0) or c.y > 77.6 else "M_Antifoul"


def fdeck_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    if n.z > 0.7:
        return "M_FlightDeck"
    return "M_Soffit" if n.z < -0.7 else "M_Super"


def deck_top(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    return "M_Deck" if n.z > 0.7 else cur


def cut_loop(ob, z):
    """Clean edge loop at height z (boot-top / antifouling line), so the per-face rule gives a straight line."""
    import bmesh
    from mathutils import Vector
    bm = bmesh.new(); bm.from_mesh(ob.data)
    zl = (ob.matrix_world.inverted() @ Vector((0, 0, z))).z
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, zl), plane_no=(0, 0, 1))
    bm.to_mesh(ob.data); bm.free()


cut_loop(bpy.data.objects["Hull"], -1.6)
assign(bpy.data.objects["Hull"], hull_rule)
assign(bpy.data.objects["Hull_Dome"], dome_rule)
assign(bpy.data.objects["Flight_Deck"], fdeck_rule)
for nm in ("Break_Deck", "Link_House_Low", "Aft_House_Low"):
    assign(bpy.data.objects[nm], deck_top)
standard(("Fwd_Block_Low", "Fwd_Block", "Bridge", "Bridge_Roof", "Link_House", "Mast_House", "Fwd_Funnel_House",
          "Hangar", "Aft_Block", "Aft_Funnel_House", "Flight_Deck_House", "Break_Deck", "Link_House_Low", "Aft_House_Low"))
