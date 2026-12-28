"""TurnstonePlan.json: every number the game needs beside the shape, in its own frame. X starboard, Y up from the lower floor, Z ahead.
Field names are those of ShipPlan.cs where a hull with a plan already has them. motion, channels, orders and holds are new."""
import json
from math import cos, pi, radians, sin
import facts as F
import motion as M
import solids as S

G = F.F1
r4 = lambda c: round(float(c), 4) + 0.0
pt = lambda p: dict(x=r4(p[0]), y=r4(p[2] - G), z=r4(p[1]))
way = lambda d: dict(x=r4(d[0]), y=r4(d[2]), z=r4(d[1]))
unit = lambda d: way([c / max(1e-9, sum(q * q for q in d) ** .5) for c in d])


def spin(turn):
    """Degrees about an axis. The frames mirror each other, so the angle changes its sign."""
    a, ax = turn; k = sin(radians(-a) / 2); return {n: round(c, 7) + 0.0 for n, c in zip("xyzw", (ax[0] * k, ax[2] * k, ax[1] * k, cos(radians(a) / 2)))}


def solid(s):
    size = s["size"]; return dict(name=s["name"], shape=s["shape"], center=pt(s["center"]), size=way(size) if s["shape"] == "box" else dict(x=r4(size[0]), y=r4(size[1]), z=r4(size[2])), rotation=spin(s["turn"]), body=s["body"], use=s["use"], room=s["room"])


def joint(j): return dict(kind=j["kind"], channel=j["channel"], axis=way([-c for c in j["axis"]] if j["kind"] == "turn" else j["axis"]), pivot=pt(j["pivot"]) if j["kind"] != "slide" else dict(x=0, y=0, z=0), a=round(j["a"], 5), b=round(j["b"], 5), least=round(j["least"], 5), most=round(j["most"], 5))


IN_ROOM = {"Pool door": "Lock", "Shop door": "Lock", "Toilet door": "Cab and loft", "Toilet lid": "Toilet", "Drill seat": "Cab and loft", "Stick": "Cab and loft", "Throttle": "Cab and loft"}
KIND = dict(slide="slide", turn="hinge", squeeze="stretch")


def plain(b):
    """A body as ShipPlan.cs lists it, for whoever only wants its first joint. The reach of a hinge is in degrees."""
    j = b["joints"][0]; g = joint(j); return dict(name=b["name"], kind=KIND[j["kind"]], parent=b["parent"], role="", pivot=g["pivot"], axis=g["axis"], point=dict(x=0, y=0, z=0), min=min(g["least"], g["most"]), max=max(g["least"], g["most"]), rest=0, toward="", mate="", room=IN_ROOM.get(b["name"], ""))


def inertia(rows):
    """Of the lumps about their common centre, each spread over a box a third of the ship long and as wide as the hull."""
    m = F.middle(rows); x = y = z = 0
    for n, kg, a, h in rows: dy, dz = a - m["y"], h - m["z"]; w, l, t = (9.6 if "engines" in n or "legs" in n else 2.6), (5 if kg > 2500 else 2), 1.6; x += kg * (dy ** 2 + dz ** 2 + (l * l + t * t) / 12); y += kg * (dy ** 2 + (w * w if w > 5 else w * w / 3) / 4 + l * l / 12); z += kg * (dz ** 2 + (w * w if w > 5 else w * w / 3) / 4)
    return dict(x=round(x), y=round(y), z=round(z))


