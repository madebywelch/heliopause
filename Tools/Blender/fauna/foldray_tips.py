"""uv run --no-project --with numpy --with pillow python Tools/Blender/fauna/foldray_tips.py

Fades the outer wings of the packed Foldray from dark to amber at the tips, on both faces,
as Robert chose in hp-hma28u. Run it once after foldray.py, which bakes them dark. It needs no
Blender and changes only the colours of FoldrayHide.png. The mesh says which texel lies how far out.
"""
import gzip
import struct
from pathlib import Path

import numpy as np
from PIL import Image

MODELS = Path(__file__).resolve().parents[3] / 'Assets/Heliopause/Models'
PACK, HIDE = MODELS / 'Resources/Foldray.bytes', MODELS / 'Fauna/FoldrayHide.png'
UNIT = .02                        # Pack metres for each millimetre alive, as in foldray.py
DARK, FULL = 15, 40               # Millimetres from the middle. A wing ends at 44
AMBER = np.array((.96, .62, .10))  # sRGB
PALE = np.array((1, .88, .56))    # The speckles stay lighter than the skin around them
MARGIN = 12                       # Texels around each chart, as baked


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def first_level(data):
    _, bones, _ = struct.unpack_from('<III', data, 0)
    at = 12
    for _ in range(bones):
        at += 1+data[at]+struct.calcsize('<h7f')
    n, k = struct.unpack_from('<II', data, at)
    rows = np.frombuffer(data, '<f4', n*20, at+8).reshape(n, 20)
    return rows, np.frombuffer(data, '<u4', k, at+8+n*84).reshape(-1, 3).astype(int)


def reach(rows, faces, size):
    """Millimetres from the middle of the body for every texel of the skin, 0 elsewhere."""
    out, hit = np.zeros((size, size)), np.zeros((size, size), bool)
    skin = faces[(rows[faces, 16] == 0).all(1)]
    place = rows[:, 10:12]*(1, -1)*size+(-.5, size-.5)
    for face in skin:
        a, b, c = place[face]
        lo = np.maximum(np.floor(place[face].min(0)).astype(int), 0)
        hi = np.minimum(np.ceil(place[face].max(0)).astype(int), size-1)
        area = (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
        if abs(area) < 1e-9 or (hi < lo).any():
            continue
        x, y = np.meshgrid(np.arange(lo[0], hi[0]+1), np.arange(lo[1], hi[1]+1))
        v = ((x-a[0])*(c[1]-a[1])-(y-a[1])*(c[0]-a[0]))/area
        w = ((b[0]-a[0])*(y-a[1])-(b[1]-a[1])*(x-a[0]))/area
        inside = (v >= -.01) & (w >= -.01) & (v+w <= 1.01)
        far = np.abs(rows[face, 0])/UNIT
        out[y[inside], x[inside]] = (far[0]*(1-v-w)+far[1]*v+far[2]*w)[inside]
        hit[y[inside], x[inside]] = True
    for _ in range(MARGIN):
        for axis, step in ((0, 1), (0, -1), (1, 1), (1, -1)):
            near = ~hit & np.roll(hit, step, axis)
            out[near] = np.roll(out, step, axis)[near]
            hit |= near
    return out


def main():
    hide = np.array(Image.open(HIDE)).astype(float)/255
    rgb = hide[..., :3]
    far = reach(*first_level(gzip.decompress(PACK.read_bytes())), len(hide))
    tip = far > FULL
    assert np.median((rgb[..., 0]-rgb[..., 2])[tip]) < .3, 'The tips are amber already. Bake them with foldray.py first'
    grey = rgb.mean(2)
    # Ribs and grooves stay readable: each texel keeps its tone against the skin of the wing.
    tone = np.clip(grey/np.median(grey[tip]), .5, 1.3)[..., None]
    gold = AMBER*(.55+.45*tone)
    gold += ramp(grey, .45, .75)[..., None]*(PALE-gold)
    rgb += ramp(far, DARK, FULL)[..., None]*(gold-rgb)
    Image.fromarray((np.clip(hide, 0, 1)*255+.5).astype(np.uint8), 'RGBA').save(HIDE, optimize=True)
    print(f'{(far > DARK).mean():.1%} of the map painted, {tip.mean():.1%} full amber')


if __name__ == '__main__':
    main()
