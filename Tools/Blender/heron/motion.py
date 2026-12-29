"""How everything moves, as data the game can read. Blender frame here, table.py turns it into the game's.

A body hangs on its parent and applies its joints in order. A joint slides or turns the body by what one channel says: over the
channel's run from a to b it goes from `least` to `most`, in metres or degrees. The ship is drawn in the state `drawn`: parked on
four legs, engines aft, the frame in the jaws, everything shut."""
from math import atan2, cos, degrees, radians, sin
from size import *

X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
BODIES, CHANNELS = {}, {}


def channel(name, lo, hi, drawn, seconds, unit="share"):
    """seconds is the time for the whole run. These times are a first guess, except those of the lines and the engines."""
    CHANNELS[name] = dict(name=name, min=lo, max=hi, work=drawn, speed=(hi - lo) / seconds, unit=unit)


def body(name, *joints, parent=""): BODIES[name] = dict(name=name, parent=parent, joints=list(joints))
def slide(ch, axis, least, most, a=0.0, b=1.0): return dict(kind="slide", channel=ch, axis=axis, pivot=(0, 0, 0), a=a, b=b, least=least, most=most)
def turn(ch, axis, pivot, least, most, a=0.0, b=1.0): return dict(kind="turn", channel=ch, axis=axis, pivot=pivot, a=a, b=b, least=least, most=most)


# Legs. Below zero a leg reaches down after the ground, in metres. Above it goes up into its sleeve: one is all the way, for flight,
# and with all four at one she kneels. A pad leans 14 degrees in all, not 14 each way
TILT = 14
for n, (s, y) in zip(LEGS, CORNERS):
    up, down, ball = -LEG["kneel"], LEG["stretch"], (s * LEG["x"], y, LEG["ball"])
    channel("leg " + n, -down, 1, 0, 7); body(n, slide("leg " + n, Z, -down, 0, -down, 0), slide("leg " + n, Z, 0, up))
    for ax, v in (("X", X), ("Y", Y)): channel(f"tilt {ax} {n}", -TILT, TILT, 0, 1, "degrees")
    body(n + " foot", *(turn(f"tilt {ax} {n}", v, ball, -TILT, TILT, -TILT, TILT) for ax, v in (("X", X), ("Y", Y))), parent=n)

# Engines: 0 is bell aft, 90 is bell down. The mount rises ten degrees, so the bell leans outward on its way down
E, G = ENGINE, ENGINE["gimbal"]; ca, sa = cos(radians(E["cant"])), sin(radians(E["cant"]))
channel("fans", 0, 360, 0, .5, "degrees")
for i, (s, y) in enumerate(CORNERS):
    n = i + 1; c = (s * E["x"], y, E["z"]); ball = (c[0], y - 1.20, c[2]); across, tall = (ca, 0, s * sa), (-s * sa, 0, ca)
    channel(f"engine {n}", 0, 90, 0, 6, "degrees"); body(f"Engine {n}", turn(f"engine {n}", across, c, 0, 90, 0, 90)); body(f"Fan {n}", turn("fans", Y, c, 0, 360, 0, 360), parent=f"Engine {n}")
    for w, v in (("pitch", across), ("yaw", tall)): channel(f"bell {w} {n}", -G, G, 0, 1.0, "degrees")
    body(f"Bell {n}", *(turn(f"bell {w} {n}", v, ball, -G, G, -G, G) for w, v in (("pitch", across), ("yaw", tall))), parent=f"Engine {n}")

# Hoist
H, F = HOIST, FRAME; cx, cy = H["cross"]; block = (0, LOAD_Y, 0)
channel("trolley along", -cy, cy, 0, 9, "m"); body("Trolley", slide("trolley along", Y, -cy, cy, -cy, cy))
channel("trolley across", -cx, cx, 0, 4.5, "m"); body("Cross slide", slide("trolley across", X, -cx, cx, -cx, cx), parent="Trolley")
channel("jaws", 0, 1, 0, 2); i = 0
for e in (-1, 1):
    for s in (-1, 1): i += 1; body(f"Jaw {i}", turn("jaws", Y, (s * (F["beam"] + .20), LOAD_Y + e * H["jaw_y"], 5.29), 0, -s * 62), parent="Cross slide")
channel("lines", 0, H["drop"], 0, H["drop"] / H["speed"], "m"); body("Hoist block", slide("lines", Z, 0, -H["drop"], 0, H["drop"]), parent="Cross slide")
channel("slew", -H["slew"], H["slew"], 0, 40, "degrees"); body("Lifting frame", turn("slew", Z, block, -H["slew"], H["slew"], -H["slew"], H["slew"]), parent="Hoist block")

# The frame. `frame long` is half its length and `frame wide` half its width, so a room of 6 by 9 m is 3.0 and 4.5
half, (l0, l1, l2), (w0, w1) = F["half"], F["long"], F["wide"]
channel("frame long", l0, l2, l1, 9, "m"); channel("frame wide", w0, w1, w0, 6, "m"); channel("pins", 0, 1, 1, .6)
for e, n in ((-1, "aft"), (1, "fore")): body("Frame end " + n, slide("frame long", (0, e, 0), 0, l2 - half, half, l2), parent="Lifting frame")
for i, (s, e) in enumerate(PLACES):
    n = i + 1; x, y = s * w0, LOAD_Y + e * l1; out = slide("frame wide", (s, 0, 0), 0, w1 - w0, w0, w1)
    body(f"Frame beam {n}", dict(out), parent="Frame end " + ("fore" if e > 0 else "aft"))
    body(f"Carriage {n}", slide("frame long", (0, e, 0), l0 - l1, l2 - l1, l0, l2), parent="Lifting frame"); body(f"Corner {n}", dict(out), parent=f"Carriage {n}")
    body(f"Pin {n}", slide("pins", Z, .12, 0), parent=f"Corner {n}")
    for k in (1, 2): g = 2 * i + k; channel(f"guide {g}", 0, 1, 0, 1.4); body(f"Guide {g}", slide(f"guide {g}", Z, 0, -F["slide"]), parent=f"Corner {n}")

