"""The rooms. Lower floor: drill room (open to the air outside), crew lock, workshop. Up the steps: cab, galley, stores. On top of
the workshop: the drill seat that looks down the string, and the bunk."""
from math import atan2
import facts as F
from shell import *
import screens
from outside import hull, house, lower_room, can, side, rear, chin, ports, door, hatch, belly, notch, kit_bolts

LIGHTS = []
F1, FP, F2, F3, CE = F.F1, F.FP, F.F2, F.F3, F.CEIL
SX = F.STAIRS["x"]; YB, YL = F.STAIRS["y"], F.STAIRS["y"] + F.STAIRS["run"] * 5                       # foot of the steps, edge of the cab floor beside them


def shine(name, p, d, w, h, power, col=(1, .87, .70)): LIGHTS.append((name, V(p), V(d), w, h, power, col))


def tube_light(f, a, b, r=.022):
    f.cyl(a, b, r, "strip", 14)
    for q in (a, b): f.cyl(V(q) - (V(b) - V(a)).normalized() * .03, V(q) + (V(b) - V(a)).normalized() * .03, r * 1.5, "dark2", 14)


def shells():
    """Linings that follow the skins, floors, bulkheads and ceilings with their openings."""
    S = F.SKIN
    ins = lambda X, Y, Z: hi(hull.inside(X, Y, Z, S - .055), lo(hull.inside(X, Y, Z, .012), Z - 2.6))                    # walls and floors run on behind the lining, so no joint is open
    thin = lambda X, Y, Z: hull.inside(X, Y, Z, .004)                       # the ceiling is a plate right under the deck
    low = lambda X, Y, Z: lo(hull.inside(X, Y, np.maximum(Z, 1.62), S - .055), hull.inside(X, Y, Z, .010))
    # Frames on the inside of each opening: they cover the joint between lining and reveal
    fr = Bit("Inner frames", .003, 1)
    def frame_(a, fn, w=.055, mat="dark2"):
        wall = F.WC["y"][1]
        if fn is side:
            # Run the washroom lining into the partition, past the glass cut at 7.78 m.
            a.cut(lambda X, Y, Z: -lo(side(X, Y, Z), hi(-X, F.WC["y"][0] - Y, Y - wall + .02)))
        else: a.cut(lambda *p: -fn(*p))
        for L in a.loops():
            P, N, closed = L
            if not closed: continue
            # Bury the starboard frame ends in the partition instead of wrapping into the washroom.
            if fn is side and P[:, 0].min() > 0 and P[:, 1].min() < wall < P[:, 1].max():
                fr.band(L, fn, .004 - w, .004, -.020, .012, mat, .0036, keep=lambda p: p[:, 1] > wall - .008)
                continue
            T = np.roll(P, -1, 0) - np.roll(P, 1, 0); T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9); B = np.cross(T, N); k = 1 if np.median(fn(*(P + B * .05).T)) < np.median(fn(*(P - B * .05).T)) else -1
            fr.trim(L, w, .012, mat, .0, k * (w / 2 - .004))
    g = F.LANDING; gx, gy = g["x"], g["y"]; step = lambda X, Y: rect(X, Y, sum(gx) / 2, sum(gy) / 2 + .2, (gx[1] - gx[0]) / 2, (gy[1] - gy[0]) / 2 + .2, .01)
    a = lower_room.surf(S); a.cut(lambda X, Y, Z: lo(Y - F.POOLROOM["y"][0], F.POOLROOM["y"][1] - Y, np.where(step(X, Y) > -.01, Z - g["z"], Z - FP) - .002, CE + .004 - Z)); a.cut(lambda X, Y, Z: hi(3.16 - Z, np.abs(X) - F.HATCH["x"] - .02))
    for fn in (hatch, notch): a.cut(lambda *p, fn=fn: -fn(*p))
    a.emit("liner2", "Hull", "Drill room wall", True)
    # The rising belly leaves only 32 mm below the outboard corner of
    # the drill door. Taper the lining into the floor under the full stroke.
    a = lower_room.surf(S)
    x, y, z = a.P.T
    taper = np.clip(lo(x / .30, (4.70 - y) / .40, (1.80 - z) / .38, (2.40 - x) / .30), 0, 1)
    z -= taper * np.maximum(z - (F1 + .018), 0)
    a.cut(lambda X, Y, Z: lo(Y - F.LOCK["y"][0] + .03, F.LOCK["y"][1] + .03 - Y, Z - F1 + .02, CE + .004 - Z, hi(X - F.LOCK["x"][0], F.SHOP["x"][1] - X)))
    for fn in (ports, door): frame_(a, fn)
    beside = lambda Y: np.interp(Y, *np.array([(y, house.half(y, CE, S) - .006) for y in np.linspace(4.80, 6.75, 40)]).T)     # over the steps the lining ends at the wall of the cab
    a.cut(lambda X, Y, Z: hi(3.16 - Z, np.abs(X) - np.where((X < 0) & (Y > 4.81), beside(Y), 1.74))); a.emit("liner", "Hull", "Lower wall", True)
    # Upper room follows the house
    up = lambda X, Y, Z: Z - np.where(Y > 6.70, F2 - .02, np.where(X < SX[1] + .04, np.where(Y < 4.80, CE + .003, CE - .03), F3 - .02))
    a = house.surf(S); a.cut(up); a.cut(lambda X, Y, Z: -lo(6.965 - Y, 3.15 - Z, -1.0 - X))                 # beside the stairs a flat panel takes over
    for fn in (can, side, chin, rear): frame_(a, fn)
    a.emit("liner", "Hull", "Cab lining", True)
    # Floors
    pool = lambda X, Y, Z: -rect(X, Y, 0, F.YW, F.POOL["half"] - .003, F.POOL["half"] - .003, .03)
    wall("z", FP - .040, FP, (-2.6, 2.6), (.15, 4.10), [low, pool, lambda *p: -notch(*p) - .004, lambda X, Y, Z: -step(X, Y)], ("dark2", "tread"), name="Drill room floor")
    f = Bit("Landing small", .003, 1); wall("z", g["z"] - .018, g["z"], (gx[0] - .03, gx[1] + .03), (gy[0] - .03, 4.182), [low], ("dark2", "tread"), name="Landing")      # one step down before the door
    for q in ((gx[0], gy[0] - .001, gx[1], gy[0] - .001), (gx[0] - .001, gy[0], gx[0] - .001, 4.10), (gx[1] + .001, gy[0], gx[1] + .001, 4.10)): f.span(q[0] - .008, q[2] + .008, q[1] - .008, q[3] + (.008 if q[1] == q[3] else 0), g["z"] - .01, FP - .0015, "dark2")
    f.box((sum(gx) / 2, gy[0] - .02, FP + .001), (gx[1] - gx[0], .03, .006), "orange2")
    wall("z", F1 - .015, F1, (-2.6, 2.6), (4.12, 7.05), [low], ("dark2", "floorsoft"), name="Lower floor")
    cab = lambda X, Y, Z: house.inside(X, Y, np.full_like(Z, F2 + .05), S - .02)
    wall("z", F2 - .06, F2, (-2.0, 2.0), (6.71, 11.25), [cab, lambda X, Y, Z: hi(X - SX[1] - .03, Y - YL)], ("liner", "floorsoft"), name="Cab floor")
    st = F.STEPS; lf = lambda X, Y, Z: lo(house.inside(X, Y, np.full_like(Z, F3 + .05), S - .02), X - SX[1] - .04, -rect(X, Y, (st["x"][0] + st["x"][1]) / 2, 6.44, (st["x"][1] - st["x"][0]) / 2, .46, .01))
    # The loft, edge and front panels lap. Step their undersides by 2 mm
    # so the same finish never shares a face across the ceiling.
    wall("z", CE + .002, F3, (-1.1, 2.0), (4.70, 6.70), [lf], ("liner", "floorsoft"), name="Loft floor")
    # Ceilings under the deck
    for s in (1, -1): wall("z", CE, CE + .015, (F.HATCH["x"] + .02, 2.6) if s > 0 else (-2.6, -F.HATCH["x"] - .02), (.18, 4.12), [thin], ("liner2", "dark2"), name="Drill room ceiling")
    wall("z", CE, CE + .015, (-2.6, -1.5), (4.80, 6.68), [thin, lambda X, Y, Z: np.abs(X) - beside(Y) + .02], ("liner", "dark2"), name="Ceiling edge"); wall("z", CE, CE + .015, (1.70, 2.6), (4.80, 6.68), [thin], ("liner", "dark2"), name="Ceiling edge")
    cove = Bit("Ceiling cove", .003, 1); cove.loft([[V((-beside(y) + e, y, z)) for e, z in ((.018, CE - .036), (.018, CE + .004), (-.045, CE + .004), (-.045, CE - .036))] for y in np.linspace(4.775, 6.70, 40)], "cream")      # where the wall of the cab stands on that of the workshop
    for s in (1, -1): wall("z", CE - .002, CE + .015, (F.HATCH["x"], 2.6) if s > 0 else (-2.6, -F.HATCH["x"]), (4.16, 4.82), [thin], ("liner", "dark2"), name="Ceiling front")
    b = Bit("Sloped ceiling", .004, 1); x = F.HATCH["x"]; rise = lambda y: np.interp(y, (4.14, 4.70), (CE + .005, 3.545)); b.slab([(-x, 4.12, rise(4.14)), (x, 4.12, rise(4.14)), (x, 4.14, rise(4.14)), (x, 4.70, rise(4.70)), (-x, 4.70, rise(4.70)), (-x, 4.14, rise(4.14))], .012, "liner")
    # Bulkheads
    wall("y", .12, .20, (-2.6, 2.6), (FP - .05, 3.44), [ins], ("dark2", "liner2"), name="Aft bulkhead")
    win = lambda X, Y, Z: -rect(X, Z, -1.10, 2.44, .78, .52, .10)
    # Bury the liner return 2 mm in the tread. The landing and its door seal stay at their design height.
    pd, sill = F.POOLDOOR, g["z"] - .002
    dr = lambda X, Y, Z: -rect(X, Z, sum(pd["x"]) / 2, (sill + pd["top"]) / 2, (pd["x"][1] - pd["x"][0]) / 2, (pd["top"] - sill) / 2, .13)
    slope = lambda X, Y, Z: CE + .012 - Z
    # Extend the sill down to the recessed liner, staying inside the belly
    # on the aft face where the skin rises closest to the door.
    base = lambda X, Y, Z: hi(ins(X, Y, Z), lo(X - .18, 2.30 - X, Z - F1 - .01, FP - Z, hull.inside(X, np.full_like(Y, 4.10), Z, .006)))
    q = wall("y", 4.10, 4.18, (-2.6, 2.6), (F1 - .02, 3.46), [base, slope, dr, win], ("liner2", "liner"), name="Bulkhead")
    for L in q.loops(): b.trim(L, .06, .02, "orange2")
    Bit("Window glass", .003, 1).box((-1.10, 4.14, 2.44), (1.58, .02, 1.06), "pane")
    for s in (1, -1): b.prism([(4.12, CE - .001), (4.72, CE - .001), (4.72, 3.570), (4.12, CE + .030)], "x", s * 1.215, s * 1.325, "liner")
    # Close the step under the loft with a continuous return. The upper
    # room lining turns the corner here, just over the workshop ceiling.
    b.span(-x, x, 4.690, 4.755, CE - .003, 3.575, "liner")
    wall("x", F.SHOP["x"][1], F.LOCK["x"][0], (4.16, 6.68), (F1 - .02, 3.56), [lambda X, Y, Z: np.where(Y < 4.70, rise(Y) + .006, CE + .015) - Z, lambda X, Y, Z: -rect(Y, Z, sum(F.SHOPDOOR["y"]) / 2, (F1 - .3 + F.SHOPDOOR["top"]) / 2, .40, (F.SHOPDOOR["top"] - F1 + .3) / 2, .10)], ("liner", "liner"), name="Lock wall")
    either = lambda *p: hi(ins(*p), lo(house.inside(*p, S - .055), p[2] - 2.9))
    wall("y", 6.66, 6.72, (-2.6, 2.6), (F1 - .02, F3 - .005), [either, lambda X, Y, Z: -rect(X, Z, (SX[0] + SX[1]) / 2, 2.4, (SX[1] - SX[0]) / 2 + .04, 1.3, .01), lambda X, Y, Z: hi(F2 - .04 - Z, X - st["x"][1] - .02, lo(st["x"][0] - X, X - SX[1] - .04), SX[0] - .04 - X)], ("liner", "liner"), name="Forward bulkhead")
    q = Bit("Stair well", .004, 1); q.box((SX[0] - .045, 6.84, 2.32), (.03, .27, 2.30), "liner"); q.box(((SX[0] + SX[1]) / 2, YL + .03, 1.83), (SX[1] - SX[0] + .12, .03, 1.24), "liner"); q.box((SX[1] + .045, 6.83, 1.83), (.03, .28, 1.24), "liner")
    wall("y", 6.72, 6.76, (-2.6, SX[0] - .02), (1.22, 3.56), [lambda X, Y, Z: hi(hull.inside(X, Y, Z, .045), lo(house.inside(X, Y, Z, .045), Z - 3.0))], ("cream", "cream"), name="Stair frame")
    xh = lambda z: -house.half(6.97, z, S); q.prism([(-1.93, 2.35), (xh(2.52) + .03, 2.35)] + [(xh(z) + .012, z) for z in np.linspace(2.50, 3.16, 12)] + [(-1.93, 3.16)], "y", 6.945, 6.975, "liner")
    w = F.WC; hs = lambda X, Y, Z: house.inside(X, Y, Z, S - .055)
    wall("x", w["x"][0] - .05, w["x"][0], (w["y"][0], w["y"][1] - .05), (F2, 5.0), [hs], ("liner", "liner"), name="Toilet wall")
    wall("y", w["y"][1] - .05, w["y"][1], (w["x"][0] - .05, 2.0), (F2 - .3, 5.0), [hs, lambda X, Y, Z: -rect(X, Z, sum(F.WCDOOR["x"]) / 2, (F2 - .3 + F.WCDOOR["top"]) / 2, .33, (F.WCDOOR["top"] - F2 + .3) / 2, .05)], ("liner", "liner"), name="Toilet front")
    wall("y", w["y"][0] + .02, w["y"][0] + .06, (w["x"][0] - .05, 2.0), (F2 - .03, 5.0), [hs], ("liner", "liner"), name="Toilet back")


