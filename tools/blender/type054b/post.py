# After the builders: openings cut into the blocks and hull (hangar, boat bays, torpedo recesses, transom ports),
# materials by face orientation and position, smooth shading with hard edges by angle, Fine_ prefix.
import bpy, bmesh, math, json
from mathutils import Vector
from jklib import mat, HB_KN, deck_z, transom_y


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


def cyl_cut(target, name, c, r, depth, axis='Y'):
    def f(b):
        bmesh.ops.create_cone(b, cap_ends=True, segments=20, radius1=r, radius2=r, depth=depth)
        for v in b.verts:
            x, y, z = v.co
            v.co = Vector((c[0] + x, c[1] + z, c[2] + y)) if axis == 'Y' else Vector((c[0] + z, c[1] + y, c[2] + x))
    apply_cut(target, cutter(name, f))


aft = bpy.data.objects["Super_Aft"]
box_cut(aft, "hangar_door", -2.7, 2.7, -49.5, -46.6, 4.9, 9.6)
box_cut(aft, "hangar_room", -3.0, 3.0, -47.25, -31.0, 4.9, 9.9)
for s in (-1, 1):
    xo = 10.0; xi = float(HB_KN(-26.75)) - 4.5
    box_cut(aft, "boatbay", min(s * xi, s * xo), max(s * xi, s * xo), -30.5, -23.0, 6.0, 9.2)
    xi = float(HB_KN(-36.9)) - 3.6
    box_cut(aft, "torpedo", min(s * xi, s * xo), max(s * xi, s * xo), -38.0, -35.8, 6.2, 7.5)
hull = bpy.data.objects["Hull"]
ty = transom_y(2.0)
box_cut(hull, "vds", 0.6, 2.6, ty - 1.0, ty + 0.6, 0.9, 2.7)
cyl_cut(hull, "towed", (-0.4, ty, 2.3), 0.5, 1.2)
for x in (-3.8, 3.2, 5.0):
    cyl_cut(hull, "moor", (x, ty, 3.0), 0.25, 1.0)
for s in (-1, 1):
    for y in (-66.0, -58.0):
        cyl_cut(hull, "moor_side", (s * float(HB_KN(y)), y, 3.2), 0.25, 1.0, axis='X')


def assign(ob, rule):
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
    if n.z > 0.7 and c.z > 4.6:
        if c.y < -48.5:
            return "M_FlightDeck"
        if c.y > 25.0:
            return "M_Foredeck"
        return "M_Deck"
    if c.y < -72.0 and n.y < -0.6 and c.z > -0.3:
        return "M_Transom"
    if c.y < -71.6 and n.y > -0.5 and 0.8 < c.z < 3.6:
        return "M_Interior"                                               # inside the transom ports
    if any(abs(c.y - yp) < 0.3 for yp in (-66.0, -58.0)) and 2.9 < c.z < 3.5 and abs(c.x) < float(HB_KN(c.y)) - 0.08 and abs(n.x) < 0.5:
        return "M_Interior"                                               # inside the side mooring ports
    return "M_Hull"


assign(hull, hull_rule)


def block_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if cur not in ("M_Super",):
        return cur
    if n.z > 0.7:
        if c.z < 5.6 or (-15.1 < c.y < -0.9 and c.z < 6.0):
            return "M_Deck"
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Interior"
    return "M_Super"


def aft_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if -47.3 < c.y < -30.9 and abs(c.x) < 3.05 and c.z < 9.95 and n.y > -0.9:
        return "M_Interior"
    for (y0, y1, z0, z1, d) in ((-30.5, -23.0, 6.0, 9.2, 4.5), (-38.0, -35.8, 6.2, 7.5, 3.6)):
        if y0 - 0.01 < c.y < y1 + 0.01 and z0 - 0.01 < c.z < z1 + 0.01 and abs(c.x) < float(HB_KN(c.y)) - 0.15 and n.x * (1 if c.x > 0 else -1) < 0.8:
            return "M_Interior"
    return block_rule(f, cur)


for nm in ("Super_Fwd", "Super_Fairings", "Super_CIWSHouse", "Super_Bridge", "Super_MastFwd", "Super_Well",
           "Super_MastAft", "Super_Stack", "Super_HHQ10Plinth", "Super_FlightControl"):
    assign(bpy.data.objects[nm], block_rule)
assign(aft, aft_rule)


def stack_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if c.z > 15.25:
        return "M_Exhaust"                                                # black stack top (ref2)
    return block_rule(f, cur)


assign(bpy.data.objects["Super_Stack"], stack_rule)


def harden(ob, deg):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    lim = math.radians(deg)
    for e in bm.edges:
        e.smooth = (len(e.link_faces) == 2 and e.calc_face_angle(0) < lim)
    for f in bm.faces:
        f.smooth = True
    bm.to_mesh(me); bm.free()


for ob in bpy.data.objects:
    if ob.type == 'MESH':
        harden(ob, 28 if ob.name == "Hull" else 35)

for nm in json.loads(bpy.data.objects["Type054B"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
