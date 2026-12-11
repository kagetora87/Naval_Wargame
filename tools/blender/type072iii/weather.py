# Type 072-III Yuting (Emei Shan) weathering atlas: the kit's standard preset (../shipkit/weathering.py). SPEC: scupper / hawse positions
# and stations from the reference.
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(HERE, ".."))
from shipkit import weathering as W
from type072iiilib import hb_de, BOOT, LOA, FREEBOARD


def paint(meshes, ao, ao_size, path, size=None):
    runs = [(s * hb_de(y), y, FREEBOARD * 0.7) for s in (-1, 1) for y in np.linspace(-0.35 * LOA, 0.3 * LOA, 8)]
    hawse = [(s * hb_de(0.42 * LOA) * 0.8, 0.42 * LOA, FREEBOARD * 0.9) for s in (-1, 1)]
    W.standard(meshes, ao, ao_size, path, boot=BOOT, size=size, blocks=("Fwd_House", "Bridge"), funnels=("Funnel",),
               posts=("Foremast",), runs=runs + hawse, hawse=hawse, report=("Hull", "Fwd_House", "Funnel"))
