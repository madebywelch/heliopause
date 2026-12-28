"""The rooms. Lower floor: drill room (open to the air outside), crew lock, workshop. Up the steps: cab, galley, toilet. On top of
the workshop: the drill seat that looks down the string, and the bunk."""
import facts as F
from shell import *
import screens
from outside import hull, house, can, side, rear, chin, ports, door, hatch, belly, notch, kit_bolts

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
    ins = lambda X, Y, Z: hull.inside(X, Y, Z, S - .055)                    # walls and floors run on behind the lining, so no joint is open
    flat = lambda X, Y, Z: lo(hull.inside(X, Y, np.minimum(Z, 3.15), S - .055), hull.inside(X, Y, Z, .030))
    low = lambda X, Y, Z: lo(hull.inside(X, Y, np.maximum(Z, 1.62), S - .055), hull.inside(X, Y, Z, .030))
    # Frames on the inside of each opening: they cover the joint between lining and reveal
    fr = Bit("Inner frames", .003, 1)
    def frame_(a, fn, w=.055, mat="dark2"):
        a.cut(lambda *p: -fn(*p))
        for L in a.loops():
            P, N, closed = L
            if not closed: continue
            T = np.roll(P, -1, 0) - np.roll(P, 1, 0); T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9); B = np.cross(T, N); k = 1 if np.median(fn(*(P + B * .05).T)) < np.median(fn(*(P - B * .05).T)) else -1
            fr.trim(L, w, .012, mat, .0, k * (w / 2 - .004))
    a = hull.surf(S); a.cut(lambda X, Y, Z: lo(Y - F.POOLROOM["y"][0], F.POOLROOM["y"][1] - Y, Z - FP - .002, 3.42 - Z))
    for fn in (hatch, notch): a.cut(lambda *p, fn=fn: -fn(*p))
    a.emit("liner2", "Hull", "Drill room wall", True)
    a = hull.surf(S); a.cut(lambda X, Y, Z: lo(Y - F.LOCK["y"][0] + .03, F.LOCK["y"][1] + .03 - Y, Z - F1 + .02, CE + .03 - Z, hi(X - F.LOCK["x"][0], F.SHOP["x"][1] - X)))
    for fn in (ports, door): frame_(a, fn)
    a.cut(lambda X, Y, Z: hi(3.16 - Z, np.abs(X) - 1.92)); a.emit("liner", "Hull", "Lower wall", True)
    # Upper room follows the house
    up = lambda X, Y, Z: Z - np.where(Y > 6.70, F2 - .02, np.where(X < SX[1] + .04, 3.36, F3 - .02))
    a = house.surf(S); a.cut(up); a.cut(lambda X, Y, Z: -lo(6.965 - Y, 3.15 - Z, -1.0 - X))                 # beside the stairs a flat panel takes over
    for fn in (can, side, chin, rear): frame_(a, fn)
    a.emit("liner", "Hull", "Cab lining", True)
    # Floors
    pool = lambda X, Y, Z: -rect(X, Y, 0, F.YW, F.POOL["half"] - .003, F.POOL["half"] - .003, .03)
    wall("z", FP - .040, FP, (-2.6, 2.6), (.15, 4.10), [low, pool, lambda *p: -notch(*p) - .004], ("dark2", "tread"), name="Drill room floor")
    wall("z", F1 - .015, F1, (-2.6, 2.6), (4.12, 7.05), [low], ("dark2", "floorsoft"), name="Lower floor")
    cab = lambda X, Y, Z: house.inside(X, Y, np.full_like(Z, F2 + .05), S - .02)
    wall("z", F2 - .06, F2, (-2.0, 2.0), (6.71, 11.25), [cab, lambda X, Y, Z: hi(X - SX[1] - .03, Y - YL)], ("liner", "floorsoft"), name="Cab floor")
    st = F.STEPS; lf = lambda X, Y, Z: lo(house.inside(X, Y, np.full_like(Z, F3 + .05), S - .02), X - SX[1] - .04, -rect(X, Y, (st["x"][0] + st["x"][1]) / 2, 6.44, (st["x"][1] - st["x"][0]) / 2, .46, .01))
    wall("z", CE, F3, (-1.1, 2.0), (4.70, 6.70), [lf], ("liner", "floorsoft"), name="Loft floor")
    # Ceilings under the deck
    for s in (1, -1): wall("z", CE - .02, CE + .02, (F.HATCH["x"] + .02, 2.6) if s > 0 else (-2.6, -F.HATCH["x"] - .02), (.18, 4.12), [flat], ("liner2", "dark2"), name="Drill room ceiling")
    wall("z", CE, CE + .04, (-2.6, 2.6), (4.62, 6.68), [flat, lambda X, Y, Z: np.abs(X) - 1.93], ("liner", "dark2"), name="Ceiling edge")
    for s in (1, -1): wall("z", CE, CE + .04, (F.HATCH["x"], 2.6) if s > 0 else (-2.6, -F.HATCH["x"]), (4.16, 4.82), [flat], ("liner", "dark2"), name="Ceiling front")
    b = Bit("Sloped ceiling", .004, 1); x = F.HATCH["x"]; b.slab([(-x, 4.14, 3.30), (x, 4.14, 3.30), (x, 4.70, 3.55), (-x, 4.70, 3.55)], .02, "liner")
    for s in (1, -1):                                       # cover strip where the lower wall meets the wall of the cab
        P = []
        for y in np.linspace(4.60, 6.735, 26):
            e = y < 4.86; xi = house.half(max(y, 4.80), 3.50, S) - .012 - (.10 if e else 0); zt = min(hull.top(y, 2.10) - .05, 3.36); top = 3.40 if e else 3.496; xo = max(xi + .14, hull.half(y, 3.24, S) + .03); xt = min(xo, hull.half(y, zt, .05)); k = xi + (.10 if e else .055)
            P.append([V((s * xi, y, top)), V((s * xi, y, 3.30)), V((s * (xi + .02), y, 3.275)), V((s * xo, y, 3.275)), V((s * xt, y, zt)), V((s * k, y, zt)), V((s * k, y, top))])
        b.loft(P, "cream")
    # Bulkheads
    wall("y", .12, .20, (-2.6, 2.6), (FP - .05, 3.44), [ins], ("dark2", "liner2"), name="Aft bulkhead")
    win = lambda X, Y, Z: -rect(X, Z, -1.10, 2.44, .78, .52, .10); pd = F.POOLDOOR; dr = lambda X, Y, Z: -rect(X, Z, sum(pd["x"]) / 2, (FP + pd["top"]) / 2, (pd["x"][1] - pd["x"][0]) / 2, (pd["top"] - FP) / 2, .06)
    slope = lambda X, Y, Z: np.where(np.abs(X) < x, 3.32, 3.44) - Z
    q = wall("y", 4.10, 4.18, (-2.6, 2.6), (F1 - .02, 3.46), [ins, slope, dr, win], ("liner2", "liner"), name="Bulkhead")
    for L in q.loops(): b.trim(L, .06, .02, "orange2")
    Bit("Window glass", .003, 1).box((-1.10, 4.14, 2.44), (1.58, .02, 1.06), "pane")
    for s in (1, -1): b.prism([(4.12, 3.27), (4.72, 3.27), (4.72, 3.555), (4.60, 3.545), (4.12, 3.34)], "x", s * 1.285, s * 1.325, "liner")
    wall("x", F.SHOP["x"][1], F.LOCK["x"][0], (4.16, 6.68), (F1 - .02, CE + .02), [lambda X, Y, Z: -rect(Y, Z, sum(F.SHOPDOOR["y"]) / 2, (F1 - .3 + F.SHOPDOOR["top"]) / 2, .40, (F.SHOPDOOR["top"] - F1 + .3) / 2, .06)], ("liner", "liner"), name="Lock wall")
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
        g = wall(axis, at - .022, at + .022, (u0, u1), (z0, z1), [lambda *p: -rect(p[1 if axis == "x" else 0], p[2], m, z0 + 1.42, .15, .21, .06)], ("cream", "cream"), b.ride, "Door leaf")
        for L in g.loops(): f.trim(L, .05, .012, "dark2")
        f.box(c(m, 0, z0 + 1.42), s(.29, .012, .41), "pane"); b.box(c(m, 0, z1 - .10), s(u1 - u0 - .02, .055, .09), "orange2")
        f.box(c(m + n * (u1 - u0) * .36, side * .036, z0 + .98), s(.05, .042, .22), "orange2"); f.box(c(m + n * (u1 - u0) * .36, -side * .022, z0 + .98), s(.09, .008, .26), "dark2")
    leaf(b, f, "y", 4.064, x0 - .03, x1 + .03, FP + .012, t + .02, -1, -1); r = Bit("Door rails", .004, 1); r.box((.92, 4.075, t + .049), (1.74, .06, .05), "dark2")
    b, f = Bit("Shop door", .006, 2, "Shop door"), Bit("Shop door small", .003, 1, "Shop door"); (y0, y1), t = F.SHOPDOOR["y"], F.SHOPDOOR["top"]; leaf(b, f, "x", .366, y0 - .03, y1 + .03, F1 + .01, t + .02, -1, 1); r.box((.355, 5.36, t + .049), (.06, 1.74, .05), "dark2")
    b = Bit("Toilet door", .005, 2, "Toilet door"); x0, x1 = F.WCDOOR["x"]; b.box(((x0 + x1) / 2, F.WC["y"][1] + .02, (F2 + F.WCDOOR["top"]) / 2), (x1 - x0 + .03, .032, F.WCDOOR["top"] - F2 - .02), "teal2"); b.box((x0 + .07, F.WC["y"][1] + .05, F2 + 1.0), (.03, .04, .16), "orange2")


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
        for q in (.85, 3.45): tube_light(f, (s * 1.62, q - .36, CE - .045), (s * 1.62, q + .36, CE - .045)); shine("Drill room", (s * 1.62, q, CE - .10), (s * -.5, 0, -1), .7, .06, 26)


