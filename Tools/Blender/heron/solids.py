"""What a person bumps into and walks on, and the boxes for flight: boxes and capsules only. Metres in Blender's frame.

use: solid, floor, stair, ladder, ceiling, or guard, which is not drawn. A solid with a body rides on it. The furniture comes from rooms.py."""
from math import atan2, cos, degrees, hypot, radians, sin
from size import *
from shape import spline
from outside import AFT_LOW, AFT_TOP, CABK, NEST, SPINEK
import numpy as np

SOLIDS, SWEEP, UNDER = [], [], []


def _box(into, name, x0, x1, y0, y1, z0, z1, use="solid", body="", room="", turn=None):
    into.append(dict(name=name, shape="box", center=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), size=(abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)), turn=turn or (0, (1, 0, 0)), use=use, body=body, room=room))


def box(*a, **k): _box(SOLIDS, *a, **k)


def capsule(name, a, b, r, use="solid", body="", room=""):
    d = tuple(q - p for p, q in zip(a, b)); l = hypot(*d); lean = degrees(atan2(hypot(d[0], d[1]), d[2])); axis = (-d[1], d[0], 0) if lean else (1, 0, 0); n = hypot(*axis)
    SOLIDS.append(dict(name=name, shape="capsule", center=tuple((p + q) / 2 for p, q in zip(a, b)), size=(r, l, r), turn=(lean, tuple(c / n for c in axis)), use=use, body=body, room=room))


def plank(name, a, b, wide, thick, **k):
    """A board from a to b in the plane of Y and Z, `wide` across the ship. a and b are the middle of its two ends."""
    (y0, z0), (y1, z1) = a, b; l = hypot(y1 - y0, z1 - z0); m = (y0 + y1) / 2, (z0 + z1) / 2
    box(name, -wide, wide, m[0] - l / 2, m[0] + l / 2, m[1] - thick / 2, m[1] + thick / 2, turn=(degrees(atan2(z1 - z0, y1 - y0)), (1, 0, 0)), **k)


def row(K, y): R = spline(K, 400); o = np.argsort(R[:, 0]); return [float(np.interp(y, R[o, 0], R[o, k])) for k in range(1, 7)]
def half(K, y, z): zc, w, up, dn, nu, nd = row(K, y); e, n = (up, nu) if z >= zc else (dn, nd); return w * max(0, 1 - min(1, abs(z - zc) / e) ** n) ** (1 / n)
def top(K, y): zc, w, up, *_ = row(K, y); return zc + up


