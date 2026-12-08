# Build the whole Type 052D Luyang III into a fresh Blender file.
#   blender -b --factory-startup --python run_all.py -- [out.blend]      (cloud: python3 ../bpy_cli.py ...)
import bpy, sys, os
D = os.path.dirname(os.path.abspath(__file__))
for p in (D, os.path.join(D, "..", "mounts")):
    if p not in sys.path:
        sys.path.insert(0, p)
import importlib, lylib
importlib.reload(lylib)

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for m in list(bpy.data.meshes):
    bpy.data.meshes.remove(m)

STAGES = os.environ.get("LY_STAGES", "hull,super,fittings").split(",")
for f in STAGES:
    exec(compile(open(os.path.join(D, "build_" + f + ".py")).read(), "build_" + f, "exec"), {"__name__": "lybuild", "__file__": os.path.join(D, "build_" + f + ".py")})
post = os.path.join(D, "post.py")
if os.path.exists(post) and "fittings" in STAGES:
    exec(compile(open(post).read(), "post", "exec"), {"__name__": "lypost"})

tris = sum(sum(len(p.vertices) - 2 for p in ob.data.polygons) for ob in bpy.data.objects if ob.type == 'MESH' and not ob.get("module_preview"))
print("TOTAL TRIS", tris)
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(D, "luyang3.blend")
bpy.ops.wm.save_as_mainfile(filepath=out)
print("saved", out)
