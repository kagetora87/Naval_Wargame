# After the builders: hangar bays cut behind the roller doors, materials by face orientation and height,
# smooth shading with hard edges by angle.
import bpy, bmesh, math
from ddglib import mat

def box_cut(target, name, x0, x1, y0, y1, z0, z1):
    me = bpy.data.meshes.new(name); b = bmesh.new()
    bmesh.ops.create_cube(b, size=1.0)
    for v in b.verts:
        v.co.x = (x0 + x1) / 2 + v.co.x * (x1 - x0)
        v.co.y = (y0 + y1) / 2 + v.co.y * (y1 - y0)
        v.co.z = (z0 + z1) / 2 + v.co.z * (z1 - z0)
    b.to_mesh(me); b.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    m = target.modifiers.new(name, 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = o
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=name)
    bpy.data.objects.remove(o, do_unlink=True)

hg = bpy.data.objects["Super_Hangars"]
for s in (-1, 1):
    box_cut(hg, "bay", s * 6.6 - 2.5, s * 6.6 + 2.5, -53.5, -41.0, 3.6, 8.4)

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
    if n.z > 0.7 and c.z > 3.5:
        if c.y < -53.0:
            return "M_FlightDeck"
        if c.y > 34.0:
            return "M_Foredeck"
        return "M_Deck"
    return "M_Hull"
assign(bpy.data.objects["Hull"], hull_rule)

def super_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if cur not in ("M_Super",):
        return cur
    if n.z > 0.7:
        return "M_Deck"
    return "M_Super"
for nm in ("Super_Fwd", "Super_Mid", "Super_Aft", "Super_Hangars", "Super_BridgeWings", "Super_HangarFairing",
           "CIWS_Fwd_Pedestal", "Director_Fwd_Pedestal", "Super_Breakwater", "Mk38_Pedestals"):
    assign(bpy.data.objects[nm], super_rule)

def hangar_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if abs(abs(c.x) - 6.6) < 2.52 and -53.4 < c.y < -40.9 and 3.6 < c.z < 8.45 and not (n.y < -0.9 and c.y < -52.95):
        return "M_Interior"
    return super_rule(f, cur)
assign(bpy.data.objects["Super_Hangars"], hangar_rule)

def bridge_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if 18.35 < c.z < 19.35 and n.z < 0.5 and c.y > 23.7:
        return "M_Glass"
    if n.z > 0.7:
        return "M_Super"            # haze-grey roof like the walls (refs), not deck-dark
    return "M_Super"
assign(bpy.data.objects["Super_Bridge"], bridge_rule)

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
        harden(ob, 30 if ob.name == "Hull" else 35)

# transom faces get their own unique map (name, Nixie ports)
def transom_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if cur == "M_Hull" and n.y < -0.6 and c.y < -73.0:
        return "M_Transom"
    return cur
assign(bpy.data.objects["Hull"], transom_rule)
for nm in ("Hull_SonarDome",):
    ob = bpy.data.objects[nm]
    ob.data.materials.clear(); ob.data.materials.append(mat("M_SonarDome"))

# small parts the game hides beyond 450 m and keeps out of sun shadows: prefix Fine_ (ModelRig.Fine)
import json
for nm in json.loads(bpy.data.objects["DDG51"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
