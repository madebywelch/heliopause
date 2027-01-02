"""What a person bumps into and walks on, and the boxes for flight. Boxes and capsules only, metres in the frame of the drawing.
use: solid, floor, step, or guard, which is not drawn and keeps people from stepping off the edge of the floor at the helm."""
from math import atan2, degrees, hypot, radians
import numpy as np
import ship as W

SOLIDS, SWEEP, UNDER = [], [], []


def box(name, x0, x1, y0, y1, z0, z1, use="solid", body="", room="", turn=None, into=None):
    x0, x1, y0, y1, z0, z1 = [float(v) for v in (*sorted((x0, x1)), *sorted((y0, y1)), *sorted((z0, z1)))]
    (SOLIDS if into is None else into).append(dict(name=name, shape="box", center=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), size=(x1 - x0, y1 - y0, z1 - z0), turn=turn or (0, (1, 0, 0)), use=use, body=body, room=room))


def capsule(name, a, b, r, use="solid", body="", room=""):
    d = tuple(q - p for p, q in zip(a, b)); l = hypot(*d); lean = degrees(atan2(hypot(d[0], d[1]), d[2])); axis = (-d[1], d[0], 0) if lean > 1e-6 else (1, 0, 0); n = hypot(*axis)
    SOLIDS.append(dict(name=name, shape="capsule", center=tuple((p + q) / 2 for p, q in zip(a, b)), size=(r, l, r), turn=(lean, tuple(c / n for c in axis)), use=use, body=body, room=room))


