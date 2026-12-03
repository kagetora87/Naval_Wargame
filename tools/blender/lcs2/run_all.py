# Build the whole LCS 2 into the current Blender file.
#   blender -b --factory-startup --python run_all.py -- [out.blend]
import bpy, bmesh, sys, math, os
D = os.path.dirname(os.path.abspath(__file__)) if "__file__" in dir() else r"D:/Naval Wargame/tools/blender/lcs2"
D = r"D:/Naval Wargame/tools/blender/lcs2"
if D not in sys.path:
    sys.path.insert(0, D)
import importlib, lcs2lib
importlib.reload(lcs2lib)
from lcs2lib import mat

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for m in list(bpy.data.meshes):
    bpy.data.meshes.remove(m)

NS = {"__name__": "lcs2build"}
for f in ("build_hull.py", "build_super.py", "build_fittings.py"):
    exec(open(os.path.join(D, f)).read(), NS)

# ---- union outriggers into the hull
hull = bpy.data.objects["Hull_Centre"]
for nm in ("Hull_Outrigger_S", "Hull_Outrigger_P"):
    o = bpy.data.objects[nm]
    m = hull.modifiers.new("u_" + nm, 'BOOLEAN')
    m.operation = 'UNION'
    m.solver = 'EXACT'
    m.object = o
    bpy.context.view_layer.objects.active = hull
    bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.data.objects.remove(o, do_unlink=True)

# ---- RHIB recess cut into the starboard hull side (spec: x 14.3..16.1, y 6.1..8.7, z 18.3..25.7)
import bmesh as _bm
cut_me = bpy.data.meshes.new("rhib_cut"); bmc = _bm.new()
_bm.ops.create_cube(bmc, size=1.0)
for v in bmc.verts:
    v.co.x = 15.2 + v.co.x * 1.8; v.co.y = -(22.0 + v.co.y * 7.4); v.co.z = 7.4 + v.co.z * 2.6
_bm.ops.recalc_face_normals(bmc, faces=bmc.faces)
bmc.to_mesh(cut_me); bmc.free()
cut = bpy.data.objects.new("rhib_cut", cut_me); bpy.context.scene.collection.objects.link(cut)
m = hull.modifiers.new("rhib", 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = cut
bpy.context.view_layer.objects.active = hull
bpy.ops.object.modifier_apply(modifier="rhib")
bpy.data.objects.remove(cut, do_unlink=True)

# ---- hangar: real interior behind the roller doors (cut from the hangar block)
def box_cut(target, name, x0, x1, y0, y1, z0, z1):
    me = bpy.data.meshes.new(name); b = _bm.new()
    _bm.ops.create_cube(b, size=1.0)
    for v in b.verts:
        v.co.x = (x0 + x1) / 2 + v.co.x * (x1 - x0)
        v.co.y = -((z0 + z1) / 2 + v.co.y * (z1 - z0))
        v.co.z = (y0 + y1) / 2 + v.co.z * (y1 - y0)
    _bm.ops.recalc_face_normals(b, faces=b.faces)          # the z -> -y mapping mirrors the cube; fix its winding
    b.to_mesh(me); b.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    m = target.modifiers.new(name, 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = o
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=name)
    bpy.data.objects.remove(o, do_unlink=True)
hangar = bpy.data.objects["Super_Hangar"]
box_cut(hangar, "hangar_bay", -9.8, 6.0, 8.6, 14.6, 13.0, 31.4)          # hangar bay (floor is the hull deck)
box_cut(hangar, "door_p", -9.5, -0.9, 8.6, 14.5, 31.0, 32.5)             # port door opening
box_cut(hangar, "door_s", -0.1, 5.1, 8.6, 14.5, 31.0, 32.5)              # starboard door opening

# ---- Mk 110: real slot recess in the cupola front (spec frame: root at (0, 8.46, -31.649))
box_cut(bpy.data.objects["Mk110_Cupola"], "mk110_slot", -0.375, 0.375, 8.46 - 0.61, 8.46 + 0.97, -31.649 - 1.2, -31.649 + 0.6)
_cu = bpy.data.objects["Mk110_Cupola"]                     # slot floor, back wall and roof go dark like the photo; side walls stay grey
_cu.data.materials.append(mat("M_Black")); _bi = len(_cu.data.materials) - 1
for _p in _cu.data.polygons:
    _c = _cu.matrix_world @ _p.center
    _n = _cu.matrix_world.to_3x3() @ _p.normal
    if abs(_c.x) < 0.37 and 7.84 < _c.z < 9.5 and -32.9 < -_c.y < -31.0 and (_n.y > 0.99 or _n.z > 0.99):
        _p.material_index = _bi

# ---- material assignment by face orientation for the big structures
def assign(ob, rule):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    picks = [rule(f) for f in bm.faces]
    bm.free()
    names = list(dict.fromkeys(picks))
    me.materials.clear()
    for n in names:
        me.materials.append(mat(n))
    for p, n in zip(me.polygons, picks):
        p.material_index = names.index(n)

def hull_rule(f):
    c = f.calc_center_median(); n = f.normal
    zs = -c.y  # spec z
    if n.z > 0.8 and c.z > 6.5:
        return "M_FlightDeck" if zs > 31.9 else "M_Super"     # painted deck; non-skid panels are separate parts
    return "M_Hull"
assign(hull, hull_rule)

def super_rule(f):
    c = f.calc_center_median(); n = f.normal
    zs = -c.y
    if -9.85 < c.x < 6.05 and 8.5 < c.z < 14.65 and 12.9 < zs < 32.05 and not (zs > 31.95 and n.y < -0.9):
        return "M_Interior"        # hangar bay walls and ceiling: real cavity, darker unlit-looking paint
    if n.z > 0.8:
        return "M_Super"
    if 13.55 < c.z < 15.25 and zs < 8.4 and n.z < 0.5:
        return "M_Glass"
    return "M_Super"
for nm in ("Super_Bridge", "Super_Hangar", "Mast_Lower"):
    ob = bpy.data.objects[nm]
    assign(ob, super_rule)
    ob.parent = bpy.data.objects["LCS2"]
hull.parent = bpy.data.objects["LCS2"]

# ---- shading: smooth everywhere, hard edges by angle
def harden(ob, deg):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    lim = math.radians(deg)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) == 2:
            e.smooth = e.calc_face_angle(0) < lim
        else:
            e.smooth = False
    bm.to_mesh(me); bm.free()

for ob in bpy.data.objects:
    if ob.type == 'MESH':
        harden(ob, 25 if ob.name in ("Hull_Centre", "Super_Bridge", "Super_Hangar", "Mast_Lower") else 40)

bpy.data.objects["SeaRAM"].scale = (1.2, 1.2, 1.2)    # read at RTS zoom
harden(bpy.data.objects["Mk110_Train"], 15)
harden(bpy.data.objects["Mk110_Cupola"], 15)               # keep the low-RCS cupola facets crisp
tris = 0
for ob in bpy.data.objects:
    if ob.type == 'MESH':
        tris += sum(len(p.vertices) - 2 for p in ob.data.polygons)
print("TOTAL TRIS", tris)
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(D, "lcs2.blend")
bpy.ops.wm.save_as_mainfile(filepath=out)
print("saved", out)
