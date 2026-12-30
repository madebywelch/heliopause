"""python3 Tools/Blender/fauna/stitchcase_split.py

Tears the case of the packed Stitchcase open along its back, from the mouth two thirds of
the way down, where the adult leaves it. Run it after stitchcase.py and far.py. It needs no
Blender. Closed, the case looks as before. Joints splitL and splitR open it, and the last
joint, reed, holds the stem it is tied to (FaunaRig.shader).
"""
import gzip
import struct
from pathlib import Path

import numpy as np

PACK = Path(__file__).resolve().parents[3] / 'Assets/Heliopause/Models/Resources/Stitchcase.bytes'
MOUTH, END = -.055, -1.28
HORN = 4


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def tear(z):
    """The seam runs beside the ridge and jumps where one strip of reed ends and the next begins."""
    return .012+.020*np.sin(9*z)+.016*(2*np.abs((z*3.1) % 1-.5)-.5)


def read(data):
    magic, bones, count = struct.unpack_from('<III', data, 0)
    at, names = 12, []
    for _ in range(bones):
        n = data[at]
        names.append(data[at+1:at+1+n].decode())
        at += 1+n+struct.calcsize('<h7f')
    head, levels = data[12:at], []
    for _ in range(count):
        n, k = struct.unpack_from('<II', data, at)
        rows = np.frombuffer(data, '<f4', n*20, at+8).reshape(n, 20)
        bone = np.frombuffer(data, np.uint8, n*4, at+8+n*80).reshape(n, 4)
        faces = np.frombuffer(data, '<u4', k, at+8+n*84).reshape(-1, 3).astype(int)
        levels.append((rows, bone, faces))
        at += 8+n*84+k*4
    return magic, names, head, levels


