"""How everything moves, as data the game can read. Blender frame here, table.py turns it into the game's.

A body hangs on its parent and applies its joints in order. A joint slides, turns or shortens the body by what one channel
says: over the channel's run from a to b it goes from `least` to `most`, in metres, degrees or as a share of its length.
stance.py is the drawing of the same motion, and check.py holds the two against each other."""
from math import atan2, cos, degrees, radians, sin, sqrt
import facts as F

SIDES = (("starboard", 1), ("port", -1))
X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
BODIES, CHANNELS = {}, {}


def channel(name, lo, hi, work, seconds, unit="share"):
    """seconds is the time for the whole run. These times are a first guess, except those of the arms and the drive."""
    CHANNELS[name] = dict(name=name, min=lo, max=hi, work=work, speed=(hi - lo) / seconds, unit=unit)


def body(name, *joints, parent=""): BODIES[name] = dict(name=name, parent=parent, joints=list(joints))
def slide(ch, axis, least, most, a=0.0, b=1.0): return dict(kind="slide", channel=ch, axis=axis, pivot=(0, 0, 0), a=a, b=b, least=least, most=most)
def turn(ch, axis, pivot, least, most, a=0.0, b=1.0): return dict(kind="turn", channel=ch, axis=axis, pivot=pivot, a=a, b=b, least=least, most=most)
def squeeze(ch, axis, pivot, least, most, a=0.0, b=1.0): return dict(kind="squeeze", channel=ch, axis=axis, pivot=pivot, a=a, b=b, least=least, most=most)


D, A = F.DRIVE, F.ARM
channel("tower", 0, 1, 1, 7); body("Tower", turn("tower", X, (0, *F.MAST["pivot"]), 90, 0))
# A ram has to point at its eye while that goes round the hinge. No single joint does this, so many short ones follow each other
P = F.RAMS; way = (P["eye"][0] - P["base"][0], P["eye"][1] - P["base"][1]); way = (0, *(c / sqrt(way[0] ** 2 + way[1] ** 2) for c in way)); pieces = list(zip(F.ram_steps(), F.ram_steps()[1:]))
for n, s in SIDES:
    body("Ram " + n, *(turn("tower", X, (s * P["x"], *P["base"]), q[1] - r[1], 0, q[0], r[0]) for q, r in pieces))
    body("Ram rod " + n, *(slide("tower", way, q[2] - r[2], 0, q[0], r[0]) for q, r in pieces), parent="Ram " + n)
channel("drive", D["low"], D["high"], 3.0, 1.35, "m"); body("Drive", slide("drive", Z, 0, D["high"] - D["low"], D["low"], D["high"]))
# What hangs in the hole. It is drawn with its upper end at the lowest place of the drive, goes with the drive while that holds it and stays when the jaws do
channel("string", D["low"], D["high"], 3.0, 1.35, "m"); channel("string turn", 0, 360, 0, .5, "degrees")
body("String", slide("string", Z, 0, D["high"] - D["low"], D["low"], D["high"]), turn("string turn", Z, (0, F.YW, 0), 0, 360, 0, 360))
channel("well", 0, 1, 0, 4); body("Well", slide("well", Z, 0, F.WELL["up"]))
channel("jaws", 0, 1, 0, .25)
for i in range(3):
    a = radians(120 * i + 90); body(f"Jaw {i + 1}", slide("jaws", (cos(a), sin(a), 0), 0, F.JAW["open"]), parent="Well")