def doors():
    b, f = Bit("Pool door", .006, 2, "Pool door"), Bit("Pool door small", .003, 1, "Pool door"); (x0, x1), t = F.POOLDOOR["x"], F.POOLDOOR["top"]
    def leaf(b, f, axis, at, u0, u1, z0, z1, n, side):
        c = lambda u, d, z: (at + d, u, z) if axis == "x" else (u, at + d, z); s = lambda w, d, h: (d, w, h) if axis == "x" else (w, d, h); m = (u0 + u1) / 2
        # The upper corners clear the curved shoulder behind the track.
        u = 1 if axis == "x" else 0
        crown = lambda *p: z1 - p[2] + (u1 - u0) / 2 - np.abs(p[u] - m) - .055
        glass = lambda *p: -rect(p[u], p[2], m, z0 + 1.42, .15, .21, .06)
        g = wall(axis, at - .022, at + .022, (u0, u1), (z0, z1), [crown, glass], ("cream", "cream"), b.ride, "Door leaf")
        for L in g.loops(): f.trim(L, .05, .012, "dark2")
        # Leave the seal face smooth. Grip and upper stiffener sit on the lock side.
        f.box(c(m, 0, z0 + 1.42), s(.29, .012, .41), "pane")
        b.box(c(m, .021, z1 - .10), s(u1 - u0 - .02, .013, .09), "orange2")
        f.box(c(m + n * (u1 - u0) * .36, side * .036, z0 + .98), s(.05, .042, .22), "orange2")
    def seal(axis, at, side, hole, u, v, mat, a, b, hi, keep=None):
        """What runs round the hole of a door, on the face of the wall at `at` that looks to side."""
        d = plane(axis, at, u, v); d.N = d.N * side; d.cut(lambda *p: -hole(*p)); [k.band(L, hole, a, b, -.003, hi, mat, keep=keep) for L in d.loops()]
    k = Bit("Door rails seals", 0); g = F.LANDING["z"]; hole = lambda X, Y, Z: rect(X, Z, (x0 + x1) / 2, (g + t) / 2, (x1 - x0) / 2, (t - g) / 2, .13)
    seal("y", 4.18, 1, hole, (1.0, 2.4), (F1, 3.44), "rubber", -.023, -.007, .0105); seal("y", 4.10, -1, hole, (1.0, 2.4), (F1, 3.44), "orange2", -.050, -.001, .016, lambda P: P[:, 2] > FP)
    leaf(b, f, "y", 4.212, x0 - .03, x1 + .03, g - .025, t + .02, -1, 1); r = Bit("Door rails", .004, 1); r.box(((x0 + x1 + F.POOLDOOR["slide"]) / 2, 4.213, CE + .005), (x1 - x0 - F.POOLDOOR["slide"] + .06, .05, .016), "dark2")
    b, f = Bit("Shop door", .006, 2, "Shop door"), Bit("Shop door small", .003, 1, "Shop door"); (y0, y1), t = F.SHOPDOOR["y"], F.SHOPDOOR["top"]; leaf(b, f, "x", .366, y0 - .03, y1 + .03, F1 + .01, t + .02, -1, 1); r.box((.355, 5.36, CE + .005), (.05, 1.74, .016), "dark2"); r.box((.33, (y0 + y1) / 2, F1 + .0045), (.12, y1 - y0 + .012, .009), "dark2")
    # Close the 1 mm beneath the workshop leaf over the raised sill.
    k.box((.366, (y0 + y1) / 2, F1 + .0095), (.014, y1 - y0 + .03, .002), "rubber")
    seal("x", .33, 1, lambda X, Y, Z: rect(Y, Z, (y0 + y1) / 2, (F1 - .3 + t) / 2, (y1 - y0) / 2, (t - F1 + .3) / 2, .10), (4.3, 5.6), (F1, CE - .004), "rubber", -.023, -.007, .0145)
    b = Bit("Toilet door", .005, 2, "Toilet door"); x0, x1 = F.WCDOOR["x"]; b.span(x0 - .015, x1 + .015, F.WC["y"][1] + .004, F.WC["y"][1] + .036, F2 + .010, F.WCDOOR["top"] + .015, "teal2"); r.span(x0, x1, F.WC["y"][1] - .05, F.WC["y"][1] + .036, F2, F2 + .009, "dark2")
    seal("y", F.WC["y"][1], 1, lambda X, Y, Z: rect(X, Z, (x0 + x1) / 2, (F2 - .3 + F.WCDOOR["top"]) / 2, (x1 - x0) / 2, (F.WCDOOR["top"] - F2 + .3) / 2, .05), (.68, 1.6), (F2, 4.9), "rubber", -.013, -.002, .0045)
    b; b.box((x0 + .07, F.WC["y"][1] + .05, F2 + 1.0), (.03, .04, .16), "orange2")


