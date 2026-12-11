# Type 815G weathering atlas: the kit's standard preset (../shipkit/weathering.py) with this ship's points: rust runs
# under the gallery slots and scuppers, hawse pipes, funnel soot.
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
from shipkit import weathering as W
from type815lib import hb_de, BOOT


def paint(meshes, ao, ao_size, path, size=None):
    runs = [(s * hb_de(y), y, 4.6) for s in (-1, 1) for y in (-34.0, -27.0, -19.5, -12.0, -5.0, 2.0, 9.0, 16.0)]
    runs += [(s * hb_de(y), y, 2.6) for s in (-1, 1) for y in (-58.0, -51.0)]
    hawse = [(s * hb_de(55.0) * 0.95, 55.0, 4.3) for s in (-1, 1)]
    W.standard(meshes, ao, ao_size, path, boot=BOOT, size=size,
               blocks=("Fwd_House", "Fwd_House_Low", "Bridge", "Aft_House", "Hangar", "Service_Block"),
               funnels=("Funnel_P", "Funnel_S", "Funnel_Cap_P", "Funnel_Cap_S"), posts=("Mainmast",),
               runs=runs + hawse, hawse=hawse, report=("Hull", "Hull_Strake", "Fwd_House", "Funnel_P"))
