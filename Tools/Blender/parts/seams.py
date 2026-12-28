"""Is she closed, and does everything that carries touch what it carries? For any ship, from the files the game loads.

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/parts/seams.py -- Dray [--res FOLDER] [--allow FILE]
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/parts/seams.py -- --all

1. Seams. The air in and around the ship is cut into spaces: two places belong together when a ball can roll from one to
   the other. Done with a small, a middle and a large ball, so a slot counts as a seam when what lies behind it is wider
   than the slot itself. Then sight lines are drawn from every space until they hit something. One that ends up in another
   space went through a seam. A sight line runs both ways: who stands at its other end looks into the ship.
   A room is a space a person fits in. From the open air no line may reach a room or a hollow, and from a room none may
   reach a hollow or the open air. Glass closes. Doors are shut.
2. Joints. All pieces of one moving body have to hang together by themselves, with real area. Every ram, spring and link has
   to touch both bodies it joins, near its pins, in every pose.
3. Backs. A face has one side. From inside the rooms, doors shut and open, no line may end on the back of one.
4. Skin. From inside the rooms no plate of the outer hull may be seen except through glass, doors and ramp left out.
"""
import argparse
import gzip
import json
import os
import pickle
import re
import struct
import sys
import tempfile
import time
import traceback
from pathlib import Path

import numpy as np
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parent
RES = HERE.parents[2] / "Assets/Heliopause/Models/Resources"
STEP = .03                                      # edge of a voxel
BALLS = (.040, .070, .110)                      # a slot is open for a ball when it is wider than two radii and a voxel
PERSON = .27                                    # a space that holds a ball like this is a room, a smaller one a hollow
LEAST = .003                                    # a joint inside the ship may be this narrow. From a room to the sky no width is allowed
SMALL = .012                                    # cubic metres. A hollow below this is a nook between two fittings
INSIDE = .007                                   # between the linings of a room
HANG = .0045                                    # a lining may stand this far off the plate it is screwed to
CLEFT = .55                                     # a slot wider than this share of what lies behind it is the mouth of a recess and no seam
REVEAL = .015                                   # a door or a drawer may show this much joint all round
SHOWS = 12                                      # so many of three million lines, or it is a sliver nobody finds
TOUCH = .003                                    # closer than this is contact
# Full-resolution flight models. The freighter overlay and old procedural Surveyor
# have no independent KST1 hull. New plans are discovered alongside these four.
HULLS = {"Dray", "Kestrel", "Swift", "Turnstone"}
SKIN = {
    "Swift": r"^Swift/(Shell|Belly|Bell|Legs|Engines) ",
    "Kestrel": r"^Kestrel/(Upper aeroshell|Lower monocoque|Drives/Engine cowls) ",
}


# ---------------------------------------------------------------- the ship
def read(path):
    """KST1 as KestrelModel.cs reads it, turned to X starboard, Y ahead, Z up."""
    d = gzip.open(path).read(); p = 4; assert d[:4] == b"KST1"
    def num():
        nonlocal p
        p += 4; return struct.unpack_from("<i", d, p - 4)[0]
    def text():
        nonlocal p
        n = num(); p += n; return d[p - n:p].decode()
    clear = {}
    for _ in range(num()): n = text(); clear[n] = struct.unpack_from("<14f", d, p)[13] > 0; p += 56
    out = []
    for _ in range(num()):
        path_, name, parent, finish = text(), text(), text(), text(); pivot = struct.unpack_from("<3f", d, p); p += 12
        nv, ni = num(), num(); v = np.frombuffer(d, "<f4", nv * 6, p).reshape(-1, 6)[:, [0, 2, 1]].astype(float); p += nv * 24
        ix = np.frombuffer(d, "<i4", ni, p).reshape(-1, 3)[:, ::-1]; p += ni * 4
        out.append(dict(path=path_, parent=parent, finish=finish, v=v, ix=ix, glass=clear[finish]))
    return out


