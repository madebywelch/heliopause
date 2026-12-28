"""The works lock: suits on their hangers, a bench under a shadow board, the power board, and the steps up to the crew."""
from fitout import *
from hold import _outline


class LockRoom(Fitout):
    def lock_inside(self):
        with self.inside("Lock inside", "Works lock"):
            self.lock_shell(); self.lock_door(); self.suits(); self.workbench(); self.power_board(); self.lock_front(); self.lock_small()
        with self.inside("Steps", "Works lock"): self.steps()

    # ---------------------------------------------------------------- shell
    def lock_shell(self):
        k, (y0, y1) = self.k, LOCK; z = DECK; d0, d1 = DOOR["y"]
        yf = 7.785                                                              # face of the forward bulkhead
        with k.on(tier=2, r=0): k.span(-2.39, 2.39, y0, 7.845, 1.172, z - .016, "hvoid")
        # Floor: ribbed rubber on steel, a grating by the outer door where the dirt stays
        gx, gy = (-2.10, -1.22), (6.02, 6.98)
        with k.on(tier=2, r=.003):
            for q in ((-2.20, 2.20, y0 + .002, gy[0]), (-2.20, 2.20, gy[1], yf), (gx[1], 2.20, gy[0], gy[1]), (-2.20, gx[0], gy[0], gy[1])): k.span(q[0], q[1], q[2], q[3], z - .016, z, "grip")
        with k.on(tier=0, r=.0015):
            for i in range(int(2.62 / .045)):
                x = gx[1] + .06 + i * .045
                if x < 1.48: k.span(x, x + .020, y0 + .30, 7.55, z, z + .0025, "hrubber")
        with k.on(tier=1, r=.002):
            k.span(*gx, *gy, z - .0158, z - .014, "hvoid", 0)
            for i in range(23): k.span(gx[0] + i * .04 - .003, gx[0] + i * .04 + .003, *gy, z - .013, z + .002, "hsteel", 0)
            for j in range(9): k.span(*gx, gy[0] + j * .12 - .003, gy[0] + j * .12 + .003, z - .013, z - .001, "hsteel", 0)
        k.wear("touch", (-2.0, 6.5, z), (-.6, 6.5, z), .38, .9); k.wear("touch", (0, y0, z), (0, 7.5, z), .40, .8)
        # Walls: plain panels with a hard dark lower half and a rubber rail between
        for s in (1, -1):
            runs = [(y0, yf)] if s > 0 else [(y0, d0 - .055), (d1 + .055, yf)]
            for a, b in runs:
                n = max(1, round((b - a) / .85))
                for i in range(n):
                    p, q = a + (b - a) * i / n + .003, a + (b - a) * (i + 1) / n - .003
                    with k.on(tier=2, r=.004): k.span(s * 2.245, s * 2.275, p, q, 2.215, 4.02, "hliner"); k.span(s * 2.235, s * 2.275, p, q, z + .10, 2.125, "hrib")
                    k.bolts([(s * 2.245, y, zz) for y in (p + .03, q - .03) for zz in (2.26, 3.10, 3.97)] + [(s * 2.235, y, zz) for y in (p + .03, q - .03) for zz in (1.40, 2.08)], -X * s, .008, "hbolt")
                with k.on(tier=1, r=.006): k.span(s * 2.205, s * 2.275, a, b, 2.131, 2.212, "hrubber"); k.span(s * 2.215, s * 2.275, a, b, z, z + .098, "hgun")
                with k.on(tier=1, r=0): k.span(s * 2.28, s * 2.30, a, b, z, 4.05, "hdark")
        # A year of boots along the walls, and of shoulders at the corners
        for s in (1, -1):
            for y in (5.0, 5.7, 7.3): k.wear("cargo", (s * 2.235, y - .3, z + .28), (s * 2.235, y + .3, z + .34), .17, .75)
        for x in (-1.62, -.56, .95, 2.10): k.wear("touch", (x, 7.67, z + .9), (x, 7.67, z + 1.5), .07, .8)
        k.wear("cargo", (-1.6, 7.665, z + .10), (-.6, 7.665, z + .12), .14, .8); k.wear("cargo", (1.0, 7.66, z + .20), (2.0, 7.66, z + .22), .16, .6)
        for y in (5.2, 6.4, 7.2): k.wear("cargo", (BENCH["x"] + .03, y - .2, z + .18), (BENCH["x"] + .03, y + .2, z + .2), .14, .7)
        # Overhead: three panels, lamps between them, the services from the hold go on forward above
        with k.on(tier=2, r=.004):
            for x1, x2 in ((-2.27, -.62), (-.32, .32), (.62, 2.27)): k.span(x1, x2, y0, 7.84, 4.05, 4.075, "hdark" if abs(x1 + x2) < .1 else "hliner")
            for s in (1, -1): k.span(s * .32, s * .62, y0, 7.84, 4.095, 4.110, "hdark", 0)
        up = At(k, (0, 6.24, 4.0955), Y, X)                                        # faces down
        for s in (1, -1):
            for c in (-.72, .72): self.strip(up, c - .50, c + .50, s * .47 - .055, s * .47 + .055, f"Lock overhead {'starboard' if s > 0 else 'port'} {'fore' if c > 0 else 'aft'}", "lock", "holdlamp", "hrib", 2.2, .030)
        with k.on(tier=1):
            for x, r, m in ((-1.95, .026, "hsteel"), (-1.86, .020, "hpipe"), (1.95, .030, "hsteel")):
                k.tube([(x, y0 + .01, 3.955), (x, 7.78, 3.955)], r, m, 12, 1)
                for y in (5.0, 5.8, 6.6, 7.4):
                    with k.on(tier=0, r=.002): k.ring((x, y, 3.955), Y, r + .005, r, .026, "hgun", 16); k.span(x - .012, x + .012, y - .012, y + .012, 3.955 + r, 4.05, "hgun")
        # A rail overhead to hold in flight, run fore and aft beside the way through
        self.rail(At(k, (0, 0, 4.05), Y, X), [(5.0, -.86, 0), (5.0, -.86, .11), (7.5, -.86, .11), (7.5, -.86, 0)])

    def lock_door(self):
        """Lining of the crew door's tunnel, its controls, and the bar that locks it by hand."""
        k, (a, b), z = self.k, DOOR["y"], DECK; top = DOOR["z"][1]
        with k.on(tier=2, r=.006):
            for y, e in ((a - .052, a), (b, b + .052)): k.span(-2.398, -2.200, y, e, z, top + .10, "hrib")
            k.span(-2.398, -2.200, a, b, top + .045, top + .10, "hrib")
            k.span(-2.398, -2.235, a - .052, b + .052, top + .10, 4.02, "hliner")
        with k.on(tier=1, r=.002): k.span(-2.398, -2.190, a, b, z - .016, z + .008, "hsteel")
        k.wear("touch", (-2.3, a, z + .008), (-2.3, b, z + .008), .25, 1); k.wear("touch", (-2.2, a - .02, z + .9), (-2.2, a - .02, z + 1.5), .10, .9); k.wear("touch", (-2.2, b + .02, z + .9), (-2.2, b + .02, z + 1.5), .10, .9)
        at = At(k, (-2.245, 7.42, DECK), Y)
        self.plate(at, 0, 1.30, .30, .52, 0, "panel", .030)
        self.dial(at, -.062, 1.455, .060, "OUT KPA", "Outside pressure", .1, .030); self.dial(at, .078, 1.455, .060, "IN KPA", "Lock pressure", .6, .030)
        self.button(at, -.075, 1.315, .019, "green", "Crew door open, inside", "Open the crew door", .030); self.button(at, 0, 1.315, .019, "hand", "Crew door shut, inside", "Shut the crew door", .030); self.button(at, .075, 1.315, .019, "hsteel", "Lock air", "Fill or empty the lock", .030)
        for x, t in ((-.075, "OPEN"), (0, "SHUT"), (.075, "AIR")): at.text(t, x, 1.272, .012, "cmark", .0312)
        at.text("CREW DOOR", 0, 1.235, .016, "cmark", .0312)
        with k.on(tier=0):
            for i, m in enumerate(("green", "amber", "red")): at.lathe((-.06 + .06 * i, 1.195, .030), (0, 0, 1), [(0, 0), (.009, 0), (.009, .004), (0, .006)], m, 14)
        # Crank behind a flap: the way out when the power is gone
        self.plate(at, 0, .86, .24, .24, 0, "hliner", .030)
        H = self.part("Crew door crank", at(0, .86, .034), "hinge", at.n, 0, 720, at(.07, .86, .075), "Crank the crew door by hand", "crank")
        with k.on(body=H, tier=1, r=.003): at.lathe((0, .86, .031), (0, 0, 1), [(0, 0), (.026, 0), (.022, .022), (0, .022)], "hsteel", 18); at.box(-.012, .085, .848, .872, .045, .057, "hand"); at.cyl((.072, .86, .057), (.072, .86, .105), .011, "hand", 14)
        at.text("BY HAND", 0, .765, .014, "hink", .0312)
        # The leaf itself, seen from inside. It passes the frame with two centimetres to spare, so nothing here is prouder than one
        d = At(k, (-2.4545, (a + b) / 2, 0), Y)
        with k.on(group="Lock inside", body="Crew door", tier=1, r=.003):
            for z1, z2 in ((1.44, 2.10), (2.22, 2.70)): d.box(-.40, .40, z1, z2, 0, .006, "hliner")
            k.lathe(d(0, 3.02, 0), d.n, [(.118, 0), (.165, 0), (.165, .008), (.118, .006)], "hgun", 28, True); k.disc(d(0, 3.02, .001), d.n, .116, "hvoid", 28)
        with k.on(group="Lock inside", body="Crew door", tier=0):
            d.text("LOOK BEFORE\nYOU OPEN", 0, 2.49, .052, "hink", .0072); k.wear("touch", d(-.3, 2.46, .006), d(.3, 2.46, .006), .14, .7, body="Crew door")
        # Grab rails either side, and a hook for a tether
        for y in (a - .10, b + .10): self.rail(At(k, (-2.2445 if y < a else -2.2345, y, DECK), Y), [(0, .82, 0), (0, .82, .07), (0, 1.62, .07), (0, 1.62, 0)] if y < a else [(0, .28, 0), (0, .28, .07), (0, .70, .07), (0, .70, 0)])

    # ---------------------------------------------------------------- suits
    def suits(self):
        """Two suits hang facing forward with their backs to the hold. Boots stand in a tray that drains."""
        k = self.k; at = At(k, (0, LOCK[0], DECK), -X)
        with k.on(tier=2, r=.006): at.box(.735, 2.19, .12, 2.10, 0, .022, "hrib")
        with k.on(tier=1, r=.004):
            at.box(.735, 2.19, .004, .030, 0, .62, "hgun"); at.box(.735, 2.19, .030, .075, .600, .622, "hgun")
            for i in range(28): at.box(.75 + i * .052, .762 + i * .052, .030, .038, .02, .60, "hsteel", 0)
            at.tube([(.735, 1.96, .022), (.735, 1.96, .15), (2.19, 1.96, .15), (2.19, 1.96, .022)], .017, "hsteel", 12, .05)
        self.block("Suit rack", -2.20, -.735, LOCK[0], LOCK[0] + .62, DECK, DECK + 1.95)
        out = []
        for i, (x, y) in enumerate(HANGERS):
            a = -x; n = i + 1
            with k.on(tier=1, r=.003):
                at.box(a - .035, a + .035, 1.60, 1.98, .022, .045, "hgun"); at.box(a - .02, a + .02, 1.90, 1.94, .045, .20, "hsteel")
                at.tube([(a - .20, 1.36, .24), (a - .17, 1.45, .20), (a, 1.475, .18), (a + .17, 1.45, .20), (a + .20, 1.36, .24)], .016, "hsteel", 10, None); at.cyl((a, 1.475, .18), (a, 1.92, .18), .010, "hsteel", 10)
            # Air, water and power for each suit. The hose clips to the chest
            self.plate(at, a + .29, 1.62, .11, .22, .022, "panel", .024)
            with k.on(tier=1, r=.002):
                for b, m in ((1.675, "hpipe"), (1.62, "hteal"), (1.565, "hand")): at.lathe((a + .29, b, .046), (0, 0, 1), [(0, 0), (.015, 0), (.015, .014), (.010, .022), (0, .022)], m, 16)
            H = self.part(f"Suit {n} hose", at(a + .29, 1.565, .07), "slide", at.n, 0, .10, at(a + .29, 1.565, .09), f"Charge suit {n}", "tool")
            with k.on(body=H, tier=1, r=.002): at.lathe((a + .29, 1.565, .069), (0, 0, 1), [(0, 0), (.017, 0), (.017, .03), (.011, .045), (0, .045)], "hrubber", 16)
            with k.on(tier=1): at.tube([(a + .29, 1.552, .060), (a + .295, 1.50, .064), (a + .30, 1.30, .07), (a + .27, 1.05, .08), (a + .31, .88, .07), (a + .33, 1.05, .06), (a + .325, 1.40, .046)], .010, "hcable", 8)
            at.text(str(n), a, 2.02, .07, "line", .0232); at.lathe((a + .29, 1.76, .022), (0, 0, 1), [(0, 0), (.014, 0), (.014, .010), (0, .013)], "green", 14)
            self.places.setdefault("suits", []).append(dict(position=(x, y, DECK + .040), yaw=0)); self.control(f"Suit {n}", (x, y + .22, DECK + 1.30), f"Put on suit {n}", "suit")
        with k.on(tier=1, r=.003): at.box(.735, 2.19, 2.20, 2.222, 0, .30, "hrib")     # shelf: gloves and spare visors
        with k.on(tier=0, r=.004):
            at.box(.84, 1.22, 2.223, 2.38, .03, .27, "hliner", .008); at.box(.83, 1.23, 2.38, 2.41, .02, .28, "hliner", .008); at.text("GLOVES", 1.03, 2.30, .036, "hink", .2712)
            at.box(1.42, 1.80, 2.223, 2.42, .03, .27, "hteal", .008); at.box(1.41, 1.81, 2.42, 2.45, .02, .28, "hteal", .008); at.text("VISORS", 1.61, 2.32, .036, "line", .2712)
            at.lathe((2.02, 2.222, .15), (0, 1, 0), [(0, 0), (.10, 0), (.10, .012), (0, .012)], "hgun", 24)
        # Placed by the game or by the pictures: the suits themselves

    # ---------------------------------------------------------------- bench
    def workbench(self):
        """2.25 m of ash top on steel, drawers under it, tools above it where their outlines say."""
        k, (y0, y1), z = self.k, BENCH["y"], DECK; h, L = BENCH["top"], y1 - y0
        at = At(k, (BENCH["x"] + .035, y1, z), -Y)                                 # a runs aft from the forward end, c points at the user
        with k.on(tier=2, r=.006): k.span(BENCH["x"], 2.235, y0 - .01, y1 + .01, z + h - .042, z + h, "bench")
        with k.on(tier=1, r=.003): k.span(BENCH["x"] - .006, BENCH["x"] + .002, y0 - .012, y1 + .012, z + h - .044, z + h - .004, "hsteel")
        k.wear("cargo", (BENCH["x"], y0 + .4, z + h), (BENCH["x"], y1 - .4, z + h), .16, .5)
        self.chest("Bench", at, 0, 1.36, .10, h - .042, .62, "hteal", [(1.0, [(1.2, "drawer", "Fixings"), (1, "drawer", "Seals"), (.75, "drawer", "Hand tools")]), (1.0, [(1.2, "drawer", "Pipe"), (1, "drawer", "Cable"), (.75, "drawer", "Measuring")]), (.95, [(1, "doorR", "Oils")])], pull="hsteel", inner="hgun")
        with k.on(tier=1, r=.004): at.box(.02, 1.34, 0, .10, -.58, -.05, "hgun")
        with k.on(tier=2, r=.005):                                                 # open end: legs, a low shelf and the stool's place
            for a in (2.205,): at.box(a, a + .045, 0, h - .042, -.055, -.01, "hrib"); at.box(a, a + .045, 0, h - .042, -.60, -.555, "hrib")
            at.box(1.36, 2.25, .16, .185, -.62, -.30, "hrib")
        with k.on(tier=1, r=.006):
            for i, (w, m) in enumerate(((.26, "hteal"), (.22, "hand"), (.24, "hliner"))): a = 1.40 + .28 * i; at.box(a, a + w, .186, .40, -.60, -.33, m, .010); at.box(a - .004, a + w + .004, .40, .425, -.604, -.326, m); at.box(a + w / 2 - .05, a + w / 2 + .05, .33, .345, -.33, -.318, "hsteel")
        self.stool(at, 1.80, -.12)
        self.block("Bench", BENCH["x"], 2.25, y0 - .01, y1 + .01, z, z + h)
        self.block("Things on the bench", 1.55, 2.245, 5.18, 6.68, z + h, z + h + .40)
        wall = At(k, (2.245, y1, z), -Y)
        # Shadow board: painted outlines show at a glance what is missing
        with k.on(tier=2, r=.004): wall.box(.06, 2.20, 1.30, 1.92, .012, .024, "hrib"); wall.box(.08, 2.18, 1.34, 1.37, -.002, .0125, "hrib"); wall.box(.08, 2.18, 1.85, 1.88, -.002, .0125, "hrib")
        with k.on(tier=0, r=.002):
            for a in (.10, 1.12, 2.16):
                for b in (1.33, 1.89): wall.lathe((a, b, 0), (0, 0, 1), [(0, 0), (.012, 0), (.012, .012), (0, .012)], "hgun", 10); wall.bolts([(a, b)], .024, .007)
        self.tools(wall)
        # Shelf with a lamp under its edge
        with k.on(tier=2, r=.004): wall.box(.06, 2.20, 2.02, 2.045, 0, .30, "hrib"); wall.box(.06, 2.20, 2.045, 2.085, .288, .30, "hrib")
        with k.on(tier=1, r=.003):
            for a in (.10, 1.12, 2.12): wall.slab([(a, 2.02), (a + .02, 2.02), (a + .02, 1.935), (a, 1.935)], 0, .20, "hrib")
        down = At(k, wall(1.13, 2.019, .245), -Y, -X)
        self.strip(down, -.95, .95, -.022, .022, "Bench", "bench", "holdlamp", "hgun", 1.8, .016)
        self.control("Bench lamp", wall(.09, 1.955, .30), "Bench lamp", "switch")
        with k.on(tier=1, r=.008):
            for a, w, b, m in ((.12, .34, .25, "hteal"), (.52, .30, .21, "hliner"), (1.52, .28, .17, "hand"), (1.86, .30, .23, "hteal")): wall.box(a, a + w, 2.046, 2.046 + b, .02, .27, m); wall.box(a - .006, a + w + .006, 2.046 + b * .72, 2.046 + b * .72 + .012, .014, .276, m, .002)
        with k.on(tier=0):
            for a, t in ((.29, "O RINGS"), (.67, "FILTERS"), (1.66, "FIRST\nAID"), (2.01, "SPARES")): wall.text(t, a, 2.13 if t != "FIRST\nAID" else 2.135, .030, "line" if t != "FILTERS" else "hink", .2712)
            for i in range(4): wall.lathe((.92 + .13 * i, 2.046, .15), (0, 1, 0), [(0, 0), (.045, 0), (.048, .006), (.048, .15), (.040, .165), (0, .165)], ("hliner", "hsteel", "hand", "hsteel")[i], 20); wall.lathe((.92 + .13 * i, 2.211, .15), (0, 1, 0), [(0, 0), (.018, 0), (.016, .03), (0, .03)], "hgun", 14)
        self.vice(At(k, (BENCH["x"], y1 - .78, z + h), -Y)); self.task_lamp((2.05, y0 + .22, z + h)); self.on_the_bench(At(k, (0, -.16, z + h), X, Y))
        # Small parts: thirty little drawers nobody labelled twice
        with k.on(tier=1, r=.003): wall.box(1.20, 1.66, h, h + .34, .02, .20, "hgun")
        with k.on(tier=0, r=.002):
            for i in range(5):
                for j in range(5): a, b = 1.212 + .0885 * i, h + .012 + .065 * j; wall.box(a, a + .082, b, b + .059, .19, .206, "hliner" if (i * 7 + j * 3) % 11 else "hteal"); wall.box(a + .028, a + .054, b + .012, b + .020, .206, .216, "hgun", .001); wall.rect(a + .041, b + .042, .05, .014, "line", .2072)

    def stool(self, at, a, c):
        k = self.k; S = self.part("Bench stool", at(a, 0, c), "slide", at.n, 0, .55, at(a, .60, c + .15), "Pull out the stool", "seat")
        with k.on(body=S, tier=1, r=.004):
            at.lathe((a, .60, c), (0, 1, 0), [(0, 0), (.150, 0), (.165, .012), (.165, .030), (.150, .045), (0, .045)], "board", 28); at.cyl((a, .12, c), (a, .60, c), .019, "hsteel", 14); at.lathe((a, .585, c), (0, 1, 0), [(0, 0), (.06, 0), (.06, .015), (0, .015)], "hgun", 18)
            for i in range(4): q = i * pi / 2 + .785; at.tube([(a, .16, c), (a + .10 * cos(q), .13, c + .10 * sin(q)), (a + .19 * cos(q), .012, c + .19 * sin(q))], .012, "hsteel", 8); at.lathe((a + .19 * cos(q), .002, c + .19 * sin(q)), (0, 1, 0), [(0, 0), (.018, 0), (.016, .018), (0, .018)], "hrubber", 12)
            at.torus((a, .060, c), (0, 1, 0), .150, .008, "hsteel", 28, 7)
        self.block("Bench stool", 1.54, 1.86, 5.34, 5.66, DECK, DECK + .64, body="Bench stool")

    def vice(self, at):
        """Bolted through the top. The bar turns, the jaw follows it."""
        k = self.k
        with k.on(tier=1, r=.005):
            at.box(-.08, .08, 0, .035, -.22, -.03, "hteal"); at.box(-.055, .055, .035, .13, -.20, -.055, "hteal"); at.box(-.075, .075, .13, .185, -.10, -.045, "hteal"); at.box(-.075, .075, .135, .180, -.045, -.038, "tool"); at.cyl((0, .085, -.05), (0, .085, .10), .024, "hteal", 16)
        J = self.part("Vice jaw", at(0, .085, 0), "slide", at.n, 0, .10, None, "Vice", "tool")
        with k.on(body=J, tier=1, r=.005): at.box(-.075, .075, .130, .185, -.030, .025, "hteal"); at.box(-.075, .075, .135, .180, -.037, -.030, "tool"); at.box(-.05, .05, .055, .13, -.010, .025, "hteal")
        B = self.part("Vice bar", at(0, .085, .06), "hinge", at.n, 0, 720, at(0, .085, .13), "Turn the vice", "crank", parent=J)
        with k.on(body=B, tier=1, r=.002): at.cyl((0, .085, .101), (0, .085, .150), .018, "tool", 16); at.cyl((-.11, .085, .132), (.11, .085, .132), .0065, "tool", 10); at.lathe((-.115, .085, .132), (1, 0, 0), [(0, 0), (.010, .004), (.010, .012), (0, .016)], "tool", 10); at.lathe((.099, .085, .132), (1, 0, 0), [(0, 0), (.010, .004), (.010, .012), (0, .016)], "tool", 10)

    def task_lamp(self, p):
        """Two arms on springs. The head turns where the hand puts it."""
        k, p = self.k, V(p); e, h = p + V((-.10, .06, .34)), p + V((-.34, .20, .50))
        A = self.part("Task lamp arm", p + Z * .03, "hinge", Z, -60, 60, tuple(lerp(p, e, .7)), "Swing the bench lamp", "lamp")
        with k.on(tier=1, r=.003): k.lathe(p, Z, [(0, 0), (.062, 0), (.062, .014), (.020, .028), (0, .028)], "hgun", 24)
        with k.on(body=A, tier=1, r=.002):
            k.cyl(p + Z * .029, p + Z * .06, .014, "hsteel", 14)
            for a, b in ((p + Z * .055, e), (e, h)):
                d = (b - a).cross(Z).normalized() * .011
                for q in (d, -d): k.tube([a + q, b + q], .0045, "hsteel", 8, 1)
                k.cyl(a - d * 1.8, a + d * 1.8, .010, "hgun", 12); k.cyl(b - d * 1.8, b + d * 1.8, .010, "hgun", 12)
        H = self.part("Task lamp head", h, "hinge", (h - e).cross(Z).normalized(), 0, 35, h + V((-.03, .02, -.05)), "Tilt the bench lamp", "lamp", parent=A)
        d = V((-.25, .05, -1)).normalized()
        with k.on(body=H, tier=1, r=.002): k.lathe(h - d * .03, d, [(0, 0), (.028, .004), (.034, .05), (.075, .115), (.075, .120), (.070, .116), (.030, .054), (0, .05)], "hand", 28)
        with k.on(body=H): k.disc(h + d * .075, d, .062, "holdlamp", 24)
        self.lamps.append(dict(kind="room", p=tuple(h + d * .08), d=tuple(d), radius=.062, finish="holdlamp", power=.8, cone=100, label="Task lamp", body=H, room=self.room, circuit="bench", u=(0, 1, 0), w=.12, h=.12))

    def on_the_bench(self, at):
        """Work in hand: a stripped pump on a cloth, a rag, a mug that should not be there."""
        k = self.k
        with k.on(tier=0):
            k.sheet(lambda u, v: at(1.60 + .36 * u + .010 * sin(9 * v), 5.90 + .42 * v + .008 * sin(8 * u), .003 + .0016 * sin(23 * u + 4 * v) * sin(17 * v)), 14, 16, "linen", .001)
        with k.on(tier=1, r=.003):
            at.lathe((1.76, 6.02, .0565), (0, 1, 0), [(0, 0), (.050, 0), (.058, .008), (.058, .030), (.040, .038), (.040, .105), (.052, .112), (.052, .135), (0, .135)], "tool", 28); at.cyl((1.76, 6.08, .10), (1.76, 6.08, .135), .018, "hpipe", 14)
        with k.on(tier=0, r=.002):
            at.lathe((1.68, 6.22, .004), (0, 0, 1), [(.018, 0), (.036, 0), (.036, .010), (.018, .010)], "tool", 24, True); at.lathe((1.78, 6.24, .004), (0, 0, 1), [(.022, 0), (.028, 0), (.028, .003), (.022, .003)], "hrubber", 24, True)
            for i in range(6): at.lathe((1.86 + .018 * (i % 3), 6.18 + .026 * (i // 3), .004), (0, 0, 1), [(0, 0), (.0065, 0), (.0065, .005), (.0035, .005), (.0035, .022), (0, .022)], "hbolt", 10)
            at.box(1.60, 1.625, 6.33, 6.50, 0, .012, "tool", .003); at.lathe((1.6125, 6.52, .006), (0, 0, 1), [(.010, -.006), (.020, -.006), (.020, .006), (.010, .006)], "tool", 18, True)
        self.mug(at(2.07, 6.64, 0), "hteal", turn=2.4)

    def tools(self, w):
        """Every tool hangs on two pegs inside its own painted outline."""
        k = self.k; c = .0262; mk = "line"
        def shade(pts, a, b, s=1.12):                                              # silhouette behind the tool, a little larger
            with k.on(tier=0): k.poly([w(a + x * s, b + y * s, .0246) for x, y in pts], mk)
        with k.on(tier=1, r=.0015):
            for i in range(8):                                                       # ring spanners, long to short
                a, l, r = .14 + .062 * i, .25 - .018 * i, .017 - .0011 * i; b = 1.86 - l / 2
                shade([(-r, -l / 2), (r, -l / 2), (r, l / 2), (-r, l / 2)], a, b, 1.15)
                w.box(a - r * .42, a + r * .42, b - l / 2 + r, b + l / 2 - r, c, c + .006, "tool"); w.lathe((a, b + l / 2 - r * .3, c - .002), (0, 0, 1), [(r * .55, 0), (r, 0), (r, .011), (r * .55, .011)], "tool", 18, True)
                w.slab([(a - r, b - l / 2 + r * 1.4), (a - r * .9, b - l / 2 - r * .2), (a - r * .45, b - l / 2 - r * .2), (a - r * .45, b - l / 2 + r * .6), (a + r * .45, b - l / 2 + r * .6), (a + r * .45, b - l / 2 - r * .2), (a + r * .9, b - l / 2 - r * .2), (a + r, b - l / 2 + r * 1.4)], c - .001, c + .008, "tool")
            for i in range(5):                                                       # screwdrivers through a rail
                a = .145 + .058 * i; m = "hand" if i < 3 else "hteal"; w.lathe((a, 1.555, c + .025), (0, -1, 0), [(0, -.005), (.008, -.004), (.013, .01), (.012, .07), (.007, .085), (0, .085)], m, 14); w.cyl((a, 1.47, c + .025), (a, 1.36 + .01 * i, c + .025), .0035, "tool", 8)
            w.box(.115, .41, 1.475, 1.482, .024, c + .045, "hsteel")
            a, b = .52, 1.44                                                          # club hammer
            shade([(-.03, -.12), (.03, -.12), (.03, .07), (.09, .07), (.09, .16), (-.09, .16), (-.09, .07), (-.03, .07)], a, b, 1.05)
            w.box(a - .013, a + .013, b - .11, b + .12, c, c + .024, "board", .006); w.box(a - .065, a + .065, b + .085, b + .135, c - .006, c + .036, "tool", .006)
            for i, (a, m) in enumerate(((.70, "hand"), (.80, "hteal"), (.90, "hand"))):                                              # pliers, cutters, grips
                b = 1.75; shade([(-.035, -.13), (.035, -.13), (.018, .09), (-.018, .09)], a, b)
                for s in (-1, 1): w.tube([(a + s * .006, b + .01, c + .008), (a + s * .022, b - .03, c + .008), (a + s * .024, b - .115, c + .008)], .0075, m, 8); w.slab([(a, b + .015), (a + s * .015, b + .005), (a + s * .011, b + .035), (a + s * .004, b + .082), (a, b + .082)] if s > 0 else [(a, b + .082), (a - .004, b + .082), (a - .011, b + .035), (a - .015, b + .005), (a, b + .015)], c, c + .012, "tool")
                w.cyl((a, b + .015, c), (a, b + .015, c + .015), .010, "tool", 12)
            a, b = 1.05, 1.62                                                         # torque wrench, upright
            shade([(-.02, -.24), (.02, -.24), (.02, .20), (.035, .25), (-.035, .25), (-.02, .20)], a, b)
            w.cyl((a, b - .23, c + .014), (a, b - .09, c + .014), .014, "hrubber", 14); w.cyl((a, b - .09, c + .014), (a, b + .19, c + .014), .009, "tool", 14); w.lathe((a, b + .21, c - .004), (0, 0, 1), [(0, 0), (.026, 0), (.026, .026), (.009, .03), (.009, .042), (0, .042)], "tool", 20)
            a, b = 1.27, 1.75                                                         # frame saw
            shade([(-.15, -.02), (.12, -.02), (.12, .10), (-.15, .10)], a, b, 1.06)
            w.tube([(a - .13, b, c + .008), (a - .13, b + .075, c + .008), (a + .10, b + .075, c + .008), (a + .10, b - .01, c + .008)], .006, "hand", 8, .02); w.box(a - .13, a + .10, b - .006, b + .006, c + .007, c + .009, "tool", 0); w.box(a + .092, a + .118, b - .06, b + .03, c - .002, c + .020, "hteal", .006)
            a, b = 1.27, 1.52                                                         # electric driver in its cradle
            w.lathe((a - .05, b + .06, c + .034), (1, 0, 0), [(0, 0), (.020, .004), (.030, .03), (.032, .12), (.024, .135), (0, .135)], "hteal", 20); w.lathe((a - .05, b + .06, c + .034), (-1, 0, 0), [(0, 0), (.016, 0), (.010, .035), (.004, .04), (.004, .07), (0, .07)], "hsteel", 14); w.box(a + .02, a + .058, b - .075, b + .05, c + .016, c + .052, "hteal", .010); w.box(a, a + .078, b - .105, b - .075, c + .006, c + .062, "hgun", .006); w.box(a - .02, a + .10, b - .118, b - .106, .024, c + .070, "hsteel")
            for i in range(5):                                                        # coils of tape and wire on one peg each
                a = 1.50 + .095 * i; r = .040 - .003 * i; w.lathe((a, 1.82, c), (0, 0, 1), [(r * .55, 0), (r, 0), (r, .020 + .004 * (i % 3)), (r * .55, .020 + .004 * (i % 3))], ("web", "hand", "hpipe", "line", "hteal")[i], 22, True); w.cyl((a, 1.82 + r * .5, .024), (a, 1.82 + r * .5, c + .04), .004, "hsteel", 8)
            for i in range(4): a = 1.52 + .10 * i; w.lathe((a, 1.66, .024), (0, 0, 1), [(0, 0), (.006, 0), (.006, .045), (0, .045)], "hsteel", 10); self._clamp(w, a, 1.655)
            a = 2.05; w.lathe((a, 1.70, c), (0, 0, 1), [(.050, 0), (.062, 0), (.062, .016), (.050, .016)], "hrubber", 26, True); w.lathe((a, 1.70, c + .003), (0, 0, 1), [(0, 0), (.022, 0), (.022, .012), (0, .012)], "hsteel", 18)
            w.box(a - .004, a + .004, 1.70, 1.752, c + .005, c + .011, "hsteel"); w.box(a - .050, a + .050, 1.696, 1.704, c + .005, c + .011, "hsteel")
        k.wear("touch", w(.14, 1.7, .024), w(2.1, 1.7, .024), .22, .35)
        for n, a, b in (("Spanners", .35, 1.74), ("Hammer", .52, 1.44), ("Torque wrench", 1.05, 1.60), ("Electric driver", 1.27, 1.50)): self.control(n, w(a, b, .06), "Take the " + n.lower(), "tool")

    def _clamp(self, w, a, b):
        w.tube([(a - .03, b - .09, .05), (a - .03, b, .05), (a + .03, b, .05), (a + .03, b - .04, .05)], .005, "tool", 8, .012); w.cyl((a + .03, b - .10, .05), (a + .03, b - .035, .05), .0035, "tool", 8); w.cyl((a + .012, b - .10, .05), (a + .048, b - .10, .05), .0035, "tool", 8)

    # ---------------------------------------------------------------- power
    def power_board(self):
        """Starboard of the steps: breakers behind a door, one switch that kills everything, three instruments."""
        k = self.k; at = At(k, (0, 7.785, DECK), X)
        with k.on(tier=2, r=.005): at.box(.90, 2.12, .86, 2.36, 0, .13, "hrib")
        self.block("Power board", .90, 2.12, 7.655, 7.785, DECK, DECK + 2.36)
        with k.on(tier=2, r=.005): at.box(.90, 2.12, 0, .10, 0, .08, "hgun"); at.box(.90, 2.12, .10, .85, 0, .115, "hrib"); at.box(.95, 1.49, .15, .80, .115, .121, "hrib"); at.box(1.53, 2.07, .15, .80, .115, .121, "hrib")
        c = .13
        self.display("Power board screen", at, 1.20, 2.07, .42, .30, "power", c - .012)
        for i, n in enumerate(("CORE", "BUS A", "BUS B")): self.dial(at, 1.60 + .16 * i, 2.14, .062, n, "Board " + n.lower(), (.62, .55, .57)[i], c)
        for i, t in enumerate(("LIFT", "DRIVE", "CABIN", "HOLD")): self.toggle(at, 1.555 + .125 * i, 1.975, "Circuit " + t.lower(), t.capitalize() + " circuit", c, "tool", 1.5); at.text(t, 1.555 + .125 * i, 1.925, .015, "line", c + .001)
        # Main switch
        self.plate(at, 1.04, 1.46, .20, .46, c, "hliner", .012)
        M = self.part("Main switch", at(1.04, 1.40, c + .03), "hinge", at.u, 0, 150, at(1.04, 1.58, c + .075), "Main switch", "switch")
        with k.on(tier=1, r=.003):
            for s in (-1, 1): at.box(1.04 + s * .052 - .008, 1.04 + s * .052 + .008, 1.36, 1.44, c + .012, c + .055, "hgun")
        with k.on(body=M, tier=1, r=.004): at.cyl((.986, 1.40, c + .035), (1.094, 1.40, c + .035), .010, "hsteel", 14); at.box(1.028, 1.052, 1.40, 1.56, c + .030, c + .044, "hsteel"); at.box(.985, 1.095, 1.555, 1.605, c + .025, c + .060, "hand", .010)
        at.text("MAIN", 1.04, 1.275, .028, "hink", c + .0132); at.text("ON", 1.115, 1.62, .018, "hink", c + .0132); at.text("OFF", 1.112, 1.31, .018, "hink", c + .0132)
        # Breakers
        with k.on(tier=1, r=.003): at.box(1.20, 2.06, 1.00, 1.84, c, c + .006, "panel")
        with k.on(tier=0, r=.0015):
            for r in range(3):
                for i in range(12): a, b = 1.255 + .0665 * i, 1.13 + .25 * r; at.box(a - .024, a + .024, b - .055, b + .055, c + .006, c + .040, "hgun"); at.box(a - .008, a + .008, b + (.002 if (i + r * 5) % 13 else -.022), b + (.022 if (i + r * 5) % 13 else -.002), c + .040, c + .052, "line" if (i + r * 5) % 13 else "hand")
                at.rect(1.62, 1.215 + .25 * r, .80, .022, "line", c + .0068)
        D = self.part("Breaker door", at(2.069, 1.42, c + .072), "hinge", Z, 0, 88, at(1.24, 1.42, c + .09), "Breakers", "door2")
        with k.on(tier=1, r=.002):
            for q in ((1.195, 2.065, .985, 1.00), (1.195, 2.065, 1.84, 1.855)): at.box(q[0], q[1], q[2], q[3], c, c + .058, "hrib")
            at.box(2.06, 2.068, 1.0, 1.84, c, c + .058, "hrib"); at.box(1.192, 1.198, 1.0, 1.84, c, c + .058, "hrib")
        with k.on(body=D, tier=1, r=.004): at.box(1.198, 2.066, .988, 1.852, c + .060, c + .072, "hrib"); self.pull(at, 1.24, 1.42, .16, c + .072, "hsteel", True)
        with k.on(body=D, tier=0): at.text("BREAKERS", 1.63, 1.46, .055, "line", c + .0732); at.text("PULL THE MAIN SWITCH FIRST", 1.63, 1.37, .019, "line", c + .0732)
        with k.on(tier=1):                                                       # conduits rise to the ceiling
            for i in range(5): a = 1.20 + .17 * i; at.tube([(a, 2.36, .055), (a, 2.79, .055)], .020 - .003 * (i % 2), "hgun" if i % 2 else "hsteel", 12, None, 1); at.lathe((a, 2.36, .055), (0, 1, 0), [(0, 0), (.030, 0), (.030, .02), (0, .022)], "hsteel", 14)

    # ---------------------------------------------------------------- forward bulkhead, its door, cells
    def lock_front(self):
        k, z = self.k, DECK; (x0, x1), (z0, z1) = PASS["x"], PASS["z"]; at = At(k, (0, 7.785, DECK), X); h = CEIL - DECK
        with k.on(tier=2, r=.004):
            at.box(-2.27, x0 - .05, 0, h, -.055, 0, "hliner"); at.box(x1 + .05, 2.27, 0, h, -.055, 0, "hliner"); at.box(x0 - .05, x1 + .05, z1 + .05 - z, h, -.055, 0, "hliner")
        with k.on(tier=2, r=.005):                                               # frame, tunnel through the hull plate and rubber bellows to the sprung cell
            for a, b in ((x0 - .05, x0), (x1, x1 + .05)): k.span(a, b, 7.756, 7.905, z0 - .012, z1 + .05, "hand")
            k.span(x0, x1, 7.756, 7.905, z1, z1 + .05, "hand"); k.span(x0 - .048, x1 + .048, 7.86, 7.903, z0 - .010, z0 + .075, "hgun")
        with k.on(tier=1, r=0):
            q = lambda e, y: [V((x, y, zz)) for x, zz in ((x0 - .055 - e, z0 + .02 - e), (x1 + .055 + e, z0 + .02 - e), (x1 + .055 + e, z1 + .06 + e), (x0 - .055 - e, z1 + .06 + e))]
            k.loft([q(e, y) for e, y in ((.0, 7.900), (.0, 7.908), (.05, 7.918), (.05, 7.926), (.004, 7.936), (.004, 7.944), (.05, 7.954), (.05, 7.962), (.0, 7.972), (.0, 7.984))], "hrubber", False)
        a, b = CELLDOOR["leaf"]; w = x1 - x0
        D = self.part("Cell door", ((x0 + x1) / 2, (a + b) / 2, (z0 + z1) / 2), "slide", -X, 0, -CELLDOOR["slide"], None, "Cell door", "door")
        with k.on(body=D, tier=2, r=.005): k.span(x0 - .022, x1 + .018, a, b, z0 + .008, z1 + .022, "hteal")
        with k.on(body=D, tier=1, r=.004):
            for y, s, u in ((a, -1, X), (b, 1, -X)):
                k.span(x0 + .10, x1 - .10, y, y + s * .006, z0 + .16, z0 + .82, "hteal"); q = At(k, ((x0 + x1) / 2, y, 0), u); q.slab(q.round(0, z0 + 1.17, .56, .36, .03), 0, .005, "hvoid"); q.box(-.17, .17, z0 + 1.155, z0 + 1.185, 0, .0075, "hsteel")
        with k.on(body=D, tier=0): k.text("CREW", ((x0 + x1) / 2, a - .001, z0 + 1.62), X, Z, .13, "line", .001); k.text("LOCK", ((x0 + x1) / 2, b + .001, z0 + 1.62), -X, Z, .13, "line", .001)
        with k.on(tier=1, r=.004):                                               # rail, and the case the leaf slides into
            k.span(x0 - 1.18, x1 + .06, 7.668, 7.785, z1 + .055, z1 + .15, "hrib"); k.span(x0 - 1.18, x1 + .06, 7.668, 7.690, z1 - .005, z1 + .055, "hrib")
        c0, c1 = x0 - 1.18, x0 - .055
        with k.on(tier=2, r=.005): k.span(c0, c1, 7.668, 7.690, z + .02, z1 - .008, "hrib"); k.span(c0 - .004, c0 + .02, 7.690, 7.785, z + .02, z1 + .05, "hrib")
        with k.on(tier=1, r=.003): k.span(x0 - 1.15, x1 + .03, 7.690, 7.755, z0 - .012, z0 + .001, "hsteel")
        self.block("Lock bulkhead port", -2.20, x0, 7.668, 7.90, DECK, 4.05); self.block("Lock bulkhead starboard", x1, 2.20, 7.70, 7.90, DECK, 4.05); self.block("Lock bulkhead header", x0, x1, 7.70, 7.90, z1, 4.05)
        self.block("Cell door leaf", x0 - .02, x1 + .018, a, b, z0, z1 + .02, body="Cell door")
        self.gate_panel(at, .76, 1.24, "Cell door, lock side", "CELL DOOR")
        # Spare cells: a rack for four on the door's case
        f = At(k, (0, 7.668, DECK), X); m = (c0 + c1) / 2
        with k.on(tier=1, r=.004): f.box(m - .36, m + .36, .30, 1.56, 0, .016, "hgun")
        for i in range(4):
            b0 = .40 + .29 * i
            with k.on(tier=1, r=.003):
                f.box(m - .32, m + .32, b0 - .030, b0 - .012, .016, .36, "hsteel"); f.box(m - .32, m - .306, b0 - .012, b0 + .13, .016, .30, "hsteel"); f.box(m + .306, m + .32, b0 - .012, b0 + .13, .016, .30, "hsteel"); f.box(m - .10, m + .10, b0 + .02, b0 + .12, .016, .040, "hvoid")
            f.text(str(i + 1), m - .335, b0 + .17, .035, "line", .0172); self.places.setdefault("cells", []).append(dict(position=tuple(f(m, b0 + .05, .20)), size=(.60, .32, .24), yaw=0))
        f.text("SPARE CELLS", m, 1.50, .034, "line", .0172); self.block("Cell rack", m - .36, m + .36, 7.30, 7.668, DECK + .33, DECK + 1.40)
        with k.on(tier=0): f.text("CREW ONLY IN\nCLEAN BOOTS", m, 2.02, .050, "line", .0012)

    def lock_small(self):
        """What a lock collects in a year of work."""
        k = self.k
        at = At(k, (-2.245, 5.30, DECK), Y)                                       # port wall above the suits' sleeves
        with k.on(tier=1, r=.003): at.box(-.50, .42, 2.32, 2.345, 0, .24, "hrib")
        with k.on(tier=0, r=.004):
            for i, m in enumerate(("hteal", "hliner", "hliner", "hand")): at.box(-.47 + .215 * i, -.29 + .215 * i, 2.346, 2.50 + .03 * (i % 2), .02, .21, m, .006)
        self.coil(at, .20, 2.18, .16, .60, "strap", 6, .006); self.coil(at, -.25, 2.18, .14, .50, "hcable", 6, .006)
        port = At(k, (-2.235, 7.62, DECK), Y); self.bottle(port, 0, .12, .070, .42); port.text("FIRE", 0, .67, .040, "line", .0012)
        hook = At(k, (2.245, 4.88, DECK), -Y)                                     # an apron on a hook aft of the bench
        with k.on(tier=0, r=.002): hook.tube([(0, 1.62, 0), (0, 1.60, .05), (0, 1.63, .06)], .006, "hsteel", 8, None, 3)
        with k.on(tier=1): k.sheet(lambda u, v: hook((u - .5) * (.10 + .26 * min(1, v * 2.2)) + .012 * sin(v * 9), 1.61 - .92 * v, .045 + .022 * sin(u * 15 + v * 2) * min(1, v * 2 + .25)), 22, 16, "hide", .002)

        # Port wall: the pump that empties this room, its pipes, and what the last crew wrote down
        w = At(k, (-2.235, 5.42, DECK), Y)
        with k.on(tier=1, r=.006): w.box(-.15, .27, .22, .66, 0, .11, "hteal"); w.box(-.13, .25, .24, .64, .11, .118, "hteal"); w.lathe((.16, .50, .118), (0, 0, 1), [(0, 0), (.075, 0), (.075, .016), (.055, .020), (0, .018)], "hgun", 24)
        with k.on(tier=1): w.tube([(-.06, .66, .05), (-.06, .855, .05)], .022, "hpipe", 12, None, 1); w.tube([(-.06, .84, .046), (-.06, .98, .046), (.38, .98, .046)], .022, "hpipe", 12, .06); w.tube([(.10, .66, .055), (.10, .855, .055)], .015, "hsteel", 10, None, 1)
        with k.on(tier=0, r=.002):
            for a in (.05, .24): w.box(a - .012, a + .012, .950, 1.010, -.002, .072, "hgun")
            for a in (-.10, -.06, -.02): w.box(a - .012, a + .012, .27, .44, .118, .1195, "hvoid", 0)
            w.lathe((.10, .845, .055), (0, 1, 0), [(0, 0), (.030, 0), (.030, .025), (0, .025)], "hsteel", 14)
        w.bolts([(a, b) for a in (-.11, .23) for b in (.26, .62)], .118, .008); w.text("LOCK PUMP", .125, .355, .022, "line", .1192)
        with k.on(tier=0, r=.001):
            q = At(k, (-2.245, 5.42, DECK), Y).turned(.06, 1.36, 0, "n", 1.5); q.box(-.13, .13, -.17, .17, 0, .010, "board"); q.rect(0, -.012, .215, .285, "paper", .0112); q.box(-.05, .05, .140, .172, .010, .022, "hsteel"); q.text("OUT          IN", 0, .100, .013, "cink", .0125)
            for i in range(8): q.rect(-.050, .072 - .026 * i, .078 - .016 * (i % 3), .004, "cink", .0125); q.rect(.052, .072 - .026 * i, .070 - .014 * ((i + 1) % 3), .004, "cink", .0125) if i < 7 else None
        k.wear("touch", w(.1, 1.3, 0), None, .30, .5); k.wear("cargo", w(-.5, .12, 0), w(.4, .14, 0), .15, .8)

    # ---------------------------------------------------------------- steps
    def steps(self):
        """Seven steps of twenty centimetres. The first stands in the lock, the rest ride with the cab on its springs."""
        k, S = self.k, STEPS; (x0, x1), n = S["x"], S["n"]
        for i in range(n):
            y, z = S["y"] + S["run"] * i, DECK + S["rise"] * (i + 1); last = i == n - 1
            with k.on(body="" if i == 0 else "Cab", tier=2, r=.005):
                y1 = 7.86 if i == 0 else y + S["run"] + .025 if not last else y + S["run"]
                k.span(x0 - (.026 if i else 0), x1 + (.026 if i else 0), y - .012 if i == 0 else y - .018, y1, z - .030, z, "hsteel")
                if i == 0: k.span(x0, x1, y, 7.86, DECK, z - .030, "hgun")
            with k.on(body="" if i == 0 else "Cab", tier=1, r=.0015):
                k.span(x0 + .03, x1 - .03, y + .030, (7.685 if i == 0 else y + S["run"] - .02), z, z + .0025, "grip"); k.span(x0 + .005, x1 - .005, y - .016 if i == 0 else y - .021, y - .001, z, z + .0030, "line")
            k.wear("touch", (x0 + .28, y + .02, z), (x1 - .28, y + .02, z), .16, 1, body="" if i == 0 else "Cab")
            self.block(f"Step {i + 1}", x0, x1, y, y + S["run"] + (.03 if not last else 0), z - .14 if i else DECK, z, "floor", body="" if i == 0 else "Cab")
        with k.on(body="Cab"):
            self.stairwell()

    def stairwell(self):
        """What closes the well under and beside the steps, below the crew's floor."""
        k, S = self.k, STEPS; (x0, x1) = S["x"]; y0, y1 = 7.995, 9.61
        z = lambda y: DECK + S["rise"] + (y - S["y"]) * S["rise"] / S["run"]
        with k.on(tier=2, r=.004):
            for x in (x0 - .032, x1 + .032): k.prism([(y0, z(y0) - .25), (y0, z(y0) + .06), (9.24, CAB - .012), (y1, CAB - .012), (y1, CAB - .26)], "x", x - .008, x + .008, "hrib")
            k.span(x0 - .030, x1 + .030, y0 + .04, 8.60, 1.556, 1.566, "hvoid", 0); k.slab([(x0 - .030, 8.60, 1.556), (x1 + .030, 8.60, 1.556), (x1 + .030, y1, 2.26), (x0 - .030, y1, 2.26)], .008, "hvoid")