def lock():
    b, f = Bit("Lock", .008, 2), Bit("Lock small", .004, 1)
    b.box((1.45, 6.38, F1 + .22), (1.6, .46, .44), "teal2"); b.box((1.45, 6.38, F1 + .46), (1.62, .48, .05), "wood")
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
    f.tube([(SX[1] + .02, YB - .02, F1 + .05), (SX[1] + .02, YB - .02, F1 + 1.0), (SX[1] + .02, YL - .05, F2 + .92), (SX[1] + .02, YL - .05, F2)], .018, "orange2", 10, 0)
    f.tube([(SX[1] + .06, 4.80, F3), (SX[1] + .06, 4.80, F3 + .78), (SX[1] + .06, 6.62, F3 + .78), (SX[1] + .06, 6.62, F3)], .016, "orange2", 10, 0)


def chair(p, f, at, yaw=0.0, arms=True, low=False):
    x, y, z = at; R = Matrix.Rotation(yaw, 3, "Z"); c = lambda a, b, h: V((x, y, z)) + R @ V((a, b, h)); T = R @ Matrix.Rotation(radians(10), 3, "X")
    f.cyl(c(0, 0, .16 if low else 0), c(0, 0, .30), .07, "dark2", 24); low or f.box(c(0, 0, .015), (.44, .50, .03), "dark2", R); p.box(c(0, .02, .32), (.54, .54, .07), "dark2", R)
    p.box(c(0, .04, .40), (.48, .50, .11), "hide", R); p.box(c(0, -.22, .39), (.34, .12, .14), "dark2", R)
    if low: p.box(c(0, -.245, .60), (.48, .07, .32), "cream", T); p.box(c(0, -.195, .595), (.42, .06, .26), "hide", T); return
    p.box(c(0, -.27, .78), (.50, .09, .74), "cream", T); p.box(c(0, -.215, .76), (.42, .08, .62), "hide", T); p.box(c(0, -.335, 1.20), (.28, .09, .24), "hide", T); [f.cyl(c(s * .08, -.31, 1.05), c(s * .08, -.335, 1.22), .012, "bright", 10) for s in (1, -1)]
    if arms:
        for s in (1, -1): p.box(c(s * .31, .02, .60), (.08, .36, .05), "dark2", R); f.beam(c(s * .275, -.12, .33), c(s * .30, -.12, .60), .05, .04, "dark2")


