# After the builders: stern openings cut through the shell, materials by face orientation and position, small edge bevels on
# the blocks, smooth shading with hard edges by angle (big flat regions stay flat), Fine_ prefix.
import bpy, bmesh, math, json
from mathutils import Vector
from tolib import mat, hb_de, shell_z, deck_z, Y_STERN, ROOTNAME, BOOT, FD_Z, UN_Z, transom_y, Part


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
bpy.ops.object.select_all(action='DESELECT')
for c in cuts[1:]:
    c.select_set(True)
cuts[0].select_set(True)
bpy.context.view_layer.objects.active = cuts[0]
bpy.ops.object.join()
cutter = bpy.context.view_layer.objects.active
mod = hull.modifiers.new("cut", 'BOOLEAN'); mod.operation = 'DIFFERENCE'; mod.object = cutter; mod.solver = 'EXACT'
mod.material_mode = 'TRANSFER'                      # pocket faces keep the cutter's dark M_Interior
bpy.context.view_layer.objects.active = hull
bpy.ops.object.modifier_apply(modifier="cut")
bpy.data.objects.remove(cutter, do_unlink=True)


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


BLOCKS = ("Fwd_House", "Bridge_Lower", "Bridge_Top", "Pilot_Top", "Spine", "Shoulders", "Aft_House", "Elevator_Trunk",
          "Aft_Upper", "Intakes", "Hangar", "Helo_Control", "Wing_Decks", "Bridge_Galleries")
for nm in BLOCKS:
    o = bpy.data.objects.get(nm)
    if o:
        bevel_edges(o, 0.06)


def block_rule(f, cur, mw):
    n = (mw.to_3x3() @ f.normal).normalized()
    if cur != "M_Super":
        return cur
    if n.z > 0.7:
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Soffit"
    return "M_Super"


for nm in BLOCKS + ("Funnel_Fwd", "Funnel_Aft"):
    o = bpy.data.objects.get(nm)
    if o:
        assign(o, block_rule)
for nm in ("Pilot_Top", "Helo_Control"):                    # light-grey (near white) roofs (spec 3)
    o = bpy.data.objects[nm]
    assign(o, lambda f, cur, mw: "M_RoofLight" if cur == "M_DeckTop" else cur)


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
        harden(ob, 25 if ob.name.startswith("Hull") else 35)

for nm in json.loads(bpy.data.objects[ROOTNAME].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
