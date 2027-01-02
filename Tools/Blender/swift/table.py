"""SwiftPlan.json: every number the game needs beside the shape, in its own frame. X starboard, Y up from her floor, Z ahead.
Field names are those of ShipPlan.cs and of the plans of Turnstone and Heron."""
import json
from math import cos, degrees, hypot, radians, sin
import motion as M
import ship as W
import solids as S

G = W.FLOOR
r4 = lambda c: round(float(c), 4) + 0.0
pt = lambda p: dict(x=r4(p[0]), y=r4(p[2] - G), z=r4(p[1]))
way = lambda d: dict(x=r4(d[0]), y=r4(d[2]), z=r4(d[1]))
unit = lambda d: way([c / max(1e-9, sum(q * q for q in d) ** .5) for c in d])
NONE = dict(x=0, y=0, z=0)
# Name, kilograms, middle along her and over the ground. The shield of the reactor is part of what the drawing gave the reactor
MASS = [("Hull, skin and lining", 1550, -.17, 1.80), ("Frames, floor, bulkheads", 680, -.10, 1.30), ("Windscreen", 230, 3.60, 2.0), ("Other windows", 90, .30, 2.5), ("Four engines", 820, -.25, 1.05), ("Stern bell", 160, -4.55, 2.02), ("Reactor and coolers", 340, -4.10, 2.0), ("Reactor shield", 180, -3.88, 2.02),
        ("Batteries under the helm", 380, 1.66, .84), ("Water and tanks", 210, .56, .84), ("Air plant", 110, -.56, .84), ("Waste tank", 80, -1.78, .84), ("Air bottles", 70, -4.0, 2.05), ("Four legs", 300, -.20, .55), ("Door, rails, steps", 110, -.10, 1.7), ("Seats and controls", 110, 2.10, 1.6), ("Ore eye, head lamps", 45, 3.35, .75),
        ("Bench", 130, .15, 1.5), ("Bunk and utility room", 190, -2.3, 1.6), ("Slings and eyes", 25, -.15, .55)]
RATED, BELL_KN = 7.5, 22.0


def spin(turn):
    """Degrees about an axis. The frames mirror each other, so the angle changes its sign."""
    a, ax = turn; k = sin(radians(-a) / 2); return {n: round(c, 7) + 0.0 for n, c in zip("xyzw", (ax[0] * k, ax[2] * k, ax[1] * k, cos(radians(a) / 2)))}


def solid(s):
    size = s["size"]; return dict(name=s["name"], shape=s["shape"], center=pt(s["center"]), size=way(size) if s["shape"] == "box" else dict(x=r4(size[0]), y=r4(size[1]), z=r4(size[2])), rotation=spin(s["turn"]), body=s["body"], use=s["use"], room=s["room"])


def joint(j): r = lambda c: round(float(c), 5) + 0.0; k = -1 if j["kind"] == "turn" else 1; a = j["axis"]; return dict(kind=j["kind"], channel=j["channel"], axis=dict(x=r(k * a[0]), y=r(k * a[2]), z=r(k * a[1])), pivot=pt(j["pivot"]) if j["kind"] != "slide" else NONE, a=r(j["a"]), b=r(j["b"]), least=r(j["least"]), most=r(j["most"]))


ROLE = lambda n: "door" if n.startswith("Door") else "gimbal" if n.startswith("Engine") else "foot" if n.startswith("Foot") else "stick" if n in ("Stick", "Throttle") else "stair" if n.startswith("Step") else "drawer" if "rawer" in n or n == "Bunk step" else ""
def plain(b):
    """A body as ShipPlan.cs lists it, for whoever only wants its first joint."""
    j = b["joints"][0]; g = joint(j); reach = [q for q in b["joints"] if q["kind"] == "slide"]
    if b["name"] == "Door": g = joint(b["joints"][1])
    return dict(name=b["name"], kind=dict(slide="slide", turn="hinge")[g["kind"]], parent=b["parent"], role=ROLE(b["name"]), pivot=g["pivot"], axis=g["axis"], point=NONE, min=min(g["least"], g["most"], 0), max=max(g["least"], g["most"]) if g["kind"] == "hinge" or g["most"] > 0 else g["most"], rest=0, toward="", mate="", room=ROOM_OF.get(b["name"].split()[0], ""))


ROOM_OF = dict(Stores="Washroom", Drawer="Porch", Bunk="Cabin", Stick="Helm", Throttle="Helm")


def balance(): m = sum(r[1] for r in MASS); return m, sum(r[1] * r[2] for r in MASS) / m, sum(r[1] * r[3] for r in MASS) / m