class Ship:
    """All triangles in one pose. home is what the plan calls the body, tag what a report prints."""
    def __init__(self, parts, M=None, only=None):
        P, I, w, self.tag, self.body, self.glass, self.skin, n = [], [], [], [], [], [], [], 0
        for q in parts:
            if only and not only(q): continue
            v = q["v"]
            if M and q["parent"] in M: m = np.array(M[q["parent"]]); v = v @ m[:3, :3].T + m[:3, 3]
            P.append(v); I.append(q["ix"] + n); n += len(v); w.append(np.full(len(q["ix"]), len(self.tag))); self.body.append(q["parent"]); self.glass.append(q["glass"]); self.skin.append(q.get("skin", False)); self.tag.append("/".join(dict.fromkeys([q["parent"], q["path"].split("/", 1)[-1], q["finish"].split("/")[0].strip() if q["finish"].count("/") < 2 else q["finish"].split("/")[0].strip() + " " + q["finish"].split("/")[-1].strip()])).strip("/"))
        self.P, self.I, self.who = np.concatenate(P), np.concatenate(I), np.concatenate(w)
        a, b, c = (self.P[self.I[:, k]] for k in range(3)); g = np.cross(b - a, c - a); L = np.linalg.norm(g, axis=1); self.area, self.n = L / 2, g / np.maximum(L, 1e-12)[:, None]
        self.tree = BVHTree.FromPolygons(self.P.tolist(), self.I.tolist(), epsilon=0.0)

    def points(self, density, rng, pick=None):
        """Points on the skin, density of them on a square metre, and the triangle each lies on."""
        area = self.area if pick is None else self.area[pick]; n = np.floor(area * density + rng.random(len(area))).astype(int); k = np.repeat(np.arange(len(n)), n); k = k if pick is None else pick[k]
        u, v = rng.random(len(k)), rng.random(len(k)); f = u + v > 1; u[f], v[f] = 1 - u[f], 1 - v[f]; a, b, c = (self.P[self.I[k, j]] for j in range(3))
        return a + (b - a) * u[:, None] + (c - a) * v[:, None], k

    def beside(self, p, r):
        """The two parts whose skins are nearest to a point."""
        out = {}
        for h in self.tree.find_nearest_range(V(p), r):
            t = self.tag[self.who[h[2]]]; out[t] = min(out.get(t, 9), h[3])
        return tuple(k for k, _ in sorted(out.items(), key=lambda q: q[1])[:2])


# ---------------------------------------------------------------- spaces
def merge(a, b, n):
    """Lowest label of everything that is joined by the pairs a, b."""
    par = np.arange(n)
    while len(a):
        m = np.minimum(par[a], par[b]); old = par.copy(); np.minimum.at(par, a, m); np.minimum.at(par, b, m)
        while True:
            q = par[par]
            if (q == par).all(): break
            par = q
        if (par == old).all(): break
        a, b = par[a], par[b]; k = a != b; a, b = a[k], b[k]
    return par


class Air:
    """The free air on a grid, and how far each cell is from the nearest skin."""
    def __init__(self, ship, rng, margin=.45):
        self.lo = ship.P.min(0) - margin; self.n = np.ceil((ship.P.max(0) + margin - self.lo) / STEP).astype(int) + 1
        full = np.zeros(self.n[[2, 0, 1]], bool)                  # height, across, along: runs along the ship lie together in memory
        step = 400000
        for i in range(0, len(ship.I), step):
            q, _ = ship.points(4.5 / STEP ** 2, rng, np.arange(i, min(i + step, len(ship.I)))); g = np.floor((np.concatenate([q, ship.P[ship.I[i:i + step].ravel()]]) - self.lo) / STEP).astype(int); full[g[:, 2], g[:, 0], g[:, 1]] = True
        far = 99; D = np.where(full, 0, far).astype("u1"); K = int(max(BALLS) / STEP) + 1
        for ax in (2, 1, 0):                                      # squared distance, one axis after the other
            old = D.copy()
            for s in range(1, K + 1):
                a, b = [slice(None)] * 3, [slice(None)] * 3; a[ax], b[ax] = slice(s, None), slice(None, -s); a, b = tuple(a), tuple(b)
                np.minimum(D[a], np.minimum(old[b], far) + s * s, out=D[a]); np.minimum(D[b], np.minimum(old[a], far) + s * s, out=D[b])
        self.D = D

    def spaces(self, r):
        """Label of every cell where the middle of a ball of this size can be. The open air is 0, no room is -1."""
        free = self.D > (r / STEP) ** 2; free[0], free[-1], free[:, 0], free[:, -1], free[:, :, 0], free[:, :, -1] = (True,) * 6
        first = free.copy(); first[:, :, 1:] &= ~free[:, :, :-1]; run = np.cumsum(first.ravel()).reshape(free.shape) - 1; n = int(run.flat[-1]) + 1; A, B = [], []
        for ax in (0, 1):
            a, b = [slice(None)] * 3, [slice(None)] * 3; a[ax], b[ax] = slice(1, None), slice(None, -1); a, b = tuple(a), tuple(b); m = free[a] & free[b] & (first[a] | first[b]); A.append(run[a][m]); B.append(run[b][m])
        par = merge(np.concatenate(A), np.concatenate(B), n); u, lab = np.unique(par, return_inverse=True); lab = lab.ravel(); L = np.where(free, lab[run], -1).astype("i4"); out = L[0, 0, 0]
        if out: m0 = L == 0; L[L == out] = 0; L[m0] = out
        return L

    def cell(self, p):
        return tuple(np.clip(np.floor((p - self.lo) / STEP).astype(int), 0, self.n - 1)[..., [2, 0, 1]].reshape(-1, 3).T)

    def middle(self, i):
        return self.lo + (np.stack([i[1], i[2], i[0]], 1) + .5) * STEP


