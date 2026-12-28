"""The crew's room: bunk, worktop, store and table in three and a half metres. Everything here rides on the cab's springs."""
from fitout import *


class CellRoom(Fitout):
    def cell_inside(self):
        with self.inside("Cell inside", "Cab and cell", "Cab"):
            self.cell_shell(); self.head_of_stairs(); self.galley(); self.bunk(); self.dinette(); self.cell_small()
        with self.inside("Toilet inside", "Toilet", "Cab"): self.store()

    def slope(self, s, i, y0, y1, prof=LINER):
        """Frame of one leaning wall panel. a runs from y0 to port and from y1 to starboard, so it always goes right."""
        (a, p), (b, q) = prof[i], prof[i + 1]
        return At(self.k, (s * a, y1 if s > 0 else y0, p), -Y * s, V((s * (b - a), 0, q - p))), hypot(b - a, q - p)

    def skin(self, at, us, vs, mat, skip=(), t=.012, r=.003, screws=True, gap=.0018):
        """Panels on a wall frame, their faces flush with it."""
        for i, (a, b) in enumerate(zip(us, us[1:])):
            for j, (c, d) in enumerate(zip(vs, vs[1:])):
                if (i, j) in skip: continue
                with self.k.on(tier=2, r=r): at.box(a + gap, b - gap, c + gap, d - gap, -t - .0006, 0, mat[j % len(mat)] if isinstance(mat, (list, tuple)) else mat)
                if screws and b - a > .12 and d - c > .10: at.bolts([(x, y) for x in (a + .022, b - .022) for y in (c + .022, d - .022)], 0, .0045, "csteel")

    def pane(self, at, a1, a2, b1, b2, mat="trim"):
        """Reveal and frame of a window that the shell already has."""
        with self.k.on(tier=1, r=.004):
            for q in ((a1 - .03, a1, b1 - .03, b2 + .03), (a2, a2 + .03, b1 - .03, b2 + .03), (a1, a2, b1 - .03, b1), (a1, a2, b2, b2 + .03)): at.box(*q, -.022, .008, mat)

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
            k.span(x0 - .02, x1 + .02, 7.992, 8.030, PASS["z"][1] + .13, top, "cream")
            for a, b in ((x0 - .02, x0 + .012), (x1 - .012, x1 + .02)): k.span(a, b, 7.992, 8.030, 1.56, PASS["z"][1] + .13, "trim")
            k.span(-1.205, 1.205, 7.995, 12.72, top, top + .014, "cream")
        with k.on(tier=0, r=.002):
            for y in (9.62, 10.76, 11.86): k.span(-1.20, 1.20, y - .012, y + .012, top - .006, top, "trim")
        for s in (1, -1):
            ya = 9.64 if s > 0 else 9.70
            at = lambda i: self.slope(s, i, ya, y1)
            A = lambda *ys: sorted((y1 - y if s > 0 else y - ya) for y in ys)
            low, h = at(0); self.skin(low, A(ya, 11.18, y1), [0, h], "cream", screws=False)
            w, h = at(1); b = lambda q: (q - 3.13) / (4.58 - 3.13) * h
            # Two windows a side: a small one by the table and the toilet, a larger one over bunk and sink
            wins = [(10.26, 10.82, 3.738, 4.286), (11.532, 12.379, 3.678, 4.377)]
            us = A(ya, 10.23, 10.85, 11.502, 12.409, y1); vs = [0, b(3.65), b(4.40), h]
            if s > 0: self.skin(w, us, vs, ["cream", "quilt", "cream"], {(1, 1), (3, 1)}, screws=True)
            else: self.skin(w, us, vs, "cream", {(1, 1), (3, 1)})
            for a1, a2, z1, z2 in wins: q = A(a1, a2); self.pane(w, q[0], q[1], b(z1), b(z2))
            with k.on(tier=1, r=.002):                                        # fillers above and below the small window
                q = A(10.23, 10.85); w.box(q[0], q[1], b(3.65), b(3.708), -.012, 0, "cream"); w.box(q[0], q[1], b(4.316), b(4.40), -.012, 0, "cream")
            up, h = at(2); self.skin(up, A(ya, 11.18, y1), [0, h], "cream", screws=False)
        # Light: two long strips on their own switch, dim ones for the night
        up = At(k, (0, 0, top), Y, X)
        for y, n in ((10.30, "aft"), (12.18, "fore")): self.strip(up, y - .42, y + .42, -.045 + .30, .045 + .30, f"Cell overhead {n}", "cell", "cabinlamp", "trim", .9, .018)
        for y in (11.10, 12.40): self.strip(At(k, (.608, y, z + .030), -Y), -.05, .05, -.008, .008, "Night", "night", "glow", "trim", .04, .008)
        self.rail(At(k, (0, 0, top), Y, X), [(9.85, -.24, 0), (9.85, -.24, .065), (12.55, -.24, .065), (12.55, -.24, 0)], .012, "csteel")

    def head_of_stairs(self):
        """Stores and the air plant fill the sides of the well. Doors open over the steps."""
        k, z = self.k, CAB; S = STEPS
        port, star = At(k, (-.500, 8.045, z), Y), At(k, (.630, 9.605, z), -Y); L = 1.56
        for at, n in ((port, "Plant"), (star, "Wardrobe")):
            x = at.o.x; x2 = x + (.012 if x > 0 else -.012)
            with k.on(tier=2, r=.003): k.prism([(8.045, 1.57), (8.60, 1.57), (9.605, 2.24), (9.605, z + .085), (8.045, z + .085)], "x", x, x2, "trim"); at.box(0, L, 2.09, 2.1510, -.10, 0, "cream")
            with k.on(tier=1, r=.003): at.box(-.004, .012, .085, 2.09, -.55, 0, "cream"); at.box(L - .012, L + .004, .085, 2.09, -.55, 0, "cream")
        self.block("Plant and stores port", -1.25, -.500, 8.03, 9.70, 1.56, 4.80); self.block("Wardrobe starboard", .630, 1.25, 8.03, 9.66, 1.56, 4.80)
        port.box(.012, .40, .085, 2.09, -.012, 0, "cream", .003)
        self.chest("Air plant", port, .41, 1.54, .09, 2.085, .55, "cream", [(1, [(.35, "blank"), (1.5, "blank")]), (1, [(.35, "blank"), (1.5, "blank")])], t=.014)
        self.chest("Wardrobe", star, .015, 1.54, .09, 2.085, .55, "sage", [(1, [(.32, "drawer"), (.32, "drawer"), (1.3, "doorL")]), (1, [(.32, "drawer"), (.32, "drawer"), (1.3, "doorL")])], t=.014)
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
        self.control("Galley lamp", up(.05, .01, .01), "Galley lamp", "switch")

    # ---------------------------------------------------------------- bunk
    def bunk(self):
        k, z, B = self.k, CAB, BUNK; (y0, y1), x, h = B["y"], B["x"], B["top"]; L = y1 - y0
        at = At(k, (x, y1, z), -Y)
        self.chest("Bunk", at, .004, L - .004, .06, .395, .62, "sage", [(1, [(1, "drawer")])] * 3, pull="csteel")
        with k.on(tier=1, r=.003): at.box(.004, L - .004, 0, .06, -.60, -.05, "trim")
        with k.on(tier=2, r=.006): at.box(0, L, .398, .420, -.83, .006, "oak"); at.box(0, L, .420, .500, -.022, .006, "oak")       # lee board
        with k.on(tier=2, r=.008): k.prism([(x - .010, z), (1.245, z), (1.415, z + .47), (1.400, z + .98), (x + .05, z + .98), (x - .010, z + .90)], "y", y0 - .030, y0 - .006, "sage"); k.span(x + .045, 1.400, y0 - .036, y0, z + .978, z + .998, "oak")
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
        self.reading_lamp(self.slope(1, 1, 9.64, 12.72)[0], .17, .62)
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
        with k.on(body=N): k.disc(c + dd * .040, dd, .027, "cabinlamp", 20)
        self.lamps.append(dict(kind="room", p=tuple(c + dd * .045), d=tuple(dd), radius=.027, finish="cabinlamp", power=.25, cone=90, label="Reading lamp", body=N, room=self.room, circuit="bunk", u=(0, 1, 0), w=.05, h=.05))

    # ---------------------------------------------------------------- table
    def dinette(self):
        """Room for two: one on the bench, one on the end of the bunk. The leaf hangs down when nobody eats."""
        k, z, T = self.k, CAB, TABLE; (x0, x1), (y0, y1), h = T["x"], T["y"], T["top"]
        with k.on(tier=2, r=.004): k.prism([(.630, z), (1.250, z), (1.412, 3.13), (1.338, 4.58), (1.212, CREW_CEIL), (.630, CREW_CEIL)], "y", 9.628, 9.645, "cream")
        at = At(k, (1.25, 10.02, z), -X)                                          # bench, facing forward. a runs to port
        with k.on(tier=2, r=.004): at.box(.010, .610, 0, .37, -.37, -.352, "sage"); at.box(.010, .026, 0, .37, -.352, -.02, "sage"); at.box(.594, .610, 0, .37, -.352, -.02, "sage")
        self.front("Bench front", at, .013, .607, .062, .365, .33, "drop", "sage", "csteel", "trim", .016)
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
        wall = At(k, (.92, 9.645, z), -X); self.strip(wall, -.31, -.01, 1.66, 1.71, "Table", "cell", "cabinlamp", "trim", .4, .030)
        self.control("Table lamp", wall(-.16, 1.62, .03), "Table lamp", "switch")

    # ---------------------------------------------------------------- store
    def store(self):
        """A small room behind a sliding door, with lockers at both ends and a lamp."""
        k, z, W = self.k, CAB, WC; (xi, xo), (y0, y1), (d0, d1) = W["x"], W["y"], W["door"]; top, head = CREW_CEIL, z + 2.0
        with k.on(tier=2, r=.003):
            for x1, x2, m in ((xo - .014, xo, "cream"), (xi, xi + .014, "cream")):
                k.span(x1, x2, y0 - .06, d0, z, top, m); k.span(x1, x2, d1, y1 + .04, z, top, m); k.span(x1, x2, d0, d1, head, top, m)
            k.span(xi + .014, xo - .014, y0 - .060, y0 - .055, z, top, "trim")
            for a, b in ((y0 - .06, y0), (y1, y1 + .04)): k.prism([(-1.250, z), (xi + .014 if a < y0 else xo - .014, z), (xi + .014 if a < y0 else xo - .014, top), (-1.212, top), (-1.338, 4.58), (-1.412, 3.13)][::-1], "y", a, b, "cream")
            k.span(xi + .014, xo - .014, d1 + .020, y1 + .038, z, top, "trim")
        with k.on(tier=1, r=.003):
            for y, e in ((d0 - .02, d0), (d1, d1 + .02)): k.span(xo, xo + .008, y, e, z, head + .02, "trim"); k.span(xi - .008, xi, y, e, z, head + .02, "trim")
            k.span(xo, xo + .008, d0, d1, head, head + .02, "trim"); k.span(xi - .008, xi, d0, d1, head, head + .02, "trim"); k.span(xi, xo, d0, d1, z, z + .006, "csteel")
        D = self.part("Toilet door", ((xi + xo) / 2, (d0 + d1) / 2, z + 1.0), "slide", -Y, 0, -W["slide"], None, "Toilet door", "door")
        with k.on(body=D, tier=2, r=.004): k.span(xi + .027, xo - .027, d0 - .012, d1 + .012, z + .010, head + .015, "sage")
        with k.on(body=D, tier=1, r=.002):
            for x, u in ((xo - .027, Y), (xi + .027, -Y)): q = At(k, (x, (d0 + d1) / 2, z), u); s = 1 if u == Y else -1; q.slab(q.round(s * .23, 1.10, .11, .26, .03), 0, .004, "cvoid"); q.box(s * .23 - .010, s * .23 + .010, 1.0, 1.2, 0, .005, "csteel")
        out, inn = At(k, (xo, d1 + .057, z), Y), At(k, (xi, d1 + .057, z), -Y)
        for q, n in ((out, "outside"), (inn, "inside")): self.plate(q, 0, 1.40, .056, .090, 0, "panel", .006, .006, False); self.toggle(q, 0, 1.40, "Toilet lamp, " + n, "Store lamp", .006, "csteel", 1.2)
        self.block("Toilet wall aft of the door", xi, xo, y0 - .06, d0, z, top); self.block("Toilet wall ahead of the door", xi, xo, d1, y1 + .04, z, top); self.block("Toilet wall over the door", xi, xo, d0, d1, head, top)
        self.block("Toilet aft wall", -1.25, xi, y0 - .06, y0, z, top); self.block("Toilet forward wall", -1.25, xi, y1, y1 + .04, z, top); self.block("Toilet door leaf", xi + .027, xo - .027, d0 - .012, d1 + .012, z, head, body=D)
        with k.on(tier=1, r=.003): k.span(-1.245, xi, y0, y1, z, z + .006, "lino")
        # Lockers from floor to ceiling against the aft wall, a low one against the forward wall
        a = At(k, (-.915, y0 + .30, z), -X)
        with k.on(tier=2, r=.003): a.box(-.32, .33, 0, .06, -.29, -.02, "trim"); a.box(-.32, .33, 2.02, top - z, -.30, 0, "cream")
        self.chest("Store locker", a, -.32, .33, .06, 2.02, .29, "sage", [(1, [(.62, "doorL"), (1.3, "doorL")])], t=.014)
        self.block("Store locker", -1.25, xi, y0, y0 + .30, z, top)
        f = At(k, (-.915, y1 - .18, z), X)
        with k.on(tier=2, r=.003): f.box(-.33, .32, 0, .06, -.17, -.02, "trim"); f.box(-.33, .32, .92, .95, -.175, .008, "oak")
        self.chest("Store chest", f, -.33, .32, .06, .92, .17, "sage", [(1, [(1, "doorR")])], t=.014)
        self.block("Store chest", -1.25, xi, y1 - .18, y1, z, z + .95)
        # A roller blind over the window. Its bar slides and its cloth reaches from the roller to the bar
        w, _ = self.slope(-1, 1, 9.70, 12.72)
        q0, q1 = .54, 1.14
        with k.on(group="Blind toilet", tier=1, r=.003): w.lathe((q0, 1.215, .024), (1, 0, 0), [(0, 0), (.022, 0), (.022, q1 - q0), (0, q1 - q0)], "cream", 18)
        Bl = self.part("Toilet blind", w((q0 + q1) / 2, .90, .017), "slide", w.v * -1, 0, .32, w((q0 + q1) / 2, .90, .02), "Pull the blind", "blind")
        with k.on(group="Blind toilet", body=Bl, tier=1, r=.001): w.box(q0 + .01, q1 - .01, .893, .907, .010, .024, "oak")
        C = self.body("Toilet blind cloth", w((q0 + q1) / 2, 1.20, .017), "stretch", "Cab", toward=Bl, point=tuple(w((q0 + q1) / 2, .90, .017)), role="cloth", room=self.room)
        with k.on(group="Blind toilet", body=C, tier=1, r=0): w.box(q0 + .015, q1 - .015, .90, 1.20, .0162, .0178, "linen")
        self.strip(At(k, (-.915, y1, z), X), -.20, .20, 1.935, 1.975, "Toilet", "toilet", "cabinlamp", "trim", .5, .028)

    # ---------------------------------------------------------------- the rest
    def cell_small(self):
        k, z = self.k, CAB; out = At(k, (WC["x"][1], 9.84, z), Y)
        self.plate(out, 0, 1.26, .20, .10, 0, "panel", .010)
        for i, t in enumerate(("Cell lamps", "Night lamps", "Fan")): self.toggle(out, -.06 + .06 * i, 1.268, t + " switch", t, .010, "csteel", 1.2)
