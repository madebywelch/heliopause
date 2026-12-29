"""The rooms. Lower floor: drill room (open to the air outside), crew lock, workshop. Up the steps: cab, galley, stores. On top of
the workshop: the drill seat that looks down the string, and the bunk."""
from math import atan2
import facts as F
from shell import *
import screens
import cabinwork as W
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
    W.lining(a, [(1, (1.02, 3.68)), (2, (1.58, 2.72))], "liner2", "Drill room wall", keep=[lambda *p: -notch(*p) - .012])
    # The rising belly leaves only 32 mm below the outboard corner of
    # the drill door. Taper the lining into the floor under the full stroke.
    a = lower_room.surf(S)
    x, y, z = a.P.T
    taper = np.clip(lo(x / .30, (4.70 - y) / .40, (1.80 - z) / .38, (2.40 - x) / .30), 0, 1)
    z -= taper * np.maximum(z - (F1 + .018), 0)
    a.cut(lambda X, Y, Z: lo(Y - F.LOCK["y"][0] + .03, F.LOCK["y"][1] + .03 - Y, Z - F1 + .02, CE + .004 - Z, hi(X - F.LOCK["x"][0], F.SHOP["x"][1] - X)))
    for fn in (ports, door): frame_(a, fn)
    beside = lambda Y: np.interp(Y, *np.array([(y, house.half(y, CE, S) - .006) for y in np.linspace(4.80, 6.75, 40)]).T)     # over the steps the lining ends at the wall of the cab
    a.cut(lambda X, Y, Z: hi(3.16 - Z, np.abs(X) - np.where((X < 0) & (Y > 4.81), beside(Y), 1.74))); W.lining(a, [(1, (4.62, 5.40, 6.09)), (2, (1.36, 2.06, 2.78))], "liner", "Lower wall", keep=[lambda *p: -ports(*p) - .058, W.clear_of(door, lower_room, .058), lambda X, Y, Z: hi(-X, Y - 4.30)])
    W.panels(a, [], "liner", "Lower wall", 0, room=-1, keep=[lambda X, Y, Z: lo(X, 4.295 - Y)], sink=.008)      # beside the leaf of the pool door
    # The game stands the suit closet at the end of the lock and takes out every face that lies wholly in its nook, see SuitClosets.MakeRoom.
    # These faces reach past both ends of it, so the foot of the wall stays closed beside the closet.
    if kit.SLACK[0] < .001:
        foot = (0, .01, .02, .04, .07, .10); P = np.array([(lower_room.half(y, F1 + h, S - .0025), y, F1 + h) for y in (6.10, 6.65) for h in foot]).reshape(2, -1, 3)
        T = np.gradient(P, axis=1); N = np.stack([-T[..., 2], T[..., 1] * 0, T[..., 0]], -1); N /= np.linalg.norm(N, axis=-1, keepdims=True); k = len(foot)
        Patch(P.reshape(-1, 3), N.reshape(-1, 3), [(i, i + 1, i + 1 + k, i + k) for i in range(k - 1)]).emit("liner", "Hull", "Lower wall foot")
    # Upper room follows the house
    up = lambda X, Y, Z: Z - np.where(Y > 6.70, F2 - .02, np.where(X < SX[1] + .04, np.where(Y < 4.80, CE + .003, CE - .03), F3 - .02))
    a = house.surf(S); a.cut(up); a.cut(lambda X, Y, Z: -lo(6.965 - Y, 3.15 - Z, -1.0 - X))                 # beside the stairs a flat panel takes over
    for fn in (can, side, chin, rear): frame_(a, fn)
    W.lining(a, [(1, (5.21, 6.29, 6.73, 7.70, 8.86, 9.90)), (2, (2.62, 3.74, 4.58)), (0, (-.62, .62))], "liner", "Cab lining", keep=[lambda *p, fn=fn: -fn(*p) - .058 for fn in (can, side, chin, rear)])
    ribs = Bit("Cab ribs", 0); w = F.WC
    W.rib(ribs, house, 7.70, lambda x, z: (z > F2 + .92) & (x < w["x"][0] - .054)); W.rib(ribs, house, 8.86, lambda x, z: z > F2 - .002)
    # Floors
    pool = lambda X, Y, Z: -rect(X, Y, 0, F.YW, F.POOL["half"] - .003, F.POOL["half"] - .003, .03)
    q = wall("z", FP - .040, FP, (-2.6, 2.6), (.15, 4.10), [low, pool, lambda *p: -notch(*p) - .004, lambda X, Y, Z: -step(X, Y)], ("dark2", W.sheet("tread")), name="Drill room floor")
    for track in (lambda X, Y, Z: F.SHUTTER["x"] - .035 - np.abs(X), lambda X, Y, Z: np.abs(X) - F.SHUTTER["x"] - .035):       # the shutters come down between the plates
        W.panels(q, [(1, (1.30, 3.42)), (0, (-.60, .60))], "tread", "Drill room floor", .003, keep=[track, lambda X, Y, Z: -step(X, Y) - .012, lambda X, Y, Z: pool(X, Y, Z) - .090, lambda *p: -notch(*p) - .016])
    f = Bit("Landing small", .003, 1); wall("z", g["z"] - .018, g["z"], (gx[0] - .03, gx[1] + .03), (gy[0] - .03, 4.182), [low], ("dark2", "tread"), name="Landing")      # one step down before the door
    for q in ((gx[0], gy[0] - .001, gx[1], gy[0] - .001), (gx[0] - .001, gy[0], gx[0] - .001, 4.10), (gx[1] + .001, gy[0], gx[1] + .001, 4.10)): f.span(q[0] - .008, q[2] + .008, q[1] - .008, q[3] + (.008 if q[1] == q[3] else 0), g["z"] - .01, FP - .0015, "dark2")
    f.box((sum(gx) / 2, gy[0] - .02, FP + .001), (gx[1] - gx[0], .03, .006), "orange2")
    q = wall("z", F1 - .015, F1, (-2.6, 2.6), (4.12, 7.05), [low], ("dark2", W.sheet("floorsoft")), name="Lower floor")
    W.panels(q, [(1, (5.40, 6.09)), (0, (-1.60, -.72, .27, .33, 1.42))], "floorsoft", "Lower floor", .003)
    cab = lambda X, Y, Z: house.inside(X, Y, np.full_like(Z, F2 + .05), S - .02)
    q = wall("z", F2 - .06, F2, (-2.0, 2.0), (6.71, 11.25), [cab, lambda X, Y, Z: hi(X - SX[1] - .03, Y - YL)], ("liner", W.sheet("floorsoft")), name="Cab floor")
    W.panels(q, [(1, (7.84, 8.86, 9.98)), (0, (-.46, .46))], "floorsoft", "Cab floor", .003)
    st = F.STEPS; lf = lambda X, Y, Z: lo(house.inside(X, Y, np.full_like(Z, F3 + .05), S - .02), X - SX[1] - .04, -rect(X, Y, (st["x"][0] + st["x"][1]) / 2, 6.44, (st["x"][1] - st["x"][0]) / 2, .46, .01))
    # The loft, edge and front panels lap. Step their undersides by 2 mm
    # so the same finish never shares a face across the ceiling.
    q = wall("z", CE + .002 + W.setback(), F3, (-1.1, 2.0), (4.70, 6.70), [lf], (W.sheet("liner"), W.sheet("floorsoft")), name="Loft floor")
    W.panels(q, [(1, (5.40,)), (0, (-.36, .62))], "floorsoft", "Loft floor", .003)
    # Ceilings under the deck
    def overhead(q, z, splits, mat, name): W.panels(W.back_of(q, "z", z + W.setback()), splits, mat, name)
    overhead(q, CE + .002, [(1, (5.40, 6.09)), (0, (-.36, .30, 1.13))], "liner", "Loft floor")
    for s in (1, -1): overhead(wall("z", CE + W.setback(), CE + .015, (F.HATCH["x"] + .02, 2.6) if s > 0 else (-2.6, -F.HATCH["x"] - .02), (.18, 4.12), [thin], (W.sheet("liner2"), "dark2"), name="Drill room ceiling"), CE, [(1, (1.02, 2.35, 3.68))], "liner2", "Drill room ceiling")
    wall("z", CE, CE + .015, (-2.6, -1.5), (4.80, 6.68), [thin, lambda X, Y, Z: np.abs(X) - beside(Y) + .02], ("liner", "dark2"), name="Ceiling edge"); wall("z", CE, CE + .015, (1.70, 2.6), (4.80, 6.68), [thin], ("liner", "dark2"), name="Ceiling edge")
    cove = Bit("Ceiling cove", .003, 1); cove.loft([[V((-beside(y) + e, y, z)) for e, z in ((.018, CE - .036), (.018, CE + .004), (-.045, CE + .004), (-.045, CE - .036))] for y in np.linspace(4.775, 6.70, 40)], "cream")      # where the wall of the cab stands on that of the workshop
    for s in (1, -1): wall("z", CE - .002, CE + .015, (F.HATCH["x"], 2.6) if s > 0 else (-2.6, -F.HATCH["x"]), (4.16, 4.82), [thin], ("liner", "dark2"), name="Ceiling front")
    b = Bit("Sloped ceiling", .004, 1); x = F.HATCH["x"]; rise = lambda y: np.interp(y, (4.14, 4.70), (CE + .005, 3.545)); b.slab([(-x, 4.12, rise(4.14)), (x, 4.12, rise(4.14)), (x, 4.14, rise(4.14)), (x, 4.70, rise(4.70)), (-x, 4.70, rise(4.70)), (-x, 4.14, rise(4.14))], .012, "liner")
    # Bulkheads
    q = wall("y", .12, .20 - W.setback(), (-2.6, 2.6), (FP - .05, 3.44), [ins], ("dark2", W.sheet("liner2")), name="Aft bulkhead")
    W.panels(q, [(0, (-1.46, -.73, 0, .73, 1.46)), (2, (1.58, 2.72))], "liner2", "Aft bulkhead")      # the stowed well hose hangs between two joints
    win = lambda X, Y, Z: -rect(X, Z, -1.10, 2.44, .78, .52, .10)
    # Bury the liner return 2 mm in the tread. The landing and its door seal stay at their design height.
    pd, sill = F.POOLDOOR, g["z"] - .002
    dr = lambda X, Y, Z: -rect(X, Z, sum(pd["x"]) / 2, (sill + pd["top"]) / 2, (pd["x"][1] - pd["x"][0]) / 2, (pd["top"] - sill) / 2, .13)
    slope = lambda X, Y, Z: CE + .012 - Z
    # Extend the sill down to the recessed liner, staying inside the belly
    # on the aft face where the skin rises closest to the door.
    base = lambda X, Y, Z: hi(ins(X, Y, Z), lo(X - .18, 2.30 - X, Z - F1 - .01, FP - Z, hull.inside(X, np.full_like(Y, 4.10), Z, .006)))
    q = wall("y", 4.10 + W.setback(), 4.18 - W.setback(), (-2.6, 2.6), (F1 - .02, 3.46), [base, slope, dr, win], (W.sheet("liner2"), W.sheet("liner")), rim="liner", name="Bulkhead")
    upright = (0, (-1.96, -.24, .30, 1.13))                                 # the heights are those of the walls on either side
    W.panels(W.back_of(q, "y", 4.10 + W.setback()), [upright, (2, (1.58, 2.72))], "liner2", "Bulkhead", keep=[lambda *p: dr(*p) - .060, lambda *p: win(*p) - .010, lambda X, Y, Z: hi(-step(X, Y - .02), Z - FP - .01)])
    W.panels(q, [upright, (2, (1.36, 2.06, 2.78))], "liner", "Bulkhead", sink=0)
    for L in q.loops(): b.trim(L, .06, .02, "orange2", W.setback())
    Bit("Window glass", .003, 1).box((-1.10, 4.14, 2.44), (1.58, .02, 1.06), "pane")
    for s in (1, -1): b.prism([(4.12, CE - .001), (4.72, CE - .001), (4.72, 3.570), (4.12, CE + .030)], "x", s * 1.215, s * 1.325, "liner")
    # Close the step under the loft with a continuous return. The upper
    # room lining turns the corner here, just over the workshop ceiling.
    b.span(-x, x, 4.690, 4.755, CE - .003, 3.575, "liner")
    q = wall("x", F.SHOP["x"][1] + W.setback(), F.LOCK["x"][0] - W.setback(), (4.16, 6.68), (F1 - .02, 3.56), [lambda X, Y, Z: np.where(Y < 4.70, rise(Y) + .006, CE + .015) - Z, lambda X, Y, Z: -rect(Y, Z, sum(F.SHOPDOOR["y"]) / 2, (F1 - .3 + F.SHOPDOOR["top"]) / 2, .40, (F.SHOPDOOR["top"] - F1 + .3) / 2, .10)], (W.sheet("liner"), W.sheet("liner")), rim="liner", name="Lock wall")
    W.panels(q, [(1, (5.40, 6.09)), (2, (1.36, 2.06, 2.78))], "liner", "Lock wall", sink=0)
    hole = lambda X, Y, Z: rect(Y, Z, sum(F.SHOPDOOR["y"]) / 2, (F1 - .3 + F.SHOPDOOR["top"]) / 2, .40, (F.SHOPDOOR["top"] - F1 + .3) / 2, .10)
    W.panels(W.back_of(q, "x", F.SHOP["x"][1] + W.setback()), [(1, (5.40, 6.09)), (2, (1.36, 2.06, 2.78))], "liner", "Lock wall", keep=[lambda *p: -hole(*p) - .060])
    jamb = W.back_of(q, "x", F.SHOP["x"][1]); jamb.cut(lambda *p: -hole(*p) - .001); [fr.band(L, hole, -.052, -.002, -.003 - W.setback(), .014, "dark2", .004, keep=lambda P: P[:, 2] > F1 + .002) for L in jamb.loops()]
    either = lambda *p: hi(ins(*p), lo(house.inside(*p, S - .055), p[2] - 2.9))
    q = wall("y", 6.66 + W.setback(), 6.72 - W.setback(), (-2.6, 2.6), (F1 - .02, F3 - .005), [either, lambda X, Y, Z: -rect(X, Z, (SX[0] + SX[1]) / 2, 2.4, (SX[1] - SX[0]) / 2 + .04, 1.3, .01), lambda X, Y, Z: hi(F2 - .04 - Z, X - st["x"][1] - .02, lo(st["x"][0] - X, X - SX[1] - .04), SX[0] - .04 - X)], (W.sheet("liner"), W.sheet("liner")), rim="liner", name="Forward bulkhead")
    W.panels(q, [(2, (2.62, 3.30))], "liner", "Forward bulkhead", sink=0)
    W.panels(W.back_of(q, "y", 6.66 + W.setback()), [(0, (-.36, .30, 1.42)), (2, (1.36, 2.06, 2.78))], "liner", "Forward bulkhead", sink=0)
    q = Bit("Stair well", .004, 1); q.box((SX[0] - .045, 6.84, 2.32), (.03, .27, 2.30), "liner"); q.box(((SX[0] + SX[1]) / 2, YL + .03, 1.83), (SX[1] - SX[0] + .12, .03, 1.24), "liner"); q.box((SX[1] + .045, 6.83, 1.83), (.03, .28, 1.24), "liner")
    wall("y", 6.72, 6.76, (-2.6, SX[0] - .02), (1.22, 3.56), [lambda X, Y, Z: hi(hull.inside(X, Y, Z, .045), lo(house.inside(X, Y, Z, .045), Z - 3.0))], ("cream", "cream"), name="Stair frame")
    xh = lambda z: -house.half(6.97, z, S); q.prism([(-1.93, 2.35), (xh(2.52) + .03, 2.35)] + [(xh(z) + .012, z) for z in np.linspace(2.50, 3.16, 12)] + [(-1.93, 3.16)], "y", 6.945, 6.975, "liner")
    w = F.WC; hs = lambda X, Y, Z: house.inside(X, Y, Z, S - .055)
    turn = W.setback() + .002                                               # at the corner by the door each sheet ends this far behind the panels of the other wall
    q = wall("x", w["x"][0] - .05 + W.setback(), w["x"][0] - W.setback(), (w["y"][0], w["y"][1] - turn), (F2, 5.0), [hs], (W.sheet("liner"), W.sheet("liner")), rim="liner", name="Toilet wall"); short = lambda X, Y, Z: w["y"][1] - .052 - Y
    W.panels(q, [(1, (7.17,)), (2, (3.74, 4.58))], "liner", "Toilet wall", keep=[short])
    a = plane("x", w["x"][0] - .05 + W.setback(), w["y"], (F2, 5.0)); a.cut(hs); W.panels(a, [(1, (7.27,)), (2, (2.62, 3.74, 4.58))], "liner", "Toilet wall", room=-1)
    q = wall("y", w["y"][1] - .05, w["y"][1] - W.setback(), (w["x"][0] - .05 + turn, 2.0), (F2 - .3, 5.0), [hs, lambda X, Y, Z: -rect(X, Z, sum(F.WCDOOR["x"]) / 2, (F2 - .3 + F.WCDOOR["top"]) / 2, .33, (F.WCDOOR["top"] - F2 + .3) / 2, .05)], ("liner", W.sheet("liner")), rim="liner", name="Toilet front")
    W.panels(q, [(0, (F.WCDOOR["x"][1] + .06,)), (2, (2.62, 3.74, 4.58))], "liner", "Toilet front", sink=0)
    q = wall("y", w["y"][0] + .02, w["y"][0] + .06 - W.setback(), (w["x"][0] - .05, 2.0), (F2 - .03, 5.0), [hs], ("liner", W.sheet("liner")), rim="liner", name="Toilet back")
    W.panels(q, [(0, (1.36,)), (2, (3.74, 4.58))], "liner", "Toilet back", keep=[lambda X, Y, Z: X - w["x"][0] + .02])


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
        # Pressed fields between stiles and rails, and a steel plate where boots push
        w = u1 - u0; W.field(f, c, s, m, w - .15, z0 + .235, z0 + 1.085, .022, "cream"); W.field(f, c, s, m, w - .15, z0 + 1.755, z1 - .175, .022, "cream")
        f.box(c(m, .0235, z0 + .115), s(w - .06, .007, .17), "bright"); W.edging(f, c, s, u0, u1, z0, z1 - .15, .022)
        f.box(c(m + n * (u1 - u0) * .36, side * .036, z0 + .98), s(.05, .042, .22), "orange2")
    def seal(axis, at, side, hole, u, v, mat, a, b, hi, keep=None):
        """What runs round the hole of a door, on the face of the wall at `at` that looks to side."""
        d = plane(axis, at, u, v); d.N = d.N * side; d.cut(lambda *p: -hole(*p)); [k.band(L, hole, a, b, -.003 - W.setback(), hi, mat, keep=keep) for L in d.loops()]
    k = Bit("Door rails seals", 0); g = F.LANDING["z"]; hole = lambda X, Y, Z: rect(X, Z, (x0 + x1) / 2, (g + t) / 2, (x1 - x0) / 2, (t - g) / 2, .13)
    seal("y", 4.18, 1, hole, (1.0, 2.4), (F1, 3.44), "rubber", -.023, -.007, .0105); seal("y", 4.10, -1, hole, (1.0, 2.4), (F1, 3.44), "orange2", -.050, -.001, .016, lambda P: P[:, 2] > FP)
    leaf(b, f, "y", 4.212, x0 - .03, x1 + .03, g - .025, t + .02, -1, 1); r = Bit("Door rails", .004, 1); r.box(((x0 + x1 + F.POOLDOOR["slide"]) / 2, 4.213, CE + .005), (x1 - x0 - F.POOLDOOR["slide"] + .06, .05, .016), "dark2")
    b, f = Bit("Shop door", .006, 2, "Shop door"), Bit("Shop door small", .003, 1, "Shop door"); (y0, y1), t = F.SHOPDOOR["y"], F.SHOPDOOR["top"]; leaf(b, f, "x", .366, y0 - .03, y1 + .03, F1 + .01, t + .02, -1, 1); r.box((.355, 5.36, CE + .005), (.05, 1.74, .016), "dark2"); r.box((.33, (y0 + y1) / 2, F1 + .0045), (.12, y1 - y0 + .012, .009), "dark2")
    # Close the 1 mm beneath the workshop leaf over the raised sill.
    k.box((.366, (y0 + y1) / 2, F1 + .0095), (.014, y1 - y0 + .03, .002), "rubber")
    seal("x", .33, 1, lambda X, Y, Z: rect(Y, Z, (y0 + y1) / 2, (F1 - .3 + t) / 2, (y1 - y0) / 2, (t - F1 + .3) / 2, .10), (4.3, 5.6), (F1, CE - .004), "rubber", -.023, -.007, .0145)
    b = Bit("Toilet door", .005, 2, "Toilet door"); x0, x1 = F.WCDOOR["x"]; b.span(x0 - .015, x1 + .015, F.WC["y"][1] + .004, F.WC["y"][1] + .036, F2 + .010, F.WCDOOR["top"] + .015, "teal2"); r.span(x0, x1, F.WC["y"][1] - .05, F.WC["y"][1] + .036, F2, F2 + .009, "dark2")
    seal("y", F.WC["y"][1], 1, lambda X, Y, Z: rect(X, Z, (x0 + x1) / 2, (F2 - .3 + F.WCDOOR["top"]) / 2, (x1 - x0) / 2, (F.WCDOOR["top"] - F2 + .3) / 2, .05), (.68, 1.6), (F2, 4.9), "rubber", -.013, -.002, .0045)
    c, s = lambda u, d, z: (u, F.WC["y"][1] + .036 + d, z), lambda w, d, h: (w, d, h); f = Bit("Toilet door small", .003, 1, "Toilet door")
    for u, v in ((.20, .94), (1.06, F.WCDOOR["top"] - F2 - .08)): W.field(f, c, s, (x0 + x1) / 2 + .03, x1 - x0 - .20, F2 + u, F2 + v, 0, "teal2")
    f.box(c((x0 + x1) / 2, .001, F2 + .10), s(x1 - x0 - .03, .006, .15), "bright")
    b.box((x0 + .07, F.WC["y"][1] + .05, F2 + 1.0), (.03, .04, .16), "orange2")


