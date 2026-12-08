# After the builders: openings (aft tower store behind the roll-up shutter, forward side bays), materials by face
# orientation and position, smooth shading with hard edges by angle (big flat regions stay flat), Fine_ prefix.
# Adapted from tools/blender/jiangdao/post.py.
import bpy, bmesh, math, json
from mathutils import Vector
from shlib import (mat, kx, hb_de, side_x, D01, D02, D03, MAIN, WELL_Y0, WELL_Y1, Y_STERN, ROOTNAME)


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


# aft tower: store interior 0.15 walls, door opening 3.8 x 3.9 in the aft face (spec 5)
G = bpy.data.objects["Aft_Tower"]
STORE = dict(x=kx(2.6) - 0.15, y0=-23.55, y1=-17.35, z0=D01 - 0.01, z1=D01 + 4.6)
box_cut(G, "store", -STORE["x"], STORE["x"], STORE["y0"], STORE["y1"], STORE["z0"], STORE["z1"])
box_cut(G, "store_door", -1.9, 1.9, -23.9, STORE["y0"] + 0.05, STORE["z0"] - 0.05, D01 + 3.9)
# forward side bays (spec 2.6): recess through the link block and the main block, 3.0 deep since Takeru's
# 2026-12-08 note that each bay holds a rescue boat (was 1.2 for a stowed ladder)
BAY_D = 3.0
for nm in ("Link_Block", "Main_Block"):
    ob = bpy.data.objects[nm]
    for s in (-1, 1):
        x0, x1 = sorted((s * (hb_de(8.85) - BAY_D), s * 9.5))
        box_cut(ob, "sidebay", x0, x1, 4.8, 12.9, 6.5, 8.8)


def convexify(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.connect_verts_concave(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(ob.data); bm.free()


def assign(ob, rule):
    convexify(ob)
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    old = [m.name if m else "M_Super" for m in me.materials]
    mw = ob.matrix_world
    picks = [rule(f, old[min(f.material_index, len(old) - 1)] if old else "M_Super", mw) for f in bm.faces]
    bm.free()
    names = list(dict.fromkeys(picks))
    me.materials.clear()
    for n in names:
        me.materials.append(mat(n))
    for p, n in zip(me.polygons, picks):
        p.material_index = names.index(n)


def hull_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.y < -0.85 and c.y < Y_STERN + 0.1:
        return "M_Transom"
    if n.z > 0.7 and c.z > 3.0:
        if c.y > 21.3:
            return "M_Foredeck"
        return "M_Deck"
    if n.y > 0.7 and abs(c.y - WELL_Y1) < 0.2 and c.z > MAIN:
        return "M_Super"                                                  # forward wall of the boat wells
    return "M_Hull"


assign(bpy.data.objects["Hull"], hull_rule)


def block_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if cur != "M_Super":
        return cur
    if n.z > 0.7:
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Soffit"
    return "M_Super"


def tower_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    inside = abs(c.x) < STORE["x"] + 0.02 and STORE["y0"] - 0.02 < c.y < STORE["y1"] + 0.02 and c.z < STORE["z1"] + 0.02
    outer_aft = n.y < -0.9 and c.y < STORE["y0"] - 0.1
    if inside and not outer_aft:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_Soffit" if n.z < 0 else "M_DeckLight")
    return block_rule(f, cur, mw)


def bay_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if 4.75 < c.y < 12.95 and 6.45 < c.z < 8.85 and abs(c.x) > hb_de(8.85) - BAY_D - 0.05 and abs(c.x) < hb_de(c.y) - 0.02:
        return "M_Interior"
    return block_rule(f, cur, mw)


def funnel_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    if cur == "M_Super" and n.z > 0.7:
        return "M_FunnelBlack"                     # sh1 critic: top read deck green; refs show a black recessed top
    return block_rule(f, cur, mw)


def roof_white_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    if cur == "M_Super" and n.z > 0.7:
        return "M_Super"                           # sh1 critic: flight control cabin roof is white in ref2
    return block_rule(f, cur, mw)


def deck_slab_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.z > 0.7:
        return "M_FlightDeck" if c.y < -32.0 + 0.01 or (c.y < -24 and abs(c.x) < 4.5) else "M_DeckTop"
    if n.z < -0.7:
        return "M_Soffit"
    return "M_Super"


for ob in bpy.data.objects:
    if ob.type != 'MESH' or ob.get("module_preview"):
        continue
    if ob.name in ("Fwd_House", "Deck03", "Wheelhouse", "Wheelhouse_Roof", "Aft_Block", "Deck02_Aft",
                   "Funnel_Casing", "Bulwark", "Stern_Portals"):
        assign(ob, block_rule)
assign(bpy.data.objects["Funnel"], funnel_rule)


def plate_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    return "M_Soffit" if cur == "M_Super" and n.z < -0.7 else cur   # sh2 critic: 48 deg sloped face read as a green sliver


assign(bpy.data.objects["Fashion_Plates"], plate_rule)
assign(bpy.data.objects["Control_Cabin"], roof_white_rule)
for nm in ("Link_Block", "Main_Block"):
    assign(bpy.data.objects[nm], bay_rule)
assign(G, tower_rule)
assign(bpy.data.objects["Flight_Deck"], deck_slab_rule)


def strip_rule(f, cur, mw):
    c = mw @ f.calc_center_median(); n = (mw.to_3x3() @ f.normal).normalized()
    if n.z > 0.7:
        return "M_FlightDeck" if c.z > D01 - 0.05 else "M_Soffit"
    return "M_Super"


assign(bpy.data.objects["Strip_Casing"], strip_rule)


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

for nm in json.loads(bpy.data.objects[ROOTNAME].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
