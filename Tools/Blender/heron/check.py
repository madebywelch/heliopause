"""Checks the Heron's moving parts, her rooms and her solids on the drawing itself. From the repository root:

MESHOPT=... blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/heron/check.py -- [loose bearings orders ranges walk stand flicker fit]
"""
from math import hypot
from pathlib import Path
import random
import sys

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "parts")]; sys.path.append(str(HERE.parent / "dray")); sys.dont_write_bytecode = True
import numpy as np
from mathutils import Matrix, Vector as V
from mathutils.bvhtree import BVHTree
import export, motion as M, rooms as R, slim, solids as S
from size import *

A = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []; ONLY = [a for a in A if "=" not in a] or ["loose", "bearings", "orders", "ranges", "walk", "stand", "flicker", "fit"]; FAILED = []
D, SOUP, CACHE = {}, [], {}


def say(ok, text, *more):
    print("PASS" if ok else "FAIL", text, *more, flush=True); ok or FAILED.append(text)


def drawn():
    _, all_ = export.pieces(0); M.rooms(R.BODIES); M.finish(); S.build(R.BLOCKS); SOUP.extend(all_); by = {}
    for name, body, paint, P, N, inner in all_: by.setdefault((body, "Room" if inner and not body else name), []).append(P)
    for (body, name), P in by.items(): v, t = slim.welded(np.concatenate(P), 6); D.setdefault(body, []).append((name, v, t))


def T4(m, P): return P @ np.array(m)[:3, :3].T + np.array(m)[:3, 3]


def moved(b, m):
    k = b, tuple(round(c, 6) for r in m for c in r)
    if k not in CACHE: CACHE[k] = [(n, BVHTree.FromPolygons((q := T4(m, P)).tolist(), T.tolist()), q.min(0), q.max(0)) for n, P, T in D[b]]
    return CACHE[k]


# What is meant to touch: a body and what it runs in, hangs on or grips
def kin(a, b):
    """A body touches what carries it, and its brothers on one post or beam."""
    p, q = M.BODIES.get(a, {}).get("parent", ""), M.BODIES.get(b, {}).get("parent", "")
    return a == q or b == p or frozenset((a.rstrip(" 0123456789"), b.rstrip(" 0123456789"))) in TOUCH


TOUCH = {frozenset(q) for q in [("Frame end aft", "Lifting frame"), ("Frame end fore", "Lifting frame"), ("Frame beam", "Frame end aft"), ("Frame beam", "Frame end fore"), ("Frame beam", "Corner"), ("Frame beam", "Carriage"), ("Frame beam", "Frame beam"), ("Carriage", "Frame end aft"), ("Carriage", "Frame end fore"), ("Carriage", "Lifting frame"),
         ("Corner", "Frame end aft"), ("Corner", "Frame end fore"), ("Corner", "Lifting frame"), ("Pin", "Corner"), ("Hoist block", "Lifting frame"), ("Handrail", "Handrail end"), ("Handrail", "Post"), ("Handrail end", "Post"), ("Drop", "Drop lid"), ("Jaw", "Cross slide"), ("Trolley", "Cross slide")]}


def touching(values, near=None):
    m = M.solve(values); hits = {}; names = [b for b in D if b in M.BODIES or not b]
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            if near is not None and a not in near and b not in near or a and b and kin(a, b): continue
            for x, tx, l0, h0 in moved(a, m.get(a, Matrix())):
                for y, ty, l1, h1 in moved(b, m.get(b, Matrix())):
                    if (l0 > h1).any() or (l1 > h0).any(): continue
                    k = b if not a else a if not b else ""
                    if k and (y if not a else x) and (x if not a else y) in FIT.get(k.rstrip(" 0123456789"), ()): continue
                    if tx.overlap(ty): hits[f"{a or 'Hull'}/{x} and {b or 'Hull'}/{y}"] = 1
    return hits


