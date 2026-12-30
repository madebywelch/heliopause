"""What a person bumps into and walks on: boxes and capsules only, taken from facts.py. No Blender here, metres in its frame.

use: solid, floor, or guard, which is not drawn and keeps people from walking into the open well or falling into the hatch.
A solid with a body rides on it. Nothing solid stands where the stair, the tower, the drive or an arm moves."""
from math import atan2, cos, degrees, hypot, pi, radians, sin
import facts as F

F1, FP, F2, F3, CE, DK = F.F1, F.FP, F.F2, F.F3, F.CEIL, F.DECK
SOLIDS = []


def box(name, x0, x1, y0, y1, z0, z1, use="solid", body="", room="", turn=None):
    """turn: degrees and axis about the middle."""
    SOLIDS.append(dict(name=name, shape="box", center=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), size=(abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)), turn=turn or (0, (1, 0, 0)), use=use, body=body, room=room))


def both(name, x0, x1, *a, **k): box(name + " starboard", x0, x1, *a, **k); box(name + " port", -x1, -x0, *a, **k)


def capsule(name, a, b, r, use="solid", body="", room=""):
    """From a to b, the round ends included."""
    d = tuple(q - p for p, q in zip(a, b)); l = hypot(*d); lean = degrees(atan2(hypot(d[0], d[1]), d[2])); axis = (-d[1], d[0], 0) if lean else (1, 0, 0); n = hypot(*axis)
    SOLIDS.append(dict(name=name, shape="capsule", center=tuple((p + q) / 2 for p, q in zip(a, b)), size=(r, l, r), turn=(lean, tuple(c / n for c in axis)), use=use, body=body, room=room))


def row(K, y):
    """Middle height, half width, height above and below, squareness above and below of a skin at y. Straight between the drawn frames."""
    K = sorted(K); y = min(max(y, K[0][0]), K[-1][0])
    for a, b in zip(K, K[1:]):
        if a[0] <= y <= b[0]: t = (y - a[0]) / max(1e-9, b[0] - a[0]); return [p + (q - p) * t for p, q in zip(a[1:], b[1:])]


def half(K, y, z, off=0.0):
    zc, w, up, dn, nu, nd = row(K, y); h, n = (up, nu) if z >= zc else (dn, nd); return (w - off) * max(0, 1 - min(1, abs(z - zc) / (h - off)) ** n) ** (1 / n)


def top(K, y, x=0.0): zc, w, up, dn, nu, nd = row(K, y); return zc + up * max(0, 1 - min(1, abs(x) / w) ** nu) ** (1 / nu)
def foot(K, y, x=0.0): zc, w, up, dn, nu, nd = row(K, y); return zc - dn * max(0, 1 - min(1, abs(x) / w) ** nd) ** (1 / nd)