def drill_room():
    """Wet room round the pool, open to the air above, below and at the sides. The driller stands to port, a step and a half from the pipe."""
    b, f = Bit("Drill room", .008, 2), Bit("Drill room small", .004, 1); h, y = F.POOL["half"], F.YW
    for a, c in (((-h - .05, y + h + .05), (h + .05, y + h + .05)), ((-h - .05, y - .20), (-h - .05, y + h + .05)), ((h + .05, y - .20), (h + .05, y + h + .05))):          # kerb
        b.beam((*a, FP + .035), (*c, FP + .035), .06, .07, "orange2")
    # The driller's console. It is plain until there is something to drill with
    cy = F.STAND[1]; b.prism([(-1.10, FP), (-.87, FP), (-.87, FP + .98), (-1.10, FP + .84)], "y", cy - .34, cy + .34, "teal2"); n = V((-.40, 0, .92)).normalized(); u = V((0, -1, 0)); w = n.cross(u)
    c = V((-.99, cy, FP + .93)); R = Matrix((u, w, n)).transposed(); b.box(c + n * .02, (.70, .36, .06), "dark2", R)
    for s in (1, -1):
        xx = hull.half(3.2, 3.15, F.SKIN); f.box((s * (xx - .10), 2.15, 3.265), (.12, 3.8, .04), "dark2")
        for i, m in enumerate(("bright", "orange2")): f.cyl((s * (xx - .12), .18, 3.215 - i * .055), (s * (xx - .12), 4.08, 3.215 - i * .055), .020, m, 12)
        for q in (.62, 3.80): f.box((s * (xx - .095), q, 3.20), (.11, .05, .13), "dark2")
        for q in (.85, 3.45): tube_light(f, (s * 1.62, q - .36, CE - .030), (s * 1.62, q + .36, CE - .030)); shine("Drill room", (s * 1.62, q, CE - .10), (s * -.5, 0, -1), .7, .06, 26)