def drill_room():
    """Wet room round the pool, open to the air above, below and at the sides. The driller stands to port, a step and a half from the pipe."""
    b, f = Bit("Drill room", .008, 2), Bit("Drill room small", .004, 1); h, y = F.POOL["half"], F.YW
    for a, c in (((-h - .05, y + h + .05), (h + .05, y + h + .05)), ((-h - .05, y - .20), (-h - .05, y + h + .05)), ((h + .05, y - .20), (h + .05, y + h + .05))):          # kerb
        b.beam((*a, FP + .035), (*c, FP + .035), .06, .07, "orange2")
    # The driller's console. It is plain until there is something to drill with
    cy = F.STAND[1]; b.prism([(-1.10, FP), (-.87, FP), (-.87, FP + .98), (-1.10, FP + .84)], "y", cy - .34, cy + .34, "teal2"); W.fronts(f, "x", -1.10, -1, [(cy - .332, cy + .332)], FP + .095, FP + .825, t=.012); f.span(-1.104, -1.09, cy - .332, cy + .332, FP, FP + .087, "dark2"); n = V((-.40, 0, .92)).normalized(); u = V((0, -1, 0)); w = n.cross(u)
    c = V((-.99, cy, FP + .93)); R = Matrix((u, w, n)).transposed(); b.box(c + n * .02, (.70, .36, .06), "dark2", R)
    W.inlay(f, [c + n * .05 + u * (e * .35) + w * (k * .18) for e, k in ((-1, -1), (1, -1), (1, 1), (-1, 1))], .028, .030, .003, "rubber")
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
    W.fronts(f, "y", 6.125, -1, [(x0 + .024 + i * .29, x0 + .024 + i * .29 + .282) for i in range(4)], F1 + .10, F1 + .845); f.span(x0 + .02, x1 - .02, 6.119, 6.13, F1, F1 + .092, "dark2"); f.span(x0 + .02, x1 - .02, 6.036, 6.046, F1 + .868, F1 + .912, "bright")
    tube_light(f, (-.55, 6.42, 2.765), (.16, 6.42, 2.765)); shine("Bench", (-.20, 6.41, 2.72), (0, -.1, -1), .8, .05, 9)
    # Under the window: a cabinet
    b.box((-.72, 4.31, F1 + .27), (.86, .29, .55), "teal2"); b.box((-.72, 4.31, F1 + .56), (.90, .33, .04), "wood")
    W.fronts(f, "y", 4.455, 1, [(-1.146, -.724), (-.716, -.294)], F1 + .085, F1 + .532, t=.012); f.span(-1.14, -.30, 4.45, 4.459, F1, F1 + .077, "dark2")
    tube_light(f, (-.92, 5.1, CE - .03), (.10, 5.1, CE - .03)); shine("Shop", (-.9, 5.1, CE - .09), (0, 0, -1), 1.1, .08, 34)
    # Steps to the cab
    s = Bit("Cab steps", .006, 2); n, run, rise = F.STAIRS["n"], F.STAIRS["run"], (F2 - F1) / F.STAIRS["n"]
    small = Bit("Cab steps small", .0015, 1)
    for i in range(1, n):
        y, z = YB + run * (i - 1), F1 + rise * i; s.box(((SX[0] + SX[1]) / 2, y + run / 2 + .003, z - .02), (SX[1] - SX[0], run + .014, .04), "wood")
        W.nosing(small, SX[0], SX[1], y - .015, z); W.tread(small, *SX, y - .01, y + run + .01, z)
    for x in (SX[0] - .02, SX[1] + .02): s.beam((x, YB - .10, F1 + .10), (x, YL + .02, F2 - .10), .035, .22, "dark2")
    # The stringer is a channel: its flanges look away from the treads
    along = V((0, YL + .12 - YB, F2 - F1 - .20)).normalized(); up = X.cross(along)
    for h in (-.104, .104):
        c = V((SX[1] + .047, YB - .10, F1 + .10)) + up * h; small.beam(c, c + along * ((YL + .12 - YB) / along.y), .024, .012, "dark2", up)
    f.tube([(SX[1] + .02, YB - .02, F1 + .05), (SX[1] + .02, YB - .02, F1 + 1.0), (SX[1] + .02, YL - .14, F2 + .862), (SX[1] + .02, YL - .08, F2 + .87), (SX[1] + .02, YL - .05, F2 + .82), (SX[1] + .02, YL - .05, F2)], .018, "orange2", 10, 0)
    f.tube([(SX[1] + .06, 4.80, F3), (SX[1] + .06, 4.80, F3 + .73), (SX[1] + .06, 4.85, F3 + .78), (SX[1] + .06, 6.57, F3 + .78), (SX[1] + .06, 6.62, F3 + .73), (SX[1] + .06, 6.62, F3)], .016, "orange2", 10, 0)


