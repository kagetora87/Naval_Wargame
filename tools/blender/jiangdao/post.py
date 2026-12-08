# After the builders: openings cut into the hull and blocks (torpedo bays with their shutter openings and hull-side flap
# ports, transom VDS recess and window port), materials by face orientation and position, smooth shading with hard edges
# by angle (big flat regions stay flat), Fine_ prefix. Adapted from tools/blender/luyang3/post.py.
import bpy, bmesh, math, json
from mathutils import Vector
from jdlib import (mat, deck_z, transom_y, wall_x, hull_hb, FLIGHT_DECK, BULKHEAD, TORP_BAY, TDOOR, TPORT, WELL_DECK)


def cutter(name, verts_fn):
    me = bpy.data.meshes.new(name); b = bmesh.new()
    verts_fn(b)
    b.to_mesh(me); b.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    return o


def apply_cut(target, o):
    m = target.modifiers.new(o.name, 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = o
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.data.objects.remove(o, do_unlink=True)


def box_cut(target, name, x0, x1, y0, y1, z0, z1):
    def f(b):
        bmesh.ops.create_cube(b, size=1.0)
        for v in b.verts:
            v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0), (z0 + z1) / 2 + v.co.z * (z1 - z0)))
    apply_cut(target, cutter(name, f))


B = TORP_BAY
F = bpy.data.objects["Aft_House"]
for s in (-1, 1):
    x0, x1 = sorted((s * B["x0"], s * B["x1"]))
    box_cut(F, "torp_bay", x0, x1, B["y0"], B["y1"], B["z0"] - 0.05, B["z1"])
    x0, x1 = sorted((s * TDOOR["x0"], s * TDOOR["x1"]))
    box_cut(F, "torp_door", x0, x1, BULKHEAD - 0.3, B["y0"] + 0.05, TDOOR["z0"] - 0.1, TDOOR["z1"])
    x0, x1 = sorted((s * (B["x1"] - 0.05), s * 7.0))
    box_cut(F, "torp_port", x0, x1, TPORT["y0"], TPORT["y1"], TPORT["z0"], TPORT["z1"])

hull = bpy.data.objects["Hull"]
box_cut(hull, "vds", -2.6, -0.9, -44.6, -42.0, 1.4, 4.6)                 # towed sonar opening (ref7)
box_cut(hull, "tport", -4.3, -3.05, -44.6, -43.9, 3.6, 4.55)             # open port window


def convexify(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.connect_verts_concave(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(ob.data); bm.free()


def assign(ob, rule):
    convexify(ob)
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    old = [m.name if m else "M_Super" for m in me.materials]
    picks = [rule(f, old[min(f.material_index, len(old) - 1)] if old else "M_Super") for f in bm.faces]
    bm.free()
    names = list(dict.fromkeys(picks))
    me.materials.clear()
    for n in names:
        me.materials.append(mat(n))
    for p, n in zip(me.polygons, picks):
        p.material_index = names.index(n)


def hull_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    # transom-only rules: c.y must be at the stern (jd1/jd2 bug: without the upper bound they painted bow faces
    # where the hull narrows to these x values -> black streak and dark stair-step patch around the bow number)
    if -2.65 < c.x < -0.85 and -44.45 < c.y < -41.9 and 1.35 < c.z < 4.65:
        return "M_Interior"                                               # VDS recess
    if -4.35 < c.x < -3.0 and -44.45 < c.y < -43.0 and 3.55 < c.z < 4.6:
        return "M_Portal"
    if n.y < -0.85 and abs(c.y - transom_y(c.z)) < 0.12:
        return "M_Transom"
    if n.z > 0.7 and c.z > 3.0:
        if c.y < -22.3:
            return "M_FlightDeck"
        if c.y > 23.5:
            return "M_Foredeck"
        return "M_Deck"
    return "M_Hull"


assign(hull, hull_rule)


def block_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if cur not in ("M_Super",):
        return cur
    if n.z > 0.7:
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Interior"
    return "M_Super"


def aft_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    outer = (n.y < -0.9 and c.y < B["y0"] - 0.02) or abs(c.x) > wall_x(c.y, c.z) - 0.06
    if B["x0"] - 0.05 < abs(c.x) < B["x1"] + 0.05 and B["y0"] - 0.05 < c.y < B["y1"] + 0.05 and c.z < B["z1"] + 0.05 and not outer:
        return "M_BayWall" if abs(n.z) < 0.7 else ("M_Interior" if n.z < 0 else "M_DeckLight")
    if n.y > 0.9 and abs(c.y - B["y1"]) < 0.05 and abs(c.x) < B["x1"] + 0.05 and c.z < B["z1"]:
        return "M_BayWall"
    if n.y < -0.9 and abs(c.y - BULKHEAD) < 0.06:
        return "M_Bulkhead"                                   # aft bulkhead painted darker than the hull (critic 1, ref1/3/5)
    return block_rule(f, cur)


for ob in bpy.data.objects:
    if ob.type != 'MESH' or ob.get("module_preview"):
        continue
    if ob.name in ("Fwd_House", "Pilothouse", "Tower", "Funnel", "Side_Fins", "Radar_Pylon", "Light_Sill", "Bulwark",
                   "Bridge_Eyebrow"):
        assign(ob, block_rule)
assign(F, aft_rule)


def harden(ob, deg):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    lim = math.radians(deg)
    bm.faces.ensure_lookup_table()
    reg = {}; rarea = []
    for f0 in bm.faces:
        if f0.index in reg:
            continue
        rid = len(rarea); reg[f0.index] = rid; st = [f0]; a = 0.0
        while st:
            f = st.pop(); a += f.calc_area()
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in reg and len(e.link_faces) == 2 and e.calc_face_angle(0) < math.radians(0.5):
                        reg[g.index] = rid; st.append(g)
        rarea.append(a)
    for e in bm.edges:
        ang = e.calc_face_angle(0) if len(e.link_faces) == 2 else math.pi
        big = any(rarea[reg[f.index]] > 6.0 for f in e.link_faces)
        e.smooth = ang < lim and not (big and ang > math.radians(3))
    for f in bm.faces:
        f.smooth = True
    bm.to_mesh(me); bm.free()


for ob in bpy.data.objects:
    if ob.type == 'MESH' and not ob.get("module_preview"):
        harden(ob, 25 if ob.name == "Hull" else 35)

for nm in json.loads(bpy.data.objects["Jiangdao"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