def shell():
    """Her skin with its lining, 0.14 thick, in slices. Glass is as solid as steel. The side door and the four arches stay open."""
    H, S_ = W.hull, W.SKIN; D = W.DOOR; d0, d1 = D["y"] - D["hy"], D["y"] + D["hy"]; top_ = D["z"] + D["hz"]
    cuts = [-4.40, -4.20, -4.05, W.STERN[0], -3.69, -3.30, -2.80, -2.37, -1.95, -1.50, -1.10, d0, 0, d1, 1.10, 1.50, 1.86, 2.52, 3.00, 3.18, 3.50, 3.76, 3.98, 4.14, 4.28, 4.38, 4.45]
    arches = [(y - W.ARCH["r"], y + W.ARCH["r"]) for y in W.ARCH["y"]]
    for a, b in zip(cuts, cuts[1:]):
        m = (a + b) / 2; ends = (a, b); wide = lambda z, o=0.0: min(H.half(q, z, o) for q in ends); glass = "Canopy" if b > 3.1 else "Side"; eng = any(a >= p - .02 and b <= q + .02 for p, q in arches); inner = a >= W.STERN[0] - .01
        low = max(W.belly(0, q) for q in ends) if m < 0 else max(W.belly(0, q) for q in ends); zt = min(H.top(q, 0) for q in ends)
        if not inner or a > 4.1:                                      # behind the stern wall and at the tip of the nose she is full
            n = 5
            for i in range(n): z0, z1 = low + (zt - low) * i / n, low + (zt - low) * (i + 1) / n; w = min(wide(z0 + .02), wide(z1 - .02)); w > .05 and box("Stern" if m < 0 else "Nose", -w, w, a, b, z0, z1)
            continue
        # Below the floor
        f = W.FLOOR if b <= W.EDGE + .21 else None
        if f:
            w0, w1 = wide(low + .10), wide(.92)
            if eng: w0, w1 = min(w0, 1.26), min(w1, 1.26)
            box("Belly", -w0, w0, a, b, low, low + .20); box("Belly", -w1, w1, a, b, low + .19, W.FLOOR - .05)
        else: w = wide(low + .12); box("Belly", -w, w, a, b, low, low + .13)
        # Sides, in bands
        zs = [W.FLOOR if f else low + .1, 1.35, 1.71, 2.2, 2.7, 3.0, 3.17]
        for z0, z1 in zip(zs, zs[1:]):
            xo = min(wide(z0), wide(z1)); xi = min(wide(z0, S_), wide(z1, S_)); xi = min(xi, xo - .05)
            for s in (1, -1):
                if s > 0 and a >= d0 - .01 and b <= d1 + .01: continue
                if eng and z1 <= 1.72: continue
                box(glass if (z0 > 1.8 or b > 3.4) and b > 1.3 else "Side", s * xi, s * xo, a, b, z0, z1)
        # Roof: from the shoulders to the middle, in steps
        xs = [0, .55, 1.0, 1.30, 1.55]
        for x0, x1 in zip(xs, xs[1:]):
            if wide(3.10) < x0 and b > 3.1 and x0 > 0: continue
            zi = min(H.top(q, x1, S_) if abs(x1) < H.row(q)[1] - S_ else 9 for q in ends); zo = min(H.top(q, x0) for q in ends); zi = min(zi, zo - .05)
            if zi > 5 or zi < 2.0: continue
            zi = max(zi, min(H.top(q, x0, S_) for q in ends) - .25)
            [box("Cabin overhead" if b < 3.2 else "Canopy", s * x0, s * x1, a, b, zi, zo) for s in ((1, -1) if x0 else (1,))]
            if not x0: SOLIDS[-1]["size"] = (2 * x1, SOLIDS[-1]["size"][1], SOLIDS[-1]["size"][2]); SOLIDS[-1]["center"] = (0, *SOLIDS[-1]["center"][1:])
    x = H.half(0, 2.0); box("Door", x - .10, x, d0 + .012, d1 - .012, W.FLOOR + .02, top_ - .012, body="Door"); box("Door sill", 1.55, H.half(0, 1.0), d0, d1, .80, W.FLOOR, "floor")
    for (p, q), y in zip(arches, W.ARCH["y"]):
        for s, t in ((1, "starboard"), (-1, "port")):                                    # what the engine takes from the room
            for z0, z1, h in ((W.FLOOR, 1.36, .69), (1.36, 1.60, .56), (1.60, 1.74, .24)): box("Engine housing " + t, s * 1.25, s * (1.31 if z1 < 1.7 else 1.70), y - h, y + h, z0, z1)
            for z0, z1, h in ((1.36, 1.60, .69), (1.60, 1.74, .56)): [box("Engine housing " + t, s * 1.25, s * 1.70, y + e * h, y + e * (h - .13 if z0 < 1.5 else .24), z0 - .02, z1) for e in (1, -1)]


def nook(): A, t = W.ALCOVE, W.ALCOVE["lining"]; return A["x"][0] + t, A["x"][1] - t, A["z"][0] + t, A["z"][1] - t


def around(x0, x1, z0, z1): a, b, c, d = nook(); return [((x0, x1), (z0, c)), ((x0, x1), (d, z1)), ((x0, a), (c, d)), ((b, x1), (c, d))]


def alcove():
    """Its floor, its board and its back carry and stop what is put in. The cover behind the wall is as solid as it looks."""
    a, b, c, d = nook(); A = W.ALCOVE; y0, y1 = W.AFT[1], A["back"]; o = y1 + .024; e = A["lining"] + .014
    box("Alcove", a - e, b + e, y0, o, c - e, c, room="Cabin"); box("Alcove", a - e, b + e, y0, o, d, d + e, room="Cabin"); box("Alcove", a - e, a, y0, o, c, d, room="Cabin"); box("Alcove", b, b + e, y0, o, c, d, room="Cabin")
    box("Alcove", a, b, y1, o, c, d, room="Cabin"); box("Alcove", a, b, W.AFT[0] + .012, y1, A["shelf"] - A["board"], A["shelf"], room="Cabin")


