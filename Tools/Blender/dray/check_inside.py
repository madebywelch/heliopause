"""The part of the check that belongs to the rooms. check.py runs it with the shipped files."""
from math import radians, cos, sin, hypot, pi, atan2, degrees
import numpy as np
from mathutils import Matrix, Quaternion, Vector as V
from mathutils.bvhtree import BVHTree
import kst, pose, table
from plan import *

b3 = lambda q: V((q["x"], q["z"], q["y"] + DECK)); d3 = lambda q: V((q["x"], q["z"], q["y"]))
F = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))
DOORS = {"Hold door": GATE["slide"], "Cell door": -CELLDOOR["slide"], "Toilet door": -WC["slide"]}


def run(mesh, outside, inner, plan, report, whole):
    rig = table.rig(plan)
    hull(inner, outside, report)
    tree, _ = whole(mesh, plan, ramp=1.0, door=1.0, open=DOORS)
    M = pose.solve(rig, ramp=1.0, door=1.0, open=DOORS)
    walls = Boxes(plan, M)
    walk(tree, walls, report); reach(tree, plan, rig, report); sight(mesh, plan, report, whole); lamps(mesh, plan, report, whole); plates(mesh, plan, report, whole); lifted(inner, plan, report); furniture(inner, plan, report)


def fitted(q, points, outside):
    """An inset in the lining can end inside a plate or against glass. Require the matching skin at every seat."""
    x, y, z = points.T
    target = points.copy()
    face = lambda key: kst.FINISH[key]["name"]
    room, finish = q["path"], q["finish"]
    # kst.pack rounds coordinates to five decimals. A fit must match within one packed step.
    step = .00001
    if finish == face("hrib") and room in ("Dray/Hold inside", "Dray/Lock inside"):
        # The hold ribs and port lock ceiling moulding land in the sealed sheet.
        path, material = "Dray/Hold skin", "slate2"
        target[:, 0] = np.sign(x) * 2.442
        if room == "Dray/Hold inside":
            bays = np.maximum(HOLD[0] + .095, np.linspace(HOLD[0], LOCK[1], 15)[:12])
            at_rib = np.min(abs(y[:, None] - bays), axis=1) <= .085 / 2 + step
            fit = at_rib & (abs(x) <= 2.314 + .198 / 2 + step) & (abs(z - 2.69) <= 2.86 / 2 + step)
        else:
            fit = (x >= -2.434 - step) & (x < 0) & (y >= LOCK[0] - step) & (y <= 7.851 + step) & (z >= 4.016 - step) & (z <= 4.060 + step)
    elif room == "Dray/Lock inside" and finish == face("hrubber"):
        # The two bellows folds bottom over the shelf under the sprung joint.
        path, material = "Dray/Hold roof", "graphite"
        target[:, 2] = 1.402
        skirt = .05 + .006
        fit = (y >= LOCK[1]) & (y < CELL_Y[0]) & (z >= PASS["z"][0] + .02 - skirt - step)
        fit &= (x >= PASS["x"][0] - .055 - skirt - step) & (x <= PASS["x"][1] + .055 + skirt + step)
    elif finish == face("crubber") and room in ("Dray/Cell inside", "Dray/Cab inside"):
        # Both side window sleeves stop 36 mm into the plate. The glass is recessed 34 mm.
        path, material = "Dray/Cab", "glass"
        (a, lo), (b, hi) = (CELL if room == "Dray/Cell inside" else RING)[1:3]
        slope = (b - a) / (hi - lo)
        width = a + (z - lo) * slope
        target[:, 0] = np.sign(x) * (width - .034 * hypot(1, slope))
        fit = (z >= lo) & (z <= hi) & (abs(x) <= width - .036 * hypot(1, slope) + step)
    elif room == "Dray/Toilet inside" and finish == face("trim"):
        # The mirror stands upright against a leaning plate.
        path, material = "Dray/Cab", "armour2"
        width, height = np.array(CELL).T
        target[:, 0] = -np.interp(z, height, width)
        fit = (x >= -1.405 - step) & (x < 0) & (y >= 10.849 - step) & (y <= 11.210 + step) & (z >= CAB + 1.10 - step) & (z <= CAB + 1.76 + step)
    else:
        return np.zeros(len(points), dtype=bool)
    skin = [m["v"][m["ix"]] for m in outside if m["path"] == path and m["finish"] == face(material) and m["parent"] == q["parent"]]
    backed = np.zeros(len(points), dtype=bool)
    if skin: backed[fit] = on_skin(target[fit], np.concatenate(skin), step)
    return backed