# Parts of the hull that a body is fitted to: the rod in its sleeve, the engine on its mount, the trolley on its rails
FIT = {**{n: ("Leg sleeves", "Mount", *(f"Arm {i}" for i in range(1, 5))) for n in LEGS}, "Engine": ("Mount",), "Trolley": ("Spine frames",), "Gangway": ("Sill",), "Lock door": ("Room",), "Store door": ("Room",), "Pilot seat": ("Room",), "Crane seat": ("Room",), "Leg lever": ("Room",), "Crane leg lever": ("Room",), "Land": ("Room",), "Take": ("Room",), "Set down": ("Room",), "Drop": ("Room",), "Drop lid": ("Room",)}
SKIP = ("tilt", "bell", "fans", "take", "set down", "land", "drop", "leg lever", "crane leg lever")


def reach(c):
    near = {b for b, q in M.BODIES.items() if any(j["channel"] == c for j in q["joints"])}
    for _ in range(6): near |= {b for b, q in M.BODIES.items() if q["parent"] in near}
    return near


def forget():
    for b in [k for k in CACHE if k[0]]: del CACHE[b]


def refusal(st, c, to): return next((o for (hc, a, b), (o, lo, hi) in M.HOLDS if hc == c and a <= to <= b and not M.holds((lo, hi), st[o])), None)


def go(st, c, to, was, bad, tale, most=24):
    near = reach(c); a = st[c]; n = max(2, min(most, int(abs(to - a) / (M.CHANNELS[c]["max"] - M.CHANNELS[c]["min"]) * most) + 1))
    for f in np.linspace(0, 1, n + 1)[1:]:
        st[c] = a + (to - a) * f
        for q in touching(st, near):
            if q not in was: bad.setdefault(q, []).append(f"{tale}: {c} from {a:.2f} at {st[c]:.2f}")
    forget()


def orders():
    """Runs the orders as ChannelRig.Tick does and looks for contact on the way, not only at the ends."""
    rest = touching(M.STATES["parked"]); print("     parked, before anything moves:", list(rest) or "no contact")
    starts = {"take": "parked", "lock": "finding", "stow": "finding", "let go": "finding", "leave": "parked", "board": "flight", "rise": "kneeling"}
    for name, steps in M.ORDERS.items():
        st = dict(M.STATES[starts[name]]); bad, n, t = {}, 0, 0.0
        if name == "let go":
            # Releasing from the normal finding pose would test pins that were already open.
            for lock in M.ORDERS["lock"]: st.update(lock)
        for k, step in enumerate(steps):
            for c, to in step.items():
                if refusal(st, c, to): say(False, f"order {name} step {k + 1} sends {c} to {to} while {refusal(st, c, to)} is {st[refusal(st, c, to)]}")
            was = dict(st); long = max((abs(to - was[c]) / M.CHANNELS[c]["speed"] for c, to in step.items()), default=0); t += long; near = set().union(*(reach(c) for c in step))
            for f in np.linspace(0, 1, 9)[1:]:
                for c, to in step.items(): d = to - was[c]; st[c] = was[c] + np.sign(d) * min(abs(d), M.CHANNELS[c]["speed"] * long * f)
                n += 1
                for q in touching(st, near):
                    if q not in rest: bad.setdefault(q, f"step {k + 1} at {f:.2f}")
            forget()
        say(not bad, f"order {name}: {len(steps)} step{'s' if len(steps) != 1 else ''}, {n} poses, {t:.0f} s, no contact", bad or "")


