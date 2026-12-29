"""The works lock: a bench with drawers, lockers for what comes later, and the steps up to the crew."""
from cabinwork import *


class LockRoom(Cabinwork):
    def lock_inside(self):
        with self.inside("Lock inside", "Works lock"):
            self.lock_shell(); self.lock_door(); self.lock_aft(); self.workbench(); self.cabinet(); self.lock_front()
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
        with k.on(tier=1, r=.004):                                               # a moulding where the walls meet the ceiling
            for s in (1, -1): k.span(s * 2.232, s * (2.310 if s > 0 else 2.434), y0, 7.851, 4.016, 4.060, "hrib")
        # A year of boots along the walls, and of shoulders at the corners
        for s in (1, -1):
            for y in (5.0, 5.7, 7.3): k.wear("cargo", (s * 2.235, y - .3, z + .28), (s * 2.235, y + .3, z + .34), .17, .75)
        for x in (-1.62, -.56, .95, 2.10): k.wear("touch", (x, 7.67, z + .9), (x, 7.67, z + 1.5), .07, .8)
        k.wear("cargo", (-1.6, 7.665, z + .10), (-.6, 7.665, z + .12), .14, .8); k.wear("cargo", (1.0, 7.66, z + .20), (2.0, 7.66, z + .22), .16, .6)
        for y in (5.2, 6.4, 7.2): k.wear("cargo", (BENCH["x"] + .03, y - .2, z + .18), (BENCH["x"] + .03, y + .2, z + .2), .14, .7)
        # Overhead: three panels, lamps between them, the services from the hold go on forward above
        with k.on(tier=2, r=.004):
            for x1, x2 in ((-2.27, -.62), (-.32, .32), (.62, 2.27)): k.span(x1, x2, y0, 7.851, 4.05, 4.075, "hdark" if abs(x1 + x2) < .1 else "hliner")
            for s in (1, -1):
                k.span(s * .32, s * .62, y0, 7.851, 4.095, 4.110, "hdark", 0)
                for x in (.314, .6254): k.span(s * x - .006, s * x + .006, y0, 7.851, 4.052, 4.108, "hdark", 0)       # sides of the recess
        up = At(k, (0, 6.24, 4.0955), Y, X)                                        # faces down
        for s in (1, -1):
            for c in (-.72, .72): self.strip(up, c - .50, c + .50, s * .47 - .055, s * .47 + .055, f"Lock overhead {'starboard' if s > 0 else 'port'} {'fore' if c > 0 else 'aft'}", "lock", "holdlamp", "hrib", 2.2, .030)
        with k.on(tier=1):
            for x, r, m in ((-1.95, .026, "hsteel"), (-1.86, .020, "hpipe"), (1.95, .030, "hsteel")):
                k.tube([(x, y0 + .01, 3.955), (x, 7.78, 3.955)], r, m, 12, 1)
                for y in (5.0, 5.8, 6.6, 7.4):
                    with k.on(tier=0, r=.002): k.ring((x, y, 3.955), Y, r + .005, r, .026, "hgun", 16); k.span(x - .012, x + .012, y - .012, y + .012, 3.955 + r, 4.05, "hgun")
        # A rail overhead to hold in flight, run fore and aft beside the way through
        over = At(k, (0, 0, 4.0505), Y, X)                                         # girts that carry the ceiling panels
        for y in (5.42, 6.24, 7.06):
            for a, b in ((-2.225, -.64), (.64, 2.225)): self.rolled(over, y, a, b, mat="hliner", w=.040, h=.012, pitch=.8)
        # Rolled posts on the plain walls, clear of the plates the game mounts beside the doors
        aft, fore = At(k, (0, y0, DECK), -X), At(k, (0, yf, DECK), X)
        for a in (-2.10, -1.42, 1.42, 2.10): self.rolled(aft, a, 2.355, 2.76, mat="hliner", w=.044)
        for a in (-2.10, -1.42): self.rolled(aft, a, .108, 2.245, mat="hliner", w=.044)
        self.rolled(aft, 2.30, -2.21, 2.21, mat="hliner", flat=True, w=.044)
        self.rolled(fore, -1.965, .108, 2.76, mat="hliner", w=.050); self.rolled(At(k, (-2.245, 0, DECK), Y), 5.285, .985, 2.76, mat="hliner", w=.044)
        for at, a1, a2 in ((aft, -2.21, -.70), (aft, .70, 2.21), (fore, -2.21, -1.668), (fore, .655, .895)): self.kick(at, a1, a2, .003, .098, mat="hgun")
        self.rail(At(k, (0, 0, 4.05), Y, X), [(5.0, -.86, 0), (5.0, -.86, .11), (7.5, -.86, .11), (7.5, -.86, 0)])

    def lock_door(self):
        """Lining of the crew door's tunnel."""
        k, (a, b), z = self.k, DOOR["y"], DECK; top = DOOR["z"][1]
        with k.on(tier=2, r=.006):
            for y, e in ((a - .052, a), (b, b + .052)): k.span(-2.434, -2.200, y, e, z, top + .10, "hrib")
            k.span(-2.434, -2.200, a, b, top + .045, top + .10, "hrib")
            k.span(-2.398, -2.235, a - .052, b + .052, top + .10, 4.02, "hliner")
        # The casing of the door. Behind it is the frame of the hull, which takes ice and dust: a sleeve of rubber that the leaf shuts
        # against, and a face in the one colour that means a way out
        g0, g1, h0, h1 = DOOR["y"][0] + .055, DOOR["y"][1] - .055, 1.255, 3.450; c = .10
        e = lambda o: [(g0 + c + o * .414, h0 + o), (g1 - c - o * .414, h0 + o), (g1 - o, h0 + c + o * .414), (g1 - o, h1 - c - o * .414), (g1 - c - o * .414, h1 - o), (g0 + c + o * .414, h1 - o), (g0 + o, h1 - c - o * .414), (g0 + o, h0 + c + o * .414)]
        r = lambda o: [(g0 + o, h0 + o), (g0 + c, h0 + o), (g1 - c, h0 + o), (g1 - o, h0 + o), (g1 - o, h0 + c), (g1 - o, h1 - c), (g1 - o, h1 - o), (g1 - c, h1 - o), (g0 + c, h1 - o), (g0 + o, h1 - o), (g0 + o, h1 - c), (g0 + o, h0 + c)]
        t = lambda o: [e(o)[7], e(o)[0], e(o)[1], e(o)[2], e(o)[2], e(o)[3], e(o)[4], e(o)[4], e(o)[5], e(o)[6], e(o)[6], e(o)[7]]
        with k.on(tier=2, r=0): k.loft([[V((x, *p)) for p in e(o)] for x, o in ((-2.4735, -.020), (-2.4735, .024), (-2.456, .024), (-2.400, -.006), (-2.400, -.020))], "hrubber", False, True)
        with k.on(tier=2, r=0):
            for x1, x2 in ((-2.4045, -2.3965),):
                m = lambda f, o, x: [V((x, *p)) for p in f(o)]; I, O = t(-.004), r(-.098)
                for n in range(12):
                    p, q, u, v = I[n], I[(n + 1) % 12], O[(n + 1) % 12], O[n]; poly = [w for n_, w in enumerate((p, q, u, v)) if n_ == 0 or hypot(w[0] - (p, q, u, v)[n_ - 1][0], w[1] - (p, q, u, v)[n_ - 1][1]) > 1e-6]
                    if len(poly) > 2: k.prism(poly, "x", x1, x2, "hand")
        with k.on(tier=1, r=.002): k.span(-2.398, -2.190, a, b, z - .016, z + .008, "hsteel")
        self.touchpad("Lock lamps", At(k, (-2.245, b + .35, DECK), Y), 0, 1.20, ["lamps lock"])
        k.wear("touch", (-2.3, a, z + .008), (-2.3, b, z + .008), .25, 1); k.wear("touch", (-2.2, a - .02, z + .9), (-2.2, a - .02, z + 1.5), .10, .9); k.wear("touch", (-2.2, b + .02, z + .9), (-2.2, b + .02, z + 1.5), .10, .9)
        # The leaf itself, seen from inside. It passes the frame with two centimetres to spare, so nothing here is prouder than one
        d = At(k, (-2.4545, (a + b) / 2, 0), Y)
        with k.on(group="Lock inside", body="Crew door", tier=1, r=.003):
            for z1, z2 in ((1.44, 2.10), (2.22, 2.70)): d.box(-.40, .40, z1, z2, 0, .006, "hliner")
            k.lathe(d(0, 3.02, 0), d.n, [(.118, 0), (.165, 0), (.165, .008), (.118, .006)], "hgun", 28, True); k.disc(d(0, 3.02, .001), d.n, .116, "hvoid", 28)
        with k.on(group="Lock inside", body="Crew door", tier=0):
            k.wear("touch", d(-.3, 2.46, .006), d(.3, 2.46, .006), .14, .7, body="Crew door")
        # Grab rails either side, and a hook for a tether
        for y in (a - .10, b + .10): self.rail(At(k, (-2.2445 if y < a else -2.2345, y, DECK), Y), [(0, .82, 0), (0, .82, .07), (0, 1.62, .07), (0, 1.62, 0)] if y < a else [(0, .28, 0), (0, .28, .07), (0, .70, .07), (0, .70, 0)])

    # ---------------------------------------------------------------- aft wall
    def lock_aft(self):
        """Quilted panels in a steel frame fill the wall between the hold door and the corner."""
        k = self.k; at = At(k, (0, LOCK[0], DECK), -X)
        with k.on(tier=2, r=.006): at.box(.735, 2.19, .12, 2.10, 0, .022, "hrib")
        with k.on(tier=1, r=.004):
            for a in (.79, 1.475): self.padding(at, a, a + .66, (.18, .80, 1.42, 2.04), .022)

    # ---------------------------------------------------------------- bench
    def workbench(self):
        """2.25 m of ash top over drawers and lockers, and a lamp above it."""
        k, (y0, y1), z = self.k, BENCH["y"], DECK; h, L = BENCH["top"], y1 - y0
        at = At(k, (BENCH["x"] + .035, y1, z), -Y)                                 # a runs aft from the forward end, c points at the user
        with k.on(tier=2, r=.006): k.span(BENCH["x"], 2.235, y0 - .01, y1 + .01, z + h - .042, z + h, "bench")
        with k.on(tier=1, r=.003): k.span(BENCH["x"] - .006, BENCH["x"] + .002, y0 - .012, y1 + .012, z + h - .044, z + h - .004, "hsteel")
        k.wear("cargo", (BENCH["x"], y0 + .4, z + h), (BENCH["x"], y1 - .4, z + h), .16, .5)
        self.chest("Bench", at, 0, L, .10, h - .042, .62, "hteal", [(1.0, [(1.2, "drawer"), (1, "drawer"), (.75, "drawer")]), (1.0, [(1.2, "drawer"), (1, "drawer"), (.75, "drawer")]), (1.2, [(1, "doorR")]), (1.2, [(1, "doorL")])], pull="hsteel", inner="hgun")
        with k.on(tier=1, r=.004): at.box(.02, L - .02, 0, .10, -.58, -.05, "hgun")
        self.block("Bench", BENCH["x"], 2.25, y0 - .01, y1 + .01, z, z + h)
        wall = At(k, (2.245, y1, z), -Y)
        with k.on(tier=2, r=.004): wall.box(.06, 2.20, 1.06, 1.92, .012, .024, "hrib"); wall.box(.08, 2.18, 1.10, 1.13, -.002, .0125, "hrib"); wall.box(.08, 2.18, 1.85, 1.88, -.002, .0125, "hrib")
        with k.on(tier=1, r=.004):
            for i in range(3): self.padding(wall, .10 + .695 * i, .76 + .695 * i, (1.11, 1.49, 1.87), .024)
        # A steel hood carries the lamp over the bench
        with k.on(tier=2, r=.004): wall.box(.06, 2.20, 2.02, 2.045, 0, .30, "hrib"); wall.slab([(.06, 2.045), (2.20, 2.045), (2.20, 2.40), (.06, 2.40)], 0, .012, "hrib"); k.prism([(2.245 - .30, z + 2.045), (2.245, z + 2.40), (2.245 - .012, z + 2.40), (2.245 - .30, z + 2.060)], "y", y1 - 2.20, y1 - .06, "hrib")
        down = At(k, wall(1.13, 2.019, .245), -Y, -X)
        self.strip(down, -.95, .95, -.022, .022, "Bench", "bench", "holdlamp", "hgun", 1.8, .016)
        self.task_lamp((2.05, y0 + .22, z + h))

    def task_lamp(self, p):
        """Two arms on springs. The head turns where the hand puts it."""
        k, p = self.k, V(p); e, h = p + V((-.10, .06, .34)), p + V((-.34, .20, .50))
        A = self.part("Task lamp arm", p + Z * .03, "hinge", Z, -60, 60, tuple(lerp(p, e, .7)), "Swing the bench lamp", "lamp")
        with k.on(tier=1, r=.003): k.lathe(p, Z, [(0, 0), (.062, 0), (.062, .014), (.020, .028), (0, .028)], "hgun", 24)
        with k.on(body=A, tier=1, r=.002):
            k.cyl(p + Z * .029, p + Z * .06, .014, "hsteel", 14)
            for name, a, b in (("stem", p + Z * .055, e), ("link", e, h)):
                d = (b - a).cross(Z).normalized() * .011
                self.solid_face("Task lamp " + name, At(k, (a + b) / 2, d, b - a), .036, (b - a).length, -.010, .010)
                for q in (d, -d): k.tube([a + q, b + q], .0045, "hsteel", 8, 1)
                k.cyl(a - d * 1.8, a + d * 1.8, .010, "hgun", 12); k.cyl(b - d * 1.8, b + d * 1.8, .010, "hgun", 12)
        H = self.part("Task lamp head", h, "hinge", (h - e).cross(Z).normalized(), 0, 35, h + V((-.03, .02, -.05)), "Tilt the bench lamp", "lamp", parent=A)
        d = V((-.25, .05, -1)).normalized()
        with k.on(body=H, tier=1, r=.002): k.lathe(h - d * .03, d, [(0, 0), (.028, .004), (.034, .05), (.075, .115), (.075, .120), (.070, .116), (.030, .054), (0, .05)], "hand", 28)
        with k.on(body=H):
            radial = Z.cross(d).normalized()
            self.solid_face("Task lamp shade", At(k, h, radial, d.cross(radial)), .150, .150, -.030, .090)
        with k.on(group="Lamps task", body=H): k.disc(h + d * .075, d, .062, "holdlamp", 24)
        self.lamps.append(dict(kind="room", p=tuple(h + d * .08), d=tuple(d), radius=.062, finish="holdlamp", power=.8, cone=100, label="Task lamp", body=H, room=self.room, circuit="bench", u=(0, 1, 0), w=.12, h=.12))

    # ---------------------------------------------------------------- cabinet
    def cabinet(self):
        """Starboard of the steps: a plain steel cabinet where the ship's electronics will stand."""
        k = self.k; at = At(k, (0, 7.785, DECK), X); c = .13
        with k.on(tier=2, r=.005): at.box(.90, 2.12, .10, 2.36, 0, c - .008, "hrib"); at.box(.90, 2.12, 0, .10, 0, .08, "hgun")
        self.block("Cabinet", .90, 2.12, 7.655, 7.785, DECK, DECK + 2.36)
        with k.on(tier=1, r=.004):
            for a in (.905, 1.5125):
                for b1, b2 in ((.105, .85), (.856, 2.355)): at.box(a, a + .602, b1, b2, c - .010, c, "hrib"); at.box(a + .05, a + .552, b1 + .05, b2 - .05, c - .001, c + .005, "hrib")
        at.bolts([(a + e, b) for a in (.905, 1.5125) for e in (.024, .578) for b in (.13, .825, .885, 1.60, 2.33)], c, .007)
        with k.on(tier=1):                                                       # conduits rise to the ceiling
            for i in range(5): a = 1.20 + .17 * i; at.tube([(a, 2.36, .055), (a, 2.79, .055)], .020 - .003 * (i % 2), "hgun" if i % 2 else "hsteel", 12, None, 1); at.lathe((a, 2.36, .055), (0, 1, 0), [(0, 0), (.030, 0), (.030, .02), (0, .022)], "hsteel", 14)

    # ---------------------------------------------------------------- forward bulkhead, its door, cells
    def lock_front(self):
        k, z = self.k, DECK; (x0, x1), (z0, z1) = PASS["x"], PASS["z"]; at = At(k, (0, 7.785, DECK), X); h = CEIL - DECK
        with k.on(tier=2, r=.004):
            at.box(-2.27, x0 - .05, 0, h, -.055, 0, "hliner"); at.box(x1 + .05, 2.27, 0, h, -.055, 0, "hliner")       # the frame of the way through ends at the ceiling
        with k.on(tier=2, r=.005):                                               # frame, tunnel through the hull plate and rubber bellows to the sprung cell
            for a, b in ((x0 - .05, x0), (x1, x1 + .05)): k.span(a, b, 7.756, 7.905, z0 - .012, z1 + .05, "hand")
            k.span(x0, x1, 7.756, 7.905, z1, z1 + .05, "hand"); k.span(x0 - .048, x1 + .048, 7.86, 7.903, z0 - .010, z0 + .075, "hgun")
        with k.on(tier=1, r=.002):                                               # collar that holds the bellows to the frame
            for a, b in ((x0 - .070, x0 - .040), (x1 + .040, x1 + .070)): k.span(a, b, 7.862, 7.906, z0 - .020, z1 + .078, "hgun")
            k.span(x0 - .070, x1 + .070, 7.862, 7.906, z1 + .040, z1 + .078, "hgun")
        with k.on(tier=1, r=0):
            # Land the second fold inside the sprung frame before its aft edge.
            # Its upturned foot laps the moving riser, even at full extension.
            def q(e, y, turn):
                lo, hi = z0 + .02 - e + turn, z1 + .06 + e
                left, right = x0 - .055 - e, x1 + .055 + e
                return [V((x, y, zz)) for x, zz in ((left, lo), (right, lo), (right, hi), (left, hi))]
            fold = ((0, 7.900, 0), (0, 7.908, 0), (.05, 7.917, 0), (.05, 7.923, 0), (.004, 7.931, 0), (.004, 7.936, 0),
                    (.05, 7.944, 0), (.05, 7.950, 0), (0, 7.959, 0), (0, 7.973, .110), (0, 7.996, .110))
            k.loft([q(*f) for f in fold] + [q(e + .006, y, t) for e, y, t in fold[::-1]], "hrubber", False, True)
            k.span(x0 - .05, x1 + .05, 7.758, 7.903, DECK, z0 - .011, "hgun")                                        # under the sill, beside the first step
        a, b = CELLDOOR["leaf"]; w = x1 - x0
        # A rebated stop seals the leading edge. Leave 1 mm for the leaf to slide free.
        with k.on(tier=2, r=.0015):
            k.prism([(x1 + .019, a - .004), (x1 + .042, a - .004), (x1 + .042, b + .018),
                     (x1 + .005, b + .018), (x1 + .005, b + .001), (x1 + .019, b + .001)], "z", z0, z1 + .003, "hrubber")
        D = self.part("Cell door", ((x0 + x1) / 2, (a + b) / 2, (z0 + z1) / 2), "slide", -X, 0, -CELLDOOR["slide"], None, "Cell door", "door")
        with k.on(body=D, tier=2, r=.005): k.span(x0 - .022, x1 + .018, a, b, z0 + .008, z1 + .022, "hteal")
        with k.on(body=D, tier=1, r=.004):
            for y, s, u in ((a, -1, X), (b, 1, -X)):
                k.span(x0 + .10, x1 - .10, y, y + s * .006, z0 + .16, z0 + .82, "hteal"); q = At(k, ((x0 + x1) / 2, y, 0), u); q.slab(q.round(0, z0 + 1.17, .56, .36, .03), 0, .005, "hvoid"); q.box(-.17, .17, z0 + 1.155, z0 + 1.185, .002, .0075, "hsteel")
                q = At(k, ((x0 + x1) / 2, y, z0), u); h = w / 2 + .014
                e = -h if s < 0 else .012 - h                                       # ahead the leaf shuts against the rubber stop
                self.framed(q, e, h, .012, z1 - z0 + .018, 0, "hteal", .075, .005)
                for v in (.875, 1.42): q.box(e + .074, h - .074, v, v + .060, -.002, .005, "hteal")
                q.box(-w / 2 + .10, w / 2 - .10, 1.56, z1 - z0 - .125, -.002, .006, "hteal")
        with k.on(tier=1, r=.004):                                               # the leaf hangs in a slot under the ceiling, so the way through is open to there
            k.span(x0 - 1.18, x1 + .06, 7.668, 7.690, z1 - .005, 4.090, "hrib"); k.span(x1 + .035, x1 + .06, 7.690, 7.785, z1 - .005, 4.050, "hrib")
        c0, c1 = x0 - 1.18, x0 - .055
        with k.on(tier=2, r=.005): k.span(c0, c1, 7.668, 7.690, z + .02, z1 - .008, "hrib"); k.span(c0 - .004, c0 + .02, 7.690, 7.785, z + .02, z1 + .05, "hrib")
        with k.on(tier=1, r=.003): k.span(x0 - 1.15, x1 + .03, 7.690, 7.755, z0 - .012, z0 + .001, "hsteel")
        self.block("Lock bulkhead port", -2.20, x0, 7.668, 7.90, DECK, 4.05); self.block("Lock bulkhead starboard", x1, 2.20, 7.70, 7.90, DECK, 4.05); self.block("Lock bulkhead header", x0, x1, 7.70, 7.90, z1, 4.05)
        self.block("Cell door leaf", x0 - .02, x1 + .018, a, b, z0, z1 + .02, body="Cell door")
        f = At(k, (0, 7.668, DECK), X)
        with k.on(tier=1, r=.004): self.padding(f, c0 + .10, c1 - .10, (.20, .82, 1.44, 2.06), 0)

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
            with k.on(body="" if i == 0 else "Cab", tier=1, r=.0015):              # a rolled nose, the angle that carries it, and steel where the toe strikes
                nose, face = y - (.010 if i == 0 else .016), y + (0 if i == 0 else .004)
                e = (0, -.006, .022)[min(i, 2)]                                    # the second rides up and down between the jambs of the door
                k.cyl((x0 - e, nose, z - .0150), (x1 + e, nose, z - .0150), .0145, "hsteel", 14)
                k.span(x0 + .004, x1 - .004, face - .006, face + .002, z - .060, z - .029, "hsteel"); k.span(x0 + .004, x1 - .004, face - .005, face + .002, z - (.196 if i != 1 else .108), z - (.140 if i != 1 else .096), "hsteel")
                k.bolts([(x, face - .006, z - .046) for x in seams(x0 + .06, x1 - .06, 4)], -Y, .007, "hbolt")
                if 0 < i and not last:                                             # the top step lies above the stringers
                    for x, way in ((x0 - .0245, X), (x1 + .0245, -X)): k.bolts([(x, y + q, z + .032) for q in (.075, .215)], way, .008, "hbolt")
            with k.on(body="" if i == 0 else "Cab", tier=0, r=.0008):              # ribs across the rubber of the tread
                for q in (range(1) if i == 0 else range(6)): k.span(x0 + .045, x1 - .045, y + .044 + .034 * q, y + .060 + .034 * q, z + .001, z + .0045, "hrubber")
            k.wear("touch", (x0 + .28, y + .02, z), (x1 - .28, y + .02, z), .16, 1, body="" if i == 0 else "Cab")
            self.block(f"Step {i + 1}", x0, x1, y, y + S["run"] + (.03 if not last else 0), z - .14 if i else DECK, z, "floor", body="" if i == 0 else "Cab")
        with k.on(body="Cab", tier=2, r=.002):                                     # risers, set back under the nosing. The lowest leaves room for the springs over the step that stands still
            for i in range(1, n):
                y, z = S["y"] + S["run"] * i, DECK + S["rise"] * (i + 1); k.span(x0 - .026, x1 + .026, y + .004, y + .014, z - S["rise"] - .004 if i > 1 else 1.54, z - .028, "hrib")
        with k.on(body="Cab"):
            self.stairwell()

    def stairwell(self):
        """What closes the well under and beside the steps, below the crew's floor."""
        k, S = self.k, STEPS; (x0, x1) = S["x"]; y0, y1 = 7.995, 9.61
        z = lambda y: DECK + S["rise"] + (y - S["y"]) * S["rise"] / S["run"]
        with k.on(tier=2, r=.004):
            for x in (x0 - .032, x1 + .032): k.prism([(y0, 1.558), (y0, z(y0) + .06), (9.24, CAB - .012), (y1, CAB - .012), (y1, 2.258), (8.60, 1.558)], "x", x - .008, x + .008, "hrib")       # down to the bottom of the well, so nobody looks past it into the keel
            for x in (x0 - .036, x1 + .036): k.beam((x, y0 + .004, z(y0) + .058), (x, 9.235, z(9.235) + .058), .034, .014, "hsteel")       # flange along the top of both stringers
            k.span(x0 - .030, x1 + .030, y0 + .04, 8.60, 1.556, 1.566, "hvoid", 0); k.slab([(x0 - .030, 8.60, 1.556), (x1 + .030, 8.60, 1.556), (x1 + .030, y1, 2.26), (x0 - .030, y1, 2.26)], .008, "hvoid"); k.span(x0 - .030, x1 + .030, y1 - .014, y1 - .002, 2.25, CAB - .021, "hvoid", 0)          # and up to the crew's floor