def inertia():
    m, y0, z0 = balance(); x = y = z = 0
    for n, kg, a, h in MASS:
        w = 1.77 ** 2 if "engines" in n else 1.5 ** 2 if "legs" in n else 1.35 ** 2 if n.startswith(("Hull", "Frames")) else .35; l = 2.8 ** 2 if "engines" in n else 3.7 ** 2 if "legs" in n else 2.6 ** 2 if n.startswith(("Hull", "Frames")) else .1; t = .9 ** 2 if n.startswith("Hull") else .05; dy, dz = a - y0, h - z0
        x += kg * (dy ** 2 + dz ** 2 + l + t); y += kg * (dy ** 2 + l + w); z += kg * (dz ** 2 + w + t)
    return dict(x=round(x), y=round(y), z=round(z))


def roof(plan):
    """Only the hinged pane spans the hole above the bunk. Cut back the fixed roof strips to its four edges."""
    pane = next(o for o in plan["openings"] if o["name"] == "Roof window")
    def edges(part, axis):
        mid, half = part["center"][axis], .5 * part["size"][axis]
        return mid - half, mid + half
    left, right = edges(pane, "x")
    aft, fore = edges(pane, "z")
    def cut(plate):
        if plate["name"] != "Cabin overhead":
            yield plate
            return
        x, u = edges(plate, "x")
        z, v = edges(plate, "z")
        if u <= left or x >= right or v <= aft or z >= fore:
            yield plate
            return
        for l, r, a, b in ((x, u, z, aft), (x, u, fore, v), (x, left, max(z, aft), min(v, fore)), (right, u, max(z, aft), min(v, fore))):
            if l < r and a < b:
                yield dict(plate, center=dict(plate["center"], x=r4((l+r)/2), z=r4((a+b)/2)), size=dict(plate["size"], x=r4(r-l), z=r4(b-a)))
    plan["colliders"] = [piece for plate in plan["colliders"] for piece in cut(plate)]
    plan["colliders"].append(dict(name=pane["name"], shape="box", center=pane["center"], size=pane["size"], rotation=spin((0, (1, 0, 0))), body=pane["body"], use="solid", room=""))


