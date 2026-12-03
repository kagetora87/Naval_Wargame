"""Stand-in for the blender command line where only the bpy Python module is installed (cloud sessions).
Usage mirrors the calls in the build scripts:
  python3 bpy_cli.py -b [--factory-startup] [file.blend] --python script.py [-- args...]
"""
import os
import runpy
import sys

import bpy

argv = sys.argv[1:]
script = argv[argv.index("--python") + 1]
blend = next((a for a in argv[:argv.index("--python")] if a.endswith(".blend")), None)
if blend:
    bpy.ops.wm.open_mainfile(filepath=os.path.abspath(blend))
else:
    bpy.ops.wm.read_factory_settings(use_empty=False)
sys.argv = [script] + argv[argv.index("--python") + 2:]
sys.path.insert(0, os.path.dirname(os.path.abspath(script)))
runpy.run_path(script, run_name="__main__")