def on_skin(points, triangles, step):
    """Check the actual triangles so a hole, a missing window or a detached panel fails."""
    hit = np.zeros(len(points), dtype=bool)
    lo, hi = triangles.min(1) - step, triangles.max(1) + step
    for start in range(0, len(points), 128):
        # Limit temporary bounds tests on panels subdivided for wear.
        x, y, z = points[start:start + 128].T[:, :, None]
        mask = (lo[:, 0] <= x) & (x <= hi[:, 0])
        mask &= (lo[:, 1] <= y) & (y <= hi[:, 1])
        mask &= (lo[:, 2] <= z) & (z <= hi[:, 2])
        i, j = np.nonzero(mask)
        p = points[start + i]
        a, b, c = triangles[j].transpose(1, 0, 2)
        n = np.cross(b - a, c - a)
        length = np.linalg.norm(n, axis=1)
        inside = (length > 0) & (abs(((p - a) * n).sum(1)) <= step * length)
        for u, v in ((a, b), (b, c), (c, a)):
            inside &= (np.cross(v - u, p - u) * n).sum(1) >= -1e-10 * length**2
        hit[start + i[inside]] = True
    return hit


def hull(inner, outside, report):
    """Every vertex stays inside the skin that the outside drew, with the wall's own thickness to spare."""
    cell = [(a - .1, z) for a, z in CELL]; shell = [(x - .06, z) for x, z in RING]                     # the posts sink into the plates
    def half(z, prof):
        return np.interp(z, [p[1] for p in prof], [p[0] for p in prof])
    worst, seated = {}, 0
    for q in inner:
        if q["parent"] in ("Crew door", "Ramp bridge", "Ramp inner"): continue
        p = q["v"]; x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]
        hold = y < 7.91; stair = (y >= 7.91) & (y < 12.72); cab = y >= 12.72
        out = np.zeros(len(p))
        # Limit the opening to the crew door casing below the ceiling moulding.
        frame = (p[:, 0] < 0) & (x < WALL) & (y > DOOR["y"][0] - .1) & (y < DOOR["y"][1] + .1)
        frame &= (z >= DOOR["z"][0] - .1) & (z <= DOOR["z"][1] + .17) & (q["path"] == "Dray/Lock inside")
        pane = ((abs(y - 10.54) < .36) | (abs(y - 11.955) < .52)) & (abs(z - 4.03) < .42)
        out[hold] = np.maximum.reduce([x[hold] - 2.40, 1.170 - z[hold], z[hold] - np.interp(x[hold], (2.15, 2.40), (4.36, 4.115)), -8.405 - y[hold]])
        out[stair] = np.maximum.reduce([x[stair] - np.where(z[stair] < 2.40, 1.25, half(z[stair], cell)), np.interp(y[stair], (8.60, 9.90, 9.91), (1.43, 2.30, 2.345)) - z[stair], z[stair] - 4.99])
        out[cab] = np.maximum.reduce([x[cab] - half(z[cab], shell), 2.20 - z[cab], z[cab] - 5.0])
        out[frame | (y < HOLD[0] + .04)] = 0
        if q["path"] == "Dray/Cell inside": out[pane & stair] -= .05
        suspect = np.flatnonzero(out > .004)
        if not len(suspect): continue
        mounted = fitted(q, p[suspect], outside)
        seated += mounted.sum()
        failed = suspect[~mounted]
        if len(failed):
            i = failed[out[failed].argmax()]
            worst[q["path"] + " " + q["finish"], q["parent"]] = (round(float(out[i]), 4), tuple(p[i].round(4)))
    for k, v in worst.items(): print("   outside the wall:", k, v)
    report(not worst, f"wall fit, {seated} trim vertices backed by the skin, {len(worst)} groups outside")
    points = np.unique(np.concatenate([q["v"][q["v"][:, 1] > 14] for q in inner]), axis=0)
    if not len(points):
        report(False, "nose lining has no vertices ahead of 14 m")
        return
    clearance = nose_clearance(points)
    i = clearance.argmin()
    report(clearance[i] > .02, f"nose lining clearance {clearance[i] * 1000:.2f} mm at {points[i].round(4)}")