def write(out, low, high, levels):
    kg, y0, z0 = balance(); fy = W.LEGS[0][3][1]; ay = W.LEGS[1][3][1]; fore = (y0 - ay) / (fy - ay); arm = lambda p: way((p[0], p[1] - y0, p[2] - z0))
    outlet = lambda n, b, p, a, r, kn: dict(name=n, body=b, ratedKN=kn, point=pt(p), axis=unit(a), radius=r, arm=arm(p)); legs = []
    for n in M.ENGINES:
        leg = next(l for l in W.LEGS if f"{l[1]} {'starboard' if l[0] > 0 else 'port'}" == n); P, F, Q, d = W.leg_at(leg, 0); w = M.SWINGS[n]
        legs.append(dict(name=n, sole=pt((F.x, F.y, 0)), socket=pt(P), ankle=pt(F), footRadius=W.FOOT, unloadedTravel=.08, bumpTravel=.10, reach=.20, retract=1, tilt=M.TILT, loadEmpty=round((fore if n[0] == "f" else 1 - fore) / 2, 3), loadFull=round((fore if n[0] == "f" else 1 - fore) / 2, 3), tube="", piston="Leg " + n, foot="Foot " + n, linkUpper="", linkLower="", linkLength=0,
                         pivot=pt(P), length=r4(w["length"]), parkedAngle=r4(w["parked"]), stowedAngle=r4(w["stowed"]), stowed=r4(w["most"]), pressed=r4(w["least"]), outward=unit(d)))
    panels = lambda n: [dict(position=pt(p), normal=unit(q)) for m, p, q in W.PANELS if m == n]; D, H, T = W.DOOR, W.HOLE, W.WET
    door = lambda n, a, b, c, s, nrm: dict(name=n, body=n, channel=n.lower(), roomA=a, roomB=b, center=pt(c), size=way(s), normal=way(nrm), panels=panels(n), controls=[q["position"] for q in panels(n)])
    seat = lambda n, p, eye, ex, yaw: dict(name=n, position=pt(p), eye=pt(eye), exit=pt(ex), yaw=yaw, body="")
    room = lambda n, slot, vol, *bs: dict(name=n, path=f"Swift/{n} inside", slot=slot, freeVolume=vol, boxes=[dict(center=pt([(a + b) / 2 for a, b in zip(q[::2], q[1::2])]), size=way([b - a for a, b in zip(q[::2], q[1::2])])) for q in bs])
    walk = lambda n, a, b, c, d: dict(name=n, minX=a, maxX=b, aft=c, fore=d, aftY=0, foreY=0, body="", walkable=True)
    e, st, (ha, ho) = W.eyes(), W.SEAT, W.roof_hinge(); x_ = W.hull.half(0, 2.08); mouth = lambda n: (next(b for b in [n]))
    eng = {n: ((1 if n.endswith("starboard") else -1) * W.POD["x"], W.ARCH["y"][n[0] == "a"], W.ARCH["z"]) for n in M.ENGINES}; b0 = W.BELL; warm, cool = dict(r=1, g=.86, b=.66), dict(r=1, g=.84, b=.64)
    plan = dict(
        format="SwiftPlan 1", frame="X starboard, Y up from her floor, Z ahead. Metres, kilograms, degrees. Every mesh lies as in the state drawn, and the matrix of its body moves it from there",
        ship=dict(id=6, name="Swift", role="Van", size=dict(x=2 * W.YOKE_X, y=3.56, z=9.53), groundY=-G, bow=4.47, stern=-5.055, dryKg=kg, belly=[r4(.54 - G), r4(.98 - G)]), measured=dict(low=pt(low), high=pt(high)),
        mass=[dict(name=n, kg=k, position=pt((0, y, z))) for n, k, y, z in MASS],
        balance=dict(centreEmpty=pt((0, y0, z0)), foreShareEmpty=round(fore, 3), inertiaEmpty=inertia()), legs=legs,
        main=[outlet("Stern bell", "", (0, b0["y"] - b0["long"] * .52, b0["z"]), (0, -1, 0), b0["r"], BELL_KN)],
        lift=[outlet("Engine " + n, "Engine " + n, (p[0], p[1] - W.POD["aft"], p[2]), (0, -1, 0), r4(W.POD["r"] * .66), RATED) for n, p in eng.items()], jets=[],
        engines=[dict(name=n, body="Engine " + n, fan="Fan " + n, channel="engine " + n, pivot=pt(p), mouth=W.POD["aft"], radius=r4(W.POD["r"] * .66), kN=RATED, leastInFlight=25 if n[0] == "f" else 0) for n, p in eng.items()],
        # The porch is the lock: with both inner doors shut only its air is lost
        rooms=[room("Helm", "Cabin", 18.2, (-1.7, 1.7, W.FORE[1], 4.3, G, 3.4)), room("Porch", "Engineering", 16.8, (-1.72, 1.80, W.AFT[1], W.FORE[0], G, 3.42)), room("Cabin", "Cabin", 14.6, (-1.7, T["x"][0], W.STERN[1], W.AFT[0], G, 3.42), (T["x"][0], 1.65, W.STERN[1], T["wall"][0], G, 3.40)), room("Washroom", "WetRoom", 3.5, (T["x"][1], 1.70, T["wall"][1], W.AFT[0], G, 3.40))],
        openings=[door("Door", "Porch", "", (x_ - .05, 0, D["z"]), (.12, 2 * D["hy"], 2 * D["hz"]), (1, 0, 0)), door("Door helm", "Porch", "Helm", (H["x"], W.FORE[1] + .034, G + W.JAMB_HEIGHT / 2), (.96, .034, W.JAMB_HEIGHT), (0, 1, 0)), door("Door cabin", "Porch", "Cabin", (H["x"], W.AFT[1] + .034, G + W.JAMB_HEIGHT / 2), (.96, .034, W.JAMB_HEIGHT), (0, -1, 0)),
                  door("Door washroom", "Cabin", "Washroom", (T["x"][0] - .034, sum(T["door"]) / 2, G + W.JAMB_HEIGHT / 2), (.034, .90, W.JAMB_HEIGHT), (1, 0, 0)), door("Roof window", "Cabin", "", (-.72, -2.72, W.hull.top(-2.72, -.72) - .04), (.72, 1.12, .08), (0, 0, 1))],
        touchPlates=[dict(name=p["name"], body=p["body"], center=pt(p["center"]), normal=unit(p["normal"]), up=unit(p["up"]), fields=p["fields"], **(dict(pane=True) if p["pane"] else {})) for p in W.PLATES] +
                    [dict(name="slings", body="", center=dict(x=1.8165, y=.1835, z=.8), normal=dict(x=.984, y=-.178, z=.008), up=dict(x=.178, y=.984, z=0), fields=["slings in", "slings out"])],
        touch=[dict(name=n, label="Step under the bunk" if n == "Bunk step" else "Open ship stores" if n == W.STORE["name"] else "Open drawer", room=ROOM_OF[n.split()[0]], kind="touch", body=n, grip=pt(p)) for n, p in W.TOUCH],
        shelf=[pt((sum(W.ALCOVE["x"]) / 2 + dx, (W.AFT[0] + .022 + W.ALCOVE["back"]) / 2, z)) for z in (W.ALCOVE["shelf"], W.ALCOVE["z"][0] + W.ALCOVE["lining"]) for dx in W.ALCOVE["spots"]],
        seats=[seat("Pilot", (-st["x"], st["y"], G), (-st["x"], 2.16, 2.32), (-.02, 1.60, G), 0), seat("Friend", (st["x"], st["y"], G), (st["x"], 2.16, 2.32), (.02, 1.60, G), 0), seat("Sill", (1.62, 0, G), (1.66, 0, G + .80), (1.0, 0, G), 90)],
        spawn=pt((-.05, .35, G + .05)), facing=0, beside=pt((.45, -.35, G + .05)), bunk=dict(position=pt((-1.17, -2.80, 1.89)), head=pt((-1.17, -2.08, 1.99)), foot=pt((-1.17, -3.55, 1.89)), edge=pt((-.78, -2.60, 1.86)), approach=pt((-.30, -2.70, G))),
        printer=dict(position=pt((W.BENCH["x"][0] + .03, .67, W.BENCH["z"])), yaw=90, wide=.80, deep=.66), free=pt((.70, .45, G)),
        stair=dict(top=pt((1.86, 0, G)), foot=pt((2.50, 0, 0)), stowed=0, reachDown=0, body="Steps"),
        roof=dict(hinge=pt(ho), axis=unit(ha), sill=pt((-.72, -2.72, W.hull.top(-2.72, -.72)))),
        walk=[walk("Helm", -.40, .40, 1.20, 3.25), walk("Porch", -.98, 1.70, -1.06, 1.06), walk("Cabin", -.70, .36, -3.74, -1.20), walk("Drill bay", .44, 1.22, -3.74, -2.74), walk("Washroom", .48, 1.25, -2.45, -1.20)],
        socket=dict(position=pt((-W.hull.half(W.SOCKET["y"], W.SOCKET["z"]), W.SOCKET["y"], W.SOCKET["z"])), normal=unit(W.facing(-W.hull.half(W.SOCKET["y"], W.SOCKET["z"]), W.SOCKET["y"], W.SOCKET["z"])), kW=90), eye=dict(position=pt((0, W.EYE["y"], W.belly(0, W.EYE["y"]) - .1))),
        slings=dict(eyes=[pt(q) for q in e], tray=dict(center=pt((0, sum(W.TRAY["y"]) / 2, W.belly(0, 0) + W.TRAY["deep"] / 2)), size=way((2 * W.TRAY["x"], W.TRAY["y"][1] - W.TRAY["y"][0], W.TRAY["deep"])))),
        lamps=[dict(kind="outside" if q["cone"] else "room", label=q["name"], body="", room="" if q["cone"] else q["circuit"], circuit=q["circuit"], position=pt(q["at"]), direction=unit(q["d"]), cone=q["cone"], radius=q["r"], kilolumen=round(q["power"] * (.035 if q["cone"] else .06), 2), width=0, height=0, color=(dict(r=1, g=1, b=1) if q["circuit"] == "head" else dict(r=1, g=.2, b=.1) if q["circuit"] == "red" else warm if q["cone"] else cool)) for q in W.LAMPS],
        screens=[dict(name=q["name"], page=q["page"], body="", room="Helm", center=pt(q["center"]), right=unit(q["right"]), up=unit(q["up"]), normal=unit([q["right"][(i + 1) % 3] * q["up"][(i + 2) % 3] - q["right"][(i + 2) % 3] * q["up"][(i + 1) % 3] for i in range(3)]), width=r4(q["width"]), height=r4(q["height"])) for q in W.SCREENS],
        bodies=[plain(b) for b in M.BODIES.values()], motion=[dict(name=b["name"], parent=b["parent"], joints=[joint(j) for j in b["joints"]]) for b in M.BODIES.values()], channels=list(M.CHANNELS.values()),
        states=[dict(name=n, values=[round(s[c], 5) for c in M.CHANNELS]) for n, s in M.STATES.items()], orders=[dict(name=n, steps=[dict(set=[dict(channel=c, to=v) for c, v in q.items()]) for q in rows]) for n, rows in M.ORDERS.items()],
        holds=[{"channel": c, "from": round(a, 4), "to": round(b, 4), "needs": o, "min": round(x, 4), "max": round(y, 4)} for (c, a, b), (o, x, y) in M.HOLDS],
        colliders=[solid(s) for s in S.SOLIDS], sweep=[solid(s) for s in S.SWEEP], underside=[solid(s) for s in S.UNDER], levels=levels)
    roof(plan)
    p = out / "SwiftPlan.json"; p.write_text(json.dumps(plan, separators=(",", ":"))); print("PLAN", p.stat().st_size, "bytes,", *(f"{len(plan[k])} {k}," for k in ("motion", "channels", "holds", "colliders", "sweep", "lamps", "screens", "touchPlates", "touch")), f"{kg} kg, middle {y0:.3f} {z0:.3f}", flush=True)
