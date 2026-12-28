"""The hold: ribs, wooden boards, lashing rails, case stands, the chain hoist on its beam and the two parking places."""
from fitout import *

# Bay by bay from the ramp forward: what hangs there, and what has happened to the wall
HUNG = {1: ["", "rope", "web", "shackles", "empty", "chocks", "", "both", "one", "", ""], -1: ["", "empty", "", "rope", "", "web", "net", "", "shackles", "rope", ""]}
WORN = {1: ["", "", "new", "", "dent", "", "", "", "patch", "", "new"], -1: ["patch", "", "", "gone", "", "", "new", "dent", "", "", ""]}
BAYS = [HOLD[0] + i * (LOCK[1] - HOLD[0]) / 14 for i in range(12)]          # the same ribs the outside shows
WALLS = {1: lambda k, y=0.0: At(k, (CLEAR, y, DECK), -Y), -1: lambda k, y=0.0: At(k, (-CLEAR, y, DECK), Y)}
CRUCK = [(3.42, 2.20), (3.98, 1.70)]                                        # knee braces from wall to beam, (z, x)


class HoldRoom(Fitout):
    def hold_inside(self):
        with self.inside("Hold inside", "Hold"):
            self.hold_deck(); self.hold_walls(); self.hold_roof(); self.hold_front(); self.hold_stern(); self.berths(); self.stands(); self.hoist()

    # ---------------------------------------------------------------- floor
    def hold_deck(self):
        k, (y0, y1) = self.k, HOLD; z = DECK
        rails = (-2.075, -.36, .72, 2.075)                                   # flush lashing rails between the plates
        edges = [-2.20] + [x + s * .035 for x in rails for s in (-1, 1)] + [2.20]
        with k.on(tier=2, r=0): k.span(-2.39, 2.39, y0 + .018, y1 + .20, 1.172, z - .016, "hvoid")
        rows = [y0 + .018] + BAYS[2:-1:2] + [y1]
        for i in range(0, len(edges), 2):
            for a, b in zip(rows, rows[1:]):
                with k.on(tier=2, r=.003): k.span(edges[i] + .004, edges[i + 1] - .004, a + .003, b - .003, z - .016, z, "deck")
                w = edges[i + 1] - edges[i]
                if w > .2: k.bolts([(x, y, z) for x in (edges[i] + .035, edges[i + 1] - .035) for y in seams(a + .05, b - .05, 5)], Z, .010, "hbolt", .0016)
        with k.on(tier=0): k.chequer(-.30, .66, y0 + .03, y1 - .02, z, "deck", .064); k.chequer(-2.02, -.42, y0 + .03, y1 - .02, z, "deck", .064); k.chequer(.78, 2.02, y0 + .03, y1 - .02, z, "deck", .064)
        for x in rails:
            with k.on(tier=1, r=.002):
                for s in (-1, 1): k.span(x + s * .0145, x + s * .034, y0 + .02, y1 - .01, z - .016, z + .003, "hsteel")
                k.span(x - .0145, x + .0145, y0 + .02, y1 - .01, z - .0155, z - .012, "hvoid", 0)
            with k.on(tier=0, r=0):
                for i in range(int((y1 - y0) / .10)): k.span(x - .0145, x + .0145, y0 + .05 + i * .10, y0 + .074 + i * .10, z - .012, z + .003, "hsteel")
        # Lane between load and vehicles, painted once and walked thin
        with k.on(tier=1):
            for x in (-.30, .66): k.rect((x, (y0 + y1) / 2, z), X, Y, .045, y1 - y0 - .30, "line", .0006)
        k.wear("cargo", (-1.0, y0, z), (-1.0, -.2, z), .55, .8); k.wear("touch", (.18, y0, z), (.18, y1, z), .40, .9)
        for x, y in ((2.12, -8.1), (-2.12, 4.2)):                            # scuppers
            with k.on(tier=0, r=.002): k.lathe((x, y, z), Z, [(0, .001), (.05, .001), (.05, .004), (0, .004)], "hsteel", 20)
        with k.on(tier=1, r=.004):
            for s in (1, -1): k.span(s * 2.165, s * 2.33, y0 + .018, y1, z, z + .085, "hrib")          # kerb a wheel meets before it meets the boards

    # ---------------------------------------------------------------- walls
    def hold_walls(self):
        k, (y0, y1) = self.k, HOLD
        for s in (1, -1):
            n = -X * s
            for i, y in enumerate(BAYS):
                y = max(y, y0 + .095)
                with k.on(tier=2, r=.005):
                    k.box((s * 2.300, y, 2.69), (.17, .085, 2.86), "hrib"); k.box((s * 2.208, y, 2.62), (.016, .17, 2.72), "hrib")
                    # knee: a web with a lightening hole and a flange along its long edge
                z1, x1 = CRUCK[0]; z2, x2 = CRUCK[1]
                with k.on(tier=1, r=.003):
                    k.web([(s * 2.215, z1), (s * 2.215, 4.05), (s * x2, 4.05), (s * x2, z2)] if s > 0 else [(s * x2, z2), (s * x2, 4.05), (s * 2.215, 4.05), (s * 2.215, z1)], [(s * 2.085, 3.905, .062)], "y", y - .006, y + .006, "hrib")
                    k.beam((s * 2.206, y, z1 - .01), (s * (x2 - .006), y, z2 - .004), .11, .012, "hrib", (s * -.5, 0, -.5))
                k.bolts([(s * 2.200, y + q, z) for q in (-.060, .060) for z in seams(1.42, 3.36, 7)], n, .010, "hbolt")
            for i, (a, b) in enumerate(zip(BAYS, BAYS[1:])):
                a = max(a, y0 + .095); self.hold_bay(s, i, a + .0425, b - .0425)

    def hold_bay(self, s, i, a, b):
        """Corrugated liner, five wooden boards that take the knocks, and a steel rail to lash to."""
        k, n, R = self.k, -X * s, random.Random(31 * i + s)
        m, w = 9, b - a
        kind = (WORN[s] + [""] * 11)[i]; hits = [(a + w * .45, 2.86, .30, .050), (a + w * .72, 3.45, .16, .022)] if kind == "dent" else []
        hollow = lambda y, z: sum(h * np.exp(-1.7 * (hypot(y - p, z - q) / r) ** 2.2) for p, q, r, h in hits)       # something heavy swung into it once
        # The liner is one folded sheet
        prof = []
        for j in range(m):
            c = a + w * j / m; p = w / m; prof += [(c + p * .02, 2.386), (c + p * .20, 2.352), (c + p * .62, 2.352), (c + p * .80, 2.386)]
        prof = [(a, 2.386)] + prof + [(b, 2.386)]; zs = [DECK, 4.12] if not hits or k.lod else [DECK, 2.30] + [2.30 + .06 * t for t in range(1, 25)] + [4.12]
        with k.on(tier=2):
            if k.lod < 2:
                for (ya, xa), (yb, xb) in zip(prof, prof[1:]):
                    for za, zb in zip(zs, zs[1:]):
                        q = [V((s * min(2.3975, x + hollow(y, z)), y, z)) for y, x, z in ((ya, xa, za), (yb, xb, za), (yb, xb, zb), (ya, xa, zb))]; e = normal(q); e = e if e.dot(n) > 0 else -e
                        k.raw(*wind(np.array([tuple(q[t]) for t in (0, 1, 2, 0, 2, 3)]), np.array([tuple(e)] * 6)), "hliner")
            else: k.span(s * 2.36, s * 2.38, a, b, DECK, 4.12, "hliner", 0)
        if kind == "patch":                                                    # a doubler over a tear
            with k.on(tier=1, r=.003): k.span(s * 2.352, s * 2.344, a + w * .24, a + w * .74, 3.24, 3.62, "hrib")
            k.bolts([(s * 2.344, a + w * (.24 + .5 * t), z) for t in (.05, .28, .5, .72, .95) for z in (3.265, 3.595)] + [(s * 2.344, a + w * (.24 + .5 * t), z) for t in (.05, .95) for z in (3.35, 3.43, 3.51)], n, .007, "hbolt")
        face = {}
        for j, (z, h) in enumerate(((1.475, .235), (1.735, .235), (1.995, .235), (2.62, .20), (3.06, .20))):
            t, g = R.uniform(-.004, .004), R.uniform(-.0025, .0025)
            face[j] = 2.2162 - 2.217 - abs(t)
            if kind == "gone" and j == 3: continue                             # nobody has cut a new one yet
            new = kind == "new" and j in (1, 3); wood = "board3" if new and k.lod == 0 else "board2" if R.random() < .30 else "board"
            with k.on(tier=2, r=.005): k.box((s * (2.238 + abs(t)), (a + b) / 2 + g, z + t), (.042, w - .014, h), wood, Matrix.Rotation(t * .8, 3, "X"))
            k.bolts([(s * (2.217 + abs(t)), y, z + q) for y in (a + .055, b - .055) for q in (-h * .30, h * .30)], n, .009, "hbolt", .003)
            if j < 3 and not new: k.wear("cargo", (s * 2.217, a, z), (s * 2.217, b, z), .10, .30 + .19 * R.random())
        for q in (a + .012, b - .012):                                        # battens the boards are bolted to
            with k.on(tier=1, r=0): k.span(s * 2.260, s * 2.345, q - .010, q + .010, 1.34, 3.18, "hrib")
        with k.on(tier=1, r=.003):                                            # lashing rail
            for z in (2.262, 2.338): k.span(s * 2.215, s * 2.27, a, b, z - .008, z + .008, "hsteel")
            k.span(s * 2.262, s * 2.27, a, b, 2.262, 2.338, "hsteel", 0)
        with k.on(tier=0, r=.002):
            for q in seams(a + .10, b - .10, 4): k.cyl((s * 2.236, q, 2.255), (s * 2.236, q, 2.345), .009, "hbolt", 10)
        k.wear("touch", (s * 2.216, a, 2.30), (s * 2.216, b, 2.30), .06, .45)
        at = At(k, (s * 2.215, (a + b) / 2, 0), -Y * s)
        hang = (HUNG[s] + [""] * 11)[i]                                         # some hooks are empty, because somebody took what hung there
        if hang == "rope": self.coil(at, .22, 3.16, .15, .62, "strap", 5, .0075, "hsteel", R)
        if hang == "web": self.coil(at, -.24, 3.16, .16, .55, "web", 4, .009, "hsteel", R)
        if hang == "both": self.coil(at, -.20, 3.16, .15, .60, "strap", 4, .0075, "hsteel", R); self.coil(at, .16, 3.12, .17, .50, "web", 5, .009, "hsteel", R)
        if hang == "shackles":
            for q in (-.10, .02, .14): self.shackle(at, q, 3.06, R.uniform(-.2, .2))
        if hang == "one": self.shackle(at, -.10, 3.06, .15)
        if hang in ("empty", "one"):
            with k.on(tier=0):
                for q in ((-.24, .20) if hang == "empty" else (.02, .14)): at.tube([(q, 3.14, -.012), (q, 3.154, .012), (q, 3.154, .085), (q, 3.195, .10)], .007, "hsteel", 8, .012)
        if hang == "chocks":
            with k.on(tier=1, r=.004):
                at.box(-.24, .24, 2.66, 2.672, -.002, .15, "hsteel"); at.box(-.24, .24, 2.672, 2.72, .145, .15, "hsteel")
                for q in (-.13, .06): at.slab([(q - .08, 2.6725), (q + .08, 2.6725), (q + .07, 2.80), (q + .01, 2.82)], .010, .135, "hrubber")
        if hang == "net":                                                      # cargo net rolled up in two ties
            with k.on(tier=1): k.tube([at(-.42, 2.86, .085), at(0, 2.845, .090), at(.42, 2.86, .085)], [.070, .078, .066], "web", 14, 4)
            with k.on(tier=1):
                for q in (-.26, .24): at.torus((q, 2.853, .088), (1, 0, 0), .080, .010, "strap", 20, 6); at.tube([(q, 2.93, .088), (q, 3.02, .04), (q, 3.05, -.004)], .008, "strap", 7)
        with k.on(tier=0):                                                     # what forty loads wrote on the boards
            if i == 3 and s < 0: at.text("NOT A STEP", 0, 1.735, .055, "hink", face[1])
            if i == 6 and s > 0: at.text("RED PUMP\nRETURN TO YARD", .10, 2.645, .036, "hink", face[3])
            if i == 8 and s < 0: at.text("7  8  9  10  11", -.05, 2.62, .040, "hink", face[3])
        if i % 2 == 0:
            d = V((-s * .747, 0, -.665)); l = At(k, (s * 1.975, (a + b) / 2, 3.722), Y, d.cross(Y))     # between the knees, tilted at the deck
            with k.on(tier=2, r=.003):
                for q in (-.40, .40): k.box((s * 2.146, (a + b) / 2 + q, 3.935), (.61, .03, .022), "hrib", Matrix.Rotation(-s * .9, 3, "Y"))
            self.strip(l, -.44, .44, -.045, .045, f"Hold {'starboard' if s > 0 else 'port'} {i // 2 + 1}", "hold", "holdlamp", "hrib", 2.4, .040, "hsteel")

    def shackle(self, at, a, b, tilt=0.0):
        with self.k.on(tier=0, r=.002):
            at.cyl((a, b + .02, -.012), (a, b + .02, .062), .006, "hsteel", 8); q = at.turned(a, b + .012, .040, "n", degrees(tilt))
            q.tube([(-.026, -.085, 0), (-.030, -.045, 0), (-.018, -.004, 0), (0, .004, 0), (.018, -.004, 0), (.030, -.045, 0), (.026, -.085, 0)], .007, "tool", 8, None, 3); q.cyl((-.042, -.085, 0), (.040, -.085, 0), .008, "hand", 10)

    # ---------------------------------------------------------------- overhead
    def hold_roof(self):
        k, (y0, y1) = self.k, HOLD
        with k.on(tier=2, r=0):
            k.span(-2.13, 2.13, y0 + .02, y1, 4.335, 4.350, "hdark")
            for s in (1, -1): k.slab([(s * 2.375, y0 + .02, 4.115), (s * 2.375, y1, 4.115), (s * 2.12, y1, 4.345), (s * 2.12, y0 + .02, 4.345)][::s], .006, "hdark")
        for y in BAYS:
            y = max(y, y0 + .095)
            with k.on(tier=2, r=.004):
                k.span(-2.215, 2.215, y - .055, y + .055, 4.050, 4.064, "hrib"); k.span(-2.20, 2.20, y - .007, y + .007, 4.064, 4.186, "hrib", 0); k.span(-2.28, 2.28, y - .055, y + .055, 4.186, 4.200, "hrib")
            with k.on(tier=1, r=.003):
                for x in (-1.4, -.28, .28, 1.4): k.span(x - .006, x + .006, y - .050, y + .050, 4.064, 4.186, "hrib", 0)
        # Services lie on the beams. Red-brown is coolant, the rest is power, air and water
        ya, yb = y0 + .03, y1 + .02
        for x, r, m in ((-1.80, .034, "hsteel"), (-1.70, .024, "hpipe"), (-1.62, .024, "hpipe"), (1.62, .042, "hsteel"), (1.76, .020, "hsteel"), (-.92, .027, "hsteel")):
            with k.on(tier=1): k.tube([(x, ya, 4.202 + r), (x, yb, 4.202 + r)], r, m, 12, 1)
            for y in BAYS[::2]:
                with k.on(tier=0, r=.002): k.ring((x, max(y, y0 + .1), 4.202 + r), Y, r + .005, r, .028, "hgun", 16)
        rnd = random.Random(5)
        with k.on(tier=1):
            for i in range(9):
                x = .78 + .038 * i; r = rnd.choice((.011, .014, .017)); m = ("hcable", "hcable", "strap", "hcable", "hcable", "hteal", "hcable", "hcable", "hcable")[i]
                k.tube([(x + rnd.uniform(-.008, .008), ya + (yb - ya) * j / 12, 4.206 + r + rnd.uniform(0, .010) - .012 * (j % 2)) for j in range(13)], r, m, 7, 2)
        with k.on(tier=0, r=.002):
            for y in BAYS[1:]: k.span(.75, 1.115, y - .070, y - .058, 4.180, 4.2075, "hsteel")           # combs that keep the looms apart
        # Two runways of the bridge crane, bolted up under every roof beam
        z0, z1 = RUNWAY["z"]; r0, r1 = RUNWAY["y"]
        for x in RUNWAY["x"]:
            with k.on(tier=2, r=.003): k.ibeam((x, r0, (z0 + z1) / 2), (x, r1, (z0 + z1) / 2), .10, z1 - z0, "hoist", tw=.010, tf=.014)
            for y in BAYS[1:]:
                with k.on(tier=0, r=.002):
                    for s in (-1, 1): k.span(x + s * .028, x + s * .066, y - .042, y + .042, z1 - .026, z1 + .001, "hsteel")
                k.bolts([(x + s * .054, y + q, z1 - .026) for s in (-1, 1) for q in (-.024, .024)], -Z, .008, "hbolt")
            with k.on(tier=1, r=.004):
                for y in (r0 + .02, r1 - .02): k.box((x, y, z0 + .055), (.096, .030, .105), "hrubber")
            k.wear("cargo", (x, r0, z0), (x, r1, z0), .06, .8)

    def hoist(self):
        """Bridge crane. The girder rolls along the ship, the hoist rolls across it, the hook goes down to the deck. So it reaches every stand and the head of the ramp."""
        k, C, H = self.k, CRANE, HOIST; y, x, (z0, z1), (x0, x1) = C["y"], C["x"], C["z"], C["span"]; r = RUNWAY["z"][0]
        G = self.part("Hoist bridge", (0, y, r), "slide", Y, C["run"][0] - y, C["run"][1] - y, None, "Hoist bridge", "hoist")
        with k.on(body=G, tier=2, r=.004): k.ibeam((x0, y, (z0 + z1) / 2), (x1, y, (z0 + z1) / 2), .10, z1 - z0, "hoist", tw=.010, tf=.014)
        with k.on(body=G, tier=1, r=.004):
            for q in RUNWAY["x"]:
                k.span(q - .085, q + .085, y - .17, y + .17, z1 - .002, z1 + .010, "hoist")
                for s in (1, -1):
                    k.span(q + s * .062, q + s * .072, y - .165, y + .165, z1 - .001, r + .072, "hoist")
                    for e in (-.115, .115): k.cyl((q + s * .063, y + e, r + .0355), (q + s * .020, y + e, r + .0355), .021, "hsteel", 20); k.cyl((q + s * .072, y + e, r + .0355), (q + s * .082, y + e, r + .0355), .011, "hbolt", 6)
            for q in (x0 + .02, x1 - .02): k.box((q, y, (z0 + z1) / 2), (.030, .094, .10), "hrubber")
            k.box((RUNWAY["x"][0] + .02, y + .09, z1 - .055), (.20, .09, .09), "hgun", None, .008); k.box((RUNWAY["x"][0] + .02, y + .03, z1 - .055), (.05, .06, .05), "hgun")                    # travel motor
        with k.on(body=G, tier=0):
            for s in (1, -1): k.text("1 T", (.25, y + s * .0052, (z0 + z1) / 2), X * -s, Z, .07, "hink", .001)
        T = self.part("Hoist trolley", (x, y, z0), "slide", X, C["cross"][0] - x, C["cross"][1] - x, None, "Hoist trolley", "hoist", parent=G)
        c = y + C["hook"]; m = z0 - .025                                        # the machine hangs beside the girder and not below it, which leaves the hook its height
        with k.on(body=T, tier=1, r=.004):
            for s in (1, -1):
                k.span(x - .13, x + .13, y + s * .062, y + s * .072, z0 - .055, z0 + .062, "hoist")
                for e in (-.085, .085): k.cyl((x + e, y + s * .063, z0 + .0355), (x + e, y + s * .020, z0 + .0355), .021, "hsteel", 20); k.cyl((x + e, y + s * .072, z0 + .0355), (x + e, y + s * .082, z0 + .0355), .011, "hbolt", 6)
            for e in (-.09, .09): k.cyl((x + e, y - .16, z0 - .036), (x + e, y + .08, z0 - .036), .012, "hsteel", 12)
            k.box((x, c, m), (.30, .17, .19), "hoist", None, .018); k.lathe((x - .15, c, m), -X, [(0, 0), (.080, 0), (.088, .015), (.088, .13), (.070, .15), (0, .15)], "hgun", 28); k.lathe((x + .15, c, m), X, [(0, 0), (.078, 0), (.078, .030), (.05, .045), (0, .045)], "hoist", 28)
            k.box((x + .02, c - .115, m - .025), (.16, .06, .13), "hgun", None, .010)
            k.soft((x - .115, c + .005, m - .180), (.11, .11, .17), "web", .03)      # the slack end of the chain falls into a cloth bag
            k.box((x, c, m - .102), (.06, .05, .018), "hsteel")
        with k.on(body=T, tier=0):
            k.text("1 T", (x - .07, c - .0852, m + .055), X, Z, .045, "hink", .001)
            for i in range(9): k.ring((x - .172 - i * .012, c, m), X, .093, .086, .004, "hgun", 28, 0)
        o = m - .115                                                             # where the chain leaves the machine
        L = self.body("Hoist chain", (x, c, o), "repeat", T, axis=(0, 0, -1), min=0, max=H["drop"], role="hoist", room=self.room, step=H["pitch"], follows="Hoist hook")
        K = self.part("Hoist hook", (x, c, o - .060), "slide", -Z, 0, H["drop"], (x, c, o - .200), "Hoist hook", "hoist", parent=T)
        # One pitch is two links, a quarter turn apart
        with k.on(body=L, tier=1, r=0):
            for i, (u, z) in enumerate(((X, o + .015), (Y, o - .015))): self.link((x, c, z), u, .019, .0115, .0042, "tool")
        with k.on(body=K, tier=1, r=.003):
            k.lathe((x, c, o - .035), -Z, [(0, 0), (.018, 0), (.030, .012), (.034, .100), (.026, .138), (0, .138)], "hoist", 20); k.cyl((x, c, o - .170), (x, c, o - .200), .011, "hsteel", 14)
            q = [V((x, c, o - .200)) + V((a, 0, b)) for a, b in ((0, .006), (0, -.015), (.020, -.038), (.040, -.068), (.036, -.104), (.004, -.124), (-.030, -.110), (-.040, -.076), (-.034, -.056))]
            k.tube(q, [.011, .012, .013, .015, .016, .016, .014, .010, .006], "tool", 12, 1 if k.lod else 1); k.beam((x + .016, c, o - .225), (x - .034, c, o - .264), .010, .004, "hand", Y)
        self.places["hoist"] = dict(seat=(x, c, o - .200 - .118), beams=[[(q, RUNWAY["y"][0], r), (q, RUNWAY["y"][1], r)] for q in RUNWAY["x"]])

    def link(self, p, u, h, w, r, mat):
        """One chain link, h and w its half height and half width along the middle of the wire."""
        p, n = V(p), 6 if self.k.lod == 0 else 3
        pts = [p + u * w * cos(pi * i / n) + Z * (w * sin(pi * i / n) + (h - w)) for i in range(n + 1)] + [p + u * w * cos(pi * i / n) + Z * (w * sin(pi * i / n) - (h - w)) for i in range(n, 2 * n + 1)]
        self.k.tube(pts + pts[:2], r, mat, 7, 1, cap=False)

    # ---------------------------------------------------------------- forward bulkhead and its door
    def hold_front(self):
        k, (y0, y1), g = self.k, HOLD, GATE
        aft, fore, w = At(k, (0, y1, DECK), X), At(k, (0, LOCK[0], DECK), -X), g["x"]; H, top = 4.10 - DECK, g["top"] - DECK
        # Two skins with a pocket between them. The leaf disappears to starboard, so nothing swings into cargo
        for at, m, s in ((aft, "hliner", 1), (fore, "hliner", -1)):
            with k.on(tier=2, r=.003):
                for a1, a2 in ((-2.33, -w - .06), (w + .06, 2.33)): at.box(a1, a2, 0, H, -.040, 0, m)
                at.box(-w - .06, w + .06, top + .06, H, -.040, 0, m); at.box(-2.13, 2.13, H, 4.334 - DECK, -.040, 0, m)
        with k.on(tier=1, r=0): k.span(-2.12, 2.12, y1 + .04, y1 + .16, 4.30, 4.334, "hdark")
        with k.on(tier=1, r=0):                                                # pocket ends and floor track
            k.span(2.02, 2.06, y1 + .04, y1 + .16, DECK, 3.6, "hrib"); k.span(-w - .06, -w - .02, y1 + .04, y1 + .16, DECK, 3.46, "hrib"); k.span(-w - .02, 2.02, y1 + .04, y1 + .16, 3.45, 3.49, "hrib")
        with k.on(tier=2, r=.006):                                             # frame in the one colour that means hands on
            for s in (-1, 1): k.span(s * w, s * (w + .07), y1 - .022, y1 + .048, DECK, g["top"] + .07, "hand"); k.span(s * w, s * (w + .07), y1 + .152, y1 + .222, DECK, g["top"] + .07, "hand")
            for a, b in ((y1 - .022, y1 + .048), (y1 + .152, y1 + .222)): k.span(-w, w, a, b, g["top"], g["top"] + .07, "hand")
            k.span(-w, w, y1 - .022, y1 + .048, DECK, DECK + .012, "hsteel"); k.span(-w, w, y1 + .152, y1 + .222, DECK, DECK + .012, "hsteel"); k.span(-w, w, y1 + .048, y1 + .152, DECK - .014, DECK - .002, "hsteel")
        with k.on(tier=1, r=.003):
            for s in (-1, 1):
                for a in (y1 + .048, y1 + .144): k.span(s * (w - .012), s * w, a, a + .008, DECK, g["top"], "hrubber")
        for s in (-1, 1): k.wear("touch", (s * (w + .03), y1 - .02, DECK + .7), (s * (w + .03), y1 - .02, DECK + 1.6), .12, .8); k.wear("touch", (s * (w + .03), y1 + .22, DECK + .7), (s * (w + .03), y1 + .22, DECK + 1.6), .12, .8)
        a, b = g["leaf"]; D = self.part("Hold door", (0, (a + b) / 2, DECK + 1.08), "slide", X, 0, g["slide"], None, "Hold door", "door")
        with k.on(body=D, tier=2, r=.006): k.span(-w - .015, w + .025, a + .006, b - .006, DECK + .004, g["top"] + .030, "hteal")
        with k.on(body=D, tier=1, r=.004):
            for y, s in ((a + .006, -1), (b - .006, 1)):
                for z1, z2 in ((DECK + .12, DECK + .74), (DECK + 1.62, DECK + 2.04)): k.span(-w + .08, w - .08, y, y + s * .005, z1, z2, "hteal")
                at = At(k, (0, y, DECK), X if s < 0 else -X)
                at.slab(at.round(0, 1.18, .64, .40, .03), 0, .005, "hvoid"); at.box(-.20, .20, 1.165, 1.195, .002, .007, "csteel")
            k.text("LOCK", (0, a + .001, DECK + 1.83), X, Z, .15, "line", .001); k.text("HOLD", (0, b - .001, DECK + 1.83), -X, Z, .15, "line", .001)
        self.gate_panel(aft, 1.02, 1.30, "Hold door, hold side", "HOLD DOOR"); self.gate_panel(fore, -1.02, 1.30, "Hold door, lock side", "HOLD DOOR")
        for n, a1, a2 in (("port", -2.33, -w), ("starboard", w, 2.33)): self.block("Hold bulkhead " + n, a1, a2, y1, LOCK[0], DECK, 4.05)
        self.block("Hold bulkhead header", -w, w, y1, LOCK[0], g["top"], 4.05); self.block("Hold door leaf", -w - .015, w + .025, a, b, DECK, g["top"] + .03, body="Hold door")
        for x1, x2 in ((-2.1, -.8), (.8, 2.1)): k.wear("cargo", (x1, y1, DECK + .25), (x2, y1, DECK + .3), .22, .7)
        k.wear("touch", (-.3, a + .006, DECK + 1.0), (.4, a + .006, DECK + 1.4), .20, .5, body=D); k.wear("cargo", (-.4, a, DECK + .2), (.4, a, DECK + .2), .16, .65, body=D); k.wear("cargo", (-.4, b, DECK + .2), (.4, b, DECK + .2), .16, .65, body=D)
        # Starboard of the door: hoist pendant, load board. Port: extinguisher, broom, wedges
        self.plate(aft, 1.52, 1.36, .20, .34); self.pendant(aft, 1.52, 1.40)
        self.plate(aft, 1.52, 1.92, .74, .46, 0, "hliner", .010); self.stow_board(aft, 1.52, 1.92)
        self.bottle(aft, -.92, .62, .075, .46); aft.text("FIRE", -.92, 1.32, .05, "hand", .001)
        with k.on(tier=0, r=.002):
            for a, h, m in ((-1.18, 1.45, "broom"), (-1.36, 1.30, "shovel")): self.longtool(aft, a, .10, h, m)
        aft.text("4 T", -1.62, 2.34, .16, "hink", .001)
        for i in range(4):                                                      # chocks for the two vehicles
            with k.on(tier=1, r=.004): aft.slab([(-1.92 + .17 * (i % 2) - .07, .30 + .26 * (i // 2)), (-1.92 + .17 * (i % 2) + .07, .30 + .26 * (i // 2)), (-1.92 + .17 * (i % 2) + .07, .44 + .26 * (i // 2)), (-1.92 + .17 * (i % 2) + .01, .46 + .26 * (i // 2))], .012, .17, "hrubber")
        with k.on(tier=1, r=.002):
            for b in (.2885, .5485): aft.box(-2.02, -1.66, b, b + .012, 0, .185, "hsteel"); aft.box(-2.02, -1.66, b, b + .05, .185, .190, "hsteel")

    def gate_panel(self, at, a, b, name, title):
        """Open, shut, and a needle for the difference across the door."""
        self.plate(at, a, b, .22, .36); self.button(at, a - .045, b - .10, .017, "green", name + " open", "Open " + title.lower(), .018); self.button(at, a + .045, b - .10, .017, "hand", name + " shut", "Shut " + title.lower(), .018)
        self.dial(at, a, b + .055, .062, "KPA", name, .5, .018); at.text("OPEN", a - .045, b - .137, .011, "cmark", .0190); at.text("SHUT", a + .045, b - .137, .011, "cmark", .0190); at.text(title, a, b + .150, .013, "cmark", .0190)

    def pendant(self, at, a, b):
        """The hoist's hand control rests in a holder beside the door."""
        k = self.k
        with k.on(tier=1, r=.003): at.box(a - .045, a + .045, b - .15, b - .115, .018, .075, "hgun"); at.box(a - .045, a + .045, b - .115, b - .04, .070, .075, "hgun")
        P = self.part("Hoist pendant", at(a, b - .02, .045), "slide", Z, 0, .16, at(a, b + .05, .06), "Take the hoist control", "tool")
        with k.on(body=P, tier=1, r=.008): at.box(a - .032, a + .032, b - .105, b + .125, .024, .066, "hoist")
        with k.on(body=P, tier=0, r=.002):
            for i, (q, m) in enumerate(((.095, "red"), (.055, "crubber"), (.020, "crubber"))): at.lathe((a, b + q, .066), (0, 0, 1), [(0, 0), (.012, 0), (.012, .006), (0, .007)], "hand" if not i else m, 16)
            at.tube([(a, b + .125, .045), (a, b + .150, .045)], .009, "hcable", 8)
        at.text("HOIST", a, b + .125 - .285 + .012, .016, "cmark", .0190)

    def stow_board(self, at, a, b):
        """A magnetic plan of the hold: three stands, two vehicles."""
        with self.k.on(tier=0):
            at.text("STOWAGE", a - .33, b + .19, .024, "hink", .011, 0)
            for i in range(3): _outline(at, a - .24 + .16 * i, b + .06, .12, .12, "hink", .0105); at.text(str(i + 1), a - .24 + .16 * i, b + .06, .05, "hink", .011)
            _outline(at, a + .02, b - .11, .26, .13, "hink", .0105); _outline(at, a - .24, b - .11, .20, .09, "hink", .0105)
            for x, y, m in ((-.27, .09, "hand"), (.05, -.10, "hteal"), (.26, .16, "hand"), (.30, .16, "hteal"), (.26, .12, "line")): at.lathe((a + x, b + y, .010), (0, 0, 1), [(0, 0), (.013, 0), (.013, .008), (0, .009)], m, 14)

    def longtool(self, at, a, b, h, kind):
        at.cyl((a, b + (.30 if kind == "shovel" else .10), .060), (a, b + h, .060), .0135, "board", 10)
        if kind == "broom": at.box(a - .15, a + .15, b + .07, b + .11, .035, .085, "board", .004); at.box(a - .145, a + .145, b, b + .07, .038, .082, "web", .002)
        else: at.slab([(a - .10, b + .06), (a - .05, b), (a + .05, b), (a + .10, b + .06), (a + .10, b + .27), (a + .03, b + .31), (a - .03, b + .31), (a - .10, b + .27)], .050, .054, "tool", .001)
        for q in (b + h * .55, b + h * .88): at.box(a - .035, a + .035, q - .012, q + .012, 0, .048, "hrubber"); at.box(a - .035, a - .018, q - .012, q + .012, .040, .072, "hrubber"); at.box(a + .018, a + .035, q - .012, q + .012, .040, .072, "hrubber")

    # ---------------------------------------------------------------- stern
    def hold_stern(self):
        k, y0 = self.k, HOLD[0]
        for s, n in ((1, "starboard"), (-1, "port")):                           # ramp switch in the last bay, clear of the rail and the way in
            at = At(k, (s * 2.200, (BAYS[0] + BAYS[1]) / 2 + .03, DECK), -Y * s)
            with k.on(tier=1, r=.003): at.box(-.13, .13, 1.40, 1.80, -.040, 0, "hgun")
            self.plate(at, 0, 1.60, .24, .38, 0, "panel", .020); self.button(at, 0, 1.685, .020, "green", f"Ramp down, inside {n}", "Lower the ramp", .020); self.button(at, 0, 1.600, .020, "hsteel", f"Ramp up, inside {n}", "Raise the ramp", .020)
            self.button(at, 0, 1.505, .026, "hand", f"Ramp stop, inside {n}", "Stop the ramp", .020); at.text("RAMP", 0, 1.755, .022, "cmark", .0210)
            for b, t in ((1.685, "DOWN"), (1.600, "UP"), (1.505, "STOP")): at.text(t, -.092, b, .011, "cmark", .0210, 0)
        # Bridge plate: closes the gap over the hinge. It rides on the ramp and stands up against the shut leaf
        B = self.part("Ramp bridge", (0, BRIDGE["y"], BRIDGE["z"]), "hinge", -X, 0, 92, None, "Ramp bridge", "ramp")
        y, z, l = BRIDGE["y"], BRIDGE["z"], BRIDGE["l"]
        with k.on(body=B, tier=1, r=.002):
            k.prism([(y + .004, z), (y + .004, z + .012), (y - l + .05, z + .012), (y - l, z + .003), (y - l, z)], "x", -1.84, 1.84, "deck")
        with k.on(body=B, tier=0, r=0): k.cyl((-1.84, y, z + .006), (1.84, y, z + .006), .0095, "hsteel", 10)
        with k.on(tier=1, r=.002): k.span(-1.92, 1.92, y + .018, y + .030, DECK - .010, z + .012, "hsteel")
        # What the shut ramp says to whoever stands in front of it. Tyres and boots take it off again
        p = RAMP["y"] + RAMP["pin"] + .0142
        with k.on(body="Ramp inner", tier=0):
            k.text("STAND CLEAR\nWHILE IT MOVES", (0, p, DECK + 1.62), -X, Z, .075, "line", .0015); k.text("MAX 4 T", (-1.12, p, DECK + 2.28), -X, Z, .15, "line", .0015); k.text("SLOPE 13", (1.12, p, DECK + 2.28), -X, Z, .11, "line", .0015)
            for s in (1, -1): k.rect((s * 1.78, p, DECK + 1.38), -X, Z, .05, 2.5, "line", .0015)
        k.wear("cargo", (-1.7, y - .1, z + .01), (1.7, y - .1, z + .01), .22, .9, body=B)

    # ---------------------------------------------------------------- loads
    def berths(self):
        """Painted corners, a number, and a socket on the wall to charge from."""
        k = self.k
        for n, d in (("DROVER", DROVER), ("TRIKE", TRIKE)):
            (x, y), (w, l, _) = d["at"], d["size"]; w += .10; l += .16
            with k.on(tier=1):
                for a in (-1, 1):
                    for b in (-1, 1): k.rect((x + a * (w / 2 - .13), y + b * l / 2, DECK), X, Y, .26, .040, "line", .0026); k.rect((x + a * w / 2, y + b * (l / 2 - .13), DECK), X, Y, .040, .30, "line", .0026)
            with k.on(tier=0): k.text(n, (x, y - l / 2 + .10, DECK), X, Y, .085, "line", .0028)
            mid = min(((p + q) / 2 for p, q in zip(BAYS, BAYS[1:])), key=lambda q: abs(q - y - l * .22)); at = At(k, (-2.200, mid, DECK), Y)      # between two ribs
            with k.on(tier=1, r=.003): at.box(-.07, .07, .84, 1.17, -.060, .001, "hgun")
            self.plate(at, 0, 1.06, .17, .24, 0, "hteal", .030)
            with k.on(tier=1, r=.003):
                at.lathe((0, 1.075, .030), (0, 0, 1), [(.030, 0), (.044, 0), (.044, .022), (.030, .022)], "hgun", 24, True); at.lathe((0, 1.075, .031), (0, 0, 1), [(0, 0), (.029, 0), (.029, .002), (0, .002)], "hvoid", 20)
            P = self.part(f"Charge plug {n.lower()}", at(0, 1.075, .052), "slide", at.n, 0, .09, at(0, 1.075, .10), "Charge plug", "tool")
            with k.on(body=P, tier=1, r=.003): at.lathe((0, 1.075, .036), (0, 0, 1), [(0, 0), (.027, 0), (.027, .020), (.034, .020), (.034, .060), (.024, .075), (0, .075)], "hand", 22)
            at.text("28 V", 0, .975, .018, "line", .0312); self.coil(at, 0, .90, .20, .40, "hcable", 5, .0095)

    def stands(self):
        """Three low steel stands. Cones locate a crate, four turning locks hold it."""
        k, z = self.k, DECK; h = SOLE
        for i, (x, y) in enumerate(STANDS):
            n = i + 1
            with k.on(tier=2, r=.005):
                for a in (-.565, .565): k.span(x + a - .035, x + a + .035, y - .60, y + .60, z + .004, z + h - .010, "hrib"); k.span(x - .53, x + .53, y + a - .035, y + a + .035, z + .004, z + h - .010, "hrib")
                k.span(x - .53, x + .53, y - .035, y + .035, z + .012, z + h - .010, "hrib")
            with k.on(tier=1, r=.004):
                for j in range(6): k.span(x - .52 + .175 * j, x - .52 + .175 * j + .145, y - .60, y + .60, z + h - .010, z + h + .000, "board2" if (i + j) % 4 == 1 else "board")
                for a in (-1, 1):
                    for b in (-1, 1):
                        k.box((x + a * .565, y + b * .565, z + h - .004), (.075, .075, .010), "hsteel")
                        k.lathe((x + a * .565, y + b * .565, z + h), Z, [(0, 0), (.021, 0), (.021, .008), (.010, .030), (0, .030)], "hsteel", 14)
            for a in (-1, 1):
                L = self.part(f"Stand {n} lock {'inner' if a < 0 else 'outer'}", (x + a * .612, y, z + h * .5), "hinge", Y * a, 0, 58, (x + a * .63, y, z + h * .5 + .08), f"Lock stand {n}", "lock")
                with k.on(body=L, tier=1, r=.003): k.span(x + a * .604, x + a * .618, y - .035, y + .035, z + h * .5 - .012, z + h * .5 + .100, "hand"); k.span(x + a * .572, x + a * .606, y - .03, y + .03, z + h * .5 + .088, z + h * .5 + .100, "hand"); k.cyl((x + a * .611, y - .045, z + h * .5), (x + a * .611, y + .045, z + h * .5), .008, "hsteel", 12)
            with k.on(tier=0): k.text(str(n), (x - .40, y + .16, z + h), X, Y, .20, "line", .0012)
            k.wear("cargo", (x - .4, y - .55, z + h), (x - .4, y + .55, z + h), .18, .6)
            self.block(f"Case stand {n}", x - .60, x + .60, y - .60, y + .60, DECK, DECK + h, "floor")


def _outline(at, a, b, w, h, mat, c=.001, t=.005):
    for q in ((a, b - h / 2, w, t), (a, b + h / 2, w, t), (a - w / 2, b, t, h), (a + w / 2, b, t, h)): at.rect(*q, mat, c)
