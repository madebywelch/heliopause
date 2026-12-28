"""Lasting check of the packaged Dray. It reads the shipped files, not the generators.

blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/dray/check.py

1. Every moving part goes through its whole range and may touch nothing. Pins, sliding fits and balls touch by
   design, so each joint names the small space where contact is allowed. A cut anywhere else is a failure.
2. A pilot walks every route outside and inside, the four-wheeler and the trike drive in and out.
3. The table agrees with the mesh: size, seats of the feet, boxes, lamps and jet mouths.
4. Inside: nothing pokes through the hull, every control is within an arm's reach of a place to stand or sit, the pilot
   sees the ground through the glass at his feet, and the colliders let him through wherever the mesh does.
"""
import json
from math import radians, cos, sin, tan, atan2, hypot
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE)); sys.dont_write_bytecode = True
import numpy as np
from mathutils import Matrix, Vector as V
from mathutils.bvhtree import BVHTree
import kst, pose, table
import check_inside as inside, check_parts as parts_
from plan import *

RES = HERE.parents[2] / "Assets/Heliopause/Models/Resources"
FAILED = []


def report(ok, text):
    print("PASS" if ok else "FAIL", text, flush=True)
    if not ok: FAILED.append(text)


class Meshes:
    def __init__(self, parts):
        self.v, self.t = {}, {}
        for q in parts:
            k = q["parent"] or "@" + q["path"][5:]
            v, t = self.v.setdefault(k, []), self.t.setdefault(k, [])
            t.append(q["ix"] + sum(len(a) for a in v)); v.append(q["v"])
        self.v = {k: np.concatenate(v) for k, v in self.v.items()}; self.t = {k: np.concatenate(t) for k, t in self.t.items()}
        self.lists = {k: t.tolist() for k, t in self.t.items()}
        self.cache = {}

    def at(self, k, m):
        m = np.array(m)
        return self.v[k] @ m[:3, :3].T + m[:3, 3]

    def tree(self, k, m):
        key = k, tuple(round(x, 6) for r in m for x in r)
        if key not in self.cache:
            if len(self.cache) > 700: self.cache = {a: b for a, b in self.cache.items() if a[0][0] == "@"}
            p = self.at(k, m); self.cache[key] = (BVHTree.FromPolygons(p.tolist(), self.lists[k], epsilon=0.0), p, p.min(0), p.max(0))
        return self.cache[key]


def cuts(pa, ta, pb, tb, pairs):
    """Where the edges of one triangle pass through the other."""
    i = np.array(pairs)
    A, B = pa[ta[i[:, 0]]], pb[tb[i[:, 1]]]
    out, who = [], []
    for P, Q in ((A, B), (B, A)):
        n = np.cross(Q[:, 1] - Q[:, 0], Q[:, 2] - Q[:, 0])
        for e in range(3):
            a, b = P[:, e], P[:, (e + 1) % 3]; d = b - a
            den = np.einsum("ij,ij->i", n, d); ok = np.abs(den) > 1e-12
            t = np.where(ok, np.einsum("ij,ij->i", n, Q[:, 0] - a) / np.where(ok, den, 1), -1)
            x = a + d * t[:, None]; ok &= (t >= 0) & (t <= 1)
            for f in range(3):
                g, h = Q[:, f], Q[:, (f + 1) % 3]
                ok &= np.einsum("ij,ij->i", np.cross(h - g, x - g), n) >= -1e-10
            out.append(x[ok]); who.append(i[ok])
    return np.concatenate(out), np.concatenate(who)