def apart(jobs):
    """Run each job in a process of its own and hand back what they return. Blender's trees are shared by the fork."""
    if not hasattr(os, "fork"):
        return [job() for job in jobs]
    files = []
    for job in jobs:
        f = tempfile.NamedTemporaryFile(delete=False); sys.stdout.flush(); child = os.fork()
        if not child:
            try: Path(f.name).write_bytes(pickle.dumps(job())); os._exit(0)
            except BaseException: traceback.print_exc(); sys.stderr.flush(); os._exit(1)
        files.append((child, f.name))
    out = []
    for child, name in files:
        if os.waitpid(child, 0)[1]: raise SystemExit("a part of the check failed")
        out.append(pickle.loads(Path(name).read_bytes())); os.unlink(name)
    return out


def seams(ship, air, names=(), lines=1.0, stood=()):
    """Every sight line from one space into another: where it is narrowest, how wide, from what into what."""
    found = [q for part in apart([lambda r=r: through(ship, air, np.random.default_rng(int(r * 1000)), names, lines, r, stood) for r in BALLS]) for q in part]
    # Lines close together through the same two parts are one seam
    cells = {}
    for q in found: cells.setdefault(tuple(np.round(q[1] / .12).astype(int)), []).append(q)
    groups = {}
    for q in cells.values():
        q.sort(key=lambda e: -e[0]); w = q[0]; sides = ship.beside(w[1], w[0] / 2 + .012); ends = tuple(sorted((w[7], w[8]))); groups.setdefault((sides, ends), []).append((w, len(q)))
    out = []
    for (sides, ends), q in groups.items():
        p = np.array([w[1] for w, _ in q]); big = max(q, key=lambda e: e[0][0])[0]
        out.append(dict(width=big[0], at=big[1], eye=big[2], lo=p.min(0), hi=p.max(0), sides=sides, a=big[5], b=big[6], ends=ends, lines=sum(n for _, n in q), long=.12 * len(q)))
    out = [q for q in out if q["ends"] != ("hollow", "room") or q["lines"] > 1]             # one line in ten million is no edge that anybody finds
    # A thin line of sky in a dark joint is as bad as a hole, so the longest come first
    return sorted(out, key=lambda e: -e["long"])


