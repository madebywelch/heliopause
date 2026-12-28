"""How everything moves, as data the game can read. Blender frame here, table.py turns it into the game's.

A body hangs on its parent and applies its joints in order. A joint slides or turns the body by what one channel says: over the
channel's run from a to b it goes from `least` to `most`, in metres or degrees. Every body is drawn where all its channels are at
their `drawn` value. What moves on a curve does so in short straight runs."""
from math import degrees, radians
import numpy as np
from mathutils import Matrix, Vector as V
import ship as W

X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
BODIES, CHANNELS, STATES, ORDERS, HOLDS, SWINGS = {}, {}, {}, {}, [], {}
ENGINES = [f"{n} {s}" for n in ("fore", "aft") for s in ("port", "starboard")]         # as every ship has them: port, starboard, fore then aft
TILT, REST, HOVER = 14, 90, 90


def channel(name, lo, hi, drawn, seconds, unit="share"):
    """seconds is the time for the whole run. These times are a first guess."""
    CHANNELS[name] = dict(name=name, min=lo, max=hi, work=drawn, speed=(hi - lo) / seconds, unit=unit)


def body(name, *joints, parent=""): BODIES[name] = dict(name=name, parent=parent, joints=list(joints))
def slide(ch, axis, least, most, a=0.0, b=1.0): return dict(kind="slide", channel=ch, axis=tuple(axis), pivot=(0, 0, 0), a=a, b=b, least=least, most=most)
def turn(ch, axis, pivot, least, most, a=0.0, b=1.0): return dict(kind="turn", channel=ch, axis=tuple(axis), pivot=tuple(pivot), a=a, b=b, least=least, most=most)


def track(ch, axis, pivot, keys):
    """A way in the plane across `axis`: keys are (channel, where the pivot stands, angle), the first one as drawn."""
    out = []
    for (a, p, _), (b, q, _) in zip(keys, keys[1:]):
        d = V(q) - V(p)
        if d.length > 1e-6: out.append(slide(ch, d.normalized(), 0, d.length, a, b))
    return out + [turn(ch, axis, pivot, 0, h - g, a, b) for (a, _, g), (b, _, h) in zip(keys, keys[1:]) if abs(h - g) > 1e-6]


def build():
    for t in (BODIES, CHANNELS, STATES, ORDERS, SWINGS): t.clear()
    HOLDS.clear(); D = W.DOOR
    channel("door", 0, 1, 0, 1.6); body("Door", slide("door", X, 0, D["out"], 0, .15), slide("door", Y, 0, -D["slide"], .15, 1))
    # Disengage the gasket before sliding. The return stroke seats it last.
    for label, d in W.INNER_TRAVEL.items():
        ax, away = (Y, (-1, 0, 0)) if label == "washroom" else (X, Y)
        n = "Door " + label
        ch = n.lower()
        channel(ch, 0, 1, 0, 1.1)
        body(n, slide(ch, ax, 0, d, .09, 1), slide(ch, away, 0, .009, 0, .09))
    channel("roof window", 0, 1, 0, 2.5); a, o = W.roof_hinge(); body("Roof window", turn("roof window", a, o, 0, W.ROOF_SWING))
    for n, _ in W.TOUCH:
        channel(n.lower(), 0, 1, 0, .7)
        if n == W.STORE["name"]: body(n, slide(n.lower(), Y, 0, W.STORE["travel"]))
        else: body(n, slide(n.lower(), X, 0, .42 if n.startswith("Drawer") else .30))
    # Engines: 0 is level, 90 is nozzle down
    channel("fans", 0, 360, 0, .5, "degrees")
    for e in ENGINES:
        n, s = e.split(); p = ((1 if s == "starboard" else -1) * W.POD["x"], W.ARCH["y"][n == "aft"], W.ARCH["z"]); c = "engine " + e
        channel(c, -15, 100, 0, 4.5, "degrees"); body("Engine " + e, turn(c, X, p, -15, 100, -15, 100)); body("Fan " + e, turn("fans", Y, p, 0, 360, 0, 360), parent="Engine " + e)
    for leg in W.LEGS: gear(leg)
    steps()
    p = [(o_[0], o_[1], o_[2]) for o_ in W.sticks()]; channel("stick pitch", -14, 14, 0, .2, "degrees"); channel("stick roll", -16, 16, 0, .2, "degrees"); channel("throttle", -12, 0, 0, .2, "degrees")
    body("Stick", turn("stick pitch", X, p[1], -14, 14, -14, 14), turn("stick roll", Y, p[1], -16, 16, -16, 16)); body("Throttle", turn("throttle", X, p[0], -12, 0, -12, 0))
    finish()