def joints(plan):
    """Pairs that may touch, and where. Each entry gives a test in the present pose."""
    J, rig = {}, table.rig(plan)
    def allow(a, b, home, fn): J.setdefault(frozenset((a, b)), []).append((home, fn))
    ball = lambda p, r: lambda x: np.linalg.norm(x - np.array(p), axis=1) < r
    def rod(p, axis, r, l=9.0):
        p, d = np.array(p), np.array(axis, float) / np.linalg.norm(axis)
        def f(x):
            q = x - p; h = q @ d
            return (np.linalg.norm(q - np.outer(h, d), axis=1) < r) & (np.abs(h) < l)
        return f
    box = lambda lo, hi: lambda x: ((x > np.array(lo)) & (x < np.array(hi))).all(1)
    for L in LEGS:
        nm, x, y, s = L["name"], L["x"], L["y"], L["s"]
        T, P, F = f"Leg tube {nm}", f"Leg piston {nm}", f"Leg foot {nm}"
        allow(T, "@Gear", "", box((x - .30, y - .50, L["low"] - .10), (x + .30, y + .50, 5)))
        allow(T, "@Fasteners", "", box((x - .30, y - .50, L["low"] - .02), (x + .30, y + .50, 5)))
        allow(P, T, T, rod((x, y, 1.2), Z_, .235)); allow(P, "@Gear", "", box((x - .235, y - .235, L["low"] - .1), (x + .235, y + .235, 5))); allow(F, P, P, ball((x, y, FOOT["ankle"]), .235))
        a, b, c = torque_links(0, 0); q = lambda k: (x + s * k[0], y, k[1])
        U, D = f"Leg link upper {nm}", f"Leg link lower {nm}"
        allow(U, T, T, rod(q(a), Y_, .072, .2)); allow(D, P, P, rod(q(b), Y_, .072, .2)); allow(U, D, U, rod(q(c), Y_, .060, .2))
    for s, nm in ((1, "starboard"), (-1, "port")):
        c = (s * NAC["x"], BELL["pivot"], NAC["z"]); B = f"Bell {nm}"
        allow(B, "@Chamber", "", ball(c, .66)); allow(B, "@Fasteners", "", ball(c, .66))
        for j, tag in enumerate(("low", "high")):
            t = radians(BELL["angles"][j] if s > 0 else 180 - BELL["angles"][j]); d = np.array((cos(t), 0, sin(t))); ax = np.cross((0, 1, 0), d)
            p0 = np.array((c[0], BELL["base"][1], c[2])) + d * BELL["base"][0]; p1 = np.array((c[0], BELL["lug"][1], c[2])) + d * BELL["lug"][0]
            b, r = f"Bell ram barrel {nm} {tag}", f"Bell ram rod {nm} {tag}"
            allow(b, "@Chamber", "", rod(p0, ax, .060, .15)); allow(r, B, B, rod(p1, ax, .060, .15)); allow(b, r, "", lambda x: np.ones(len(x), bool))
    for L in LIFT:
        N = f"Lift nozzle {L['name']}"; b, r = f"Lift ram barrel {L['name']}", f"Lift ram rod {L['name']}"
        f = 1 if L["y"] < 0 else -1; R = L["r"]
        allow(N, "@Lift", "", rod((L["x"], L["y"], L["pivot"]), X_, .062, R))
        allow(b, "@Lift", "", rod((L["x"], L["y"] + f * R * .86, L["top"] - .60), X_, .055, .06)); allow(r, N, N, rod((L["x"], L["y"] + f * (R * .84 + .055), L["pivot"] - (L["pivot"] - L["exit"]) * .62), X_, .045, .06)); allow(b, r, "", lambda x: np.ones(len(x), bool))
    for i, (cx, cy, s) in enumerate(STATIONS):
        n = i + 1; S = f"Spreader {n}"
        for j, (e, v) in enumerate(((1, 1), (1, -1), (-1, 1), (-1, -1))):
            t = f"{n}.{j + 1}"; C, W, b, r = f"Claw {t}", f"Fall {t}", f"Claw ram barrel {t}", f"Claw ram rod {t}"
            px, py = cx + e * POD["pin_x"], cy + v * POD["pin_y"]; fx, fy = cx + e * SPREADER["fall_x"], cy + v * SPREADER["fall_y"]
            allow(C, S, S, rod((px, py, CLAW["z"]), X_, .062, .2)); allow(W, S, S, ball((fx, fy, SPREADER["high"] + .04), .05)); allow(W, "@Winches", "", ball((fx, fy, 5.20), .06))
            allow(b, S, S, rod((px, py - v * CLAW["ram_a"][0], CLAW["ram_a"][1]), X_, .035, .08)); allow(r, C, C, rod((px, py, CLAW["z"] - CLAW["ram_b"]), X_, .035, .12)); allow(b, r, "", lambda x: np.ones(len(x), bool))
    h = rod((0, RAMP["y"], RAMP["z"]), X_, .075)
    A, B, C = "Ramp inner", "Ramp outer", "Ramp toe"
    allow(A, "@Stern frame", "", h); allow(A, B, A, rod(rig["Ramp outer"]["pivot"], X_, .062)); allow(B, C, B, rod(rig["Ramp toe"]["pivot"], X_, .06))
    for s, nm in ((1, "starboard"), (-1, "port")):
        b, r = f"Ramp ram barrel {nm}", f"Ramp ram rod {nm}"
        allow(b, "@Stern frame", "", rod((s * RAMP["crank_x"], *RAMP["base"]), X_, .060, .12)); c = np.array((s * RAMP["crank_x"], *ramp_crank(90.0)))
        allow(r, A, "crank", c); allow(b, r, "", lambda x: np.ones(len(x), bool))
    for i, (s, y) in enumerate((s, y) for s in (1, -1) for y in SPRING["y"]):
        n = f"Cab spring {i + 1}"; p = (s * SPRING["x"], y, 1.8)
        allow(n, "Cab", "", rod(p, Z_, .19)); allow(n, "@Springs", "", rod(p, Z_, .19)); allow("Cab", "@Springs", "", rod(p, Z_, .072))
    # Inside. A hinge touches its own pin, a button its own hole, and a tool the clip that holds it
    small = {"button": .032, "switch": .030, "knob": .034, "needle": .02, "stick": .050, "tap": .040, "lamp": .040, "crank": .055, "lever": .045, "pedal": .060}
    for n, b in rig.items():
        if not b["room"]: continue
        p, a = np.array(b["pivot"]), np.array(b["axis"]); up = b["parent"] or None
        bases = [k for k in ("Cab", "@Hold inside", "@Lock inside", "@Hold inside bolts", "@Lock inside bolts") if k != n] + ([up] if up else [])
        for c in dict.fromkeys(bases):
            if b["role"] in small: allow(n, c, up or "", ball(p, small[b["role"]]))
            elif b["kind"] == "hinge": allow(n, c, up or "", rod(p, a, .032))
    anywhere = lambda x: np.ones(len(x), bool)
    hold, lock = "@Hold inside", "@Lock inside"
    allow("Hoist chain", "Hoist trolley", "", anywhere); allow("Hoist chain", "Hoist hook", "", anywhere)
    allow("Hoist bridge", hold, "", box((-9, -99, 3.90), (9, 99, 3.96))); allow("Hoist trolley", "Hoist bridge", "Hoist bridge", box((-9, CRANE["y"] - .06, 3.750), (9, CRANE["y"] + .06, 3.80)))                                            # wheels on the lower flange
    for n, r in (("Hoist pendant", .16), ("Charge plug drover", .06), ("Charge plug trike", .06), ("Suit 1 hose", .05), ("Suit 2 hose", .05)):
        for c in (hold, lock): allow(n, c, "", ball(rig[n]["pivot"], r))
    allow("Vice jaw", lock, "", ball(rig["Vice jaw"]["pivot"], .12)); allow("Vice bar", "Vice jaw", "Vice jaw", ball(rig["Vice bar"]["pivot"], .06))
    allow("Bench stool", lock, "", box((-9, -9, DECK - .01), (9, 9, DECK + .006))); allow("Kettle", "Cab", "Cab", ball(rig["Kettle"]["pivot"], .09))
    allow("Pilot seat", "Cab", "Cab", box((-.26, 13.0, CAB + .015), (.26, 14.8, CAB + .055)))                              # shoes on their rails
    for s in ("starboard", "port"): allow(f"Armrest {s}", "Pilot seat", "Pilot seat", rod(rig[f"Armrest {s}"]["pivot"], X_, .032))
    allow("Shower head", "Cab", "Cab", rod(rig["Shower head"]["pivot"], rig["Shower head"]["axis"], .080, .7)); allow("Toilet blind cloth", "Toilet blind", "", anywhere); allow("Toilet blind cloth", "Cab", "Cab", ball(rig["Toilet blind cloth"]["pivot"], .40))
    allow("Galley tap", "Galley tap spout", "", ball(rig["Galley tap spout"]["pivot"], .03)); allow("Main switch", lock, "", rod(rig["Main switch"]["pivot"], X_, .10, .08)); allow("Table", "Cab", "Cab", rod(rig["Table"]["pivot"], Y_, .012))
    return J


