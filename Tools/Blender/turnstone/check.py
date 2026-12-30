"""Checks the Turnstone's drawing against its tables and writes what the game compares itself with. From the repository root:

MESHOPT=... blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/turnstone/check.py -- [motion orders ranges walk gaps paths flicker fit] [out=DIR]
"""
import json
from math import hypot
from pathlib import Path
import random
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE)); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector as V
from mathutils.bvhtree import BVHTree
import kit, shell, slim, facts as F, motion as M, solids as S, stance
import export

A = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []; ONLY = [a for a in A if "=" not in a] or ["motion", "orders", "ranges", "walk", "gaps", "paths", "flicker", "fit"]
OUT = Path(next((a[4:] for a in A if a.startswith("out=")), HERE.parents[2] / "Tools/Tests/Turnstone")); FAILED = []
r4 = lambda c: round(float(c), 5) + 0.0


def say(ok, text, *more):
    print("PASS" if ok else "FAIL", text, *more, flush=True); ok or FAILED.append(text)


def solve(values):
    """The same sums as TurnstoneRig.Pose."""
    out = {}
    def one(n):
        if n in out: return out[n]
        b = M.BODIES[n]; m = one(b["parent"]).copy() if b["parent"] else Matrix()
        for j in b["joints"]:
            t = min(1, max(0, (values[j["channel"]] - j["a"]) / (j["b"] - j["a"]))); v = j["least"] + (j["most"] - j["least"]) * t; p, a = V(j["pivot"]), V(j["axis"])
            m = m @ (Matrix.Translation(a * v) if j["kind"] == "slide" else Matrix.Translation(p) @ (Matrix.Rotation(np.radians(v), 4, a) if j["kind"] == "turn" else Matrix.Scale(v, 4, a)) @ Matrix.Translation(-p))
        out[n] = m; return m
    for n in M.BODIES: one(n)
    return out


C = Matrix(((1, 0, 0, 0), (0, 0, 1, -F.F1), (0, 1, 0, 0), (0, 0, 0, 1))); game = lambda m: C @ m @ C.inverted()


def hose(ql):
    """Pins of the drive's hose, from the design."""
    y = F.YW; a = V((-.345, y + .35, ql + 1.29)); e = V((F.HOSE[0], y + .545, F.HOSE[2])); dip = min(a.z, e.z) - .34; Z = V((0, 0, 1))
    return [a, a + V((-.03, .06, -.03)), V((-.39, y + .455, a.z - .14)), V((-.385, y + .465, max(dip + .16, a.z - .5))), V((-.28, y + .47, dip)), V((-.18, y + .48, dip + .15)), e - Z * .09, e]


def poses():
    """stance.py is the drawing. The table has to say the same, and the game is handed what the drawing says."""
    rnd = random.Random(7); poses = [(n, dict(v)) for n, v in M.STATES.items()]
    for i in range(36):
        st = {c: rnd.uniform(q["min"], q["max"]) for c, q in M.CHANNELS.items()}
        if i % 3 == 0: st.update({c: M.CHANNELS[c][rnd.choice(("min", "max"))] for c in st})
        poses.append((f"any {i + 1}", st))
    worst, rows = (0, None), []
    for name, st in poses:
        want, have = stance.solve(M.names(st)), solve(st); bodies = []
        for b in want:
            if b not in have: say(False, "motion.py lacks " + b); continue
            d = max(abs(want[b][i][j] - have[b][i][j]) for i in range(3) for j in range(4)); worst = max(worst, (d, f"{b} in {name}"), key=lambda q: q[0]); g = game(want[b]); bodies.append(dict(name=b, m=[r4(g[i][j]) for i in range(3) for j in range(4)]))
        p = kit.curve(hose(st["drive"]), 8); rows.append(dict(name=name, values=[r4(st[c]) for c in M.CHANNELS], bodies=bodies, hose=[dict(zip("xyz", map(r4, C @ V(q)))) for q in p[::7]]))
    say(worst[0] < 2e-5, f"motion.py moves {len(stance.solve({}))} bodies as stance.py does in {len(poses)} poses, worst {worst[0]:.1e} at {worst[1]}")
    R = F.RAMS; miss = 0
    for t in np.linspace(0, 1, 481):
        m = solve(dict(M.STATES["work"], tower=t))
        for n, k in M.SIDES: e = V((k * R["x"], *R["eye"])); miss = max(miss, (m["Tower"] @ e - m["Ram rod " + n] @ e).length)
    say(miss < .001, f"both rams keep their eye on the pin of the mast, worst {1000 * miss:.2f} mm")
    OUT.mkdir(parents=True, exist_ok=True); (OUT / "poses.json").write_text(json.dumps(dict(poses=rows), separators=(",", ":")))