def hull():
    """The skin as people meet it. Rooms stay hollow, the rest of the hull is full."""
    H, B = F.HULL, F.HOUSE
    o, lk, d = F.OUTER, F.LOCK, F.POOLDOOR; dy = (o["y"] - o["hy"], o["y"] + o["hy"])
    # Bow, below the cab: full, in slices that follow the nose
    for a, b in ((7.0, 7.9), (7.9, 8.7), (8.7, 9.05), (9.05, 9.4), (9.4, 9.7), (9.7, 10.0), (10.0, 10.25), (10.25, 10.45)):
        m = (a + b) / 2; w = half(H, m + (.12 if a > 9 else 0), 2.05); lo, hi = foot(H, m), min(F2 - .03, top(H, m))
        box("Bow", -w, w, a, b, lo + .28, hi); box("Bow keel", -w * .76, w * .76, a, b, lo, lo + .3)
        if top(H, m) > F2: both("Bow shoulder", half(B, m, 2.9) - .1, w * .985, a, b, F2 - .1, top(H, m, w * .9))
    # Sides of the lower rooms. The opening of the crew door is one metre wide
    side = lambda n, a, b, s, z0, z1, x=2.51: box(n, *(sorted((s * x, s * 2.64))), a, b, z0, z1)
    low = foot(H, 5)
    side("Side", 4.10, dy[0], 1, low, 3.42); side("Side", dy[1], 7.0, 1, low, 3.42); side("Side", dy[0], dy[1], 1, low, F1 + .012); side("Side", dy[0], dy[1], 1, o["z"] + o["hz"], 3.42); side("Side", 4.10, 7.0, -1, low, 3.42)
    # Drill room: closed sides, and the edge of the belly where it hangs lower, fore and aft of the well
    for s, t in ((1, "starboard"), (-1, "port")):
        side("Well side " + t, .12, 4.10, s, 1.23, 3.42)
        for a, b in ((.12, 1.08), (3.62, 4.10)): box("Well cheek " + t, *sorted((s * 1.95, s * 2.55)), a, b, 1.05, F1 + .03)
    # Aft hull is full, but for the hose locker in each side
    K = F.LOCKER; y0, y1, z0, z1 = K["y"] - K["hy"], K["y"] + K["hy"], K["z"] - K["hz"], K["z"] + K["hz"]
    box("Core", -K["back"], K["back"], y0 - .03, .12, .95, 2.98); both("Locker sill", K["back"], 2.63, y0, y1, 1.0, z0); both("Locker head", K["back"], 2.62, y0, y1, z1, 2.9); both("Locker cheek", K["back"], 2.64, y1, .12, 1.02, 3.2)
    for a, b in ((-3.6, y0), (-5.6, -3.6), (-7.6, -5.6), (-8.2, -7.6), (-8.8, -8.2), (-9.15, -8.8), (-9.5, -9.15), (-9.95, -9.5)):
        m = (a + b) / 2; w = half(H, m, 2.1); k = .98 if b > -9 else .93 if b > -9.4 else .72; box("Aft hull", -w * k, w * k, a, b, foot(H, m) + .24, top(H, m) - .01); box("Aft keel", -w * k * .84, w * k * .84, a, b, foot(H, m), foot(H, m) + .26)
    for s, t in ((1, "starboard"), (-1, "port")): box("Hose lid " + t, *sorted((s * 2.60, s * 2.645)), y0 + .03, y1 - .03, z0 + .03, z1 - .03, body="Hose flap " + t)
    # The house, from the loft window to the brow
    r = lambda y, z: half(B, y, z)
    box("House aft", -1.72, 1.72, 4.63, 4.76, 3.46, 4.62 - .98); both("House aft post", .80, 1.86, 4.63, 4.76, 3.46, 4.9); box("House aft head", -.8, .8, 4.63, 4.76, 4.70, 4.95); box("Loft window", -.8, .8, 4.65, 4.69, 3.60, 4.70, room="Cab")
    for a, b in ((4.76, 5.6), (5.6, 6.72), (6.72, 7.6), (7.6, 9.0), (9.0, 9.6)): w = min(r(a, 3.3), r(b, 3.3)); both("House side", w - .14, w, a, b, F2 if a > 6 else 3.42, 4.45); w = min(r(a, 4.5), r(b, 4.5)); both("House shoulder", w - .16, w, a, b, 4.40, 4.86)
    for a, b in ((9.6, 9.95), (9.95, 10.3), (10.3, 10.6), (10.6, 10.9)): m = (a + b) / 2; w = r(b, 3.2); both("Canopy side", w - .12, w + .02, a, b, F2, max(3.3, top(B, m, w * .8)))
    box("Canopy front", -1.40, 1.40, 10.72, 10.95, F2, 3.7); box("Canopy slope", -1.45, 1.45, 9.62, 10.98, 4.22, 4.34, turn=(-48, (1, 0, 0)))
    for a, b in ((4.70, 5.6), (5.6, 7.6), (7.6, 9.6)): m = min(top(B, a), top(B, b)); box("Cabin overhead", -1.55, 1.55, a, b, m - .14, m)


