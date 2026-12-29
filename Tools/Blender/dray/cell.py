"""The crew's room: bunk, worktop, gear locker and table in three and a half metres. Everything here rides on the cab's springs."""
from cabinwork import *


class CellRoom(Cabinwork):
    def cell_inside(self):
        with self.inside("Cell inside", "Cab and cell", "Cab"):
            self.cell_shell(); self.head_of_stairs(); self.galley(); self.bunk(); self.dinette(); self.cell_small()
        with self.inside("Toilet inside", "Toilet", "Cab"): self.utility()

    def slope(self, s, i, y0, y1, prof=LINER):
        """Frame of one leaning wall panel. a runs from y0 to port and from y1 to starboard, so it always goes right."""
        (a, p), (b, q) = prof[i], prof[i + 1]
        return At(self.k, (s * a, y1 if s > 0 else y0, p), -Y * s, V((s * (b - a), 0, q - p))), hypot(b - a, q - p)

    def skin(self, at, us, vs, mat, skip=(), t=.012, r=.005, screws=True, gap=.0035):
        """Panels on a wall frame, their faces flush with it."""
        # Seat the panel reveals on recessed strips. Horizontal strips lap the
        # bends in the hull, vertical ones tuck behind those at each crossing.
        with self.k.on(tier=2, r=0):
            for v in vs: at.box(us[0], us[-1], v - .009, v + .009, -.010, -.007, "crubber")
            for u in us[1:-1]: at.box(u - .009, u + .009, vs[0], vs[-1], -.012, -.009, "crubber")
        for i, (a, b) in enumerate(zip(us, us[1:])):
            for j, (c, d) in enumerate(zip(vs, vs[1:])):
                if (i, j) in skip: continue
                with self.k.on(tier=2, r=r): at.box(a + gap, b - gap, c + gap, d - gap, -t - .0006, 0, mat[j % len(mat)] if isinstance(mat, (list, tuple)) else mat)
                if screws and b - a > .12 and d - c > .10: at.bolts([(x, y) for x in (a + .022, b - .022) for y in (c + .022, d - .022)], 0, .0045, "csteel")

    def pane(self, at, a1, a2, b1, b2, sill, head, mat="trim"):
        """Reveal and frame of a window that the shell already has."""
        with self.k.on(tier=1, r=.004):
            for q in ((a1 - .03, a1, sill, head), (a2, a2 + .03, sill, head), (a1, a2, sill, b1), (a1, a2, b2, head)): at.box(*q, -.022, .008, mat)

    def sleeve(self, s, y1, y2, win, t=.10):
        """Lines the hole that hull.cell cuts into its plate for a window, from the seal of the glass to the wall, and fills its cut corners behind the square frame."""
        k = self.k; (a, p), (b, r) = CELL[1], CELL[2]; q = [V((s * a, y1, p)), V((s * a, y2, p)), V((s * b, y2, r)), V((s * b, y1, r))]; n = normal(q); n = n if n.x * s > 0 else -n
        c = sum(q, V()) / 4; q = [c + (v - c) * (1 - .009 / (v - c).length) for v in q]; f = lambda u, v, d: lerp(lerp(q[0], q[1], u), lerp(q[3], q[2], u), v) - n * d
        u0, u1, v0, v1 = win; w, h = (f(u1, .5, 0) - f(u0, .5, 0)).length, (f(.5, v1, 0) - f(.5, v0, 0)).length; eu, ev = (u1 - u0) / w, (v1 - v0) / h; cu, cv = .11 * eu, .11 * ev
        ring = [(u0 + cu, v0), (u1 - cu, v0), (u1, v0 + cv), (u1, v1 - cv), (u1 - cu, v1), (u0 + cu, v1), (u0, v1 - cv), (u0, v0 + cv)]; m = ((u0 + u1) / 2, (v0 + v1) / 2)
        g = lambda e, d: [f(*v, d) + (f(*m, d) - f(*v, d)).normalized() * e for v in ring]
        with k.on(tier=2, r=0): k.loft([g(-.003, .066), g(.006, .066), g(.006, t + .020), g(-.003, t + .020)], "trim", False, True); k.loft([g(.0185, .036), g(.0215, .036), g(.0215, .068), g(.003, .068), g(.003, .064), g(.0185, .064)], "crubber", False, True)
        with k.on(tier=2, r=0):
            for u, e in ((u0, 1), (u1, -1)):
                for v, j in ((v0, 1), (v1, -1)): k.loft([[f(u - e * .012 * eu, v - j * .012 * ev, d), f(u + e * (cu + .010 * eu), v - j * .012 * ev, d), f(u - e * .012 * eu, v + j * (cv + .010 * ev), d)] for d in (t + .002, t + .014)], "trim")

    # ---------------------------------------------------------------- shell
    def cell_shell(self):
        k = self.k; z, top = CAB, CREW_CEIL; y0, y1 = 9.61, 12.72
        with k.on(tier=2, r=.002): k.span(-1.255, 1.255, y0 + .002, 12.93, z - .018, z, "lino")
        with k.on(tier=2, r=0): k.span(-1.235, 1.235, y0, 12.93, z - .10, z - .02, "trim")
        with k.on(tier=0, r=.002):
            k.span(STEPS["x"][0], STEPS["x"][1], y0 - .002, y0 + .035, z, z + .003, "csteel"); k.span(-1.14, 1.14, 12.715, 12.945, z, z + .003, "csteel")
        k.wear("touch", (.05, 9.7, z), (.05, 12.8, z), .30, .7)
        # Aft wall round the head of the passage, and the ceiling
        x0, x1 = -.53, .65
        with k.on(tier=2, r=.003):
            k.span(x0 - .02, x1 + .02, 7.992, 8.030, PASS["z"][1] + .045, top, "cream")
            for a, b in ((x0 - .02, x0 + .012), (x1 - .012, x1 + .02)): k.span(a, b, 7.992, 8.030, 1.56, PASS["z"][1] + .045, "trim")
            k.span(-1.226, 1.226, 7.995, 12.72, top, top + .014, "cream")          # it lies on the wall panels
        with k.on(tier=0, r=.002):
            for y in (9.62, 10.76, 11.86): k.span(-1.20, 1.20, y - .012, y + .012, top - .006, top, "trim")
        over = At(k, (0, 0, top), Y, X)                                            # ceiling panels hang between the strips and leave a lane for the lamps
        with k.on(tier=1, r=.003):
            for a1, a2 in ((9.660, 10.742), (10.778, 11.842), (11.878, 12.690)):
                for b1, b2 in ((-1.19, -.404), (-.396, .226), (.374, 1.19)): over.box(a1, a2, b1, b2, -.002, .006, "cream")
        for s in (1, -1):
            # Bury the bevel inside the transverse wall on both sides.
            ya = 9.63 if s > 0 else WC["niche"][0] - .015
            edge = s * LINER[0][0]
            with k.on(tier=2, r=0): k.span(edge - .012, edge + .012, ya, y1, z - .012, z - .004, "crubber")
            at = lambda i: self.slope(s, i, ya, y1)
            A = lambda *ys: sorted((y1 - y if s > 0 else y - ya) for y in ys)
            low, h = at(0); self.skin(low, A(ya, 11.18, y1), [0, h], "cream", screws=False)
            w, h = at(1); b = lambda q: (q - 3.13) / (4.58 - 3.13) * h
            # Two windows a side: a small one by the table and the basin, a larger one over bunk and sink
            wins = [(10.26, 10.82, 3.750, 4.266, 3.720, 4.296), (11.532, 12.379, 3.695, 4.354, 3.65, 4.40)]
            us = A(ya, 10.23, 10.85, 11.502, 12.409, y1); vs = [0, b(3.65), b(4.40), h]
            if s > 0: self.skin(w, us, vs, ["cream", "quilt", "cream"], {(1, 1), (3, 1)}, screws=True)
            else: self.skin(w, us, vs, "cream", {(1, 1), (3, 1)})
            self.sleeve(s, 11.24, 9.84, (.30, .70, .42, .78)); self.sleeve(s, 12.70, 11.24, (.22, .80, .38, .84))
            for a1, a2, z1, z2, sill, head in wins:
                q = A(a1, a2); self.pane(w, q[0], q[1], b(z1), b(z2), b(sill), b(head))
            with k.on(tier=1, r=.002):                                        # fillers above and below the small window
                q = A(10.23, 10.85); w.box(q[0], q[1], b(3.65), b(wins[0][4]), -.012, 0, "cream"); w.box(q[0], q[1], b(wins[0][5]), b(4.40), -.012, 0, "cream")
            up, h = at(2); self.skin(up, A(ya, 11.18, y1), [0, h], "cream", screws=False)
        # Light: two long strips on their own switch, dim ones for the night
        up = At(k, (0, 0, top), Y, X)
        for y, n in ((10.30, "aft"), (12.18, "fore")): self.strip(up, y - .42, y + .42, -.045 + .30, .045 + .30, f"Cell overhead {n}", "cell", "cabinlamp", "trim", .9, .018)
        for y in (11.10, 12.40): self.strip(At(k, (.608, y, z + .030), -Y), -.05, .05, -.008, .008, "Night", "night", "glow", "trim", .04, .008)
        self.rail(At(k, (0, 0, top), Y, X), [(9.85, .06, 0), (9.85, .06, .065), (12.55, .06, .065), (12.55, .06, 0)], .012, "csteel")

    def head_of_stairs(self):
        """Stores and the air plant fill the sides of the well. Doors open over the steps."""
        k, z = self.k, CAB; S = STEPS
        port, star = At(k, (-.500, 8.045, z), Y), At(k, (.630, 9.605, z), -Y); L = 1.56
        for at, n in ((port, "Plant"), (star, "Wardrobe")):
            x = at.o.x + (.0015 if at.o.x > 0 else -.0015); x2 = x + (.012 if x > 0 else -.012)      # the lining lies a hair behind the doors that lap its upper edge
            with k.on(tier=2, r=.003): k.prism([(8.045, 1.57), (8.60, 1.57), (9.605, 2.24), (9.605, z + (.094 if x < 0 else .089)), (8.045, z + (.094 if x < 0 else .089))], "x", x, x2, "trim"); at.box(0, L, 2.09, 2.1510, -.10, 0, "cream")
            with k.on(tier=1, r=.003): at.box(-.004, .012, .085, 2.09, -.55, 0, "cream"); at.box(L - .012, L + .004, .085, 2.09, -.55 if n == "Wardrobe" else -.028, 0, "cream")
        with k.on(tier=2, r=.003):                                                # corner posts between the frame of the way through and the walls of the well
            for x1, x2 in ((-.552, -.5015), (.6315, .672)): k.span(x1, x2, 8.026, 8.048, 1.57, CREW_CEIL, "trim")
        self.block("Plant and stores port", -1.25, -.500, 8.03, WC["niche"][0], 1.56, 4.80); self.block("Plant beside the steps", -1.25, -.500, WC["niche"][0], 9.70, 1.56, CAB - .10); self.block("Wardrobe starboard", .630, 1.25, 8.03, 9.66, 1.56, 4.80)
        port.box(.012, .4115, .085, 2.09, -.012, 0, "cream", .003)
        for q, (a, b, d) in enumerate(((.41, .975, .55), (.975, 1.54, .0325))): self.chest(f"Air plant {q + 1}", port, a, b, .09, 2.085, d, "cream", [(1, [(.35, "blank"), (1.5, "blank")])], t=.014)       # the gear locker lies behind the second
        self.chest("Wardrobe", star, .015, 1.54, .09, 2.085, .55, "sage", [(1, [(.32, "drawer", .30), (.32, "drawer", .30), (1.3, "pair")])] * 2, t=.014, swing=88)       # the last leaf stands beside the aft wall
        with k.on(tier=0, r=.001):                                               # slots so the plant can breathe
            for a in (.555, 1.120):
                for i in range(11): port.box(a, a + .27, 1.40 + .030 * i, 1.412 + .030 * i, -.0005, .001, "cvoid", 0)
        # One rail follows the steps to port. The other side has doors
        h = lambda y: DECK + S["rise"] + (y - S["y"]) * S["rise"] / S["run"] + .88 - z
        self.rail(port, [(.06, h(8.105), 0), (.06, h(8.105), .058), (1.42, h(9.465), .058), (1.42, h(9.465), 0)])
        lamp = At(k, (.065, 8.75, CREW_CEIL), Y, X); self.strip(lamp, -.30, .30, -.04, .04, "Stairs", "cell", "cabinlamp", "trim", .7, .018)

    # ---------------------------------------------------------------- galley
    def galley(self):
        k, z, G = self.k, CAB, GALLEY; y0, y1 = G["y"]; h, L = G["top"], y1 - y0
        at = At(k, (G["x"], y0, z), Y)                                            # a runs forward, c points into the room
        self.chest("Galley", at, .004, L, .09, h - .036, .53, "sage", [(1, [(1, "doorR")]), (1, [(1.2, "drawer"), (.9, "drawer"), (.6, "drawer")]), (1, [(1, "doorL")])], top=False)
        with k.on(tier=1, r=.003): at.box(.004, L, 0, .09, -.50, -.05, "trim")
        self.block("Galley", -1.42, G["x"] + .02, y0 - .02, y1 + .02, z, z + h)
        # Worktop of oiled ash, with a low rail so nothing slides off in a turn
        with k.on(tier=2, r=.004): at.box(0, L, h - .034, h, -.675, .018, "oak")
        with k.on(tier=1, r=.003): at.tube([(.02, h, -.005), (.02, h + .035, -.005), (L - .02, h + .035, -.005), (L - .02, h, -.005)], .0055, "csteel", 8, .02)
        with k.on(tier=2, r=.002): at.box(0, L, h, h + .085, -.680, -.668, "csteel")
        # Lockers over the window and a lamp under them
        up = At(k, (-1.020, y0, 4.425), Y); self.chest("Galley locker", up, .004, L, 0, .350, .19, "sage", [(1, [(1, "flap")])] * 3, inner="cream")
        with k.on(tier=1, r=.002): up.box(.004, L, .349, .3755, -.19, -.03, "trim")
        self.block("Galley lockers", -1.35, -1.02, y0, y1, 4.42, 4.80)
        d = At(k, (-1.09, y0, 4.424), Y, X); self.strip(d, .10, 1.40, -.02, .02, "Galley", "galley", "cabinlamp", "trim", .8, .012)

    # ---------------------------------------------------------------- bunk
    def bunk(self):
        k, z, B = self.k, CAB, BUNK; (y0, y1), x, h = B["y"], B["x"], B["top"]; L = y1 - y0
        at = At(k, (x, y1, z), -Y)
        self.chest("Bunk", at, .004, L - .004, .06, .395, .62, "sage", [(1, [(1, "drawer", .34)])] * 2 + [(1, [(1, "blank")])], pull="csteel")       # beside the utility room nobody could stand before a drawer
        with k.on(tier=1, r=.003): at.box(.004, L - .004, 0, .06, -.60, -.05, "trim")
        with k.on(tier=2, r=.006): at.box(0, L, .398, .420, -.83, .006, "oak"); at.box(0, L, .420, .500, -.022, .006, "oak")       # lee board
        with k.on(tier=2, r=.008): k.prism([(x - .010, z), (1.245, z), (1.415, z + .47), (1.400, z + .98), (x + .05, z + .98), (x - .010, z + .90)], "y", y0 - .030, y0 - .006, "sage"); k.span(x + .045, 1.400, y0 - .036, y0, z + .978, z + .998, "oak")
        self.framed(At(k, (0, y0 - .030, z), X), x + .022, 1.228, .030, .872, 0, "sage", .045, .005)
        self.block("Bunk", x - .01, 1.42, y0 - .03, y1 + .02, z, z + h)
        with k.on(tier=2): k.soft((.985, (y0 + y1) / 2, z + .490), (.780, L - .02, .135), "linen", .045)
        # A made bed: blanket tucked at the wall, turned back over the sheet, falling a hand over the board
        ya, yb = y0 + .012, y1 - .62; r = lambda u, v: .007 * sin(15 * v + 4 * u) * sin(5 * u + 1) + .006 * sin(8 * u + 6 * v) + .0030 * sin(37 * v - 12 * u) + .004 * max(0, sin(26 * v + 9 * u * u)) ** 3
        def cover(u, v):
            y = ya + (yb - ya) * v; s = u * 1.02
            if s < .74: return V((1.365 - s, y, z + h + .020 + r(u, v)))
            q = min(1, (s - .74) / .07); a = q * pi / 2
            return V((.625 - .036 * sin(a), y, z + h + .020 - .036 * (1 - cos(a)) - max(0, s - .81) * .30 + r(u, v) * (1 - q * .7)))
        with k.on(tier=2): k.sheet(cover, 30, 34, "blanket", .010)
        fold = lambda u, v: cover(u, .90 + .115 * v) + V((0, 0, .013 + .004 * sin(pi * v)))
        with k.on(tier=1): k.sheet(fold, 30, 5, "linen", .008)
        with k.on(tier=1): k.soft((.98, y1 - .27, z + h + .055), (.60, .38, .115), "linen", .055, Matrix.Rotation(.10, 3, "X"), 6, .012)
        with k.on(tier=0): k.soft((.985, y0 + .24, z + h + .040), (.50, .30, .060), "drape", .028, None, 4)                                     # spare blanket, folded
        self.control("Bunk", (x + .15, (y0 + y1) / 2, z + h), "Lie down", "bed")
        w = self.slope(1, 1, 9.64, 12.72)[0]; self.reading_lamp(w, .17, .62); self.touchpad("Bed lamp", w, .155, .40, ["reading"])
        up = At(k, (1.020, y1, 4.425), -Y); self.chest("Bunk locker", up, .004, L - .004, 0, .350, .19, "sage", [(1, [(1, "flap")])] * 3, inner="cream")
        with k.on(tier=1, r=.002): up.box(.004, L - .004, .349, .3755, -.19, -.03, "trim")
        self.block("Bunk lockers", 1.02, 1.35, y0, y1, 4.42, 4.80)
        for a in (.3, 1.0, 1.7): k.wear("touch", at(a, .22, 0), None, .20, .5)
        k.wear("touch", at(.2, .46, .006), at(L - .2, .46, .006), .09, .9)

    def reading_lamp(self, w, a, b):
        k = self.k
        with k.on(tier=1, r=.002): w.lathe((a, b, 0), (0, 0, 1), [(0, 0), (.030, 0), (.030, .010), (.012, .016), (0, .016)], "csteel", 22)
        with k.on(tier=1, r=.002): w.cyl((a, b, .015), (a, b, .070), .007, "csteel", 12)
        N = self.part("Reading lamp", w(a, b, .080), "hinge", w.v, -45, 45, w(a, b, .13), "Turn the reading lamp", "lamp")
        with k.on(body=N, tier=1, r=.002): w.cyl((a, b - .008, .080), (a, b + .016, .080), .012, "csteel", 14); w.lathe((a, b + .012, .095), (.55, -.55, .62), [(0, -.05), (.018, -.045), (.026, .0), (.034, .055), (.031, .055), (.022, .0), (0, -.004)], "chand", 24)
        c, dd = w(a, b + .012, .095), w.way(.55, -.55, .62).normalized()
        with k.on(group="Lamps reading", body=N): k.disc(c + dd * .040, dd, .027, "cabinlamp", 20)
        self.lamps.append(dict(kind="room", p=tuple(c + dd * .045), d=tuple(dd), radius=.027, finish="cabinlamp", power=.25, cone=90, label="Reading lamp", body=N, room=self.room, circuit="bunk", u=(0, 1, 0), w=.05, h=.05))

    # ---------------------------------------------------------------- table
    def dinette(self):
        """Room for two: one on the bench, one on the end of the bunk. The leaf hangs down when nobody eats."""
        k, z, T = self.k, CAB, TABLE; (x0, x1), (y0, y1), h = T["x"], T["y"], T["top"]
        with k.on(tier=2, r=.004): k.prism([(.630, z), *((x + .006, h) for x, h in LINER), (.630, CREW_CEIL)], "y", 9.606, 9.645, "cream")
        at = At(k, (1.25, 10.02, z), -X)                                          # bench, facing forward. a runs to port
        with k.on(tier=2, r=.004): at.box(.010, .610, 0, .37, -.37, -.352, "sage"); at.box(.010, .026, 0, .37, -.352, -.02, "sage"); at.box(.594, .610, 0, .37, -.352, -.02, "sage")
        with k.on(tier=2, r=0): at.box(.018, .602, 0, .070, -.055, -.040, "trim")          # toe board, so nobody looks under the seat
        self.front("Bench front", at, .013, .607, .062, .365, .33, "blank", "sage", "csteel", "trim", .016)
        with k.on(tier=2, r=.005): at.box(0, .620, .372, .392, -.372, .012, "oak")
        self.cushion(at, .012, .608, .393, .470, -.360, .008, "hide", 1, .030); q = at.turned(0, .49, -.355, "u", -6); self.cushion(q, .012, .608, 0, .50, 0, .075, "hide", 1, .030)
        self.block("Dinette bench", .63, 1.26, 9.63, 10.04, z, z + .47)
        k.wear("touch", at(.31, .47, -.1), None, .2, .5)
        # A fixed shelf at the wall carries the hinge, because the wall leans in below it
        with k.on(tier=2, r=.005): k.span(x1 + .010, 1.4095, y0, y1, z + h - .026, z + h, "oak")
        with k.on(tier=1, r=.004):
            for y in (y0 + .08, y1 - .08): k.prism([(x1 + .014, z + h - .027), (1.400, z + h - .027), (1.400, z + h - .16), (1.370, z + h - .16)], "y", y - .008, y + .008, "csteel")
            k.cyl((x1 + .006, y0 + .02, z + h - .018), (x1 + .006, y1 - .02, z + h - .018), .006, "csteel", 12)
        L = self.part("Table", (x1 + .006, (y0 + y1) / 2, z + h - .018), "hinge", -Y, 0, 90, (x0 + .02, (y0 + y1) / 2, z + h), "Fold the table", "table")
        with k.on(body=L, tier=2, r=.005):
            c = .06; k.prism([(x1, y0), (x1, y1), (x0 + c, y1), (x0 + .018, y1 - .018), (x0, y1 - c), (x0, y0 + c), (x0 + .018, y0 + .018), (x0 + c, y0)], "z", z + h - .026, z + h, "oak")
        with k.on(body=L, tier=1, r=.002):
            for y in (y0 + .16, y1 - .16): k.beam((x1 - .02, y, z + h - .034), (x0 + .14, y, z + h - .034), .035, .016, "csteel")
        k.wear("touch", (x0 + .02, y0 + .1, z + h), (x0 + .02, y1 - .1, z + h), .10, .5, body=L)
        self.block("Table", x0, x1 + .006, y0, y1, z + h - .04, z + h, body=L); self.block("Table shelf", x1 + .01, 1.40, y0, y1, z + h - .04, z + h)
        wall = At(k, (.92, 9.645, z), -X); self.framed(wall, -.300, .275, 1.020, 1.600, 0, "cream", .034, .005)
        self.strip(wall, -.31, -.01, 1.66, 1.71, "Table", "cell", "cabinlamp", "trim", .4, .030, group="table")

    def utility(self):
        """The original room and door keys bind pressure, crew and saved journeys."""
        k, z, W = self.k, CAB, WC; (xi, xo), (y0, y1), (d0, d1), (n0, nx) = W["x"], W["y"], W["door"], W["niche"]; top, head = CREW_CEIL, z + 2.0
        hull = lambda a, b, x: k.prism([(-u - .006, h) for u, h in LINER] + [(x, top), (x, z)], "y", a, b, "cream")
        with k.on(tier=2, r=.003):
            for x1, x2 in ((xo - .014, xo), (xi, xi + .014)):
                k.span(x1, x2, y0 - .06, d0, z, top, "cream"); k.span(x1, x2, d1, y1 + .04, z, top, "cream"); k.span(x1, x2, d0, d1, head, top, "cream")
            hull(y1, y1 + .04, xo - .014); hull(n0 - .03, n0, nx + .03)                         # forward end, and the back of the niche
            k.span(nx, nx + .03, n0, y0, z, top, "cream"); k.span(nx, xo - .014, y0 - .06, y0, z, top, "cream")
            k.span(xi + .014, xo - .014, d1 + .020, y1 + .038, z, top, "trim")
        with k.on(tier=1, r=.003):
            for y, e in ((d0 - .02, d0), (d1, d1 + .02)): k.span(xo, xo + .008, y, e, z, head + .02, "trim"); k.span(xi - .008, xi, y, e, z, head + .02, "trim")
            k.span(xo, xo + .008, d0, d1, head, head + .02, "trim"); k.span(xi - .008, xi, d0, d1, head, head + .02, "trim"); k.span(xi, xo, d0, d1, z, z + .006, "csteel")
            k.span(xo - .020, xo + .004, y0 - .064, y0 - .040, z, top, "trim"); k.span(xo - .020, xo + .004, y1 + .020, y1 + .044, z, top, "trim")      # corners that shoulders meet
        D = self.part("Toilet door", ((xi + xo) / 2, (d0 + d1) / 2, z + 1.0), "slide", -Y, 0, -W["slide"], None, "Toilet door", "door")
        with k.on(body=D, tier=2, r=.004): k.span(xi + .024, xo - .024, d0 - .012, d1 + .012, z + .010, head + .015, "sage")
        with k.on(body=D, tier=1, r=.002):
            for x, u in ((xo - .024, Y), (xi + .024, -Y)): q = At(k, (x, (d0 + d1) / 2, z), u); e = 1 if u == Y else -1; q.slab(q.round(e * .23, 1.10, .11, .26, .03), 0, .004, "cvoid"); q.box(e * .23 - .010, e * .23 + .010, 1.0, 1.2, 0, .005, "csteel")
        with k.on(body=D, tier=1, r=.002):
            for x, u in ((xo - .024, Y), (xi + .024, -Y)):
                q = At(k, (x, (d0 + d1) / 2, z), u); self.framed(q, -.380, .380, .016, 2.008, 0, "sage", .055, .005)
                for b in (.74, 1.40): q.box(-.326, .326, b, b + .055, -.002, .005, "sage")
        w = At(k, (xo, 0, z), Y); self.framed(w, 9.672, 10.392, .100, 2.086, 0, "cream", .034, .005)          # panelling beside the door, over a kick strip
        with k.on(tier=1, r=.002):
            for b in (.70, 1.66): w.box(9.705, 10.359, b, b + .034, -.002, .005, "cream")
            w.box(9.664, 10.398, .002, .094, -.002, .006, "crubber")
        w = At(k, (0, y1 + .040, z), -X)                                          # and over the end of the worktop
        for a1, a2, b1, b2 in ((.232, .700, .100, .985), (.232, 1.300, 1.005, 1.755), (.232, 1.000, 1.775, 2.120)): self.framed(w, a1, a2, b1, b2, 0, "cream", .034, .005)
        self.block("Toilet wall aft of the door", xi, xo, y0 - .06, d0, z, top); self.block("Toilet wall ahead of the door", xi, xo, d1, y1 + .04, z, top); self.block("Toilet wall over the door", xi, xo, d0, d1, head, top)
        self.block("Toilet aft wall", nx, xi, y0 - .06, y0, z, top); self.block("Toilet forward wall", -1.25, xi, y1, y1 + .04, z, top); self.block("Toilet door leaf", xi + .024, xo - .024, d0 - .012, d1 + .012, z, head, body=D)
        self.block("Toilet niche floor", -1.25, nx, n0, y0, z - .10, z, "floor"); self.block("Toilet niche side", nx, -.500, n0, y0, z, top)
        with k.on(tier=1, r=.003): k.span(-1.245, nx, n0, 9.612, z - .02, z, "lino")
        self.sink()
        inn = At(k, (xi, d0 - .12, z), -Y); self.touchpad("Washroom lamps", inn, .15, 1.20, ["lamps toilet"])
        self.framed(At(k, (xi, 0, z), -Y), -10.392, -9.705, .040, 2.086, 0, "cream", .034, .005); self.framed(At(k, (0, y1, z), X), -.970, -.286, .040, 1.880, 0, "cream", .034, .005)       # its own walls, clear of the glass plates
        # A roller blind over the window. Its bar slides and its cloth reaches from the roller to the bar
        w, _ = self.slope(-1, 1, 9.70, 12.72)
        q0, q1 = .54, 1.14
        with k.on(group="Blind toilet", tier=1, r=.003): w.lathe((q0, 1.215, .024), (1, 0, 0), [(0, 0), (.022, 0), (.022, q1 - q0), (0, q1 - q0)], "cream", 18)
        Bl = self.part("Toilet blind", w((q0 + q1) / 2, .90, .017), "slide", w.v * -1, 0, .32, w((q0 + q1) / 2, .90, .02), "Pull the blind", "blind")
        with k.on(group="Blind toilet", body=Bl, tier=1, r=.001): w.box(q0 + .01, q1 - .01, .893, .907, .010, .024, "oak")
        C = self.body("Toilet blind cloth", w((q0 + q1) / 2, 1.20, .017), "stretch", "Cab", toward=Bl, point=tuple(w((q0 + q1) / 2, .90, .017)), role="cloth", room=self.room)
        with k.on(group="Blind toilet", body=C, tier=1, r=0): w.box(q0 + .015, q1 - .015, .90, 1.20, .0162, .0178, "linen")
        self.strip(At(k, (-.80, y1, z), X), -.24, .24, 1.935, 1.975, "Toilet", "toilet", "cabinlamp", "trim", .6, .028)

    def oval(self, c, prof, ex, ey, mat, seg=44, closed=False):
        """A turned shape pulled long. prof is (radius, height) from the outside to the inside."""
        k = self.k; n = k.seg(seg)
        k.loft([[V((c[0] + ex * p * cos(i * tau / n), c[1] + ey * p * sin(i * tau / n), c[2] + q)) for i in range(n)] for p, q in prof], mat, not closed, closed, 0)

    def stores(self):
        """The pressure niche is deep enough for one full-extension gear bin, with both rails captive in the case."""
        k = self.k
        a = At(k, (-.907, 9.690, CAB), -X)
        with k.on(tier=2, r=.003):
            a.box(-.315, .315, .006, .619, -.625, -.029, "trim")
            a.box(-.315, .315, .991, 2.060, -.625, -.029, "trim")
            a.box(-.315, .315, .619, .991, -.625, -.590, "cvoid")
            for x in (-.308, .308):
                a.box(x - .007, x + .007, .619, .991, -.590, 0, "trim")
            for x in (-.299, .299):
                a.box(x - .003, x + .003, .797, .857, -.557, -.056, "csteel", .001)
            for lo, hi in ((.006, .619), (.991, 2.060)):
                # One pressed return above and below the runners. The lower one leaves a rubber kick.
                base = .084 if lo < .1 else lo
                a.slab(a.round(0, (base + hi) / 2, .630, hi - base, .014), -.029, 0, "cream", .006)
            a.box(-.302, .302, 0, .084, -.029, -.015, "crubber")
            a.box(-.302, .302, 0, .006, -.613, -.029, "crubber")
        self.block("Gear locker base", -1.222, -.592, 9.065, 9.690, CAB + .006, CAB + .619)
        self.block("Gear locker crown", -1.222, -.592, 9.065, 9.690, CAB + .991, CAB + 2.060)

        D = self.part("Stores drawer", a(0, .805, -.285), "slide", Y, 0, .370, a(0, .893, -.010), "Open ship stores")
        self.block(D, -1.205, -.609, 9.120, 9.689, CAB + .625, CAB + .985, body=D)
        with k.on(group=D, body=D, tier=2, r=.002):
            # A through-cut finger recess with a rounded undercut lip, entirely behind the seal line.
            def loop(v, width, height, radius, depth):
                return [a(x, y, depth) for x, y in a.round(0, v, width, height, radius)]
            k.loft([loop(.805, .596, .360, .023, -.044), loop(.805, .596, .360, .023, -.001),
                    loop(.893, .312, .096, .022, -.001), loop(.893, .302, .086, .017, -.044)], "hteal", False, True)
            a.slab(a.round(0, .893, .322, .102, .020), -.049, -.044, "cvoid")
            a.slab(a.round(0, .932, .274, .036, .009), -.017, -.003, "csteel", .004)
            # Deep pressed pan. The rim, inside and floor are one continuous shell.
            def rim(width, depth, radius, height):
                return [a(x, height, c) for x, c in a.round(0, -.3095, width, depth, radius)]
            k.loft([rim(.544, .521, .025, .625), rim(.562, .521, .027, .956),
                    rim(.536, .495, .021, .956), rim(.518, .495, .019, .638)], "sage")
            a.box(-.250, .250, .638, .643, -.547, -.072, "crubber")
        with k.on(group=D, body=D, tier=1, r=.0015):
            for x in (-.285, .285): a.box(x - .010, x + .010, .801, .853, -.542, -.049, "csteel")
            for i in range(-5, 6): a.box(.044 * i - .010, .044 * i + .010, .643, .647, -.528, -.091, "crubber")

    def sink(self):
        k, z, S = self.k, CAB, SINK; (x0, x1), (y0, y1), h = S["x"], S["y"], z + S["top"]; bx, by = S["bowl"]; sx, sz = S["spout"]
        # A slab of china with the basin sunk into it. The corners need points of their own, or they are cut off
        n = k.seg(44); ang = sorted([i * tau / n for i in range(n)] + [atan2(y - by, x - bx) % tau for x in (x0, x1) for y in (y0, y1)])
        def edge(t, zz):
            d = (cos(t), sin(t)); q = min(((x1 if d[0] > 0 else x0) - bx) / d[0] if abs(d[0]) > 1e-6 else 9, ((y1 if d[1] > 0 else y0) - by) / d[1] if abs(d[1]) > 1e-6 else 9); return V((bx + d[0] * q, by + d[1] * q, zz))
        hole = lambda t, zz: V((bx + .142 * cos(t), by + .142 * 1.16 * sin(t), zz))
        with k.on(tier=2, r=.004): k.loft([[edge(t, h - .045) for t in ang], [edge(t, h) for t in ang], [hole(t, h) for t in ang], [hole(t, h - .045) for t in ang]], "china", False, True)
        with k.on(tier=2): self.oval((bx, by, h), [(.020, -.152), (.070, -.150), (.115, -.110), (.143, -.030), (.148, .001), (.147, .005), (.140, .005), (.133, -.010), (.115, -.080), (.075, -.118), (.022, -.128)], 1, 1.16, "china")
        with k.on(tier=1, r=.001): k.lathe((bx, by, h - .1285), Z, [(0, 0), (.021, 0), (.021, .003), (.012, .002), (0, .002)], "csteel", 24)
        with k.on(tier=2, r=.004):
            k.span(-1.412, x0 + .004, y0, y1, h - .045, h + .030, "cream"); lo = h - .205                       # what closes the gap to the leaning wall
            k.span(x1 - .022, x1 - .008, y0 + .006, y1, lo, h - .046, "cream"); k.span(-1.405, x1 - .022, y0 + .006, y0 + .020, lo, h - .046, "cream"); k.span(-1.405, x1 - .008, y0 + .006, y1, lo - .012, lo, "cream")
        with k.on(tier=1, r=.002):
            k.tube([(bx, by, lo - .010), (bx, by, lo - .17), (-1.43, by, lo - .21)], .019, "csteel", 12, bend=.05); k.ring((bx, by, lo - .016), Z, .030, .018, .010, "csteel", 20)
            w = x0 + .030; k.lathe((w, by, h), Z, [(0, 0), (.026, 0), (.026, .006), (.014, .012), (0, .012)], "csteel", 24); k.tube([(w, by, h + .010), (w, by, h + .175), (sx, by, h + .175), (sx, by, z + sz)], .0115, "csteel", 14, bend=.045); k.ring((sx, by, z + sz + .004), Z, .0145, .009, .012, "csteel", 20)
        self.touchpad("Water", At(k, (-.86, WC["y"][1], z), X), 0, 1.12, ["basin"])
        # The mirror stands upright before the leaning wall, and mirrors
        with k.on(tier=2, r=.004): k.span(-1.405, -1.328, 10.849, 11.210, z + 1.10, z + 1.76, "trim")
        with k.on(tier=2, r=0): k.span(-1.3285, -1.322, 10.858, 11.200, z + 1.112, z + 1.748, "mirror")
        self.block("Sink", -1.42, x1, y0, WC["y"][1], h - .22, h + .01); self.block("Mirror", -1.42, -1.322, 10.85, WC["y"][1], z + 1.05, z + 1.78)
        k.wear("touch", (x1 - .01, by, h), None, .12, .3)

    # ---------------------------------------------------------------- the rest
    def cell_small(self):
        k = self.k; self.touchpad("Cell", At(k, (WC["x"][1], WC["door"][0] - .12, CAB), Y), -.37, 1.20, ["lamps", "fan"])