D, CACHE = {}, {}
def T4(m, P): return (np.c_[P, np.ones(len(P))] @ np.array(m).T)[:, :3]


def drawn(level=0):
    """The ship as solids: {body: [(name, points, triangles)]}"""
    kit.SLACK[0] = export.LEVELS[level][1]; bpy.ops.wm.read_factory_settings(use_empty=True); kit.MAT.clear(); c = export.draw(); dg = bpy.context.evaluated_depsgraph_get(); D.clear(); CACHE.clear()
    for o in c.objects:
        if o.type != "MESH" or not len(o.data.polygons): continue
        P, N, _ = slim.corners(o, dg); v, t = slim.welded(P, 6); D.setdefault(o.parent.name[2:], []).append((o.name.split(".")[0], v, t))


def moved(b, m):
    k = b, tuple(round(c, 6) for r in m for c in r)
    if k not in CACHE: CACHE[k] = [(n, BVHTree.FromPolygons((q := T4(m, P)).tolist(), T.tolist()), q.min(0), q.max(0)) for n, P, T in D[b]]
    return CACHE[k]


# Parts that are meant to touch: gears on racks, balls in sockets, telescopes, hangers, lids on their frames
TOUCH = {frozenset(q) for q in [("Pinions", "Upper rack teeth"), ("Pinions", "Rack teeth"), ("Hatch fore", "Hatch rails"), ("Hatch aft", "Hatch rails"), ("Well stack", "Jaws"), ("Well fittings", "Jaws"), ("Chute", "Chute link 1"), ("Chute", "Chute link 2"), ("Chute link 1", "Chute brackets"), ("Chute link 2", "Chute brackets"), ("Flap skin", "Trims"), ("Flap edge", "Trims"),
        ("Stair", "Stair hinge"), ("Stair small", "Stair hinge"), ("Door skin", "Trims"), ("Door edge", "Trims"), ("Door inside", "Trims"), ("Boom", "Boom middle"), ("Boom middle", "Stern"), ("Boom", "Stern"), ("Bell starboard", "Engine rings"), ("Bell port", "Engine rings"), *[("Lift " + e["name"], "Engine rings") for e in F.LIFT], *[("Rail " + b, "Rungs") for b in ("starboard", "port")],
        *[p for L in F.LEGS for p in ((L["name"] + " piston", L["name"] + " foot"), (L["name"] + " foot", L["name"] + " screws"))], ("Arm starboard", "Arm hand starboard"), ("Arm port", "Arm hand port"),
        ("Well hose", "Riser"), ("Well hose", "Well fittings"), ("Well hose stowed", "Aft bulkhead"), *[q for n in ("starboard", "port") for q in (("Mast ram " + n, "Mast rod " + n), ("Mast ram " + n, "Mast cheek fittings"), ("Mast rod " + n, "Tower fittings"))], ("Tower", "Mast cheek fittings"), ("Tank level 0", "Tank mark 0"), ("Tank level 1", "Tank mark 1"),
        ("Arm masts", "Arm starboard"), ("Arm masts", "Arm port"), ("Spare drill head", "Arm hand port")]}                              # an arm on its bearing, a hand round what stands at its gate