def nose_clearance(points):
    """Signed distance to the four-corner panes drawn by hull.facet. Both halves are mirrors."""
    p = points.copy()
    p[:, 0] = abs(p[:, 0])
    width, height = np.array(RING).T
    half, front, corner = np.array(FACE).T
    x, y, z = p.T
    edge, seam, nose, side = [np.interp(z, height, r) for r in (width, half, front, corner)]
    inside = y <= nose - (nose - side) * np.maximum(0, x - seam) / (edge - seam)
    centre = np.column_stack((np.zeros_like(height), front, height))
    post = np.column_stack((half, front, height))
    outer = np.column_stack((width, corner, height))
    distance = np.full(len(p), np.inf)
    for left, right in ((centre, post), (post, outer)):
        for a, b, c, d in zip(left, right, right[1:], left[1:]):
            # At each height the pane is a segment. Bisect along its slope to find the nearest segment.
            lo, hi = np.zeros((len(p), 1)), np.ones((len(p), 1))
            for _ in range(26):  # less than 0.1 micrometre across the longest edge
                v = (lo + hi) * .5
                start = a + v * (d - a)
                span = b + v * (c - b) - start
                u = np.clip(((p - start) * span).sum(1) / (span * span).sum(1), 0, 1)[:, None]
                gap = p - start - u * span
                above = (gap * ((1 - u) * (d - a) + u * (c - b))).sum(1)[:, None] > 0
                lo, hi = np.where(above, v, lo), np.where(above, hi, v)
            distance = np.minimum(distance, np.linalg.norm(gap, axis=1))
    # Compare at the search resolution so a point exactly on the limit still fails.
    return np.where(inside, distance, -distance).round(7)


class Boxes:
    """The table's colliders as the game would hold them, for a capsule to push against."""
    def __init__(self, plan, M):
        self.c, self.R, self.h, self.names = [], [], [], []
        for b in plan["colliders"]:
            if b["shape"] != "box": continue
            m = M.get(b["body"], Matrix()); R = Quaternion([b["rotation"][k] for k in "wxyz"]).to_matrix(); R = m.to_3x3() @ (F @ R)
            self.c.append(tuple(m @ b3(b["center"]))); self.R.append(np.array(R)); self.h.append([b["size"][k] / 2 for k in "xyz"]); self.names.append(b["name"])
        self.c, self.R, self.h = map(np.array, (self.c, self.R, self.h))

    def near(self, p, skip=()):
        q = np.einsum("nij,ni->nj", self.R, np.array(p) - self.c); d = np.linalg.norm(np.maximum(np.abs(q) - self.h, 0), axis=1)
        i = d.argmin(); return d[i], self.names[i]


def capsule(floor, tall=SUIT["tall"], r=SUIT["r"], step=SUIT["step"]):
    """Centres of spheres up the body, above what the pilot steps over."""
    return [floor + step + r + (tall - step - 2 * r) * k / 6 for k in range(7)]


ROUTES = {
    "crew door to the bench": [(-2.0, 6.5, DECK), (-.4, 6.5, DECK), (1.05, 6.4, DECK)],
    "bench to the power board": [(1.05, 6.4, DECK), (1.05, 7.25, DECK)],
    "lock to the hold": [(0, 6.3, DECK), (0, 3.9, DECK), (.15, 3.0, DECK), (.15, -7.9, DECK)],
    "to a suit": [(-.6, 6.0, DECK), (-1.35, 5.75, DECK)],
    # Aim for the aisle while still on the stairs. Its centre is starboard of the lower doorway.
    "up the steps to the crew": [(0, 6.6, DECK), (.065, 7.6, DECK), (.17, 9.95, CAB), (.17, 10.2, CAB)],
    "past the galley to the seat": [(.17, 10.2, CAB), (.17, 11.5, CAB), (.02, 12.0, CAB), (0, 13.05, CAB), (-.05, 13.20, CAB)],
    "into the utility room": [(.17, 10.795, CAB), (-.236, 10.795, CAB), (-.66, 10.74, CAB), (-.88, 10.45, CAB), (-.75, 10.12, CAB)],
    "to the table": [(.17, 10.0, CAB), (.30, 9.95, CAB)],
}