def floors():
    p = F.POOL["half"]; w = 2.45
    for a, b in ((.12, F.YW - p), (F.YW + p, F.LANDING["y"][0])): box("Drill room floor", -w, w, a, b, 1.26, FP, "floor", room="Well")
    g = F.LANDING; (x0, x1), y = g["x"], g["y"][0]; box("Drill room floor", -2.45, x0, y, 4.14, 1.26, FP, "floor", room="Well"); box("Drill room floor", x1, 2.45, y, 4.14, 1.26, FP, "floor", room="Well"); box("Drill room floor before the door", x0 - .02, x1 + .02, y - .02, 4.182, 1.10, g["z"], "floor", room="Well")
    both("Drill room side floor", p, w, F.YW - p, F.YW + p, 1.26, FP, use="floor", room="Well")
    box("Lower floor", -2.45, 2.52, 4.14, 7.0, 1.06, F1, "floor"); box("Crew door sill", 2.40, 2.66, 4.56, 5.54, 1.06, F1 + .012, "floor")
    box("Cab floor", -1.95, 1.95, 6.95, 10.95, 2.40, F2, "floor", room="Cab"); box("Cab floor beside the steps", -.98, 1.95, 6.68, 6.95, 2.40, F2, "floor", room="Cab")
    s = F.STEPS; box("Loft floor", s["x"][1], 1.92, 4.72, 6.70, CE, F3, "floor", room="Cab"); box("Loft floor", -.98, s["x"][1], 4.72, s["y"][0], CE, F3, "floor", room="Cab"); box("Loft floor", -.98, s["x"][0], s["y"][0], 6.70, CE, F3, "floor", room="Cab")
    box("Ceiling", -1.95, -.98, 4.66, 4.82, CE, CE + .12)                                                                      # over the workshop. From there on it is open for the steps
    # A plane over the edges of the treads. Feet leave the wood by a hand's breadth, but nobody trips on 21 cm of rise to 25 of run
    S = F.STAIRS; rise = (F2 - F1) / S["n"]; a = atan2(rise, S["run"]); l = hypot(F2 - F1, S["run"] * S["n"]); y, z = S["y"] + S["run"] * (S["n"] / 2 - 1), (F1 + F2) / 2
    SOLIDS.append(dict(name="Cab steps", shape="box", center=(sum(S["x"]) / 2, y + .06 * sin(a), z - .06 * cos(a)), size=(S["x"][1] - S["x"][0], l, .12), turn=(degrees(a), (1, 0, 0)), use="floor", body="", room="Shop"))
    # The same for the steps to the loft, which one climbs bent low. It starts a hand further out, because 45 degrees is the most a suit can walk
    y0, y1 = s["y"][1] + .33, s["y"][0]; a = -atan2(F3 - F2, y0 - y1); y, z = (y0 + y1) / 2, (F2 + F3) / 2
    SOLIDS.append(dict(name="Loft steps", shape="box", center=(sum(s["x"]) / 2, y + .06 * sin(a), z - .06 * cos(a)), size=(s["x"][1] - s["x"][0], hypot(F3 - F2, y0 - y1), .12), turn=(degrees(a), (1, 0, 0)), use="floor", body="", room="Cab"))
    # Decks: beside the hatch and two steps down to the pumps
    both("Deck", 1.30, 2.50, .08, 4.66, CE + .02, 3.472, use="floor"); both("Deck step", 1.45, 2.40, -.66, .13, 3.0, 3.29, use="floor"); both("Deck step", 1.45, 2.40, -1.08, -.66, 2.86, 3.10, use="floor"); both("Aft deck", .9, 2.42, -7.0, -1.08, 2.80, 2.925, use="floor")
    A = F.AIRSTAIR; x0, z0 = A["x"] + .02, A["top"] - .04; a = atan2(z0 - .02, A["run"]); l = hypot(A["run"], z0 - .02) + .10; c = (x0 + A["run"] / 2 + .02 - .05 * sin(a), F.OUTER["y"], (z0 + .02) / 2 + .035 - .05 * cos(a))
    SOLIDS.append(dict(name="Stair slope", shape="box", center=c, size=(l, 2 * A["half"], .10), turn=(degrees(a), (0, 1, 0)), use="floor", body="Stair", room="")); box("Stair head", 2.52, 2.983, F.OUTER["y"] - .42, F.OUTER["y"] + .42, 1.09, F1 + .008, "floor")