def touching(values, near=None):
    m = solve(values); hits = {}; names = [b for b in D if b in M.BODIES or b in ("Hull", "Well hose" if values["well hose"] >= 1 else "", "Well hose stowed" if values["well hose"] <= 0 else "")]
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            if near and a not in near and b not in near: continue
            for x, tx, l0, h0 in moved(a, m.get(a, Matrix())):
                for y, ty, l1, h1 in moved(b, m.get(b, Matrix())):
                    if (l0 > h1).any() or (l1 > h0).any() or frozenset((x, y)) in TOUCH or "backing" in x + y: continue
                    if tx.overlap(ty): hits[f"{a}/{x} and {b}/{y}"] = 1
    return hits


def orders():
    """Runs the orders as TurnstoneRig.Tick does and looks for contact on the way, not only at the ends."""
    drawn(0); rest = touching(M.STATES["work"]); print("     at work, before anything moves:", list(rest) or "no contact")
    for name, start in (("work", "parked"), ("leave", "work"), ("search", "flight")):
        st = dict(M.STATES[start]); bad, n, t = {}, 0, 0.0
        if name == "leave": st.update({"arm starboard": 55, "arm port": 55, "drive": F.DRIVE["high"], "string": F.DRIVE["high"]})
        for k, step in enumerate(M.ORDERS[name]):
            for c, to in step.items():
                for (hc, a, b), (o, lo, hi) in M.HOLDS:
                    if hc == c and a <= to <= b and not M.holds((lo, hi), st[o]): say(False, f"order {name} step {k + 1} sends {c} to {to} while {o} is {st[o]}")
            was = dict(st); long = max((abs(to - was[c]) / M.CHANNELS[c]["speed"] for c, to in step.items()), default=0); t += long; near = {b for b, q in M.BODIES.items() if any(j["channel"] in step for j in q["joints"])}; near |= {b for b, q in M.BODIES.items() if q["parent"] in near}; near |= {b for b, q in M.BODIES.items() if q["parent"] in near}
            for f in np.linspace(0, 1, 9)[1:]:
                for c, to in step.items(): d = to - was[c]; st[c] = was[c] + np.sign(d) * min(abs(d), M.CHANNELS[c]["speed"] * long * f)
                n += 1
                for q in touching(st, near | ({"Well hose", "Well hose stowed"} if "well hose" in step else set())):
                    if q not in rest: bad.setdefault(q, f"step {k + 1} at {f:.2f}")
            for b in [k_ for k_ in CACHE if k_[0] != "Hull"]: del CACHE[b]
        say(not bad, f"order {name}: {len(M.ORDERS[name])} steps, {n} poses, {t:.0f} s, no contact", bad or "")


