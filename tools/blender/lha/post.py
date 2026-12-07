# After the builders: the hangar volume, elevator openings, boat bay, side port, boat platform and stern recess are
# cut out of the hull; materials by face orientation and position (hangar deck / overhead / walls, transom,
# boot top); smooth shading with hard edges by angle; small parts renamed Fine_*.
import bpy, bmesh, math, json
from mathutils import Vector
Z_FD_ = 20.0
from lhalib import (mat, HANGAR, HANGAR_Z, HANGAR_TOP, HIGHBAY_TOP, HIGHBAY_Y, OPEN_HW, OPEN_TOP, ELEV_S_Y, ELEV_P_Y, Y_STERN, Z_FAN, Z_GAL, Y_BHD)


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


X0, X1, Y0, Y1 = HANGAR
hull = bpy.data.objects["Hull"]
# one cutter for the whole bay: normal bay + high bay + both openings (a single boolean keeps the cavity clean)
box_cut(hull, "hangar", X0, X1, HIGHBAY_Y - 0.001, Y1, HANGAR_Z, HANGAR_TOP)
box_cut(hull, "highbay", X0, X1, Y0, HIGHBAY_Y + 0.001, HANGAR_Z, HIGHBAY_TOP)
box_cut(hull, "open_s", X1 - 0.5, 17.5, ELEV_S_Y - OPEN_HW, ELEV_S_Y + OPEN_HW, HANGAR_Z, OPEN_TOP)
box_cut(hull, "open_p", -17.5, X0 + 0.5, ELEV_P_Y - OPEN_HW, ELEV_P_Y + OPEN_HW, HANGAR_Z, OPEN_TOP)
# recesses (spec 2.2): starboard boat bay and side port, port boat platform
RECESS = [(13.6, 17.5, -67.0, -59.5, 10.5, 16.0), (13.6, 17.5, -40.0, -31.0, 10.5, 15.6), (-17.5, -13.6, 16.0, 24.0, 13.0, 16.5)]
for i, r in enumerate(RECESS):
    box_cut(hull, "recess%d" % i, *r)
# stern recess above the fantail (galleries under the flight deck overhang)
# stern (lha_stern_spec): everything above the fantail aft of the stern bulkhead goes (full width: the side shells
# step down to the fantail bulwark); the deck-chamfer corners are cut down to the quarter-sponson / RAM deck level
box_cut(hull, "stern", -17.5, 17.5, Y_STERN - 3.0, Y_BHD, Z_FAN - 0.02, 20.5)
box_cut(hull, "corner_s", 15.0, 17.5, Y_BHD - 0.5, -117.0, 16.98, 20.5)
box_cut(hull, "corner_p", -17.5, -15.0, Y_BHD - 0.5, -119.0, Z_GAL - 0.02, 20.5)
# lightening holes through the RAM sponson knees (ref3: three per knee)
kn = bpy.data.objects["Stern_Knees"]
for y in (-127.3, -123.6):
    for k, (x0, x1, z0, z1) in enumerate(((-17.6, -16.4, 15.65, 16.35), (-16.9, -16.25, 14.5, 15.3), (-18.8, -18.0, 16.15, 16.55))):
        box_cut(kn, "knee_hole_%d_%d" % (int(-y * 10), k), x0, x1, y - 0.3, y + 0.3, z0, z1)


def assign(ob, rule):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    old = [m.name if m else "M_Hull" for m in me.materials]
    picks = [rule(f, old[min(f.material_index, len(old) - 1)] if old else "M_Hull") for f in bm.faces]
    bm.free()
    names = list(dict.fromkeys(picks))
    me.materials.clear()
    for n in names:
        me.materials.append(mat(n))
    for p, n in zip(me.polygons, picks):
        p.material_index = names.index(n)


def in_box(c, x0, x1, y0, y1, z0, z1, e=0.02):
    return x0 - e < c.x < x1 + e and y0 - e < c.y < y1 + e and z0 - e < c.z < z1 + e


def hull_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if cur != "M_Hull":
        return cur
    inside = in_box(c, X0, X1, Y0, Y1, HANGAR_Z, HIGHBAY_TOP)
    passage = (in_box(c, X1 - 0.5, 16.3, ELEV_S_Y - OPEN_HW, ELEV_S_Y + OPEN_HW, HANGAR_Z, OPEN_TOP) or
               in_box(c, -16.3, X0 + 0.5, ELEV_P_Y - OPEN_HW, ELEV_P_Y + OPEN_HW, HANGAR_Z, OPEN_TOP))
    if inside or passage:
        if n.z > 0.7:
            return "M_HangarDeck"
        if n.z < -0.7:
            return "M_HangarOverhead"
        return "M_HangarWall" if inside else "M_Interior"
    for r in RECESS:
        if in_box(c, r[0] if r[0] > 0 else r[0], r[1], r[2], r[3], r[4], r[5]) and abs(c.x) < 16.1:
            return "M_Interior"
    if c.y < Y_STERN + 0.05 and n.y < -0.7 and c.z < Z_FAN - 0.1:
        return "M_Transom"
    if c.y < -116.9 and c.z > Z_FAN - 0.1 and n.z > 0.7:
        return "M_Deck"                                                   # cut floors at the stern corners
    if c.y < -116.9 and c.z > Z_FAN - 0.1 and (n.y < -0.7 or abs(c.x) > 13.4 and abs(n.x) > 0.7 and abs(c.x) < 17.0):
        return "M_Super"          # stern bulkhead and corner recess walls (critic r2: aft faces read as red blocks)
    return "M_Hull"


# forward weapons house door openings into the interior (build_island WH_DOORS)
isl = bpy.data.objects["Island"]
WH = [(34.4, 1.3), (19.6, 1.3)]
for i, (yc, hw) in enumerate(WH):
    box_cut(isl, "wh_door_%d" % i, 9.0, 11.6, yc - hw, yc + hw, Z_FD_ - 0.1, 22.4)
    box_cut(isl, "wh_coil_%d" % i, 9.6, 11.6, yc - hw, yc + hw, 22.3, 22.8)          # pocket for the door coil above the head
assign(isl, lambda f, cur: "M_Interior" if any(abs(f.calc_center_median().y - yc) < hw + 0.02 and 9.55 < f.calc_center_median().x < 11.65
                                               and f.calc_center_median().z < 22.8 for yc, hw in WH) else cur)
assign(hull, hull_rule)
for nm in ("Stern_Galleries", "Sponson_Quarter_S"):
    assign(bpy.data.objects[nm], lambda f, cur: "M_Deck" if f.normal.z > 0.7 and cur == "M_Hull" else cur)
assign(bpy.data.objects["FlightDeck"], lambda f, cur: cur if abs(f.normal.z) > 0.5 else "M_Super")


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

for nm in json.loads(bpy.data.objects["LHA"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
