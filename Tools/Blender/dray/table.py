"""Everything the engineer needs as data. Written as Resources/DrayPlan.json in the game frame.

Game frame: X starboard, Y up from the hold floor, Z ahead, metres and kilograms. Vectors are {x, y, z} and
rotations {x, y, z, w}, so Unity's JsonUtility reads the file into plain structs. The check reads it back.
"""
import json
from math import cos, radians, sin
import numpy as np
from mathutils import Matrix, Vector as V
from plan import *
import kst


def vec(p):
    return dict(zip("xyz", (round(float(c) + 0.0, 4) for c in ship(p))))


def way(d):
    return dict(zip("xyz", (round(float(c) + 0.0, 5) for c in (d[0], d[2], d[1]))))


def turn(R):
    """Rotation of a box whose build frame axes are the columns of R. One axis flips to stay a rotation in the mirrored frame, which a box cannot tell."""
    F = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))
    m = F @ R
    if m.determinant() < 0: m.col[0] = -m.col[0]
    q = m.to_quaternion().normalized()
    return dict(x=round(q.x, 6), y=round(q.y, 6), z=round(q.z, 6), w=round(q.w, 6))


FLAT = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))                     # box axes that come out as game X, Y, Z


def box(name, x1, x2, y1, y2, z1, z2, body="", use="solid"):
    lo, hi = [min(p) for p in ((x1, x2), (y1, y2), (z1, z2))], [max(p) for p in ((x1, x2), (y1, y2), (z1, z2))]
    c, s = [(a + b) / 2 for a, b in zip(lo, hi)], [b - a for a, b in zip(lo, hi)]
    return dict(name=name, shape="box", center=vec(c), size=way(s), rotation=dict(x=0, y=0, z=0, w=1), body=body, use=use, room="")


def plate(name, quad, t, inward, body="", use="solid"):
    """Slanted box on a quad. t thick, behind its outer face."""
    q = [V(p) for p in quad]
    u = ((q[1] - q[0]) + (q[2] - q[3])).normalized()
    n = (q[1] - q[0]).cross(q[3] - q[0]) + (q[2] - q[1]).cross(q[3] - q[1]); n.normalize()
    if n.dot(V(inward) - sum(q, V()) / 4) > 0: n = -n
    v = n.cross(u).normalized()
    a, b = [p.dot(u) for p in q], [p.dot(v) for p in q]
    c = u * (min(a) + max(a)) / 2 + v * (min(b) + max(b)) / 2 + n * (sum(p.dot(n) for p in q) / 4 - t / 2)
    size = (max(a) - min(a), max(b) - min(b), t)
    R = Matrix((u, v, n)).transposed()
    return dict(name=name, shape="box", center=vec(c), size=dict(x=round(size[0], 4), y=round(size[1], 4), z=round(size[2], 4)), rotation=turn(R), body=body, use=use)


def capsule(name, a, b, r, body="", use="solid"):
    a, b = V(a), V(b); d = (b - a).normalized(); s = d.cross(V((0, 0, 1)) if abs(d.z) < .9 else V((1, 0, 0))).normalized()
    return dict(name=name, shape="capsule", center=vec((a + b) / 2), size=dict(x=r, y=round((b - a).length + 2 * r, 4), z=r), rotation=turn(Matrix((s, d, s.cross(d))).transposed()), body=body, use=use)


