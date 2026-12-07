# Build the whole LHA into a fresh Blender file.
#   blender -b --factory-startup --python run_all.py -- [out.blend]      (cloud: python3 ../bpy_cli.py ...)
import bpy, sys, os
D = os.path.dirname(os.path.abspath(__file__))
if D not in sys.path:
    sys.path.insert(0, D)
import importlib, lhalib
importlib.reload(lhalib)

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for m in list(bpy.data.meshes):
    bpy.data.meshes.remove(m)

STAGES = os.environ.get("LHA_STAGES", "hull,deck,island,hangar,fittings").split(",")
for f in STAGES:
    p = os.path.join(D, "build_" + f + ".py")
    exec(compile(open(p).read(), "build_" + f, "exec"), {"__name__": "lhabuild", "__file__": p})
post = os.path.join(D, "post.py")
if os.path.exists(post) and os.environ.get("LHA_POST", "1") == "1":
    exec(compile(open(post).read(), "post", "exec"), {"__name__": "lhapost"})

tris = sum(sum(len(p.vertices) - 2 for p in ob.data.polygons) for ob in bpy.data.objects if ob.type == 'MESH')
print("TOTAL TRIS", tris)
out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(D, "lha.blend")
bpy.ops.wm.save_as_mainfile(filepath=out)
print("saved", out)