def ranges():
    """Sends every channel to both ends and to the middle, from every state, whenever the holds let it. Then plays with them at random, as somebody with a hand on every switch does. Nothing may touch on the way."""
    names = [n for n in M.CHANNELS if not n.startswith(SKIP)]; rnd = random.Random(3); bad, sent, refused = {}, 0, 0
    for state in M.STATES:
        was = touching(M.STATES[state])
        if was: print("    ", state, "touches at rest:", list(was)[:12])
        for c in [n for n in M.CHANNELS if not n.startswith(("fans", "take", "set down", "land"))]:
            lo, hi = M.CHANNELS[c]["min"], M.CHANNELS[c]["max"]
            for to in (lo, (lo + hi) / 2, hi):
                st = dict(M.STATES[state]); why = refusal(st, c, to)
                if why or to == st[c]: refused += bool(why); continue
                sent += 1; go(st, c, to, was, bad, state)
    say(not bad, f"every channel to both ends and the middle from {len(M.STATES)} states: {sent} sent, {refused} refused, nothing touches", {k: (len(v), v[0]) for k, v in bad.items()} or ""); bad.clear(); sent = refused = 0
    for g in range(12):
        state = list(M.STATES)[g % len(M.STATES)]; st = dict(M.STATES[state]); was = touching(st); past = [state]
        for _ in range(60):
            c = rnd.choice(names); q = M.CHANNELS[c]; to = rnd.choice((q["min"], q["max"], rnd.uniform(q["min"], q["max"]), min(q["max"], q["min"] + 1.0)))
            if refusal(st, c, to): refused += 1; continue
            sent += 1; before = len(bad); old = st[c]; go(st, c, to, was, bad, f"game {g + 1} after {', '.join(past[-5:])}", 16); past.append(f"{c}={to:.2f}")
            if len(bad) > before: st[c] = old; past.pop()                                # as if somebody had set it back
    say(not bad, f"12 games at random, {sent} sent, {refused} refused, nothing touches", {k: (len(v), v[0]) for k, v in bad.items()} or "")


RAD, TALL, STEP = .307, 1.782, .25                                                         # the pilot's capsule with its skin, and the highest step it takes


def capsule_mesh(s, seg=20):
    r, l, _ = s["size"]; h = max(0, l / 2 - r); P, T = [], []
    ring = [(r * np.cos(a), h + r * np.sin(a)) for a in np.linspace(np.pi / 2, 0, 5)] + [(r * np.cos(a), -h + r * np.sin(a)) for a in np.linspace(0, -np.pi / 2, 5)]
    for q, z in ring: P += [(q * np.cos(t), q * np.sin(t), z) for t in np.linspace(0, 2 * np.pi, seg, endpoint=False)]
    for i in range(len(ring) - 1): T += [(i * seg + k, i * seg + (k + 1) % seg, (i + 1) * seg + (k + 1) % seg) for k in range(seg)] + [(i * seg + k, (i + 1) * seg + (k + 1) % seg, (i + 1) * seg + k) for k in range(seg)]
    return np.array(P), np.array(T)


def walls(values):
    m = M.solve(values); out = []
    for s in S.SOLIDS:
        if s["shape"] == "box": h = np.array(s["size"]) / 2; P = np.array([(x, y, z) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]) * h; T = np.array([(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)])
        else: P, T = capsule_mesh(s)
        P = T4(m.get(s["body"], Matrix()) @ Matrix.Translation(s["center"]) @ Matrix.Rotation(np.radians(s["turn"][0]), 4, V(s["turn"][1])), P); out.append((s["name"], BVHTree.FromPolygons(P.tolist(), T.tolist()), P.min(0), P.max(0)))
    return out


def floor(solid, x, y, z, up=STEP + .02, down=.6):
    best = None
    for n, t, l, h in solid:
        if l[0] <= x <= h[0] and l[1] <= y <= h[1]:
            q = t.ray_cast(V((x, y, z + up)), V((0, 0, -1)), up + down)[0]
            if q and (best is None or q.z > best): best = q.z
    return best


def clear(solid, p, rad=RAD, low=None, tall=TALL, skip=()):
    """Least distance from the body of somebody whose feet are at p, and to what."""
    x, y, z = p; least, who = 9, None; low = STEP + rad if low is None else low; b0, b1 = np.array((x - rad, y - rad, z + low - rad)), np.array((x + rad, y + rad, z + tall))
    for n, t, l, h in solid:
        if (l > b1).any() or (h < b0).any() or n.startswith(skip) and skip: continue
        for q in np.arange(low, tall - rad + .01, .10):
            d = t.find_nearest(V((x, y, z + q)), rad)
            if d[0] and d[3] < least: least, who = d[3], n
    return least, who