X_, Y_, Z_ = (1, 0, 0), (0, 1, 0), (0, 0, 1)


def sweep(mesh, plan):
    rig, J = table.rig(plan), joints(plan)
    statics = [k for k in mesh.v if k[0] == "@"]
    moving = [k for k in mesh.v if k[0] != "@"]
    worst, tested = {}, 0
    def look(label, subset, **state):
        nonlocal tested
        M = pose.solve(rig, **state); trees = {}
        def tr(k): return mesh.tree(k, M.get(k, Matrix()) if k[0] != "@" else Matrix())
        done = set()
        for a in subset:
            ta, pa, la, ha = tr(a)
            for b in statics + moving:
                if a == b or (b, a) in done: continue
                done.add((a, b))
                tb, pb, lb, hb = tr(b)
                if (la > hb).any() or (lb > ha).any(): continue
                pairs = ta.overlap(tb); tested += 1
                if not pairs: continue
                x, w = cuts(pa, mesh.t[a], pb, mesh.t[b], pairs)
                for home, fn in J.get(frozenset((a, b)), ()):
                    if not len(x): break
                    if home == "crank": p = np.array(M["Ramp inner"] @ V(fn)); keep = np.linalg.norm((x - p)[:, 1:], axis=1) > .055
                    else:
                        q = np.array(M[home].inverted()); keep = ~fn(x @ q[:3, :3].T + q[:3, 3])
                    x, w = x[keep], w[keep]
                if len(x):
                    r = worst.setdefault((a, b), [0, None, label]); r[0] += len(x)
                    if r[1] is None: r[1] = tuple(round(float(c), 3) for c in x.mean(0)); r[2] = label
        return M
    group = lambda *w: [k for k in moving if k.startswith(w)]
    legs = group("Leg")
    up_bump = [(u, b) for u in (0, .33, .66, 1) for b in (-FOOT["droop"], 0, FOOT["bump"])]
    for u, b in up_bump:
        for t in ([(0, 0)] if u not in (0, 1) else [(0, 0)] + [(FOOT["tilt"] * cos(q), FOOT["tilt"] * sin(q)) for q in (0, .785, 1.571, 2.356, 3.142, 3.927, 4.712, 5.498)]):
            look(f"legs up {u} spring {b} tilt {t[0]:.0f},{t[1]:.0f}", legs, up=u, bump=(b,) * 4, tilt=(t,) * 4)
    for q in range(12):
        t = BELL["swing"] * cos(q * pi_ / 6), BELL["swing"] * sin(q * pi_ / 6)
        look(f"bells {t[0]:.0f},{t[1]:.0f}", group("Bell"), bell=(t, t))
    for a in (-8, -4, 0, 4, 8): look(f"lift {a}", group("Lift"), lift=(a,) * 4)
    for d in (0, .05, .5, 1.2, SPREADER["drop"]):
        for c in (0, .5 * CLAW["open"], CLAW["open"]): look(f"clamps down {d} open {c}", group("Spreader", "Claw", "Fall"), drop=(d,) * 4, claw=(c,) * 4)
    for i in range(33): look(f"ramp {i / 32:.2f}", group("Ramp"), ramp=i / 32)
    for g in (-7, 7): look(f"ramp on ground {g}", group("Ramp"), ramp=1.0, ground=g)
    for i in range(17): look(f"door {i / 16:.2f}", group("Crew door"), door=i / 16)
    for z in (-STAIR["down"], 0, .3, .6, STAIR["up"]):
        for d in (0, .18, 1): look(f"stair {z} door {d}", group("Stair", "Crew door"), stair=z, door=d)
    for z in (-SPRING["travel"], 0, SPRING["travel"]): look(f"cab {z}", group("Cab"), cab=z)
    look("cruise", moving, **pose.CRUISE)
    # Everything a hand moves, one after another from the parked pose, and doors that share a space together
    inside = [n for n, b in rig.items() if b["room"] and n in mesh.v]
    kids = lambda n: [n] + [q for c in inside if rig[c]["parent"] == n or rig[c]["toward"] == n or rig[c]["follows"] == n for q in kids(c)]
    for n in inside:
        b = rig[n]
        if b["kind"] in ("repeat", "stretch", "aim") or n == "Ramp bridge": continue
        if b["kind"] == "ball": values = [(b["max"] * cos(q * pi_ / 4), b["max"] * sin(q * pi_ / 4)) for q in range(8)]
        else: values = [b["min"] + (b["max"] - b["min"]) * i / 8 for i in range(9)]
        for v in values: look(f"{n} at {v if isinstance(v, tuple) else round(v, 3)}", kids(n), open={n: v})
    for y in np.linspace(*CRANE["run"], 9) - CRANE["y"]:
        for x in np.linspace(*CRANE["cross"], 3) - CRANE["x"]: look(f"hoist at {y:.1f}, {x:.1f}", group("Hoist"), open={"Hoist bridge": y, "Hoist trolley": x, "Hoist hook": .6})
    for n in ("Hold door", "Cell door", "Toilet door"): look(n + " open", inside, open={n: rig[n]["max"]})
    look("cab low, all doors open", inside, cab=-SPRING["travel"], door=1.0, open={n: rig[n]["max"] for n in ("Hold door", "Cell door", "Toilet door")}); look("cab high", inside, cab=SPRING["travel"])
    for (a, b), (n, at, label) in sorted(worst.items(), key=lambda q: -q[1][0]): print(f"   {a} cuts {b}: {n} places, first in pose [{label}] near {at}")
    report(not worst, f"clearance: {len(moving)} moving parts, {tested} close pairs tested, {len(worst)} pairs touch")
    # Rams must stay inside their stroke
    bad = []
    for n, b in rig.items():
        if b.get("role") != "barrel": continue
        rest = (V(b["pivot"]) - V(b["point"])).length; lo = hi = rest
        for st in [dict(bell=((BELL["swing"] * cos(q), BELL["swing"] * sin(q)),) * 2) for q in [k * pi_ / 6 for k in range(12)]] + [dict(lift=(a,) * 4) for a in (-8, 8)] + [dict(claw=(a,) * 4) for a in (0, 19, 38)] + [dict(ramp=k / 16) for k in range(17)] + [dict(ramp=1.0, ground=g) for g in (-7, 7)]:
            M = pose.solve(rig, **st); l = (M[b["parent"]] @ V(b["pivot"]) - M[b["toward"]] @ V(b["point"])).length; lo, hi = min(lo, l), max(hi, l)
        b["stroke"] = (round(lo - rest, 4), round(hi - rest, 4))
        body, rod_ = mesh.v[n], mesh.v[b["mate"]]
        d = np.array((V(b["point"]) - V(b["pivot"])).normalized()); gland = ((body - np.array(b["pivot"])) @ d).max(); tail = ((rod_ - np.array(b["pivot"])) @ d).min()
        if tail + (hi - rest) > gland - .05 or tail + (lo - rest) < .02: bad.append((n, round(tail + lo - rest, 3), round(tail + hi - rest, 3), round(gland, 3)))
    for b in bad: print("   ram leaves its barrel or bottoms:", b)
    report(not bad, f"strokes: {sum(b.get('role') == 'barrel' for b in rig.values())} rams keep their rods in their barrels")


