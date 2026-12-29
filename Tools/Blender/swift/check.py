"""Checks the Swift's moving parts, her solids and her paint on the files the game loads. From the repository root:

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/swift/check.py [-- --res DIR] [moves legs yokes walk seals aft bell jamb flicker]
"""
import argparse
import json
from collections import deque
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "parts")]; sys.dont_write_bytecode = True
import numpy as np
from mathutils import Matrix, Vector as V
from mathutils.bvhtree import BVHTree
import seams, motion as M, ship as W

FAILED, WHERE = [], {}
G = W.FLOOR


def say(ok, text, more=""): print("PASS" if ok else "FAIL", text, more, flush=True); ok or FAILED.append(text)
def T4(m, P): return P @ np.array(m)[:3, :3].T + np.array(m)[:3, 3]


def crossing(tree, pairs):
    """About where the first of these triangles lies."""
    return tuple(FACES[id(tree)][pairs[len(pairs) // 2][0]].round(2).tolist())


FACES = {}


def load(res, name="SwiftNear"):
    """{body: [(what, points, triangles)]} in the frame of the drawing."""
    out = {}
    for q in seams.read(res / f"{name}.bytes"): out.setdefault(q["parent"], []).append((q["path"].split("/")[-1] + ", " + q["finish"].split("/")[0].strip(), q["v"] + (0, 0, G), q["ix"]))
    return out


# What runs in, hangs on or is let into the other
FIT = {"Engine": ("Trim, Swift steel", "Trim, Swift frames"), "Leg": ("Belly",), "Strut": ("Belly", "Trim", "Shell", "Sheet"), "Rod": (), "Foot": ("Belly",), "Step": ("Belly",), "Door": ("Trim", "Porch inside", "Shell", "Sheet"), "Drawer": ("Porch inside",), "Bunk": ("Cabin inside",), "Roof": ("Trim", "Shell", "Sheet", "Cabin inside"), "Stick": ("Helm inside",), "Throttle": ("Helm inside",)}
def kin(a, b):
    p, q = M.BODIES[a]["parent"], M.BODIES[b]["parent"]; tail = lambda n: n.split(" ", 1)[-1]
    return a == q or b == p or p and p == q or a.split()[0] in ("Leg", "Foot", "Strut", "Rod") and b.split()[0] in ("Leg", "Foot", "Strut", "Rod") and tail(a) == tail(b)


def moves(D):
    """Sends each channel along its run, from every state the holds allow, and looks what its bodies run into."""
    trees = {}
    def tree(b, m):
        k = b, tuple(round(c, 5) for r in m for c in r)
        if k not in trees: trees[k] = [(n, BVHTree.FromPolygons((q := T4(m, P)).tolist(), T.tolist()), q.min(0), q.max(0)) for n, P, T in D.get(b, [])]; [FACES.__setitem__(id(r[1]), T4(m, P)[T].mean(1)) for r, (n, P, T) in zip(trees[k], D.get(b, []))]
        return trees[k]
    bad = {}; count = 0
    def touching(st, near):
        m = M.solve(st); hits = set()
        for a in near:
            if a not in D: continue
            for b in ["", *D]:
                if b == a or b in near and b < a or b and kin(a, b): continue
                for x, tx, l0, h0 in tree(a, m[a]):
                    for y, ty, l1, h1 in tree(b, m[b] if b else Matrix()):
                        if (l0 > h1).any() or (l1 > h0).any() or not b and y.startswith(FIT.get(a.split()[0], ())): continue
                        if (o := tx.overlap(ty)):
                            hits.add((f"{a} ({x})", f"{b or 'hull'} ({y})")); WHERE[f"{a} ({x})", f"{b or 'hull'} ({y})"] = crossing(tx, o)
        return hits
    for c, q in M.CHANNELS.items():
        if c.startswith(("fans", "tilt", "stick", "throttle")): continue
        near = {b for b, r in M.BODIES.items() if any(j["channel"] == c for j in r["joints"])}
        for _ in range(4): near |= {b for b, r in M.BODIES.items() if r["parent"] in near}
        for state in (("drawn", "parked") if c.startswith(("leg", "steps", "door", "engine")) else ("drawn",)):
            st = dict(M.STATES[state]); rest = touching(st, near)
            for v in np.linspace(q["min"], q["max"], 17):
                st[c] = v; count += 1
                for h in touching(st, near) - rest: bad.setdefault(h, []).append(round(float(v), 2))
            for k in [k for k in trees if k[0]]: del trees[k]
    say(not bad, f"nothing runs into anything on its way, {count} poses", "".join(f"\n     {a} and {b} near {WHERE[a, b]}: {c}" for (a, b), c in bad.items()))


def yokes(res, plan):
    """Every outboard bearing must carry its engine on the actual axis, with an open path for intake and exhaust."""
    def covered(p):
        hit = np.zeros(len(p), dtype=bool)
        for box in plan["sweep"]:
            center, size = (np.array([box[key][a] for a in "xzy"]) for key in ("center", "size"))
            hit |= np.all(np.abs(p - center) <= size / 2 + .00001, axis=1)
        return hit

    # Beside the stair, below the forward shoulder and beyond the lower root.
    free = np.array([(2.05, 0, .2), (2.05, 1.5, .75), (1.65, 3.31, -.2)])
    say(not covered(free).any(), "clear sweep beside steps and forward roots")
    for level in ("Swift", "SwiftNear", "SwiftMid"):
        parts = seams.read(res / f"{level}.bytes")
        frame = seams.Ship(parts, only=lambda q: q["path"] == "Swift/Belly")
        # Only the yokes reach farther out than the pods. Weld the shade splits before
        # following those pieces back to the pressure shell, clear of the inner lining.
        points, index = np.unique(frame.P, axis=0, return_inverse=True)
        tri = index.ravel()[frame.I]
        islands = seams.merge(tri.ravel(), np.roll(tri, 1, 1).ravel(), len(points))
        arms = np.isin(islands[tri[:, 0]], islands[np.abs(points[:, 0]) > W.POD["x"] + W.POD["r"]])
        # An edge can bridge two boxes even when both ends are covered.
        edges = tri[arms]
        pairs = np.unique(np.sort(np.stack((edges, np.roll(edges, 1, 1)), axis=-1).reshape(-1, 2)), axis=0)
        a, b = points[pairs.T]
        probes = np.concatenate([a + (b - a) * t for t in np.linspace(0, 1, 9)])
        missed = probes[~covered(probes)]
        say(not len(missed), level + " yoke edges within flight boxes", missed[:1].tolist())
        contacts = set()
        for i, j in frame.tree.overlap(seams.Ship(parts, only=lambda q: q["path"] in ("Swift/Shell", "Swift/Sheet")).tree):
            if arms[i]:
                x, y, z = points[tri[i]].mean(0)
                contacts.add((x > 0, y > 0, z + G > W.ARCH["z"]))
        cabin = seams.Ship(parts, only=lambda q: q["path"].endswith(" inside"))
        say(len(contacts) == 8, level + " upper and lower supports meet the shell at all four pods")
        say(not any(arms[i] for i, j in frame.tree.overlap(cabin.tree)), level + " no yoke inside the lining")
        for n in M.ENGINES:
            side = 1 if n.endswith("starboard") else -1
            x = V((side, 0, 0))
            p = V(M.BODIES["Engine " + n]["joints"][0]["pivot"]) - V((0, 0, G))
            rotor = seams.Ship(parts, only=lambda q: q["parent"] == "Engine " + n)
            at = p + x * (W.POD["r"] + .4)
            hub = frame.tree.ray_cast(at + V((0, 0, .102)), -x, .4)[0]
            pin = rotor.tree.ray_cast(at, -x, .4)[0]
            say(hub is not None and pin is not None and abs(hub.x - pin.x) < .04, level + " outboard bearing and pin " + n)
            channel = M.CHANNELS["engine " + n]
            blocked = set()
            for angle in np.linspace(channel["min"], channel["max"], 24):
                axis = Matrix.Rotation(np.radians(angle), 3, "X") @ V((0, 1, 0))
                for a in np.linspace(0, 2*np.pi, 32, endpoint=False):
                    edge = p + (x * np.cos(a) + x.cross(axis) * np.sin(a)) * (W.POD["r"] * .66)
                    for sign in (1, -1):
                        d = sign * axis
                        if frame.tree.ray_cast(edge + d * .50, d, .75)[0] is not None: blocked.add(float(angle))
            say(not blocked, level + " clear intake and jet " + n, sorted(blocked))


def legs(D):
    """How high she has to be before a leg may swing, and whether the feet pass the steps and the engines."""
    # The castings are files of the belly, where a leg may hang. So ask the drawing itself whether its way through them is clear
    dg = W.bpy.context.evaluated_depsgraph_get(); nodes = [BVHTree.FromObject(o, dg) for o in W.bpy.data.objects if o.type == "MESH" and o.name.startswith("Leg nodes")]
    say(len(nodes) > 0, "leg nodes are drawn")
    for n in M.ENGINES:
        hit = {}
        for v in np.linspace(M.CHANNELS["leg " + n]["min"], M.CHANNELS["leg " + n]["max"], 41):
            m = M.solve(dict(M.STATES["drawn"], **{"leg " + n: v}))
            for w in ("Leg", "Foot", "Strut", "Rod"):
                for what, P, T in D.get(f"{w} {n}", []):
                    for node in nodes:
                        q = T4(m[f"{w} {n}"], P); o = BVHTree.FromPolygons(q.tolist(), T.tolist()).overlap(node)
                        if o: hit.setdefault(f"{w} ({what})", []).append((round(float(v)), tuple(q[T[o[0][0]]].mean(0).round(2).tolist())))
        say(not hit, f"leg {n} swings clear of its node", str({k: (len(v), v[0], v[-1]) for k, v in hit.items()} or ""))
        ch = M.CHANNELS["leg " + n]; low = 9; flat = 0
        for v in np.linspace(0, ch["max"], 61):
            st = dict(M.STATES["drawn"]); st["leg " + n] = v; m = M.solve(st); z = min(T4(m[f"{w} {n}"], P)[:, 2].min() for w in ("Leg", "Foot") for _, P, _ in D[f"{w} {n}"]); low = min(low, z); foot = m["Foot " + n]; flat = max(flat, abs(foot[0][2]), abs(foot[1][2]))
        print(f"     leg {n}: {ch['max']:.1f} degrees, its foot dips {-low:.2f} m below the ground she stands on, so she lifts that far first. The sole stays level within {flat:.4f}")
        st = dict(M.STATES["flight"]); m = M.solve(st); z = np.concatenate([T4(m["Foot " + n], P) for _, P, _ in D["Foot " + n]])[:, 2].min(); print(f"     drawn in, its sole lies at {z:.3f}")
        worst = 0
        for v in np.linspace(ch["min"], ch["max"], 101):                                 # the rod has to end where the leg has its pin
            st = dict(M.STATES["drawn"]); st["leg " + n] = v; m = M.solve(st); leg = next(l for l in W.LEGS if f"{l[1]} {'starboard' if l[0] > 0 else 'port'}" == n); P, F, Q, _ = W.leg_at(leg, 0); k = P.lerp(F, .52); worst = max(worst, ((m["Leg " + n] @ k) - (m["Rod " + n] @ k)).length)
        say(worst < .004, f"rod and leg {n} stay together", f"within {worst * 1000:.1f} mm")


def walk(plan):
    """A pilot of 0.28 m radius and 1.80 m height floods the ship from where he wakes, with doors open, over steps of 0.36 m."""
    R, H, STEP, S_ = .28, 1.80, .05, .36; m = M.solve(dict(M.STATES["parked"], door=1, **{"door helm": 1, "door cabin": 1, "door washroom": 1})); lo = np.array((-2.6, -4.6, -.2)); n = np.array((112, 188, 96)); full = np.zeros(n, bool); X = [lo[i] + (np.arange(n[i]) + .5) * STEP for i in range(3)]; A, B, C = np.meshgrid(*X, indexing="ij"); C2 = np.stack([A, B, C], -1); guard = 0
    swap = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, G), (0, 0, 0, 1)))
    from mathutils import Quaternion
    for s in plan["colliders"]:
        c = V([s["center"][k] for k in "xyz"]); r = s["rotation"]; Q = Quaternion((r["w"], r["x"], r["y"], r["z"])).to_matrix().to_4x4(); T = (m[s["body"]] if s["body"] else Matrix()) @ swap @ Matrix.Translation(c) @ Q; I = np.array(T.inverted()); q = C2 @ I[:3, :3].T + I[:3, 3]; z = s["size"]
        if s["shape"] == "box": full |= (np.abs(q[..., 0]) < z["x"] / 2 + 1e-3) & (np.abs(q[..., 1]) < z["y"] / 2 + 1e-3) & (np.abs(q[..., 2]) < z["z"] / 2 + 1e-3)
        else: h = max(0, z["y"] / 2 - z["x"]); d = q.copy(); d[..., 1] -= np.clip(d[..., 1], -h, h); full |= (d ** 2).sum(-1) < z["x"] ** 2
    full[:, :, X[2] < 0] = True; k = int(R / STEP); disc = [(i, j) for i in range(-k - 1, k + 2) for j in range(-k - 1, k + 2) if np.hypot(i, j) * STEP <= R - .02]; wide = np.zeros_like(full)
    for i, j in disc: wide |= np.roll(np.roll(full, i, 0), j, 1)
    tall = int(H / STEP); run = np.zeros(n, int); acc = np.zeros(n[:2], int)
    for z in range(n[2] - 1, -1, -1): acc = np.where(wide[:, :, z], 0, acc + 1); run[:, :, z] = acc
    # Feet stand on what lies under their middle, or up to a step higher where their rim stands on it
    stand = (run >= tall); start = tuple(((np.array((plan["spawn"]["x"], plan["spawn"]["z"], G + .06)) - lo) / STEP).astype(int)); seen = {start}; q = deque([start]); up = int(S_ / STEP)
    def drop(i, j, z):
        while z > 0 and not wide[i, j, z - 1]: z -= 1
        return z
    start = (start[0], start[1], drop(*start)); seen = {start}; q = deque([start]); low = 9
    while q:
        i, j, z = q.popleft()
        for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            p = i + a, j + b
            if not (0 <= p[0] < n[0] and 0 <= p[1] < n[1]): continue
            for t in range(z, min(z + up + 1, n[2])):
                if stand[p[0], p[1], t]:
                    f = p[0], p[1], drop(p[0], p[1], t)
                    if f not in seen: seen.add(f); q.append(f)
                    break
    P = np.array([(X[0][i], X[1][j], X[2][z] - STEP / 2) for i, j, z in seen]); inside = (np.abs(P[:, 0]) < 1.6) & (P[:, 1] > -3.8) & (P[:, 1] < 3.4) & (P[:, 2] > .3)
    for name, x, y, z in (("helm", 0, 2.6, G), ("beside the pilot's seat", 0, 2.05, G), ("cabin", 0, -2.6, G), ("washroom", .95, -1.6, G), ("place for the drill", .85, -3.2, G), ("ground beside the steps", 2.5, 1.5, 0)):
        d = np.hypot(P[:, 0] - x, P[:, 1] - y) + 3 * np.abs(P[:, 2] - z); say(d.min() < .30, f"he reaches the {name}", f"{d.min():.2f} m")
    deep = P[inside & (P[:, 2] < G - .12) & (np.abs(P[:, 0]) < 1.5)]; under = deep[deep[:, 2] > .15]; say(not len(under), "no hole to fall into inside her", [tuple(q.round(2).tolist()) for q in under[:6]] or "")
    top = P[P[:, 2] > 1.3]; print(f"     {len(P)} places to stand, {len(top)} of them higher than her floor", [tuple(q.round(2).tolist()) for q in top[:4]])


