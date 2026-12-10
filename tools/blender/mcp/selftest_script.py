# Used by tools/BlenderMcp/test_bridge.py: proves blender_run_script passes args, cwd and the open file.
import bpy, os, sys
print("args", sys.argv[1:], "cwd", os.path.basename(os.getcwd()), "objects", len(bpy.data.objects))