pi_ = 3.141592653589793


def whole(mesh, plan, **state):
    """One tree of the posed ship."""
    M = pose.solve(table.rig(plan), **state); P, T, o = [], [], 0
    for k in mesh.v:
        p = mesh.at(k, M.get(k, Matrix())); P.append(p); T.append(mesh.t[k] + o); o += len(p)
    P, T = np.concatenate(P), np.concatenate(T)
    return BVHTree.FromPolygons(P.tolist(), T.tolist(), epsilon=0.0), P


def routes(mesh, plan):
    """The suit is 1.95 m tall with its helmet and 0.32 m in radius. It may step up 0.25 m."""
    tree, _ = whole(mesh, plan, ramp=1.0, door=1.0)
    deck = lambda x, y: DECK if HOLD[0] - .24 < y < LOCK[1] and abs(x) < CLEAR else -9
    def floor(x, y, z):
        h = tree.ray_cast(V((x, y, z)), V((0, 0, -1)))
        return max(h[0].z if h[0] else -9, deck(x, y) if deck(x, y) < z else -9, 0.0)
    def route(name, pts, r=.32, tall=1.95, step=.30):
        worst, low, rise, n, prev, at = 9, 9, 0, 0, None, None
        for a, b in zip(pts, pts[1:]):
            a, b = V(a), V(b); m = max(1, int((b - a).length / .05))
            for i in range(m + 1):
                p = a + (b - a) * i / m; f = max(floor(p.x + dx, p.y + dy, p.z + .8) for dx, dy in ((0, 0), (.12, 0), (-.12, 0), (0, .12), (0, -.12))); n += 1
                if prev is not None: rise = max(rise, abs(f - prev))
                prev = f; up = tree.ray_cast(V((p.x, p.y, f + .6)), V((0, 0, 1))); low = min(low, up[0].z - f if up[0] else 9)
                for k in range(8):
                    c = V((p.x, p.y, f + step + r + (tall - step - 2 * r) * k / 7)); q = tree.find_nearest(c)
                    if q[3] < worst: worst, at = q[3], tuple(round(v, 2) for v in q[0])
        report(worst >= r and low >= tall + .03 and rise <= .25, f"route {name}: {n} points, side room {worst:.2f} m of {r}, headroom {min(low, 9):.2f} m, largest step {rise:.2f} m, tightest at {at}")
    y0 = RAMP["y"]
    route("up the ramp into the hold", [(0, y0 - 7.2, .1), (0, y0 - 5.6, .1), (0, y0, DECK), (0, 3.5, DECK)])
    route("ramp edge beside a vehicle", [(1.42, y0 - 5.6, .1), (1.42, y0, DECK), (1.42, -7.8, DECK)])
    route("ground to crew door", [(-6.4, 6.5, 0), (-3.75, 6.5, 0), (-2.76, 6.5, 1.18), (-2.10, 6.5, DECK)], r=.30)
    route("along the port side, clamps empty", [(-4.0, 7.0, 0), (-4.0, 1.0, 0), (-4.0, -8.2, 0)])
    route("under the starboard arms", [(4.0, 6.6, 0), (4.0, -8.0, 0)])
    route("to the ramp switch", [(3.9, -8.0, 0), (3.3, -9.6, 0), (2.55, -9.6, 0)])
    route("round the bow", [(-3.0, 14.0, 0), (-2.9, 18.0, 0), (2.9, 18.0, 0), (3.0, 14.0, 0)])
    slope = tan(radians(RAMP["slope"]))
    def drive(name, d, others):
        """Up the ramp and along its own path into its place, with a crate on every stand and the other vehicle where the test puts it. It turns as the path turns."""
        w, l, h = d["size"]; P = [(d["path"][0][0], -17.5), *d["path"], d["at"]]; worst, at, n = 9, None, ""
        def x_at(y):
            for (x1, y1), (x2, y2) in zip(P, P[1:]):
                if y <= y2: t = max(0, min(1, (y - y1) / max(1e-6, y2 - y1))); return x1 + (x2 - x1) * t * t * (3 - 2 * t)
            return P[-1][0]
        boxes = [(f"the crate on stand {i + 1}", x, y, CRATE, CRATE, DECK + SOLE, DECK + SOLE + CRATE) for i, (x, y) in enumerate(STANDS)] + [(o, *q["at"], q["size"][0], q["size"][1], DECK, DECK + q["size"][2]) for o, q in others]
        for i in range(401):
            y = -17.5 + (P[-1][1] + 17.5) * i / 400; lift = lambda q: DECK if q >= y0 else max(0.0, DECK + (q - y0) * slope); zf, zr = lift(y + l * .36), lift(y - l * .36)
            yaw = atan2(x_at(y - l * .36) - x_at(y + l * .36), l * .72); R = Matrix.Rotation(yaw, 3, "Z") @ Matrix.Rotation(atan2(zf - zr, l * .72), 3, "X"); c = V(((x_at(y + l * .36) + x_at(y - l * .36)) / 2, y, (zf + zr) / 2))
            for a in (-1, 0, 1):
                for b in range(9):
                    for e in range(5):
                        p = c + R @ V((a * w / 2, -l / 2 + l * b / 8, .34 + (h - .34) * e / 4)); q = tree.find_nearest(p); g = min(q[3], CLEAR - abs(p.x) if p.y > HOLD[0] else 9, CEIL - p.z if p.y > HOLD[0] else 9)
                        if g < worst: worst, at, n = g, tuple(round(v, 2) for v in p), "the ship"
                        for o, bx, by, bw, bl, b0, b1 in boxes:
                            g = V((max(0, abs(p.x - bx) - bw / 2), max(0, abs(p.y - by) - bl / 2), max(0, b0 - p.z, p.z - b1))).length
                            if g < worst: worst, at, n = g, tuple(round(v, 2) for v in p), o
        report(worst > .10, f"drive {name}: closest {worst:.2f} m to {n} at {at}")
    drive("Drover to its berth, crates aboard, trike parked", DROVER, [("the trike", TRIKE)]); drive("trike with rider past the parked Drover, crates aboard", TRIKE, [("the Drover", DROVER)])
    # A pod on its way down, open door and stair included. Its own spreader, claws and falls are left out.
    keep = Meshes.__new__(Meshes); keep.v = {k: v for k, v in mesh.v.items() if not k.startswith(("Spreader", "Claw", "Fall"))}; keep.t = mesh.t; tree, _ = whole(keep, plan, door=1.0)
    for n, (cx, cy, _) in enumerate(STATIONS):
        worst, at = 9, None
        for i in range(17):
            z1 = POD["top"] - (POD["top"] - POD["h"] - .12) * i / 16; z0 = z1 - POD["h"] - .12
            for u in np.linspace(-.5, .5, 9):
                for v in np.linspace(-.5, .5, 21):
                    for w in (0, .25, .5, .75, 1):
                        if abs(u) < .49 and abs(v) < .49 and w not in (0, 1): continue
                        p = V((cx + u * POD["w"], cy + v * POD["l"], z0 + (z1 - z0) * w)); q = tree.find_nearest(p)
                        if q[3] < worst: worst, at = q[3], tuple(round(c, 2) for c in q[0])
        report(worst > .10, f"pod {n + 1} from the clamp to the ground: closest {worst:.2f} m at {at}")
    a, b = DROVER, TRIKE; gap = abs(a["at"][1] - b["at"][1]) - (a["size"][1] + b["size"][1]) / 2; report(gap > .5, f"berths: {gap:.2f} m between Drover and trike")
    aisle = min(x for x, _ in STANDS) - .60 - (max(a["at"][0] + a["size"][0] / 2, b["at"][0] + b["size"][0] / 2)); report(aisle > .9, f"aisle between vehicles and stands {aisle:.2f} m")


