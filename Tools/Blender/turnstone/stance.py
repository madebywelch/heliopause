"""Where every moving body stands. The model is drawn at work: tower up, seal down, feet screwed in, stair down, doors shut."""
from math import radians, atan2, degrees, sin, cos
from mathutils import Matrix, Vector as V
import facts as F

WAIT, REST = 55.0, 118.0                        # where an arm waits with the next pipe; where it rests when the seal or the tower moves
WORK = dict(tower=1.0, ql=3.0, well=0.0, jaws=0.0, hatch=1.0, arm=(REST, REST), reach=(0, 0), lift=(0, 0), chute=0.0, slats=0.0, flap=(0, 0), ladder=0.0, rail=0.0, thump=0.0,
            seat=0.0, gear=(0, 0, 0, 0), screw=0.0, stair=0.0, door=0.0, bell=(0, 0), nozzle=0.0, stick=(0, 0), throttle=0.0, boom=0.0, spin=(0, 0), rooms={})
PARKED = dict(WORK, tower=0.0, ql=F.DRIVE["stow"], well=1.0, hatch=0.0, chute=1.0, slats=1.0, rail=1.0, screw=1.0)
FLIGHT = dict(PARKED, gear=(1, 1, 1, 1), stair=1.0, ladder=1.0)
SEARCH = dict(FLIGHT, boom=1.0)                 # low and slow over the ground, scanner out
SIDES = (("starboard", 1), ("port", -1))


def about(p, *r):
    m = Matrix.Translation(p)
    for a, ax in r: m = m @ Matrix.Rotation(radians(a), 4, ax)
    return m @ Matrix.Translation(-V(p))


def squeeze(p, axis, k):
    """Slats that roll up: the curtain keeps one edge at p and gets shorter along an axis."""
    return Matrix.Translation(p) @ Matrix.Scale(max(k, .001), 4, V(axis)) @ Matrix.Translation(-V(p))


