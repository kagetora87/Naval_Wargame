#!/usr/bin/env python3
"""Packs the Blender impostor frames into atlases. Run from godot/:

    python tools/impostorpack.py <frames dir> [model ...]

art/tree_tex/<model>_imp_a.png  sRGB albedo, A = opacity; 8 x 8 hemi-octahedral frames
art/tree_tex/<model>_imp_n.png  object-space normal in generator axes
art/tree_tex/<model>_imp.json   centre and radius of the rendered sphere, y up
"""
import json
import os
import sys

import numpy as np
from PIL import Image
from scipy import ndimage as ndi

GRID, FRAME = 8, 192


def pack(frames, name):
    a, n = (np.zeros((GRID * FRAME, GRID * FRAME, c), np.float32) for c in (4, 3))
    for j in range(GRID):
        for i in range(GRID):
            fa = np.asarray(Image.open(f'{frames}/{name}/a_{i}_{j}.png').convert('RGBA'), np.float32) / 255
            fn = np.asarray(Image.open(f'{frames}/{name}/n_{i}_{j}.png').convert('RGB'), np.float32) / 255
            # The low LODs' big cards fill out past the twigs: a little more coverage here matches them.
            fa[..., 3] = np.maximum(fa[..., 3], np.clip(ndi.gaussian_filter(fa[..., 3], 1.0) * 1.35, 0, 1))
            solid = fa[..., 3] > 0.3
            if solid.any():      # run colour past the silhouette, so blending frames never shows the background
                idx = ndi.distance_transform_edt(~solid, return_distances=False, return_indices=True)
                fa[..., :3] = fa[idx[0], idx[1], :3]
                fn = fn[idx[0], idx[1]]
            a[j * FRAME:(j + 1) * FRAME, i * FRAME:(i + 1) * FRAME] = fa
            n[j * FRAME:(j + 1) * FRAME, i * FRAME:(i + 1) * FRAME] = fn
    Image.fromarray((a * 255 + 0.5).astype(np.uint8), 'RGBA').save(f'art/tree_tex/{name}_imp_a.png', compress_level=4)
    Image.fromarray((n * 255 + 0.5).astype(np.uint8), 'RGB').save(f'art/tree_tex/{name}_imp_n.png', compress_level=4)
    with open(f'{frames}/{name}/meta.json') as f, open(f'art/tree_tex/{name}_imp.json', 'w') as g:
        json.dump(json.load(f), g)
    print(name, 'packed', flush=True)


if __name__ == '__main__':
    frames = sys.argv[1]
    for model in sys.argv[2:] or sorted(os.listdir(frames)):
        pack(frames, model)
