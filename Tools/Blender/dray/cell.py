"""The crew's room: bunk, galley, toilet and table in three and a half metres. Everything here rides on the cab's springs."""
from fitout import *


class CellRoom(Fitout):
    def cell_inside(self):
        with self.inside("Cell inside", "Cab and cell", "Cab"):
            self.cell_shell(); self.head_of_stairs(); self.galley(); self.bunk(); self.dinette(); self.cell_small()
        with self.inside("Toilet inside", "Toilet", "Cab"): self.toilet()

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
        # Escape hatch in the roof: ring, wheel, and a strap to pull
        with k.on(tier=1, r=.003):
            k.lathe((0, 11.30, top), -Z, [(.34, -.002), (.405, -.002), (.405, .016), (.34, .012)], "trim", 40, True); k.lathe((0, 11.30, top - .001), -Z, [(0, 0), (.338, 0), (.330, .006), (0, .006)], "cream", 40)
            k.torus((0, 11.30, top - .050), Z, .115, .010, "chand", 30, 8); k.cyl((0, 11.30, top), (0, 11.30, top - .055), .018, "csteel", 14)
            for i in range(3): q = i * tau / 3; k.cyl((0, 11.30, top - .050), (.112 * cos(q), 11.30 + .112 * sin(q), top - .050), .007, "chand", 8)
        with k.on(tier=0): k.text("ESCAPE HATCH", (0, 11.085, top - .0065), X, -Y, .026, "cink", .001)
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
        self.chest("Wardrobe", star, .015, 1.54, .09, 2.085, .55, "sage", [(1, [(.32, "drawer", "Boots"), (.32, "drawer", "Tools"), (1.3, "doorL", "Clothes")]), (1, [(.32, "drawer", "Laundry"), (.32, "drawer", "Papers"), (1.3, "doorL", "Stores")])], t=.014)
        with k.on(tier=0, r=.001):                                               # slots so the plant can breathe
            for a in (.555, 1.120):
                for i in range(11): port.box(a, a + .27, 1.40 + .030 * i, 1.412 + .030 * i, -.0005, .001, "cvoid", 0)
            port.text("AIR", .69, 1.80, .040, "cink"); port.text("WATER", 1.255, 1.80, .040, "cink")
        self.dial(port, .69, 1.24, .040, "O2", "Oxygen", .7); self.dial(port, 1.255, 1.24, .040, "WATER", "Water tank", .45)
        # One rail follows the steps to port. The other side has doors
        h = lambda y: DECK + S["rise"] + (y - S["y"]) * S["rise"] / S["run"] + .88 - z
        self.rail(port, [(.06, h(8.105), 0), (.06, h(8.105), .058), (1.42, h(9.465), .058), (1.42, h(9.465), 0)])
        self.gate_panel(port, .20, 1.22, "Cell door, crew side", "CELL DOOR")
        lamp = At(k, (.065, 8.75, CREW_CEIL), Y, X); self.strip(lamp, -.30, .30, -.04, .04, "Stairs", "cell", "cabinlamp", "trim", .7, .018)

    # ---------------------------------------------------------------- galley
    def galley(self):
        k, z, G = self.k, CAB, GALLEY; y0, y1 = G["y"]; h, L = G["top"], y1 - y0
        at = At(k, (G["x"], y0, z), Y)                                            # a runs forward, c points into the room
        self.chest("Galley", at, .004, L, .09, h - .036, .53, "sage", [(1, [(1, "doorR", "Cold")]), (1, [(1.2, "drawer", "Pans"), (.9, "drawer", "Dry food"), (.6, "drawer", "Cutlery")]), (1, [(.8, "drawer", "Waste"), (1.4, "drop", "Oven")])], top=False)
        with k.on(tier=1, r=.003): at.box(.004, L, 0, .09, -.50, -.05, "trim")
        self.block("Galley", -1.42, G["x"] + .02, y0 - .02, y1 + .02, z, z + h)
        # Worktop of oiled ash round a steel sink, with a low rail so nothing slides off in a turn
        a1, a2, c1, c2 = .07, .45, -.50, -.13; t0, t1 = h - .034, h
        with k.on(tier=2, r=.004):
            for q in ((0, a1, -.675, .018), (a2, L, -.675, .018), (a1, a2, -.675, c1), (a1, a2, c2, .018)): at.box(q[0], q[1], t0, t1, q[2], q[3], "oak")
        with k.on(tier=1, r=.003):
            for q in ((a1 - .012, a1, c1 - .012, c2 + .012), (a2, a2 + .012, c1 - .012, c2 + .012), (a1, a2, c1 - .012, c1), (a1, a2, c2, c2 + .012)): at.box(q[0], q[1], t1 - .006, t1 + .003, q[2], q[3], "csteel")
            for q in ((a1, a1 + .004, c1, c2), (a2 - .004, a2, c1, c2), (a1, a2, c1, c1 + .004), (a1, a2, c2 - .004, c2)): at.box(q[0], q[1], h - .19, h - .002, q[2], q[3], "csteel", 0)
            at.box(a1, a2, h - .194, h - .19, c1, c2, "csteel", 0); at.lathe(((a1 + a2) / 2, h - .1898, (c1 + c2) / 2), (0, 1, 0), [(0, 0), (.026, 0), (.030, .002), (.024, .003), (0, .001)], "csteel", 20)
            at.tube([(.02, h, -.005), (.02, h + .035, -.005), (L - .02, h + .035, -.005), (L - .02, h, -.005)], .0055, "csteel", 8, .02)
        self.tap(at, (a1 + a2) / 2, h, -.575, .17, "Galley tap")
        with k.on(tier=2, r=.002): at.box(0, L, h, h + .085, -.680, -.668, "csteel")
        # Hob, kettle, and what stands by the window
        with k.on(tier=1, r=.003):
            at.box(1.02, 1.42, h, h + .006, -.52, -.12, "screen")
            for a, c, r in ((1.13, -.32, .080), (1.32, -.32, .062)): at.lathe((a, h + .006, c), (0, 1, 0), [(r - .004, 0), (r, 0), (r, .0006), (r - .004, .0006)], "csteel", 32, True, 0)
        for i in range(2): self.knob(At(k, at(1.13 + .19 * i, h + .006, -.155), Y, -X), 0, 0, .014, f"Hob {i + 1}", f"Hob plate {i + 1}")
        K = self.part("Kettle", at(1.13, h + .007, -.32), "slide", Z, 0, .20, at(1.13, h + .215, -.32), "Take the kettle", "tool")
        with k.on(body=K, tier=1, r=.003):
            at.lathe((1.13, h + .007, -.32), (0, 1, 0), [(0, 0), (.078, 0), (.084, .012), (.076, .085), (.050, .125), (.046, .130), (0, .134)], "chand", 32); at.lathe((1.13, h + .141, -.32), (0, 1, 0), [(0, 0), (.010, 0), (.012, .014), (0, .020)], "crubber", 14)
            at.tube([(1.20, h + .075, -.32), (1.235, h + .115, -.32), (1.245, h + .135, -.32)], [.014, .010, .008], "chand", 10, None, 3); at.tube([(1.075, h + .11, -.32), (1.075, h + .19, -.32), (1.13, h + .215, -.32), (1.185, h + .19, -.32), (1.185, h + .11, -.32)], .0065, "crubber", 8)
        with k.on(tier=0):
            for i, (m, r, q) in enumerate((("sage", .034, .10), ("cream", .034, .12), ("sage", .030, .09), ("chand", .030, .11))): at.lathe((.66 + .078 * i, h, -.625), (0, 1, 0), [(0, 0), (r, 0), (r, q), (r * .9, q + .004), (r * .9, q + .022), (0, q + .022)], m, 20)
        self.mug(at(.62, h, -.24), "china", turn=1.0)
        self.herb(at(1.33, h, -.54))
        # Lockers over the window, a lamp and two mugs under them
        up = At(k, (-1.020, y0, 4.425), Y); self.chest("Galley locker", up, .004, L, 0, .350, .19, "sage", [(1, [(1, "flap", "Plates")]), (1, [(1, "flap", "Tea")]), (1, [(1, "flap", "Food")])], inner="cream")
        with k.on(tier=1, r=.002): up.box(.004, L, .349, .3755, -.19, -.03, "trim")
        self.block("Galley lockers", -1.35, -1.02, y0, y1, 4.42, 4.80)
        d = At(k, (-1.09, y0, 4.424), Y, X); self.strip(d, .10, 1.40, -.02, .02, "Galley", "galley", "cabinlamp", "trim", .8, .012)
        for i, m in enumerate(("china", "chand")):
            p = V((-1.045, y0 + .52 + .20 * i, 4.300))
            with k.on(tier=0): k.tube([p + V((0, .047, .128)), p + V((0, .047, .082)), p + V((0, .058, .070)), p + V((0, .066, .082))], .0028, "csteel", 6)
            self.mug(p, m, turn=pi / 2)
        with k.on(tier=0): k.soft(at(.84, h + .013, -.20), (.17, .22, .026), "linen", .012, Matrix.Rotation(.12, 3, "Z"), 4)                     # tea towel
        self.control("Galley lamp", up(.05, .01, .01), "Galley lamp", "switch")

    def tap(self, at, a, b, c, reach, name):
        """A mixer with one lever. The spout swings out of the way."""
        k = self.k
        with k.on(tier=1, r=.002): at.lathe((a, b, c), (0, 1, 0), [(0, 0), (.026, 0), (.026, .006), (.017, .012), (.017, .070), (0, .070)], "csteel", 22)
        S = self.part(name + " spout", at(a, b + .071, c), "hinge", at.v, -70, 70, at(a, b + .20, c + reach * .8), "Swing the spout", "tap")
        with k.on(body=S, tier=1, r=.002): at.lathe((a, b + .071, c), (0, 1, 0), [(0, 0), (.0165, 0), (.0165, .016), (.011, .022), (0, .022)], "csteel", 20); at.tube([(a, b + .088, c), (a, b + .20, c), (a, b + .215, c + reach), (a, b + .165, c + reach)], .0095, "csteel", 12, .045)
        V_ = self.part(name, at(a + .017, b + .045, c), "hinge", at.n * 1, 0, 40, at(a + .075, b + .062, c), "Water", "tap")
        with k.on(body=V_, tier=1, r=.002): at.cyl((a + .018, b + .045, c), (a + .032, b + .045, c), .011, "csteel", 14); at.tube([(a + .030, b + .045, c), (a + .050, b + .050, c), (a + .085, b + .066, c)], .0048, "csteel", 8)

    def herb(self, p):
        """Something green that grows toward the window."""
        k, r = self.k, random.Random(4); p = V(p)
        with k.on(tier=0, r=.002): k.lathe(p, Z, [(0, 0), (.036, 0), (.046, .075), (.050, .075), (.050, .090), (.044, .090), (.042, .072), (0, .072)], "chand", 24)
        with k.on(tier=0):
            for i in range(34):
                q = r.uniform(0, tau); l = r.uniform(.06, .15); o = p + V((r.uniform(-.025, .025), r.uniform(-.025, .025), .07)); d = V((cos(q) * .45 - .25, sin(q) * .5, 1)).normalized(); e = o + d * l
                k.tube([o, lerp(o, e, .6) + V((0, 0, .006)), e], .0011, "drape", 4, 2)
                for j in (.45, .75, 1.0):
                    c = lerp(o, e, j); w = V((cos(q * 3 + j * 9), sin(q * 3 + j * 9), .35)).normalized(); s = w.cross(Z).normalized(); m = .017 * (1.2 - .4 * j)
                    k.poly([c, c + w * m + s * m * .55, c + w * m * 2.1, c + w * m - s * m * .55], "drape"); k.poly([c, c + w * m - s * m * .55, c + w * m * 2.1, c + w * m + s * m * .55], "drape")

    # ---------------------------------------------------------------- bunk
    def bunk(self):
        k, z, B, top_ = self.k, CAB, BUNK, CREW_CEIL; (y0, y1), x, h = B["y"], B["x"], B["top"]; L = y1 - y0
        at = At(k, (x, y1, z), -Y)
        self.chest("Bunk", at, .004, L - .004, .06, .395, .62, "sage", [(1, [(1, "drawer", "Linen")]), (1, [(1, "drawer", "Books")]), (1, [(1, "drawer", "Clothes")])], pull="csteel")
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
        # Shelf with a bar, books and the things nobody else needs
        w, H = self.slope(1, 1, 9.64, 12.72)
        A = lambda y: 12.72 - y
        with k.on(tier=1, r=.003): w.box(A(11.48), A(10.80), .425, .443, 0, .115, "oak"); w.tube([(A(11.47), .49, .002), (A(11.47), .49, .108), (A(10.81), .49, .108), (A(10.81), .49, .002)], .004, "csteel", 8, .012)
        for i, (b, t, m) in enumerate(((.165, .028, "chand"), (.150, .020, "sage"), (.175, .034, "panel"), (.140, .022, "hide"), (.160, .026, "sage"), (.155, .018, "cream"))):
            a = A(11.46) + sum((.030, .022, .036, .024, .028, .020)[:i]) + .004
            with k.on(tier=0, r=.0015): w.box(a, a + t, .444, .444 + b, .010, .100, m); w.box(a + .002, a + t - .002, .447, .441 + b, .008, .096, "paper", 0)
        with k.on(tier=0, r=.002):
            f = w.turned(A(10.96), .444, .045, "u", -8); f.box(-.055, .055, 0, .145, -.006, .006, "oak", .003); f.rect(0, .0725, .088, .120, "paper", .0068); f.rect(0, .100, .076, .052, "drape", .0074); f.rect(0, .052, .076, .030, "hide", .0074)
        with k.on(tier=1, r=.002): w.box(A(11.45), A(10.90), .60, 1.08, 0, .010, "hide")                                                     # cork panel and three cards
        with k.on(tier=0):
            for a, b, ww, hh, m, q in ((11.32, .92, .15, .10, "drape", 4), (11.12, .80, .10, .14, "hide", -6), (11.30, .72, .12, .085, "sage", -3)):
                c = w.turned(A(a), b, .0105, "n", q); c.rect(0, 0, ww, hh, "paper", .0008); c.rect(0, hh * .12, ww - .016, hh * .55, m, .0014); c.rect(0, hh * .26, ww - .016, hh * .22, "linen", .0018); c.lathe((0, hh / 2 - .010, .001), (0, 0, 1), [(0, 0), (.004, 0), (.003, .006), (0, .007)], "chand", 10)
        self.reading_lamp(w, A(12.55), .62)
        up = At(k, (1.020, y1, 4.425), -Y); self.chest("Bunk locker", up, .004, L - .004, 0, .350, .19, "sage", [(1, [(1, "flap", "Personal")]), (1, [(1, "flap", "Medical")]), (1, [(1, "flap", "Spare")])], inner="cream")
        with k.on(tier=1, r=.002): up.box(.004, L - .004, .349, .3755, -.19, -.03, "trim")
        self.block("Bunk lockers", 1.02, 1.35, y0, y1, 4.42, 4.80)
        for a in (.3, 1.0, 1.7): k.wear("touch", at(a, .22, 0), None, .20, .5)
        k.wear("touch", at(.2, .46, .006), at(L - .2, .46, .006), .09, .9)
        # A curtain on a rail in front of the lee board, drawn back to both ends of the bed. It hangs beside the mattress and never on it
        cx, cz = .505, 4.700
        with k.on(tier=1): k.tube([(cx, y0 - .03, cz), (cx, y1 + .005, cz)], .008, "csteel", 10, 1)
        with k.on(tier=1, r=.002):
            for y in (y0 + .26, (y0 + y1) / 2, y1 - .24): k.box((cx, y, (cz + top_) / 2), (.014, .014, top_ - cz + .002), "csteel"); k.box((cx, y, top_ - .003), (.050, .036, .008), "csteel")
        for a, b in ((y0 - .02, y0 + .20), (y1 - .19, y1)):
            with k.on(tier=1): k.sheet(lambda u, v: V((cx + .026 * sin(u * 34) * (.75 + .25 * v) + .006 * sin(v * 5 + u * 20), a + (b - a) * (u * (1 - .10 * sin(pi * v)) + .05 * sin(pi * v)), 4.692 - v * 1.46)), 60, 12, "drape", .002)
            with k.on(tier=0):
                for i in range(6): k.torus((cx, a + (b - a) * (i + .5) / 6, 4.696), Y, .013, .0022, "csteel", 14, 6)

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
        self.front("Bench front", at, .013, .607, .062, .365, .33, "drop", "Pots", "sage", "csteel", "trim", .016)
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
        self.mug((x1 + .095, y0 + .10, z + h), "china", turn=3.6); self.book((x1 + .10, y0 + .34, z + h), (.145, .205, .018), "panel", .06); self.book((x1 + .10, y0 + .33, z + h + .018), (.12, .17, .014), "chand", -.10)
        with k.on(tier=0, r=.001): k.cyl((x1 + .045, y0 + .28, z + h + .0365), (x1 + .075, y0 + .40, z + h + .0365), .0042, "chand", 8)
        self.block("Table", x0, x1 + .006, y0, y1, z + h - .04, z + h, body=L); self.block("Table shelf", x1 + .01, 1.40, y0, y1, z + h - .04, z + h)
        wall = At(k, (.92, 9.645, z), -X); self.strip(wall, -.31, -.01, 1.66, 1.71, "Table", "cell", "cabinlamp", "trim", .4, .030)
        self.control("Table lamp", wall(-.16, 1.62, .03), "Table lamp", "switch")
        with k.on(tier=0, r=.002): wall.tube([(.13, 1.60, 0), (.13, 1.585, .035), (.13, 1.62, .045)], .005, "csteel", 8, None, 3)
        self.jacket(wall, .13, 1.60)

    def jacket(self, w, a, b):
        """A work jacket on its hook: shoulders that slope, two sleeves that hang, a collar turned down and one pocket full of something."""
        k = self.k; c = .050
        half = lambda v: .050 + .100 * (v / .14) ** .7 if v < .14 else .150 + .014 * v - .006 * sin(5 * v)
        def body(u, v, s):                                                      # front and back, u from -1 to 1 across
            h = half(v); z = b - .010 - .51 * v; fold = .010 * sin(9 * u + 3 * v) * min(1, 3 * v) + .006 * sin(21 * u - 4 * v) * v
            return w(a + h * u, z - .030 * abs(u) * max(0, 1 - v * 7), c + s * (.012 + .040 * (1 - u * u) ** .5 * min(1, .3 + 3 * v)) + fold)
        with k.on(tier=1):
            k.sheet(lambda u, v: body(2 * u - 1, v, 1), 26, 20, "drape", .003); k.sheet(lambda u, v: body(2 * u - 1, v, -.7), 14, 10, "drape", .003)
            for s in (-1, 1): k.tube([w(a + s * .080, b - .058, c), w(a + s * .130, b - .078, c), w(a + s * .172, b - .130, c + .004), w(a + s * .192, b - .25, c + .010), w(a + s * .190, b - .37, c + .022), w(a + s * .180, b - .480, c + .018)], [.024, .036, .043, .043, .039, .033], "drape", 12, 5)
        with k.on(tier=0):
            for s in (-1, 1):
                k.tube([w(a + s * .181, b - .460, c + .018), w(a + s * .179, b - .500, c + .018)], .0355, "drape", 12, 1)
                k.sheet(lambda u, v, s=s: w(a + s * (.010 + .078 * u + .020 * v), b - .012 - .055 * v - .030 * u, c + .034 + .020 * sin(pi * u) * .6 - .008 * v), 6, 4, "belt", .004)
                k.soft(w(a + s * .078, b - .37, c + .056), (.098, .110, .024 if s > 0 else .040), "drape", .012, w.R)
            k.tube([w(a, b - .06, c + .056), w(a + .003, b - .35, c + .060), w(a - .002, b - .505, c + .058)], .0035, "csteel", 6, 6)
            k.tube([w(a - .02, b + .004, c - .010), w(a, b + .022, c - .006), w(a + .02, b + .004, c - .010)], .003, "belt", 6, 4)

    # ---------------------------------------------------------------- toilet
    def toilet(self):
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
        for q, n in ((out, "outside"), (inn, "inside")): self.plate(q, 0, 1.15, .072, .16, 0, "panel", .010, .008, False); self.button(q, 0, 1.18, .013, "chand", "Toilet door, " + n, "Toilet door", .010); self.control("Toilet lamp, " + n, q(0, 1.10, .015), "Toilet lamp", "switch")
        self.block("Toilet wall aft of the door", xi, xo, y0 - .06, d0, z, top); self.block("Toilet wall ahead of the door", xi, xo, d1, y1 + .04, z, top); self.block("Toilet wall over the door", xi, xo, d0, d1, head, top)
        self.block("Toilet aft wall", -1.25, xi, y0 - .06, y0, z, top); self.block("Toilet forward wall", -1.25, xi, y1, y1 + .04, z, top); self.block("Toilet door leaf", xi + .027, xo - .027, d0 - .012, d1 + .012, z, head, body=D)
        # Floor tray with a drain
        with k.on(tier=1, r=.003): k.span(-1.245, xi, y0, y1, z, z + .006, "lino")
        with k.on(tier=0, r=.0015):
            for i in range(9): k.span(-1.15 + .06 * i, -1.135 + .06 * i, 10.42, 11.04, z + .006, z + .010, "crubber")
            k.lathe((-.90, 10.73, z + .006), Z, [(0, 0), (.045, 0), (.045, .005), (0, .005)], "csteel", 24)
        # Bowl on the aft wall. It seals with a lid, because the ship does not always sit still
        a = At(k, (-.915, y0, z), -X)
        with k.on(tier=2, r=.010): a.box(-.27, .27, 0, .92, 0, .10, "cream"); a.box(-.29, .29, .92, .945, 0, .115, "oak")
        with k.on(tier=1, r=.004):
            a.lathe((0, 0, .335), (0, 1, 0), [(0, 0), (.13, 0), (.125, .06), (.155, .25), (.190, .375), (.190, .400), (.140, .400), (.110, .300), (0, .250)], "china", 36); a.soft(-.15, .15, 0, .36, .098, .30, "china", .05)
            a.lathe((0, .401, .335), (0, 1, 0), [(.125, 0), (.198, 0), (.198, .018), (.130, .022)], "cream", 36, True)
        Lid = self.part("Toilet lid", a(0, .424, .145), "hinge", X, 0, 88, a(0, .445, .52), "Lift the lid", "lid")
        with k.on(body=Lid, tier=1, r=.004): a.lathe((0, .4245, .335), (0, 1, 0), [(0, 0), (.198, 0), (.196, .012), (.17, .022), (0, .026)], "cream", 36); a.box(-.08, .08, .4245, .442, .128, .17, "csteel")
        self.button(a, .15, .86, .018, "csteel", "Flush", "Flush", .10)
        self.block("Toilet bowl", -1.12, -.71, y0, 10.24, z, z + .45)
        w, H = self.slope(-1, 1, 9.70, 12.72)
        with k.on(tier=0, r=.002): w.box(.40, .54, .10, .115, 0, .10, "csteel"); w.lathe((.405, .055, .055), (1, 0, 0), [(.018, 0), (.050, 0), (.050, .11), (.018, .11)], "paper", 26, True); w.cyl((.39, .055, .055), (.55, .055, .055), .006, "csteel", 8); w.box(.385, .393, .045, .115, 0, .065, "csteel"); w.box(.547, .555, .045, .115, 0, .065, "csteel")
        # Basin folds out of the forward wall under a mirror
        f = At(k, (-.94, y1, z), X)
        with k.on(tier=1, r=.004): f.box(-.21, .21, .74, 1.22, 0, .018, "csteel")
        B = self.part("Basin", f(0, .80, .025), "hinge", f.u, 0, 82, f(0, 1.125, .11), "Fold out the basin", "basin")
        with k.on(body=B, tier=1, r=.005):
            for q in ((-.19, -.178, .79, 1.13, .022, .105), (.178, .19, .79, 1.13, .022, .105), (-.178, .178, .79, .802, .022, .105), (-.178, .178, 1.118, 1.13, .022, .105), (-.178, .178, .802, 1.118, .093, .105)): f.box(*q, "china")
            f.box(-.05, .05, 1.13, 1.142, .06, .10, "csteel")
        with k.on(tier=1, r=.002): f.lathe((0, 1.185, .018), (0, 0, 1), [(0, 0), (.020, 0), (.020, .008), (.012, .012), (0, .012)], "csteel", 20); f.tube([(0, 1.185, .026), (0, 1.185, .105), (0, 1.165, .118)], .009, "csteel", 10, .02)
        self.button(f, .10, 1.185, .013, "csteel", "Basin tap", "Water", .018); self.block("Basin folded", -1.15, -.73, y1 - .11, y1, z + .74, z + 1.22)
        with k.on(tier=1, r=.004): f.box(-.22, .22, 1.34, 1.99, 0, .013, "trim")
        self.chest("Mirror", At(k, f(0, 0, .105), X), -.22, .22, 1.34, 1.90, .100, "cream", [(1, [(1, "doorR", "")])], t=.012)
        with k.on(body="Mirror 1", tier=1, r=0): f.box(-.140, .205, 1.36, 1.88, .1052, .1075, "mirror")
        self.strip(At(k, f(0, 0, .012), X), -.20, .20, 1.935, 1.975, "Toilet", "toilet", "cabinlamp", "trim", .5, .028)
        # Shower on a hose, a rail to hold, a towel, a blind over the glass
        with k.on(tier=1, r=.002):
            w.cyl((1.27, .16, .035), (1.27, 1.18, .035), .009, "csteel", 12)
            for b in (.18, 1.16): w.box(1.258, 1.282, b - .012, b + .012, 0, .035, "csteel")
        S = self.part("Shower head", w(1.27, .98, .035), "slide", w.v, -.55, .16, w(1.27, .95, .09), "Take the shower", "tool")
        with k.on(body=S, tier=1, r=.002): w.lathe((1.27, .965, .035), (0, 1, 0), [(.0095, 0), (.018, 0), (.018, .035), (.0095, .035)], "crubber", 16, True); w.cyl((1.27, .985, .052), (1.27, .945, .085), .010, "csteel", 12); w.lathe((1.27, .955, .078), (0, -.75, .5), [(0, -.012), (.022, -.010), (.036, .008), (.036, .014), (0, .015)], "csteel", 24)
        with k.on(tier=1): w.tube([(1.27, .93, .070), (1.24, .70, .075), (1.30, .42, .07), (1.36, .30, .05), (1.36, .36, .012)], .0065, "csteel", 8)
        with k.on(tier=1, r=.002): w.lathe((1.36, .36, 0), (0, 0, 1), [(0, 0), (.024, 0), (.024, .012), (0, .016)], "csteel", 18)
        self.knob(w, 1.36, .24, .020, "Shower tap", "Shower", 0, "csteel")
        self.rail(At(k, (xi, 9.99, z), -Y), [(0, .62, 0), (0, .62, .055), (0, 1.12, .055), (0, 1.12, 0)], .012, "csteel")
        with k.on(tier=1): k.tube([(xi - .002, 9.82, z + 1.55), (xi - .06, 9.82, z + 1.55), (xi - .06, 10.32, z + 1.55), (xi - .002, 10.32, z + 1.55)], .006, "csteel", 8, bend=.02); k.sheet(lambda u, v: V((xi - .060 + (.010 if v < .5 else -.010) * min(1, abs(v - .5) * 14) + .004 * sin(u * 16) * abs(v - .5) * 2, 9.88 + .36 * u, z + 1.556 - abs(v - .5) * 1.10)), 18, 20, "linen", .003)
        q0, q1 = .54, 1.14
        with k.on(tier=1, r=.003): w.lathe((q0, 1.215, .024), (1, 0, 0), [(0, 0), (.022, 0), (.022, q1 - q0), (0, q1 - q0)], "cream", 18)
        Bl = self.part("Toilet blind", w((q0 + q1) / 2, .90, .017), "slide", w.v * -1, 0, .32, w((q0 + q1) / 2, .90, .02), "Pull the blind", "blind")
        with k.on(body=Bl, tier=1, r=.001): w.box(q0 + .01, q1 - .01, .893, .907, .010, .024, "oak")
        C = self.body("Toilet blind cloth", w((q0 + q1) / 2, 1.20, .017), "stretch", "Cab", toward=Bl, point=tuple(w((q0 + q1) / 2, .90, .017)), role="cloth", room=self.room)
        with k.on(body=C, tier=1, r=0): w.box(q0 + .015, q1 - .015, .90, 1.20, .0162, .0178, "linen")
        with k.on(tier=0, r=.001):
            for i in range(8): k.span(-1.02, -.78, 10.30 + .025 * i, 10.312 + .025 * i, top - .004, top, "cvoid", 0)

    # ---------------------------------------------------------------- the rest
    def cell_small(self):
        k, z = self.k, CAB; out = At(k, (WC["x"][1], 9.84, z), Y)
        self.plate(out, 0, 1.26, .20, .10, 0, "panel", .010)
        for i, (n, t) in enumerate((("CELL", "Cell lamps"), ("NIGHT", "Night lamps"), ("FAN", "Fan"))): self.toggle(out, -.06 + .06 * i, 1.268, t + " switch", t, .010, "csteel", 1.2); out.text(n, -.06 + .06 * i, 1.226, .010, "cmark", .0112)
        with k.on(tier=0):                                                         # a paper list by the door, and the ship's rules nobody reads
            q = out.turned(.02, 1.62, .001, "n", -1.5); q.rect(0, 0, .15, .21, "paper", .0008)
            for i in range(8): q.rect(-.012 - (.012 if i % 3 == 1 else 0), .070 - .020 * i, .10 - (.024 if i % 3 == 1 else 0), .0035, "cink", .0014)
            for s in (-1, 1): q.box(s * .06 - .012, s * .06 + .012, .096, .110, .0008, .0014, "chand", 0)