def chair(p, f, at, yaw=0.0, arms=True, low=False):
    x, y, z = at; R = Matrix.Rotation(yaw, 3, "Z"); c = lambda a, b, h: V((x, y, z)) + R @ V((a, b, h)); T = R @ Matrix.Rotation(radians(10), 3, "X"); q = Bit(f.name.replace("small", "pads"), 0, 1, f.ride)
    f.cyl(c(0, 0, .16 if low else 0), c(0, 0, .30), .07, "dark2", 24); low or f.box(c(0, 0, .015), (.44, .50, .03), "dark2", R); p.box(c(0, .02, .32), (.54, .54, .07), "dark2", R)
    p.box(c(0, -.22, .39), (.34, .12, .14), "dark2", R)
    # Seat: a pan with a rolled rim, two pads with a seam between them and a bolster on each side
    p.box(c(0, .035, .362), (.50, .52, .022), "cream", R)
    for a, b, w, d, h in ((0, -.085, .312, .236, .075), (0, .160, .312, .240, .080), (-.200, .035, .080, .490, .098), (.200, .035, .080, .490, .098)): W.cushion(q, c(a, b, .372), R, w, d, h)
    B = Matrix((T @ X, T @ -Z, T @ Y)).transposed()
    if low:
        p.box(c(0, -.245, .60), (.48, .07, .32), "cream", T); p.box(c(0, -.281, .60), (.25, .012, .20), "dark2", T); p.box(c(0, -.284, .60), (.238, .012, .188), "cream", T)
        for s in (1, -1): p.box(c(s * .232, -.245, .60), (.028, .084, .334), "dark2", T); W.cushion(q, c(s * .176, -.212, .598), B, .080, .27, .064)
        W.cushion(q, c(0, -.212, .598), B, .262, .27, .050); return
    # Back: a shell with a stiffened middle, a gutter on each edge, and pads that follow the spine
    at = lambda a, h, o: c(0, -.27, .78) + T @ V((a, o, h))
    p.box(at(0, 0, 0), (.50, .066, .74), "cream", T); p.box(at(0, 0, -.036), (.27, .016, .56), "dark2", T); p.box(at(0, 0, -.040), (.254, .018, .544), "cream", T)
    for s in (1, -1): p.box(at(s * .238, 0, .004), (.030, .090, .755), "dark2", T)
    for h, d in ((-.235, .170), (-.052, .180), (.145, .198)): W.cushion(q, at(0, h, .032), B, .296, d, .060)
    for s in (1, -1): W.cushion(q, at(s * .188, -.040, .032), B, .070, .580, .082)
    W.cushion(q, c(0, -.355, 1.20) + T @ V((0, .012, 0)), B, .28, .22, .070); p.box(c(0, -.352, 1.20), (.25, .036, .19), "dark2", T); [f.cyl(c(s * .08, -.31, 1.05), c(s * .08, -.335, 1.22), .012, "bright", 10) for s in (1, -1)]
    if arms:
        for s in (1, -1): p.box(c(s * .31, .02, .590), (.074, .36, .030), "dark2", R); W.cushion(q, c(s * .31, .02, .603), R, .080, .35, .026); f.beam(c(s * .275, -.12, .33), c(s * .30, -.12, .60), .05, .04, "dark2")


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
    b, f, r, joinery = Bit("Cab fittings", .010, 3), Bit("Cab small", .004, 1), Bit("Cab marks", 0), Bit("Cab fronts", .003, 1); chair(b, f, (*F.SEAT, F2))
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
        W.dash_side(b, joinery, [(10.03, F2), (10.62, F2), (10.62, F2 + .30), (10.36, F2 + .66), (10.03, F2 + .62)], s, .30, .84); b.prism([(9.99, F2 + .60), (10.40, F2 + .66), (10.40, F2 + .70), (9.99, F2 + .64)], "x", s * .28, s * .86, "dark2")
        W.inlay(joinery, [V((s * u, y, F2 + .64 + (y - 9.99) * .06 / .41)) for u, y in ((.28, 9.99), (.86, 9.99), (.86, 10.40), (.28, 10.40))], .030, .035, .003, "rubber")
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
        top = lambda y: F2 + .595 + (y - 8.98) * .05 / 1.005
        W.inlay(joinery, [V((s * u, y, top(y))) for u, y in ((.495, 9.0), (.845, 9.0), (.845, 9.325), (.495, 9.325))], .010, .030, .012, "hide")      # where the forearm rests behind the stick
        W.fronts(joinery, "y", 9.0, -1, [(min(s * .508, s * .832), max(s * .508, s * .832))], F2 + .085, F2 + .545, t=.012); f.span(min(s * .52, s * .82), max(s * .52, s * .82), 8.995, 9.005, F2, F2 + .077, "dark2")
        for x, n in ((.50, -1), (.84, 1)): W.fronts(joinery, "x", s * x, s * n, [(9.012, 9.50), (9.508, 9.985)], F2 + .085, F2 + .55, t=.010); f.span(*sorted((s * (x - n * .002), s * (x + n * .004))), 9.02, 9.985, F2, F2 + .077, "dark2")
    # The left stick lifts and slides her, the right one turns her
    for s, body in ((-1, "Throttle"), (1, "Stick")):
        q = V(F.STICK) * 1; q.x *= s; g = Bit("Cab " + body.lower(), .003, 1, body); f.lathe(q, Z, [(.02, 0), (.05, 0), (.045, .03), (.02, .04)], "rubber", 20); g.cyl(q, q + V((0, .02, .13)), .013, "bright", 10); g.lathe(q + V((0, .02, .10)), Z, [(.012, 0), (.026, .02), (.024, .09), (.012, .11), (.002, .11)], "orange2" if s < 0 else "dark2", 20)
    top = house.top(8.72, .5, F.SKIN) - .03
    tube_light(f, (-.5, 8.72, top), (.5, 8.72, top)); shine("Cab", (0, 8.72, top - .06), (0, .1, -1), 1.0, .08, 20); tube_light(f, (-.3, 7.45, 4.975), (.3, 7.45, 4.975)); shine("Cab aft", (0, 7.45, 4.86), (0, 0, -1), .6, .08, 16)
    # A plain counter to port, a table to starboard
    b.box((-1.62, 8.20, F2 + .43), (.52, .95, .86), "teal2"); b.box((-1.61, 8.20, F2 + .88), (.60, .99, .05), "wood")
    W.fronts(joinery, "x", -1.36, 1, [(7.729 + i * .316, 7.729 + i * .316 + .308) for i in range(3)], F2 + .10, F2 + .848); f.span(-1.366, -1.355, 7.73, 8.67, F2, F2 + .092, "dark2"); W.fronts(joinery, "y", 7.725, -1, [(-1.80, -1.366)], F2 + .10, F2 + .848, t=.012)
    b.box((1.62, 8.90, F2 + .72), (.62, .50, .035), "wood"); f.beam((1.90, 8.90, F2 + .40), (1.45, 8.90, F2 + .71), .04, .05, "dark2")
    # Steel frame under the leaf: rails, a bright edge that takes the knocks, and the shoe the strut bears in
    for q in (8.70, 9.10): f.beam((1.335, q, F2 + .692), (1.90, q, F2 + .692), .026, .028, "dark2")
    f.box((1.345, 8.90, F2 + .692), (.026, .40, .028), "dark2"); f.box((1.309, 8.90, F2 + .720), (.006, .470, .022), "bright"); f.box((1.47, 8.90, F2 + .690), (.10, .13, .032), "dark2")
    # Steps up to the loft
    st = F.STEPS; k = (F3 - F2) / st["n"]; d = (st["y"][1] - st["y"][0]) / 3
    x0, x1 = st["x"][0] + .02, st["x"][1] - .02
    for i in range(1, st["n"]):
        y, z = st["y"][1] - d * (i - 1), F2 + k * i; b.box(((x0 + x1) / 2, y - d / 2 - .003, z - .02), (x1 - x0 + .02, d + .014, .04), "wood")
        W.nosing(f, x0 - .003, x1 + .003, y + .007, z, -1); f.span(x0 - .003, x1 + .003, y - .016, y - .006, z - k + .001, z - .036, "teal2")      # a riser under each nose, so no boot goes through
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
    (x0, x1) = (.98, 1.84); b.box(((x0 + x1) / 2, 5.70, F3 + .05), (x1 - x0, 1.88, .10), "teal2"); W.bunk(b, f, x0, x1, 4.78, 6.62, F3 + .095)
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
