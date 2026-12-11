# Shared ship kit: the post-build pass every ship runs after its builders (docs/workflows/ship-kit.md):
# materials by face rule, small edge bevels on blocks, smooth shading with hard edges by angle, Fine_ prefix.
# Functions copied from tools/blender/taoe/post.py.
import bpy, bmesh, math, json
from mathutils import Vector
from .geo import mat, Part, CFG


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


def block_rule(f, cur, mw):
    """Default superstructure rule: tops M_DeckTop, undersides M_Soffit, walls keep M_Super."""
    n = (mw.to_3x3() @ f.normal).normalized()
    if cur != "M_Super":
        return cur
    if n.z > 0.7:
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Soffit"
    return "M_Super"


def boolean_cut(target, cutters):
    """Difference of the joined cutters from target (EXACT, cut faces keep the cutter's material); cutters removed."""
    bpy.ops.object.select_all(action='DESELECT')
    for c in cutters[1:]:
        c.select_set(True)
    cutters[0].select_set(True)
    bpy.context.view_layer.objects.active = cutters[0]
    bpy.ops.object.join()
    cutter = bpy.context.view_layer.objects.active
    mod = target.modifiers.new("cut", 'BOOLEAN'); mod.operation = 'DIFFERENCE'; mod.object = cutter; mod.solver = 'EXACT'
    mod.material_mode = 'TRANSFER'
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier="cut")
    bpy.data.objects.remove(cutter, do_unlink=True)


def harden_all(hull_deg=25, other_deg=35):
    for ob in bpy.data.objects:
        if ob.type == 'MESH' and not ob.get("module_preview"):
            harden(ob, hull_deg if ob.name.startswith("Hull") else other_deg)


def apply_fine():
    """Rename every part marked with geo.fine() to Fine_<name> (hidden beyond 450 m, no sun shadow in game)."""
    for nm in json.loads(bpy.data.objects[CFG["root"]].get("fine_parts", "[]")):
        o = bpy.data.objects.get(nm)
        if o:
            o.name = "Fine_" + nm
            o.data.name = o.name


def standard(blocks, hull_deg=25, other_deg=35, bevel=0.06):
    """The usual tail of a ship's post.py: bevel + block rule on the named blocks, harden everything, Fine_ names."""
    for nm in blocks:
        o = bpy.data.objects.get(nm)
        if o:
            bevel_edges(o, bevel)
            assign(o, block_rule)
    harden_all(hull_deg, other_deg)
    apply_fine()