def cut(rows, bone, faces, case, left, silk):
    reed = (bone[:, 0] == case) & (rows[:, 16] == 0)
    p = rows[:, :3]
    # Height of the axis: halfway between the floor and the ridge.
    stations = np.linspace(-1.9, MOUTH, 14)
    axis = np.array([np.ptp(q)/2+q.min() if len(q := p[reed & (abs(p[:, 2]-z) < .16), 1]) else np.nan for z in stations])
    axis = np.interp(stations, stations[~np.isnan(axis)], axis[~np.isnan(axis)])
    middle = lambda z: np.interp(z, stations, axis)

    ours = reed[faces].all(1)
    out = [tuple(r) for r in rows]
    bones = [tuple(b) for b in bone]
    side = np.where(p[:, 0] > tear(p[:, 2]), 1, -1).tolist()
    kept, seam = [f for f in faces[~ours]], {1: [], -1: []}

    def between(i, j, way):
        fi, fj = (rows[k, 0]-tear(rows[k, 2]) for k in (i, j))
        t = fi/(fi-fj)
        r = rows[i]+t*(rows[j]-rows[i])
        r[3:6] /= max(1e-6, np.linalg.norm(r[3:6]))
        r[9], r[12:16] = rows[i, 9], rows[i, 12:16]
        out.append(tuple(r))
        bones.append(tuple(bone[i]))
        side.append(way)
        seam[way].append(len(out)-1)
        return len(out)-1
    for f in faces[ours]:
        q = p[f]
        over = q[:, 1].mean() > middle(q[:, 2].mean()) and q[:, 2].max() > END
        s = [side[k] for k in f]
        if not over or abs(sum(s)) == 3:
            kept.append(f)
            continue
        for way in (1, -1):
            ring = []
            for a, b in zip(f, np.roll(f, -1)):
                if side[a] == way:
                    ring.append(a)
                if side[a] != side[b]:
                    ring.append(between(a, b, way))
            kept += [np.array((ring[0], ring[k], ring[k+1])) for k in range(1, len(ring)-1)]
    rows, bone, side = np.array(out, np.float32), np.array(bones, np.uint8), np.array(side)

    # The wall is thick. Close it along both lips.
    for way in (1, -1):
        edge = rows[seam[way]]
        walls = [e[np.argsort(e[:, 2])] for e in (edge[edge[:, 4] > 0], edge[edge[:, 4] <= 0])]
        if min(map(len, walls)) < 2:
            continue
        lo, hi = max(w[0, 2] for w in walls), min(w[-1, 2] for w in walls)
        z = np.unique(np.clip(np.concatenate([w[:, 2] for w in walls]), lo, hi))
        lip = []
        for w in walls:
            r = np.column_stack([np.interp(z, w[:, 2], w[:, k]) for k in range(20)])
            # Torn reed shows its pale inside: take the skin of the outer wall at the ridge.
            r[:, 3:6], r[:, 6:10] = (-way, 0, 0), (0, 0, 1, 1)
            r[:, 10:12] = np.column_stack([np.interp(z, walls[0][:, 2], walls[0][:, k]) for k in (10, 11)])
            r[:, 12:16], r[:, 16:] = (1, 0, 0, 0), 0
            lip.append(r)
        first, n = len(rows), len(z)
        rows = np.concatenate([rows, *lip]).astype(np.float32)
        bone = np.concatenate([bone, np.tile((case, 0, 0, 0), (2*n, 1)).astype(np.uint8)])
        side = np.concatenate([side, np.full(2*n, way)])
        strip = np.array([t for i in range(n-1) for t in ((i, i+1, i+n), (i+1, i+n+1, i+n))])+first
        a, b, c = rows[strip[:, 0], :3], rows[strip[:, 1], :3], rows[strip[:, 2], :3]
        wrong = np.cross(b-a, c-a)[:, 0]*-way < 0
        strip[wrong] = strip[wrong][:, ::-1]
        kept += list(strip)

    if silk:
        ridge = lambda z: np.interp(z, *zip(*sorted((r[2], r[1]) for r in rows[seam[1]] if r[4] > 0)))
        rng = np.random.default_rng(4)
        for i, z in enumerate((-.13, -.27, -.40, -.55, -.69, -.84, -1.0)):
            for way in (1, -1):
                # A stitch that gave way: it lies along the lip and ends loose.
                t = np.linspace(0, 1, 7)
                along = z-.02-rng.uniform(.10, .17)*t
                line = np.column_stack((tear(along)+way*(.012+.05*np.sin(2.4*t+i)*t), ridge(along)+.010+.014*np.sin(np.pi*t), along))
                turn = 2*np.pi*np.arange(4)/4
                ring = np.column_stack((np.cos(turn), np.sin(turn), 0*turn))
                q = (line[:, None]+.0065*(1-.5*t)[:, None, None]*ring).reshape(-1, 3)
                m = len(q)
                r = np.zeros((m, 20), np.float32)
                r[:, :3], r[:, 3:6], r[:, 9], r[:, 12] = q, np.tile(ring, (7, 1)), 1, 1
                r[:, 16:19] = HORN, 1, 0
                f = np.array([v for k in range(6) for j in range(4) for a, b in ((4*k+j, 4*k+(j+1) % 4),) for v in ((a, a+4, b), (b, a+4, b+4))])
                a, b, c = q[f[0]]
                if np.cross(b-a, c-a) @ r[f[0], 3:6].sum(0) < 0:
                    f = f[:, ::-1]
                kept += list(f+len(rows))
                rows = np.concatenate([rows, r])
                bone = np.concatenate([bone, np.tile((case, 0, 0, 0), (m, 1)).astype(np.uint8)])
                side = np.concatenate([side, np.full(m, way)])

    # The halves turn outwards about the floor of the case, less towards the end of the tear.
    ours = bone[:, 0] == case
    x, y, z = rows[:, :3].T
    round_ = np.arctan2(abs(x), middle(z)-y)
    round_ = np.where(x*side < 0, np.pi, round_)  # Just past the ridge
    open_ = np.where(ours, ramp(round_, .5, 2.5)*np.clip((z-END)/(MOUTH-END), 0, 1)**.8, 0)
    rows[ours, 12], rows[ours, 13], rows[ours, 14:16] = 1-open_[ours], open_[ours], 0
    bone = bone.copy()
    bone[ours, 1] = np.where(side[ours] < 0, left, left+1)
    faces = np.array(kept)
    used, order = np.unique(faces, return_inverse=True)
    return rows[used], bone[used], order.reshape(-1, 3)


def main():
    magic, names, head, levels = read(gzip.decompress(PACK.read_bytes()))
    assert names[-1] != 'reed', 'Already torn. Run stitchcase.py and far.py first'
    case, count = names.index('case'), len(names)
    for name, parent, pivot in (('splitL', case, (0, .0, -1)), ('splitR', case, (0, .0, -1)), ('reed', -1, (0, 0, 0))):
        head += struct.pack('<B', len(name))+name.encode()+struct.pack('<h7f', parent, *pivot, 0, 0, 1, 0)
    out = [struct.pack('<III', magic, count+3, len(levels)), head]
    for i, level in enumerate(levels):
        rows, bone, faces = cut(*level, case, count, i < 2)
        print('level', i, len(level[2]), '->', len(faces), 'triangles')
        out += [struct.pack('<II', len(rows), faces.size), rows.astype('<f4').tobytes(), bone.tobytes(), faces.astype('<u4').tobytes()]
    PACK.write_bytes(gzip.compress(b''.join(out), 9, mtime=0))


if __name__ == '__main__':
    main()
