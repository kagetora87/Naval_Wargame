# Kit test frigate (scaffold dry run) generated textures (fallbacks until hand-made ones are in the library): the kit's standard sets in
# USN colours. Add ship-only sets below with T.save / T.paint_set / T.nonskid.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from shipkit import texlib as T

T.setup()
T.standard_sets(paint=(128, 133, 136), paintfit=(138, 144, 148), soffit=(112, 116, 118), hull=(150, 155, 158), deck=(70, 68, 64), decktop=(78, 77, 74))
print("TEXGEN DONE")