def colliders(rooms):
    """Boxes and capsules only: the landing solver keeps mesh hits for terrain. The rooms list their own furniture."""
    H0, H1 = HOLD; L0, L1 = LOCK; T = .12
    dy0, dy1 = DOOR["y"]; out = []
    add = lambda *a, **k: out.append(box(*a, **k))
    # Decks
    add("Hold deck", -CLEAR, CLEAR, H0 - .24, L0, DECK - .14, DECK, use="floor"); add("Lock deck", -CLEAR, CLEAR, L0, L1, DECK - .14, DECK, use="floor")
    add("Crew deck", -1.24, 1.24, 9.61, CAB_Y, CAB - .10, CAB, body="Cab", use="floor"); add("Cab deck", -1.42, 1.42, CAB_Y, 14.95, CAB - .10, CAB, body="Cab", use="floor")
    # Hold and lock walls
    add("Hold wall starboard", CLEAR, 2.52, H0, L1, DECK - .1, CEIL + .1)
    add("Hold wall port", -CLEAR, -2.52, H0, dy0, DECK - .1, CEIL + .1); add("Lock wall port, ahead of the door", -CLEAR, -2.52, dy1, L1, DECK - .1, CEIL + .1); add("Lock wall port, over the door", -CLEAR, -2.52, dy0, dy1, DOOR["z"][1], CEIL + .1)
    add("Hold ceiling", -CLEAR, CLEAR, H0, L1, CEIL, 4.46)
    out += [dict(box(n, x1, x2, y1, y2, z1, z2, body, use), room=room) for n, x1, x2, y1, y2, z1, z2, body, use, room in rooms.blocks]
    y = RAMP["y"] + .24
    for s, n in ((1, "starboard"), (-1, "port")):
        add(f"Stern post {n}", s * 1.995, s * 2.60, y - .36, y + .02, .93, 4.50)
    add("Stern header", -1.995, 1.995, y - .36, y + .02, 4.155, 4.50)
    # Shell of the crew cell and cab as slanted plates
    mid = (0, 11.8, 3.7)
    for s, n in ((1, "starboard"), (-1, "port")):
        for i, part in enumerate(("lower", "side", "upper")):
            q = [(s * CELL[i][0], CELL_Y[0], CELL[i][1]), (s * CELL[i][0], CAB_Y, CELL[i][1]), (s * CELL[i + 1][0], CAB_Y, CELL[i + 1][1]), (s * CELL[i + 1][0], CELL_Y[0], CELL[i + 1][1])]
            out.append(plate(f"Cell {part} {n}", q, T, mid, "Cab"))
            F = lambda k: (s * FACE[k][0], FACE[k][1], RING[k][1]); C = lambda k: (s * RING[k][0], FACE[k][2], RING[k][1]); B = lambda k: (s * RING[k][0], CAB_Y, RING[k][1])
            out.append(plate(f"Cab {part} {n}", [B(i), C(i), C(i + 1), B(i + 1)], T, mid, "Cab")); out.append(plate(f"Cab corner {part} {n}", [C(i), F(i), F(i + 1), C(i + 1)], T, mid, "Cab"))
            if s > 0:
                G = lambda k: (-FACE[k][0], FACE[k][1], RING[k][1]); out.append(plate(f"Cab front {part}", [G(i), F(i), F(i + 1), G(i + 1)], T, mid, "Cab"))
    out.append(box("Cell roof", -1.20, 1.20, CELL_Y[0], CAB_Y, CREW_CEIL, 5.06, "Cab")); out.append(box("Cab roof", -1.32, 1.32, CAB_Y, 14.60, CREW_CEIL, 5.21, "Cab"))
    out.append(box("Cab nose pan", -.95, .95, 14.95, 15.40, 2.17, 2.45, "Cab"))
    # Parts that move
    y1, z1, top = RAMP["y"], RAMP["z"], RAMP["z"] + RAMP["l"][0]          # shut: the inner leaf stands, the outer one hangs behind it
    for n, y, a, b in (("inner", 1, z1, top), ("outer", -1, top - RAMP["l"][1], top)):
        out.append(box(f"Ramp {n} leaf", -RAMP["half"], RAMP["half"], y1, y1 + y * (RAMP["pin"] + .014), a, b, f"Ramp {n}", "floor"))
        for s in (1, -1): out.append(box(f"Ramp {n} curb", s * RAMP["clear"], s * RAMP["half"], y1 + y * RAMP["pin"], y1 + y * (RAMP["pin"] + .075), a + (.16 if y > 0 else 0), b, f"Ramp {n}"))
    out.append(box("Ramp toe", -RAMP["half"], RAMP["half"], y1 - RAMP["pin"] + .055, y1 - RAMP["pin"] + .012, top - RAMP["l"][1] - RAMP["toe"], top - RAMP["l"][1], "Ramp toe", "floor"))
    out.append(box("Crew door", -2.40, -2.56, dy0 + .055, dy1 - .055, DOOR["z"][0], DOOR["z"][1] + .06, "Crew door"))
    S = STAIR; a, b = V((S["x"] - .10 + .12, S["y"], S["top"] + .02)), V((S["x"] - .10 - S["run"] - .12, S["y"], .05)); d = (b - a).normalized(); up = d.cross(V((0, 1, 0))).normalized(); up = up if up.z > 0 else -up
    w = V((0, S["half"], 0)); out.append(plate("Stair slope", [a - w, a + w, b + w, b - w], .06, (a + b) / 2 - up, "Stair", "floor"))
    # The drawn rail ends a hand above the lowest tread and nowhere stands higher than this.
    b = b - d * .29
    for s in (1, -1): out.append(plate("Stair rail", [a + w * s * 1.11 + up * .10, b + w * s * 1.11 + up * .10, b + w * s * 1.11 + up * .55, a + w * s * 1.11 + up * .55], .04, (a.x, S["y"], 1), "Stair"))
    for L in LEGS:
        n = L["name"]; out.append(box(f"Leg box {n}", L["x"] - .31, L["x"] + .31, L["y"] - .31, L["y"] + .31, L["low"], L["top"]))
        out.append(box(f"Leg tube {n}", L["x"] - .28, L["x"] + .28, L["y"] - .28, L["y"] + .28, .98, L["low"] + .4, f"Leg tube {n}")); out.append(capsule(f"Leg piston {n}", (L["x"], L["y"], .55), (L["x"], L["y"], 1.05), .15, f"Leg piston {n}"))
        out.append(box(f"Leg foot {n}", L["x"] - FOOT["radius"] * .90, L["x"] + FOOT["radius"] * .90, L["y"] - FOOT["radius"] * .90, L["y"] + FOOT["radius"] * .90, 0, .16, f"Leg foot {n}"))
    for i, (cx, cy, s) in enumerate(STATIONS):
        out.append(box(f"Spreader {i + 1}", cx - 1.10, cx + 1.10, cy - 1.85, cy + 1.85, SPREADER["low"], SPREADER["high"], f"Spreader {i + 1}"))
    for s, n in ((1, "starboard"), (-1, "port")):
        for a, b, r in ((.30, 1.2, .62), (1.2, 2.5, 1.0), (2.5, 4.08, 1.30)): out.append(box(f"Bell {n}", s * NAC["x"] - r * .92, s * NAC["x"] + r * .92, BELL["pivot"] - a, BELL["pivot"] - b, NAC["z"] - r * .92, NAC["z"] + r * .92, f"Bell {n}"))
    # What a walking pilot can bump into outside
    for s, n in ((1, "starboard"), (-1, "port")):
        add(f"Keel rail {n}", s * .93, s * 1.17, L1, 16.36, 1.02, 1.42)
        add(f"Cell fairing {n}", s * 1.24, s * 1.90, 8.76, 12.56, 2.33, 2.98, body="Cab"); add(f"Ramp ram {n}", s * 2.62, s * 2.86, -8.72, -6.54, 1.32, 1.66)
        # The kerb along the walls stops at the crew door, or a pilot trips over it on the way in.
        for part, y0, y1, z in ((("", H0, L1, 1.48),) if s > 0 else ((", aft of the door", H0, dy0, 1.48), (", in the door", dy0, dy1, DECK), (", ahead of the door", dy1, L1, 1.48))):
            add(f"Sill {n}{part}", s * 2.12, s * 2.66, y0, y1, .93, z)
        for L in LIFT:
            if L["s"] == s: out.append(capsule(f"Lift unit {L['name']}", (L["x"], L["y"], L["exit"] + L["r"]), (L["x"], L["y"], L["top"] - L["r"] * .5), L["r"], ""))
    add("Bumper", -2.21, 2.21, 16.05, 17.16, .98, 1.70); add("Keel cross members", -.93, .93, L1, 15.02, 1.05, 1.45)
    out += [dict(plate(name, quad, depth, behind, body), room=room) for name, quad, depth, behind, body, room in rooms.faces]
    for c in out: c.setdefault("room", "")
    return out


