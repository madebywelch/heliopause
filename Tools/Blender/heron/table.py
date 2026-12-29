"""HeronPlan.json: every number the game needs beside the shape, in its own frame. X starboard, Y up from level ground under parked
feet, Z ahead. Field names are those of ShipPlan.cs and of the Turnstone's plan where a ship with a plan already has them."""
import json
from math import cos, radians, sin
import motion as M
import rooms as R
import solids as S
from size import *

r4 = lambda c: round(float(c), 4) + 0.0
pt = lambda p: dict(x=r4(p[0]), y=r4(p[2]), z=r4(p[1]))
way = pt
unit = lambda d: way([c / max(1e-9, sum(q * q for q in d) ** .5) for c in d])
NONE = dict(x=0, y=0, z=0)


def spin(turn):
    """Degrees about an axis. The frames mirror each other, so the angle changes its sign."""
    a, ax = turn; k = sin(radians(-a) / 2); return {n: round(c, 7) + 0.0 for n, c in zip("xyzw", (ax[0] * k, ax[2] * k, ax[1] * k, cos(radians(a) / 2)))}


def solid(s):
    size = s["size"]; return dict(name=s["name"], shape=s["shape"], center=pt(s["center"]), size=way(size) if s["shape"] == "box" else dict(x=r4(size[0]), y=r4(size[1]), z=r4(size[2])), rotation=spin(s["turn"]), body=s["body"], use=s["use"], room=s["room"])


def joint(j): return dict(kind=j["kind"], channel=j["channel"], axis=way([-c for c in j["axis"]] if j["kind"] == "turn" else j["axis"]), pivot=pt(j["pivot"]) if j["kind"] != "slide" else NONE, a=round(j["a"], 5), b=round(j["b"], 5), least=round(j["least"], 5), most=round(j["most"], 5))


def plain(b):
    """A body as ShipPlan.cs lists it, for whoever only wants its first joint. The reach of a hinge is in degrees."""
    g = joint(b["joints"][0]); return dict(name=b["name"], kind=dict(slide="slide", turn="hinge")[g["kind"]], parent=b["parent"], role="", pivot=g["pivot"], axis=g["axis"], point=NONE, min=min(g["least"], g["most"]), max=max(g["least"], g["most"]), rest=0, toward="", mate="", room="")


def inertia(rows):
    """Of the lumps about their common centre, each spread over a box as wide as what it stands for."""
    m = total(rows); y0, z0 = centre(rows); x = y = z = 0
    for n, kg, a, h in rows:
        w = 5.05 ** 2 if "legs" in n else 6.55 ** 2 if "engines" in n else 1.2; l = 6.9 ** 2 if "legs" in n or "engines" in n else 3 ** 2 if kg > 3500 else 1.0; dy, dz = a - y0, h - z0
        x += kg * (dy ** 2 + dz ** 2 + l); y += kg * (dy ** 2 + w + l); z += kg * (dz ** 2 + w)
    return dict(x=round(x), y=round(y), z=round(z))


def facts(h, low, high):
    """Taken while the full level stands in Blender."""
    M.rooms(R.BODIES); M.finish(); S.build(R.BLOCKS)
    return dict(low=pt(low), high=pt(high), lamps=[dict(l) for l in h.lamps], eyes=[dict(e) for e in h.eyes], lines=list(h.lines), rooms=[dict(l) for l in R.LAMPS], screens=[dict(s) for s in R.SCREENS], touch=[dict(t) for t in R.TOUCH])