def write(out, lamps, lights, faces, size, levels):
    e, f = F.balance("empty"), F.balance("full"); rows = F.MASS; full = [*rows, ("Liquid", 12000, sum(F.TANKS["y"]) / 2, 4.02)]
    legs = []
    for L in sorted(F.LEGS, key=lambda q: (-q["y"], q["s"])):                               # port, starboard, fore then aft, as every ship has them
        fx, fz = F.LEG["foot"]; share = (e["fore"] if L["y"] > 0 else 1 - e["fore"]) / 2
        legs.append(dict(name=L["name"], sole=pt((L["s"] * fx, L["y"], 0)), socket=pt((L["s"] * L["hip"][0], L["y"], L["hip"][1])), ankle=pt((L["s"] * fx, L["y"], fz)), footRadius=F.LEG["pad"], unloadedTravel=.14, bumpTravel=.22, reach=F.LEG["reach"], retract=F.LEG["up"], tilt=F.LEG["tilt"], loadEmpty=round(share, 3), loadFull=round((f["fore"] if L["y"] > 0 else 1 - f["fore"]) / 2, 3),
                         tube="", piston=L["name"], foot=L["name"] + " foot", linkUpper="", linkLower="", linkLength=0))
    middle = pt((0, e["y"], e["z"])); arm = lambda p: {k: r4(p[k] - middle[k]) for k in "xyz"}
    outlet = lambda n, b, p, a, r, kn: dict(name=n, body=b, ratedKN=kn, point=pt(p), axis=way(a), radius=r, arm=arm(pt(p)))
    o, d, q, w = F.OUTER, F.POOLDOOR, F.SHOPDOOR, F.WCDOOR
    # The game mounts the same control beside every door, on both faces of its wall. Here is where, and which way it faces
    door = lambda n, a, b, c, s, nrm, panels: dict(name=n, body=n, channel=n.lower(), roomA=a, roomB=b, center=pt(c), size=way(s), normal=way(nrm), panels=[dict(position=pt(p), normal=way(q)) for p, q in panels])
    seat = lambda n, p, eye, ex, yaw, body="": dict(name=n, position=pt(p), eye=pt(eye), exit=pt(ex), yaw=yaw, body=body)
    room = lambda n, path, slot, vol, *boxes: dict(name=n, path="Turnstone/" + path, slot=slot, freeVolume=vol, boxes=[dict(center=pt([(a + b) / 2 for a, b in zip(*[iter(b_)] * 2)]), size=way([b - a for a, b in zip(*[iter(b_)] * 2)])) for b_ in boxes])
    # Touch plates, see TouchBoard.cs: every word is one function. Doors have their own at their openings
    tp = lambda n, r, c, nrm, up, *fields: dict(name=n, room=r, body="", center=pt(c), normal=unit(nrm), up=unit(up), fields=list(fields))
    hand, wc, lean = F.F1 + 1.15, F.WC["x"], (0, .0497, .9988); desk = lambda s: (s * .67, 9.86, F.F2 + .595 + (9.86 - 8.98) * .05 / 1.005)
    plates = [tp("Cab", "Cab and loft", (wc[0] - .05, 7.10, F.F2 + 1.17), (-1, 0, 0), (0, 0, 1), "lamps", "fan"), tp("Toilet lamp, cab", "Cab and loft", (wc[0] - .05, 7.50, F.F2 + 1.17), (-1, 0, 0), (0, 0, 1), "lamps toilet"), tp("Toilet lamp", "Toilet", (wc[0], 7.50, F.F2 + 1.17), (1, 0, 0), (0, 0, 1), "lamps toilet"),
              tp("Basin", "Toilet", (wc[0], 7.30, F.F2 + 1.17), (1, 0, 0), (0, 0, 1), "basin"), tp("Flush", "Toilet", (F.TOILET["x"], F.WC["y"][1] - .05, F.F2 + 1.17), (0, -1, 0), (0, 0, 1), "flush"),
              tp("Workshop lamps", "Workshop", (.27, 4.28, hand), (-1, 0, 0), (0, 0, 1), "lamps galley"), tp("Lock lamps", "Lock", (2.497, 6.02, F.F1 + 1.2), (-1, 0, 0), (0, 0, 1), "lamps lock"), tp("Drill room lamps", "Drill room", (2.32, 4.10, F.FP + 1.12), (0, -1, 0), (0, 0, 1), "lamps lock"),
              tp("Bunk lamp", "Cab and loft", (1.30, 6.72, F.F3 + .68), (0, -1, 0), (0, 0, 1), "reading"),
              tp("Helm port", "Cab and loft", desk(-1), (0, -lean[1], lean[2]), (0, lean[2], lean[1]), "reactor", "engines", "gear"), tp("Helm starboard", "Cab and loft", desk(1), (0, -lean[1], lean[2]), (0, lean[2], lean[1]), "head lamps", "porch", "heat")]
    T, h0 = F.TANKS, F.TANKS["z"][0] + .14
    plan = dict(
        format="TurnstonePlan 1", frame="X starboard, Y up from the lower floor, Z ahead. Metres, kilograms, degrees. Every mesh lies as in the state work, and the matrix of its body moves it from there",
        ship=dict(id=4, name="Turnstone", role="Driller", size=dict(x=11.68, y=7.42, z=22.39), groundY=-G, bow=11.32, stern=-11.07, dryKg=25000, liquidKg=12000, belly=[r4(.92 - G), r4(1.23 - G)]), measured=size,
        mass=[dict(name=n, kg=k, position=pt((0, y, z))) for n, k, y, z in rows],
        balance=dict(centreEmpty=middle, centreFull=pt((0, f["y"], f["z"])), foreShareEmpty=round(e["fore"], 3), foreShareFull=round(f["fore"], 3), inertiaEmpty=inertia(rows), inertiaFull=inertia(full), liquid=pt((0, sum(T["y"]) / 2, 4.02))),
        legs=legs,
        main=[outlet("Main " + n, "Bell " + n, (s * F.POD["x"], F.BELL["mouth"], F.POD["z"]), (0, -1, 0), F.BELL["r"], F.RATED["main"]) for n, s in M.SIDES],
        lift=[outlet("Lift " + L["name"], "Lift " + L["name"], (L["x"], L["y"], L["exit"]), (0, 0, -1), L["r"], F.RATED["fore" if L["y"] > 0 else "aft"]) for L in sorted(F.LIFT, key=lambda q: (-q["y"], q["s"]))],
        jets=[], gimbal=dict(mainDegrees=F.BELL["swing"], liftDegrees=8, trimEmpty=round(F.balance("flight")["lean"], 2), trimFull=round(F.balance("full flight")["lean"], 2)),
        # Free of furniture, by hand from the plan. The drill room has no air of its own
        rooms=[room("Drill room", "Well", "Cargo", 22, (-2.45, 2.45, .20, 4.10, F.FP, F.CEIL)), room("Lock", "Lock", "Engineering", 9.6, (*F.LOCK["x"], *F.LOCK["y"], F.F1, F.CEIL)), room("Workshop", "Shop", "Cabin", 0, (*F.SHOP["x"], *F.SHOP["y"], F.F1, F.CEIL), (F.STAIRS["x"][0], F.STAIRS["x"][1], 5.7, 6.95, F.F1, 3.7)),
               room("Cab and loft", "Cab", "Cabin", 34.5, (-1.9, 1.9, 6.70, 10.9, F.F2, 4.98), (-1.88, 1.88, 4.70, 6.70, F.F3, 4.95)), room("Toilet", "Toilet", "WetRoom", 2.1, (F.WC["x"][0], 1.92, *F.WC["y"], F.F2, 4.95))],
        openings=[door("Crew door", "Lock", "", (2.575, o["y"], o["z"]), (.13, 2 * o["hy"], 2 * o["hz"]), (1, 0, 0), [((2.497, 5.90, F.F1 + 1.2), (-1, 0, 0)), ((2.634, 4.27, F.F1 + .42), (1, 0, 0))]),
                  door("Pool door", "Lock", "", (sum(d["x"]) / 2, 4.14, (F.LANDING["z"] + d["top"]) / 2), (d["x"][1] - d["x"][0], .08, d["top"] - F.LANDING["z"]), (0, -1, 0), [((2.20, 4.18, F.F1 + 1.15), (0, 1, 0)), ((2.20, 4.10, F.FP + 1.12), (0, -1, 0))]),
                  door("Shop door", "Lock", "Workshop", (.30, 4.92, (F.F1 + q["top"]) / 2), (.06, .80, q["top"] - F.F1), (-1, 0, 0), [((.33, 4.40, hand), (1, 0, 0)), ((.27, 4.40, hand), (-1, 0, 0))]),
                  door("Toilet door", "Cab and loft", "Toilet", (1.09, F.WC["y"][1], (F.F2 + w["top"]) / 2), (.66, .05, w["top"] - F.F2), (0, 1, 0), [((F.WC["x"][0] - .05, 7.62, F.F2 + 1.17), (-1, 0, 0)), ((F.WC["x"][0], 7.62, F.F2 + 1.17), (1, 0, 0))])],
        seats=[seat("Pilot", (*F.SEAT, F.F2), F.EYE, (0, 8.55, F.F2), 0), seat("Driller", (*F.DRILLSEAT, F.F3), F.DRILLEYE, (-.19, 7.15, F.F2), 180, "Drill seat"), seat("Clamp", (*F.STAND, F.FP), (F.STAND[0], F.STAND[1], F.FP + 1.62), (*F.STAND, F.FP), 90)],
        # Toilet and basin. seat is the middle of the rim, yaw the way one sits, drain the grate of the basin and fall how far the water drops to it
        washroom=dict(body="", seat=pt((F.TOILET["x"], F.TOILET["y"], F.F2 + F.TOILET["up"] + .445)), yaw=180, drain=pt((*F.BASIN["bowl"], F.F2 + F.BASIN["top"] - .125)), fall=round(F.BASIN["spout"] - F.BASIN["top"] + .125, 3)),
        touchPlates=plates,
        spawn=pt((1.35, 5.45, F.F1 + .06)), beside=pt((1.35, 4.70, F.F1 + .06)), bunk=dict(position=pt((1.41, 5.70, F.F3 + .28)), head=pt((1.41, 6.36, F.F3 + .36)), approach=pt((-.19, 7.15, F.F2))), suits=dict(position=pt((1.35, 6.34, F.F1)), yaw=180),
        stair=dict(top=pt((F.AIRSTAIR["x"], o["y"], F.F1)), foot=pt((F.AIRSTAIR["x"] + F.AIRSTAIR["run"], o["y"], 0)), stowed=0, reachDown=0, body="Stair"),
        ladders=[dict(name="Ladder " + n, body="Ladder " + n, foot=pt((s * 3.10, F.LADDER["y"], 0)), top=pt((s * 1.76, F.LADDER["y"], 3.472)), rungs=[r4(z - G) for z in sorted(F.LADDER["drop"] + F.LADDER["rungs"])]) for n, s in M.SIDES],
        touch=[dict(name=f"Hose {t} {n}", label=l, room="", body="", grip=pt((s * 2.30, y, F.LOCKER["couple"]))) for n, s in M.SIDES for t, l, y in (("out", "Hose out", -.66), ("in", "Hose in", -.34))] + [dict(name=f"Hose lid {n}", label="Hose locker", room="", body="Hose flap " + n, grip=pt((s * 2.66, F.LOCKER["y"], 1.25))) for n, s in M.SIDES],
        walk=[dict(name=n, minX=a, maxX=b, aft=c, fore=d_, aftY=r4(z0 - G), foreY=r4(z1 - G), body="", walkable=True) for n, a, b, c, d_, z0, z1 in (("Drill room", -2.2, 2.2, .20, 4.10, F.FP, F.FP), ("Landing", *F.LANDING["x"], F.LANDING["y"][0], 4.18, F.LANDING["z"], F.LANDING["z"]), ("Lock and workshop", -2.4, 2.45, 4.18, 6.66, F.F1, F.F1), ("Cab steps", *F.STAIRS["x"], 5.70, 6.95, F.F1, F.F2), ("Cab", -1.9, 1.9, 6.72, 10.0, F.F2, F.F2), ("Loft", -.98, 1.9, 4.75, 6.70, F.F3, F.F3), ("Deck port", -2.4, -1.45, .1, 4.6, 3.472, 3.472), ("Deck starboard", 1.45, 2.4, .1, 4.6, 3.472, 3.472), ("Aft deck port", -2.4, -1.45, -6.6, -1.1, 2.925, 2.925), ("Aft deck starboard", 1.45, 2.4, -6.6, -1.1, 2.925, 2.925))],
        lamps=[dict(kind="outside", label=l["name"], body="" if l["body"] == "Hull" else l["body"], room="", circuit=c, position=pt(l["at"]), direction=unit(l["d"]), cone=l["size"], radius=l["r"], kilolumen=round(l["power"] * .035, 2), width=0, height=0, color=dict(zip("rgb", l["col"]))) for l, c in lamps]
              + [dict(kind="room", label=n, body="", room=n, circuit=c, position=pt(p), direction=unit(v), cone=0, radius=0, kilolumen=round(k * .06, 2), width=a, height=b, color=dict(zip("rgb", col))) for (n, p, v, a, b, k, col), c in lights],
        screens=[dict(name=f"{q_['page']} {i + 1}", page=q_["page"], body="" if q_["body"] == "Hull" else q_["body"], room="", center=pt(q_["center"]), right=unit(q_["right"]), up=unit(q_["up"]), normal=unit(q_["right"].cross(q_["up"])), width=q_["width"], height=q_["height"]) for i, q_ in enumerate(faces)],
        # One pipe and one drill head are in the model, each with its foot at the origin. These are the places to draw them, in the order the drums fill
        drums=[dict(body="Drum " + n, places=[pt((*F.slot(s, ring, k), F.SIT)) for ring, k, hd in F.contents(F.PIPES)[s] if not hd], head=pt((*F.slot(s, 0, 0), F.SIT)), hand="Arm hand " + n, grip=pt((s * F.ARM["x"], F.ARM["y"] + F.ARM["hold"], F.SIT)), mast=pt((s * F.ARM["x"], F.ARM["y"], 0)), side=s) for n, s in M.SIDES],
        pipe=dict(length=F.PIPE["l"], radius=F.PIPE["r"], count=F.PIPES, kg=F.PIPE["l"] * F.PIPE["kg"], headKg=F.HEAD["kg"], well=pt((0, F.YW, 0)), tip=r4(F.DRIVE["low"] - G)),
        tanks=dict(low=r4(h0 - G), high=r4(T["z"][1] - .14 - G), m3=T["m3"], kg=T["tonnes"] * 1000),
        bodies=[plain(b) for b in M.BODIES.values()], motion=[dict(name=b["name"], parent=b["parent"], joints=[joint(j) for j in b["joints"]]) for b in M.BODIES.values()], channels=list(M.CHANNELS.values()),
        states=[dict(name=n, values=[round(s[c], 5) for c in M.CHANNELS]) for n, s in M.STATES.items()], orders=[dict(name=n, steps=[dict(set=[dict(channel=c, to=v) for c, v in row.items()]) for row in rows_]) for n, rows_ in M.ORDERS.items()],
        holds=[{"channel": c, "from": round(a, 4), "to": round(b, 4), "needs": o_, "min": round(x, 4), "max": round(y, 4)} for (c, a, b), (o_, x, y) in M.HOLDS],
        colliders=[solid(s) for s in S.SOLIDS], sweep=[solid(s) for s in S.SWEEP], underside=[solid(s) for s in S.UNDER], levels=levels)
    p = out / "TurnstonePlan.json"; p.write_text(json.dumps(plan, separators=(",", ":"))); print("PLAN", p.stat().st_size, "bytes,", len(plan["motion"]), "bodies,", len(plan["channels"]), "channels,", len(plan["colliders"]), "solids,", len(plan["lamps"]), "lamps,", len(faces), "screens", flush=True)
