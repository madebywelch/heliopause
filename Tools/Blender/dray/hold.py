"""The hold: ribs, wooden boards, lashing rails and the bridge crane over a bare floor."""
from cabinwork import *

# What has happened to the wall, bay by bay from the ramp forward
WORN = {1: ["", "", "new", "", "dent", "", "", "", "", "", "new"], -1: ["", "", "", "", "", "", "new", "dent", "", "", ""]}
BAYS = [HOLD[0] + i * (LOCK[1] - HOLD[0]) / 14 for i in range(12)]          # the same ribs the outside shows
WALLS = {1: lambda k, y=0.0: At(k, (CLEAR, y, DECK), -Y), -1: lambda k, y=0.0: At(k, (-CLEAR, y, DECK), Y)}
CRUCK = [(3.42, 2.20), (3.98, 1.70)]                                        # knee braces from wall to beam, (z, x)


class HoldRoom(Cabinwork):
    def hold_inside(self):
        with self.inside("Hold inside", "Hold"):
            self.hold_deck(); self.hold_walls(); self.hold_roof(); self.hold_front(); self.stern_casing(); self.hold_stern(); self.hoist()

    # ---------------------------------------------------------------- floor
    def hold_deck(self):
        k, (y0, y1) = self.k, HOLD; z = DECK
        rails = (-2.075, -.36, .72, 2.075)                                   # flush lashing rails between the plates
        edges = [-2.20] + [x + s * .035 for x in rails for s in (-1, 1)] + [2.20]
        with k.on(tier=2, r=0): k.span(-2.39, 2.39, y0 + .018, y1 + .20, 1.172, z - .016, "hvoid")
        rows = [y0 + .018] + BAYS[1:-1] + [y1]                               # a joint over every frame
        for i in range(0, len(edges), 2):
            for a, b in zip(rows, rows[1:]):
                with k.on(tier=2, r=.004): k.span(edges[i] + .004, edges[i + 1] - .004, a + .004, b - .004, z - .016, z, "deck")
                w = edges[i + 1] - edges[i]
                if w > .2: k.bolts([(x, y, z) for x in (edges[i] + .035, edges[i + 1] - .035) for y in seams(a + .05, b - .05, 5)], Z, .010, "hbolt", .0016)
        with k.on(tier=0): k.chequer(-.30, .66, y0 + .03, y1 - .02, z, "deck", .064); k.chequer(-2.02, -.42, y0 + .03, y1 - .02, z, "deck", .064); k.chequer(.78, 2.02, y0 + .03, y1 - .02, z, "deck", .064)
        for x in rails:
            with k.on(tier=1, r=.002):
                for s in (-1, 1): k.span(x + s * .0145, x + s * .034, y0 + .02, y1 - .01, z - .016, z + .003, "hsteel")
                k.span(x - .0145, x + .0145, y0 + .02, y1 - .01, z - .0155, z - .012, "hvoid", 0)
            with k.on(tier=0, r=0):
                for i in range(int((y1 - y0) / .10)): k.span(x - .0145, x + .0145, y0 + .05 + i * .10, y0 + .074 + i * .10, z - .012, z + .003, "hsteel")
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
                    k.box((s * 2.314, y, 2.69), (.198, .085, 2.86), "hrib"); k.box((s * 2.208, y, 2.62), (.016, .17, 2.72), "hrib")
                    # knee: a web with a lightening hole and a flange along its long edge
                z1, x1 = CRUCK[0]; z2, x2 = CRUCK[1]
                with k.on(tier=1, r=.003):
                    k.web([(s * 2.215, z1), (s * 2.215, 4.05), (s * x2, 4.05), (s * x2, z2)] if s > 0 else [(s * x2, z2), (s * x2, 4.05), (s * 2.215, 4.05), (s * 2.215, z1)], [(s * 2.085, 3.905, .062)], "y", y - .006, y + .006, "hrib")
                    k.beam((s * 2.206, y, z1 - .01), (s * (x2 - .006), y, z2 - .004), .11, .012, "hrib", (s * -.5, 0, -.5))
                    k.ring((s * 2.085, y, 3.905), Y, .070, .060, .018, "hrib", 20, 0)          # a sleeve in the hole, or one sees the web from inside
                k.bolts([(s * 2.200, y + q, z) for q in (-.060, .060) for z in seams(1.42, 3.36, 7)], n, .010, "hbolt")
                self.rolled(WALLS[s](k, y), 0, .088 if i else 1.45, 2.10, w=.044, pitch=9)          # a rib down the middle keeps a post from folding under a crate. The first carries the plate for the ramp and stays flat there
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
        for j, (z, h) in enumerate(((1.475, .235), (1.735, .235), (1.995, .235), (2.62, .20), (3.06, .20))):
            t, g = R.uniform(-.004, .004), R.uniform(-.0025, .0025)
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
        if i % 2 == 0:
            d = V((-s * .747, 0, -.665)); l = At(k, (s * 1.975, (a + b) / 2, 3.722), Y, d.cross(Y))     # between the knees, tilted at the deck
            with k.on(tier=2, r=.003):
                for q in (-.40, .40): k.box((s * 2.146, (a + b) / 2 + q, 3.935), (.61, .03, .022), "hrib", Matrix.Rotation(-s * .9, 3, "Y"))
            self.strip(l, -.44, .44, -.045, .045, f"Hold {'starboard' if s > 0 else 'port'} {i // 2 + 1}", "hold", "holdlamp", "hrib", 2.4, .040, "hsteel")

    # ---------------------------------------------------------------- overhead
    def hold_roof(self):
        k, (y0, y1) = self.k, HOLD
        with k.on(tier=2, r=0):
            k.span(-2.13, 2.13, y0 + .02, y1, 4.335, 4.350, "hdark")
            for s in (1, -1): k.slab([(s * 2.375, y0 + .02, 4.115), (s * 2.375, y1, 4.115), (s * 2.12, y1, 4.345), (s * 2.12, y0 + .02, 4.345)][::s], .006, "hdark")
        with k.on(tier=1, r=.003):                                              # pressed decking, its ribs run the length of the hold over the beams
            for i in range(16):
                x = -1.95 + .26 * i; k.prism([(x - .062, 4.337), (x + .062, 4.337), (x + .038, 4.316), (x - .038, 4.316)], "y", y0 + .024, y1 - .004, "hdark")
            for s in (1, -1):
                n = V((-s * .230, 0, -.255)).normalized()
                for t in (.30, .70): p = lerp(V((s * 2.375, 0, 4.115)), V((s * 2.12, 0, 4.345)), t) + n * .004; k.beam(p + Y * (y0 + .024), p + Y * (y1 - .004), .070, .020, "hdark", n)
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
                with k.on(tier=1, r=0):                                       # stiffeners between the flanges, above the wheels
                    for s in (-1, 1): k.prism([(x + s * .004, z0 + .078), (x + s * .004, z1 - .013), (x + s * .048, z1 - .013), (x + s * .048, z1 - .030)], "y", y - .005, y + .005, "hoist")
            with k.on(tier=1, r=.004):
                for y in (r0 + .02, r1 - .02): k.box((x, y, z0 + .055), (.096, .030, .105), "hrubber")
                for y in (r0, r1): k.box((x, y, z0 + .066), (.124, .014, .150), "hoist"); k.bolts([(x + p, y + (.007 if y < 0 else -.007), z0 + q) for p in (-.055, .055) for q in (.012, .120)], Y if y < 0 else -Y, .008, "hbolt")
            k.wear("cargo", (x, r0, z0), (x, r1, z0), .06, .8)

    def hoist(self):
        """Bridge crane. The girder rolls along the ship, the hoist rolls across it, the hook goes down to the deck. So it reaches the whole floor and the head of the ramp."""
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
    def stern_casing(self):
        """The frame round the ramp is hull and stands in the weather. Inside it wears plates in the colour of the ribs, and the rubber the shut leaf lies against."""
        k, y = self.k, HOLD[0]
        with k.on(tier=2, r=.003):
            for s in (1, -1): k.span(s * 1.997, s * 2.42, y + .0205, y + .028, DECK - .02, 4.180, "hrib")
            k.span(-2.42, 2.42, y + .0205, y + .028, 4.172, 4.340, "hrib")
        with k.on(tier=2, r=0):
            # The lip sits just forward of the folded side rails. It closes
            # their running clearance without entering the swept volume.
            for s in (1, -1):
                lip = [(1.9615, -.0205), (1.999, -.0205), (1.999, .029), (1.942, .029), (1.942, .009), (1.9615, .009)]
                k.prism([(s * x, y + dy) for x, dy in lip], "z", DECK - .03, 4.160, "hrubber")
            k.span(-1.97, 1.97, y - .0205, y + .029, 4.1535, 4.176, "hrubber"); k.span(-1.875, 1.875, y - .0545, y - .010, 4.018, 4.174, "hrubber"); k.span(-1.955, 1.955, y - .0545, y - .040, 1.05, 1.165, "hrubber")
            # Cap the exposed sill ahead of the bolt heads on the folded treads.
            k.span(-1.995, 1.995, y - .046, y + .018, 1.184, 1.200, "hrubber")

    def hold_front(self):
        k, (y0, y1), g = self.k, HOLD, GATE
        aft, fore, w = At(k, (0, y1, DECK), X), At(k, (0, LOCK[0], DECK), -X), g["x"]; H, top = 4.10 - DECK, g["top"] - DECK
        # Two skins with a pocket between them. The leaf disappears to starboard, so nothing swings into cargo
        for at, m, s in ((aft, "hliner", 1), (fore, "hliner", -1)):
            with k.on(tier=2, r=.003):
                for a1, a2 in ((-2.33, -w - .06), (w + .06, 2.33)): at.box(a1, a2, 0, H, -.040, 0, m)
                at.box(-w - .06, w + .06, top + .06, H, -.040, 0, m); at.box(-2.13, 2.13, H, 4.334 - DECK, -.040, 0, m)
        with k.on(tier=1, r=0):
            k.span(-2.12, 2.12, y1 + .04, y1 + .16, 4.30, 4.334, "hdark")
            for s in (1, -1): k.prism([(s * 2.12, 4.09), (s * 2.40, 4.09), (s * 2.12, 4.35)], "y", y1, y1 + .04, "hliner")      # the corner under the slope of the roof
        with k.on(tier=1, r=0):                                                # pocket ends and floor track
            k.span(2.02, 2.06, y1 + .04, y1 + .16, DECK, 3.6, "hrib"); k.span(-w - .06, -w - .02, y1 + .04, y1 + .16, DECK, 3.46, "hrib"); k.span(-w - .02, 2.02, y1 + .04, y1 + .16, 3.45, 3.49, "hrib")
        with k.on(tier=2, r=.006):                                             # frame in the one colour that means hands on
            for s in (-1, 1): k.span(s * w, s * (w + .07), y1 - .022, y1 + .048, DECK, g["top"] + .07, "hand"); k.span(s * w, s * (w + .07), y1 + .152, y1 + .222, DECK, g["top"] + .07, "hand")
            for a, b in ((y1 - .022, y1 + .048), (y1 + .152, y1 + .222)): k.span(-w, w, a, b, g["top"], g["top"] + .07, "hand")
            k.span(-w, w, y1 - .022, y1 + .048, DECK, DECK + .012, "hsteel"); k.span(-w, w, y1 + .152, y1 + .222, DECK, DECK + .012, "hsteel"); k.span(-w, w, y1 + .048, y1 + .152, DECK - .014, DECK - .002, "hsteel")
        with k.on(tier=1, r=.003):
            for s in (-1, 1):
                for a, b in ((y1 + .048, y1 + .063), (y1 + .137, y1 + .152)): k.span(s * (w - .012), s * w, a, b, DECK, g["top"], "hrubber")          # they reach to within three millimetres of the leaf's fields
        for s in (-1, 1): k.wear("touch", (s * (w + .03), y1 - .02, DECK + .7), (s * (w + .03), y1 - .02, DECK + 1.6), .12, .8); k.wear("touch", (s * (w + .03), y1 + .22, DECK + .7), (s * (w + .03), y1 + .22, DECK + 1.6), .12, .8)
        a, b = g["leaf"]; D = self.part("Hold door", (0, (a + b) / 2, DECK + 1.08), "slide", X, 0, g["slide"], None, "Hold door", "door")
        with k.on(body=D, tier=2, r=.006): k.span(-w - .015, w + .025, a + .006, b - .006, DECK + .004, g["top"] + .030, "hteal")
        with k.on(body=D, tier=1, r=.004):
            for y, s in ((a + .006, -1), (b - .006, 1)):
                # The starboard return laps both jamb seals with 2 mm of running clearance.
                k.span(w - .028, w + .015, y, y + s * .006, DECK + .010, g["top"] + .017, "hrubber", .001)
                for z1, z2 in ((DECK + .12, DECK + .74), (DECK + 1.62, DECK + 2.04)): k.span(-w + .08, w - .08, y, y + s * .005, z1, z2, "hteal")
                at = At(k, (0, y, DECK), X if s < 0 else -X); e1, e2 = (-w - .008, w - .034) if s < 0 else (-w + .034, w + .008)
                self.framed(at, e1, e2, .012, 2.165, 0, "hteal", .070, .005)
                for v in (.80, 1.50): at.box(e1 + .069, e2 - .069, v, v + .060, -.002, .005, "hteal")
                at.slab(at.round(0, 1.18, .64, .40, .03), 0, .005, "hvoid"); at.box(-.20, .20, 1.165, 1.195, .002, .007, "csteel")
        for n, a1, a2 in (("port", -2.33, -w), ("starboard", w, 2.33)): self.block("Hold bulkhead " + n, a1, a2, y1, LOCK[0], DECK, 4.05)
        self.block("Hold bulkhead header", -w, w, y1, LOCK[0], g["top"], 4.05); self.block("Hold door leaf", -w - .015, w + .025, a, b, DECK, g["top"] + .03, body="Hold door")
        for x1, x2 in ((-2.1, -.8), (.8, 2.1)): k.wear("cargo", (x1, y1, DECK + .25), (x2, y1, DECK + .3), .22, .7)
        k.wear("touch", (-.3, a + .006, DECK + 1.0), (.4, a + .006, DECK + 1.4), .20, .5, body=D); k.wear("cargo", (-.4, a, DECK + .2), (.4, a, DECK + .2), .16, .65, body=D); k.wear("cargo", (-.4, b, DECK + .2), (.4, b, DECK + .2), .16, .65, body=D)
        # Starboard of the door hangs the crane's hand control. Stuffed panels close the wall on either side
        self.plate(aft, 1.52, 1.36, .20, .34); self.pendant(aft, 1.52, 1.40); self.touchpad("Hold lamps", aft, GATE["x"] + .21 + .15, 1.20, ["hold lamps"])
        with k.on(tier=1, r=.004): self.padding(aft, -2.02, -1.00, (.30, .90, 1.50, 2.10), 0)
        # Rolled posts, one girt over the door and steel along the foot turn the skin into a bulkhead
        for a in (-2.10, -.845, 1.16, 1.80, 2.10): self.rolled(aft, a, .165, 2.245)       # the wall stays flat where the game mounts its plates
        for a in (-2.10, -1.40, -.24, .24, .92, 2.10): self.rolled(aft, a, 2.355, H - .01)
        self.rolled(aft, 2.30, -2.16, 2.16, flat=True, w=.052)
        for a1, a2 in ((-2.16, -w - .073), (w + .073, 2.16)): self.kick(aft, a1, a2, .004, .160)

    def pendant(self, at, a, b):
        """The hoist's hand control rests in a holder beside the door."""
        k = self.k
        with k.on(tier=1, r=.003): at.box(a - .045, a + .045, b - .15, b - .115, .018, .075, "hgun"); at.box(a - .045, a + .045, b - .115, b - .04, .070, .075, "hgun")
        P = self.part("Hoist pendant", at(a, b - .02, .045), "slide", Z, 0, .16, at(a, b + .05, .06), "Take the hoist control", "tool")
        with k.on(body=P, tier=1, r=.008): at.box(a - .032, a + .032, b - .105, b + .125, .024, .066, "hoist")
        with k.on(body=P, tier=0, r=.002):
            at.box(a - .022, a + .022, b - .010, b + .112, .0655, .0675, "screen", .001)      # a sheet of dark glass under the thumb
            at.tube([(a, b + .125, .045), (a, b + .150, .045)], .009, "hcable", 8)

    # ---------------------------------------------------------------- stern
    def hold_stern(self):
        k, y0 = self.k, HOLD[0]
        # Bridge plate: closes the gap over the hinge. It rides on the ramp and stands up against the shut leaf
        B = self.part("Ramp bridge", (0, BRIDGE["y"], BRIDGE["z"]), "hinge", -X, 0, 92, None, "Ramp bridge", "ramp")
        y, z, l = BRIDGE["y"], BRIDGE["z"], BRIDGE["l"]
        with k.on(body=B, tier=1, r=.002):
            k.prism([(y + .004, z), (y + .004, z + .012), (y - l + .05, z + .012), (y - l, z + .003), (y - l, z)], "x", -1.84, 1.84, "deck")
        with k.on(body=B, tier=0, r=0): k.cyl((-1.84, y, z + .006), (1.84, y, z + .006), .0095, "hsteel", 10)
        with k.on(tier=1, r=.002): k.span(-1.92, 1.92, y + .018, y + .030, DECK - .010, z + .012, "hsteel")
        k.wear("cargo", (-1.7, y - .1, z + .01), (1.7, y - .1, z + .01), .22, .9, body=B)