def lock():
    f = Bit("Lock small", .004, 1)
    # The game stands the suit closet against the forward bulkhead, see SuitClosets.Berth
    tube_light(f, (.75, 5.9, CE - .03), (1.75, 5.9, CE - .03)); tube_light(f, (.75, 4.75, CE - .03), (1.75, 4.75, CE - .03)); shine("Lock", (1.25, 5.9, CE - .09), (0, 0, -1), .9, .08, 26); shine("Lock", (1.25, 4.6, CE - .09), (0, .2, -1), .9, .08, 18)
    for y in (4.40, 5.72): xx = hull.half(y, 2.2, F.SKIN) - .03; f.tube([(xx + .02, y, 1.95), (xx - .05, y, 1.97), (xx - .05, y, 2.55), (xx + .02, y, 2.57)], .015, "orange2", 10, 3)


def shop():
    b, f = Bit("Workshop", .008, 2), Bit("Workshop small", .003, 1)
    # Bench under the drill seat's steps
    y0, y1, x0, x1, t = 6.06, 6.65, -.93, .25, F1 + .92; b.box(((x0 + x1) / 2, (y0 + y1) / 2, t - .03), (x1 - x0, y1 - y0 + .04, .06), "wood")
    for i in range(2): b.box((x0 + .30 + i * .58, (y0 + y1) / 2 + .02, F1 + .435), (.56, .50, .87), "teal2")
    tube_light(f, (-.55, 6.42, 2.765), (.16, 6.42, 2.765)); shine("Bench", (-.20, 6.41, 2.72), (0, -.1, -1), .8, .05, 9)
    # Under the window: a cabinet
    b.box((-.72, 4.31, F1 + .27), (.86, .29, .55), "teal2"); b.box((-.72, 4.31, F1 + .56), (.90, .33, .04), "wood")
    tube_light(f, (-.92, 5.1, CE - .03), (.10, 5.1, CE - .03)); shine("Shop", (-.9, 5.1, CE - .09), (0, 0, -1), 1.1, .08, 34)
    # Steps to the cab
    s = Bit("Cab steps", .006, 2); n, run, rise = F.STAIRS["n"], F.STAIRS["run"], (F2 - F1) / F.STAIRS["n"]
    for i in range(1, n): s.box(((SX[0] + SX[1]) / 2, YB + run * (i - .5), F1 + rise * i - .02), (SX[1] - SX[0], run + .02, .04), "wood"); s.box(((SX[0] + SX[1]) / 2, YB + run * (i - 1) + .0, F1 + rise * i - .012), (SX[1] - SX[0], .03, .045), "orange2")
    for x in (SX[0] - .02, SX[1] + .02): s.beam((x, YB - .10, F1 + .10), (x, YL + .02, F2 - .10), .035, .22, "dark2")
    f.tube([(SX[1] + .02, YB - .02, F1 + .05), (SX[1] + .02, YB - .02, F1 + 1.0), (SX[1] + .02, YL - .14, F2 + .862), (SX[1] + .02, YL - .08, F2 + .87), (SX[1] + .02, YL - .05, F2 + .82), (SX[1] + .02, YL - .05, F2)], .018, "orange2", 10, 0)
    f.tube([(SX[1] + .06, 4.80, F3), (SX[1] + .06, 4.80, F3 + .73), (SX[1] + .06, 4.85, F3 + .78), (SX[1] + .06, 6.57, F3 + .78), (SX[1] + .06, 6.62, F3 + .73), (SX[1] + .06, 6.62, F3)], .016, "orange2", 10, 0)