def free(name, blocks, boxes):
    """Air in a room: its boxes less the furniture that stands in them, in cubic metres."""
    over = lambda a, b: max(0.0, min(a[1], b[1]) - max(a[0], b[0]))
    total = sum((q[1] - q[0]) * (q[3] - q[2]) * (q[5] - q[4]) for q in boxes)
    for n, x1, x2, y1, y2, z1, z2, body, use, room in blocks:
        if "bulkhead" in n or "door leaf" in n: continue
        s = [sorted(p) for p in ((x1, x2), (y1, y2), (z1, z2))]
        total -= sum(over(s[0], q[0:2]) * over(s[1], q[2:4]) * over(s[2], q[4:6]) for q in boxes) * (.55 if use == "solid" and any(w in n for w in ("Plant", "Wardrobe", "locker", "Bunk", "Galley")) else 1)      # a cupboard is half air
    return round(total, 1)


REGIONS = [("Bumper", -2.3, 2.3, 15.98, 17.4, .8, 2.0), ("Keel", -2.0, 2.0, 12.72, 15.98, .8, 2.10), ("Keel aft", -2.0, 2.0, 7.95, 12.72, .8, 2.10),
           ("Cab nose", -1.2, 1.2, 15.40, 17.0, 2.10, 4.72), ("Cab", -1.8, 1.8, 12.72, 15.40, 2.10, 5.10), ("Cab brow", -2.0, 2.0, 12.72, 16.9, 4.72, 5.6),
           ("Cell", -1.72, 1.72, 7.95, 12.72, 2.30, 5.40), ("Cell lockers", -2.1, 2.1, 8.70, 12.72, 2.30, 3.05),
           ("Hold low", -2.72, 2.72, -8.40, 7.95, .8, 2.60), ("Hold high", -2.72, 2.72, -8.40, 7.95, 2.60, 4.30), ("Hold roof", -2.35, 2.35, -8.40, 7.75, 4.30, 4.78),
           ("Stern frame", -2.90, 2.90, -8.95, -8.40, .8, 4.60),
           ("Fore frame centre", -2.45, 2.45, 7.70, 9.10, 4.70, 6.60), ("Brow", -3.4, 3.4, 7.70, 9.15, 6.4, 7.40), ("Fore frame starboard", 2.45, 5.8, 7.70, 9.10, 4.45, 6.35), ("Fore frame port", -5.8, -2.45, 7.70, 9.10, 4.45, 6.35),
           ("Fore leg starboard", 4.55, 5.55, 7.68, 8.72, 2.4, 4.62), ("Fore leg port", -5.55, -4.55, 7.68, 8.72, 2.4, 4.62),
           ("Leg brace starboard", 4.90, 5.40, 6.2, 7.70, 3.2, 4.7), ("Leg brace port", -5.40, -4.90, 6.2, 7.70, 3.2, 4.7), ("Leg brace root starboard", 4.90, 5.50, 4.80, 6.2, 3.9, 5.5), ("Leg brace root port", -5.50, -4.90, 4.80, 6.2, 3.9, 5.5),
           ("Spine fore", -1.52, 2.0, -3.1, 7.70, 4.72, 6.80), ("Spine aft", -1.52, 2.0, -13.6, -3.1, 4.72, 6.80), ("Service walk", -2.52, -1.52, -4.6, 7.75, 6.05, 7.55)] + [
           (f"Clamp station {i + 1}", cx - (1.60 if s > 0 else 2.75), cx + (2.75 if s < 0 else 1.60), cy - 1.95, cy + 1.95, 3.9, 6.15) for i, (cx, cy, s) in enumerate(STATIONS)] + [
           q for s, n in ((1, "starboard"), (-1, "port")) for q in (
               (f"Nacelle {n}", s * 3.05, s * 6.50, -10.70, -5.60, 3.30, 6.70), (f"Engine cage {n}", s * 2.90, s * 6.56, -12.60, -10.70, 3.30, 6.70), (f"Chamber {n}", s * 3.60, s * 5.90, -14.2, -12.60, 3.9, 6.2), (f"Bell {n}", s * 3.25, s * 6.20, -16.80, -14.2, 3.5, 6.5),
               (f"Engine struts {n}", s * 1.35, s * 3.30, -12.95, -4.60, 4.30, 6.60),
               (f"Fore lift {n}", s * 2.50, s * 4.10, 7.4, 9.0, 3.35, 4.62), (f"Aft lift {n}", s * 3.95, s * 5.50, -7.95, -6.35, 2.60, 3.30), (f"Aft leg {n}", s * 5.05, s * 6.05, -11.85, -10.75, 2.2, 3.30), (f"Aft brace {n}", s * 1.2, s * 5.1, -11.80, -8.40, 2.5, 4.72))]