def hoist(mesh, plan):
    """The hook comes down on the middle of every stand, and a crate rides there from the head of the ramp over the empty stands behind it."""
    h, bad, worst, where = plan["hoist"], [], 9, ""; seat = V((h["seatAtRest"]["x"], h["seatAtRest"]["z"], h["seatAtRest"]["y"] + DECK)); rig = table.rig(plan)
    places = [("the head of the ramp", 0.30, h["reachAft"])] + [(f"stand {i + 1}", s["position"]["x"], s["position"]["z"]) for i, s in enumerate(plan["stands"])]
    for n, x, y in places:
        M = pose.solve(rig, open={"Hoist bridge": y - seat.y, "Hoist trolley": x - seat.x, "Hoist hook": h["drop"]}); b, t = (rig[k] for k in ("Hoist bridge", "Hoist trolley")); p = M["Hoist hook"] @ seat; dy, dx = y - seat.y, x - seat.x
        if not (b["min"] - 1e-6 <= dy <= b["max"] + 1e-6 and t["min"] - 1e-6 <= dx <= t["max"] + 1e-6) or abs(p.x - x) + abs(p.y - y) > .002 or p.z > DECK + .12: bad.append(n)
    keep = Meshes.__new__(Meshes); keep.v = {k: v for k, v in mesh.v.items() if not k.startswith(("Hoist", "Stand"))}; keep.t = mesh.t; tree, _ = whole(keep, plan, ramp=1.0); c = CRATE / 2
    sling = seat.z - .45 - CRATE                                                # a crate in short slings under the raised hook
    for n, x, y in places[1:]:
        way = [(0.30, h["reachAft"], sling), (0.30, y, sling), (x, y, sling), (x, y, DECK + SOLE + .015)]
        for a, b in zip(way, way[1:]):
            for i in range(25):
                o = V(a).lerp(V(b), i / 24)
                for u in (-1, -.5, 0, .5, 1):
                    for v in (-1, -.5, 0, .5, 1):
                        for w in (0, .5, 1):
                            q = tree.find_nearest(o + V((u * c, v * c, w * CRATE))); d = q[3]
                            if o.z < DECK + SOLE + .05 and w == 0: continue           # it is meant to land
                            if d < worst: worst, where = d, f"{n} at {tuple(round(k, 2) for k in q[0])}"
    report(not bad and worst > .04, f"the hook reaches the head of the ramp and the middle of all {len(plan['stands'])} stands {bad}, a crate on its way there stays {worst:.2f} m clear, tightest on the way to {where}")


