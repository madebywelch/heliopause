"""Build the Dray and write every asset the game loads. From the repository root:

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/dray/export.py [-- --check] [--level N]
"""
import argparse
import filecmp
import json
from math import cos, pi, sin, sqrt
from pathlib import Path
import shutil
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE)); sys.dont_write_bytecode = True
sys.path.insert(1, str(HERE.parent))
from parts import checked_export
import numpy as np
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
import kst
import table
from dray import Ship
from inside import Inside

ROOT = HERE.parents[2]
OUT = ROOT / "Assets/Heliopause/Models/Resources"
LEVELS = ("Dray", "DrayNear", "DrayFar", "DrayVeryFar")
ROOMS = ("DrayInside", "DrayInsideNear", "DrayInsideFar")          # past the third the shell's glass is drawn solid
OIL = .45                                                          # rises in steps of one byte, so 115 of 255
KIND = {"touch": 0, "cargo": 0, "heat": 1, "oil": 2}


class Wear:
    """Where hands, boots, tyres, cargo, heat and oil reach, and how sheltered each point is."""
    def __init__(self, marks, shelter=None, merge={}):
        self.marks, self.tree = [(k, a, b, r, s, merge.get(home, home)) for k, a, b, r, s, home in marks], shelter
        g = (1 + sqrt(5)) / 2
        self.rays = [V((sqrt(1 - z * z) * cos(2 * pi * i / g), sqrt(1 - z * z) * sin(2 * pi * i / g), z)) for i in range(28) for z in [1 - (2 * i + 1) / 28]]

    def __call__(self, p, n, body, mat):
        w = np.zeros((len(p), 4))
        for kind, a, b, r, s, home in self.marks:
            if home != body and not (kind == "heat" and home == ""):
                continue
            a, b = np.array(a), np.array(b); d = b - a; L = d @ d
            if kind == "run":                                            # fades down the wall under its line. Below OIL the byte means streaks, above it wet oil
                h = d * (1, 1, 0); q = p - a; t = np.clip(q @ h / max(1e-9, h @ h), 0, 1); e = np.hypot(*(q - np.outer(t, h))[:, :2].T); z = a[2] + (b[2] - a[2]) * t - p[:, 2]
                f = s * np.clip(1 - z / r, 0, 1) * (z > -.03) * (e < .12) * (n[:, 2] < .5); w[:, 2] = np.maximum(w[:, 2], OIL * f); continue
            lo, hi = np.minimum(a, b) - r * 1.6, np.maximum(a, b) + r * 1.6
            m = ((p > lo) & (p < hi)).all(1)
            if not m.any(): continue
            q = p[m]; t = np.clip((q - a) @ d / L, 0, 1) if L > 0 else np.zeros(len(q))
            e = np.linalg.norm(q - a - np.outer(t, d), axis=1) / r
            f = s * np.clip((1.45 - e) / .9, 0, 1) ** 1.5
            c = KIND[kind]; w[m, c] = 1 - (1 - w[m, c]) * (1 - f)
        if self.tree:
            cast = self.tree.ray_cast
            for i, (q, m) in enumerate(zip(p, n)):
                q, m = V(q), V(m); o = q + m * .012; hit = tot = 0
                for r in self.rays:
                    c = r.dot(m)
                    if c > .12:
                        tot += c; h = cast(o, r, 1.1)[3]
                        if h is not None: hit += c * (1 - h / 1.1) ** .6
                w[i, 3] = hit / max(tot, 1e-6)
        return (np.clip(w, 0, 1) * 255 + .5).astype("u1")


def build(level, shelter=None):
    ship = Ship(level)
    return ship, kst.pack(ship, Wear(ship.k.rub, shelter, ship.merge), (.70, 1.2, 0, 0)[level])


def build_rooms(level, shelter=None):
    rooms = Inside(level)
    return rooms, kst.pack(rooms, Wear(rooms.k.rub, shelter, rooms.merge), (.45, .9, 0)[level], level == 0)


def tree(batches):
    P, T, o = [], [], 0
    for key, _, v, ix, _ in batches:
        if key[3] == "glass": continue
        P.append(v[:, :3]); T.append(ix + o); o += len(v)
    P, T = np.concatenate(P), np.concatenate(T)
    return BVHTree.FromPolygons([tuple(q) for q in P.tolist()], T.tolist())


def say(name, batches, path):
    by = {}
    for q in batches: by[q[0][0]] = by.get(q[0][0], 0) + len(q[3])
    tris = sum(by.values())
    print("LEVEL", name, "TRIANGLES", tris, "VERTICES", sum(len(q[2]) for q in batches), "BATCHES", len(batches), "BYTES", path.stat().st_size, flush=True)
    print("   ", ", ".join(f"{k[5:]} {n}" for k, n in sorted(by.items(), key=lambda q: -q[1])[:40]), flush=True)
    return name, tris, len(batches)


def main():
    a = argparse.ArgumentParser(); a.add_argument("--check", action="store_true"); a.add_argument("--quick", action="store_true"); a.add_argument("--rooms", action="store_true", help="leave the outside as it is and only write the rooms, for work in progress"); a.add_argument("--out")
    a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    out = Path(a.out) if a.out else OUT
    out.mkdir(parents=True, exist_ok=True)
    stale, files = [], []
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        sizes, first = [], []
        for make, levels, worn in ((build, LEVELS, 2), (build_rooms, ROOMS, 2)):
            if a.rooms and make is build:
                ship, b = build(0); p = Path(tmp) / "same"; kst.write(p, b); first.append((ship, b)); sizes.append([(l["asset"], l["triangles"], l["batches"]) for l in json.loads((out / "DrayPlan.json").read_text())["levels"]]); continue
            shade = None if a.quick else tree(make(1)[1]); row = []
            for i, name in enumerate(levels):
                ship, b = make(i, shade if i < worn else None)
                p = Path(tmp) / (name + ".bytes"); kst.write(p, b); files.append(p)
                if i < worn: w = Path(tmp) / (name + "Wear.bytes"); kst.write_wear(w, b); files.append(w)
                if i == 0: first.append((ship, b))
                row.append(say(name, b, p))
            sizes.append(row)
        p = Path(tmp) / "DrayPlan.json"; table.write(p, *first[0], sizes[0], first[1][0], sizes[1]); files.append(p)
        if a.rooms:
            shutil.copyfile(out / "Dray.bytes", Path(tmp) / "Dray.bytes")
        checked_export.verify("Dray", tmp)
        for p in files:
            t = out / p.name
            if t.exists() and filecmp.cmp(p, t, shallow=False): print("VERIFIED", t.name)
            elif a.check: stale.append(t.name)
            else: p.replace(t); print("WROTE", t.name, t.stat().st_size)
    if stale: raise SystemExit("Stale or absent: " + ", ".join(stale))


if __name__ == "__main__":
    main()
