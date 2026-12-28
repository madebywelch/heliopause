"""Turn a flight state into one matrix per moving body. The game does the same sums from the same table."""
from math import cos, radians, sin, atan2
from mathutils import Matrix, Vector as V, Quaternion
from plan import *

REST = dict(bump=(0, 0, 0, 0), up=0.0, tilt=((0, 0),) * 4, bell=((0, 0), (0, 0)), lift=(0, 0, 0, 0), drop=(0, 0, 0, 0), claw=(0, 0, 0, 0), ramp=0.0, door=0.0, stair=0.0, cab=0.0, ground=0.0, open={})


def about(p, m):
    return Matrix.Translation(p) @ m.to_4x4() @ Matrix.Translation(-V(p))


def aim(p0, q0, p1, q1, stretch=False):
    """Carry a part built from pin p0 toward q0 onto the line p1 to q1."""
    p0, q0, p1, q1 = map(V, (p0, q0, p1, q1))
    r = (q0 - p0).rotation_difference(q1 - p1).to_matrix().to_4x4()
    m = Matrix.Translation(p1) @ r
    if stretch:
        d, s = (q0 - p0).normalized(), (q1 - p1).length / (q0 - p0).length
        m = m @ Matrix.Scale(s, 4, d)
    return m @ Matrix.Translation(-p0)


def solve(bodies, **state):
    s = dict(REST, **state)
    M = {"": Matrix()}
    slide = lambda x, y, z: Matrix.Translation((x, y, z))
    for i, L in enumerate(LEGS):
        nm = L["name"]; up, b = s["up"] * L["up"], s["bump"][i]
        M[f"Leg tube {nm}"] = slide(0, 0, up); M[f"Leg piston {nm}"] = slide(0, 0, up + b)
        px, py = s["tilt"][i]
        M[f"Leg foot {nm}"] = slide(0, 0, up + b) @ about((L["x"], L["y"], FOOT["ankle"]), Matrix.Rotation(radians(px), 3, "X") @ Matrix.Rotation(radians(py), 3, "Y"))
        a0, b0, c0 = torque_links(0, 0); a1, b1, c1 = torque_links(b, up)
        P = lambda q: V((L["x"] + L["s"] * q[0], L["y"], q[1]))
        M[f"Leg link upper {nm}"] = aim(P(a0), P(c0), P(a1), P(c1)); M[f"Leg link lower {nm}"] = aim(P(b0), P(c0), P(b1), P(c1))
    for i, nm in enumerate(("starboard", "port")):
        a, b = s["bell"][i]
        M[f"Bell {nm}"] = about((NAC["x"] * (1, -1)[i], BELL["pivot"], NAC["z"]), Matrix.Rotation(radians(a), 3, "X") @ Matrix.Rotation(radians(b), 3, "Z"))
    for i, L in enumerate(LIFT):
        M[f"Lift nozzle {L['name']}"] = about((L["x"], L["y"], L["pivot"]), Matrix.Rotation(radians(s["lift"][i]), 3, "X"))
    for i, (cx, cy, _) in enumerate(STATIONS):
        n = i + 1; d = slide(0, 0, -s["drop"][i]); M[f"Spreader {n}"] = d
        for j, (e, v) in enumerate(((1, 1), (1, -1), (-1, 1), (-1, -1))):
            M[f"Claw {n}.{j + 1}"] = d @ about((cx + e * POD["pin_x"], cy + v * POD["pin_y"], CLAW["z"]), Matrix.Rotation(radians(v * s["claw"][i]), 3, "X"))
    a, b = ramp_pose(s["ramp"])
    a, b = a - s["ground"] * (s["ramp"] > .999), b - s["ground"] * (s["ramp"] > .999)
    M["Ramp inner"] = about(bodies["Ramp inner"]["pivot"], Matrix.Rotation(radians(90 - a), 3, "X"))
    M["Ramp outer"] = M["Ramp inner"] @ about(bodies["Ramp outer"]["pivot"], Matrix.Rotation(radians(a - b - 180), 3, "X"))
    toe = 0.0 if s["ramp"] < .86 else (s["ramp"] - .86) / .14 * TOE
    M["Ramp toe"] = M["Ramp outer"] @ about(bodies["Ramp toe"]["pivot"], Matrix.Rotation(radians(toe), 3, "X"))
    t = s["door"]; o, l = min(1, t / .18), max(0, (t - .18) / .82)
    M["Crew door"] = slide(-DOOR["out"] * o, DOOR["slide"] * l * l * (3 - 2 * l), 0)
    M["Stair"] = slide(0, 0, s["stair"]); M["Cab"] = slide(0, 0, s["cab"])
    if "Ramp bridge" in bodies: s["open"] = dict({"Ramp bridge": ramp_bridge(a)}, **s["open"])
    for n in bodies: rooms(bodies, M, s["open"], n)
    # Everything that only follows: rams, wires, coils
    todo = {n: b for n, b in bodies.items() if n not in M}
    for n, b in todo.items():                         # toward names the body that carries the other pin
        M[n] = aim(b["pivot"], b["point"], M[b["parent"]] @ V(b["pivot"]), M[b["toward"]] @ V(b["point"]), b["kind"] == "stretch")
    return M


def rooms(bodies, M, value, n):
    """Whatever a hand moves inside: value holds metres for a slide, degrees for a hinge, two tilts for a stick."""
    b = bodies.get(n)
    if n in M or b is None or b["kind"] not in ("slide", "hinge", "ball", "repeat") or not b.get("room"): return
    rooms(bodies, M, value, b["parent"])
    v, a = value.get(n, 90.0 if n == "Ramp bridge" else 0.0), V(b["axis"])
    if b["kind"] == "slide": m = Matrix.Translation(a * v)
    elif b["kind"] == "hinge": m = about(b["pivot"], Matrix.Rotation(radians(v), 3, a))
    elif b["kind"] == "ball" and v: m = about(b["pivot"], Matrix.Rotation(radians(v[0]), 3, "X") @ Matrix.Rotation(radians(v[1]), 3, "Y"))
    else: m = Matrix()
    M[n] = M[b["parent"]] @ m


def chain(bodies, M, value):
    """The hoist's chain is one pair of links. Draw it again every step down to the hook."""
    b = bodies["Hoist chain"]; drop = value.get(b["follows"], 0.0)
    return [M["Hoist chain"] @ Matrix.Translation(V(b["axis"]) * b["step"] * i) for i in range(1, int(drop / b["step"] + .999))]


def fold(bodies):
    """The ramp is easiest to draw flat. This folds it shut, so the files hold the parked ship."""
    M = {"": Matrix(), "Ramp inner": about((0, RAMP["y"], RAMP["z"]), Matrix.Rotation(radians(-90), 3, "X"))}
    M["Ramp outer"] = M["Ramp inner"] @ about(bodies["Ramp outer"]["pivot"], Matrix.Rotation(radians(180), 3, "X")); M["Ramp toe"] = M["Ramp outer"]
    for n, b in bodies.items():
        if n.startswith("Ramp ram"): M[n] = aim(b["pivot"], b["point"], M[b["parent"]] @ V(b["pivot"]), M[b["toward"]] @ V(b["point"]))
    del M[""]
    return M


TOE = 5.0                                            # the lip lies flatter than the leaf when it lands
CRUISE = dict(up=1.0, bump=(-FOOT["droop"],) * 4, stair=STAIR["up"])