def facts(mesh, plan):
    S, lo_ = plan["ship"]["size"], None
    report(S["z"] <= 36 and S["x"] <= 16, f"size {S['x']} x {S['y']} x {S['z']} m stays inside 16 wide and 36 long")
    tree, P = whole(mesh, plan); report(abs(P[:, 2].min()) < .003, f"soles rest on the ground, lowest point {P[:, 2].min():.4f} m")
    fly, Q = whole(mesh, plan, **pose.CRUISE); low = Q[:, 2].min(); report(low > .40, f"in flight nothing hangs below {low - DECK:.2f} m of the deck")
    # Sweep boxes against the skin
    cloud = table.park([(k if k[0] != "@" else "", np.unique(np.round(kst.split(mesh.v[k][mesh.t[k]].astype(float), np.zeros((len(mesh.t[k]), 3, 3)), .3)[0].reshape(-1, 3), 3), axis=0)) for k in mesh.v if not k.startswith(("Leg", "Stair", "Claw", "Fall"))], table.rig(plan))
    out = np.full(len(cloud), 9.0)
    for b in plan["sweep"]:
        c = np.array((b["center"]["x"], b["center"]["z"], b["center"]["y"] + DECK)); h = np.array((b["size"]["x"], b["size"]["z"], b["size"]["y"])) / 2
        out = np.minimum(out, np.linalg.norm(np.maximum(np.abs(cloud - c) - h, 0), axis=1))
    j = out.argmax(); report((out > .20).mean() < .005, f"{len(plan['sweep'])} sweep boxes hold {100 * (out < .02).mean():.1f} percent of the skin, {100 * (out > .20).mean():.2f} percent is more than 0.2 m outside, farthest {out[j]:.2f} m at {tuple(cloud[j].round(2))}")
    # Lamps sit on their lenses, jets on their mouths
    bad = [l["label"] for l in plan["lamps"] if not l["room"] and tree.find_nearest(V((l["position"]["x"], l["position"]["z"], l["position"]["y"] + DECK)))[3] > .03]; report(not bad, f"{sum(not l['room'] for l in plan['lamps'])} lamps sit on their lenses {bad}")
    bad = []
    for q in plan["main"] + plan["lift"] + plan["jets"]:
        p, a = V((q["point"]["x"], q["point"]["z"], q["point"]["y"] + DECK)), V((q["axis"]["x"], q["axis"]["z"], q["axis"]["y"]))
        u = a.orthogonal().normalized(); w = a.cross(u); reach = {"main": 14, "lift": 1.6}.get("main" if q in plan["main"] else "lift" if q in plan["lift"] else "", 4.0)
        for r in (0, .5, .9):
            for k in range(8):
                o = p + (u * cos(k * pi_ / 4) + w * sin(k * pi_ / 4)) * r * q["radius"] + a * .03; h = fly.ray_cast(o, a, reach)
                if h[0] is not None: bad.append((q["name"], tuple(round(c, 2) for c in h[0])))
    report(not bad, f"{len(plan['main']) + len(plan['lift']) + len(plan['jets'])} drive outlets blow into open space {sorted(set(bad))[:4]}")
    # Floors of the table against the plates of the model
    for name, x, y, z, body in (("ramp", 0, RAMP["y"] - 2.0, None, 1.0),):
        t, _ = whole(mesh, plan, ramp=1.0); h = t.ray_cast(V((x, y, 3)), V((0, 0, -1)))[0].z; want = DECK - 2.0 * tan(radians(RAMP["slope"])); report(abs(h - want) < .03, f"ramp surface {h:.3f} m where the table says {want:.3f}")
    # The hinge axes in the table, applied the way Unity applies them, give the same motion as the pose
    F = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0))); worst = 0
    turned = {b["name"]: .4 * b["max"] for b in plan["bodies"] if b["room"] and b["kind"] == "hinge"}; turned["Ramp bridge"] = plan["ramp"]["schedule"][-1]["bridge"]
    st = dict(lift=(6,) * 4, claw=(30,) * 4, ramp=1.0, open=turned); M = pose.solve(table.rig(plan), **st); val = {"gimbal": 6, "claw": 30}
    for b in plan["bodies"]:
        if b["kind"] != "hinge" or b["name"] == "Ramp toe": continue
        ang = val.get(b["role"], None)
        if b["name"] in ("Ramp inner", "Ramp outer"): ang = plan["ramp"]["schedule"][-1]["inner" if "inner" in b["name"] else "outer"]
        ang = turned.get(b["name"], ang)
        ax = V((b["axis"]["x"], b["axis"]["y"], b["axis"]["z"])); got = Matrix.Rotation(radians(ang), 3, ax); rel = M[b["parent"]].to_3x3().inverted() @ M[b["name"]].to_3x3(); want = F @ rel @ F
        worst = max(worst, max(abs(got[i][j] - want[i][j]) for i in range(3) for j in range(3)))
    report(worst < 1e-4, f"hinge axes turn the right way in the game frame, worst term {worst:.1e}")
    g = plan["gimbal"]; most = max(g["trimEmpty"], g["trimHold"], g["trimPods"], g["trimFull"]); report(g["mainDegrees"] - most >= 2.0, f"main engines lean {g['trimEmpty']:.1f} degrees empty, {g['trimHold']:.1f} with the hold full, {g['trimPods']:.1f} with pods, {g['trimFull']:.1f} with both, so {g['mainDegrees'] - most:.1f} are left to steer with")
    lift = [q for q in plan["lift"]]; fore, aft = (np.mean([q["point"]["z"] for q in lift if (q["point"]["z"] > 0) == e]) for e in (True, False)); need = [c["mass"] * 9.81 / 2000 * max((c["y"] - aft) / (fore - aft), (fore - c["y"]) / (fore - aft)) for c in (balance(), balance(True))]
    report(max(need) < .85 * RATED["lift"], f"at one g the busiest lift engine carries {need[0]:.0f} kN empty and {need[1]:.0f} kN full of the {RATED['lift']} painted on it")
    a, b, c = ([l["loadEmpty"] for l in plan["legs"]], [l["loadFull"] for l in plan["legs"]], plan["balance"]); report(.55 < c["foreShareFull"] < .61, f"fore legs carry {100 * c['foreShareEmpty']:.0f} percent empty and {100 * c['foreShareFull']:.0f} percent full")


