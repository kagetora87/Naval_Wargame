# Build the whole DDG-51 Flight IIA into a fresh Blender file.
#   blender -b --factory-startup --python run_all.py -- [out.blend]      (cloud: python3 ../bpy_cli.py ...)
import bpy, bmesh, sys, math, os
D = os.path.dirname(os.path.abspath(__file__))
if D not in sys.path:
    sys.path.insert(0, D)
import importlib, ddglib
importlib.reload(ddglib)

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for m in list(bpy.data.meshes):
    bpy.data.meshes.remove(m)

STAGES = os.environ.get("DDG_STAGES", "hull,super,fittings").split(",")
for f in STAGES:
    exec(compile(open(os.path.join(D, "build_" + f + ".py")).read(), "build_" + f, "exec"), {"__name__": "ddgbuild", "__file__": os.path.join(D, "build_" + f + ".py")})
post = os.path.join(D, "post.py")
if os.path.exists(post) and "fittings" in STAGES:
    exec(compile(open(post).read(), "post", "exec"), {"__name__": "ddgpost"})

tris = sum(sum(len(p.vertices) - 2 for p in ob.data.polygons) for ob in bpy.data.objects if ob.type == 'MESH')
print("TOTAL TRIS", tris)
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(D, "ddg51.blend")
bpy.ops.wm.save_as_mainfile(filepath=out)
print("saved", out)