channel("belly doors", 0, 1, 1, 3)
for n, k in (("Hatch fore", 1), ("Hatch aft", -1)): body(n, slide("belly doors", (0, k, 0), 0, F.BELLY["slide"]))
C = F.CHUTE; channel("chute", 0, 1, 0, 3); hang = (C["links"][0], F.YW, C["pivot"]); end = (C["links"][0], F.YW, C["z"])
body("Chute", turn("chute", Y, hang, 0, -C["turn"]), turn("chute", Y, end, 0, C["turn"]))                       # swings on two links and stays level
for i, x in enumerate(C["links"]): body(f"Chute link {i + 1}", turn("chute", Y, (x, F.YW, C["pivot"]), 0, -C["turn"]))
channel("hood", 0, 1, 0, 4); channel("rails", 0, 1, 0, 3); channel("ladders", 0, 1, 0, 2)
for n, s in SIDES:
    # The arm turns from the well at -11 degrees to the gate of its drum at 145. Beyond both it runs into its own mast
    channel("arm " + n, -12, 147, 118, 1.06, "degrees"); channel("reach " + n, 0, .38, 0, .25, "m"); channel("lift " + n, 0, A["lift"], 0, .15, "m"); channel("drum " + n, -360, 360, 0, 12, "degrees")
    body("Arm " + n, turn("arm " + n, Z, (s * A["x"], A["y"], 0), s * 180, -s * 180, -180, 180), slide("lift " + n, Z, 0, A["lift"], 0, A["lift"]))
    body("Arm hand " + n, slide("reach " + n, Y, 0, .38, 0, .38), parent="Arm " + n)
    body("Drum " + n, turn("drum " + n, Z, (s * F.DRUM["x"], F.DRUM["y"], 0), -360, 360, -360, 360))
    channel("hose lid " + n, 0, 1, 0, 1.6); body("Hose flap " + n, turn("hose lid " + n, Y, (s * 2.668, F.LOCKER["y"], F.LOCKER["z"] + F.LOCKER["hz"] - .018), 0, -s * 86))
    body("Ladder " + n, slide("ladders", Z, 0, F.LADDER["up"]))
    body("Rail " + n, turn("rails", Y, (s * 2.14, 0, 3.53), 0, -s * 90))
body("Hood", squeeze("hood", Y, (0, F.HOOD["y"][1], 0), F.HOOD["packed"], 1))
G = F.LEG
for i, L in enumerate(F.LEGS):
    n, s = L["name"], L["s"]; hx, hz = L["hip"]; foot = (s * G["foot"][0], L["y"], G["foot"][1]); d = (foot[0] - s * hx, 0, foot[2] - hz); l = sqrt(d[0] ** 2 + d[2] ** 2); d = (d[0] / l, 0, d[2] / l)
    # Below zero the leg reaches down after the ground, in metres. Above it goes up into its collar, one is all the way
    channel("leg " + n, -G["reach"], 1, 0, 6); body(n, slide("leg " + n, d, G["reach"], 0, -G["reach"], 0), slide("leg " + n, d, 0, -G["up"]))
    for ax, v in (("X", X), ("Y", Y)): channel(f"tilt {ax} {n}", -G["tilt"], G["tilt"], 0, 1, "degrees")
    body(n + " foot", *(turn(f"tilt {ax} {n}", v, foot, -G["tilt"], G["tilt"], -G["tilt"], G["tilt"]) for ax, v in (("X", X), ("Y", Y))), parent=n)
    body(n + " screws", slide("screws", Z, 0, G["screw"]), parent=n + " foot")