def rooms():
    d, L, S = F.POOLDOOR, F.LOCK, F.STAIRS
    # Bulkhead between the drill room and the lower rooms, with its door and its window
    box("Bulkhead", d["x"][1], 2.52, 4.10, 4.18, F1, CE); box("Bulkhead", -2.52, d["x"][0], 4.10, 4.18, F1, CE); box("Bulkhead head", *d["x"], 4.10, 4.18, d["top"], CE + .02)
    box("Aft bulkhead", -2.52, 2.52, .12, .20, FP - .05, 3.44)
    q = F.SHOPDOOR; box("Lock wall", .27, .33, 4.16, q["y"][0], F1, CE); box("Lock wall", .27, .33, q["y"][1], 6.68, F1, CE); box("Lock wall head", .27, .33, *q["y"], q["top"], CE)
    box("Forward bulkhead", S["x"][1] + .04, 2.52, 6.66, 6.72, F1, F2 - .04); box("Forward bulkhead", -2.52, S["x"][0] - .04, 6.66, 6.72, F1, F3); box("Forward bulkhead head", F.STEPS["x"][1] + .02, 1.95, 6.66, 6.72, F2, F3 - .01); box("Forward bulkhead head", S["x"][1] + .04, F.STEPS["x"][0], 6.66, 6.72, F2, F3 - .01)
    box("Stair well side", S["x"][0] - .06, S["x"][0] - .02, 6.70, 6.97, F1, 3.5); box("Stair well side", S["x"][1] + .02, S["x"][1] + .06, 6.70, 6.97, F1, F2); box("Stair rail", S["x"][1], S["x"][1] + .04, S["y"] - .02, 6.68, F1, 3.3)
    box("Loft rail", S["x"][1] + .04, S["x"][1] + .08, 4.80, 6.62, F3, F3 + .80, room="Cab"); box("Loft step rail", F.STEPS["x"][1] + .04, F.STEPS["x"][1] + .08, 6.10, 6.60, F3, F3 + .64, room="Cab")
    # Leaves of the doors, on their bodies
    box("Pool door", d["x"][0] - .03, d["x"][1] + .03, 4.187, 4.237, F.LANDING["z"] - .02, d["top"] + .02, body="Pool door"); box("Shop door", .343, .389, q["y"][0] - .03, q["y"][1] + .03, F1 + .01, q["top"] + .02, body="Shop door")
    w = F.WCDOOR["x"]; box("Toilet door", w[0] - .015, w[1] + .015, F.WC["y"][1] + .004, F.WC["y"][1] + .036, F2 + .01, F.WCDOOR["top"] + .015, body="Toilet door")
    o = F.OUTER; box("Crew door", 2.55, 2.66, o["y"] - o["hy"] + .015, o["y"] + o["hy"] - .015, o["z"] - o["hz"] + .015, o["z"] + o["hz"] - .015, body="Crew door")
    # Lock and workshop
    box("Workbench", -.95, .27, 6.04, 6.66, F1, F1 + .92, room="Shop"); box("Spares", -1.16, -.29, 4.18, 4.47, F1, F1 + .55, room="Shop")
    # Cab
    box("Helm", -.27, .27, 8.97, 9.60, F2, F2 + .46, room="Cab"); box("Helm back", -.26, .26, 8.92, 9.12, F2 + .4, F2 + 1.30, room="Cab"); both("Side console", .48, .86, 8.98, 10.03, F2, F2 + .605, room="Cab"); both("Dash", .28, .86, 9.99, 10.64, F2, F2 + .72, room="Cab"); box("Screens", -.78, .78, 10.24, 10.42, F2 + .76, F2 + 1.02, room="Cab")
    box("Galley", -1.92, -1.31, 7.70, 8.70, F2, F2 + .91, room="Cab"); box("Table", 1.31, 1.93, 8.65, 9.15, F2 + .66, F2 + .74, room="Cab")
    w, (wx0, wx1) = F.WC, F.WCDOOR["x"]; x, (a, b) = w["x"], w["y"]
    box("Toilet wall", x[0] - .05, x[0], a, b, F2, 4.95, room="Toilet"); box("Toilet front", x[0] - .05, wx0, b - .05, b, F2, 4.95, room="Toilet"); box("Toilet front", wx1, 1.95, b - .05, b, F2, 4.95, room="Toilet"); box("Toilet front head", wx0, wx1, b - .05, b, F.WCDOOR["top"], 4.95, room="Toilet"); box("Toilet back", x[0] - .05, 1.95, a + .02, a + .06, F2, 4.95, room="Toilet")
    s, b_ = F.STORE, F.BASIN
    box("Stores case", s["front"] + .045, 1.923, *s["ends"], F2, s["top"], room="Toilet")
    box(s["name"], s["front"], s["back"], *s["y"], *s["z"], room="Toilet", body=s["name"])
    box("Sink", w["x"][0], b_["x"][1], w["y"][0] + .06, b_["y"][1], F2 + b_["top"] - .22, F2 + b_["top"] + .01, room="Toilet")
    # Loft: one crawls there, so it only needs what the bunk and the seat stand on
    box("Berth", .98, 1.84, 4.76, 6.64, F3, F3 + .28, room="Cab"); x, y = F.DRILLSEAT; box("Drill seat", x - .27, x + .27, y - .27, y + .31, F3 + .06, F3 + .70, body="Drill seat")


