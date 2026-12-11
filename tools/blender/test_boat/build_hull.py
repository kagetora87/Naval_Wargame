# Test boat hull: deep-V planing bottom with keel flat, two spray strakes a side and a hard chine (one loft from the
# transom to the stem), the fixed D-section collar with its black rubbing band swept round the blunt nose, and the
# transom moulding (engine cut-down, splash well). Spec sections 1-2.
import numpy as np
from mathutils import Vector
from shipkit.geo import Part, empty
from test_boatlib import (ROOTNAME, Y, full_ring, PATH, PATH_N, PATH_W, sheer, collar_section, sweep_section,
                          collar_inner, DECK, COLLAR_W, hbo)

ROOT = empty(ROOTNAME, (0, 0, 0))

hull = Part("Hull")
ss = sorted(set(np.round(np.concatenate([np.arange(0.0, 5.5, 0.25), np.arange(5.5, 7.4, 0.1),
                                         np.arange(7.4, 7.96, 0.05)]), 3)))
rings = [full_ring(s) for s in ss]
last = full_ring(7.985)
rings.append([(x * 0.12, y, z) for x, y, z in last])          # stem bar
hull.rings(rings, "M_Gel", smooth=True)
hull.build(parent=ROOT, weld=0.0015)

col = Part("Collar")
frames = [(Vector((p[0], Y(p[1]), sheer(p[1]))), Vector((n[0], n[1], 0.0)), Vector((0, 0, 1)), float(w))
          for p, n, w in zip(PATH, PATH_N, PATH_W)]
sweep_section(col, frames, collar_section())
col.build(parent=ROOT, recalc=True)

# Transom moulding: transom wall between the collars (top 0.56, engine cut-down 1.20 wide to 0.46), splash well floor
# at 0.34 back to the aft locker face (s 0.45). Profile in (s, z), extruded across.
tw = Part("Transom")
xi = collar_inner(0.2) + 0.012
for x0, x1, top in ((-xi, -0.60, 0.56), (-0.60, 0.60, 0.46), (0.60, xi, 0.56)):
    prof = [(0.0, DECK - 0.02), (0.0, top), (0.07, top), (0.07, 0.34), (0.46, 0.34), (0.46, DECK - 0.02)]
    tw.rings([[(x0, Y(s), z) for s, z in prof], [(x1, Y(s), z) for s, z in prof]], "M_Gel")
tw.build(parent=ROOT)