def walk(tree, walls, report):
    r = SUIT["r"]
    for name, pts in ROUTES.items():
        side, solid, low, rise, prev, at, who = 9, 9, 9, 0, None, None, ""
        for a, b in zip(pts, pts[1:]):
            a, b = V(a), V(b); m = max(1, int((b - a).length / .04))
            for i in range(m + 1):
                p = a.lerp(b, i / m)
                hits = [tree.ray_cast(V((p.x + dx, p.y + dy, p.z + .55)), V((0, 0, -1)))[0] for dx, dy in ((0, 0), (.12, 0), (-.12, 0), (0, .12), (0, -.12))]
                f = max(h.z for h in hits if h)
                if prev is not None: rise = max(rise, abs(f - prev))
                prev = f; up = tree.ray_cast(V((p.x, p.y, f + .5)), V((0, 0, 1)))[0]; low = min(low, up.z - f if up else 9)
                for z in capsule(f):
                    c = (p.x, p.y, z); d = tree.find_nearest(V(c))
                    if d[3] < side: side, at = d[3], tuple(round(v, 2) for v in d[0])
                    e, n = walls.near(c)
                    if e < solid: solid, who = e, n
        report(side >= r and solid >= r and low >= SUIT["tall"] + .02 and rise <= SUIT["step"], f"inside, {name}: side room {side:.2f} m to the mesh at {at}, {solid:.2f} m to the collider {who}, of {r}; headroom {min(low, 9):.2f} m, largest step {rise:.2f} m")


STAND = [(x, y, DECK) for x in np.arange(-1.8, 1.81, .15) for y in np.arange(-8.0, 7.41, .15)] + [(x, y, CAB) for x in np.arange(-1.05, .56, .1) for y in np.arange(9.65, 13.56, .1)] + [(x, 7.79 + .28 * i, DECK + .2 * (i + 1)) for x in (-.13, .065, .26) for i in range(7)]


def reach(tree, plan, rig, report):
    """Shoulder to grip, from any free place to stand in the same room, or from the pilot's seat for what the pilot flies with. A pilot bends twenty centimetres over the bench."""
    r, l = SUIT["r"], SUIT["reach"]; sx, sz = SUIT["shoulder"]
    free = np.array([p for p in STAND if all(tree.find_nearest(V((p[0], p[1], z)))[3] >= r for z in capsule(p[2]))])
    seat = V((SEAT[0], SEAT[1] - .10, CAB + 1.00)); far, seated, bad = 0, 0, []
    lean = {"lever", "switch", "button", "knob", "cover", "seat"}
    for t in plan["touch"]:
        g = b3(t["grip"]); d = np.linalg.norm(free - np.array(g), axis=1) if len(free) else np.array([9])
        q = free[(np.abs(free[:, 0] - g.x) < 1.6) & (np.abs(free[:, 1] - g.y) < 1.6) & (free[:, 2] - .1 < g.z)]
        flat = np.maximum(0, np.hypot(q[:, 0] - g.x, q[:, 1] - g.y) - sx) if len(q) else np.array([9.0]); stand = np.hypot(flat, q[:, 2] + sz - g.z).min() if len(q) else 9
        crouch = np.hypot(flat, np.maximum(0, np.abs(q[:, 2] + 1.02 - g.z) - .28)).min() if len(q) else 9         # bend the knees or stretch for the low and the high
        best = min(stand, crouch) - (.20 if t["kind"] in ("tool", "switch", "door2") and g.x > 1.5 else 0); fly = g.y > 13.75 and abs(g.x) < 1.1 and g.z > CAB
        if fly:
            s = V((sx if g.x > 0 else -sx, seat.y, seat.z)); a = (g - s).length; best = a - (.32 if t["kind"] in lean else 0); seated = max(seated, best)      # the belts let a pilot lean this far for what waits
        else: far = max(far, best)
        if best > l: bad.append((t["name"], round(best, 2)))
    for b in bad: print("   out of reach:", b)
    report(not bad, f"{len(plan['touch'])} controls are within {l} m of the shoulder: farthest standing {far:.2f} m, farthest seated {seated:.2f} m")