channel("door", 0, 1, 0, 1.6); body("Door", slide("door", X, 0, .17, 0, .2), slide("door", Y, 0, 1.02, .2, 1))


def rooms(bodies):
    """What moves inside, from the register of rooms.py. A door runs from 0 to 1, a lever swings to both sides in degrees."""
    for n, b in bodies.items():
        lo, hi, c = b["min"], b["max"], n.lower(); both = lo < 0 < hi
        channel(c, lo if both else 0, hi if both else 1, 0, 1.1 if "door" in c else .8 if "seat" in c else .3, "degrees" if both else "share")
        run = dict(a=lo, b=hi) if both else {}; body(n, slide(c, b["axis"], lo, hi, **run) if b["kind"] == "slide" else turn(c, b["axis"], b["pivot"], lo, hi, **run), parent=b["parent"])


STATES, ORDERS, HOLDS = {}, {}, []
GUIDES = [f"guide {i + 1}" for i in range(8)]
CLEAR = 1.0                                          # metres of line from which the frame is free of the trolley
ALL = lambda word, v: {f"{word} {n}": v for n in ((1, 2, 3, 4) if word == "engine" else LEGS)}


def finish():
    """States, orders and holds need every channel, so they come last."""
    d = {n: c["work"] for n, c in CHANNELS.items()}; STATES.clear(); HOLDS.clear()
    STATES["drawn"] = d
    STATES["parked"] = dict(d); STATES["parked"]["pins"] = 0
    STATES["kneeling"] = dict(STATES["parked"], **ALL("leg", 1))
    STATES["flight"] = dict(STATES["parked"], **ALL("leg", 1), **ALL("engine", 30)); STATES["flight"].update({"engine 1": 45, "engine 2": 45})
    STATES["hover"] = dict(STATES["flight"], **ALL("engine", 90))
    # Astride a load, standing, the frame a hand over the roof and looking for it
    STATES["finding"] = dict(STATES["parked"], jaws=1, lines=CLEAR, **{g: 1 for g in GUIDES})
    ORDERS.clear(); ORDERS.update({
        "take": [{"door": 0}, {"jaws": 1}, {"pins": 0}, {"lines": CLEAR}, {g: 1 for g in GUIDES}],                                             # then the pilot lowers it onto the roof
        "lock": [{"pins": 1}, {g: 0 for g in GUIDES}],                                                                                      # the pins hold, the guides go up
        "stow": [{"slew": 0, "trolley along": 0, "trolley across": 0}, {g: 0 for g in GUIDES}, {"lines": 0}, {"jaws": 0}],                       # with a room or without
        "let go": [{"pins": 0}],
        "leave": [{"door": 0}, ALL("engine", 90), ALL("leg", 1)],
        "board": [ALL("leg", 1), {"lock door": 0}, {"door": 1}],
        "rise": [{"door": 0}, ALL("leg", 0)],
    })
    # What must be true before a channel may move to where it is asked: (channel, from, to) needs (other, from, to). With from above to
    # the other has to stand outside the two. `check.py ranges` plays with every channel at random and finds the pairs that miss here
    h = lambda a, b: HOLDS.append((a, b)); near = .02
    h(("door", near, 1), ("lock door", 0, near)); h(("lock door", near, 1), ("door", 0, near))      # one of the two is always shut
    h(("lines", near, H["drop"]), ("jaws", .98, 1)); h(("jaws", 0, .98), ("lines", 0, .005))
    h(("frame wide", w0 + near, w1), ("frame long", l1 - .001, l2)); h(("frame long", l0, l1 - .001), ("frame wide", w0, w0 + near))        # the wide beams come out of the ends, which stay with the long beams
    # The frame turns and changes its size only below the jaws and the trolley, and goes up into them straight and in one of its sizes
    for a, b in ((-H["slew"], -.5), (.5, H["slew"])): h(("slew", a, b), ("lines", CLEAR, H["drop"]))
    h(("frame long", l0, l2), ("lines", CLEAR, H["drop"])); h(("frame wide", w0, w1), ("lines", CLEAR, H["drop"])); h(("lines", 0, CLEAR), ("slew", -.5, .5)); h(("lines", 0, CLEAR), ("frame long", l1 - .001, l0 + .001))


def holds(needs, now):
    lo, hi = needs
    return lo <= now <= hi if lo <= hi else now >= lo or now <= hi


def solve(values):
    """The same sums as ChannelRig.Pose: where each body stands, as matrices."""
    from mathutils import Matrix, Vector as V
    out = {}
    def one(n):
        if n in out: return out[n]
        b = BODIES[n]; m = one(b["parent"]).copy() if b["parent"] else Matrix()
        for j in b["joints"]:
            t = min(1, max(0, (values[j["channel"]] - j["a"]) / (j["b"] - j["a"]))); v = j["least"] + (j["most"] - j["least"]) * t; p, a = V(j["pivot"]), V(j["axis"])
            m = m @ (Matrix.Translation(a * v) if j["kind"] == "slide" else Matrix.Translation(p) @ Matrix.Rotation(radians(v), 4, a) @ Matrix.Translation(-p))
        out[n] = m; return m
    for n in BODIES: one(n)
    return out