def chair(p, f, at, yaw=0.0, arms=True, low=False):
    x, y, z = at; R = Matrix.Rotation(yaw, 3, "Z"); c = lambda a, b, h: V((x, y, z)) + R @ V((a, b, h)); T = R @ Matrix.Rotation(radians(10), 3, "X")
    f.cyl(c(0, 0, .16 if low else 0), c(0, 0, .30), .07, "dark2", 24); low or f.box(c(0, 0, .015), (.44, .50, .03), "dark2", R); p.box(c(0, .02, .32), (.54, .54, .07), "dark2", R)
    p.box(c(0, .04, .40), (.48, .50, .11), "hide", R); p.box(c(0, -.22, .39), (.34, .12, .14), "dark2", R)
    if low: p.box(c(0, -.245, .60), (.48, .07, .32), "cream", T); p.box(c(0, -.195, .595), (.42, .06, .26), "hide", T); return
    p.box(c(0, -.27, .78), (.50, .09, .74), "cream", T); p.box(c(0, -.215, .76), (.42, .08, .62), "hide", T); p.box(c(0, -.335, 1.20), (.28, .09, .24), "hide", T); [f.cyl(c(s * .08, -.31, 1.05), c(s * .08, -.335, 1.22), .012, "bright", 10) for s in (1, -1)]
    if arms:
        for s in (1, -1): p.box(c(s * .31, .02, .60), (.08, .36, .05), "dark2", R); f.beam(c(s * .275, -.12, .33), c(s * .30, -.12, .60), .05, .04, "dark2")