def well():
    """Machines in the drill room. The arms, the drive and the pipe are never solid: the guards along the kerb keep people out of their way."""
    D, p, y = F.DRUM, F.POOL["half"], F.YW
    for s, t in ((1, "starboard"), (-1, "port")): capsule("Drum " + t, (s * D["x"], D["y"], FP - .18), (s * D["x"], D["y"], D["z"][1] + .4), D["r"], room="Well")
    h, t = F.LOWER["half"], F.LOWER["tube"] / 2; both("Tower leg aft", h - t, h + t, y - h - t, y - h + t, FP, F.LOWER["top"])
    box("Drum post", -.10, .10, .20, .40, FP, 5.4, room="Well"); c = F.STAND[1]; box("Drill console", -1.17, -.86, c - .37, c + .37, FP, FP + 1.0, room="Well"); capsule("Riser", (1.045, 2.03, FP - .1), (1.045, 2.03, 3.2), .13, room="Well")
    both("Kerb", p + .02, p + .08, y - h, y + p + .08, FP, FP + .07, room="Well"); box("Kerb fore", -p - .08, p + .08, y + p + .02, y + p + .08, FP, FP + .07, room="Well")
    both("Well guard", p + .03, p + .07, y - h + .13, y + p + .08, FP + .07, FP + 1.9, use="guard", room="Well"); box("Well guard fore", -p - .08, p + .08, y + p + .03, y + p + .07, FP + .07, FP + 1.9, "guard", room="Well")
    x0, x1 = F.CHUTE["x"]; z = F.CHUTE["z"]; box("Chute", 1.0, x1 + .09, y - .12, y + .12, z - .26, z + .12, body="Chute")