def solve(st):
    s = dict(WORK, **st); T = Matrix.Translation; M = {}; mix = lambda a, b, t: a + (b - a) * t
    M["Tower"] = about((0, *F.MAST["pivot"]), (90 * (1 - s["tower"]), "X")); M["Drive"] = T((0, 0, s["ql"] - F.DRIVE["low"])); M["Well"] = T((0, 0, F.WELL["up"] * s["well"]))
    # The rams follow the mast from one node of the table to the next
    R = F.RAMS; at = F.ram_steps(); k = min(int(s["tower"] * R["steps"]), R["steps"] - 1); f = s["tower"] * R["steps"] - k; a, l = (mix(at[k][j], at[k + 1][j], f) for j in (1, 2)); d = V((0, R["eye"][0] - R["base"][0], R["eye"][1] - R["base"][1]))
    for n, k in SIDES: M["Ram " + n] = about((k * R["x"], *R["base"]), (a, "X")); M["Ram rod " + n] = M["Ram " + n] @ T(d.normalized() * (l - d.length))
    for i in range(3): a = radians(120 * i + 90); M[f"Jaw {i + 1}"] = M["Well"] @ T(V((cos(a), sin(a), 0)) * F.JAW["open"] * s["jaws"])
    for n, k in (("Hatch fore", 1), ("Hatch aft", -1)): M[n] = T((0, k * F.BELLY["slide"] * s["hatch"], 0))
    # The chute hangs on two links, so it stays level while it swings up under the belly
    c = F.CHUTE; a = radians(c["turn"] * s["chute"]); L = c["pivot"] - c["z"]; M["Chute"] = T((L * sin(a), 0, L * (1 - cos(a))))
    for i, x in enumerate(c["links"]): M[f"Chute link {i + 1}"] = about((x, F.YW, c["pivot"]), (-c["turn"] * s["chute"], "Y"))
    for i, (n, k) in enumerate(SIDES):
        R = about((k * F.ARM["x"], F.ARM["y"], 0), (-k * s["arm"][i], "Z")); M["Arm " + n] = R @ T((0, 0, s["lift"][i])); M["Arm hand " + n] = R @ T((0, s["reach"][i], s["lift"][i]))
        M["Drum " + n] = about((k * F.DRUM["x"], F.DRUM["y"], 0), (s["spin"][i], "Z"))
        M["Hose flap " + n] = about((k * 2.668, F.LOCKER["y"], F.LOCKER["z"] + F.LOCKER["hz"] - .018), (-k * 86 * s["flap"][i], "Y"))
        M["Ladder " + n] = T((0, 0, F.LADDER["up"] * s["ladder"]))
        M["Rail " + n] = about((k * 2.14, 0, 3.53), (-k * 90 * s["rail"], "Y"))
    M["Slats"] = squeeze((0, F.SLATS["y"][0], 0), (0, 1, 0), mix(.10, 1, s["slats"]))
    (fx, fz) = F.LEG["foot"]
    for i, L in enumerate(F.LEGS):
        hx, hz = L["hip"]; a = V((L["s"] * fx, L["y"], fz)); d = (a - V((L["s"] * hx, L["y"], hz))).normalized(); g = s["gear"][i]; m = T(d * (-F.LEG["up"] * g)) if g >= 0 else T(d * -g)
        M[L["name"]] = m; M[L["name"] + " foot"] = m @ about(a, *s.get("tilt", {}).get(i, ())); M[L["name"] + " screws"] = M[L["name"] + " foot"] @ T((0, 0, F.LEG["screw"] * s["screw"]))
        if i == 0: M["Thumper"] = M[L["name"] + " foot"] @ T((0, 0, F.THUMPER["lift"] * s["thump"]))
    for k, n in ((1, "Bell starboard"), (-1, "Bell port")): M[n] = about((k * F.POD["x"], F.BELL["pivot"], F.POD["z"]), (s["bell"][0], "X"), (s["bell"][1], "Z"))
    for e in F.LIFT: M["Lift " + e["name"]] = about((e["x"], e["y"], e["top"] + .10), (s["nozzle"], "X"))
    A = F.AIRSTAIR; f = degrees(atan2(A["top"] - .10, A["run"])) + 90; M["Stair"] = about((A["x"], F.OUTER["y"], A["top"] - .04), (-f * s["stair"], "Y"))
    q = s["door"]; o = F.OUTER; M["Crew door"] = T((o["out"] * min(1, q * 4), o["slide"] * max(0, (q - .25) / .75), o["rise"] * min(1, q * 4)))
    M["Boom middle"] = T(V(F.BOOM["axis"]).normalized() * F.BOOM["out"] * .5 * s["boom"])
    M["Boom"] = T(V(F.BOOM["axis"]).normalized() * F.BOOM["out"] * s["boom"])
    # seat: 0 stands aside and faces the steps, 1 is at work. It slides on its bar first, then turns
    q = s["seat"]; x, y = F.DRILLSEAT; M["Drill seat"] = T((F.SEATREST["x"] * (1 - q), 0, 0)) @ about((x, y, 0), (F.SEATREST["turn"] * (1 - q), "Z"))
    for n, (d, v) in {"Pool door": ((1, 0, 0), F.POOLDOOR["slide"]), "Shop door": ((0, 1, 0), F.SHOPDOOR["slide"])}.items(): M[n] = T(V(d) * v * s["rooms"].get(n, 0))
    q = F.STICK; M["Stick"] = about(q, (s["stick"][0], "X"), (s["stick"][1], "Y")); M["Throttle"] = about((-q[0], q[1], q[2]), (s["throttle"], "X"))
    M["Toilet door"] = about((F.WCDOOR["x"][1] + .017, F.WC["y"][1] + .038, 0), (-88 * s["rooms"].get("Toilet door", 0), "Z"))
    drawer = F.STORE
    M[drawer["name"]] = T((-drawer["travel"] * s["rooms"].get(drawer["name"], 0), 0, 0))
    return M


def apply(bodies, st, root=Matrix()):
    M = solve(st)
    for n, e in bodies.items():
        if n == "Root": e.matrix_basis = root
        elif n in M: e.matrix_basis = M[n]
    return M
