# After the builders: stern openings cut through the shell, materials by face orientation and position, small edge bevels on
# the blocks, smooth shading with hard edges by angle (big flat regions stay flat), Fine_ prefix.
import bpy, bmesh, math, json
from mathutils import Vector
from tolib import mat, hb_de, shell_z, deck_z, Y_STERN, ROOTNAME, BOOT, FD_Z, UN_Z, transom_y, Part
from shipkit.post import assign, bevel_edges, block_rule, boolean_cut, harden_all, apply_fine


# ---- stern openings (spec 2.4): stadium-shaped holes through the shell into the dark mooring-deck room
def stadium(c, n, w, h, depth):
    P = Part("_cut%d" % len(cuts))
    t = Vector((0, 0, 1)).cross(n).normalized(); u = Vector((0, 0, 1))
    r = h / 2
    ring = []
    for cx, a0 in ((w / 2 - r, -90), (-(w / 2 - r), 90)):
        for k in range(9):
            a = math.radians(a0 + 180 * k / 8)
            ring.append((cx + r * math.cos(a), r * math.sin(a)))
    P.rings([[c - n * depth + t * x + u * z for x, z in ring], [c + n * depth + t * x + u * z for x, z in ring]], "M_Interior")
    return P.build()


hull = bpy.data.objects["Hull"]
cuts = []
for s in (-1, 1):
    for y in (-109.8, -105.6, -101.4, -97.2, -93.0):
        cuts.append(stadium(Vector((s * hb_de(y), y, 9.65)), Vector((s, 0, 0)), 3.4, 1.5, 1.2))
for x in (-9.4, -3.6, 3.6, 9.4):
    cuts.append(stadium(Vector((x, transom_y(9.65), 9.65)), Vector((0, -1, 0)), 4.0, 1.5, 1.2))
boolean_cut(hull, cuts)                             # pocket faces keep the cutter's dark M_Interior


def hull_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if cur == "M_Interior":
        return "M_Interior"                                 # opening jambs from the boolean
    if c.z < -0.02:
        return "M_Antifoul"
    if c.z < BOOT - 0.02 and abs(n.z) < 0.9:
        return "M_BootTop"
    if n.y < -0.8 and c.y < Y_STERN + 2.2 and c.z < FD_Z - 0.1:
        return "M_Transom"
    inner = abs(c.x) < hb_de(c.y) - 0.1
    if n.z > 0.6 and c.z > 1.0:
        if not inner:
            return "M_HullFit"                              # bulwark cap
        if c.y < -85.4 and abs(c.z - FD_Z) < 0.1:
            return "M_FlightDeck"
        return "M_Deck"
    if c.z > 1.0 and inner and abs(n.y) < 0.7 and n.x * (1 if c.x >= 0 else -1) < -0.3:
        return "M_Bulwark"                                  # inside face of the bulwark screens (faces inboard)
    if inner and abs(n.y) > 0.7 and c.z > UN_Z - 0.1:
        return "M_Super"                                    # step bulkheads across the ship (bridge base, screen wall)
    return "M_Hull"


assign(hull, hull_rule)


BLOCKS = ("Fwd_House", "Bridge_Lower", "Bridge_Top", "Pilot_Top", "Spine", "Shoulders", "Aft_House", "Elevator_Trunk",
          "Aft_Upper", "Intakes", "Hangar", "Helo_Control", "Wing_Decks", "Bridge_Galleries")
for nm in BLOCKS:
    o = bpy.data.objects.get(nm)
    if o:
        bevel_edges(o, 0.06)


for nm in BLOCKS + ("Funnel_Fwd", "Funnel_Aft"):
    o = bpy.data.objects.get(nm)
    if o:
        assign(o, block_rule)
for nm in ("Pilot_Top", "Helo_Control"):                    # light-grey (near white) roofs (spec 3)
    o = bpy.data.objects[nm]
    assign(o, lambda f, cur, mw: "M_RoofLight" if cur == "M_DeckTop" else cur)


harden_all(25, 35)
apply_fine()