def mast():
    """What stands on the deck for the mast, up to where a head can reach. The mast itself is never solid, as the arms are not."""
    y, z = F.MAST["pivot"]; P = F.RAMS; (by, bz), (ey, ez) = P["base"], P["eye"]; l = hypot(ey - by, ez - bz); at = lambda q, s: (s * P["x"], by + (ey - by) * q / l, bz + (ez - bz) * q / l)
    both("Mast girder", 1.33, 1.47, .15, 3.39, 3.42, 3.50); both("Mast cheek head", 1.33, 1.47, y - .28, y + .27, 5.04, z + .26); both("Well coaming", 1.23, 1.28, F.HOOD["y"][0], 4.62, 3.44, 3.665); both("Mast pad", .69, 1.30, 3.0, 3.22, 3.44, 3.634)
    for name, y0, y1, tilt in (("aft", .33, .99, 27), ("fore", 1.85, 1.62, -8)): both("Mast cheek " + name, 1.33, 1.47, (y0 + y1) / 2 - .20, (y0 + y1) / 2 + .20, 3.50, 5.14, turn=(-tilt, (1, 0, 0)))
    for s, t in ((1, "starboard"), (-1, "port")):
        box("Ram foot " + t, *sorted((s * (P["x"] - .19), s * (P["x"] + .19))), by - .25, by + .25, 3.44, bz + .10); capsule("Ram " + t, at(-.10, s), at(P["barrel"], s), .18, body="Ram " + t)
    ry, rz = F.MAST["rest"]; box("Mast rest", -1.15, 1.15, ry - .10, ry + .10, rz - .29, rz); both("Mast rest leg", .95, 1.68, ry - .09, ry + .09, 2.86, rz - .25)


def deck():
    both("Hatch guard", 1.26, 1.31, -.02, 4.70, 3.472, 4.7, use="guard"); box("Pumps", -1.24, 1.24, -1.08, -.06, 2.9, 4.28); both("Pump wheel", 1.15, 1.46, -1.05, -.05, 3.30, 4.30)
    T = F.TANKS; (y1, y0), z = T["y"], T["z"]
    for i, s in enumerate((1, -1)): capsule(f"Tank {i + 1}", (s * T["x"], y1, z), (s * T["x"], y0, z), T["r"] + .035); box(f"Tank {i + 1} glass", *sorted((s * 1.88, s * 2.0)), T["glass"][0] - .06, T["glass"][1] + .06, z - .02, z + .22)
    for q in T["saddles"]: box("Tank saddle", -1.98, 1.98, y1 - q - .08, y1 - q + .08, 2.82, 3.42)
    box("Pipe bridge", -.18, .18, -6.97, -.87, F.BRIDGE - .07, F.BRIDGE + .35)
    a, b = F.SEP["y"]; r = F.SEP["r"]; box("Separator", -r, r, b + .1, a - .1, 3.2, F.SEP["z"] + r * .8)
    for s, t in ((1, "starboard"), (-1, "port")): box(f"Rail {t}", *sorted((s * 2.12, s * 2.16)), 2.13, 3.47, 3.53, 4.30, body=f"Rail {t}")
    y, x = F.LADDER["y"], 2.64 + .175
    for s, t in ((1, "starboard"), (-1, "port")):
        box("Ladder " + t, *sorted((s * (x - .02), s * (x + .02))), y - .25, y + .25, .22, 1.98, body="Ladder " + t)
        for e in (1, -1): box("Ladder hoop " + t, *sorted((s * 2.10, s * 2.38)), y + e * .32 - .02, y + e * .32 + .02, 3.40, 4.20)


def shoulder(s, y):
    x, sweep, w, h = F.SHOULDER["fore" if y > 0 else "aft"]
    return (*sorted((s * x, s * (x + .34))), y + sweep - w, y + sweep + w, 2.35 - h, 2.35 + h)


def braces(L):
    """Both knee braces of a leg: (skin, normal, pin at the hull, pin at the barrel, the way that one faces from the barrel)."""
    G, B, s = F.LEG, F.BRACE, L["s"]; (hx, hz), (fx, fz) = L["hip"], G["foot"]; l = hypot(fx - hx, fz - hz); d = ((fx - hx) / l, (fz - hz) / l); q = (hz - G["barrel"]) / -d[1] - B["up"]; e = .004; out = []
    for dy, z in B["roots"]["fore" if L["y"] > 0 else "aft"]:
        y = L["y"] + dy; x = half(F.HULL, y, z); n = (1, -(half(F.HULL, y + e, z) - half(F.HULL, y - e, z)) / (2 * e), -(half(F.HULL, y, z + e) - half(F.HULL, y, z - e)) / (2 * e)); k = hypot(*n); n = tuple(c / k for c in n)
        a, r = radians(B["turn"]) * (1 if dy > 0 else -1), G["r"] + B["out"]                     # round the barrel, counted from straight inboard
        p, i = (x, y, z), tuple(c + B["out"] * w for c, w in zip((x, y, z), n)); o = (hx + d[0] * q + r * cos(a) * d[1], L["y"] + r * sin(a), hz + d[1] * q - r * cos(a) * d[0])
        out.append(tuple((s * v[0], v[1], v[2]) for v in (p, n, i, o, (cos(a) * d[1], sin(a), -cos(a) * d[0]))))
    return out