def instrument(b, f, center, n, width):
    """The screen face, datum and pick area belong to the game. Keep
    the anti-glare lip and corner retainers outside that rectangle."""
    u = X; w = n.cross(u); R = Matrix((u, w, n)).transposed()
    at = lambda x, y, z: center + x * u + y * w + z * n
    h = width * .5
    # A cast back with a laminated cover mounted in a rubber channel.
    b.box(at(0, 0, -.010), (width + .049, .287, .041), "dark2", R)
    f.box(at(0, 0, .009), (width + .017, .256, .012), "black", R)
    f.box(at(0, .136, .017), (width + .039, .016, .041), "dark2", R)
    f.box(at(0, -.134, .011), (width + .038, .019, .013), "bright", R)
    for a in (-1, 1):
        f.box(at(a * (h + .016), 0, .012), (.014, .258, .016), "bright", R)
        for v in (-.100, .100):
            f.cyl(at(a * (h + .016), v, .019), at(a * (h + .016), v, .022), .005, "cast", 6)
    return f, at(0, 0, .0155), u, w, width, .24


def cab():
    b, f, r = Bit("Cab fittings", .010, 3), Bit("Cab small", .004, 1), Bit("Cab marks", 0); chair(b, f, (*F.SEAT, F2))
    # The dash is split: between the two halves you look down through the window at your feet
    n = V((0, *F.SCREENS["lean"])).normalized()
    # The centre display hangs from the same yoke as the side displays.
    # Clear the view of the ground through the window at the pilot's feet.
    yoke = V((0, 10.405, F2 + .819))
    b.beam(yoke - X * .694, yoke + X * .694, .056, .062, "dark2")
    for x, pos in ((0, "middle"), (.55, "side"), (-.55, "side")):
        v = V((x, *F.SCREENS[pos]))
        f.beam(v - n * .020, yoke + X * x, .093, .040, "dark2", X)
        f.cyl(yoke + X * (x - .062), yoke + X * (x + .062), .047, "bright", 28)
    middle = instrument(b, f, V((0, *F.SCREENS["middle"])), n, .33)
    for s in (1, -1):
        b.prism([(10.03, F2), (10.62, F2), (10.62, F2 + .30), (10.36, F2 + .66), (10.03, F2 + .62)], "x", s * .30, s * .84, "teal2"); b.prism([(9.99, F2 + .60), (10.40, F2 + .66), (10.40, F2 + .70), (9.99, F2 + .64)], "x", s * .28, s * .86, "dark2")
        (screens.tanks if s > 0 else screens.scan)(*instrument(b, f, V((s * .55, *F.SCREENS["side"])), n, .44))
        at = V((s * .55, 10.325, F2 + .684))
        b.beam(at, yoke + X * (s * .55), .105, .079, "dark2")
        f.box(at + Z * .007, (.184, .104, .043), "bright")
        kit_bolts(f, [at + X * (a * .072) + Z * .027 for a in (-1, 1)], Z, .011)
        # Gloved handhold for boarding the raised chair.
        rail = V((s * .787, 9.861, F2 + .614))
        for a in (-1, 1):
            c = rail + a * Y * .194 + Z * (a * .019)
            f.cyl(c - Z * .024, c + Z * .046, .032, "bright", 24)
        f.tube([rail + Y * y + Z * z for y, z in ((-.194, .010), (-.194, .057), (-.158, .090), (.152, .12), (.194, .090), (.194, .042))], .018, "dark2", 14, 4)
        f.cyl(rail + V((0, -.112, .085)), rail + V((0, .112, .107)), .024, "hide", 24)
    screens.well(*middle)
    for s in (1, -1):                                       # side consoles, stick and throttle at the end of the arms
        b.prism([(9.0, F2), (10.02, F2), (10.02, F2 + .61), (9.0, F2 + .56)], "x", s * .50, s * .84, "teal2")
        b.prism([(8.98, F2 + .56), (9.985, F2 + .61), (9.985, F2 + .645), (8.98, F2 + .595)], "x", s * .48, s * .86, "dark2")
    # The left stick lifts and slides her, the right one turns her
    for s, body in ((-1, "Throttle"), (1, "Stick")):
        q = V(F.STICK) * 1; q.x *= s; g = Bit("Cab " + body.lower(), .003, 1, body); f.lathe(q, Z, [(.02, 0), (.05, 0), (.045, .03), (.02, .04)], "rubber", 20); g.cyl(q, q + V((0, .02, .13)), .013, "bright", 10); g.lathe(q + V((0, .02, .10)), Z, [(.012, 0), (.026, .02), (.024, .09), (.012, .11), (.002, .11)], "orange2" if s < 0 else "dark2", 20)
    top = house.top(8.72, .5, F.SKIN) - .03
    tube_light(f, (-.5, 8.72, top), (.5, 8.72, top)); shine("Cab", (0, 8.72, top - .06), (0, .1, -1), 1.0, .08, 20); tube_light(f, (-.3, 7.45, 4.975), (.3, 7.45, 4.975)); shine("Cab aft", (0, 7.45, 4.86), (0, 0, -1), .6, .08, 16)
    # A plain counter to port, a table to starboard
    b.box((-1.62, 8.20, F2 + .43), (.52, .95, .86), "teal2"); b.box((-1.61, 8.20, F2 + .88), (.60, .99, .05), "wood")
    b.box((1.62, 8.90, F2 + .72), (.62, .50, .035), "wood"); f.beam((1.90, 8.90, F2 + .40), (1.45, 8.90, F2 + .71), .04, .05, "dark2")
    # Steps up to the loft
    st = F.STEPS; k = (F3 - F2) / st["n"]; d = (st["y"][1] - st["y"][0]) / 3
    for i in range(1, st["n"]): b.box((sum(st["x"]) / 2, st["y"][1] - d * (i - .5), F2 + k * i - .02), (st["x"][1] - st["x"][0] - .02, d + .02, .04), "wood"); f.box((sum(st["x"]) / 2, st["y"][1] - d * (i - 1) - .01, F2 + k * i - .0235), (st["x"][1] - st["x"][0] - .04, .03, .045), "orange2")
    for x in st["x"]: b.prism([(st["y"][0] - .02, CE), (st["y"][0] - .02, F3 + .004), (st["y"][1] + .02, F3 + .004), (st["y"][1] + .02, F2 - .06), (st["y"][1] - .10, F2 - .06)], "x", x - .02, x + .02, "liner")
    b.slab([(st["x"][0], st["y"][1] + .02, F2 - .06), (st["x"][1], st["y"][1] + .02, F2 - .06), (st["x"][1], st["y"][0], F3 - .22), (st["x"][0], st["y"][0], F3 - .22)], .02, "liner")
    f.tube([(st["x"][1] + .06, 6.60, F3), (st["x"][1] + .06, 6.60, F3 + .57), (st["x"][1] + .06, 6.55, F3 + .62), (st["x"][1] + .06, 6.15, F3 + .62), (st["x"][1] + .06, 6.10, F3 + .57), (st["x"][1] + .06, 6.10, F3)], .016, "orange2", 10, 0)