def rooms():
    F = W.FLOOR; hx, hw = W.HOLE["x"], W.HOLE["half"]; wide = lambda y, z: W.hull.half(y, z, W.SKIN) + .02
    for a, b, x in ((W.STERN[1], -2.40, 1.25), (-2.40, 1.87, 1.72), (1.87, 3.18, 1.25), (3.18, W.EDGE, 1.40)): w = min(x, wide(a, F + .02), wide(b, F + .02)); box("Floor", -w, w, a, b, F - .06, F, "floor")
    # Support the tapered end of the deck and the fixed cover of the aft engine.
    for a, b in ((-3.67, -3.51), (-3.51, -3.36), (-3.36, W.WET["wall"][0])):
        box("Floor", wide(W.STERN[1], F + .02), min(W.AFT_CASE, wide(a, F)), a, b, F - .06, F, "floor")
    box("Engine housing starboard", W.AFT_CASE, 1.48, W.STERN[1], W.WET["wall"][0], F, W.BUNK["z"], room="Cabin")
    box("Footwell", -1.45, 1.45, 3.33, 3.39, F, F + .9, "guard")
    for n, (a, b) in (("Helm wall", W.FORE), ("Cabin wall", W.AFT)): w = wide(a, 2.0); [box(n + " port", *q, a, b, *v) for q, v in (around(-w, hx - hw, F, 3.20) if n == "Cabin wall" else [((-w, hx - hw), (F, 3.20))])]; box(n + " starboard", hx + hw, w, a, b, F, 3.20); box(n + " head", -1.5, 1.5, a, b, F + W.JAMB_HEIGHT, 3.40)
    alcove()
    box("Stern wall", -1.55, 1.55, *W.STERN, F, 3.25); T = W.WET; x0, x1 = T["x"]; d0, d1 = T["door"]; box("Washroom wall", x0, x1, T["wall"][0], d0, F, 3.38); box("Washroom wall", x0, x1, d1, W.AFT[0], F, 3.38); box("Washroom wall head", x0, x1, d0, d1, F + W.JAMB_HEIGHT, 3.38); box("Washroom back", x0, 1.68, *T["wall"], F, 3.30)
    for n, y in (("Door helm", W.FORE[1]), ("Door cabin", W.AFT[1])): box(n, hx - .50, hx + .50, y + .018, y + .050, W.LEAF_BOTTOM, W.LEAF_TOP, body=n)
    box("Door washroom", x0 - .050, x0 - .018, sum(T["door"]) / 2 - .47, sum(T["door"]) / 2 + .47, W.LEAF_BOTTOM, W.LEAF_TOP, body="Door washroom")
    B = W.BENCH; y0, y1 = W.AFT[1], W.FORE[0]; box("Bench", *B["x"], y0, y1, F, B["z"], room="Porch")
    K = W.BUNK; bx0, bx1 = K["x"]; by0, by1 = K["y"]; box("Bunk", bx0 - .06, bx1, by0, by1, F, K["z"] + .05, room="Cabin"); box("Bunk head", -1.235, bx1, by1, by1 + .026, F, K["z"] + .045, room="Cabin")
    n = "Bunk step"; L = by1 - by0; yc = by0 + L * .75; box(n, bx1 - .33, bx1 + .004, yc - L / 4 + .02, yc + L / 4 - .02, F + .045, F + .335, "floor", n, "Cabin")
    S_ = W.SEAT
    for n, s in (("Pilot seat", -1), ("Friend seat", 1)): x = s * S_["x"]; box(n, x - .27, x + .27, S_["y"] - .27, S_["y"] + .27, F, S_["z"] + .01, room="Helm"); box(n + " back", x - .24, x + .24, S_["y"] - .50, S_["y"] - .27, F + .35, S_["z"] + .92, room="Helm")
    s = W.STORE
    box("Stores case", x1, 1.66, T["wall"][1], s["front"] - .045, F, s["z"][1] + .050, room="Washroom")
    box(s["name"], *s["x"], s["back"], s["front"], *s["z"], room="Washroom", body=s["name"])
    box("Basin", 1.32, 1.72, -1.76, -1.16, F, 1.97, room="Washroom")


