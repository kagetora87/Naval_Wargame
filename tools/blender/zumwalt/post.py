# After the builders: openings (hangar and door recess in the hangar block, uptake wells in the roof, stern boat bay in
# the hull), materials by face orientation and position, smooth shading with hard edges by angle (big flat regions stay
# flat), Fine_ prefix. Adapted from tools/blender/shucha/post.py.
import bpy, bmesh, math, json
from mathutils import Vector
from zwlib import mat, transom_y, ROOTNAME, FWD_DECK, FLT_DECK, STEP_Y, HANGAR_FACE, Y_STERN

T12 = math.tan(math.radians(12))
C_TOP = 30.5
D_TOP = 14.5


def face_y(z):
    return HANGAR_FACE + (z - FLT_DECK) * T12


def cutter_verts(name, verts):
    """Hexahedron cutter from 8 corners: bottom 4 (CCW) then top 4."""
    me = bpy.data.meshes.new(name); b = bmesh.new()
    vs = [b.verts.new(Vector(v)) for v in verts]
    for f in ((0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)):
        b.faces.new([vs[i] for i in f])
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    b.to_mesh(me); b.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    return o


def apply_cut(target, o):
    m = target.modifiers.new(o.name, 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = o
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.data.objects.remove(o, do_unlink=True)


def box(name, x0, x1, y0, y1, z0, z1):
    return cutter_verts(name, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)])


# ---- hangar (spec 2.6, 5): interior 14 wide x 5.5 high, recess 0.5 deep (8.6 wide at the deck, 7.9 at the head), door opening
D = bpy.data.objects["Hangar_Block"]
# zw1 critic: the folded MH-60R stuck through the closed door; the hangar now runs forward under the base tier to Y -29
HANG = dict(x=7.0, y0=-46.0, y1=-29.0, z0=FLT_DECK - 0.1, z1=13.0)
apply_cut(D, box("hangar", -HANG["x"], HANG["x"], HANG["y0"], HANG["y1"], HANG["z0"], HANG["z1"]))
apply_cut(bpy.data.objects["Hull"], box("hangar_h", -HANG["x"], HANG["x"], STEP_Y - 0.5, HANG["y1"], FLT_DECK, FWD_DECK + 0.3))
apply_cut(bpy.data.objects["Base_Tier"], box("hangar_a", -HANG["x"], HANG["x"], STEP_Y - 0.5, HANG["y1"], FWD_DECK - 0.2, HANG["z1"]))
REC = 0.5
z0, z1 = FLT_DECK - 0.1, 13.5
rec = cutter_verts("recess", [(-4.3, face_y(z0) - 2, z0), (4.3, face_y(z0) - 2, z0), (4.3, face_y(z0) + REC, z0), (-4.3, face_y(z0) + REC, z0),
                              (-3.95, face_y(z1) - 2, z1), (3.95, face_y(z1) - 2, z1), (3.95, face_y(z1) + REC, z1), (-3.95, face_y(z1) + REC, z1)])
apply_cut(D, rec)
apply_cut(D, box("door", -3.9, 3.9, face_y(z1) - 1.0, HANG["y0"] + 0.5, z0, 13.45))
apply_cut(D, box("header", -4.0, 4.0, face_y(z1) + REC - 0.3, face_y(z1) + REC + 0.9, 12.9, D_TOP - 0.42))    # rolled door stacks here

# ---- uptake wells in the roof (spec 2.5), 1.5 deep
C = bpy.data.objects["Upper_Tier"]
WELLS = ((-1.5, -7.0), (-19.0, -25.5))
for i, (y0, y1) in enumerate(WELLS):
    apply_cut(C, box("well%d" % i, -2.5, 2.5, y1, y0, C_TOP - 1.5, C_TOP + 1.0))