def loft():
    """Drill seat behind the window, bunk beside it. At rest the seat stands aside and faces the steps, so you can sit down, and
    from the cab you look past it to the pipe. At work it slides to the middle and turns."""
    b, f = Bit("Loft", .010, 3), Bit("Loft small", .004, 1); x, y = F.DRILLSEAT
    p, q = Bit("Drill seat", .010, 3, "Drill seat"), Bit("Drill seat small", .004, 1, "Drill seat"); chair(p, q, (x, y, F3 - .055), pi, False, True); q.cyl((x, y, F3 + .033), (x, y, F3 + .115), .13, "dark2", 32)
    for e in (-.10, .10): f.box((.21, y + e, F3 + .015), (.98, .035, .03), "bright")
    f.beam((-.46, 5.00, F3 + .06), (.46, 5.00, F3 + .06), .06, .03, "bright"); [f.box((x_, 5.00, F3 + .025), (.03, .05, .05), "dark2") for x_ in (-.40, .40)]
    (x0, x1) = (.98, 1.84); b.box(((x0 + x1) / 2, 5.70, F3 + .05), (x1 - x0, 1.88, .10), "teal2"); b.box(((x0 + x1) / 2, 5.70, F3 + .16), (x1 - x0 - .03, 1.84, .13), "gaugeface")
    b.box(((x0 + x1) / 2, 5.45, F3 + .25), (x1 - x0, 1.30, .06), "blanket"); b.box(((x0 + x1) / 2, 6.36, F3 + .28), (.56, .36, .11), "cream")
    f.lathe((1.68, 6.70, 4.35), (-.3, -.8, -.4), [(.02, 0), (.04, 0), (.06, .08), (.05, .08), (.03, .01)], "orange2", 24); shine("Bunk", (1.60, 6.45, 4.30), (-.2, -.6, -.8), .08, .08, 3.0); shine("Loft", (-.1, 6.1, 4.82), (0, -.3, -1), .5, .06, 5)


def oval(p, c, prof, mat, long=1.33, seg=56, closed=False):
    """Turned like china, and longer ahead than wide."""
    r = max(q for q, _ in prof); seg = kit.sides(r, seg); p.loft([[V((c[0] + cos(k * tau / seg) * q, c[1] + sin(k * tau / seg) * q * long, c[2] + h)) for k in range(seg)] for q, h in prof], mat, not closed, closed)