def build(blocks):
    for q in (SOLIDS, SWEEP, UNDER): q.clear()
    f, c = CAB["floor"], CAB["ceil"]; D = CAB["door"]; d0, d1 = D[0] - D[1] / 2, D[0] + D[1] / 2; xd = half(CABK, D[0], 3.4)
    for b in blocks: box(b[0], *b[1:7], use=b[8], body=b[7])
    # Cab: floor, walls in short pieces that follow the skin, the two big panes, and the door
    box("Cab floor", -1.62, 1.62, 5.95, 12.10, f - .20, f, use="floor"); box("Threshold", 1.55, xd - .10, d0, d1, f - .20, f, use="floor"); box("Nose floor", -1.30, 1.30, 12.10, 12.75, f - .15, f, use="floor")
    ys = [5.6, 6.4, 7.2, 8.0, 8.8, d0, d1, 10.8, 11.3, 11.75, 12.15, 12.5]
    for a, b in zip(ys, ys[1:]):
        for s, n in ((1, "starboard"), (-1, "port")):
            if s > 0 and a == d0: continue
            x = min(half(CABK, q, z) for q in (a, b) for z in (2.85, 4.35)) - .11; box(f"Cab wall {n} {a:.1f}", s * x, s * (x + .24), a, b, 2.25, 4.95)
    box("Cab wall under the door", xd - .16, xd + .04, d0, d1, 2.10, D[2]); box("Cab wall over the door", xd - .20, xd + .04, d0, d1, D[3], 4.95)
    box("Door", xd - .07, xd + .006, d0 + .01, d1 - .01, D[2] + .01, D[3] - .01, body="Door"); box("Sill", xd - .16, STAIR["x"] + .02, d0 + .05, d1 - .05, STAIR["z"] - .10, STAIR["z"] + .035, use="floor")
    plank("Nose pane", (12.93, 2.55), (12.45, 4.45), 1.25, .10); t, l = AFT_TOP, AFT_LOW; plank("Rear pane", (l[0] + .02, l[1]), (t[0] + .02, t[1]), 1.78, .10)
    box("Cab roof", -1.5, 1.5, 8.3, 11.7, 4.92, 5.06)
    # Neck and spine. The bunk is hollow, and so is the bay the trolley runs in
    for s, n in ((1, "starboard"), (-1, "port")):
        box(f"Bunk wall {n}", s * 1.09, s * 1.26, 5.30, 8.25, 5.02, 6.25); box(f"Spine wall {n}", s * .93, s * 1.25, -9.0, 2.75, 5.66, 6.70)
    plank("Bunk roof aft", (5.30, top(SPINEK, 5.3) - .06), (7.0, top(SPINEK, 7.0) - .06), 1.15, .12); plank("Bunk roof fore", (7.0, top(SPINEK, 7.0) - .06), (8.9, top(SPINEK, 8.9) - .06), 1.05, .12); box("Bunk head wall", -1.1, 1.1, 5.26, 5.39, 5.0, 6.9)
    box("Spine roof", -1.15, 1.15, -9.0, 2.75, 6.25, 7.28); box("Spine fore", -1.22, 1.22, 2.75, 5.26, 5.62, 7.15); box("Spine aft", -1.10, 1.10, -11.3, -9.0, 5.60, 6.85); box("Tail", -.62, .62, -13.2, -11.3, 5.60, 6.40); box("Stock magazine", -.56, .56, -12.0, -10.0, 5.30, 5.72)
    L, r = LEG, LEG["r"]; E = ENGINE
    for i, (s, y) in enumerate(CORNERS):
        n, x = LEGS[i], s * L["x"]; low = n.lower()
        box("Arm " + low, s * 1.2, s * 4.7, y - .58, y + .58, 5.92, 6.54); capsule("Brace " + low, (s * 2.75, y, 5.96), (x - s * .30, y, 4.16), .11); capsule("Knuckle " + low, (x, y, 4.95), (x, y, 6.95), .45); capsule("Leg collar " + low, (x, y, 3.60), (x, y, 4.75), .40); capsule("Leg sleeve " + low, (x, y, 2.37), (x, y, 7.15), r[0])
        capsule("Leg rod " + low, (x, y, .30), (x, y, 5.33), r[1], body=n); capsule("Ankle " + low, (x, y, .05), (x, y, .72), .24, body=n + " foot")
        for k in (0, 45): box(f"Foot {low} {k}", x - .57, x + .57, y - .57, y + .57, 0, .13, body=n + " foot", turn=(k, (0, 0, 1)))
        capsule("Engine " + low, (s * E["x"], y - 1.45, E["z"]), (s * E["x"], y + 1.75, E["z"]), .72, body=f"Engine {i + 1}"); capsule("Bell " + low, (s * E["x"], y - 2.0, E["z"]), (s * E["x"], y - .9, E["z"]), .52, body=f"Bell {i + 1}"); capsule("Mount " + low, (x, y, E["z"] - .12), (s * 6.1, y, E["z"] - .06), .30)
    S = STAIR; o = (S["x"], D[0], S["z"]); w = S["half"]
    box("Gangway", o[0] + .01, o[0] + S["long"], o[1] - w, o[1] + w, o[2] - .045, o[2] + .013, use="stair", body="Gangway"); box("Gangway end", o[0] + S["long"] - S["second"], o[0] + S["long"], o[1] - w + .04, o[1] + w - .04, o[2] - .175, o[2] - .137, use="stair", body="Gangway end")
    H, F = HOIST, FRAME; y, z = LOAD_Y, H["roof"] + F["stand"]
    box("Trolley", -1.65, 1.65, y - H["fall_y"] - .11, y - H["fall_y"] + .11, 5.32, 5.48, body="Cross slide"); box("Trolley fore", -1.65, 1.65, y + H["fall_y"] - .11, y + H["fall_y"] + .11, 5.27, 5.48, body="Cross slide"); box("Winches", -.60, .60, y - 1.7, y + 1.7, 5.43, 6.05, body="Trolley")
    box("Hoist block", -1.10, 1.10, y - 1.5, y + 1.5, H["head_z"] - .28, H["head_z"] + .18, body="Hoist block"); box("Lifting frame", -.76, .76, y - .75, y + .75, z + .06, z + .34, body="Lifting frame")
    for s, n in ((1, "starboard"), (-1, "port")): box("Long beam " + n, s * .50, s * .70, y - 2.85, y + 2.85, z, z + .30, body="Lifting frame")
    for e, n in ((-1, "aft"), (1, "fore")): box("Frame end " + n, -1.4, 1.4, y + e * 3.0 - .12, y + e * 3.0 + .12, z + .02, z + .28, body="Frame end " + n)
    for i, (s, e) in enumerate(PLACES): box(f"Frame corner {i + 1}", s * F["wide"][0] - .17, s * F["wide"][0] + .17, y + e * F["long"][1] - .17, y + e * F["long"][1] + .17, H["roof"] + .01, z + .34, body=f"Corner {i + 1}")
    # Boxes for flight and crash, in the state of flight. The engines hover, which is where they are lowest
    sw = lambda *a: _box(SWEEP, *a, use="sweep")
    sw("Cab fore", -1.45, 1.45, 10.8, 12.75, 2.25, 4.75); sw("Cab", -1.84, 1.84, 5.7, 10.8, 2.15, 5.05); sw("Neck", -1.20, 1.20, 2.75, 8.6, 5.05, 6.75); sw("Spine", -1.25, 1.25, -9.2, 4.8, 5.62, 7.30); sw("Tail", -.95, .95, -12.9, -9.2, 5.32, 6.75)
    for i, (s, y) in enumerate(CORNERS):
        n = LEGS[i].lower(); x = s * L["x"]; sw("Arm " + n, *sorted((s * 1.2, x)), y - .58, y + .58, 5.75, 6.65); sw("Leg " + n, x - .32, x + .32, y - .32, y + .32, 1.80, 7.10); sw("Foot " + n, x - .72, x + .72, y - .72, y + .72, 1.50, 1.90); sw("Engine " + n, *sorted((s * 5.75, s * 7.30)), y - .78, y + .78, 4.20, 7.75)
    _box(UNDER, "Cab underside", -1.5, 1.5, 6.1, 12.2, 2.12, 2.17, use="underside"); _box(UNDER, "Tail underside", -.55, .55, -12.0, -10.0, 5.28, 5.33, use="underside")
    for i, (s, y) in enumerate(CORNERS): x = s * L["x"]; _box(UNDER, "Foot underside " + LEGS[i].lower(), x - .56, x + .56, y - .56, y + .56, 1.50, 1.55, use="underside")