OPENINGS = []


def jamb(res):
    """Look along the upper boarding door jamb from the porch towards the helm."""
    eye = V((1.13, -.88, 1.79))
    for level in ("Swift", "SwiftNear", "SwiftMid"):
        parts = seams.read(res / f"{level}.bytes")
        mesh = seams.Ship(parts)
        gaps = 0
        for x in np.linspace(1.61, 1.85, 121):
            for z in np.linspace(1.74, 2.02, 141):
                ray = V((x, 1.15, z)) - eye
                face = mesh.tree.ray_cast(eye, ray.normalized())[2]
                if face is None or parts[mesh.who[face]]["path"] in ("Swift/Shell", "Swift/Sheet"): gaps += 1
        say(not gaps, level + " jamb screens the outer skin", f"{gaps} exposed lines")


def bell(res):
    """From the exhaust axis every radial ray must hit the liner before the support frame."""
    for level in ("Swift", "SwiftNear", "SwiftMid"):
        shell = [q for q in seams.read(res / f"{level}.bytes") if q["path"] in ("Swift/Bell", "Swift/Shell", "Swift/Sheet")]
        mesh = seams.Ship(shell)
        b = W.BELL
        axis = V((0, b["y"], b["z"] - G))
        hit = mesh.tree.ray_cast(axis - V((0, 1, 0)), V((0, 1, 0)))
        say(hit[0] is not None and hit[3] > 1.08, level + " throat continues through the stern plate", str(hit[3]))
        walls = set()
        for y in np.linspace(.12, .44, 65):
            at = axis - V((0, y, 0))
            for a in np.linspace(0, 2*np.pi, 180, endpoint=False):
                face = mesh.tree.ray_cast(at, V((np.cos(a), 0, np.sin(a))), b["r"])[2]
                walls.add(shell[mesh.who[face]]["finish"].split("/")[-1].strip() if face is not None else "gap")
        say(walls == {"Thermal oxide"}, level + " bell bore clear of supports", str(sorted(walls)))