def ranges():
    """Sends every channel to both ends and to the middle, from every state, whenever the holds let it. Then plays with them at random, as somebody with a hand on every switch does. Nothing may touch on the way."""
    drawn(0); names = list(M.CHANNELS); rnd = random.Random(3); bad, sent, refused = {}, 0, 0
    def refusal(st, c, to): return next((o for (hc, a, b), (o, lo, hi) in M.HOLDS if hc == c and a <= to <= b and not M.holds((lo, hi), st[o])), None)
    def go(st, c, to, was, tale):
        near = {b for b, q in M.BODIES.items() if any(j["channel"] == c for j in q["joints"])}
        for _ in range(2): near |= {b for b, q in M.BODIES.items() if q["parent"] in near}
        a = st[c]; n = max(2, min(24, int(abs(to - a) / (M.CHANNELS[c]["max"] - M.CHANNELS[c]["min"]) * 24) + 1))
        for f in np.linspace(0, 1, n + 1)[1:]:
            st[c] = a + (to - a) * f
            for q in touching(st, near | ({"Well hose", "Well hose stowed"} if c == "well hose" else set())):
                if q not in was: bad.setdefault(q, []).append(f"{tale}: {c} from {a:.2f} at {st[c]:.2f}")
        for b in [k for k in CACHE if k[0] != "Hull"]: del CACHE[b]
    for state in M.STATES:
        was = touching(M.STATES[state])
        if was: print("    ", state, "touches at rest:", list(was)[:8])
        for c in names:
            if c in ("string", "string turn") or c.startswith("tank"): continue
            lo, hi = M.CHANNELS[c]["min"], M.CHANNELS[c]["max"]
            for to in (lo, (lo + hi) / 2, hi):
                st = dict(M.STATES[state]); why = refusal(st, c, to)
                if why or to == st[c]: refused += bool(why); continue
                sent += 1; go(st, c, to, was, state)
    say(not bad, f"every channel to both ends and the middle from {len(M.STATES)} states: {sent} sent, {refused} refused, nothing touches", {k: (len(v), v[0]) for k, v in bad.items()} or ""); bad.clear(); sent = refused = 0
    for game_ in range(8):
        state = ("work", "parked", "flight", "search")[game_ % 4]; st = dict(M.STATES[state]); was = touching(st); past = [state]
        for _ in range(60):
            c = rnd.choice([n for n in names if n not in ("string", "string turn") and not n.startswith(("tank", "bell", "lift engines"))]); q = M.CHANNELS[c]; to = rnd.choice((q["min"], q["max"], rnd.uniform(q["min"], q["max"])))
            x, y = (to if c == q_ + n else st[q_ + n] for q_ in ("tilt X ", "tilt Y ") for n in [c[7:]]) if c.startswith("tilt") else (0, 0)
            if refusal(st, c, to) or hypot(x, y) > F.LEG["tilt"]: refused += 1; continue                           # a pad leans 14 degrees in all, not 14 each way
            sent += 1; before = len(bad); old = st[c]; go(st, c, to, was, f"game {game_ + 1} after {', '.join(past[-6:])}"); past.append(f"{c}={to:.2f}")
            if len(bad) > before: st[c] = old; past.pop()                                # as if somebody had set it back
    say(not bad, f"8 games at random, {sent} sent, {refused} refused, nothing touches", {k: (len(v), v[0]) for k, v in bad.items()} or "")


R, TALL, LOWEST, STEP = .307, 1.782, 1.222, .25                                                        # the pilot's capsule with its skin, upright and bent low, and the highest step it takes


def capsule_mesh(s, seg=20):
    r, l, _ = s["size"]; h = max(0, l / 2 - r); P, T = [], []
    ring = [(r * np.cos(a), h + r * np.sin(a)) for a in np.linspace(np.pi / 2, 0, 5)] + [(r * np.cos(a), -h + r * np.sin(a)) for a in np.linspace(0, -np.pi / 2, 5)]
    for q, z in ring: P += [(q * np.cos(t), q * np.sin(t), z) for t in np.linspace(0, 2 * np.pi, seg, endpoint=False)]
    for i in range(len(ring) - 1): T += [(i * seg + k, i * seg + (k + 1) % seg, (i + 1) * seg + (k + 1) % seg) for k in range(seg)] + [(i * seg + k, (i + 1) * seg + (k + 1) % seg, (i + 1) * seg + k) for k in range(seg)]
    return np.array(P), np.array(T)


def walls(values, skip=()):
    m = solve(values); out = []
    for s in S.SOLIDS:
        if s["name"].startswith(skip) if skip else False: continue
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