def outside():
    G = F.LEG; fx, fz = G["foot"]
    for L in F.LEGS:
        n, s, y = L["name"], L["s"], L["y"]; hx, hz = L["hip"]; H, A = (s * hx, y, hz), (s * fx, y, fz); d = tuple(q - p for p, q in zip(H, A)); l = hypot(*d); d = tuple(c / l for c in d); at = lambda q: tuple(p + c * q for p, c in zip(H, d))
        capsule("Leg barrel " + n, at(-.10), at((hz - G["barrel"]) / -d[2] + .12), G["r"] + .01); capsule("Leg piston " + n, at(l - G["rod"]), at(l), G["piston"], body=n)
        for (_, _, i, o, _), e in zip(braces(L), ("fore", "aft")): capsule(f"Leg brace {n} {e}", i, o, F.BRACE["r"])
        r = G["pad"] * cos(radians(22.5)); q = G["pad"] * sin(radians(22.5))
        for turn in (0, 90): SOLIDS.append(dict(name=f"Foot {n}", shape="box", center=(A[0], y, .055), size=(2 * r, 2 * q, .11), turn=(turn, (0, 0, 1)), use="floor", body=n + " foot", room=""))
        for turn in (45, -45): SOLIDS.append(dict(name=f"Foot {n}", shape="box", center=(A[0], y, .055), size=(2 * r, 2 * q, .11), turn=(turn, (0, 0, 1)), use="floor", body=n + " foot", room=""))
        capsule("Ankle " + n, (A[0], y, -.1), (A[0], y, .5), .27, body=n + " foot")
        for i in range(4): w = i * pi / 2; p = (A[0] + G["screws"] * cos(w), y + G["screws"] * sin(w)); capsule(f"Screw {i + 1} {n}", (*p, .0), (*p, .80), .13, body=n + " foot")
        if L is F.LEGS[0]: p = (A[0] + F.THUMPER["at"][0], y + F.THUMPER["at"][1]); capsule("Thumper", (*p, .0), (*p, .85), .13, body=n + " foot")
        box("Leg beam socket " + n, *shoulder(s, y))
        a, b = (2.50, 4.47); box("Leg beam " + n, *sorted((s * a, s * b)), y - .39, y + .39, 2.10, 2.60)
    for e in F.LIFT:
        x, y, s = e["x"], e["y"], e["s"]
        if y > 0: capsule("Lift engine " + e["name"], (x, y, 1.40), (x, y, 3.05), .50)
        else: box("Lift engine " + e["name"], x - .44, x + .44, y - .44, y + .44, e["exit"], 2.84)
    P = F.POD; r = P["r"]; y0, y1 = P["y"]
    both("Engine", P["x"] - r * .96, P["x"] + r * .96, y0 + .3, y1 - .5, P["z"] - r * .84, P["z"] + r * .88); both("Engine lip", P["x"] - r * .7, P["x"] + r * .7, y1 - .5, y1, P["z"] - r * .7, P["z"] + r * .7); both("Pylon", 2.24, 3.90, -7.5, -5.0, 2.74, 3.29)
    both("Bell", P["x"] - .6, P["x"] + .6, F.BELL["mouth"], y0 + .3, P["z"] - .6, P["z"] + .6)


for f in (hull, floors, rooms, well, mast, deck, outside): f()