def cab():
    b, f, r = Bit("Cab fittings", .010, 3), Bit("Cab small", .004, 1), Bit("Cab marks", 0); chair(b, f, (*F.SEAT, F2))
    # The dash is split: between the two halves you look down through the window at your feet
    n = V((0, -.62, .78)).normalized(); u = X; w = n.cross(u); R = Matrix((u, w, n)).transposed()
    for s in (1, -1):
        b.prism([(10.03, F2), (10.62, F2), (10.62, F2 + .30), (10.36, F2 + .66), (10.03, F2 + .62)], "x", s * .30, s * .84, "teal2"); b.prism([(9.99, F2 + .60), (10.40, F2 + .66), (10.40, F2 + .70), (9.99, F2 + .64)], "x", s * .28, s * .86, "dark2")
        c = V((s * .55, 10.20, F2 + .775)); b.box(c, (.47, .27, .03), "dark2", R); f.beam(c - n * .02, (s * .55, 10.28, F2 + .66), .05, .05, "dark2")
        (screens.tanks if s > 0 else screens.scan)(r, c + n * .0155, u, w, .44, .24)
    # Between the knees: the camera in the well, with the mark to land on
    c = V((0, 10.10, F2 + .47)); n2 = V((0, -.45, .89)).normalized(); w2 = n2.cross(u); R2 = Matrix((u, w2, n2)).transposed(); b.box(c, (.36, .27, .03), "dark2", R2); screens.well(r, c + n2 * .0155, u, w2, .33, .24); b.beam(c - n2 * .015, (0, 10.24, F2), .07, .05, "dark2")
    for s in (1, -1):                                       # side consoles, stick and throttle at the end of the arms
        b.prism([(9.0, F2), (10.02, F2), (10.02, F2 + .61), (9.0, F2 + .56)], "x", s * .50, s * .84, "teal2")
        b.prism([(8.98, F2 + .56), (9.985, F2 + .61), (9.985, F2 + .645), (8.98, F2 + .595)], "x", s * .48, s * .86, "dark2")
    # The left stick lifts and slides her, the right one turns her
    for s, body in ((-1, "Throttle"), (1, "Stick")):
        q = V(F.STICK) * 1; q.x *= s; g = Bit("Cab " + body.lower(), .003, 1, body); f.lathe(q, Z, [(.02, 0), (.05, 0), (.045, .03), (.02, .04)], "rubber", 20); g.cyl(q, q + V((0, .02, .13)), .013, "bright", 10); g.lathe(q + V((0, .02, .10)), Z, [(.012, 0), (.026, .02), (.024, .09), (.012, .11), (.002, .11)], "orange2" if s < 0 else "dark2", 20)
    f.beam((-.32, 10.06, F2 + .12), (.32, 10.06, F2 + .12), .09, .03, "bright")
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
    f.tube([(st["x"][1] + .06, 6.60, F3), (st["x"][1] + .06, 6.60, F3 + .62), (st["x"][1] + .06, 6.10, F3 + .62), (st["x"][1] + .06, 6.10, F3)], .016, "orange2", 10, 0)