def gear(leg):
    """The leg is a pendulum. Below zero its load presses it in, above zero it reaches down after the ground, goes through straight
    down and lies under the belly at the end of its channel. The foot stays level. The strut points at the leg and its rod slides out."""
    n = f"{leg[1]} {'starboard' if leg[0] > 0 else 'port'}"; ax, a, b, most = W.swing(leg); P, F, Q, d = W.leg_at(leg, 0); c = "leg " + n
    long = (F - P).length; least = a - degrees(np.arccos(np.clip((P.z - F.z - .12) / long, -1, 1))); channel(c, round(least, 3), round(most, 3), 0, 5, "degrees"); run = dict(a=round(least, 3), b=round(most, 3)); SWINGS[n] = dict(pivot=tuple(P), length=long, parked=a, stowed=b, least=least, most=most)
    body("Leg " + n, turn(c, ax, P, least, most, **run)); joints = [turn(c, ax, F, -least, -most, **run)]
    for w, v in (("X", X), ("Y", Y)): t = f"tilt {w} {n}"; channel(t, -TILT, TILT, 0, 1, "degrees"); joints.append(turn(t, v, F, -TILT, TILT, -TILT, TILT))
    body("Foot " + n, *joints, parent="Leg " + n); k = P.lerp(F, .52); side = V(ax)
    at = lambda t: P + Matrix.Rotation(radians(t), 3, side) @ (k - P); r0 = k - Q
    def lean(t): r = at(t) - Q; return degrees(np.arctan2(r0.cross(r).dot(side), r0.dot(r)))
    ts = [least, *np.linspace(0, most, 25)]; ts[0] = min(least, -1e-3); ang = np.degrees(np.unwrap(np.radians([lean(t) for t in ts]))); ang -= ang[1]; far = [(at(t) - Q).length - r0.length for t in ts]; J, R = [], []
    for i, (t0, t1) in enumerate(zip(ts, ts[1:])):                                     # each run adds its share. The one below zero comes back to nought at zero
        if i == 0: J.append(turn(c, side, Q, ang[0], 0, t0, t1)); R.append(slide(c, r0.normalized(), far[0], 0, t0, t1))
        else: J.append(turn(c, side, Q, 0, ang[i + 1] - ang[i], t0, t1)); R.append(slide(c, r0.normalized(), 0, far[i + 1] - far[i], t0, t1))
    body("Strut " + n, *J); body("Rod " + n, *R, parent="Strut " + n)


def steps():
    """0 out, 1 folded. The arms swing the narrow tread up over the wide one, then all of it goes in and the wide tread closes the well."""
    channel("steps", 0, 1, 0, 2.6); (x1, z1, _, _), (x2, z2, _, _) = W.STEPS; a, c = V((1.045, 0, W.belly(1.045, 0))), V((1.425, 0, W.belly(1.425, 0))); u = (c - a).normalized(); n = u.cross(V(Y)); n = n if n.z < 0 else -n; m = (a + c) / 2; lean = -degrees(np.arctan2(u.z, u.x))
    p1, p2, K = (x1, 0, z1 - .022), (x2, 0, z2 - .022), (x1 + .10, 0, z1 - .065); e1, e2 = m - n * .017, m - n * .070; up = lambda p, z: (p[0], p[1], p[2] + z)
    body("Step upper", *track("steps", Y, p1, [(0, p1, 0), (.5, p1, 0), (.85, (e1.x + .03, 0, e1.z - .10), lean), (1, tuple(e1), lean)]), parent="Steps")
    body("Step lower", *track("steps", Y, p2, [(0, p2, 0), (.10, (2.50, 0, .43), 0), (.20, (2.53, 0, .60), 0), (.30, (2.42, 0, .74), 0), (.5, (x1, 0, z1 + .040), 0), (.85, (e1.x + .03, 0, e1.z - .042), lean), (1, tuple(e2), lean)]), parent="Steps")
    body("Step arms", *track("steps", Y, K, [(0, K, 0), (.30, K, -46), (.5, (K[0] - .45, 0, K[2]), -46), (.85, (K[0] - 1.10, 0, K[2] + .06), -46), (1, (K[0] - 1.12, 0, .80), -46)]), parent="Steps")
    # The upper arms stay on their hinge at the hull while the treads go up and down
    h = (1.40, 0, W.belly(1.40, .54) - .02); far, tall = K[0] - h[0], K[2] - h[2]; ks = np.linspace(-.10, .24, 18); tip = [-degrees(np.arctan2(tall + k, far) - np.arctan2(tall, far)) for k in ks]
    lift = [turn("steps lift", Y, h, tip[i] if ks[i + 1] <= 1e-9 else 0, 0 if ks[i + 1] <= 1e-9 else tip[i + 1] - tip[i], ks[i], ks[i + 1]) for i in range(17)]
    for i in range(17):
        if ks[i + 1] <= 1e-9: lift[i]["least"] = tip[i] - tip[i + 1]
    body("Step rails", slide("steps lift", Z, .10, -.24, -.10, .24), *lift, slide("steps", X, 0, -.72, .5, .85), slide("steps", Z, 0, .20, .72, 1), parent="Steps"); channel("steps lift", -.10, .24, 0, .8, "m"); body("Steps", slide("steps lift", Z, -.10, .24, -.10, .24))


def finish():
    d = {n: c["work"] for n, c in CHANNELS.items()}; each = lambda word, v: {f"{word} {n}": v for n in ENGINES}; legs = {f"leg {n}": CHANNELS[f"leg {n}"]["max"] for n in ENGINES}; h = lambda a, b: HOLDS.append((a, b)); near = .02
    STATES["drawn"] = d; STATES["parked"] = dict(d, **each("engine", REST)); STATES["boarding"] = dict(STATES["parked"], door=1); STATES["flight"] = dict(d, steps=1, **legs, **{"engine fore port": 62, "engine fore starboard": 62, "engine aft port": 10, "engine aft starboard": 10}); STATES["hover"] = dict(STATES["flight"], **each("engine", HOVER))
    ORDERS.update({"leave": [{"door": 0}, {"steps lift": 0}, {"steps": 1}, legs], "land": [{k: 0 for k in legs}, {"steps": 0}]})
    # The folded steps have to be out of the way of nobody, but nobody walks out over nothing. A leaned foot does not fit into its well
    h(("steps", near, 1), ("door", 0, near)); h(("steps", near, 1), ("steps lift", -.12, .02))
    for n in ENGINES:
        for t in ("tilt X " + n, "tilt Y " + n): h((f"leg {n}", 20, CHANNELS[f"leg {n}"]["max"]), (t, -1, 1))


def solve(values):
    """The same sums as the rig of the game: where each body stands, as matrices."""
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
