# Shared ship kit: build the whole ship into a fresh Blender file (docs/workflows/ship-kit.md).
# A ship's run_all.py is three lines:
#     import os, sys; D = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(D, ".."))
#     from shipkit import run_all
#     run_all.run(D, "taoe", lib="tolib")
# Builders build_<stage>.py run in order (STAGES env var or the default), then post.py when "fittings" ran.
import bpy, sys, os, importlib


def run(D, name, lib, stages="hull,super,fittings", env=None):
    for p in (D, os.path.join(D, "..", "mounts"), os.path.join(D, "..")):
        if p not in sys.path:
            sys.path.insert(0, p)
    m = importlib.import_module(lib)
    importlib.reload(m)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for me in list(bpy.data.meshes):
        bpy.data.meshes.remove(me)
    st = os.environ.get(env or name.upper() + "_STAGES", os.environ.get("STAGES", stages)).split(",")
    for f in st:
        fp = os.path.join(D, "build_" + f + ".py")
        exec(compile(open(fp).read(), "build_" + f, "exec"), {"__name__": name + "build", "__file__": fp})
    post = os.path.join(D, "post.py")
    if os.path.exists(post) and "fittings" in st:
        exec(compile(open(post).read(), "post", "exec"), {"__name__": name + "post"})
    tris = sum(sum(len(p.vertices) - 2 for p in ob.data.polygons) for ob in bpy.data.objects
               if ob.type == 'MESH' and not ob.get("module_preview"))
    print("TOTAL TRIS", tris)
    out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else os.path.join(D, name + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print("saved", out)