def windscreen():
    """Round contacts along the cap, with separate flight boxes for the crown and each shoulder and leg."""
    g = W.hull.surf()
    g.cut(lambda *p: -W.can(*p))
    loop, = g.loops()
    path = np.array([p + aft * .10 + n * (h - .060)
                     for p, n, aft, h in W.hullwork.windscreen_path(loop, 33, W.SCREEN_DEPTH)])
    for a, b in zip(path, path[1:]):
        capsule("Windscreen frame", a, b, .060)
    for band in (path[:6], path[5:12], path[11:22], path[21:28], path[27:]):
        x, y, z = band.min(0) - .060
        u, v, w = band.max(0) + .060
        box("Windscreen frame", x, u, y, v, z, w, "sweep", into=SWEEP)


def engine_frames():
    """Short tangent boxes carry boots over the cap without filling the space beneath the shoulders."""
    for seat, crown in W.ENGINE_FRAMES:
        path = []
        for station in W.hullwork.frame_path(seat, crown, 7):
            p = W.hullwork.frame_point(W.hull, station, .5, W.FRAME_DEPTH)
            path.append((p.x, p.z, *station[2:]))
        for (x, z, a, b), (u, v, c, d) in zip(path, path[1:]):
            length = hypot(x - u, v - z)
            angle = degrees(atan2(v - z, x - u))
            half = length / 2 + .005
            cx = (x + u) / 2 - .06 * (v - z) / length
            cz = (z + v) / 2 - .06 * (x - u) / length
            for side in (1, -1):
                box("Engine frame", side * cx - half, side * cx + half, (a + c) / 2, (b + d) / 2,
                    cz - .06, cz + .06, turn=(side * angle, (0, 1, 0)))
        # Flight uses axis-aligned boxes. Separate the broad seats from the narrower roof.
        for band in (path[:len(seat)], path[len(seat)-1:-3], path[-4:]):
            width = max(q[0] for q in band)
            box("Engine frame", -width, width, min(q[2] for q in band), max(q[3] for q in band),
                min(q[1] for q in band), max(q[1] for q in band), "sweep", into=SWEEP)