channel("screws", 0, 1, 0, 5); channel("thumper", 0, 1, 0, 1.2); body("Thumper", slide("thumper", Z, 0, F.THUMPER["lift"]), parent="Fore starboard foot")
W = F.BELL["swing"]; channel("bell pitch", -W, W, 0, 1.3, "degrees"); channel("bell yaw", -W, W, 0, 1.3, "degrees"); channel("lift engines", -8, 8, 0, 1.2, "degrees")
for n, s in SIDES: p = (s * F.POD["x"], F.BELL["pivot"], F.POD["z"]); body("Bell " + n, turn("bell pitch", X, p, -W, W, -W, W), turn("bell yaw", Z, p, -W, W, -W, W))
for e in F.LIFT: body("Lift " + e["name"], turn("lift engines", X, (e["x"], e["y"], e["top"] + .10), -8, 8, -8, 8))
# Below nought the stair hangs lower than on level ground, for a slope
S = F.AIRSTAIR; f = degrees(atan2(S["top"] - .10, S["run"])) + 90; channel("stair", -.1, 1, 0, 3); body("Stair", turn("stair", Y, (S["x"], F.OUTER["y"], S["top"] - .04), .1 * f, -f, -.1, 1))
O = F.OUTER; channel("crew door", 0, 1, 0, 1.6); body("Crew door", slide("crew door", X, 0, O["out"], 0, .25), slide("crew door", Z, 0, O["rise"], 0, .25), slide("crew door", Y, 0, O["slide"], .25, 1))
B = F.BOOM; l = sqrt(sum(c * c for c in B["axis"])); a = tuple(c / l for c in B["axis"]); channel("scanner", 0, 1, 0, 5); body("Boom middle", slide("scanner", a, 0, B["out"] / 2)); body("Boom", slide("scanner", a, 0, B["out"]))
# Under the hands of the pilot
q = F.STICK; channel("stick pitch", -14, 14, 0, .2, "degrees"); channel("stick roll", -16, 16, 0, .2, "degrees"); channel("throttle", -12, 0, 0, .2, "degrees")
body("Stick", turn("stick pitch", X, q, -14, 14, -14, 14), turn("stick roll", Y, q, -16, 16, -16, 16)); body("Throttle", turn("throttle", X, (-q[0], q[1], q[2]), -12, 0, -12, 0))
channel("drill seat", 0, 1, 0, 3); body("Drill seat", slide("drill seat", X, F.SEATREST["x"], 0), turn("drill seat", Z, (*F.DRILLSEAT, 0), F.SEATREST["turn"], 0))
for n, v, q in (("Pool door", X, F.POOLDOOR["slide"]), ("Shop door", Y, F.SHOPDOOR["slide"])): channel(n.lower(), 0, 1, 0, 1.1); body(n, slide(n.lower(), v, 0, q))
channel("toilet door", 0, 1, 0, 1.1); body("Toilet door", turn("toilet door", Z, (F.WCDOOR["x"][1] + .017, F.WC["y"][1] + .038, 0), 0, -88))
S = F.STORE
channel(S["name"].lower(), 0, 1, 0, .64); body(S["name"], slide(S["name"].lower(), (-1, 0, 0), 0, S["travel"]))
h0, h1 = F.TANKS["glass"]
for i in (1, 2): channel(f"tank {i}", 0, 1, 0, 120); body(f"Tank {i} level", squeeze(f"tank {i}", Y, (0, h0, 0), .001, 1)); body(f"Tank {i} mark", slide(f"tank {i}", Y, 0, h1 - h0))

# The order of things. Every row is one step: its channels run together, and the next row waits for all of them. The chute stays
# up while the seal passes it: with the chute down the skirt of the seal runs into its end, which check.py found on the way
WAIT, REST = 55, 118
LEGS = [L["name"] for L in F.LEGS]
ORDERS = {
    "work": [{"screws": 0}, {"hood": 0, "stair": 0, "ladders": 0}, {"rails": 0}, {"tower": 1}, {"belly doors": 1}, {"drive": D["high"], "string": D["high"]}, {"well": 0}, {"chute": 0}, {"well hose": 1}, {"arm starboard": WAIT, "arm port": WAIT}],
    "leave": [{"reach starboard": 0, "reach port": 0}, {"arm starboard": REST, "arm port": REST, "lift starboard": 0, "lift port": 0, "jaws": 0}, {"well hose": 0, "drive": D["high"], "string": D["high"]}, {"chute": 1}, {"well": 1}, {"belly doors": 0, "drive": D["stow"], "string": D["stow"]}, {"tower": 0},
              {"hood": 1}, {"rails": 1}, {"screws": 1}, {"ladders": 1, "stair": 1, "crew door": 0}, {"leg " + n: 1 for n in LEGS}],
    "search": [{"scanner": 1}], "home": [{"scanner": 0}],
}
channel("well hose", 0, 1, 1, 2)
STATES = {
    "work": {n: c["work"] for n, c in CHANNELS.items()},
}
STATES["parked"] = dict(STATES["work"], **{"tower": 0, "drive": D["stow"], "string": D["stow"], "well": 1, "belly doors": 0, "chute": 1, "hood": 1, "rails": 1, "screws": 1, "well hose": 0})
STATES["flight"] = dict(STATES["parked"], **{"stair": 1, "ladders": 1}, **{"leg " + n: 1 for n in LEGS})
STATES["search"] = dict(STATES["flight"], scanner=1)