def clear(solid, p, rad=R, low=None, tall=TALL):
    """Least distance from the body of somebody whose feet are at p, less its radius, and to what."""
    x, y, z = p; least, who = 9, None; low = STEP + rad if low is None else low; box0, box1 = np.array((x - rad, y - rad, z + low - rad)), np.array((x + rad, y + rad, z + tall))
    for n, t, l, h in solid:
        if (l > box1).any() or (h < box0).any(): continue
        for q in np.arange(low, tall - rad + .01, .12):
            d = t.find_nearest(V((x, y, z + q)), rad)
            if d[0] and d[3] < least: least, who = d[3], n
            if t.ray_cast(V((x, y, z + q)), V((0, 0, 1)), 40)[0] and d[0] and (V((x, y, z + q)) - d[0]).dot(d[1]) < 0: return 0, n                  # inside it
    return least, who


# Walking ends at Rungway.Root(0) and resumes at BoardingLadder.Refresh's Stand.
# The doors-return check takes the player across the rungs in both directions.
ROUTES = {"ground to ladder": [(4.9, 5.05), (4.3, 5.05), (3.525, 5.05)],
          "ladder to lock": [(2.27, 5.05), (1.3, 5.05)],
          "lock to the driller's stand": [(1.3, 5.05), (1.64, 4.6), (1.52, 3.80), (1.0, 3.60), (0, 3.68), (-1.0, 3.68), (-1.53, 3.60), (-1.53, 2.80)], "drill room, port side aft": [(-1.53, 2.80), (-1.535, 1.55), (-1.535, .95)], "drill room, starboard side aft": [(1.0, 3.66), (1.54, 3.3), (1.535, 1.55), (1.535, .95)],
          "lock to workshop": [(1.3, 5.05), (1.0, 4.92), (-.3, 4.92), (-.9, 5.0), (-.45, 5.6)], "workshop to cab": [(-.9, 5.0), (-1.44, 5.2), (-1.44, 7.18), (-.9, 7.30), (-.7, 8.3)], "cab to stores": [(-.7, 8.3), (.2, 8.35), (1.08, 8.2), (1.09, 7.9), (1.09, 7.46)], "deck, starboard": [(1.785, 3.75), (1.785, 1.75), (2.1, 1.6), (2.33, 1.4), (2.33, .3), (1.79, -.2), (1.79, -.9)], "deck, port": [(-1.785, 3.75), (-1.785, 1.75), (-2.1, 1.6), (-2.33, 1.4), (-2.33, .3), (-1.79, -.2), (-1.79, -.9)]}
START = {"ground": 0.0, "deck": 3.472, "drill": F.FP, "cab": F.F2}
LOW = {"cab to the loft, crouching": [(-.7, 8.3), (-.19, 7.4), (-.19, 5.82)]}
OPEN = {"crew door": 1, "pool door": 1, "shop door": 1, "toilet door": 1, F.STORE["name"].lower(): 1}


def walk():
    solid = walls(dict(M.STATES["work"], **OPEN)); rows = []
    for name, way in {**ROUTES, **LOW}.items():
        tall = LOWEST if name in LOW else TALL
        z = next((h for k, h in START.items() if name.startswith(k)), F.F1); worst, rise, miss = (9, None, None), 0, 0; rows.append(dict(name=name, height=round(tall - .022, 3), points=[dict(zip("xyz", map(r4, C @ V((*way[0], z)))))] + [dict(zip("xyz", map(r4, C @ V((*q, 0))))) for q in way[1:]]))
        for a, b in zip(way, way[1:]):
            n = max(2, int(hypot(b[0] - a[0], b[1] - a[1]) / .06))
            for i in range(n + 1):
                x, y = a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n; f = floor(solid, x, y, z)
                if f is None and z < .3: f = 0.0
                if f is None: miss += 1; continue
                rise = max(rise, f - z); z = f; d, who = clear(solid, (x, y, z), tall=tall); worst = min(worst, (d, who, (round(x, 2), round(y, 2), round(z, 2))), key=lambda q: q[0])
        say(worst[0] >= R - .004 and not miss and rise <= STEP, f"way on foot, {name}: {"nothing nearer than" if worst[0] > R else "side room"} {min(worst[0], R):.3f}, highest step {rise:.2f}", "" if worst[0] >= R - .004 and not miss else (worst, "no floor", miss))
    OUT.mkdir(parents=True, exist_ok=True); (OUT / "routes.json").write_text(json.dumps(dict(routes=rows), separators=(",", ":")))