def sweep_boxes(points):
    """Shrink every named region onto the parked ship inside it. Feet, stair and mast wires are left out: they have their own colliders."""
    out, under = [], []
    for name, x1, x2, y1, y2, z1, z2 in REGIONS:
        lo, hi = np.array((min(x1, x2), y1, z1)), np.array((max(x1, x2), y2, z2))
        q = points[((points >= lo) & (points <= hi)).all(1)]
        if len(q) < 12: raise ValueError(f"No ship inside the region {name}")
        a, b = q.min(0), q.max(0)
        out.append(box(name, a[0], b[0], a[1], b[1], a[2], b[2], use="sweep"))
        if a[2] < 3.45: under.append(box(name + " underside", a[0] + .04, b[0] - .04, a[1] + .04, b[1] - .04, a[2], a[2] + .05, use="underside"))
    return out, under


def points(batches, skip=("Leg", "Stair", "Claw", "Fall")):
    """The parked skin as a cloud no coarser than 0.3 m. The ramp is folded first."""
    import pose
    out = []
    for (path, name, parent, mat), pivot, v, ix, _ in batches:
        if parent.startswith(skip) or path.endswith("Fasteners"): continue
        P = v[:, :3][ix].astype(float); N = np.zeros_like(P); P, _ = kst.split(P, N, .30)
        out.append((parent, np.unique(np.round(P.reshape(-1, 3), 3), axis=0)))
    return out


