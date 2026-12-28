"""The part of the check that asks whether the ship could have been built: nothing hangs in the air, and no two finishes lie in one plane.

A part in the air is a drawing mistake that no clearance test finds, because it touches nothing. Two finishes in one plane
flicker on a graphics card and look fine in a path tracer, so pictures do not show them. check.py runs this for every level.
"""
import sys
from pathlib import Path

if __name__ == "__main__": sys.path.insert(0, str(Path(__file__).resolve().parent)); sys.dont_write_bytecode = True
import numpy as np
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
import kst, pose, table

PLANE = .00045                                  # closer than this and a depth buffer cannot tell them apart from across a yard
AIR = {0: .004, 1: .006, 2: .045, 3: .30}       # how far a part may stand off. For the levels that take over at 30, 110 and 400 m this is a pixel or less


class Soup:
    """Every triangle of one or two files in one pose, and which island of joined triangles it belongs to."""
    def __init__(self, res, levels, rig, **state):
        M = pose.solve(rig, **state); P, I, w, self.tag, n = [], [], [], [], 0
        for lv in levels:
            for q in kst.read(res / (lv + ".bytes"))[1]:
                m = np.array(M[q["parent"]]); P.append(q["v"] @ m[:3, :3].T + m[:3, 3]); I.append(q["ix"] + n); n += len(q["v"]); w.append(np.full(len(q["ix"]), len(self.tag))); self.tag.append((q["parent"], q["path"][5:], q["finish"]))
        self.P, self.I, self.who = np.concatenate(P), np.concatenate(I), np.concatenate(w)
        self.tree = BVHTree.FromPolygons(self.P.tolist(), self.I.tolist(), epsilon=0.0)
        a, b, c = (self.P[self.I[:, k]] for k in range(3)); g = np.cross(b - a, c - a); L = np.linalg.norm(g, axis=1); self.area, self.n = L / 2, g / np.maximum(L, 1e-12)[:, None]

    def islands(self):
        """Triangles of one batch that share a position belong together."""
        vert = np.zeros(len(self.P), int); vert[self.I.ravel()] = np.repeat(self.who, 3)
        _, w = np.unique(np.concatenate([np.round(self.P, 4) + 0.0, vert[:, None]], 1), axis=0, return_inverse=True); J = w.ravel()[self.I]; par = np.arange(J.max() + 1)
        while True:
            m = par[J].min(1); old = par.copy()
            for k in range(3): np.minimum.at(par, J[:, k], m)
            par = par[par]
            if (par == old).all(): break
        return np.unique(par[J[:, 0]], return_inverse=True)[1].ravel()


def loose(s, tol, small=0.0, pairs=()):
    """Parts that touch neither the ship nor the body they ride on. A moving body may stand free, its own pieces may not. pairs are bodies that
    carry a twin at this level, so they come in two or four pieces by design."""
    lab = s.islands(); n = lab.max() + 1; order = np.argsort(lab, kind="stable"); start = np.searchsorted(lab[order], np.arange(n + 1)); rng = np.random.default_rng(1); par = list(range(n))
    def find(a):
        while par[a] != a: par[a] = par[par[a]]; a = par[a]
        return a
    def join(a, b):
        a, b = find(a), find(b)
        if a != b: par[max(a, b)] = min(a, b)
    lone = []
    for i in range(n):
        t = order[start[i]:start[i + 1]]; q = np.concatenate([s.P[np.unique(s.I[t])], s.P[s.I[t]].mean(1)]); q = q if len(q) < 90 else q[rng.choice(len(q), 90, replace=False)]; hit = set()
        m = int(min(400, s.area[t].sum() / max(.004, (3 * tol) ** 2)))            # a long beam touches between its corners
        if m > 2: k = rng.choice(t, m, p=s.area[t] / s.area[t].sum()); e = np.sort(rng.random((m, 2)), 1); w = np.stack([e[:, 0], e[:, 1] - e[:, 0], 1 - e[:, 1]], 1); q = np.concatenate([q, np.einsum("ij,ijk->ik", w, s.P[s.I[k]])])
        for p in q:
            for h in s.tree.find_nearest_range(V(p), tol):
                if lab[h[2]] != i: hit.add(int(lab[h[2]]))
            if len(hit) > 4: break
        for h in hit: join(i, h)
        if not hit: lone.append(i)
    for turn in range(3):                       # what is left passes through its neighbour without a corner near it, or lies beside a larger face
        root = np.array([find(i) for i in range(n)]); u, inv = np.unique(root, return_inverse=True); size = np.bincount(inv.ravel(), np.bincount(lab, s.area, n)); main = u[size.argmax()]; tri = root[lab]; done = True
        idx = np.argsort(tri, kind="stable"); cut = np.searchsorted(tri[idx], u); cut = np.append(cut, len(idx))
        for k, r in enumerate(u):
            if r == main: continue
            t = idx[cut[k]:cut[k + 1]]; v, j = np.unique(s.I[t], return_inverse=True); q = s.P[v]; own = BVHTree.FromPolygons(q.tolist(), j.reshape(-1, 3).tolist(), epsilon=0.0)
            for a, b in own.overlap(s.tree):
                if tri[b] != r: join(int(r), int(lab[b])); done = False
            near = np.nonzero(((s.P > q.min(0) - tol) & (s.P < q.max(0) + tol)).all(1))[0]
            if turn == 0 and len(near) < 200000:
                mine = np.zeros(len(s.P), bool); mine[v] = True
                for p in near[~mine[near]][:20000]:
                    h = own.find_nearest(V(s.P[p]), tol)
                    if h[0] is not None: join(int(r), int(lab[vert_tri(s)[p]])); done = False; break
        if done: break
    root = np.array([find(i) for i in range(n)]); area = np.bincount(lab, s.area, n); body = np.array([s.tag[s.who[order[start[i]]]][0] for i in range(n)]); main = np.unique(root)[np.argmax([area[root == r].sum() for r in np.unique(root)])]
    home = {"": main}
    for b in np.unique(body):
        if b: i = np.nonzero(body == b)[0]; home[b] = root[i[area[i].argmax()]]
    out = []
    for r in np.unique(root):
        i = np.nonzero(root == r)[0]
        if r == main or all(b and home[b] == r or b in pairs for b in np.unique(body[i])): continue
        t = np.isin(lab, i); q = s.P[s.I[t]].reshape(-1, 3); big = float(np.linalg.norm(q.max(0) - q.min(0)))
        if big > small: out.append((round(big, 2), tuple(((q.min(0) + q.max(0)) / 2).round(2).tolist()), sorted({" ".join(s.tag[k]) for k in np.unique(s.who[t])})[:4]))
    return sorted(out, reverse=True), n


