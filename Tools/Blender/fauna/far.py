"""Append a fifth, very light level to a packed creature.

blender -b -P Tools/Blender/fauna/far.py -- Reedhart Sailback Stonepip=120

Reads Models/Resources/<Name>.bytes, reduces its last level to about 300
triangles, or to the number after the name, and writes it back behind the
others. They stay as they were, byte for byte. Weights, coat coordinates and
horns are kept, eyes and hair are not. Run it after every full build, because a
build writes four levels. Running it twice replaces the fifth.

It prints how far the outline strays from the level before, in the pixels of a
1466 line picture with a 60 degree view at 200, 500 and 1,000 metres.
"""
import gzip
import struct
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build  # noqa: E402

BUILT = 4  # Levels that build.py writes
HORN = 4


def split(data):
    """The packed bytes up to the levels, and each level's own bytes."""
    magic, bones, count = struct.unpack_from('<III', data, 0)
    assert magic == build.MAGIC, 'Expected a FAN1 creature'
    at = 12
    for _ in range(bones):
        at += 1 + data[at] + struct.calcsize('<h7f')
    head, levels = data[12:at], []
    for _ in range(count):
        n, indices = struct.unpack_from('<II', data, at)
        size = 8 + n * 84 + indices * 4
        levels.append(data[at:at + size])
        at += size
    assert at == len(data), 'Unread bytes after the last level'
    return magic, bones, head, levels


def rows(level):
    n, indices = struct.unpack_from('<II', level, 0)
    data = np.frombuffer(level, '<f4', n * 20, 8).reshape(n, 20)
    bone = np.frombuffer(level, np.uint8, n * 4, 8 + n * 80).reshape(n, 4)
    return data, bone, np.frombuffer(level, '<u4', indices, 8 + n * 84).reshape(-1, 3).astype(int)


def pick(data, faces, kind):
    """The triangles of one kind of surface, renumbered."""
    some = faces[data[faces[:, 0], 16] == kind]
    used, order = np.unique(some, return_inverse=True)
    return used, order.reshape(-1, 3)


class Nearest:
    """Stands in for the sculpt: a point takes what the nearest old vertex had."""

    def __init__(self, points, normals):
        self.points, self.normals = points, normals

    def at(self, points):
        return np.array([((self.points - p) ** 2).sum(1).argmin() for p in points])

    def normal(self, points):
        return self.normals[self.at(points)]


def reduce(data, bone, faces, target):
    """Collapse the skin with its coat coordinates, so that no triangle spans two charts."""
    points, weld = np.unique(np.round(data[:, :3], 5), axis=0, return_inverse=True)
    weld = weld.ravel()
    skin = weld[faces]
    keep = (skin[:, 0] != skin[:, 1]) & (skin[:, 1] != skin[:, 2]) & (skin[:, 0] != skin[:, 2])
    faces, skin = faces[keep], skin[keep]
    ob = build.make('Far', points.astype(np.float32), skin)
    build.select(ob)
    layer = ob.data.uv_layers.new()
    corner = faces[:, ::-1].ravel()  # make() turns every face over
    layer.uv.foreach_set('vector', data[corner, 10:12].astype(np.float32).ravel())
    first = np.zeros(len(points), int)
    first[weld] = np.arange(len(weld))
    build.attach(ob, bone[first], data[first, 12:16])
    out = ob
    for _ in range(4):
        # Collapse is not exact. Close in on the number.
        have = len(build.triangles(out.data)[0])
        if have <= target * 1.06:
            break
        out = build.level(out, target / have)
    build.settle_weights(out)
    return build.pack_level(out, Nearest(data[:, :3], data[:, 3:6]), [])


def thin(data, bone, faces, target):
    """Horns have no chart. Give each remaining vertex the row it lies nearest to."""
    ob = build.make('Horn', data[:, :3], faces)
    near = Nearest(data[:, :3], data[:, 3:6])
    if len(faces) > target:
        ob = build.level(ob, target / len(faces))
    i = near.at(build.coords(ob.data))
    return dict(p=build.coords(ob.data), n=data[i, 3:6], t=data[i, 6:10], uv=data[i, 10:12], w=data[i, 12:16], x=data[i, 16:20],
                b=bone[i], faces=build.triangles(ob.data)[0][:, ::-1])