# What the ground, the sea and other ships meet, legs and stair left out. Plain boxes round the outer shape as it flies
SWEEP, UNDER = [], []


def swept(name, x0, x1, y0, y1, z0, z1): SWEEP.append(dict(name=name, shape="box", center=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), size=(x1 - x0, y1 - y0, z1 - z0), turn=(0, (1, 0, 0)), use="sweep", body="", room=""))


for a, b in ((-9.95, -9.4), (-9.4, -7.5), (-7.5, -4.5), (-4.5, -1.2), (-1.2, .15), (.15, 2.35), (2.35, 5.0), (5.0, 7.6), (7.6, 9.2), (9.2, 9.8), (9.8, 10.4)):
    m = (a + b) / 2; w = half(F.HULL, m, row(F.HULL, m)[0]); z0, z1 = foot(F.HULL, m), top(F.HULL, m); swept("Hull", -w, w, a, b, z0 + .02, z1)
    UNDER.append(dict(name="Hull underside", shape="box", center=(0, m, z0 + .025), size=(1.7 * w, b - a - .06, .05), turn=(0, (1, 0, 0)), use="underside", body="", room=""))
for a, b in ((4.65, 6.6), (6.6, 9.0), (9.0, 10.0), (10.0, 10.6), (10.6, 11.2)): m = (a + b) / 2; w = half(F.HOUSE, m, 3.2) * .98; swept("House", -w, w, a, b, foot(F.HOUSE, m), top(F.HOUSE, b if b > 10 else m))
P = F.POD
for s in (1, -1):
    x = s * P["x"]; r = P["r"]
    for a, b, k in ((-9.6, -8.9, .86), (-8.9, -5.4, 1), (-5.4, -3.9, .88)): swept("Engine", x - r * k, x + r * k, a, b, P["z"] - r * k * .95, P["z"] + r * k)
    swept("Bell", x - .62, x + .62, -10.3, -9.6, P["z"] - .62, P["z"] + .62); swept("Pylon", *sorted((s * 2.24, s * 3.90)), -7.5, -5.0, 2.74, 3.29)
    for y in (7.25, -2.75):
        swept("Leg beam socket", *shoulder(s, y))
        swept("Leg beam", *sorted((s * 2.5, s * 4.85)), y - .39, y + .39, 2.0, 3.35 if y > 0 else 2.98)
    swept("Fore lift engine", *sorted((s * 2.83, s * 3.87)), 6.88, 7.92, 1.58, 2.80); swept("Aft lift engine", *sorted((s * 4.0, s * 4.9)), -5.5, -4.6, 2.16, 2.84)
    UNDER.append(dict(name="Lift engine underside", shape="box", center=(s * 3.35, 7.4, 1.605), size=(.7, .7, .05), turn=(0, (1, 0, 0)), use="underside", body="", room=""))
swept("Tanks", -2.0, 2.0, -6.4, -1.44, 2.82, 4.75); swept("Pipe bridge", -.25, .25, -7.4, -.6, 4.4, 5.09); swept("Separator", -.82, .82, -9.5, -6.7, 2.9, 4.9); swept("Pumps", -1.45, 1.45, -1.1, 0, 2.9, 4.4); swept("Drums", -1.26, 1.26, .2, 1.36, 3.4, 5.5); swept("Well hood", -1.3, 1.3, F.HOOD["y"][0], 4.65, 3.4, F.HOOD["crown"] + .02); swept("Hinge", -1.56, 1.56, .05, 2.08, 3.4, 6.17)
for s in (1, -1): swept("Ram", *sorted((s * 1.63, s * 2.01)), -.50, .95, 3.4, 6.12)
swept("Mast", -1.0, 1.0, -7.0, 3.78, F.MAST["rest"][1], 7.72); swept("Mast crown", -.50, .50, -7.50, -7.0, 5.95, 7.60); swept("Mast rest", -1.7, 1.7, -6.68, -6.44, 2.86, 5.9); swept("Scanner", -.68, .68, -11.1, -9.4, 2.85, 3.6)