def stores():
    """The case follows the cabin skin. A rolled lip pulls the bin out to port."""
    s = F.STORE
    x, back = s["front"], s["back"]
    y0, y1 = s["y"]
    z0, z1 = s["z"]
    a, b = s["ends"]
    top = s["top"]
    case = Bit("Stores case", .006, 3)
    rail = Bit("Stores runners", .002, 2)
    # The two cheeks, toe recess and a landing surface scribed into the hull.
    for u, v in ((a, y0 - .010), (y1 + .010, b)):
        case.span(x + .022, back + .03, u, v, F2, z1 + .012, "cream")
    case.span(x + .074, back + .03, y0 - .010, y1 + .010, F2, F2 + .09, "dark2")
    case.span(x + .033, back + .03, y0 - .010, y1 + .010, F2 + .09, z0 - .012, "teal2")
    case.span(back + .009, back + .03, y0 - .010, y1 + .010, z0 - .012, z1 + .012, "dark2")
    ledge = [(x + .050, a), (x, a + .05), (x, b - .05), (x + .050, b)]
    ledge += [(house.half(y, top, F.SKIN) + .003, y) for y in np.linspace(b, a, 12)]
    case.prism(ledge, "z", z1 + .012, top, "wood")
    face = Bit("Stores front", .008, 3, s["name"])
    pull = Bit("Stores pull", .002, 2, s["name"])
    tray = Bit("Stores tray", .003, 2, s["name"])
    # Recess the front under the pull. No part projects beyond the swept solid.
    face.span(x + .014, x + .042, y0, y1, z0, z1 - .103, "teal2")
    face.span(x + .042, x + .073, y0, y1, z1 - .13, z1, "dark2")
    lip = [(x + .042, z1 - .004), (x + .009, z1 - .004), (x, z1 - .013),
           (x, z1 - .039), (x + .005, z1 - .045), (x + .014, z1 - .045),
           (x + .014, z1 - .025), (x + .042, z1 - .025)]
    pull.prism(lip, "y", y0 + .012, y1 - .012, "bright")
    tray.span(x + .043, back, y0 + .021, y1 - .021, z0 + .015, z0 + .029, "dark2")
    tray.span(back - .014, back, y0 + .021, y1 - .021, z0 + .029, z1 - .158, "cream")
    for y, d in ((y0, 1), (y1, -1)):
        tray.span(x + .043, back - .014, y + d * .021, y + d * .035, z0 + .029, z1 - .158, "cream")
        rail.span(x + .051, back + .003, y - d * .010, y + d * .009, z0 + .045, z0 + .096, "dark2")
        pull.span(x + .056, back - .006, y + d * .010, y + d * .021, z0 + .048, z0 + .093, "bright")


def basin():
    B = F.BASIN
    b, f, w = Bit("Toilet vanity", .006, 2), Bit("Toilet small", .003, 1), Bit("Toilet china", 0)
    # A slab of china with the basin sunk into it. The corners need points of their own, or they are cut off
    (x0, x1), (y0, y1), h = B["x"], B["y"], F2 + B["top"]; bx, by = B["bowl"]; n = kit.sides(.15, 44); ang = sorted([i * tau / n for i in range(n)] + [atan2(q - by, p - bx) % tau for p in (x0, x1) for q in (y0, y1)])
    def edge(t, z): d = cos(t), sin(t); q = min(((x1 if d[0] > 0 else x0) - bx) / d[0] if abs(d[0]) > 1e-6 else 9, ((y1 if d[1] > 0 else y0) - by) / d[1] if abs(d[1]) > 1e-6 else 9); return V((bx + d[0] * q, by + d[1] * q, z))
    hole = lambda t, z: V((bx + .142 * cos(t), by + .142 * 1.16 * sin(t), z))
    w.loft([[edge(t, h - .045) for t in ang], [edge(t, h) for t in ang], [hole(t, h) for t in ang], [hole(t, h - .045) for t in ang]], "china", False, True)
    oval(w, (bx, by, h), [(.020, -.152), (.070, -.150), (.115, -.110), (.143, -.030), (.148, .001), (.147, .005), (.140, .005), (.133, -.010), (.115, -.080), (.075, -.118), (.022, -.128)], "china", 1.16)
    f.lathe((bx, by, h - .1285), Z, [(.001, 0), (.021, 0), (.021, .003), (.012, .002), (.001, .002)], "bright", 24)
    lo_, wall_ = h - .205, F.WC["x"][0]; b.span(wall_ - .01, x0 + .001, y0 - .01, y1, h - .045, h + .030, "cream"); b.span(x0, x1, y0 - .01, y0 + .001, h - .045, h + .030, "cream")
    b.span(wall_ - .01, x1 - .008, y1 - .022, y1 - .008, lo_, h - .046, "cream"); b.span(x1 - .022, x1 - .008, y0 - .01, y1 - .022, lo_, h - .046, "cream"); b.span(wall_ - .01, x1 - .008, y0 - .01, y1 - .008, lo_ - .012, lo_, "cream")
    f.tube([(bx, by, lo_ - .005), (bx, by, lo_ - .16), (bx, by - .05, lo_ - .21), (bx, y0 - .01, lo_ - .21)], .019, "bright", 12, 4); f.ring((bx, by, lo_ - .020), Z, .0185, .030, 0, .010, "bright", 20)
    q, top, r = y0 + .030, h + .175, .0115; f.lathe((bx, q, h), Z, [(.001, 0), (.026, 0), (.026, .006), (.014, .012), (.001, .012)], "bright", 24); f.tube([(bx, q, h + .008), (bx, q, top - .045), (bx, q + .013, top - .013), (bx, q + .045, top), (bx, by - .045, top), (bx, by - .013, top - .013), (bx, by, top - .045), (bx, by, F2 + B["spout"])], r, "bright", 14, 4); f.ring((bx, by, F2 + B["spout"]), Z, .009, .0145, 0, .012, "bright", 20)
    # Face the free strip of deck, above the controls. The pilot cannot stand over the basin.
    b.span(wall_ - .005, wall_ + .016, 7.205, 7.705, F2 + 1.285, F2 + 1.855, "dark2")
    Bit("Toilet mirror", 0).span(wall_ + .015, wall_ + .021, 7.217, 7.693, F2 + 1.297, F2 + 1.843, "mirror")
    shine("Toilet", (1.25, 7.30, 4.72), (0, 0, -1), .3, .3, 10); f.box((1.15, 7.30, house.top(7.3, 1.15, F.SKIN) - .02), (.26, .30, .07), "strip")


def all_of():
    shells(); doors(); drill_room(); lock(); shop(); cab(); loft(); stores(); basin()