def gaps():
    """Everywhere a suit can stand: does its body go through anything drawn, and is it kept away from air?"""
    drawn(2)
    for state, extra in (("work", {}), ("parked", {})):
        values = dict(M.STATES[state], **extra); solid = walls(values); m = solve(values); seen = [(b + "/" + n, t, l, h) for b in D if b in M.BODIES or b == "Hull" for n, t, l, h in moved(b, m.get(b, Matrix())) if n not in ("Drive hose",)]
        for level, z0, (x0, x1), (y0, y1), starts in (("ground", 0.0, (-7.5, 7.5), (-13.5, 13), [(7.4, 0), (-7.4, 0)]), ("lower deck", F.F1, (-2.6, 2.6), (0, 7), [(1.3, 5.05), (-.7, 5.0), (-1.5, 3.6), (1.5, 1.2)]), ("cab", F.F2, (-2, 2), (6.6, 11), [(-.7, 8.3)]), ("deck", 3.472, (-2.6, 2.6), (-7, 4.7), [(1.76, 3.0), (-1.76, 3.0)])):
            d = .12; done, todo, inside, stopped = {}, [], {}, {}
            for s in starts: todo.append((round(s[0] / d), round(s[1] / d), z0))
            while todo:
                i, j, z = todo.pop(); x, y = i * d, j * d
                if (i, j) in done or not (x0 <= x <= x1 and y0 <= y <= y1): continue
                f = floor(solid, x, y, z); f = 0.0 if f is None and z < .3 else f
                if f is None or f > z + STEP or f < z - .45: continue
                c, who = clear(solid, (x, y, f))
                if c < R - .004: stopped[(i, j)] = (f, who); continue
                done[(i, j)] = f; q, what = clear(seen, (x, y, f), rad=.24, low=STEP + .26)
                if q < .16: inside.setdefault(what, []).append((round(x, 2), round(y, 2), round(f, 2), round(.24 - q, 2)))
                todo += [(i + a, j + b, f) for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))]
            air = {}
            for (i, j), (f, who) in stopped.items():                                      # stopped by a wall that nobody sees
                q, what = clear(seen, (i * d, j * d, f), rad=.62, low=.35)
                if q > .60 and "guard" not in who: air.setdefault(who, []).append((round(i * d, 2), round(j * d, 2)))
            deep = {k: (len(v), max(v, key=lambda q: q[3])) for k, v in inside.items()}
            say(not deep and not air, f"{state}, {level}: {len(done)} places to stand, none inside the ship, no wall in the air", {k: v for k, v in list(deep.items())[:14]} or "", {k: (len(v), v[0]) for k, v in list(air.items())[:8]} or "")