# What must be true before a channel may move to where it is asked: (channel, from, to) needs (other, from, to). With from above
# to the other has to stand outside the two. The seal lifts a ship on a light world if the screws do not hold, and the tower and
# the arms share one room. `check.py ranges` plays with every channel at random and finds the pairs that miss here
OTHER = {"starboard": "port", "port": "starboard"}
HOLDS = [
    (("well", 0, .98), ("screws", 0, .02)), (("well", 0, .98), ("belly doors", .98, 1)), *((("well", a, b), ("chute", .98, 1)) for a, b in ((0, .98), (.98, 1))), (("chute", 0, .98), ("well", 0, .02)),
    (("well", .02, 1), ("drive", D["stow"] - .01, D["high"])),
    (("tower", 0, .98), ("arm starboard", REST - 1, REST + 1)), (("tower", 0, .98), ("arm port", REST - 1, REST + 1)), (("tower", 0, .98), ("well", .98, 1)), (("tower", 0, .98), ("drive", D["low"], D["stow"] + .01)), (("tower", .02, 1), ("hood", 0, .005)), (("hood", .005, 1), ("tower", 0, .02)),
    (("belly doors", 0, .98), ("well", .98, 1)), (("belly doors", 0, .98), ("chute", .98, 1)),
    *(((f"leg {n}", .02, 1), (o, .98, 1)) for n in LEGS for o in ("screws", "stair")),
    (("scanner", .02, 1), ("leg " + LEGS[0], .98, 1)),
    (("screws", .02, 1), ("well", .98, 1)), (("well", 0, .98), ("tower", .98, 1)), (("well", .02, 1), ("well hose", 0, .02)), (("well hose", .02, 1), ("well", 0, .02)),
    (("drive", D["stow"] + .01, D["high"]), ("tower", .98, 1)), (("drive", D["low"], D["stow"] - .01), ("well", 0, .02)),
    # An arm turns only when it is drawn in, and reaches out only at the well or at the gate of its drum, which stands still meanwhile
    *(h for n, o in OTHER.items() for h in (
        (("arm " + n, -12, 147), ("reach " + n, 0, .02)), (("arm " + n, -12, REST - 1), ("tower", .98, 1)), (("arm " + n, REST + 1, 147), ("tower", .98, 1)),
        (("arm " + n, -12, 20), ("arm " + o, 50, 147)), (("reach " + n, .02, .38), ("arm " + n, 144, -9)), (("drum " + n, -360, 360), ("reach " + n, 0, .02)),
        (("lift " + n, .02, A["lift"]), ("tower", .98, 1)), (("lift " + n, .02, A["lift"]), ("arm " + o, -12, 60)), (("arm " + n, 60, 147), ("lift " + o, 0, .02)))),
    # The folded stair stands before the door, up to 40 degrees it stays below the sill. A tilted foot does not fit under its collar
    (("crew door", .02, 1), ("stair", -.1, .31)), (("stair", .31, 1), ("crew door", 0, .02)),
    *(h for n in LEGS for c in ("tilt X " + n, "tilt Y " + n) for h in (((f"leg {n}", .02, 1), (c, -1, 1)), ((c, -G["tilt"], -1), ("leg " + n, -G["reach"], .02)), ((c, 1, G["tilt"]), ("leg " + n, -G["reach"], .02)))),
]


def holds(needs, now):
    lo, hi = needs
    return lo <= now <= hi if lo <= hi else now >= lo or now <= hi


def names(st):
    """A stance of stance.py from channels, for the checks."""
    g = lambda k: (st[k + " starboard"], st[k + " port"])
    return dict(tower=st["tower"], ql=st["drive"], well=st["well"], jaws=st["jaws"], hatch=st["belly doors"], arm=g("arm"), reach=g("reach"), lift=g("lift"), chute=st["chute"], hood=st["hood"], flap=g("hose lid"), ladder=st["ladders"], rail=st["rails"],
                thump=st["thumper"], seat=st["drill seat"], gear=tuple(st["leg " + n] for n in LEGS), screw=st["screws"], stair=st["stair"], door=st["crew door"], bell=(st["bell pitch"], st["bell yaw"]), nozzle=st["lift engines"], stick=(st["stick pitch"], st["stick roll"]), throttle=st["throttle"], boom=st["scanner"], spin=g("drum"),
                rooms={n: st[n.lower()] for n in ("Pool door", "Shop door", "Toilet door", F.STORE["name"])}, tilt={i: ((st["tilt X " + n], "X"), (st["tilt Y " + n], "Y")) for i, n in enumerate(LEGS)})
