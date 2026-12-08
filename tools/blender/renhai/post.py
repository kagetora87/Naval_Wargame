# After the builders: openings cut into the blocks and hull (hangars, boat bays, VLS wells, mooring ports),
# materials by face orientation and position, smooth shading with hard edges by angle, Fine_ prefix.
import bpy, bmesh, math, json
from mathutils import Vector
from rhlib import mat, HB_KN, Z_KN, HB_DE, deck_z, transom_y, wall_x, hull_hb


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


aft = bpy.data.objects["Deckhouse_Aft"]
for s in (-1, 1):
    x0, x1 = sorted((s * 1.8, s * 7.2))
    box_cut(aft, "hangar_door", x0, x1, -65.0, -62.8, 4.75, 9.4)
    x0, x1 = sorted((s * 1.3, s * 7.5))
    box_cut(aft, "hangar_room", x0, x1, -62.9, -45.0, 4.75, 10.3)
lo = bpy.data.objects["Super_Lower"]
BB = (-1.9, 7.45, 7.3, 10.7)
for s in (-1, 1):
    xi = wall_x(3.0, 9.0) - 3.6
    x0, x1 = sorted((s * xi, s * 12.0))
    box_cut(lo, "boatbay", x0, x1, BB[0], BB[1], BB[2], BB[3])
hull = bpy.data.objects["Hull"]
box_cut(hull, "vls_f", -4.85, 4.85, 40.65, 53.35, 6.4, 9.6)
box_cut(hull, "vls_a", -4.85, 4.85, -39.15, -29.65, 5.6, 8.0)
for s in (-1, 1):
    for y in (54.3, 66.5, 78.1):
        z = float(Z_KN(y)) - 0.65
        cyl_cut(hull, "moor_bow", (s * float(HB_KN(y)), y, z), 0.25, 1.4, axis='X')
    for y in (-87.7, -78.6):
        cyl_cut(hull, "moor_aft", (s * float(HB_KN(y)), y, 1.7), 0.25, 1.4, axis='X')
    cyl_cut(hull, "moor_tr", (s * 5.2, transom_y(2.6), 2.6), 0.3, 1.4)
    box_cut(hull, "moor_tr_r", s * 5.2 - 0.45, s * 5.2 + 0.45, transom_y(3.4) - 0.5, transom_y(3.4) + 0.5, 3.15, 3.65)
# port bower anchor pocket
# set into the flared plating at Y 79.2 (ref2: forward of the number); inner face 0.35 m inside the plating at mid height
box_cut(hull, "anchor_pocket", -float(hull_hb(79.2, 4.6)) - 1.0, -float(hull_hb(79.2, 4.6)) + 0.35, 78.4, 80.0, 3.6, 5.6)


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


def in_vls(c):
    return abs(c.x) < 4.86 and (40.6 < c.y < 53.4 or -39.2 < c.y < -29.6)


def hull_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if in_vls(c) and c.z > 5.5:
        return "M_Interior"
    if n.z > 0.7 and c.z > 4.6:
        if c.y < -63.6:
            return "M_FlightDeck"
        if c.y > 22.2:
            return "M_Foredeck"
        return "M_Deck"
    if c.y < -88.4 and n.y < -0.6 and c.z > -0.3:
        return "M_Transom"
    if c.z > 0.5 and abs(n.z) < 0.9 and ((abs(c.x) > 5.0 and -88.0 < c.y < 89.0 and abs(c.x) < hull_hb(c.y, c.z) - 0.05)
                                          or (c.y > transom_y(c.z) + 0.05 and c.y < -87.0)):
        return "M_Interior"                                               # inside mooring ports and the anchor pocket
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
    if 1.25 < abs(c.x) < 7.55 and -62.95 < c.y < -44.95 and c.z < 10.35:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_Interior" if n.z < 0 else "M_Deck")
    if 1.75 < abs(c.x) < 7.25 and c.y < -62.75 and c.z < 9.45 and abs(n.y) < 0.9:
        return "M_HangarWall"                                             # door reveals
    return block_rule(f, cur)


def lower_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if BB[0] - 0.02 < c.y < BB[1] + 0.02 and BB[2] - 0.02 < c.z < BB[3] + 0.02 and abs(c.x) < wall_x(c.y, c.z) - 0.04:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_Interior" if n.z < 0 else "M_Deck")
    return block_rule(f, cur)


for ob in bpy.data.objects:
    if ob.type != 'MESH' or ob.get("module_preview"):
        continue
    if ob.name in ("Super_Band", "Super_Gallery", "Bridge_Block", "Bridge_Bulwark", "Array_Shoulders", "Mast", "Mid_A",
                   "Mid_B", "Mid_Slope", "Mid_Aft", "Aft_House", "Aft_House_Upper", "CIWS_House", "Mast_Head"):
        assign(ob, block_rule)
assign(aft, aft_rule)
assign(lo, lower_rule)


def stack_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if c.z > 17.15:
        return "M_Exhaust"                                                # black casing top, rim and well
    return block_rule(f, cur)


for nm in ("Stack_Fwd", "Stack_Aft"):
    assign(bpy.data.objects[nm], stack_rule)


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
    if ob.type == 'MESH' and not ob.get("module_preview"):
        harden(ob, 25 if ob.name == "Hull" else 35)

for nm in json.loads(bpy.data.objects["Renhai"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