def through(ship, air, rng, names, lines, r, stood):
    """The sight lines for one size of ball. stood are places at the height of a chest over every floor: a space without one is no room."""
    found = []
    t0 = time.time(); L = air.spaces(r); size = np.bincount(L[L >= 0]); ids = [i for i in np.argsort(-size) if i and size[i] * STEP ** 3 > SMALL * .3 and size[i] > 4 and (r == BALLS[0] or size[i] * STEP ** 3 > SMALL)]
    walk = set(L[air.cell(np.array(stood))].tolist()) - {-1, 0} if len(stood) else None; cells = np.nonzero(L > 0); lab = L[cells]; order = np.argsort(lab, kind="stable"); cut = np.searchsorted(lab[order], np.arange(len(size) + 1)); room, kind, wide = {0: "the open air"}, {0: "air"}, {0: 99.0}; todo = []
    for i in ids:
        k = order[cut[i]:cut[i + 1]]; c = tuple(q[k] for q in cells); p = air.middle(c); probe = p[rng.integers(len(p), size=160)]; d = rng.normal(size=(160, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True)
        hits = [ship.tree.ray_cast(V(a), V(b)) for a, b in zip(probe, d)]; back = np.mean([h[2] is not None and ship.n[h[2]] @ b > 0 for h, b in zip(hits, d)])
        if back > .8: kind[i] = "solid"; continue           # the inside of a box somebody drew as six faces
        deep = max(ship.tree.find_nearest(V(q))[3] for q in p[rng.integers(len(p), size=min(3000, 4 * len(p)))]); kind[i] = "room" if deep > PERSON and (walk is None or i in walk) else "hollow"; wide[i] = 2 * deep; mid = np.median(p, 0)
        nm = next((n for n, q in names if ((q[0] - .1 < mid) & (mid < q[1] + .1)).all()), None) if kind[i] == "room" else None
        if kind[i] == "hollow" and size[i] * STEP ** 3 < SMALL: kind[i] = "nook"; continue
        room[i] = nm or f"{'a room' if kind[i] == 'room' else 'a hollow'} of {size[i] * STEP ** 3 * 1000:.0f} litres at {', '.join(f'{x:.2f}' for x in mid)}"; todo.append((i, p))
    count = 0
    for i, p in todo:
        m = int(lines * (300000 if kind[i] == "room" else min(120000, 12000 + 60000 * size[i] * STEP ** 3 / .1))); q = p[rng.integers(len(p), size=m)] + (rng.random((m, 3)) - .5) * STEP; d = rng.normal(size=(m, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True); count += m
        cast = ship.tree.ray_cast; far = np.array([h[3] if h[3] is not None else 6.0 for h in (cast(V(a), V(b), 6.0) for a, b in zip(q.tolist(), d.tolist()))])
        for s0 in range(0, m, 60000):
            a, b, f = q[s0:s0 + 60000], d[s0:s0 + 60000], far[s0:s0 + 60000]; S = np.arange(0, 6.0, STEP * .8); pos = a[:, None] + b[:, None] * S[None, :, None]; g = L[air.cell(pos.reshape(-1, 3))].reshape(len(a), len(S)); g[S[None] > f[:, None] - .01] = -1
            other = (g >= 0) & (g != i); hit = other.any(1); at = other.argmax(1)
            for j in np.nonzero(hit)[0]:
                o = int(g[j, at[j]]); before = np.nonzero(g[j, :at[j]] == i)[0]; k0 = before[-1] if len(before) else 0
                if kind.get(o) in (None, "solid", "nook") or kind[i] == "hollow" and kind[o] == "hollow": continue
                way = [(ship.tree.find_nearest(V(a[j] + b[j] * s))[3], s) for s in np.linspace(S[k0], S[at[j]], 9)]; w, s = min(way); e = (S[at[j]] - S[k0]) / 8
                w, s = min((ship.tree.find_nearest(V(a[j] + b[j] * t))[3], t) for t in np.linspace(s - e, s + e, 13))
                if (2 * w > (INSIDE if kind[i] == "room" and kind[o] == "hollow" or kind[i] == "hollow" and kind[o] == "room" else LEAST) or {kind[i], kind[o]} == {"air", "room"}) and 2 * w < CLEFT * min(wide[i], wide[o]): found.append((2 * w, a[j] + b[j] * s, a[j] + b[j] * min(f[j] - .02, s + 1.4), i, o, room[i], room[o], kind[i], kind[o], r))
    print(f"    ball {r * 100:.0f} cm: {len(ids)} spaces, {sum(v == 'room' for v in kind.values())} rooms, {sum(v == 'hollow' for v in kind.values())} hollows, {count} sight lines, {len(found)} through a seam, {time.time() - t0:.0f} s", flush=True)
    return found


def backs(ship, names, rng, eyes=1600, rays=1800, air=None, stood=()):
    """What a pilot sees from behind, and what he sees of the outer skin. The game draws no face from its back, so there he
    looks through the part. And the skin takes ice, dust and soot, which have no business in a room."""
    P, skin = [], {}; near_ = air.spaces(BALLS[-1]); walk = set(near_[air.cell(np.array(stood))].tolist()) - {-1, 0} if len(stood) else None
    if names: vol = np.array([np.prod(q[1] - q[0]) for _, q in names])
    else:                                                                        # a ship without a plan: every space that a person fits in
        L = air.spaces(BALLS[-1]); size = np.bincount(L[L >= 0]); c = np.nonzero((L > 0) & (size[np.maximum(L, 0)] * STEP ** 3 > 2.0) & (air.D > 40)); c = air.middle(c)
        for p in c[rng.permutation(len(c))[:eyes * 6]]:
            near = ship.tree.find_nearest(V(p))
            if near[3] > PERSON and ship.n[near[2]] @ (p - np.array(near[0])) > 0 and len(P) < eyes: P.append(p)
    # A missing wall can join an entire cabin to open air. In that case the old
    # rejection sampler never found a valid eye and the export hung indefinitely.
    for _ in range(eyes * 100 if names else 0):
        if len(P) == eyes: break
        lo, hi = names[rng.choice(len(names), p=vol / vol.sum())][1]; p = lo + (hi - lo) * rng.random(3); near = ship.tree.find_nearest(V(p))
        if walk is not None and near_[air.cell(p[None])][0] not in walk: continue        # behind a wall
        if near[3] > .21 and ship.n[near[2]] @ (p - np.array(near[0])) > 0: P.append(p)
    if not P or (names and len(P) != eyes):
        raise ValueError(f"Unable to sample enclosed rooms ({len(P)} of {eyes} eyes). Check the plan and hull.")
    found = {}
    for p in P:
        d = rng.normal(size=(rays, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True); o, mine, seen = V(p), [], {}
        for v in d:
            h = ship.tree.ray_cast(o, V(v), 40.0)
            if h[2] is None or ship.glass[ship.who[h[2]]]: continue
            if ship.n[h[2]] @ v <= .02:
                if ship.skin[ship.who[h[2]]]: q = seen.setdefault((ship.tag[ship.who[h[2]]], *np.round(np.array(h[0]) / .5).astype(int)), [0, np.array(h[0]), p]); q[0] += 1
                continue
            mine.append((ship.tag[ship.who[h[2]]], np.array(h[0])))
        if len(mine) > rays * .08: continue                                      # this eye stands inside a cupboard drawn without a bottom
        for key, (m, at, e) in seen.items(): q = skin.setdefault(key, [0, at, e]); q[0] += m
        for tag, at in mine: q = found.setdefault((tag, *np.round(at / .35).astype(int)), [0, at, p]); q[0] += 1
    rank = lambda got: sorted(((n, k[0], at, p) for k, (n, at, p) in got.items()), key=lambda q: -q[0])
    return rank(found), rank(skin)


# ---------------------------------------------------------------- joints
def islands(ship):
    """Triangles of one batch that share a corner are one piece."""
    vert = np.zeros(len(ship.P), int); vert[ship.I.ravel()] = np.repeat(ship.who, 3); _, w = np.unique(np.concatenate([np.round(ship.P, 4) + 0.0, vert[:, None]], 1), axis=0, return_inverse=True); J = w.ravel()[ship.I]
    par = merge(np.concatenate([J[:, 0], J[:, 1]]), np.concatenate([J[:, 1], J[:, 2]]), J.max() + 1); return np.unique(par[J[:, 0]], return_inverse=True)[1].ravel()


def hangs(ship, rng, small=.06, area=1.5e-4):
    """Pieces of one body that no real contact joins to the main one. Bolt heads and beads do not count, neither as pieces nor as a joint."""
    lab = islands(ship); n = lab.max() + 1; order = np.argsort(lab, kind="stable"); cut = np.searchsorted(lab[order], np.arange(n + 1)); minor = np.array(["astener" in t or "weld" in t or "bolts" in t for t in ship.tag])[ship.who]; A, B = [], []; box = []
    for i in range(n):
        t = order[cut[i]:cut[i + 1]]; v = ship.P[ship.I[t]].reshape(-1, 3); box.append((v.min(0), v.max(0)))
        if minor[t[0]]: continue
        total = ship.area[t].sum(); m = min(1500, max(60, int(total / 1e-4))); q, _ = ship.points(m / max(total, 1e-9), rng, t); per = total / max(1, len(q)); near = {}
        for p in np.concatenate([q, v[:: max(1, len(v) // 60)]]) if len(q) else v:
            for h in ship.tree.find_nearest_range(V(p), HANG):
                j = lab[h[2]]
                if j != i and not minor[h[2]]: near.setdefault(int(j), set()).add(p.tobytes())
        for j, s in near.items():
            if len(s) * per >= area or len(s) >= 3 and per > area / 3: A.append(i); B.append(j)
        u, k = np.unique(ship.I[t], return_inverse=True)
        for a, b in BVHTree.FromPolygons(ship.P[u].tolist(), k.reshape(-1, 3).tolist(), epsilon=0.0).overlap(ship.tree):
            if lab[b] != i and not minor[b]: A.append(i); B.append(int(lab[b]))
    par = merge(np.array(A, int), np.array(B, int), n); total = np.bincount(par[lab], ship.area, n); main = total.argmax(); out = []
    for r in np.unique(par):
        i = [k for k in np.nonzero(par == r)[0] if not minor[order[cut[k]]]]
        if r == main or not i: continue
        lo, hi = np.min([box[k][0] for k in i], 0), np.max([box[k][1] for k in i], 0); big = np.linalg.norm(hi - lo)
        if big > small: out.append((round(float(big), 2), ((lo + hi) / 2).round(2).tolist(), sorted({ship.tag[ship.who[order[cut[k]]]] for k in i})[:3]))
    return sorted(out, key=lambda q: -q[0])


def joint(ships, one, other, pin, rng, reach=.16):
    """How much skin of one body lies on the other near a pin, in square centimetres. A body that passes through counts as one."""
    a, b = ships.get(one), ships.get(other)
    if a is None or b is None: return None
    near = lambda s: np.linalg.norm(np.maximum(0, np.maximum(s.P[s.I].min(1) - np.array(pin), np.array(pin) - s.P[s.I].max(1))), axis=1) < reach      # long triangles count by where they run, not by their middle
    k = np.nonzero(near(a))[0]
    if not len(k): return 0.0
    u, j = np.unique(a.I[k], return_inverse=True)
    q, _ = a.points(4e4, rng, k); q = q[np.linalg.norm(q - np.array(pin), axis=1) < reach]; q = q[rng.permutation(len(q))[:4000]]
    got = sum(b.tree.find_nearest(V(p), TOUCH)[0] is not None for p in q) / 4.0
    if got < 1:
        close = near(b)
        if any(close[y] for _, y in BVHTree.FromPolygons(a.P[u].tolist(), j.reshape(-1, 3).tolist(), epsilon=0.0).overlap(b.tree)): return 1.0
    return got


def gland(ships, bodies, n, q):
    """Where the rod leaves its barrel, in this pose."""
    b = n if q["role"] == "barrel" else q["mate"]; o = q["mate"] if b == n else n; P, R = ships[b].P, ships[o].P; d = R.mean(0) - P.mean(0); d /= np.linalg.norm(d); h = P @ d; c = P.mean(0)
    return c + d * (h.max() - c @ d)


def rig(ship):
    """The moving bodies and the way they are posed. Only a ship with a plan and a pose of her own has them."""
    home = HERE.parent / ship.lower()
    if not (home / "pose.py").exists(): return None
    sys.path.insert(0, str(home)); import plan, pose, table
    return plan, pose, table


POSES = {"Dray": {"parked": {}, "cab down 5 cm": dict(cab=-.05), "cab up 5 cm": dict(cab=.05), "legs in": dict(up=1.0), "legs pressed": dict(bump=(.24,) * 4), "legs hanging": dict(bump=(-.14,) * 4),
                  "ramp half way": dict(ramp=.5), "ramp down": dict(ramp=1.0), "claws open": dict(claw=(38,) * 4), "spreaders down": dict(drop=(1.9,) * 4), "bells turned": dict(bell=((9, 0), (0, 9)), lift=(8,) * 4)}}


OPEN = {"Dray": dict(open={"Hold door": 1.30, "Cell door": 1.12, "Toilet door": .76})}


def main():
    a = argparse.ArgumentParser(); a.add_argument("ship", nargs="?", default=""); a.add_argument("--files", nargs="*"); a.add_argument("--res", type=Path, default=RES); a.add_argument("--only", choices=("seams", "joints")); a.add_argument("--show", type=int, default=60); a.add_argument("--open", action="store_true", help="with the doors between the rooms open"); a.add_argument("--lines", type=float, default=1.0); a.add_argument("--look", action="append", default=[], help="name:x,y,z of an eye in the frame of the game, with what a picture showed")
    a.add_argument("--plan", help="file with the rooms, when it is not SHIPPlan.json"); a.add_argument("--skin", help="what counts as outer skin: a pattern for path and finish. A ship with a file for her rooms needs none, everything else of hers is skin")
    a.add_argument("--allow", type=Path, default=None, help="JSON list of what is meant. An opening has name, ends, lo and hi. A body whose pieces hang on others has name and body, a pattern")
    a.add_argument("--all", action="store_true", help="check every packaged hull at full density")
    options = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    if options.all:
        if options != a.parse_args(["--all", "--res", str(options.res)]):
            a.error("--all accepts only --res")
        failed = []
        hulls = HULLS | {p.name[:-len("Plan.json")] for p in options.res.glob("*Plan.json")}
        for ship in sorted(hulls):
            try:
                check(a.parse_args([ship, "--res", str(options.res)]))
            except Exception as error:
                print(f"FAIL {ship}: {error}", flush=True)
                failed.append(ship)
        if failed:
            raise RuntimeError("Ship check failed. " + ", ".join(failed))
        return
    if not options.ship and not options.files:
        a.error("select a ship, --files or --all")
    check(options)


def check(a):
    failed = []

    def report(ok, text):
        print("PASS" if ok else "FAIL", text, flush=True)
        if not ok:
            failed.append(text)

    a.skin = a.skin or SKIN.get(a.ship)
    if a.files:
        files = [Path(f) if Path(f).exists() else a.res / f for f in a.files]
    else:
        files = [a.res / f"{a.ship}.bytes"]
        if a.ship == "Dray" or (a.res / f"{a.ship}Inside.bytes").exists():
            files.append(a.res / f"{a.ship}Inside.bytes")
    parts = [dict(q, file=f.name) for f in files for q in read(f)]
    rng = np.random.default_rng(7)
    names, stood, eyes, plan = [], [], [], {}
    p = a.res / (a.plan or f"{a.ship}Plan.json")
    mods = rig(a.ship) if a.ship else None
    if a.plan or (a.ship and a.ship != "Kestrel"):
        plan = json.loads(p.read_text())
        if a.ship and (plan["ship"]["name"] != a.ship or not plan["rooms"] or not plan["seats"]):
            raise ValueError(f"Expected the occupied rooms and seats of {a.ship} in {p}")
        for r in plan.get("rooms", []):
            for b in r["boxes"]: c, s = (np.array([b[k][q] for q in "xzy"]) for k in ("center", "size")); names.append((r["name"], (c - s / 2, c + s / 2)))
        for w in plan.get("walk", []):
            if w["name"] in {r["name"] for r in plan["rooms"]} or w.get("body") in ("Cab", "") and w["walkable"]: stood += [(w["minX"] + (w["maxX"] - w["minX"]) * u, w["aft"] + (w["fore"] - w["aft"]) * v, w["aftY"] + (w["foreY"] - w["aftY"]) * v + 1.2) for u in (.2, .35, .5, .65, .8) for v in np.linspace(.08, .92, 11)]
        eyes = [(s["name"], tuple(s["eye"][q] for q in "xzy")) for s in plan.get("seats", [])]
        stood += [eye for _, eye in eyes] + [((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2] + 1.2) for _, (lo, hi) in names]
    elif a.ship == "Kestrel":
        eyes = [("Pilot", (.91, 8.92, 1.35))]   # ShipType.Layout.Cutter, seat + eye
    inner = {r.get("path") for r in plan.get("rooms", [])}       # doors and ramps belong to both sides
    for q in parts:
        q["skin"] = q["parent"] in ("", "Cab") and (bool(re.search(a.skin, q["path"] + " " + q["finish"])) if a.skin else "Inside" not in q["file"] and q["path"] not in inner and not q["path"].split("/")[-1].startswith("Lamps"))
    if a.skin and not any(q["skin"] for q in parts):
        raise ValueError(f"No outer skin in {a.ship or files[0].name} matched {a.skin!r}")
    allow = json.loads(a.allow.read_text()) if a.allow else json.loads((HERE / "openings.json").read_text()).get(a.ship, []) if (HERE / "openings.json").exists() else []
    if a.only != "joints":
        if a.open and mods and a.ship in OPEN:
            up = np.array((0, 0, mods[0].DECK)); M = mods[1].solve(mods[2].rig(plan), **OPEN[a.ship]); parts = [dict(q, v=(q["v"] + up) @ np.array(M[q["parent"]])[:3, :3].T + np.array(M[q["parent"]])[:3, 3] - up) if q["parent"] in M else q for q in parts]
        ship = Ship(parts); print(f"{a.ship or files[0].name}: {len(ship.I)} triangles, {ship.area.sum():.0f} square metres of skin", flush=True)
        t = time.time(); air = Air(ship, rng); print(f"    {air.n.prod() / 1e6:.0f} million cells, {time.time() - t:.0f} s", flush=True)
        if eyes:
            labels = air.spaces(BALLS[0])[air.cell(np.array([eye for _, eye in eyes]))]
            for (seat, eye), room in zip(eyes, labels):
                # ShipAir.DrillerPlan leaves the drill well open to the atmosphere.
                exterior = (a.ship, seat) == ("Turnstone", "Clamp")
                if room < 0 or (room == 0) != exterior:
                    expected = "open air" if exterior else "an enclosed cabin"
                    raise ValueError(f"{seat} eye at {fmt(eye)} must be in {expected}. Check the hull and plan.")
        got = seams(ship, air, names, a.lines, stood)
        meant = lambda q: next((o["name"] for o in allow if "body" not in o and set(o.get("ends", q["ends"])) == set(q["ends"]) and (np.array(o["lo"]) <= q["at"]).all() and (q["at"] <= np.array(o["hi"])).all()), None)
        moves = {b for b in ship.body if b not in ("", "Cab")}; reveal = lambda q: q["width"] <= REVEAL and q["ends"] == ("hollow", "room") and any(t.split("/")[0] in moves for t in q["sides"])
        for q in got: q["meant"] = "the joint round a door" if reveal(q) else meant(q)
        for title, ends in (("from the open air into a room", ("air", "room")), ("from the open air into a hollow", ("air", "hollow")), ("from a room into a hollow behind its lining", ("hollow", "room")), ("from room to room", ("room", "room"))):
            r = [q for q in got if q["ends"] == ends]; bad = [q for q in r if not q["meant"]]; print(f"\n{title}: {len(bad)} seams, {len(r) - len(bad)} openings that are meant")
            for q in bad[:a.show]: print(f"   {q['long']:5.1f} m long, {q['width'] * 1000:.0f} mm wide at {fmt(q['at'])} within {fmt(q['lo'])} to {fmt(q['hi'])}, {q['lines']} lines, seen from {fmt(q['eye'])}: {' | '.join(q['sides'])}  [{q['a']} > {q['b']}]")
            if not a.open or ends != ("room", "room"): report(not bad, f"no line of sight {title}")
        for name in a.look: prove(ship, got, name)
        if names or a.skin:
            deck = getattr(mods[0], "DECK", 0) if mods else 0; seen, plain = {}, {}
            views = [("doors shut", ship)]
            if mods and a.ship in OPEN and not a.open: views.append(("doors open", Ship([dict(q, v=q["v"] + (0, 0, deck)) for q in parts], mods[1].solve(mods[2].rig(plan), **OPEN[a.ship])))); views[1][1].P[:, 2] -= deck; views[1][1].tree = BVHTree.FromPolygons(views[1][1].P.tolist(), views[1][1].I.tolist(), epsilon=0.0)
            for label, posed in views:
                bad, bare = ([q for q in r if q[0] >= SHOWS] for r in backs(posed, names, rng, air=air if posed is ship else Air(posed, rng), stood=stood)); print(f"\nouter skin seen from a room, {label}: {len(bare)} places")
                for n, tag, at, eye in bare[:a.show]: print(f"   {n} lines on {tag} at {fmt(at)} from {fmt(eye)}")
                plain[label] = len(bare); print(f"\nfaces seen from behind, {label}: {len(bad)} places")
                for n, tag, at, eye in bad[:a.show]: print(f"   {n} lines on {tag} at {fmt(at)} from {fmt(eye)}")
                seen[label] = len(bad)
            report(not sum(plain.values()), f"no outer skin shows in a room: {sum(plain.values())} places")
            report(not sum(seen.values()), f"nothing in the rooms is seen from behind: {sum(seen.values())} places")
    if a.only != "seams" and not a.open:
        M = None
        if mods: plan_, pose, table = mods; bodies = table.rig(plan)
        deck = getattr(mods[0], "DECK", 0) if mods else 0
        flat = [dict(q, v=q["v"] + (0, 0, deck)) for q in parts]; air = 0
        for b in sorted({q["parent"] for q in parts}):
            if any(re.fullmatch(o["body"], b) for o in allow if "body" in o): continue      # its pieces are held by another body, and the list says by which
            for big, at, what in hangs(Ship(flat, None, lambda q: q["parent"] == b), rng): air += 1; at[2] = round(at[2] - deck, 2); print(f"   {big} m at {at} belongs to {b or 'the frame'} and does not touch it: {what}") if air <= a.show else None
        report(not air, f"every piece touches the body it belongs to: {air} do not")
        if mods:
            loose = {}
            for name, state in POSES.get(a.ship, {"parked": {}}).items():
                M = pose.solve(bodies, **state); need = {b for n, q in bodies.items() if q.get("toward") is not None and q["kind"] in ("stretch", "aim", "ram", "rod", "slide") or "point" in q for b in (n, q["parent"], q.get("toward") or "")}
                ships = {b: Ship(flat, M, lambda q, b=b: q["parent"] == b) for b in need if any(q["parent"] == b for q in flat)}
                for n, q in bodies.items():
                    if "toward" not in q or n not in ships or q["toward"] is None or q["kind"] in ("slide", "hinge", "ball", "track", "repeat"): continue
                    # The head of a barrel is its rod and the other way round. A link meets its twin at the knee, which is a body of its own
                    head = q.get("mate") or next((o for o, w in bodies.items() if o != n and q["role"] == "link" and w["role"] == "link" and (V(w["point"]) - V(q["point"])).length < .01), None) or q["toward"] or ""
                    for end, home, pin in (("foot", q["parent"], M[q["parent"]] @ V(q["pivot"])), ("head", head, gland(ships, bodies, n, q) if q.get("mate") else M[n] @ V(q["point"]) if q["role"] == "link" else M[q["toward"] or ""] @ V(q["point"]))):
                        got = joint(ships, n, home, pin, rng)
                        if got is not None and got < (.1 if q.get("mate") and end == "head" else 1): loose.setdefault((n, end, home), []).append(name)
            for (n, end, home), where in loose.items(): print(f"   {n}: its {end} does not touch {home or 'the frame'} when {', '.join(where)}")
            report(not loose, f"every spring, ram and rod touches both ends in {len(POSES.get(a.ship, {1: 1}))} poses: {len(loose)} ends do not")
    if failed:
        print(f"\n{len(failed)} FAILED", flush=True)
        raise RuntimeError(f"Ship check failed. {a.ship or files[0].name}: {', '.join(failed)}")
    print("\nCLOSED", flush=True)


def fmt(p):
    return "(" + ", ".join(f"{x:.2f}" for x in p) + ")"


def prove(ship, got, text):
    """Which of the seams an eye at this place looks through."""
    name, at = text.split(":"); eye = np.array([float(x) for x in at.split(",")])[[0, 2, 1]]; out = []
    for q in got:
        if q["meant"]: continue
        d = q["at"] - eye; l = np.linalg.norm(d)
        if l < 5 and ship.tree.ray_cast(V(eye), V(d / l), max(.01, l - q["width"] / 2 - .02))[0] is None: out.append((l, q))
    print(f"\n{name}: {len(out)} seams in sight"); [print(f"   {l:.2f} m off, {q['width'] * 1000:.0f} mm at {fmt(q['at'])}: {' | '.join(q['sides'])}  [{q['a']} > {q['b']}]") for l, q in sorted(out, key=lambda e: -e[1]["width"])[:12]]


if __name__ == "__main__":
    main()