def aft(res):
    """Check the aft enclosure from the rolled top down to the rising deck."""
    for level in ("Swift", "SwiftNear", "SwiftMid"):
        cabin = seams.Ship(seams.read(res / (level + ".bytes")), only=lambda q: q["path"] == "Swift/Cabin inside")
        gaps = []
        for y in np.linspace(W.STERN[1] + .015, W.WET["wall"][0] - .015, 72):
            top = cabin.tree.ray_cast(V((W.ARCH["x"] + .10, y, 1)), V((0, 0, -1)))[0]
            if top is None or abs(top.z + G - W.BUNK["z"]) > .008: gaps.append(("cap", round(float(y), 3)))
            for z in (.012, .25, .55):
                side = cabin.tree.ray_cast(V((0, y, z)), V((1, 0, 0)))[0]
                limit = min(W.AFT_CASE + .015, W.hull.half(y, G + z, W.SKIN) - .008)
                if side is None or side.x > limit: gaps.append(("side", round(float(y), 3), z))
        say(not gaps, level + " covers the aft drive down to the deck", f"{len(gaps)} gaps {gaps[:2]}")


def flicker(D):
    """Two faces in one plane fight for every pixel. The hull shader draws both sides, so one that looks the other way counts too."""
    OPENINGS[:] = [*W.OPEN, *(w[0] for w in W.wells())]; m = M.solve(M.STATES["drawn"]); P, who = [], []
    for b, rows in D.items():
        for n, p, t in rows: P.append(T4(m[b] if b else Matrix(), p)[t]); who += [f"{b or 'hull'} ({n})"] * len(t)
    P = np.concatenate(P); n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); area = np.linalg.norm(n, axis=1); n /= np.maximum(area[:, None], 1e-12); tree = BVHTree.FromPolygons(P.reshape(-1, 3).tolist(), np.arange(len(P) * 3).reshape(-1, 3).tolist()); g = np.random.default_rng(5); bad = {}
    for i in g.choice(len(P), 200000, p=area / area.sum()):
        u, v = g.random(2); u, v = (1 - u, 1 - v) if u + v > 1 else (u, v); q = P[i, 0] + (P[i, 1] - P[i, 0]) * u + (P[i, 2] - P[i, 0]) * v; at, d, left = V(q + n[i] * .0004), V(-n[i]), .0008
        if all(tree.ray_cast(V(q + n[i] * .002), V(w).normalized(), .25)[0] for w in [n[i], *(n[i] + g.normal(size=(6, 3)) * .7)]): continue                  # covered, nobody sees it
        depth = float(W.hull.inside(*[np.array([c]) for c in q])[0])
        if .004 < depth < W.SKIN - .01 and max(float(np.asarray(f(*[np.array([c]) for c in q])).ravel()[0]) for f in OPENINGS) < 0: continue          # inside the wall of the hull
        hit, up, _, _ = tree.ray_cast(V(q + n[i] * .002), V(n[i]))
        if up and up.dot(V(n[i])) > 0: continue                                                         # under a box that stands on it
        for _ in range(4):
            h, _, j, l = tree.ray_cast(at, d, left)
            if h is None: break
            alignment = n[j] @ n[i]
            if who[j] != who[i] and n[i][2] > -.9 and abs(alignment) > .999 and not (alignment < 0 and n[i][2] > .9):
                if alignment < 0:
                    # At a butt joint the next board's entry can tie the covering board's exit.
                    # Check both faces at the hit, even beyond the short visibility rays.
                    if hit is not None and any(who[k] == who[j] and normal.dot(V(n[i])) > 0
                                               for _, normal, k, _ in tree.find_nearest_range(hit, .0001)): break
                bad.setdefault(tuple(sorted((who[i], who[j]))), []).append(tuple(round(float(c), 2) for c in q))
                break
            at = h + d * 1e-5; left -= l + 1e-5
    bad = {k: v for k, v in bad.items() if len(v) > 4}; say(not bad, "no two paints lie in one plane, asked at 200000 places", "".join(f"\n     {a} and {b}: {len(v)} at {v[0]}, {v[-1]}" for (a, b), v in sorted(bad.items(), key=lambda q_: -len(q_[1]))[:25]))


