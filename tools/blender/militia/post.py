# After the builders: materials by face orientation and position, smooth shading with hard edges by angle (big flat
# regions stay flat), Fine_ prefix. Adapted from tools/blender/shucha/post.py.
import bpy, bmesh, math, json
from mmlib import mat, hb_de, shell_z, deck_z, BLUE_TOP, BREAK_Y, Y_STERN, ROOTNAME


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
    if n.y < -0.8 and c.y < Y_STERN + 1.2 and c.z > 0.3:
        return "M_Transom"
    if n.z > 0.6 and c.z > 1.0:
        return "M_HullFit" if abs(c.x) > hb_de(c.y) - 0.135 else "M_Deck"     # bulwark top / deck
    if n.y < -0.6 and BREAK_Y - 0.4 < c.y < BREAK_Y + 0.4 and abs(c.x) < hb_de(c.y) - 0.1:
        return "M_Super"                                     # forecastle break bulkhead (white)
    if c.z > 1.0 and n.x * (1 if c.x >= 0 else -1) < -0.3:
        return "M_Bulwark"                                   # inside face of the bulwarks (faces inboard)
    return "M_Hull"


# critic 3: knife-edged blocks read as primitives. Round every sharp edge of the superstructure blocks (not the
# foot edges that sit on a deck, which would open a groove) with a small two-segment bevel.
def bevel_edges(ob, width, min_deg=40.0, segs=2):
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.normal_update()
    zmin = min(v.co.z for v in bm.verts)
    edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(min_deg)
             and not (e.verts[0].co.z < zmin + 0.03 and e.verts[1].co.z < zmin + 0.03)]
    if edges:
        bmesh.ops.bevel(bm, geom=edges, offset=width, offset_type='OFFSET', segments=segs, profile=0.5, affect='EDGES',
                        clamp_overlap=True)
    bm.to_mesh(ob.data); bm.free()
    return len(edges)


for nm, w in (("House_A", 0.04), ("Boat_Deck", 0.025), ("Wheelhouse", 0.04), ("Compass_Deck", 0.03), ("House_D", 0.04),
              ("Funnel_Deck", 0.03), ("Funnel_P", 0.03), ("Funnel_S", 0.03)):
    o = bpy.data.objects.get(nm)
    if o:
        print("bevel", nm, bevel_edges(o, w))

assign(bpy.data.objects["Hull"], hull_rule)


def block_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    if cur != "M_Super":
        return cur
    if n.z > 0.7:
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Soffit"
    return "M_Super"


def roof_white_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    if cur == "M_Super" and n.z < -0.7:
        return "M_Soffit"
    return cur


for nm in ("House_A", "Boat_Deck", "Wheelhouse", "Compass_Deck", "House_D", "Funnel_Deck"):
    assign(bpy.data.objects[nm], block_rule)
for nm in ("Funnel_P", "Funnel_S"):
    assign(bpy.data.objects[nm], roof_white_rule)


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