def levels(plan):
    known = {"Enamel", "seam stainless", "Polished fasteners", "Thermal oxide", "gunmetal", "Annealed copper", "Forged steel", "Polished piston", "Satin titanium", "Nickel superalloy", "Carbon throat", "rubber", "Nitrile", "air gap", "Carborundum tread", "Heat bluing", "Ash", "Wool", "Graphite", "Headlining", "Linen", "Cognac", "linoleum", "Vitreous china", "ceramic blackout", "Hydraulic union"}
    base = None
    for l in plan["roomLevels"]:
        fin, parts = kst.read(RES / (l["asset"] + ".bytes")); n = sum(len(q["ix"]) for q in parts); bad = [k for k, r in fin.items() if r[9] == 0 and r[13] == 0 and k != "Kestrel  /  Silvered glass" and k[max(k.rfind("/"), k.rfind("|")) + 1:].strip() not in known]
        report(n == l["triangles"] and not bad and {q["parent"] for q in parts} <= {b["name"] for b in plan["bodies"]} | {""}, f"{l['asset']}: {n} triangles in {len(parts)} batches, every finish classified {bad}")
    for l in plan["levels"]:
        fin, parts = kst.read(RES / (l["asset"] + ".bytes")); P = np.concatenate([q["v"] for q in parts]); n = sum(len(q["ix"]) for q in parts); lo, hi = P.min(0), P.max(0); base = base or (lo, hi)
        drift = max(np.abs(lo - base[0]).max(), np.abs(hi - base[1]).max()); bad = [k for k, r in fin.items() if r[9] == 0 and r[13] == 0 and k[max(k.rfind("/"), k.rfind("|")) + 1:].strip() not in known]
        report(n == l["triangles"] and drift < (.02, .03, .15, .45)[plan["levels"].index(l)] and not bad and {q["parent"] for q in parts} <= {b["name"] for b in plan["bodies"]} | {""}, f"{l['asset']}: {n} triangles in {len(parts)} batches, outline moves {drift:.3f} m, every finish classified {bad}")


def main():
    plan = json.loads((RES / "DrayPlan.json").read_text())
    fin, parts = kst.read(RES / "Dray.bytes", RES / "DrayWear.bytes")
    fin2, inner = kst.read(RES / "DrayInside.bytes", RES / "DrayInsideWear.bytes")
    shell, mesh = Meshes(parts), Meshes(parts + inner)
    facts(shell, plan); levels(plan); routes(mesh, plan); hoist(mesh, plan); parts_.run(RES, plan, report); inside.run(mesh, inner, plan, report, whole); sweep(mesh, plan)
    print("FAILED", len(FAILED)) if FAILED else print("ALL PASS")
    if FAILED: raise SystemExit(1)


if __name__ == "__main__":
    main()
