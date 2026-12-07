# Build one mount module into a fresh Blender file.
#   blender -b --factory-startup --python run_mount.py -- <kind> [out.blend]     (kind = ram | essm | mk38 | ciws)
import bpy, bmesh, sys, math, os
D = os.path.dirname(os.path.abspath(__file__))
if D not in sys.path:
    sys.path.insert(0, D)
import importlib, mountlib
importlib.reload(mountlib)

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else ["ram"]
KIND = args[0]
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for m in list(bpy.data.meshes):
    bpy.data.meshes.remove(m)
mountlib.FINE.clear()
src = os.path.join(D, "build_" + KIND + ".py")
exec(compile(open(src).read(), src, "exec"), {"__name__": "mountbuild", "__file__": src})


def harden(ob, deg=35):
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
        harden(ob)
for nm in mountlib.FINE:
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
bpy.data.objects["MOUNT"]["kind"] = KIND
tris = sum(sum(len(p.vertices) - 2 for p in ob.data.polygons) for ob in bpy.data.objects if ob.type == 'MESH')
print("TOTAL TRIS", tris)
out = args[1] if len(args) > 1 else os.path.join(D, "out", KIND, KIND + ".blend")
os.makedirs(os.path.dirname(out), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=out)
print("saved", out)
