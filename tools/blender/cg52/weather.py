# USS Bunker Hill (CG-52) weathering atlas: the kit's standard preset (../shipkit/weathering.py) with the ship's scupper
# runs along the main deck edge, the starboard anchor pocket and stem hawse, soot at both funnel groups (spec 8).
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
from shipkit import weathering as W
from cg52lib import hb_de, BOOT, Z_MAIN, Z_FANT


def paint(meshes, ao, ao_size, path, size=None):
    runs = [(s * hb_de(y), y, Z_MAIN - 0.3) for s in (-1, 1) for y in np.linspace(-60.0, 30.0, 14)]
    runs += [(s * hb_de(y), y, Z_FANT - 0.3) for s in (-1, 1) for y in (-82.0, -75.0)]
    hawse = [(hb_de(78.2) * 0.75, 78.2, 4.5), (0.0, 82.9, 6.3)]
    W.standard(meshes, ao, ao_size, path, boot=BOOT, size=size,
               blocks=("Fwd_Block_Low", "Fwd_Block", "Link_House", "Link_House_Low", "Hangar", "Aft_Block", "Aft_House_Low",
                       "Bridge", "Flight_Deck_House"),
               funnels=("Fwd_Stacks", "Aft_Stacks", "Fwd_Funnel_House", "Aft_Funnel_House"),
               posts=("Foremast", "Mainmast"), runs=runs + hawse, hawse=hawse,
               report=("Hull", "Fwd_Block", "Hangar", "Fwd_Stacks"))