def loft():
    """Drill seat behind the window, bunk beside it. At rest the seat stands aside and faces the steps, so you can sit down, and
    from the cab you look past it to the pipe. At work it slides to the middle and turns."""
    b, f = Bit("Loft", .010, 3), Bit("Loft small", .004, 1); x, y = F.DRILLSEAT
    p, q = Bit("Drill seat", .010, 3, "Drill seat"), Bit("Drill seat small", .004, 1, "Drill seat"); chair(p, q, (x, y, F3 - .055), pi, False, True); q.cyl((x, y, F3 + .033), (x, y, F3 + .115), .13, "dark2", 32)
    for e in (-.10, .10): f.box((.21, y + e, F3 + .015), (.98, .035, .03), "bright")
    f.beam((-.46, 5.00, F3 + .06), (.46, 5.00, F3 + .06), .06, .03, "bright")
    (x0, x1) = (.98, 1.84); b.box(((x0 + x1) / 2, 5.70, F3 + .05), (x1 - x0, 1.88, .10), "teal2"); b.box(((x0 + x1) / 2, 5.70, F3 + .16), (x1 - x0 - .03, 1.84, .13), "gaugeface")
    b.box(((x0 + x1) / 2, 5.45, F3 + .25), (x1 - x0, 1.30, .06), "blanket"); b.box(((x0 + x1) / 2, 6.36, F3 + .28), (.56, .36, .11), "cream")
    f.lathe((1.68, 6.70, 4.35), (-.3, -.8, -.4), [(.02, 0), (.04, 0), (.06, .08), (.05, .08), (.03, .01)], "orange2", 24); shine("Bunk", (1.60, 6.45, 4.30), (-.2, -.6, -.8), .08, .08, 3.0); shine("Loft", (-.1, 6.1, 4.82), (0, -.3, -1), .5, .06, 5)


def store():
    """Where the toilet was: a small room with a lamp, for whatever the crew puts there."""
    f = Bit("Toilet small", .004, 1); shine("Toilet", (1.25, 7.30, 4.72), (0, 0, -1), .3, .3, 10); f.box((1.15, 7.30, house.top(7.3, 1.15, F.SKIN) - .02), (.26, .30, .07), "strip")


def all_of():
    shells(); doors(); drill_room(); lock(); shop(); cab(); loft(); store()