def paths():
    """Nothing solid stands where something moves. A stair that finds a box on its way takes it for the ground."""
    drawn(2); fixed = [s for s in S.SOLIDS if not s["body"]]; home = [w for w, s in zip(walls(M.STATES["work"]), S.SOLIDS) if not s["body"]]; bad = {}; n = 0
    # What a body runs in or hangs on
    own = {**{L["name"] + t: ("Leg barrel " + L["name"], "Leg beam " + L["name"]) for L in F.LEGS for t in ("", " foot", " screws")}, "Tower": ("Tower leg", "Mast ", "Ram "), **{q + a: ("Deck", "Ram ") for q in ("Ram ", "Ram rod ") for a in ("starboard", "port")}, "Drill seat": ("Loft floor",), "Crew door": ("Side", "Crew door sill"), "Stair": ("Stair head", "Crew door sill", "Side"), "Well": ("Tower leg aft",),
           **{"Bell " + a: ("Engine", "Bell") for a in ("starboard", "port")}, **{"Lift " + e["name"]: ("Lift engine", "Leg beam", "Engine") for e in F.LIFT}, **{"Arm hand " + a: ("Drum",) for a in ("starboard", "port")}, "Boom": ("Aft hull",), "Boom middle": ("Aft hull",), "Pool door": ("Bulkhead",), "Shop door": ("Lock wall",), "Toilet door": ("Toilet",), F.STORE["name"]: ("Stores case",), **{"Hose flap " + a: ("Locker", "Core") for a in ("starboard", "port")}, **{q + a: ("Deck", "Aft deck", "Side", "Aft hull", "Ladder hoop") for q in ("Rail ", "Ladder ") for a in ("starboard", "port")}, **{"Shutter " + a: ("Well",) for a in ("starboard", "port")}, "Chute": ("Drill room",), "Hood": ("Hatch guard",), "Hatch fore": ("Drill room",), "Hatch aft": ("Drill room",), **{f"Tank {i} {q}": ("Tank",) for i in (1, 2) for q in ("level", "mark")}, **{"Drum " + a: ("Drum",) for a in ("starboard", "port")}}
    for b, q in M.BODIES.items():
        if b not in D: continue
        chans = {j["channel"] for p in (b, q["parent"], M.BODIES.get(q["parent"], q)["parent"]) if p for j in M.BODIES[p]["joints"]}
        for c in chans:
            lo, hi = M.CHANNELS[c]["min"], M.CHANNELS[c]["max"]
            if c.startswith("arm "): lo, hi = -11, 118
            for v in np.linspace(lo, hi, 9):
                m = solve(dict(M.STATES["work"], **{c: v}))
                for x, t, l, h in moved(b, m[b]):
                    for (w, u, l1, h1), s in zip(home, fixed):
                        if (l > h1).any() or (l1 > h).any() or w.startswith(own.get(b, ())) and own.get(b): continue
                        n += 1
                        if t.overlap(u): bad.setdefault(f"{b} and {w} ({s['use']})", f"{c} at {v:.2f}")
    say(not bad, f"nothing solid in the way of {len(M.BODIES)} moving bodies, {n} pairs", bad or "")


FLOORS = {"Cab floor", "Lower floor", "Loft floor", "Drill room floor"}                                 # what stands on them has its foot in their plane