def pack(m):
    body = np.concatenate([m['p'], m['n'], m['t'], m['uv'], m['w'], m['x']], 1).astype('<f4')
    return struct.pack('<II', len(body), m['faces'].size) + body.tobytes() + m['b'].astype(np.uint8).tobytes() + m['faces'].astype('<u4').tobytes()


def shade(points, faces, view, cell):
    """Which cells of a fine grid a body covers from one side."""
    flat = points[:, [c for c in range(3) if c != view]]
    lo = np.array([-2.0, -2.5])
    grid = np.zeros((int(5 / cell), int(5 / cell)), bool)
    for tri in (flat[faces] - lo) / cell:
        a, b = np.floor(tri.min(0)).astype(int), np.ceil(tri.max(0)).astype(int)
        # Decimation can push the tip just past the 2.5 m edge of the grid.
        a, b = np.clip([a, b], 0, grid.shape)
        x, y = np.meshgrid(np.arange(a[0], b[0]) + .5, np.arange(a[1], b[1]) + .5, indexing='ij')
        inside = [(tri[(i + 1) % 3, 0] - tri[i, 0]) * (y - tri[i, 1]) - (tri[(i + 1) % 3, 1] - tri[i, 1]) * (x - tri[i, 0]) for i in range(3)]
        hit = np.all([v >= 0 for v in inside], 0) | np.all([v <= 0 for v in inside], 0)
        grid[a[0]:b[0], a[1]:b[1]] |= hit
    return grid


def compare(name, before, after):
    cell, said = .01, []
    shapes = [(shade(before[0][:, :3], before[2], v, cell), shade(after[0][:, :3], after[2], v, cell)) for v in range(3)]
    lost = max((a ^ b).sum() / a.sum() for a, b in shapes)
    for metres in (200, 500, 1000):
        k = max(1, round(2 * np.tan(np.radians(30)) * metres / 1466 / cell))
        worst = 0
        for a, b in shapes:
            n = len(a) // k * k
            cover = [g[:n, :n].reshape(n // k, k, n // k, k).mean((1, 3)) for g in (a, b)]
            worst = max(worst, np.abs(cover[0] - cover[1]).max())
        said.append(f'{metres} m {worst:.2f}')
    print(f'{name}: outline differs by {lost:.1%} of its area. Largest change of one pixel:', ', '.join(said))


def main():
    for word in sys.argv[sys.argv.index('--') + 1:]:
        name, _, number = word.partition('=')
        target = int(number or 300)
        path = build.MODELS / f'Resources/{name}.bytes'
        magic, bones, head, levels = split(gzip.decompress(path.read_bytes()))
        levels = levels[:BUILT]
        bpy.ops.wm.read_factory_settings(use_empty=True)
        data, bone, faces = rows(levels[-1])
        horn, horned = pick(data, faces, HORN)
        used, skin = pick(data, faces, 0)
        share = min(len(horned), int(.24 * target))
        far = reduce(data[used], bone[used], skin, target - share)
        if share:
            some = thin(data[horn], bone[horn], horned, share)
            far['faces'] = np.concatenate([far['faces'], some['faces'] + len(far['p'])])
            for k in some:
                if k != 'faces':
                    far[k] = np.concatenate([far[k], some[k].astype(far[k].dtype)])
        last = pack(far)
        raw = struct.pack('<III', magic, bones, len(levels) + 1) + head + b''.join(levels) + last
        assert split(raw)[3][:BUILT] == levels
        path.write_bytes(gzip.compress(raw, 9, mtime=0))
        print(name, 'far level', len(far['p']), 'vertices', len(far['faces']), 'triangles,', len(last), 'bytes')
        solid = np.isin(data[faces[:, 0], 16], (0, HORN))
        compare(name, (data, bone, faces[solid]), rows(last))


if __name__ == '__main__':
    main()