def sight(mesh, plan, report, whole):
    E = V(EYE)
    tree, _ = whole(mesh, plan)
    # Aim at points of each pane and see whether anything but the glass is in the way
    N = lambda i, s: V((s * FACE[i][0], FACE[i][1], RING[i][1])); C = lambda i, s: V((s * RING[i][0], FACE[i][2], RING[i][1]))
    panes = {"at the feet": ([N(0, -1), N(0, 1), N(1, 1), N(1, -1)], (.10, .90, .12, .90)), "ahead": ([N(1, -1), N(1, 1), N(2, 1), N(2, -1)], (.10, .90, .10, .90)),
             "low port": ([N(0, -1), C(0, -1), C(1, -1), N(1, -1)], (.15, .85, .15, .87)), "low starboard": ([N(0, 1), C(0, 1), C(1, 1), N(1, 1)], (.15, .85, .15, .87)),
             "port quarter": ([N(1, -1), C(1, -1), C(2, -1), N(2, -1)], (.12, .88, .10, .90)), "starboard quarter": ([N(1, 1), C(1, 1), C(2, 1), N(2, 1)], (.12, .88, .10, .90))}
    seen = {}
    for n, (q, (u0, u1, v0, v1)) in panes.items():
        ok = 0
        for i in range(21):
            for j in range(21):
                u, v = u0 + (u1 - u0) * i / 20, v0 + (v1 - v0) * j / 20; p = q[0].lerp(q[1], u).lerp(q[3].lerp(q[2], u), v); d = p - E
                h = tree.ray_cast(E, d.normalized(), d.length - .11); ok += h[0] is None
        seen[n] = ok / 441
    report(seen["at the feet"] > .70 and seen["ahead"] > .93, "from the pilot's eye the panes are open: " + ", ".join(f"{k} {100 * v:.0f} percent" for k, v in seen.items()))
    # Down the glass at the feet, how near the bow is the ground visible?
    near = 99
    for i in range(60):
        a = radians(20 + i); d = V((0, cos(a), -sin(a))); o, clear = E.copy(), True
        while True:                                                             # glass lets the ray on
            h = tree.ray_cast(o, d, 60)
            if h[0] is None: break
            if abs((h[0] - N(0, 1)).dot(((N(0, 1) - N(0, -1)).cross(N(1, 1) - N(0, 1))).normalized())) < .06 and N(0, 1).z < h[0].z < N(1, 1).z: o = h[0] + d * .01; continue
            clear = False; break
        if clear: near = min(near, EYE[1] + EYE[2] / (sin(a) / cos(a)))
    report(near < 19.0, f"the pilot sees level ground from {near - 17.16:.1f} m ahead of the bumper, which hides the rest")
    bad = []
    for s in plan["screens"]:
        if s["body"] != "Cab" or s["center"]["z"] < 14: continue
        c, n = b3(s["center"]), d3(s["normal"]); d = E - c; tilt = degrees(n.angle(d))
        pts = [c + d3(s["right"]) * s["width"] * .45 * a + d3(s["up"]) * s["height"] * .45 * b for a in (-1, 0, 1) for b in (-1, 0, 1)]
        shut = sum(tree.ray_cast(E, (p - E).normalized(), (p - E).length - .02)[0] is not None for p in pts)
        if shut or tilt > 30: bad.append((s["name"], shut, round(tilt)))
    report(not bad, f"every screen in the cab faces the eye with nothing in front {bad}")