GROUND = -LEG["kneel"]                                                                     # where level ground lies in her frame while she kneels
def ramp(l): a = radians(M.KNEEL); return STAIR["x"] + l * cos(a), STAIR["z"] - l * sin(a)
ROUTES = {"gangway to the lock, kneeling": ([(5.4, 9.70), (4.4, 9.70), (3.0, 9.70), (2.0, 9.70), (1.10, 9.72)], GROUND), "lock to the aisle": ([(1.10, 9.72), (1.05, 9.72), (-.10, 9.70), (-.33, 9.70)], CAB["floor"]), "aisle to the pilot's seat": ([(-.33, 9.70), (-.30, 10.30)], CAB["floor"]), "aisle to the crane seat": ([(-.33, 9.70), (-.28, 8.60), (-.13, 7.85)], CAB["floor"]),
          "aisle to the store": ([(-.13, 7.85), (.52, 7.83), (.95, 7.85), (.95, 8.20)], CAB["floor"]), "along the bench": ([(-.60, 8.45), (-.66, 9.4), (-.60, 10.3)], CAB["floor"])}


def walk():
    st = dict(M.STATES["kneeling"], **{"door": 1, "lock door": 1, "store door": 1}); solid = walls(st); m = M.solve(st); seen = [(b + "/" + n, t, l, h) for b in D for n, t, l, h in moved(b, m.get(b, Matrix()))]
    for name, (way, z) in ROUTES.items():
        worst, sight, rise, miss = (9, None, None), (9, None, None), 0, 0
        for a, b in zip(way, way[1:]):
            n = max(2, int(hypot(b[0] - a[0], b[1] - a[1]) / .05))
            for i in range(n + 1):
                x, y = a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n; f = floor(solid, x, y, z)
                if name.startswith("gangway") and (f is None or f < GROUND) and z < GROUND + .3: f = GROUND
                if f is None: miss += 1; continue
                rise = max(rise, f - z); z = f; at = (round(x, 2), round(y, 2), round(z, 2)); d, who = clear(solid, (x, y, z)); worst = min(worst, (d, who, at), key=lambda q: q[0]); d, who = clear(seen, (x, y, z), low=.52); sight = min(sight, (d, who, at), key=lambda q: q[0])
        ok = worst[0] >= RAD - .004 and not miss and rise <= STEP; say(ok, f"way on foot, {name}: solids {min(worst[0], RAD):.3f}, what is drawn {min(sight[0], RAD):.3f}, highest step {rise:.2f}", "" if ok else (worst, "no floor", miss), "" if sight[0] > .29 else sight)