def seals(D, plan):
    """Trace both contact faces round each pressure door, including the sill and corners."""
    def tree(p, t): return BVHTree.FromPolygons(p.tolist(), t.tolist(), all_triangles=True)
    rubber = [tree(p, t) for n, p, t in D[""] if n.endswith("Swift cabin grips")]
    for opening in plan["openings"]:
        if not opening["roomA"] or not opening["roomB"]: continue
        n = opening["body"]
        joints = next(b["joints"] for b in plan["motion"] if b["name"] == n)
        if len(joints) != 2:
            say(False, n + " has a seating stroke and a lateral stroke")
            continue
        slide, release = joints
        normal = V(tuple(release["axis"][k] for k in "xzy"))
        along = "z" if abs(normal.x) > .5 else "x"
        say(release["b"] <= slide["a"] and release["most"] >= .007 and abs(slide["axis"][along]) > .999,
            n + " clears the seal before sliding")
        leaf = [tree(p, t) for tag, p, t in D[n] if tag.endswith(("Swift cabin doors", "Swift cabin frames"))]          # its boards and the frame round them
        def hit(trees, origin, direction):
            hits = (t.ray_cast(origin, direction, .032)[3] for t in trees)
            return min((h for h in hits if h is not None), default=1.)
        c, size = opening["center"], opening["size"]
        path = W.jamb(c[along], size[along] / 2, G + size["y"], G + .012, W.HOLE["r"])
        samples = []
        for a, b in zip(path, path[1:] + path[:1]):
            count = int(np.linalg.norm(np.subtract(a, b)) / .02) + 1
            for u, z in np.linspace(a, b, count, endpoint=False):
                p = V((c["x"], u, z) if along == "z" else (u, c["z"], z)) - normal * .034
                samples.append(.032 - hit(rubber, p + normal * .032, -normal) - hit(leaf, p, normal))
        say(min(samples) > 0 and max(samples) < .003, n + " seats on its whole gasket",
            f"{len(samples)} samples, {sum(v <= 0 for v in samples)} gaps")


def main():
    a = argparse.ArgumentParser(); a.add_argument("what", nargs="*"); a.add_argument("--res", type=Path, default=HERE.parents[2] / "Assets/Heliopause/Models/Resources"); a = a.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []); W.set_level(.0004); W.build(); M.build(); plan = json.loads((a.res / "SwiftPlan.json").read_text()); D = load(a.res)
    for name, run in (("moves", lambda: moves(D)), ("legs", lambda: legs(D)), ("yokes", lambda: yokes(a.res, plan)), ("walk", lambda: walk(plan)), ("seals", lambda: seals(load(a.res, "Swift"), plan)), ("aft", lambda: aft(a.res)), ("bell", lambda: bell(a.res)), ("jamb", lambda: jamb(a.res)), ("flicker", lambda: flicker(load(a.res, "Swift")))):
        if not a.what or name in a.what: run()
    print("ALL GOOD" if not FAILED else f"{len(FAILED)} FAILED", flush=True)
    if FAILED: raise SystemExit(1)


if __name__ == "__main__":
    main()
