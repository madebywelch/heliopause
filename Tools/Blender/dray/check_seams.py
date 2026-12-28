"""Look for edges that show what is behind a lining. From every place where one can stand, crouch, sit or lie in her,
rays go in all directions, with her doors shut and open. They must end on the face of something drawn for a room, or leave through glass.

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/dray/check_seams.py
"""
import sys
from math import cos, pi, sin, sqrt
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent)); sys.dont_write_bytecode = True
import numpy as np
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
import pose
from plan import *
from dray import Ship
from inside import Inside

RAYS = 6000
# What the shell itself shows on purpose: the frames of the panes, the ring between cell and cab, doors and ramp.
SHELL = ("Cab", "Crew door", "Ramp", "Stern")


def gather(ship, rooms, M):
    P, N, who = [], [], []
    for source, k in (("", rooms.k), ("OUT ", ship.k)):
        for (group, body, mat), parts in k.out.items():
            m = np.array(M.get(body, M[""]))
            for p, n in parts:
                q = np.asarray(p, float); r = np.asarray(n, float)
                P.append(q @ m[:3, :3].T + m[:3, 3]); N.append(r @ m[:3, :3].T); who += [(source, group, body, mat)] * (len(q) // 3)
    P, N = np.concatenate(P), np.concatenate(N).reshape(-1, 3, 3).sum(1)
    return BVHTree.FromPolygons([tuple(p) for p in P.tolist()], np.arange(len(P)).reshape(-1, 3).tolist()), N, who


def places(tree):
    """Eyes over every free bit of floor, and the heads of whoever sits, lies or stoops."""
    out = []
    for x in np.arange(-2.05, 2.06, .35):
        for y in np.arange(-8.2, 14.8, .45):
            top = CAB if y > 9.61 else DECK if y < 7.6 else DECK + .2 * (1 + int((y - 7.65) / .28)) if -.40 < x < .55 else None
            if top is None: continue
            for e in (.75, 1.62):
                p = V((x, y, top + e))
                if tree.find_nearest(p)[3] < .12 or any(tree.find_nearest(V((x, y, top + h)))[3] < .20 for h in (.75, 1.1)): continue
                if y > 9.61 and abs(x) > liner(top + e, LINER if y < 12.7 else CABIN) - .1: continue
                out.append(p)
    return out + [V(EYE), V((.94, 9.84, CAB + 1.18)), V((-.905, 9.62, CAB + 1.18)), V((-.76, 10.25, CAB + 1.62)), V((-.66, 10.85, CAB + 1.62)), V((.98, 12.35, CAB + .85)), V((0, 12.45, CAB + 1.75)), V((0, 12.45, CAB + 1.62)), V((.17, 9.75, CAB + 1.62))]


def main():
    ship, rooms = Ship(0), Inside(0)
    g = (1 + sqrt(5)) / 2; way = [V((sqrt(1 - z * z) * cos(2 * pi * i / g), sqrt(1 - z * z) * sin(2 * pi * i / g), z)) for i in range(RAYS) for z in [1 - (2 * i + 1) / RAYS]]
    found = {}; count = 0
    for shut in (True, False):
        bodies = {**ship.bodies, **rooms.bodies}
        M = pose.solve(bodies, open={} if shut else {"Hold door": GATE["slide"], "Cell door": -CELLDOOR["slide"], "Toilet door": -WC["slide"]})
        tree, N, who = gather(ship, rooms, M)
        eyes = places(tree); print("PLACES", len(eyes), "doors", "shut" if shut else "open", flush=True)
        for e in eyes:
            for d in way:
                at, _, i, far = tree.ray_cast(e, d, 40); count += 1
                if i is None: key = ("NOTHING", "", "", ""); at = e + d * 3
                else:
                    source, group, body, mat = who[i]
                    if mat == "glass": continue
                    back = V(N[i]).dot(d) > 1e-6
                    if not back and (not source or group.startswith(SHELL)): continue
                    key = (("BACK " if back else "") + source, group, body, mat)
                cell = key + tuple(round(c / .35) for c in at)
                q = found.setdefault(cell, [0, tuple(round(c, 2) for c in at), tuple(round(c, 2) for c in e)]); q[0] += 1
    for k, q in sorted(found.items(), key=lambda q: -q[1][0])[:90]: print("SEAM", q[0], *k[:4], "at", q[1], "from", q[2], flush=True)
    print("SEAMS", len(found), "of", count, "rays")


main()