def stand():
    """Everywhere a suit can stand in her rooms: does its body go through anything drawn?"""
    st = dict(M.STATES["parked"], **{"lock door": 1, "store door": 1}); solid = walls(st); m = M.solve(st); seen = [(b + "/" + n, t, l, h) for b in D for n, t, l, h in moved(b, m.get(b, Matrix()))]; d = .10; done, inside, stopped = {}, {}, {}; todo = [(-3, 97, CAB["floor"])]
    while todo:
        i, j, z = todo.pop(); x, y = i * d, j * d
        if (i, j) in done or not (-2 <= x <= 2 and 5.5 <= y <= 13): continue
        f = floor(solid, x, y, z)
        if f is None or f > z + STEP or f < z - .45: continue
        c, who = clear(solid, (x, y, f))
        if c < RAD - .004: stopped[(i, j)] = (f, who); continue
        done[(i, j)] = f; q, what = clear(seen, (x, y, f), rad=.27, low=STEP + .28)
        if q < .20: inside.setdefault(what, []).append((round(x, 2), round(y, 2), round(.27 - q, 2)))
        todo += [(i + a, j + b, f) for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))]
    air = {}
    for (i, j), (f, who) in stopped.items():                                      # stopped by a wall that nobody sees
        if clear(seen, (i * d, j * d, f), rad=.62, low=.35)[0] > .55: air.setdefault(who, []).append((round(i * d, 2), round(j * d, 2)))
    say(not inside and not air, f"{len(done)} places to stand inside, none in a wall, no wall in the air", {k: (len(v), max(v, key=lambda q: q[2])) for k, v in inside.items()} or "", {k: (len(v), v[0]) for k, v in air.items()} or "")
    b = [(x, y) for x in (-.29,) for y in (7.8,)]; hx0, hx1, hy0, hy1 = BUNK["hatch"]
    tree = [t for t in seen]; ray = lambda p, v: min((q[3] for _, t, *_ in tree for q in [t.ray_cast(V(p), V(v), 9)] if q[0]), default=9)
    c = ((hx0 + hx1) / 2 + .05, (hy0 + hy1) / 2, 4.93); w, l = ray(c, (1, 0, 0)) + ray(c, (-1, 0, 0)), ray(c, (0, 1, 0)) + ray(c, (0, -1, 0)); say(min(w, l) > .74, f"hatch to the bunk {w:.2f} by {l:.2f} m free beside the ladder"); say(ray((0, 6.0, BUNK["z"] + .20), (0, 0, 1)) > .9, "room to sit up in the bunk")
    e = CAB["aft_eye"]; glass = {"Pane", "Rear pane", "Rear bars", "Door pane", "Porthole"}; hard = [t for n, t, *_ in seen if n.split("/")[1] not in glass and not n.startswith(("Lifting", "Guide", "Hoist", "Corner", "Pin", "Frame", "Carriage", "Jaw", "Cross", "Trolley"))]
    for dz in (0, 3, 6):
        P = [(x, LOAD_Y + 3.0, HOIST["roof"] - dz) for x in np.linspace(-1.4, 1.4, 9)]; free = sum(not any(t.ray_cast(V(e), (V(p) - V(e)).normalized(), (V(p) - V(e)).length - .05)[0] for t in hard) for p in P); say(free >= 7, f"from the crane seat {free} of 9 points on the near edge of a load {dz} m down are in view")


