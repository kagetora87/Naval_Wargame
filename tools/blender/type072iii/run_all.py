# Build the whole Type 072-III Yuting (Emei Shan) into a fresh Blender file (shared ship kit: ../shipkit/run_all.py).
#   blender -b --factory-startup --python run_all.py -- [out.blend]      (cloud: python3 ../bpy_cli.py ...)
import os, sys
D = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(D, ".."))
from shipkit import run_all
run_all.run(D, "type072iii", lib="type072iiilib", stages="hull,doors,hold,super,fittings")