def lamps(mesh, plan, report, whole):
    t, _ = whole(mesh, plan); bad = [l["label"] for l in plan["lamps"] if l["room"] and t.find_nearest(b3(l["position"]))[3] > .02]
    report(not bad, f"{sum(bool(l['room']) for l in plan['lamps'])} lamps inside sit on their lenses {bad}")


def plates(mesh, plan, report, whole):
    """Nothing of the ship stands out over the glass of a touch plate. The game mounts them, with the sizes in TouchPlate.cs: 92 mm high, 20 mm and 72 for each field wide, 6 mm proud."""
    t, _ = whole(mesh, plan); bad = []
    sites = [(q["name"], b3(q["center"]), d3(q["normal"]), d3(q["up"]), len(q["fields"])) for q in plan["touchPlates"]] + [(o["name"], b3(q["position"]), d3(q["normal"]), V((0, 0, 1)), 1) for o in plan["openings"] for q in o["panels"]]
    for name, c, n, u, fields in sites:
        r = u.cross(n); hit = [t.ray_cast(c + r * (i / 20 - .5) * (.020 + .072 * fields) + u * (j / 20 - .5) * .092 + n * .15, -n, .144)[0] for i in range(21) for j in range(21)]
        over = sum(h is not None for h in hit)
        if over: bad.append((name, f"{100 * over / len(hit):.0f} percent"))
    report(not bad, f"the glass of {len(sites)} touch plates lies free {bad}")


def lifted(inner, plan, report):
    """The game lifts both pairs of screens beside the window, corner by corner: DrayBinnacle.cs takes what lies inside Housing and leaves the rest. A part that reaches out of that box is torn."""
    P = np.concatenate([q["v"][:, :3] for q in inner if q["parent"] == "Cab"]); S = {q["name"]: q for q in plan["screens"]}; bad = []
    for side in ("port", "starboard"):
        a, b = S[f"Screen {side} 1"], S[f"Screen {side} 2"]; q = P - np.array((b3(a["center"]) + b3(b["center"])) / 2)
        x, y, z = abs(q @ np.array(d3(a["right"]))), q @ np.array(d3(a["up"])), -(q @ np.array(d3(a["normal"])))
        box = np.where(z < .012, (z > -.03) & (x < .2745) & (abs(y) < .1305), (z < .0635) & (x < .2785) & (y > -.171) & (y < .1355))
        arm = (x < .05) & (y < -.07); out = (x < .30) & (y > -.10) & (y < .16) & (z > -.05) & (z < .10) & ~arm & ~box       # further down stands the console, which stays
        if out.any(): bad.append((side, int(out.sum()), "corners"))
    report(not bad, f"nothing on the two pairs of screens reaches out of the box that the game lifts {bad}")


def furniture(inner, plan, report):
    """What stands in a pilot's way must have a collider. Samples of the parked mesh below head height, against the boxes."""
    M = pose.solve(table.rig(plan)); walls = Boxes(plan, M); out, worst, n, who = 0, (0, None, ""), 0, {}
    for q in inner:
        if not len(q["v"]) or any(w in q["finish"] for w in ("Linen", "Wool", "Graphite", "Headlining", "Nitrile")) or q["parent"].startswith("Hoist"): continue
        v = q["v"][:: max(1, len(q["v"]) // 60)]
        for p in v:
            x, y, z = map(float, p); floor = DECK if y < 7.65 else CAB if y > 9.61 else 9
            if not floor + .35 < z < floor + 1.75: continue
            n += 1; d, w = walls.near((x, y, z))
            if d > .16: out += 1; w = (round(x, 1), round(y, 1), round(z, 1)); who[w] = who.get(w, 0) + 1
            if d > worst[0]: worst = (d, tuple(round(c, 2) for c in (x, y, z)), q["path"] + " " + q["parent"])
    for w, c in sorted(who.items(), key=lambda q: -q[1])[:12]: print("   no collider near", w, c)
    report(out / max(1, n) < .02, f"colliders cover what stands in the way: {100 * out / max(1, n):.1f} percent of {n} samples lie more than 16 cm outside, worst {worst[0]:.2f} m at {worst[1]} {worst[2]}")
