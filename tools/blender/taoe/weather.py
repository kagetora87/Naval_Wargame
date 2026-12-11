# T-AOE weathering rules, painted into a UV2 atlas with the shared preset (../shipkit/weathering.py over ../grime.py):
# an MSC auxiliary kept at sea for long spells - rust weeps from scuppers, hawse pipes and anchor pockets, light rain
# streaking on the haze grey, a waterline band of slime and salt above the boot top, oily dirt round the UNREP stations
# and winches, soot on the funnel tops and aft.
#   weather.paint(meshes, ao_pixels, AO_SIZE, out_png)       (called from the finish step after the AO bake)
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
from shipkit import weathering as W
from tolib import hb_de, BOOT


def paint(meshes, ao, ao_size, path, size=None):
    # point runs: scuppers / discharges along the side (about 12 a side, Z +2..+7), stern openings; hawse pipes and
    # anchor pockets also get a stain round them
    rng = np.random.default_rng(5)
    runs = []
    for s in (-1, 1):
        for y in np.linspace(-80.0, 70.0, 12):
            zz = float(rng.uniform(2.5, 7.0))
            runs.append((s * hb_de(y), y, zz))
        runs += [(s * hb_de(100.0) * 0.82, 100.0, 7.4), (s * hb_de(102.0) * 0.6, 102.0, 13.8)]
        runs += [(s * hb_de(y), y, 8.9) for y in (-109.8, -105.6, -101.4, -97.2, -93.0)]
    hawse = [p for p in runs if abs(p[1] - 100.0) < 0.1]
    W.standard(meshes, ao, ao_size, path, boot=BOOT, size=size,
               blocks=("Fwd_House", "Bridge_Lower", "Bridge_Top", "Pilot_Top", "Spine", "Shoulders", "Aft_House",
                       "Elevator_Trunk", "Aft_Upper", "Intakes", "Hangar", "Helo_Control", "Wing_Decks", "Bridge_Galleries"),
               funnels=("Funnel_Fwd", "Funnel_Aft"), post_prefixes=("Rig_", "KP_"), runs=runs, hawse=hawse,
               stations=[(s * 12.0, y, 9.0) for s in (-1, 1) for y in (48.0, 30.0, 12.0, -8.0, -16.0, -39.0)],
               report=("Hull", "Bridge_Top", "Funnel_Fwd", "Spine"))