def outside():
    P = W.POD
    for s in (1, -1):
        aft, fore = W.BEAM
        limit, run = W.JET_CLEAR
        cuts = (aft, aft + run, -W.STAIR_CLEAR, W.STAIR_CLEAR, fore - run, fore)
        for a, b in zip(cuts, cuts[1:]):
            bridge = s > 0 and a < 0 < b
            low, high, depth = W.BRIDGE if bridge else W.CHANNEL
            x = W.hull.half(0, high) + depth
            if a == aft or b == fore:
                x, low, high = limit, W.belly(limit - .22, (a + b) / 2) - depth, max(W.belly(limit, y) for y in (a, b))
            elif b <= -W.STAIR_CLEAR or a >= W.STAIR_CLEAR:
                low = W.belly(limit - .18, a if b < 0 else b) - depth
            box("Side beam", s * 1.26, s * x, a, b, low, high)
            box("Side beam", s * 1.26, s * x, a, b, low, high, "sweep", into=SWEEP)
    for k, e in enumerate(("fore", "aft")):
        for s, t in ((1, "starboard"), (-1, "port")): x, y = s * P["x"], W.ARCH["y"][k]; capsule(f"Engine {e} {t}", (x, y - .54, W.ARCH["z"]), (x, y + .54, W.ARCH["z"]), P["r"], body=f"Engine {e} {t}")
        for s in (1, -1):
            y, z = W.ARCH["y"][k], W.ARCH["z"]
            capsule("Pod yoke", (s * 2.20, y - .76, z + .62), (s * 2.20, y + .095, z - .13), .17)
            capsule("Pod yoke", (s * 2.20, y - .135, z + .10), (s * 2.20, y + .57, z - .59), .145)
            box("Pod yoke", s * 1.67, s * 2.20, y - .88, y - .51, z + .55, z + .80)
            box("Pod yoke", s * 1.51, s * 2.19, y + .51, y + .69, z - .57, z - .41)
    for leg in W.LEGS:
        n = f"{leg[1]} {'starboard' if leg[0] > 0 else 'port'}"; Q, B, _, _ = W.leg_at(leg, 0); capsule("Leg " + n, tuple(Q), tuple(B), .07, body="Leg " + n); x, y = B.x, B.y; h = W.FOOT * .707; box("Foot " + n, x - h, x + h, y - h, y + h, 0, .08, body="Foot " + n); box("Foot " + n, x - .16, x + .16, y - .16, y + .16, .07, .13, body="Foot " + n)
        P, _, _, d = W.leg_at(leg, 0); c = P + d * .09; top = W.belly(P.x, P.y); box("Leg node", c.x - .295, c.x + .295, c.y - .20, c.y + .20, top - .145, top + .10, turn=(degrees(atan2(d.y, d.x)), (0, 0, 1)))
        # Flight uses upright boxes. The forward node lies in the one of the hull
        if P.y < 0:
            box("Leg node", leg[0] * .80, leg[0] * 1.34, -4.05, -3.38, top - .145, top + .12, "sweep", into=SWEEP)
            for (z0, a0, b0), (z1, a1, b1) in zip(W.LEG_WEB[1:], W.LEG_WEB[2:]):
                x = W.hull.half((a0 + b0) / 2, z0) + W.FRAME_DEPTH; into = max(W.hull.half(a1, z1), x)
                for use, to in (("solid", None), ("sweep", SWEEP)): box("Leg web", leg[0] * (x - .16), leg[0] * into, min(a0, a1), max(b0, b1), z0, z1, use, into=to)
    (x1, z1, d1, w1), (x2, z2, d2, w2) = W.STEPS
    # One plane over the edges of both treads, from the ground to the sill, so that feet climb without a stumble
    a, b = (2.62, 0.0), (1.86, W.FLOOR); l = hypot(a[0] - b[0], b[1] - a[1]); t = degrees(atan2(b[1] - a[1], a[0] - b[0])); c = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2); r = radians(t)
    SOLIDS.append(dict(name="Stair slope", shape="box", center=(c[0] - .05 * np.sin(r), 0, c[1] - .05 * np.cos(r)), size=(l, 1.0, .10), turn=(t, (0, 1, 0)), use="step", body="Steps", room=""))
    y, z, L = W.BELL["y"], W.BELL["z"], W.BELL["long"]; box("Stern bell", -.36, .36, y - L * .52, y, z - .36, z + .36); box("Rain lip", 1.70, 2.03, W.LIP["y"][0] + .1, W.LIP["y"][1] - .1, W.LIP["z"], W.LIP["z"] + .06)
    stern_cowl("solid", None, 0)
    stern_shoulders()
    y = W.EYE["y"]; b = W.belly(0, y); box("Ore eye", -.17, .17, y - .17, y + .17, b - .12, b + .03)


def stern_shoulders():
    """Follow the flare from the rim to the hull. The square ends of the stern
    slices leave the skin beyond the camera probe, especially under the drive."""
    def cheeks(x, y, u, v, low, high):
        # The outer face joins (x,y) to (u,v). Put the thickness inboard.
        dx, dy = u - x, v - y
        length = hypot(dx, dy)
        half = .13
        cx, cy = (x + u) / 2 - half * dy / length, (y + v) / 2 + half * dx / length
        for side in (1, -1):
            box("Stern cowl", side * cx - half, side * cx + half, cy - length / 2, cy + length / 2,
                low, high, turn=(-side * degrees(atan2(dx, dy)), (0, 0, 1)))

    rim = W.BELL["y"] - W.COWL["end"] + .075
    cheeks(W.COWL["outer"][0], rim, 1.04, -4.38, 1.48, 2.55)
    cheeks(1.04, -4.38, 1.52, -4.04, 1.40, 2.55)
    cheeks(.69, -4.40, 1.34, -4.04, 1.17, 1.48)

    # The underside falls towards the belly. Keep the mouth of the bell open.
    run = -4.26 - rim
    drop = W.BELL["z"] - W.COWL["outer"][2] - 1.04
    length = hypot(run, drop)
    cy = rim + run / 2 + .08 * drop / length
    cz = 1.04 + drop / 2 + .08 * run / length
    box("Stern cowl", -.52, .52, cy - length / 2, cy + length / 2, cz - .08, cz + .08,
        turn=(-degrees(atan2(drop, run)), (1, 0, 0)))


