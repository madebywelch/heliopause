"""Tint the freshly baked Leafturner hide once after leafturner.py (NumPy, Pillow, SciPy)."""
import gzip
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt

from stitchcase_split import ramp, read

MODELS = Path(__file__).resolve().parents[3] / 'Assets/Heliopause/Models'


def shell_mask(size):
    _, names, _, levels = read(gzip.decompress((MODELS / 'Resources/Leafturner.bytes').read_bytes()))
    rows, bones, faces = levels[0]
    # Fade out above the eyes and scoop. Keep legs and feelers clear even at the roots.
    trunk = (rows[:, 12:16] * (bones < names.index('feelerL'))).sum(1)
    moss = trunk * ramp(rows[:, 1], .145, .205)

    # Interpolate across each plate in the same UV layout used by every level.
    uv = rows[:, 10:12] * size - .5
    mask = np.full(size[::-1], -1., np.float32)
    for face in faces[rows[faces[:, 0], 16] == 0]:
        a, b, c = uv[face]
        x0, y0 = np.maximum(0, np.ceil(uv[face].min(0)).astype(int))
        x1, y1 = np.minimum(size, np.floor(uv[face].max(0)).astype(int)+1)
        y, x = np.mgrid[y0:y1, x0:x1]
        u, v = b-a, c-a
        det = u[0]*v[1]-u[1]*v[0]
        if abs(det) < 1e-6:
            continue
        s = ((x-a[0])*v[1]-(y-a[1])*v[0])/det
        t = ((y-a[1])*u[0]-(x-a[0])*u[1])/det
        inside = (s >= 0) & (t >= 0) & (s+t <= 1)
        mask[y[inside], x[inside]] = ((1-s-t)*moss[face[0]]+s*moss[face[1]]+t*moss[face[2]])[inside]

    # Extend into the gutters so filtered edges keep their colour.
    nearest = distance_transform_edt(mask < 0, return_distances=False, return_indices=True)
    return mask[tuple(nearest)][::-1]


def main():
    path = MODELS / 'Fauna/LeafturnerHide.png'
    image = Image.open(path)
    pixels = np.array(image)
    rgb = pixels[:, :, :3]
    # The bake marks pearl at .5 and soft tissue at .75, including narrow claws.
    mask = shell_mask(image.size) * ramp(pixels[:, :, 3].astype(float), 191, 128)
    assert np.median(rgb[mask > .99, 0]) > np.median(rgb[mask > .99, 1]), 'Bake a fresh hide first'
    # Channel ratios from the pale and moss studies. Alpha carries the material code.
    rgb[:] = np.rint(rgb * (1 - mask[:, :, None] * [.54, .14, .15]))
    Image.fromarray(pixels).save(path)


if __name__ == '__main__':
    main()