def write(out, f, levels):
    from export import room
    import numpy as np
    strips = []                                                                 # a long strip shines from several places, or it burns one spot into the wall
    for l in f["rooms"]: n = max(1, round(l["w"] / .55)); strips += [dict(l, p=tuple(np.array(l["p"]) + np.array(l["along"]) * l["w"] * ((i + .5) / n - .5)), w=l["w"] / n, power=l["power"] / n) for i in range(n)]
    where = lambda p: str(room(np.array([p], float))[0]); E, H, F = ENGINE, HOIST, FRAME; ca, sa = cos(radians(E["cant"])), sin(radians(E["cant"])); fl = CAB["floor"]; D = CAB["door"]
    dry, full = MASS, MASS + [STOCK]; heavy = full + [("Load", LOAD, LOAD_Y, 2.3)]; y0, z0 = centre(dry); fore = lambda rows: (centre(rows)[0] - CORNERS[2][1]) / (CORNERS[0][1] - CORNERS[2][1])
    arm = lambda p: way((p[0], p[1] - y0, p[2] - z0))
    outlet = lambda n, b, p, a, r, kn: dict(name=n, body=b, ratedKN=kn, point=pt(p), axis=unit(a), radius=r, arm=arm(p))
    legs = [dict(name=n, sole=pt((s * LEG["x"], y, 0)), socket=pt((s * LEG["x"], y, LEG["top"])), ankle=pt((s * LEG["x"], y, LEG["ball"])), footRadius=LEG["foot"], unloadedTravel=.14, bumpTravel=.24, reach=LEG["stretch"], retract=-LEG["kneel"], tilt=M.TILT,
                 loadEmpty=round((fore(dry) if y > LOAD_Y else 1 - fore(dry)) / 2, 3), loadFull=round((fore(heavy) if y > LOAD_Y else 1 - fore(heavy)) / 2, 3), tube="", piston=n, foot=n + " foot", linkUpper="", linkLower="", linkLength=0) for n, (s, y) in zip(LEGS, CORNERS)]
    at = [(s, y, LEGS[i], i + 1) for i, (s, y) in enumerate(CORNERS)]
    engines = [dict(name=n, body=f"Engine {i}", bell=f"Bell {i}", channel=f"engine {i}", pivot=pt((s * E["x"], y, E["z"])), axis=way((ca, 0, s * sa)), mouth=E["exit"], radius=E["mouth"], kN=E["rated"], cant=E["cant"], gimbal=E["gimbal"], leastInFlight=E["lean_fore"] if y > LOAD_Y else 0, partner=5 - i) for s, y, n, i in at]
    door = lambda n, a, b, c, s, nrm, grips: dict(name=n, body=n, channel=n.lower(), roomA=a, roomB=b, center=pt(c), size=way(s), normal=way(nrm), controls=[pt(g) for g in grips])
    seat = lambda n, p, eye, ex, yaw, body: dict(name=n, position=pt(p), eye=pt(eye), exit=pt(ex), yaw=yaw, body=body)
    space = lambda n, slot, vol, *b_: dict(name=n, path="Heron/" + n, slot=slot, freeVolume=vol, boxes=[dict(center=pt([(a + b) / 2 for a, b in zip(q[::2], q[1::2])]), size=way([b - a for a, b in zip(q[::2], q[1::2])])) for q in b_])
    xd = S.half(S.CABK, 10.48, 3.2); LX = R.LOCK["x"]; hx0, hx1, hy0, hy1 = BUNK["hatch"]; ly = (hy0 + hy1) / 2
    panel = lambda n, moves, p, d, body="": dict(name=n, moves=moves, position=pt(p), normal=way(d), body=body)
    plan = dict(
        format="HeronPlan 1", frame="X starboard, Y up from level ground under parked feet, Z ahead. Metres, kilograms, degrees. Every mesh lies as in the state drawn, and the matrix of its body moves it from there",
        ship=dict(id=5, name="Heron", role="Base builder", size=dict(x=14.59, y=7.39, z=26.32), groundY=0, bow=12.96, stern=-13.36, dryKg=total(dry), stockKg=STOCK[1], loadKg=LOAD, belly=[2.12, 2.23]), measured=dict(low=f["low"], high=f["high"]),
        mass=[dict(name=n, kg=k, position=pt((0, y, z))) for n, k, y, z in full],
        balance=dict(centreEmpty=pt((0, y0, z0)), centreFull=pt((0, *centre(heavy))), centreStock=pt((0, *centre(full))), foreShareEmpty=round(fore(dry), 3), foreShareFull=round(fore(heavy), 3), inertiaEmpty=inertia(dry), inertiaFull=inertia(heavy)),
        legs=legs, engines=engines,
        main=[outlet("Aft " + n, f"Bell {i}", (s * E["x"], y - E["exit"], E["z"]), (0, -1, 0), E["mouth"], E["rated"]) for s, y, n, i in at],                                 # the same four engines, bells aft
        lift=[outlet("Down " + n, f"Bell {i}", (s * (E["x"] + E["exit"] * sa), y, E["z"] - E["exit"] * ca), (s * sa, 0, -ca), E["mouth"], E["rated"]) for s, y, n, i in at],     # and bells down
        jets=[outlet(f"Jet {n} {k}", "", (s * LEG["x"] + d[0] * .24, y + d[1] * .24, LEG["top"] + .11), d, .055, 2.0) for s, y, n, i in at for k, d in (("side", (s, 0, .1)), ("end", (0, 1 if y > LOAD_Y else -1, .1)))],
        gimbal=dict(degrees=E["gimbal"]),
        rooms=[space("Cab", "Cabin", 30, (-1.75, 1.75, 6.1, 12.6, fl, CAB["ceil"])), space("Bunk", "Cabin", 5.5, (-1.2, 1.2, 5.4, 8.25, BUNK["z"], 6.9)), space("Lock", "Engineering", 4.0, (LX + .06, 1.75, *R.LOCK["y"], fl, CAB["ceil"])), space("Store", "WetRoom", 2.6, (R.STORE["x"][1], 1.75, *R.STORE["y"], fl, CAB["ceil"]))],
        openings=[door("Door", "Lock", "", (1.80, D[0], (D[2] + D[3]) / 2), (.12, D[1], D[3] - D[2]), (1, 0, 0), [(xd + .02, 10.48, 3.2), (1.25, R.LOCK["y"][1] - .01, fl + 1.2)]),
                  door("Lock door", "Lock", "Cab", (LX, sum(R.LOCK["door"]) / 2, fl + 1.02), (.08, .78, 2.04), (-1, 0, 0), [(LX - .01, 9.15, fl + 1.2), (LX + .07, 9.15, fl + 1.2)]),
                  door("Store door", "Cab", "Store", (.52, sum(R.STORE["door"]) / 2, fl + 1.0), (.08, .75, 2.0), (1, 0, 0), [(R.STORE["x"][0] - .01, 8.36, fl + 1.2), (R.STORE["x"][1] + .01, 8.36, fl + 1.2)])],
        # Where the control panel that all ships share is to sit: flush on the wall, at the height of a hand. On the ground it is reached while she
        # kneels. The one for the frame is on the rod of a leg, low enough to stay out of the sleeve
        panels=[panel("Gangway and door, outside", ["gangway", "door"], (xd, 10.48, 3.2), (1, 0, 0)), panel("Gangway and door, in the lock", ["gangway", "door"], (1.25, R.LOCK["y"][1], fl + 1.2), (0, -1, 0)), panel("Lock door, aisle", ["lock door"], (LX, 9.15, fl + 1.2), (-1, 0, 0)), panel("Lock door, in the lock", ["lock door"], (LX + .06, 9.15, fl + 1.2), (1, 0, 0)),
                panel("Store door, aisle", ["store door"], (R.STORE["x"][0], 8.36, fl + 1.2), (-1, 0, 0)), panel("Store door, inside", ["store door"], (R.STORE["x"][1], 8.36, fl + 1.2), (1, 0, 0)), panel("Frame, on the ground", ["lines", "pins", "jaws", "legs"], (CORNERS[1][0] * LEG["x"], CORNERS[1][1] - LEG["r"][1], .80), (0, -1, 0), LEGS[1]),
                panel("Lamps, cab", ["lamp cab", "lamp bench"], (LX, 9.24, fl + 1.45), (-1, 0, 0)), panel("Lamp, lock", ["lamp lock"], (1.25, R.LOCK["y"][1], fl + 1.45), (0, -1, 0)), panel("Lamp, store", ["lamp store"], (R.STORE["x"][1], 8.36, fl + 1.45), (1, 0, 0)), panel("Lamp, bunk", ["lamp bunk"], (.60, BUNK["y"][0], BUNK["z"] + .25), (0, 1, 0))],
        seats=[seat("Pilot", (0, 11.0, fl), CAB["eye"], (-.27, 10.15, fl), 0, "Pilot seat"), seat("Crane", (0, 7.02, fl), CAB["aft_eye"], (-.12, 7.85, fl), 180, "Crane seat")],
        spawn=pt((-.27, 9.6, fl + .05)), beside=pt((1.05, 9.72, fl + .05)), bunk=dict(position=pt((0, 6.4, BUNK["z"] + .16)), head=pt((0, 7.15, BUNK["z"] + .28)), approach=pt((-.45, 8.55, fl)), hatch=dict(center=pt(((hx0 + hx1) / 2, ly, CAB["ceil"])), size=way((hx1 - hx0, hy1 - hy0, .1)))), suits=dict(position=pt((1.05, 10.2, fl)), yaw=180),
        stair=dict(top=pt((STAIR["x"], D[0], STAIR["z"])), foot=pt((STAIR["x"] + STAIR["long"] * cos(radians(M.PARK)), D[0], 0)), stowed=-90, reachDown=0, body="Gangway", second="Gangway end", length=STAIR["long"], longest=STAIR["long"] + M.MORE, steepest=STAIR["steep"], step=STAIR["step"], wheel=.055, drop=STAIR["under"]),
        ladders=[dict(name="Bunk ladder", body="", foot=pt((hx0 + .06, ly, fl)), top=pt((hx0 + .09, ly, BUNK["z"])), rungs=[r4(fl + .02 + (BUNK["z"] - fl) * (i + 1) / 10) for i in range(9)])],
        touch=[dict(name=t["name"], label=t["label"], room="Cab", kind="", body=t["body"], grip=pt(t["grip"])) for t in f["touch"]],
        walk=[dict(name=n, minX=a, maxX=b, aft=c, fore=d_, aftY=z, foreY=z, body="", walkable=True) for n, a, b, c, d_, z in (("Cab", -1.0, .40, 7.45, 10.6, fl), ("Lock", LX + .06, 1.7, *R.LOCK["y"], fl), ("Store", .56, 1.36, 7.45, 8.62, fl), ("Bunk", -1.1, 1.1, 5.45, 8.2, BUNK["z"]))],
        lamps=[dict(kind="outside", label=l["name"], body=l["body"], room="", circuit=l["circuit"], position=pt(l["at"]), direction=unit(l["d"]), cone=l["cone"], radius=l["r"], kilolumen=round(l["power"] * .035, 2), width=0, height=0, color=dict(r=1, g=.86, b=.66)) for l in f["lamps"]]
              + [dict(kind="room", label=l["label"], body="", room=where(l["p"]), circuit="bench" if l["label"] == "Bench" else where(l["p"]).lower(), position=pt(l["p"]), direction=unit(l["d"]), cone=0, radius=0, kilolumen=round(l["power"] * (.8 if l["label"] == "Bench" else 1.4), 2), width=r4(l["w"]), height=r4(l["h"]), color=dict(r=1, g=.84, b=.64)) for l in strips],
        screens=[dict(name=s["name"], page=s["page"], body=s["body"], room="Cab", center=pt(s["center"]), right=unit(s["right"]), up=unit(s["up"]), normal=unit([s["right"][(i + 1) % 3] * s["up"][(i + 2) % 3] - s["right"][(i + 2) % 3] * s["up"][(i + 1) % 3] for i in range(3)]), width=r4(s["width"]), height=r4(s["height"])) for s in f["screens"]],
        cameras=[dict(name=("Corner " if e["body"] else "Leg ") + str(i + 1), body=e["body"], position=pt(e["at"]), direction=unit(e["d"])) for i, e in enumerate(f["eyes"])],
        # Eight lines in four pairs, each pair on its own drum. The game draws them from the trolley down to the block
        lines=[dict(top=pt(a), low=pt(b), above="Cross slide", below="Hoist block", drum=1 + i // 2, radius=.013) for i, (a, b) in enumerate(f["lines"])],
        load=dict(roof=pt((0, LOAD_Y, H["roof"])), pins=[pt((s * F["wide"][0], LOAD_Y + e * F["long"][1], H["roof"])) for s, e in PLACES], wide=[2 * q for q in F["wide"]], long=[2 * q for q in F["long"]], deep=3.30, kg=LOAD, speed=H["speed"], drop=H["drop"], hoverKg=2400, speedInJaws=60, speedOnLines=12, windWreck=8, slings=SLING["long"]),
        cable=pt((1.82, 8.86, 2.95)), stockHose=pt((0, -10.95, 5.23)),
        bodies=[plain(b) for b in M.BODIES.values()], motion=[dict(name=b["name"], parent=b["parent"], joints=[joint(j) for j in b["joints"]]) for b in M.BODIES.values()], channels=list(M.CHANNELS.values()),
        states=[dict(name=n, values=[round(s[c], 5) for c in M.CHANNELS]) for n, s in M.STATES.items()], orders=[dict(name=n, steps=[dict(set=[dict(channel=c, to=v) for c, v in row.items()]) for row in rows_]) for n, rows_ in M.ORDERS.items()],
        holds=[{"channel": c, "from": round(a, 4), "to": round(b, 4), "needs": o_, "min": round(x, 4), "max": round(y, 4)} for (c, a, b), (o_, x, y) in M.HOLDS],
        colliders=[solid(s) for s in S.SOLIDS], sweep=[solid(s) for s in S.SWEEP], underside=[solid(s) for s in S.UNDER], levels=levels)
    p = out / "HeronPlan.json"; p.write_text(json.dumps(plan, separators=(",", ":"))); print("PLAN", p.stat().st_size, "bytes,", len(plan["motion"]), "bodies,", len(plan["channels"]), "channels,", len(plan["holds"]), "holds,", len(plan["colliders"]), "solids,", len(plan["lamps"]), "lamps,", len(plan["screens"]), "screens", flush=True)