def stern_cowl(use, into, grow):
    """Four walls round the open mouth, so that nothing solid stands behind the bell."""
    y, z, end = W.BELL["y"], W.BELL["z"], W.COWL["end"]; w, up, dn = (q + grow for q in W.COWL["outer"])
    for s in (1, -1):
        h = up if s > 0 else dn
        box("Stern cowl", s * .60, s * w, y - end, y + .1, z - .50, z + .50, use, into=into)
        box("Stern cowl", -.60, .60, y - end, y + .1, z + s * .56, z + s * h, use, into=into)


def flight():
    """The outline for ground, sea and other hulls."""
    H = W.hull; cuts = [-4.47, -4.32, -4.05, W.STERN[0], -3.55, -2.4, -.6, 1.2, 2.4, 3.1, 3.6, 3.95, 4.2, 4.36, 4.46]
    for a, b in zip(cuts, cuts[1:]):
        m = (a + b) / 2; zc, w, up, dn, nu, nd = H.row(m)
        for kx, z0, z1 in ((.97, zc - dn * .62, zc + up * .62), (.80, zc - dn * .985, zc + up * .985)): box("Hull", -w * kx, w * kx, a, b, z0, z1, "sweep", into=SWEEP)
        box("Hull underside", -w * .78, w * .78, a + .02, b - .02, zc - dn, zc - dn + .05, "underside", into=UNDER)
    P = W.POD
    for k in (0, 1):
        y, z = W.ARCH["y"][k], W.ARCH["z"]
        for s in (1, -1): x = s * P["x"]; box("Engine", x - P["r"], x + P["r"], y - .56, y + .56, z - .42, z + .42, "sweep", into=SWEEP)
        for s in (1, -1):
            box("Pod yoke", s * 1.64, s * W.YOKE_X, y - .91, y + .15, z - .18, z + .86, "sweep", into=SWEEP)
            box("Pod yoke", s * 1.39, s * W.YOKE_X, y - .11, y + (.75 if y > 0 else .758), z - .61, z + .18, "sweep", into=SWEEP)
            # The lower forward casting lands on the taper. Keep the space under the nose clear.
            if y > 0:
                box("Pod root", s * 1.35, s * 1.505, y + .625, y + .82, z - .465, z - .025, "sweep", into=SWEEP)
        # The upper roots share a slice through the solid cabin. Step the forward pair
        # in towards the shell rather than extending the full yoke across the stair approach.
        box("Pod root", -2.225, 2.225, y - .955, y - .595, z + .56, z + .905, "sweep", into=SWEEP)
        if y > 0:
            box("Pod root", -1.98, 1.98, y - 1.085, y - .95, z + .605, z + .735, "sweep", into=SWEEP)
    y, z, L, r = W.BELL["y"], W.BELL["z"], W.BELL["long"], W.BELL["r"]; box("Stern bell", -r, r, y - L * .52, y + .1, z - r, z + r, "sweep", into=SWEEP)
    stern_cowl("sweep", SWEEP, .012)


def build():
    SOLIDS.clear(); SWEEP.clear(); UNDER.clear(); shell(); rooms(); outside(); flight(); engine_frames(); windscreen()