def vert_tri(s):
    if not hasattr(s, "_vt"): s._vt = np.zeros(len(s.P), int); s._vt[s.I.ravel()] = np.repeat(np.arange(len(s.I)), 3)
    return s._vt


def planes(s, step=.010):
    """Square metres where two finishes face the same way in one plane with nothing over them."""
    r = np.random.default_rng(5); n = np.floor(s.area / step + r.random(len(s.area))).astype(int); n[(s.area > .0015) & (n == 0)] = 1; k = np.repeat(np.arange(len(n)), n); w = (s.area / np.maximum(n, 1))[k]
    a, b, c = (s.P[s.I[k, j]] for j in range(3)); u, v = r.random(len(k)), r.random(len(k)); f = u + v > 1; u[f], v[f] = 1 - u[f], 1 - v[f]; q = a + (b - a) * u[:, None] + (c - a) * v[:, None]; out = {}
    for p, i, e in zip(q, k, w):
        for h in s.tree.find_nearest_range(V(p), PLANE):
            j = h[2]
            if s.tag[s.who[j]][2] == s.tag[s.who[i]][2] or s.n[j] @ s.n[i] < .9995: continue
            o = s.tree.ray_cast(V(p + s.n[i] * .0015), V(s.n[i]), .60); hid = o[0] is not None and (o[3] < .03 or s.n[o[2]] @ s.n[i] > .02)      # close under another part, or inside one
            if not hid: key = tuple(sorted((" ".join(s.tag[s.who[i]]), " ".join(s.tag[s.who[j]])))); m = out.setdefault(key, [0.0, tuple(p.round(2).tolist())]); m[0] += e / 2
            break
    return sorted(((round(a, 3), *k, at) for k, (a, at) in out.items()), reverse=True)


VIEWS = (("the outside", ("Dray",), 0, {}), ("all of it, doors open", ("Dray", "DrayInside"), 0, dict(open={"Hold door": 1.30, "Cell door": 1.12, "Toilet door": .76})), ("the near level", ("DrayNear", "DrayInsideNear"), 1, {}), ("the far level", ("DrayFar", "DrayInsideFar"), 2, {}), ("the farthest level", ("DrayVeryFar",), 3, {}))


def run(res, plan, report, show=14):
    rig = table.rig(plan)
    for name, levels, lod, state in VIEWS:
        s = Soup(res, levels, rig, **state); bad = [q for q in planes(s, (.010, .010, .02, .05)[lod]) if q[0] > (.012, .025, .05, .10)[lod]]
        for q in bad[:show]: print("   in one plane:", *q)
        report(not bad, f"no two finishes share a plane in {name}: {sum(q[0] for q in bad):.2f} square metres")
        if name == "the outside": continue      # the loose parts of the outside show up with the rooms in place
        air, n = loose(s, AIR[lod], (0, 0, .25, .5)[lod], {q["into"] for q in plan["joined"]} - {"", "Cab"} if lod else ())
        for q in air[:show]: print("   in the air:", *q)
        report(not air, f"nothing hangs in the air in {name}: {n} pieces, {len(air)} loose")


if __name__ == "__main__":
    import json
    res = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path(__file__).resolve().parents[3] / "Assets/Heliopause/Models/Resources"
    run(res, json.loads((res / "DrayPlan.json").read_text()), lambda ok, t: print("PASS" if ok else "FAIL", t, flush=True), 900)