def loose():
    """Parts that touch nothing. Every reel and box is bolted to something."""
    hits = []; m = M.solve(M.STATES["parked"]); all_ = []
    for b in D:
        for n, P, T in D[b]:
            Q = T4(m.get(b, Matrix()), P); lab = slim.islands(P[T])
            for i in range(lab.max() + 1): t = T[lab == i]; all_.append((b, n, Q[np.unique(t)], t, Q))
    trees = [BVHTree.FromPolygons(Q.tolist(), t.tolist()) for b, n, q, t, Q in all_]; lo = np.array([q.min(0) for _, _, q, _, _ in all_]) - .013; hi = np.array([q.max(0) for _, _, q, _, _ in all_]) + .013; par = list(range(len(all_)))
    def find(a):
        while par[a] != a: par[a] = par[par[a]]; a = par[a]
        return a
    for i in range(len(all_)):
        for j in np.nonzero((lo[i + 1:] < hi[i]).all(1) & (hi[i + 1:] > lo[i]).all(1))[0] + i + 1:
            if find(i) == find(j): continue
            q, r = all_[i][2], all_[j][2]
            if trees[i].overlap(trees[j]) or any(trees[j].find_nearest(V(p), .013)[0] for p in q[:: max(1, len(q) // 3000)]) or any(trees[i].find_nearest(V(p), .013)[0] for p in r[:: max(1, len(r) // 3000)]): par[find(j)] = find(i)
    root = np.array([find(i) for i in range(len(all_))]); u, c = np.unique(root, return_counts=True); main = u[c.argmax()]; bad = {}
    for i, r in enumerate(root):
        if r != main: bad.setdefault((all_[i][0] or "Hull") + "/" + all_[i][1], []).append(tuple(all_[i][2].mean(0).round(2).tolist()))
    say(not bad, f"nothing hangs in the air: {len(all_)} pieces", {k: (len(v), v[0]) for k, v in bad.items()} or "")


def bearings():
    """Check the contacts the collision tests deliberately leave out."""
    from seams import TOUCH as bearing_gap
    s = STAIR
    worst = 0.0
    witness = None

    def contact(body, target, centre, radius):
        nonlocal worst, witness
        rel = pose[target].inverted() @ pose[body]
        # A bearing often touches halfway across a flat face. Its bevel
        # vertices alone can all stand clear even when the faces meet.
        sample = []
        for _, tree, _, _ in moved(body, Matrix()):
            on, _, _, _ = tree.find_nearest(centre, radius)
            if on is not None: sample.append(rel @ on)
        for _, points, _ in D[body]:
            nearby = np.linalg.norm(points - np.array(centre), axis=1) < radius
            sample.extend(rel @ V(p) for p in points[nearby])
        support = moved(target, Matrix())
        gap = min((tree.find_nearest(p)[3] for _, tree, _, _ in support for p in sample), default=float("inf"))
        if gap > worst:
            worst, witness = gap, (body, target, value)

    for value in range(M.up, int(M.steep) + 1):
        pose = M.solve(dict(M.STATES["drawn"], gangway=value))
        pose[""] = Matrix()
        for sign, offset, suffix in RAILS:
            side = V((0, sign, 0))
            for i, distance in enumerate(s["posts"]):
                post = f"Post {i + 1 + offset}"
                pin = V(M.o) + V((distance, 0, 0)) + side * (s["half"] + .036)
                contact(post, "Gangway", pin, .028)
                contact(post, ("Handrail end" if i == 2 else "Handrail") + suffix, pin + V((0, 0, s["rail"])), .032)
            inside = V(M.o) + V((s["rail2"][0], 0, s["rail"])) + side * (s["half"] + .072)
            contact("Handrail end" + suffix, "Handrail" + suffix, inside, .03)
        contact("Gangway", "", V(M.o) + V((0, s["half"], 0)), .07)
    for value in np.linspace(0, M.MORE, 38):
        pose = M.solve(dict(M.STATES["drawn"], gangway=M.steep, **{"gangway end": value}))
        for sign, _, _ in RAILS:
            shoe = V(M.o) + V((s["long"] - .10, sign * (s["half"] - .024), -s["under"]))
            contact("Gangway", "Gangway end", shoe, .07)
    say(worst < bearing_gap, f"gangway pivots and slides stay coupled, largest gap {worst * 1000:.2f} mm", witness)

    rollers = np.concatenate([v for name, v, _ in D["Trolley"] if name == "Rollers"])
    rail = next(tree for name, tree, _, _ in moved("", Matrix()) if name == "Spine frames")
    along = M.CHANNELS["trolley along"]
    for side in (-1, 1):
        for end in (-1, 1):
            for offset in (-.18, .18):
                y = LOAD_Y + end * 1.95 + offset
                rim = rollers[(abs(rollers[:, 1] - y) < .045) & (rollers[:, 0] * side > 1.016) & (rollers[:, 0] * side < 1.08)]
                z = min(rim[:, 2])
                for shift in np.linspace(along["min"], along["max"], 37):
                    origin = V((side * 1.05, y + shift, z + .01))
                    hit = rail.ray_cast(origin, V((0, 0, -1)), .02)[0]
                    if hit is None or not -.0001 < z - hit.z < bearing_gap:
                        say(False, f"trolley wheel {side}, {y:.2f} misses the flange at {shift:.3f} m")
                        break
                else:
                    say(True, f"trolley wheel {side}, {y:.2f} stays on its flange")


def flicker():
    """Two faces in one plane fight for every pixel. The hull shader draws both sides, so one that looks the other way counts too."""
    m = M.solve(M.STATES["parked"]); P, who, paint = [], [], []
    for name, b, f, p, _, inner in SOUP: P.append(T4(m.get(b, Matrix()), p.reshape(-1, 3)).reshape(-1, 3, 3)); who += [(b or "Hull") + "/" + name] * len(p); paint += [f] * len(p)
    P = np.concatenate(P); n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); area = np.linalg.norm(n, axis=1); n /= np.maximum(area[:, None], 1e-12); tree = BVHTree.FromPolygons(P.reshape(-1, 3).tolist(), np.arange(len(P) * 3).reshape(-1, 3).tolist()); g = np.random.default_rng(5); bad = {}
    for i in g.choice(len(P), 260000, p=area / area.sum()):
        u, v = g.random(2); u, v = (1 - u, 1 - v) if u + v > 1 else (u, v); q = P[i, 0] + (P[i, 1] - P[i, 0]) * u + (P[i, 2] - P[i, 0]) * v; at, d, left = V(q + n[i] * .0005), V(-n[i]), .001
        look = [V(n[i])] + [V(w).normalized() for w in n[i] + g.normal(size=(7, 3)) * .7 if w @ n[i] > .2]
        if all(tree.ray_cast(V(q + n[i] * .002), w, .25)[0] for w in look): continue                    # covered, nobody sees it
        up = tree.ray_cast(V(q + n[i] * .002), V(n[i]))[1]
        if up and up.dot(V(n[i])) > 0: continue                                                         # under a box that stands on it
        for _ in range(4):
            h, _, j, l = tree.ray_cast(at, d, left)
            if h is None: break
            if j != i and paint[j] != paint[i] and abs(n[j] @ n[i]) > .999: bad.setdefault(tuple(sorted((f"{who[i]} ({paint[i]})", f"{who[j]} ({paint[j]})"))), []).append(tuple(round(float(c), 2) for c in q)); break
            at = h + d * 1e-5; left -= l + 1e-5
    bad = {k: v for k, v in bad.items() if len(v) > 5}; say(not bad, "no two paints lie in one plane, asked at 260000 places", {f"{a} and {b}": (len(v), v[0]) for (a, b), v in sorted(bad.items(), key=lambda q_: -len(q_[1]))[:25]} or "")


def fit():
    """The boxes for flight and crash against the outline in flight."""
    m = M.solve(M.STATES["hover"]); P = np.vstack([T4(m.get(b, Matrix()), v) for b, q in D.items() if not b.startswith(("Gangway", "Tread", "End", "Post", "Hand", "Hoist", "Lift", "Corner", "Pin", "Guide", "Frame", "Carr", "Jaw", "Cross", "Trol")) for n, v, t in q]); out = np.full(len(P), 9.0)
    for s in S.SWEEP: c, h = np.array(s["center"]), np.array(s["size"]) / 2; out = np.minimum(out, np.linalg.norm(np.maximum(np.abs(P - c) - h, 0), axis=1))
    far = P[np.argmax(out)]; r = max(np.linalg.norm(np.abs(np.array(s["center"])) + np.array(s["size"]) / 2) for s in S.SWEEP); say((out > .25).mean() < .02, f"{len(S.SWEEP)} boxes for flight hold {100 * (out < .02).mean():.1f} percent of the outline, {100 * (out > .25).mean():.2f} percent lie more than 0.25 m outside, farthest {out.max():.2f} m at {far.round(2)}, reach from the origin {r:.2f} m")


drawn()
for f in ONLY: dict(loose=loose, bearings=bearings, orders=orders, ranges=ranges, walk=walk, stand=stand, flicker=flicker, fit=fit)[f]()
print("ALL GOOD" if not FAILED else f"{len(FAILED)} FAILED")
if FAILED: raise RuntimeError("Heron checks failed. " + ", ".join(FAILED))