def park(cloud, rig):
    import pose
    M = pose.solve(rig); q = []
    for parent, p in cloud:
        m = np.array(M[parent]); q.append(p @ m[:3, :3].T + m[:3, 3])
    return np.concatenate(q)


def build(s, batches, levels, rooms, inner):
    from dray import JOIN
    cloud = park(points(batches), s.bodies)
    b0, b1 = balance(), balance(True)
    lo, hi = cloud.min(0), cloud.max(0)
    sweep, under = sweep_boxes(cloud)
    arm = lambda p: {k: round(v, 3) for k, v in dict(x=p[0], y=p[2] - b0["z"], z=p[1] - b0["y"]).items()}
    def inertia(rows, m):
        c = np.array((0, m["y"], m["z"])); I = np.zeros(3)
        for n, kg, y, z in rows:                                         # turning about X, Y and Z of the game frame: pitch, yaw, roll
            (l, w), dy, dz = SPREAD[n], y - c[1], z - c[2]
            I += kg * np.array((l * l + dy * dy + dz * dz, l * l + w * w + dy * dy, w * w + dz * dz))
        return dict(x=round(I[0]), y=round(I[1]), z=round(I[2]))
    bodies = []
    for n, b in {**s.bodies, **rooms.bodies}.items():
        r = dict(name=n, kind=b["kind"], parent=b["parent"], role=b.get("role", ""), pivot=vec(b["pivot"]), axis=way([-c for c in b["axis"]] if b["kind"] == "hinge" else b.get("axis", (0, 0, 0))), min=b.get("min", -b.get("max", 0) if b["kind"] == "ball" else 0), max=b.get("max", 0), toward=b.get("toward", ""), point=vec(b["point"]) if "point" in b else way((0, 0, 0)), mate=b.get("mate", ""), room=b.get("room", ""), step=b.get("step", 0), follows=b.get("follows", ""), rest=b.get("value", 0))
        bodies.append(r)
    port = lambda q: dict(name=q["name"], ratedKN=RATED.get(q["kind"], 0), point=vec(q["p"]), axis=way(q["d"]), radius=round(q["radius"], 3), throat=round(q["throat"], 3), body=q["body"], arm=arm(q["p"]))
    leg = lambda i, L: dict(name=L["name"], mark=f"L{corner(L)}", sole=vec((L["x"], L["y"], 0)), socket=vec((L["x"], L["y"], L["top"])), ankle=vec((L["x"], L["y"], FOOT["ankle"])), axis=way((0, 0, 1)), footRadius=FOOT["radius"], unloadedTravel=FOOT["droop"], bumpTravel=FOOT["bump"], stroke=round(FOOT["droop"] + FOOT["bump"], 3), retract=L["up"], tilt=FOOT["tilt"],
                            loadEmpty=round((b0["fore"] if L["fore"] else 1 - b0["fore"]) / 2, 3), loadFull=round((b1["fore"] if L["fore"] else 1 - b1["fore"]) / 2, 3), tube=f"Leg tube {L['name']}", piston=f"Leg piston {L['name']}", foot=f"Leg foot {L['name']}", linkUpper=f"Leg link upper {L['name']}", linkLower=f"Leg link lower {L['name']}", linkLength=LINK["l"])
    dy = DOOR["y"]
    opening = lambda name, a, b, c, size, n, travel, controls, owner, body="": dict(name=name, roomA=a, roomB=b, center=vec(c), size=way(size), normal=way(n), travel=travel, panels=[dict(position=vec(p), normal=way(n)) for p, n in controls], modelledBy=owner, body=body)
    # The game mounts the same panel beside every door, on both faces of its wall. Here is where.
    beside = GATE["x"] + .07 + .14; stern = HOLD[0] + .095
    room = lambda name, at, *boxes: dict(name=name, slot=at, freeVolume=free(name, rooms.blocks, boxes), boxes=[{k: q[k] for k in ("center", "size")} for q in (box("", *e) for e in boxes)])
    return dict(
        format="DrayPlan 1", frame="X starboard, Y up from the hold floor, Z ahead. Metres, kilograms, degrees. Parked on level ground, ramp shut.",
        ship=dict(id=3, name="Dray", role="Hauler", workingName=True, size=dict(x=round(max(hi[0], -lo[0]) * 2, 2), y=round(hi[2], 2), z=round(hi[1] - lo[1], 2)), groundY=-DECK, bow=round(hi[1], 3), stern=round(lo[1], 3), dryKg=b0["mass"], fullKg=b1["mass"], holdKg=4000, podKg=POD["gross"], stowage="3 stands, 2 vehicles, 4 clamps", sweepRadius=round(float(np.linalg.norm(cloud - (0, 0, DECK), axis=1).max()), 2)),
        mass=[dict(name=n, kg=k, position=vec((0, y, z))) for n, k, y, z in MASS], cargo=[dict(name=n, kg=k, position=vec((0, y, z))) for n, k, y, z in CARGO],
        balance=dict(centreEmpty=vec((0, b0["y"], b0["z"])), centreFull=vec((0, b1["y"], b1["z"])), foreShareEmpty=round(b0["fore"], 3), foreShareFull=round(b1["fore"], 3), inertiaEmpty=inertia(MASS, b0), inertiaFull=inertia(MASS + CARGO, b1)),
        legs=[leg(i, L) for i, L in enumerate(LEGS)],
        main=[port(q) for q in s.ports if q["kind"] == "main"], lift=[port(q) for q in s.ports if q["kind"] == "lift"], jets=[dict(port(q), side=q["side"]) for q in s.ports if q["kind"] == "jet"],
        gimbal=dict(mainDegrees=BELL["swing"], liftDegrees=LIFT[0]["swing"], trimEmpty=round(trim(), 2), trimHold=round(trim(CARGO[1:]), 2), trimPods=round(trim(CARGO[:1]), 2), trimFull=round(trim(CARGO), 2)),
        rooms=[room("Cab and cell", "Cabin", (-1.33, 1.33, 9.61, CAB_Y, CAB, CREW_CEIL), (-1.50, 1.50, CAB_Y, 15.3, CAB, CREW_CEIL), (-1.25, 1.25, 7.77, 9.61, DECK + .9, CREW_CEIL)), room("Works lock", "Engineering", (-CLEAR, CLEAR, LOCK[0], 7.70, DECK, CEIL)),
               room("Toilet", "Washroom", (-1.33, WC["x"][0], *WC["y"], CAB, CREW_CEIL), (-1.33, WC["niche"][1], WC["niche"][0], WC["y"][0], CAB, CREW_CEIL)), room("Hold", "Hold", (-CLEAR, CLEAR, HOLD[0], HOLD[1], DECK, CEIL))],
        openings=[opening("Crew door", "Works lock", "", (-2.51, sum(dy) / 2, sum(DOOR["z"]) / 2), (.10, dy[1] - dy[0], DOOR["z"][1] - DOOR["z"][0]), (-1, 0, 0), "out 0.135 m, then aft 1.24 m", [((-2.505, 7.72, DECK + 1.20), (-1, 0, 0)), ((-2.245, dy[1] + .20, DECK + 1.20), (1, 0, 0))], "outside", "Crew door"),
                  opening("Ramp", "Hold", "", (0, RAMP["y"] + .10, (DECK + 4.08) / 2), (2 * RAMP["half"], .12, 4.08 - DECK), (0, -1, 0), "see ramp.schedule", [((s * 2.42, RAMP["y"] - .36, 1.45), (0, -1, 0)) for s in (1, -1)] + [((s * 2.20, stern, DECK + 1.20), (-s, 0, 0)) for s in (1, -1)], "outside", "Ramp inner"),
                  opening("Hold door", "Hold", "Works lock", (0, sum(GATE["leaf"]) / 2, (DECK + GATE["top"]) / 2), (2 * GATE["x"], .07, GATE["top"] - DECK), (0, 1, 0), f"slides to starboard {GATE['slide']} m into a pocket", [((beside, HOLD[1], DECK + 1.20), (0, -1, 0)), ((beside, LOCK[0], DECK + 1.20), (0, 1, 0))], "inside", "Hold door"),
                  opening("Cell door", "Works lock", "Cab and cell", (sum(PASS["x"]) / 2, sum(CELLDOOR["leaf"]) / 2, sum(PASS["z"]) / 2), (PASS["x"][1] - PASS["x"][0], .045, PASS["z"][1] - PASS["z"][0]), (0, 1, 0), f"slides to port {-CELLDOOR['slide']} m behind a case", [((PASS["x"][1] + .16, 7.785, DECK + 1.20), (0, -1, 0)), ((-.500, 8.245, CAB + .42), (1, 0, 0))], "inside", "Cell door"),
                  opening("Toilet door", "Cab and cell", "Toilet", (sum(WC["x"]) / 2, sum(WC["door"]) / 2, CAB + 1.0), (.03, WC["door"][1] - WC["door"][0], 2.0), (-1, 0, 0), f"slides aft {-WC['slide']} m into a pocket", [((WC["x"][1], WC["door"][0] - .12, CAB + 1.20), (1, 0, 0)), ((WC["x"][0], WC["door"][0] - .12, CAB + 1.20), (-1, 0, 0))], "inside", "Toilet door")],
        seats=[dict(name="Pilot", position=vec((*SEAT, CAB)), eye=vec(EYE), exit=vec((0, 13.25, CAB)), yaw=0),
               dict(name="Table bench", position=vec((.94, 9.86, CAB)), eye=vec((.94, 9.84, CAB + 1.18)), exit=vec((.18, 10.0, CAB)), yaw=0), dict(name="End of the bunk", position=vec((.92, 10.98, CAB + .10)), eye=vec((.92, 11.00, CAB + 1.28)), exit=vec((.18, 11.0, CAB)), yaw=180)],
        spawn=vec((0, 6.4, DECK + .06)), bunk=dict(position=vec((.985, sum(BUNK["y"]) / 2, CAB + BUNK["top"])), head=vec((.985, BUNK["y"][1] - .27, CAB + BUNK["top"] + .10)), approach=vec((.18, 11.7, CAB))),
        hoist=dict(bridge="Hoist bridge", trolley="Hoist trolley", hook="Hoist hook", chain="Hoist chain", seatAtRest=vec(rooms.places["hoist"]["seat"]), runways=[dict(aft=vec(a), fore=vec(b)) for a, b in rooms.places["hoist"]["beams"]],
                   reachAft=round(CRANE["run"][0] + CRANE["hook"], 3), reachFore=round(CRANE["run"][1] + CRANE["hook"], 3), reachPort=CRANE["cross"][0], reachStarboard=CRANE["cross"][1], drop=HOIST["drop"], linkStep=HOIST["pitch"], maxKg=1000),
        touch=[dict(name=t["name"], label=t["label"], room=t["room"], kind=t["kind"], body=t["body"], grip=vec(t["grip"])) for t in rooms.touches],
        washroom=washroom(),
        touchPlates=[dict(name=q["name"], room=q["room"], body=q["body"], center=vec(q["p"]), normal=way(q["n"]), up=way(q["v"]), fields=q["fields"]) for q in rooms.plates],
        screens=[dict(name=q["name"], page=q["page"], room=q["room"], body=q["body"], center=vec(q["p"]), right=way(q["u"]), up=way(q["v"]), normal=way(q["n"]), width=round(q["w"], 4), height=round(q["h"], 4)) for q in rooms.screens],
        ramp=dict(slope=RAMP["slope"], width=round(2 * RAMP["clear"], 3), hinge=vec((0, RAMP["y"], RAMP["z"])), toe=vec((0, RAMP["y"] - (sum(RAMP["l"]) + RAMP["toe"]) * cos(radians(RAMP["slope"])), 0)), reachesGroundFrom=-7, reachesGroundTo=7, schedule=[dict(t=round(i / 20, 2), inner=round(90 - a, 2), outer=round(180 - a + b, 2), bridge=ramp_bridge(a)) for i in range(21) for a, b in [ramp_pose(i / 20)]]),
        stair=dict(top=vec((STAIR["x"] - .02, STAIR["y"], STAIR["top"])), foot=vec((STAIR["x"] - .10 - STAIR["run"], STAIR["y"], 0)), stowed=STAIR["up"], reachDown=STAIR["down"], body="Stair"),
        clamps=[dict(number=i + 1, spreader=f"Spreader {i + 1}", podTop=vec((cx, cy, POD["top"])), podSize=way((POD["w"], POD["l"], POD["h"])), pins=[vec((cx + e * POD["pin_x"], cy + v * POD["pin_y"], POD["pin"])) for e, v in ((1, 1), (1, -1), (-1, 1), (-1, -1))], drop=SPREADER["drop"], groundDrop=round(POD["top"] - POD["h"] - .12, 3), clawOpen=CLAW["open"], maxKg=POD["gross"], claws=[f"Claw {i + 1}.{j}" for j in (1, 2, 3, 4)]) for i, (cx, cy, _) in enumerate(STATIONS)],
        lamps=[dict(kind=l["kind"], label=l["label"], position=vec(l["p"]), direction=way(l["d"]), radius=l["radius"], cone=l["cone"], kilolumen=l["power"], finish=kst.FINISH[l["finish"]]["name"], body=l["body"], room=l.get("room", ""), circuit=l.get("circuit", ""), up=way(l.get("u", (0, 0, 0))), width=l.get("w", 0), height=l.get("h", 0)) for l in s.lamps + rooms.lamps],
        walk=[dict(name=n, minX=a, maxX=b, aft=c, fore=d, aftY=round(e - DECK, 3), foreY=round(f - DECK, 3), body=g, walkable=w) for n, a, b, c, d, e, f, g, w in (
            ("Hold", -CLEAR, CLEAR, HOLD[0] - .24, LOCK[0], DECK, DECK, "", True), ("Lock", -CLEAR, CLEAR, LOCK[0], STEPS["y"], DECK, DECK, "", True), ("Steps", *STEPS["x"], STEPS["y"], 9.61, DECK, CAB, "Cab", True), ("Crew cell", -1.24, 1.24, 9.61, CAB_Y, CAB, CAB, "Cab", True), ("Cab", -1.42, 1.42, CAB_Y, 14.95, CAB, CAB, "Cab", True),
            ("Ramp", -RAMP["clear"], RAMP["clear"], RAMP["y"] - 5.64, RAMP["y"], 0, DECK, "Ramp inner", True), ("Stair", STAIR["x"] - .94, STAIR["x"], STAIR["y"] - STAIR["half"], STAIR["y"] + STAIR["half"], 0, 1.18, "Stair", True), ("Service walk, scenery only", -2.46, -1.525, -4.40, 7.36, 6.532, 6.532, "", False))],
        colliders=colliders(rooms), sweep=sweep, underside=under, bodies=bodies,
        levels=[dict(asset=a, triangles=t, batches=n, fromMetres=d) for (a, t, n), d in zip(levels, (0, 30, 110, 400))],
        joined=[dict(body=a, into=b) for a, b in sorted(JOIN.items())],
        roomLevels=[dict(asset=a, triangles=t, batches=n, fromMetres=d) for (a, t, n), d in zip(inner, (0, 12, 60))])