# ---- stern boat bay (spec 3): trapezoid opening in the transom, bay 8 deep, floor Z 0.9
H = bpy.data.objects["Hull"]
BB = dict(xb=2.85, xt=2.15, z0=0.9, z1=5.9, y=-85.0)
apply_cut(H, cutter_verts("bay", [(-BB["xb"], -96, BB["z0"]), (BB["xb"], -96, BB["z0"]), (BB["xb"], BB["y"], BB["z0"]), (-BB["xb"], BB["y"], BB["z0"]),
                                  (-BB["xt"], -96, BB["z1"]), (BB["xt"], -96, BB["z1"]), (BB["xt"], BB["y"], BB["z1"]), (-BB["xt"], BB["y"], BB["z1"])]))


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


def cn(f, mw):
    return mw @ f.calc_center_median(), (mw.to_3x3() @ f.normal).normalized()


def hull_rule(f, cur, mw):
    c, n = cn(f, mw)
    if BB["y"] - 0.05 < c.y < -90.0 and abs(c.x) < BB["xb"] + 0.05 and BB["z0"] - 0.05 < c.z < BB["z1"] + 0.05 and not (n.y < -0.8 and c.y < -91.5):
        return "M_Interior"                                               # boat bay
    if c.y > BB["y"] - 0.05 and c.y < -84.0 and abs(c.x) < BB["xb"] and BB["z0"] < c.z < BB["z1"]:
        return "M_Interior"
    if n.y < -0.8 and c.y < -91.0:
        return "M_Transom"
    inside = abs(c.x) < HANG["x"] + 0.02 and HANG["y0"] < c.y < HANG["y1"] + 0.02 and c.z < HANG["z1"]
    if inside and c.z < FWD_DECK + 0.3:
        return "M_HangarFloor" if n.z > 0.7 else ("M_HangarCeiling" if n.z < -0.7 else "M_HangarWall")
    if n.z > 0.7 and c.z > 5.0:
        if c.y > STEP_Y:
            return "M_Foredeck"
        if c.y < HANGAR_FACE:
            return "M_FlightDeck"
        return "M_HangarFloor"
    return "M_Hull"


assign(H, hull_rule)


def hangar_rule(f, cur, mw):
    c, n = cn(f, mw)
    inside = abs(c.x) < HANG["x"] + 0.02 and HANG["y0"] - 0.02 < c.y < HANG["y1"] + 0.02 and c.z < HANG["z1"] + 0.02
    if inside:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_HangarCeiling" if n.z < 0 else "M_HangarFloor")
    if abs(c.x) < 4.02 and c.y > face_y(c.z) + REC - 0.35 and c.z < D_TOP - 0.4:
        return "M_HangarWall"                                              # reveal of the door opening
    return "M_Composite"


assign(D, hangar_rule)


def upper_rule(f, cur, mw):
    c, n = cn(f, mw)
    if abs(c.x) < 2.52 and any(y1 - 0.02 < c.y < y0 + 0.02 for y0, y1 in WELLS) and c.z < C_TOP - 0.01:
        return "M_Exhaust"
    if n.z > 0.7:
        return "M_RoofTop"
    return "M_Composite"


assign(C, upper_rule)


def base_rule(f, cur, mw):
    c, n = cn(f, mw)
    if abs(c.x) < HANG["x"] + 0.02 and c.y < HANG["y1"] + 0.02 and c.z < HANG["z1"] + 0.02:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_HangarCeiling" if n.z < 0 else "M_HangarFloor")
    if n.z > 0.7:
        return "M_RoofTop"
    if n.z < -0.7:
        return "M_Soffit"
    return cur


for nm in ("Base_Tier", "Bridge_Shelf"):
    assign(bpy.data.objects[nm], base_rule)


def roof_rule(f, cur, mw):
    c, n = cn(f, mw)
    if n.z > 0.7:
        return "M_RoofTop"
    if n.z < -0.7:
        return "M_HangarCeiling" if abs(c.x) < HANG["x"] and c.y > HANG["y0"] else "M_Soffit"
    return "M_Composite"


assign(bpy.data.objects["Hangar_Roof"], roof_rule)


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