def flicker():
    """Two faces in one plane fight for every pixel. Looks from many places on the drawing for another face within half a millimetre. One that looks the other way counts too: the hull shader draws both sides."""
    kit.SLACK[0] = .0004; bpy.ops.wm.read_factory_settings(use_empty=True); kit.MAT.clear(); c = export.draw(); dg = bpy.context.evaluated_depsgraph_get(); P, who, paint = [], [], []; m = solve(M.STATES["work"])
    for o in c.objects:
        b = o.parent.name[2:] if o.parent else ""
        if o.type != "MESH" or not len(o.data.polygons) or b in ("Pipe", "Drill head", "Well hose stowed"): continue
        p, _, f = slim.corners(o, dg); a = np.array(m.get(b, Matrix())); p = (p @ a[:3, :3].T) + a[:3, 3]; P.append(p); who += [o.name.split(".")[0]] * len(p); paint += list(f)
    P = np.concatenate(P); n = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); area = np.linalg.norm(n, axis=1); n /= np.maximum(area[:, None], 1e-12); tree = BVHTree.FromPolygons(P.reshape(-1, 3).tolist(), np.arange(len(P) * 3).reshape(-1, 3).tolist()); g = np.random.default_rng(5); bad = {}
    # Random rays can miss the narrow sill where the landing crosses the bulkhead.
    sill = {}
    for x in np.linspace(*F.POOLDOOR["x"], 5)[1:-1]:
        for y in np.linspace(F.POOLROOM["y"][1], F.LOCK["y"][0], 5)[1:-1]:
            near = tree.find_nearest_range(V((x, y, F.LANDING["z"])), .0005)
            inks = {str(paint[i]) for _, _, i, _ in near}
            if inks != {"tread"}: sill[round(float(x), 3), round(float(y), 3)] = sorted(inks)
    say(not sill, "only tread shows at the drill door sill", sill or "")
    for i in g.choice(len(P), 260000, p=area / area.sum()):
        u, v = g.random(2); u, v = (1 - u, 1 - v) if u + v > 1 else (u, v); q = P[i, 0] + (P[i, 1] - P[i, 0]) * u + (P[i, 2] - P[i, 0]) * v; at, d, left = V(q + n[i] * .0005), V(-n[i]), .001
        look = [V(n[i])] + [V(w).normalized() for w in n[i] + g.normal(size=(7, 3)) * .7 if w @ n[i] > .2]
        if all(tree.ray_cast(V(q + n[i] * .002), w, .25)[0] for w in look): continue                    # covered, nobody sees it
        up = tree.ray_cast(V(q + n[i] * .002), V(n[i]))[1]
        if up and up.dot(V(n[i])) > 0: continue                                                         # under a box that stands on it
        for _ in range(4):
            h, _, j, l = tree.ray_cast(at, d, left)
            if h is None: break
            if j != i and paint[j] != paint[i] and abs(n[j] @ n[i]) > .999 and not (n[j] @ n[i] < 0 and {who[i], who[j]} & FLOORS): k = tuple(sorted((f"{who[i]} ({paint[i]})", f"{who[j]} ({paint[j]})"))); bad.setdefault(k, []).append(tuple(round(float(c_), 2) for c_ in q)); break
            at = h + d * 1e-5; left -= l + 1e-5
    inside = ({"Bulkhead", "Drill room floor edge"}, {"Engine rings"}, {"Cab floor", "Toilet wall edge"})               # walls and floors are hollow, these meet within them
    bad = {k: v for k, v in bad.items() if len(v) > 6 and {q.split(" (")[0] for q in k} not in inside}; say(not bad, f"no two paints lie in one plane, asked at 260000 places", {f"{a} and {b}": (len(v), v[0]) for (a, b), v in sorted(bad.items(), key=lambda q_: -len(q_[1]))[:25]} or "")


def fit():
    """The boxes for flight and crash against the outline in flight."""
    drawn(2); m = solve(M.STATES["flight"]); P = np.vstack([T4(m.get(b, Matrix()), v) for b, q in D.items() if (b in M.BODIES or b == "Hull") and not b.startswith(("Fore", "Aft", "Stair", "Rail", "Ladder", "Thumper", "Boom")) for n, v, t in q]); out = np.full(len(P), 9.0)
    for s in S.SWEEP: c, h = np.array(s["center"]), np.array(s["size"]) / 2; out = np.minimum(out, np.linalg.norm(np.maximum(np.abs(P - c) - h, 0), axis=1))
    far = P[np.argmax(out)]; r = max(np.linalg.norm(np.array([a, b, c]) * h + k - (0, 0, F.F1)) for s in S.SWEEP for k, h in [(np.array(s["center"]), np.array(s["size"]) / 2)] for a in (-1, 1) for b in (-1, 1) for c in (-1, 1))
    say((out > .25).mean() < .02, f"{len(S.SWEEP)} boxes for flight hold {100 * (out < .02).mean():.1f} percent of the outline, {100 * (out > .25).mean():.2f} percent lie more than 0.25 m outside, farthest {out.max():.2f} m at {far.round(2)}, reach from the origin {r:.2f} m")


for f in ONLY: dict(motion=poses, orders=orders, ranges=ranges, walk=walk, gaps=gaps, paths=paths, flicker=flicker, fit=fit)[f]()
print("ALL GOOD" if not FAILED else f"{len(FAILED)} FAILED")
if FAILED: raise SystemExit(1)