def washroom():
    """Where the game lets water run, in its own frame: Washroom.cs. seat is the middle of the rim, yaw the way one sits, drain the grate of the basin and
    fall how far the water drops to it, head the shower and floor what its water hits. The sheets are the faces that get wet, 3 mm before the drawn ones."""
    v = lambda x, y, z: dict(x=round(x, 4) + 0.0, y=round(y, 4) + 0.0, z=round(z, 4) + 0.0); lean = lambda y: -1.42 + .078 * (y - 1.88) / 1.45
    sheet = lambda low, across, up, floor=False: dict(low=v(*low), across=v(*across), up=v(*up), floor=floor); hull = lambda aft, fore, x0, y0, x1, y1: sheet((x0, y0, aft), (0, 0, fore - aft), (x1 - x0, y1 - y0, 0))
    return dict(body="Cab", seat=v(TOILET["x"], CAB - DECK + TOILET["up"] + .445, TOILET["y"]), yaw=0, drain=v(SINK["bowl"][0], CAB - DECK + SINK["top"] - .125, SINK["bowl"][1]), fall=round(SINK["spout"][1] - SINK["top"] + .125, 3), head=v(SHOWER["x"], CAB - DECK + SHOWER["head"], SHOWER["y"]), floor=1.408,
                sheets=[hull(9.06, 11.22, -1.255, 1.41, -1.42, 1.88), hull(9.06, 10.23, -1.42, 1.88, -1.342, 3.33), hull(10.85, 11.22, -1.42, 1.88, -1.342, 3.33), hull(10.23, 10.85, -1.42, 1.88, lean(2.40), 2.40), hull(10.23, 10.85, lean(3.15), 3.15, -1.342, 3.33),
                        hull(10.29, 10.79, lean(2.52) - .045, 2.52, lean(3.00) - .045, 3.00),                       # the pane, down in its reveal
                        sheet((-1.34, 1.41, 11.225), (1.068, 0, 0), (0, 1.92, 0)), sheet((-.272, 1.41, 9.70), (0, 0, .70), (0, 2.12, 0)), sheet((-.56, 1.41, 9.70), (.288, 0, 0), (0, 2.12, 0)), sheet((-.56, 1.41, 9.05), (0, 0, .65), (0, 2.12, 0)), sheet((-1.24, 1.409, 9.72), (.96, 0, 0), (0, 0, 1.5), True)])


def write(path, s, batches, levels, rooms, inner):
    path.write_text(json.dumps(build(s, batches, levels, rooms, inner), indent=1, ensure_ascii=False) + "\n")


def rig(plan):
    """The moving bodies back in the build frame, for the pose, the check and the pictures.

    A mirror turns a rotation the other way, so a hinge axis changes sign between the frames and a slide does not."""
    b3 = lambda p: (p["x"], p["z"], p["y"] + DECK); d3 = lambda p: (p["x"], p["z"], p["y"])
    return {b["name"]: dict(b, pivot=b3(b["pivot"]), point=b3(b["point"]), axis=tuple(-c for c in d3(b["axis"])) if b["kind"] == "hinge" else d3(b["axis"])) for b in plan["bodies"]}
