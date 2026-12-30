"""Does any part of the large array go through another on its way from pallet to sun?

blender -b -P Tools/Tests/Home/array_check.py -- Home.bytes poses.txt [share/of], shares may run at once
Home.bytes holds the finest meshes. poses.txt is written by the views home-array and home-array-cost from HomeArray.cs, so
this tests the motion of the game and no copy of it. One line for each part in each step: step, part, 12 numbers.
"""
import csv
import gzip
import struct
import sys
from collections import Counter, defaultdict

import numpy as np
from mathutils.bvhtree import BVHTree

FIRST = 52
CELLS = 13
NAMES = "base mid inner head collar stay rod leg jack half row near over outer spar tip".split()


def meshes(path):
    data, at, parts = gzip.open(path).read(), 4, []

    def take(form):
        nonlocal at
        out = struct.unpack_from("<" + form, data, at)
        at += struct.calcsize("<" + form)
        return out
    while at < len(data):
        count, slots = take("II")
        points = np.frombuffer(data, "<f4", count * 6, at).reshape(-1, 6)[:, :3].astype(float)
        at += count * 24
        tris = []
        for _ in range(slots):
            finish, n, first = take("III")
            index = np.frombuffer(data, "<u2", n, at).reshape(-1, 3).astype(int) + first
            at += n * 2
            # The cells lie inside their frame and are most of the triangles.
            if finish != CELLS:
                tris.append(index)
        parts.append((points, np.concatenate(tris)))
    return parts[::3]


def main(path, poses, share="0/1"):
    parts = meshes(path)[FIRST:]
    assert len(parts) == len(NAMES), len(parts)
    mine, of = map(int, share.split("/"))
    steps = defaultdict(list)
    for row in csv.reader(open(poses)):
        steps[int(row[0])].append((int(row[1]), np.array(row[2:], float).reshape(3, 4)))
    kept, hits, worst = {}, Counter(), {}
    for step in sorted(steps):
        if step % of != mine:
            continue
        shapes = []
        for i, (part, pose) in enumerate(steps[step]):
            old = kept.get(i)
            if old is None or np.abs(old[0] - pose).max() > 1e-6:
                points, tris = parts[part]
                world = points @ pose[:, :3].T + pose[:, 3]
                kept[i] = old = (pose, BVHTree.FromPolygons(world.tolist(), tris.tolist()), world.min(0), world.max(0), part)
            shapes.append(old)
        for i, a in enumerate(shapes):
            for k in range(i):
                b = shapes[k]
                if (a[2] > b[3]).any() or (b[2] > a[3]).any():
                    continue
                pairs = a[1].overlap(b[1])
                if pairs:
                    name = f"{NAMES[b[4]]}.{k} {NAMES[a[4]]}.{i}"
                    hits[name] += 1
                    if len(pairs) > worst.get(name, (0,))[0]:
                        points, tris = parts[a[4]]
                        at = (points[tris[pairs[0][0]]].mean(0) * 1000).round()
                        points, tris = parts[b[4]]
                        worst[name] = (len(pairs), step, "at", at.tolist(), (points[tris[pairs[0][1]]].mean(0) * 1000).round().tolist())
    for name, n in hits.most_common():
        print("ARRAY", name, "in", n, "steps, worst", *worst[name])
    print("ARRAY", "FAIL" if hits else "PASS", len(steps), "steps, share", share)


main(*sys.argv[sys.argv.index("--") + 1:])
