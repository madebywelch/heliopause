"""What people and cargo live in, seen from outside: the hold's skin, crew door, stair, stern ramp and the sprung cab."""
from hullwork import *

RIBS = [HOLD[0] + i * (LOCK[1] - HOLD[0]) / 14 for i in range(15)]
HATCHES = (1, 4, 6, 9, 12)                      # bays of the hold with a hatch in the belly


class Hull(Hullwork):
    # ---------------------------------------------------------------- hold and lock
    def hold(self):
        k, y0, y1 = self.k, HOLD[0], LOCK[1]
        with k.on(group="Sill", tier=3, r=.010):
            for s in (1, -1):
                k.span(s * 2.12, s * 2.55, y0, y1, *SILL, "chassis")
            k.span(-2.12, 2.12, y1 - .16, y1, .95, 1.20, "chassis")
        with k.on(group="Hold belly", tier=3, r=.008):
            k.span(-2.12, 2.12, y0, y1 - .16, .985, 1.17, "graphite", 0)
        with k.on(group="Hold belly", tier=1, r=.006):
            for y in RIBS[1:-1]:
                k.span(-2.115, 2.115, y - .05, y + .05, .935, .990, "chassis")
            for x in (-1.05, 1.05):
                k.span(x - .06, x + .06, y0 + .004, y1 - .16, .940, .990, "chassis")
        for i in range(14):
            a, b = RIBS[i], RIBS[i + 1]
            for x1, x2 in ((-2.10, -1.12), (-.98, .98), (1.12, 2.10)):
                with k.on(group="Hold belly", tier=1, r=.004):
                    k.span(x1, x2, a + .06, b - .06, .968, .988, "slate2")
                k.bolts([(x, y, .968) for x in (x1 + .06, x2 - .06) for y in (a + .13, (a + b) / 2, b - .13)], -Z, .012)
                if x1 == -.98 and i in HATCHES: continue
                with k.on(group="Hold belly", tier=1, r=.005):          # two pressed fields stiffen each plate
                    for y in ((3 * a + b) / 4 + .015, (a + 3 * b) / 4 - .015): k.span(x1 + .13, x2 - .13, y - .215, y + .215, .957, .970, "slate2")
        for y in RIBS[1:-1]:
            for x in (-1.05, 1.05):                                    # a gusset where frame and stringer cross
                with k.on(group="Hold belly", tier=1, r=.002): k.span(x - .12, x + .12, y - .12, y + .12, .9305, .937, "chassis")
                k.bolts([(x + p, y + q, .9305) for p in (-.088, .088) for q in (-.088, .088)], -Z, .012)
        # Belly services: two drains, a cable duct, the hatches a fitter opens lying on his back
        with k.on(group="Hold belly", tier=1, r=.004):
            for x, r, m in ((-1.62, .034, "steel"), (-1.52, .024, "copper"), (1.58, .030, "steel")):      # slung under the ribs
                self.run([(x, y0 + .3, .936 - r), (x, y1 - .5, .936 - r)], r, m, base=Z, every=1.16)
            k.span(1.36, 1.50, y0 + .35, y1 - .6, .905, .937, "graphite")
            for i in HATCHES:
                c = (RIBS[i] + RIBS[i + 1]) / 2
                k.span(-.52, .52, c - .36, c + .36, .950, .970, "armour2" if i % 3 else "orange")
                k.bolts([(a, c + b, .950) for a in (-.47, 0, .47) for b in (-.31, .31)], -Z, .012)
            for x, y in ((-1.80, 6.6), (1.80, 6.6), (-1.80, -7.4), (1.80, -7.4)):
                k.lathe((x, y, .969), -Z, [(0, 0), (.15, 0), (.15, .046), (.11, .056), (0, .046)], "chassis", 24)
        for i, x in ((3, -.75), (10, .75)):
            self.lamp("work", (x, RIBS[i] + .20, .945), (x, RIBS[i] + .20, 0), .045, power=2, cone=130, label="Belly")
        for s in (1, -1):
            for y in (-7.2, -4.4, -1.4, 2.0, 5.0): k.wear("cargo", (s * 2.55, y - .5, 1.0), (s * 2.55, y + .4, .98), .13, .75)      # what boots, chains and stones do to a sill
            for a, b in zip(RIBS, RIBS[1:]): self.run_off((s * 2.55, a + .12, 1.205), (s * 2.55, b - .12, 1.205), .27, .55 + .45 * abs(sin(a * 7 + s)))
            # Lift pads along the sill
            for y in (6.9, 1.0, -.95, -5.9):
                with k.on(group="Sill", tier=1, r=.005):
                    k.span(s * 2.55, s * 2.572, y - .22, y + .22, .96, 1.18, "chassis")
                k.bolts([(s * 2.572, y + p, z) for p in (-.17, .17) for z in (1.0, 1.14)], X * s, .015)
            self.sillwork(s, y0, y1, RIBS); self.flank(s)
            with k.on(group="Hold skin", tier=3, r=0):      # gas tight wall behind the plates
                a = [(y0 + .003, y1 - .003)] if s > 0 else [(y0 + .003, DOOR["y"][0] - .02), (DOOR["y"][1] + .02, y1 - .003)]
                for p, q in a:
                    k.span(s * 2.403, s * 2.442, p, q, 1.19, 4.13, "slate2")
                if s < 0:
                    k.span(-2.403, -2.442, DOOR["y"][0] - .02, DOOR["y"][1] + .02, 3.46, 4.13, "slate2")
        with k.on(group="Hold roof", tier=3, r=.010):
            for s in (1, -1):
                q = [(s * 2.545, y0, 4.12), (s * 2.545, y1, 4.12), (s * 2.18, y1, 4.445), (s * 2.18, y0, 4.445)]
                k.slab(q if s > 0 else q[::-1], .030, "slate2")
            k.span(-2.21, 2.21, y0, y1, 4.36, 4.455, "slate", .010)
            for s in (1, -1): k.prism([(s * 2.425, 4.100), (s * 2.552, 4.100), (s * 2.552, 4.142), (s * 2.425, 4.235)], "y", y0 + .004, y1 - .004, "slate2", .005)       # eaves angle: skin and roof are both riveted to it
            x0, x1, z0, z1 = PASS["hull"]                                              # forward face, mostly behind the cell, with the way through to the steps
            for q in ((-2.50, x0, 1.21, 4.12), (x1, 2.50, 1.21, 4.12), (x0, x1, 1.21, z0), (x0, x1, z1, 4.12)): k.span(q[0], q[1], y1 - .05, y1 + .002, q[2], q[3], "slate2", .006)
            k.prism([(-2.50, 4.10), (2.50, 4.10), (2.50, 4.174), (2.17, 4.462), (-2.17, 4.462), (-2.50, 4.174)], "y", y1 - .05, y1 + .002, "slate2", .006)       # and the gable up to the roof
        self.gaiter(); self.headwall(LOCK[1])
        with k.on(group="Hold roof", tier=1, r=.005):
            for y in RIBS[1:-1]:
                k.span(-2.14, 2.14, y - .055, y + .055, 4.455, 4.49, "slate2")
        for y in RIBS[1:-1]:
            k.bolts([(x, y, 4.49) for x in seams(-2.0, 2.0, 6)], Z, .011)

    def gaiter(self):
        """Folded rubber between the hold, which stands still, and the cell, which rides on springs. It lies against the cell's aft
        bulkhead and is wide enough to stay behind its edge at both ends of the travel."""
        k, y0, y1 = self.k, LOCK[1] - .002, CELL_Y[0] - .0085
        P = [(-1.19, 1.575), (-1.19, 2.37), (-1.215, 2.42), (-1.475, 3.10), (-1.415, 4.385), (1.415, 4.385), (1.475, 3.10), (1.215, 2.42), (1.19, 2.37), (1.19, 1.575)]
        fold = [(.0, 0), (.0, .10), (.030, .27), (.004, .45), (.030, .63), (.0, .82), (.0, 1), (-.045, 1), (-.045, .82), (-.018, .63), (-.044, .45), (-.018, .27), (-.045, .10), (-.045, 0)]
        with k.on(group="Hold roof", tier=2, r=0): k.loft([[V((q[0], y0 + (y1 - y0) * t, q[1])) for e, t in fold for q in (miter(P, i, e),)] for i in range(len(P))], "rubber")
        # A shelf over the keel pipes shuts the joint from below. It belongs to the hold, so nothing rubs on it
        with k.on(group="Hold roof", tier=2, r=.004): k.span(-.915, .915, LOCK[1] - .02, 8.36, 1.386, 1.402, "graphite"); k.span(-.915, .915, LOCK[1] - .02, LOCK[1] + .012, 1.32, 1.39, "graphite")
        k.bolts([(x, LOCK[1] + .10, 1.402) for x in seams(-.84, .84, 6)], Z, .010)

    def flank(self, s):
        """Dark on purpose. With the clamps empty the ochre frame has to stand out against this wall."""
        k, n = self.k, X * s
        door, port = (DOOR["y"][0] - .10, DOOR["y"][1] + .10), s < 0
        for i in range(14):
            a, b = RIBS[i], RIBS[i + 1]
            if port and b > door[0] - 1.35:
                break
            self.bay(s, a, b, i)
        for i, y in enumerate(RIBS):
            if port and y > door[0] - 1.30:
                break
            with k.on(group="Hold skin", tier=2, r=.010):
                k.span(s * 2.438, s * 2.6295, y - .065, y + .065, 1.226, 4.09, "slate2")
            with k.on(group="Hold skin", tier=1, r=.006):
                k.span(s * 2.505, s * 2.650, y - .12, y + .12, 1.212, 1.47, "chassis"); k.box((s * 2.605, y, 4.04), (.06, .20, .12), "slate2")
            k.bolts([(s * 2.650, y + p, 1.35 + q) for p in (-.08, .08) for q in (-.075, .075)], n, .016)
        if port:
            self.doorwall(DOOR["y"])

    # Two bays a side breathe and one has taken a knock. The rest is the same pressed plate
    VENTS, DENT = (3, 8), {1: 9, -1: 5}

    def bay(self, s, a, b, i):
        """One bay of pressed plate. The pressing stiffens it, the plate carries only itself."""
        k, n, u = self.k, X * s, Y * s
        m = ("slate", "slate", "slate2", "slate", "slate")[(i * 2 + (s > 0)) % 5]; dent = i == self.DENT[s]
        x, c, w = s * 2.500, (a + b) / 2, b - a - .14
        with k.on(group="Hold skin", tier=2, r=.008):
            k.span(s * 2.44, x + s * .008, a + .070, b - .070, 1.225, 1.635, "slate2")
            k.span(s * 2.44, x + s * .008, a + .070, b - .070, 3.655, 4.11, "slate2")
            if not dent or k.lod: k.span(s * 2.44, x, a + .070, b - .070, 1.65, 3.64, m)
        if dent and k.lod == 0: self.dent(s, a + .070, b - .070, 1.65, 3.64, m, random.Random(i))
        if not dent:
            with k.on(group="Hold skin", tier=1, r=.012):
                for t in range(4): q = a + .07 + w * (t + .5) / 4; k.span(x - s * .010, x + s * .022, q - w * .068, q + w * .068, 1.80, 3.49, m)
        if i in self.VENTS:
            k_, kick = x + s * .008, 1.43
            with k.on(group="Hold skin"): self.louvre((k_, c, kick), u, Z, .78, .30, 6, .045)
            self.run_off((k_, c - .38, 1.30), (k_, c + .38, 1.30), .30, 1); k.wear("heat", (k_, c - .3, 1.62), (k_, c + .3, 1.62), .22, .55, body="")
        k.bolts([(x, a + .070 + e, z) for e in (.03, b - a - .17) for z in seams(1.72, 3.57, 5)], n, .010)
        k.bolts([(x + s * .008, a + .070 + w * t / 3 * .94 + .03 * w, z) for t in range(4) for z in (1.27, 1.59, 3.70, 4.06)], n, .010)
        r = random.Random(i * 7 + s)                 # rain takes the dust down from every joint, not everywhere the same
        self.run_off((x, a + .07, 4.09), (x, b - .07, 4.09), .50, r.uniform(.5, 1)); self.run_off((x, a + .07, 3.63), (x, b - .07, 3.63), r.uniform(.7, 1.5), r.uniform(.45, 1)); self.run_off((x, a + .07, 1.64), (x, b - .07, 1.64), .36, r.uniform(.6, 1))

    def dent(self, s, a, b, z1, z2, mat, r):
        """The same plate after a crate swung into it. A real hollow, because low sun finds a painted one out."""
        k, nu, nv = self.k, 30, 40; x = s * 2.500; hits = [(a + (b - a) * .42, 2.62, .30, .046), (a + (b - a) * .70, 2.20, .17, .024)]
        def depth(y, z):
            d = sum(h * np.exp(-1.6 * (np.hypot((y - p) * 1.0, (z - q) * .8) / w) ** 2.4) for p, q, w, h in hits); return d * np.clip(np.minimum(np.minimum(y - a, b - y), np.minimum(z - z1, z2 - z)) / .06, 0, 1)
        y, z = np.meshgrid(np.linspace(a, b, nu + 1), np.linspace(z1, z2, nv + 1), indexing="ij"); P = np.stack([x - s * depth(y, z), y, z], -1)
        N = np.cross(np.gradient(P, axis=0), np.gradient(P, axis=1)); N /= np.linalg.norm(N, axis=2, keepdims=True); N *= np.sign(N[..., :1]) * s
        q = [np.stack([w[:-1, :-1], w[1:, :-1], w[1:, 1:], w[:-1, :-1], w[1:, 1:], w[:-1, 1:]], 2).reshape(-1, 3) for w in (P, N)]
        with k.on(group="Hold skin", tier=0):
            k.raw(*wind(*q), mat)
            for p1, p2 in (((s * 2.44, a, z1), (x, a + .004, z2)), ((s * 2.44, b - .004, z1), (x, b, z2)), ((s * 2.44, a, z1), (x, b, z1 + .004)), ((s * 2.44, a, z2 - .004), (x, b, z2))): k.span(*sorted((p1[0], p2[0])), p1[1], p2[1], p1[2], p2[2], mat, 0)
        for p, q_, w, h in hits: k.wear("cargo", (x, p - w * .5, q_ + .08), (x, p + w * .6, q_ - .10), w * .45, 1); self.run_off((x, p - w * .6, q_ - .1), (x, p + w * .6, q_ - .1), .7, 1)

    def doorwall(self, d):
        """Port side of the lock. Flat, because the plug door slides aft over it."""
        k = self.k
        a0 = [y for y in RIBS if y <= d[0] - 1.30][-1]
        with k.on(group="Hold skin", tier=2, r=.008):
            for y1, y2 in ((a0 + .07, 5.20), (5.215, d[0] - .055)):
                k.span(-2.44, -2.505, y1, y2, 1.225, 4.11, "slate")
            k.span(-2.44, -2.505, d[1] + .055, LOCK[1] - .01, 1.225, 4.11, "slate")
            k.span(-2.44, -2.505, d[0] - .04, d[1] + .04, 3.55, 4.11, "slate")
        with k.on(group="Hold skin", tier=1, r=.005):          # a strap over the joint and pressed beads, low enough for the open door to pass
            k.span(-2.503, -2.512, 5.170, 5.245, 1.235, 4.10, "slate2")
            for y in (a0 + .24, a0 + .48, 5.42, 5.64): k.span(-2.503, -2.516, y - .042, y + .042, 1.80, 3.49, "slate")
        k.bolts([(-2.505, y, z) for y in (a0 + .12, 5.15, 5.27, 5.72, 7.28, 7.82) for z in seams(1.30, 4.04, 7)], -X, .010)
        # Coaming in the one bright colour a pilot must find in a storm
        with k.on(group="Crew door frame", tier=2, r=.010):
            for y in (d[0], d[1]):
                k.box((-2.488, y, 2.375), (.164, .085, 2.44), "orange")
            for z in (1.200, 3.505):
                k.box((-2.488, sum(d) / 2, z), (.164, d[1] - d[0] + .083, .085), "orange")
        with k.on(group="Crew door frame", tier=2, r=.006):      # the leaf has cut corners, so the frame fills them
            for y, e in ((d[0] + .0425, 1), (d[1] - .0425, -1)):
                for z, g in ((1.2425, 1), (3.4625, -1)): k.prism([(y - e * .01, z - g * .01), (y + e * .110, z - g * .01), (y + e * .110, z), (y, z + g * .110), (y - e * .01, z + g * .110)], "x", -2.52, -2.43, "orange")
        k.bolts([(-2.570, y, z) for y in d for z in seams(1.40, 3.35, 6)] + [(-2.570, y, 3.505) for y in seams(d[0] + .12, d[1] - .12, 4)], -X, .011)
        # Track above and below. The leaf hangs from the upper one.
        with k.on(group="Crew door frame", tier=1, r=.004):
            for z, x, lip in ((3.665, -2.548, 1), (1.095, -2.60, -1)):
                k.span(-2.50, x, d[0] - 1.16, d[1] - .02, z - .035, z + .035, "steel" if z > 3 else "cast")
                k.span(x, -2.795 if z > 3 else -2.715, d[0] - 1.16, d[1] - .02, z + lip * .035, z + lip * .022, "steel" if z > 3 else "cast")
        k.wear("touch", (-2.70, d[0] - 1.1, 1.08), (-2.70, d[1], 1.08), .07, .7)
        self.grab((-2.505, 7.56, 1.75), (-2.505, 7.56, 2.75), -X, .085)
        self.grab((-2.505, d[0] - .02, 3.62 + .20), (-2.505, d[1] + .02, 3.62 + .20), -X, .06, .010, "steel")
        yc = sum(d) / 2
        with k.on(group="Crew door frame", tier=1, r=.006):
            k.box((-2.552, yc, 3.98), (.10, .34, .11), "graphite")
        self.lamp("work", (-2.655, yc, 3.98), (-3.3, yc, 1.0), .055, power=4, cone=100, label="Crew door")

    def door(self):
        """Plug door. It comes out to clear the frame, then slides aft and lies flat on the hull, so nothing swings through the stair."""
        k, (a, b), (z0, z1) = self.k, DOOR["y"], DOOR["z"]
        g = .055
        a, b, z0, z1 = a + g, b - g, z0 + .005, z1 + .070
        yc, zc = (a + b) / 2, (z0 + z1) / 2
        n = self.body("Crew door", (-2.50, yc, zc), "track", "", role="door")
        X0, X1 = -2.475, -2.550
        with k.on(group="Crew door", body=n, tier=3, r=.012):
            c = .10
            k.prism([(a + c, z0), (b - c, z0), (b, z0 + c), (b, z1 - c), (b - c, z1), (a + c, z1), (a, z1 - c), (a, z0 + c)], "x", X1, X0, "armour")
        with k.on(group="Crew door", body=n, tier=1, r=0):        # seal round the edge. It leaves the frame as soon as the leaf comes out
            c, q = .10, lambda e: [(a + c - .4142 * e + .0, z0 - e), (b - c + .4142 * e, z0 - e), (b + e, z0 + c - .4142 * e), (b + e, z1 - c + .4142 * e), (b - c + .4142 * e, z1 + e), (a + c - .4142 * e, z1 + e), (a - e, z1 - c + .4142 * e), (a - e, z0 + c - .4142 * e)]
            k.loft([[V((x, *p)) for p in q(e)] for x, e in ((X0 - .008, .0105), (X0 - .034, .0105), (X0 - .034, -.004), (X0 - .008, -.004))], "rubber", False, True)
        with k.on(group="Crew door", body=n, tier=1, r=.008):
            k.span(X1, X1 - .014, a + .14, b - .14, z0 + .16, 2.18, "slate"); k.span(X1, X1 - .014, a + .14, b - .14, 2.24, z1 - .52, "armour2")
            e = .050; k.prism([(a + e + c, z0 + e), (b - e - c, z0 + e), (b - e, z0 + e + c), (b - e, z1 - e - c), (b - e - c, z1 - e), (a + e + c, z1 - e), (a + e, z1 - e - c), (a + e, z0 + e + c)], "x", X0, X0 + .020, "slate2")
        with k.on(group="Crew door", body=n, tier=1, r=.004):
            # Port light in a bolted ring
            k.lathe((X1, yc, 3.02), -X, [(.115, -.012), (.175, -.012), (.175, .016), (.115, .010)], "graphite", 28, True)
            k.disc((X1 - .002, yc, 3.02), -X, .117, "glass", 28)
            k.span(X1 - .012, X1 - .016, yc - .20, yc + .20, 2.44, 2.60, "dark"); k.span(X1 - .014, X1 - .030, yc - .15, yc + .15, 2.505, 2.535, "steel")
            for y in (a + .20, b - .20):         # trolley arms reach up into the track
                k.span(X1, X1 - .065, y - .045, y + .045, z1 - .20, z1 - .10, "steel"); k.span(X1 - .045, X1 - .065, y - .045, y + .045, z1 - .10, 3.63, "steel"); k.span(X1 - .045, X1 - .092, y - .035, y + .035, 3.630, 3.676, "steel")
        with k.on(body=n, group="Crew door"):
            k.bolts([(X1 - .016, yc + .148 * cos(t * tau / 8), 3.02 + .148 * sin(t * tau / 8)) for t in range(8)], -X, .009)
            k.bolts([(X1, y, z) for y in (a + .06, b - .06) for z in seams(z0 + .16, z1 - .16, 6)], -X, .010)
            k.wear("touch", (X1 - .05, yc, 2.52), None, .20, 1); k.wear("touch", (X1, a + .02, 1.9), (X1, a + .02, 2.6), .12, .8); k.wear("touch", (X1, a + .2, z0 + .1), (X1, b - .2, z0 + .1), .16, .7)
        self.bodies[n]["reach"] = dict(out=(-DOOR["out"], 0, 0), slide=(0, DOOR["slide"], 0))

    def stair(self):
        """Six treads on a hoist. It follows the ground while parked and pulls itself up under the lamp before takeoff."""
        k, S = self.k, STAIR
        x0, y, z0 = S["x"], S["y"], S["top"]
        n = self.body("Stair", (x0, y, z0), "slide", "", axis=(0, 0, 1), min=-S["down"], max=S["up"], role="stair")
        # Masts on the hull carry the shoes of the stair
        with k.on(group="Crew door frame", tier=2, r=.006):
            for Yy in S["mast"]:
                k.span(-2.590, -2.640, Yy - .035, Yy + .035, .98, 3.42, "chassis")
        with k.on(group="Crew door frame", tier=1, r=.004):
            for z in (1.02, 2.20, 3.36):
                k.span(-2.50, -2.595, S["mast"][0] - .045, S["mast"][1] + .045, z - .045, z + .045, "chassis")
            k.span(-2.52, -2.64, 7.25, 7.34, 3.44, 3.62, "graphite"); k.lathe((-2.585, 7.295, 3.44), -Z, [(0, 0), (.045, 0), (.045, .05), (0, .05)], "cast", 14)
            k.cyl((-2.585, 7.295, 1.06), (-2.585, 7.295, 3.40), .016, "steel", 10)          # lifting screw
        foot = (x0 - .10 - S["run"], y, .05)
        head = (x0 - .10, y, z0)
        with k.on(group="Stair", body=n, tier=2, r=.006):
            for s in (-1, 1):
                k.beam(V(head) + Y * s * S["half"], V(foot) + Y * s * S["half"], .040, .17, "chassis")
            for i in range(6):
                p = lerp(foot, head, (i + .62) / 6)
                k.box(p, (.235, 2 * S["half"] - .04, .028), "tread")
            k.span(-2.655, -2.735, S["mast"][0] - .08, S["mast"][1] + .08, z0 - .19, z0 + .02, "chassis")       # carriage, and the arm out to the treads
            k.span(-2.735, -2.85, y + S["half"] - .02, S["mast"][1] + .02, z0 - .15, z0 - .04, "chassis")
            k.box((-2.78, y, z0 - .095), (.07, 2 * S["half"] - .05, .09), "chassis")
        with k.on(group="Stair", body=n, tier=1, r=.004):
            for q in S["mast"]:
                for z in (z0 - .15, z0 - .02):
                    k.span(-2.648, -2.668, q - .055, q + .055, z - .022, z + .022, "steel")
            for i in range(6):
                p = lerp(foot, head, (i + .62) / 6)
                k.box(p + V((-.114, 0, -.0035)), (.016, 2 * S["half"] - .04, .050), "orange")
                k.wear("touch", p + Y * -.18 + V((-.05, 0, .02)), p + Y * .18 + V((-.05, 0, .02)), .15, 1)
            for s in (-1, 1):
                q = Y * s * (S["half"] + .034)
                k.tube([V(head) + q + V((.02, 0, .02)), V(head) + q + V((.02, 0, .92)), V(head) + q + V((-.18, 0, .92)), V(foot) + q + V((.02, 0, .90)), V(foot) + q + V((-.06, 0, .55)), V(foot) + q + V((.10, 0, .22))], .017, "orange", 10, bend=.10)
                k.wear("touch", V(head) + q + V((-.15, 0, .90)), V(foot) + q + V((0, 0, .88)), .07, 1)
                k.box(V(foot) + Y * s * S["half"] + V((-.02, 0, -.015)), (.20, .10, .05), "rubber")
                k.bolts([lerp(foot, head, (i + .62) / 6) + Y * s * (S["half"] + .020) for i in range(6)], Y * s, .013)

    # ---------------------------------------------------------------- stern
    def stern(self):
        k, y = self.k, HOLD[0]
        with k.on(group="Stern frame", tier=3, r=.012):
            for s in (1, -1):
                k.span(s * 1.995, s * 2.60, y - .36, y + .02, .93, 4.50, "chassis")
            k.span(-1.995, 1.995, y - .36, y + .02, 4.170, 4.50, "chassis")
            k.span(-1.995, 1.995, y - .045, y + .02, .93, 1.19, "chassis")
        with k.on(group="Stern frame", tier=1, r=.004):
            for s in (1, -1):
                k.span(s * 1.962, s * 1.996, y - .30, y - .02, 1.20, 3.99, "rubber"); k.span(s * 1.967, s * 1.996, y - .30, y - .02, 3.98, 4.158, "rubber")            # gasket land
                k.span(s * 2.05, s * 2.55, y - .375, y - .36, 3.20, 3.95, "chassis")
                k.box((s * 1.42, y - .40, 4.31), (.24, .08, .14), "graphite")
            k.span(-1.97, 1.97, y - .32, y - .02, 4.155, 4.172, "rubber")
            for z in (4.178, 4.440): k.span(-1.985, 1.985, y - .374, y - .357, z, z + .050, "chassis")          # the beam over the ramp is a girder like the frame at the bow
            for x in (0, .36, .72, 1.08, 1.80):
                for s in (1, -1) if x else (1,): k.span(s * x - .008, s * x + .008, y - .385, y - .357, 4.200, 4.470, "chassis")
        self.run_off((-1.9, y - .36, 4.49), (1.9, y - .36, 4.49), .36, .8)
        for s in (1, -1):
            self.run_off((s * 2.0, y - .36, 4.49), (s * 2.6, y - .36, 4.49), .7, .9); self.run_off((s * 2.05, y - .375, 3.20), (s * 2.55, y - .375, 3.20), 1.1, 1); self.run_off((s * 2.60, y - .33, 4.49), (s * 2.60, y, 4.49), 1.2, .8)
            k.wear("cargo", (s * 2.0, y - .36, 1.0), (s * 2.0, y - .36, 2.6), .12, .85)
            k.wear("touch", (s * 1.99, y - .2, 1.3), (s * 1.99, y - .2, 2.3), .20, .9)
            self.sternpost(s, y - .36)
            k.bolts([(s * x, y - .375, z) for x in (2.10, 2.50) for z in (3.26, 3.58, 3.89)], -Y, .016)
            k.bolts([(s * x, y - .36, z) for x in (2.08, 2.54) for z in (1.06, 1.30, 1.75, 2.95, 4.12, 4.40)], -Y, .018)
            self.lamp("work", (s * 1.42, y - .48, 4.31), (s * 1.15, y - 4.4, .3), .070, power=9, cone=95, label="Ramp flood")
            # Clearance light at each corner so a driver can judge the width in the dark
            self.lamp("marker", (s * 2.12, y - .362, 1.62), (s * 2.12, y - 5, 1.62), .026, "amber", .1, 150, "Ramp edge", bezel=False)
        self.ramp()

    def ramp(self):
        """Two leaves. Folded, the inner one is the pressure door. Cranks on the hinge shaft swing it from outside the hull, so nothing crosses the way in."""
        k, R = self.k, RAMP
        y, z = R["y"], R["z"]
        h, p = R["half"], R["pin"]
        l1, l2 = R["l"]
        A = self.body("Ramp inner", (0, y, z), "hinge", "", axis=(1, 0, 0), min=0, max=110, role="ramp")
        B = self.body("Ramp outer", (0, y - l1, z), "hinge", A, axis=(-1, 0, 0), min=0, max=188, role="ramp")
        C = self.body("Ramp toe", (0, y - l1 - l2, z + p - .045), "hinge", B, axis=(1, 0, 0), min=-30, max=20, role="ramp")
        # Built flat, pointing aft at the level of the pins. The pose turns it.
        def leaf(body, y0, l, inner):
            tip = .10 if inner else .045
            with k.on(group="Ramp", body=body, tier=3, r=.006):
                k.span(-h, h, y0 - .006, y0 - l + .006, z + p - .036, z + p, "graphite")
            with k.on(group="Ramp", body=body, tier=2, r=.006):
                # Beams of the two leaves sit between each other, so the folded pack is thin
                for i in range(6):
                    x = -1.80 + .72 * i + (0 if inner else .11) - .055
                    d0 = .125
                    d1 = d0 if inner else tip
                    k.prism([(y0 - .07, z + p - .036), (y0 - .07, z + p - .036 - d0 * .9), (y0 - l + (.10 if inner else .02), z + p - .036 - d1 * (.9 if inner else .35)), (y0 - l + (.10 if inner else .02), z + p - .036)], "x", x - .032, x + .032, "chassis")
                for s in (1, -1):
                    k.span(s * h, s * (h - .075), y0 - (.16 if inner else .006), y0 - l + .006, z + p, z + p + .075, "chassis")
            with k.on(group="Ramp", body=body, tier=1, r=.004):
                n = 4 if inner else 3
                for i in range(5):
                    x = -1.86 + i * .744 + .012
                    for j in range(n):
                        a, b = y0 - .02 - (l - .04) * j / n - .006, y0 - .02 - (l - .04) * (j + 1) / n + .006
                        k.span(x, x + .720, a, b, z + p, z + p + .014, "tread")
                for i in range(int(l / .30)):
                    yy = y0 - .20 - .30 * i
                    for s in (1, -1):            # cleats where tyres run, bare lane in the middle for boots
                        k.box((s * 1.12, yy, z + p + .022), (.98, .030, .018), "steel")
                        for e in (-.44, 0, .44): k.box((s * 1.12 + e, yy, z + p + .017), (.060, .066, .012), "steel")
            with k.on(group="Ramp", body=body, tier=0):
                for i in range(5):
                    for j in range(n): k.chequer(-1.848 + i * .744 + .03, -1.848 + i * .744 + .69, y0 - .02 - (l - .04) * (j + 1) / n + .04, y0 - .02 - (l - .04) * j / n - .04, z + p + .014, "tread")
            with k.on(group="Ramp", body=body):
                k.bolts([(x, y0 - q, z + p + .014) for x in (-1.80, -1.16, -.42, .42, 1.16, 1.80) for q in seams(.10, l - .10, 5)], Z, .010)
            for s in (1, -1):
                k.wear("cargo", (s * .82, y0 - .1, z + p), (s * .82, y0 - l + .05, z + p), .34, .95, body=body)
                k.wear("cargo", (s * h, y0 - .1, z + p + .07), (s * h, y0 - l + .05, z + p + .07), .08, .8, body=body)
            k.wear("touch", (0, y0, z + p), (0, y0 - l, z + p), .34, .7, body=body)
        leaf(A, y, l1, True); leaf(B, y - l1, l2, False)
        with k.on(group="Ramp", body=A, tier=1, r=.004):
            # Shaft runs through the posts to the cranks. Knuckles alternate with those of the frame.
            for x1, x2 in ((-1.90, -1.30), (-.35, .35), (1.30, 1.90)):
                k.cyl((x1, y, z), (x2, y, z), .052, "cast", 18)
            for s in (1, -1):
                with k.on(tier=2): k.cyl((s * 1.85, y, z), (s * (R["crank_x"] + .10), y, z), .038, "chrome", 18)
                c = ramp_crank(0.0)
                o = V((s * R["crank_x"], *c))
                with k.on(tier=2, r=.008):
                    d = V((0, c[0] - y, c[1] - z)).normalized(); q = X.cross(d)
                    for e in (-.052, .052):
                        k.loft([[V((s * R["crank_x"] + e + f, y, z)) + d * u + q * w for u, w in ((-.09, -.06), (-.09, .06), (0, .10), (R["crank"], .055), (R["crank"] + .055, .025), (R["crank"] + .055, -.025), (R["crank"], -.055), (0, -.10))] for f in (-.014, .014)], "orange")
                self.pin(o, X, .024, .135, "steel")
        with k.on(group="Stern frame", tier=1, r=.004):
            for x1, x2 in ((-1.26, -.39), (.39, 1.26)):
                k.cyl((x1, y, z), (x2, y, z), .052, "cast", 18)
                for x in (x1 + .15, x2 - .15):
                    k.span(x - .06, x + .06, y - .03, y + .24, z - .125, z - .045, "cast")
            for s in (1, -1):
                k.lathe((s * 2.602, y, z), X * s, [(.040, 0), (.095, 0), (.095, .04), (.070, .05), (.040, .05)], "cast", 24, True)
                k.span(s * 2.55, s * 2.69, R["base"][0] - .16, R["base"][0] + .16, R["base"][1] - .13, R["base"][1] - .075, "chassis")
                for e in (-.088, .088):
                    k.prism([(R["base"][0] - .12, R["base"][1] - .10), (R["base"][0] + .14, R["base"][1] - .10), (R["base"][0] + .05, R["base"][1] + .06), (R["base"][0] - .05, R["base"][1] + .06)], "x", s * R["crank_x"] + e - .010, s * R["crank_x"] + e + .010, "chassis")
                k.span(s * 2.495, s * (R["crank_x"] + .09), R["base"][0] - .16, R["base"][0] + .16, R["base"][1] - .175, R["base"][1] - .10, "chassis")
        for i, s in enumerate((1, -1)):
            nm = ("starboard", "port")[i]
            c = ramp_crank(0.0)
            self.ram((s * R["crank_x"], *R["base"]), (s * R["crank_x"], *c), .062, .61, "Ramp", (f"Ramp ram barrel {nm}", f"Ramp ram rod {nm}"), ("", A), eye=.050, width=.075, tail=.69)
            with k.on(group="Stern frame"): self.pin((s * R["crank_x"], *R["base"]), X, .022, .20)
            with k.on(group="Ramp", body=A, tier=1, r=.004):                  # lugs carry the shaft up to the leaf
                for x in ((.05, .30, 1.36, 1.84) if s > 0 else (-.05, -.30, -1.36, -1.84)): k.prism([(y - .15, z + p - .030), (y - .05, z + p - .030), (y + .030, z + .030), (y + .030, z - .030), (y - .040, z - .040)], "x", x - .022, x + .022, "cast")
        # Knuckles between the leaves
        with k.on(group="Ramp", tier=1, r=.004):
            for j, x in enumerate(seams(-1.68, 1.68, 12)):
                with k.on(body=(A, B)[j % 2]):
                    k.cyl((x - .13, y - l1, z), (x + .13, y - l1, z), .040, "cast", 16)
                    q = (1, -1)[j % 2]
                    k.span(x - .10, x + .10, y - l1 + q * .03, y - l1 + q * .13, z - .015, z + p - .030, "cast")
            for s in (1, -1):
                with k.on(body=A):               # fold drive, one drum each side under the edge
                    k.cyl((s * 1.88, y - l1, z), (s * 1.965, y - l1, z), .058, "orange", 20); k.span(s * 1.885, s * 1.945, y - l1 + .035, y - l1 + .12, z - .02, z + p - .030, "cast")
        with k.on(group="Ramp", body=C, tier=2, r=.005):
            q0, q1 = y - l1 - l2 - .012, y - l1 - l2 - R["toe"]
            k.loft([[V((x, q0, z + p - .060)), V((x, q1, z + p - .034)), V((x, q1, z + p - .020)), V((x, q0, z + p - .002))] for x in (-h + .03, h - .03)], "steel")
        k.wear("cargo", (-1.8, y - l1 - l2 - .2, z + p), (1.8, y - l1 - l2 - .2, z + p), .3, .9, body=C)
        for s in (1, -1):                        # stripes at the drop edge of the outer leaf only
            with k.on(group="Ramp", body=B, tier=1):
                self.stripes((s * h, y - l1 - l2 / 2, z + p + .037), Y * s, Z, l2 - .04, .07, .24)

    # ---------------------------------------------------------------- cab and crew cell
    def facet(self, quad, t=.10, mat="armour", win=None, frame_=.055, tier=3, rivet=True):
        """Armour slab with an optional pane set in a bolted clamp ring. win is u0 u1 v0 v1 inside the quad."""
        k = self.k
        q = [V(p) for p in quad]
        n = normal(q)
        if (sum(q, V()) / 4 - V((0, 12.2, 3.65))).dot(n) < 0:
            q, n = [q[1], q[0], q[3], q[2]], -n
            if win: win = (1 - win[1], 1 - win[0], win[2], win[3])
        c = sum(q, V()) / 4
        q = [c + (p - c) * (1 - .009 / max(.2, (p - c).length)) for p in q]
        if not win:
            with k.on(tier=tier, r=.012):
                k.loft([[p - n * t for p in q], q], mat)
            if rivet:
                c = sum(q, V()) / 4
                g = [c + (p - c) * (1 - .055 / max(.2, (p - c).length)) for p in q]
                k.bolts([lerp(g[i], g[(i + 1) % 4], j / m) for i in range(4) for m in [max(1, round((g[i] - g[(i + 1) % 4]).length / .30))] for j in range(m)], n, .010)
            return q, n
        at = lambda u, v: lerp(lerp(q[0], q[1], u), lerp(q[3], q[2], u), v)
        u0, u1, v0, v1 = win
        w, h = (at(u1, .5) - at(u0, .5)).length, (at(.5, v1) - at(.5, v0)).length
        cu, cv = .11 / w * (u1 - u0), .11 / h * (v1 - v0)
        ring = [at(u0 + cu, v0), at(u1 - cu, v0), at(u1, v0 + cv), at(u1, v1 - cv), at(u1 - cu, v1), at(u0 + cu, v1), at(u0, v1 - cv), at(u0, v0 + cv)]
        e = .012
        outer = [at(e, 0), at(1 - e, 0), at(1, e), at(1, 1 - e), at(1 - e, 1), at(e, 1), at(0, 1 - e), at(0, e)]
        with k.on(tier=tier, r=.010):
            if k.lod < 3:
                k.loft([outer, ring, [p - n * t for p in ring], [p - n * t for p in outer]], mat, False, True)
            else:
                k.loft([[p - n * t for p in q], q], mat)
        c = sum(ring, V()) / 8
        grow = lambda d: [c + (p - c) * (1 + d / (p - c).length) for p in ring]
        with k.on(tier=1, r=.004):
            k.loft([grow(frame_), grow(.002), [p + n * .024 for p in grow(.002)], [p + n * .024 for p in grow(frame_)]], "graphite", False, True)
            k.loft([[p - n * d for p in grow(o)] for o, d in ((.004, .062), (-.018, .062), (-.018, .018), (.004, .018))], "rubber", False, True)
        with k.on(tier=3):
            g = grow(-.004)
            k.poly([p - n * (.034, .034, -.004, -.025)[k.lod] for p in g], "glass")
        b = grow(frame_ * .56)
        k.bolts([lerp(b[i], b[(i + 1) % 8], j / m) + n * .024 for i in range(8) for m in [max(1, round((b[i] - b[(i + 1) % 8]).length / .15))] for j in range(m)], n, .010)
        return q, n

    def cab(self):
        """The cab rides on its springs, the frame does not. Everything here belongs to one moving body."""
        k = self.k
        n = self.body("Cab", (0, 11.5, SPRING["z"][1]), "slide", "", axis=(0, 0, 1), min=-SPRING["travel"], max=SPRING["travel"], role="cab")
        with k.on(group="Cab", body=n):
            self.front(); self.cell(); self.roof()

    def front(self):
        k = self.k
        Zs = [z for _, z in RING]
        F = lambda i, s: V((s * FACE[i][0], FACE[i][1], Zs[i]))
        C = lambda i, s: V((s * RING[i][0], FACE[i][2], Zs[i]))
        B = lambda i, s: V((s * RING[i][0], CAB_Y, Zs[i]))
        # The lower pane runs from behind the pilot's boots to the knee rail, so the ground under the nose stays in view
        self.facet([F(0, -1), F(0, 1), F(1, 1), F(1, -1)], .10, "armour", (.045, .955, .060, .945), .045)
        self.facet([F(1, -1), F(1, 1), F(2, 1), F(2, -1)], .10, "armour", (.050, .950, .060, .945))
        self.facet([F(2, -1), F(2, 1), F(3, 1), F(3, -1)], .10, "armour2", rivet=False)
        for s in (1, -1):
            self.facet([F(0, s), C(0, s), C(1, s), F(1, s)], .10, "armour", (.10, .90, .10, .925), .045)
            self.facet([F(1, s), C(1, s), C(2, s), F(2, s)], .10, "armour", (.075, .925, .065, .945))
            self.facet([F(2, s), C(2, s), C(3, s), F(3, s)], .10, "armour2", rivet=False)
            self.facet([C(0, s), B(0, s), B(1, s), C(1, s)], .10, "armour2", rivet=False)
            self.facet([C(1, s), B(1, s), B(2, s), C(2, s)], .10, "armour", (.075, .60, .10, .925))
            self.facet([C(2, s), B(2, s), B(3, s), C(3, s)], .10, "armour2", rivet=False)
        self.nosework(F, C, B)
        with k.on(tier=2, r=.008):
            k.prism([(-1.32, CAB_Y), (1.32, CAB_Y), (1.32, 14.40), (.72, 15.20), (-.72, 15.20), (-1.32, 14.40)], "z", 5.15, 5.215, "slate2")
        self.belly()
        self.wipers(F)
        a, b, c, e = F(2, -1), F(2, 1), F(3, 1), F(3, -1); self.visor(a, b, c, e, V((0, .56, .12)), (-.52, .52))
        for s in (1, -1): self.visor(F(2, s), C(2, s), C(3, s), F(3, s), V((s * .36, .54, .12)), (-.27, .27))

    def lap(self, base, up, lips, low, bolt=.15):
        """Angle along the lower edge of a row of plates: one flange lies on the plates, the other under the belly, mitred at every
        corner. base are the corners of the lower edge, up how far each of them runs sideways on a metre of height, lips how high the flange reaches there."""
        k = self.k; z0 = base[0].z; at = lambda z: [(b.x + u.x * (z - z0), b.y + u.y * (z - z0)) for b, u in zip(base, up)]
        m, e = (base[0] + base[1]) / 2 - V((0, 12.2, z0)), base[1] - base[0]; out = 1 if e.x * m.y - e.y * m.x > 0 else -1       # is the outside to the left of the run
        p = lambda i, z, d: V((*miter(at(z), i, out * d), z)); n = len(base)
        with k.on(tier=2, r=.004): k.loft([[p(i, lips[i], -.016), p(i, lips[i], .011), p(i, low - .012, .011), p(i, low - .012, -.080), p(i, low + .004, -.080), p(i, low + .004, -.016)] for i in range(n)], "graphite")
        for i in range(n - 1):
            a, b = [p(j, (lips[j] + low) / 2 + .002, .011) for j in (i, i + 1)], [p(j, low - .012, -.045) for j in (i, i + 1)]; w = normal([p(i, low, 0), p(i + 1, low, 0), p(i + 1, lips[i + 1], 0), p(i, lips[i], 0)])
            c = max(1, round((a[1] - a[0]).length / bolt)); f = [(j + .5) / c for j in range(c)]; w = w if w.dot(a[0] - V((0, 13.2, 3.6))) > 0 else -w
            k.bolts([lerp(*a, t) for t in f], w, .009); k.bolts([lerp(*b, t) for t in f], -Z, .009)

    def belly(self):
        """The underside of the cab, a face one walks under. One plate reaches out below all side plates, an angle laps the joint,
        and two hat stringers and three frames carry it between the spring brackets."""
        k = self.k; y0 = 12.90; low = 2.160
        up = lambda i: (V((RING[1][0] - RING[0][0], 0, 0)) if i == "B" else V((RING[1][0] - RING[0][0], FACE[1][2] - FACE[0][2], 0)) if i == "C" else V((FACE[1][0] - FACE[0][0], FACE[1][1] - FACE[0][1], 0))) / (RING[1][1] - RING[0][1])
        half = [(V((RING[0][0], y0, RING[0][1])), up("B")), (V((RING[0][0], FACE[0][2], RING[0][1])), up("C")), (V((FACE[0][0], FACE[0][1], RING[0][1])), up("F"))]
        flip = lambda v: V((-v.x, v.y, v.z)); line = half + [(flip(a), flip(b)) for a, b in reversed(half)]
        at = lambda z: [((abs(q.x + u.x * (z - q.z)) - .012) * (1 if q.x > 0 else -1), q.y + u.y * (z - q.z) - (.010 if 0 < i < 5 else 0), z) for i, (q, u) in enumerate(line)]
        with k.on(tier=3, r=.006): k.loft([[V(p) for p in at(z)] for z in (low, 2.200)], "armour2")
        self.lap([a for a, _ in line], [b for _, b in line], (2.248, 2.248, 2.227, 2.227, 2.248, 2.248), low)
        with k.on(tier=2, r=.006):                                               # a rail in the corner behind the joint ties belly and side plates together
            inn = [(1.385, y0 + .06), (1.385, 14.675), (.865, 15.243)]; inn += [(-x, y) for x, y in reversed(inn)]
            for a, b in zip(inn, inn[1:]): k.beam((*a, 2.222), (*b, 2.222), .085, .060, "graphite")
        self.under(y0 + .06, 15.02, low, (-.62, .62), (13.32, 13.98, 15.02), ((-.30, 13.65), (.30, 14.50)), 1.36, (0, 13.17))

    def under(self, y0, y1, z, xs, ys, covers, w, drain):
        """Hat stringers along, flat bars across, bolted covers over the drain cocks and the wiring, and the drain itself."""
        k = self.k
        for x in xs:
            with k.on(tier=1, r=.004): k.prism([(x - .085, z), (x + .085, z), (x + .085, z - .008), (x + .040, z - .008), (x + .030, z - .048), (x - .030, z - .048), (x - .040, z - .008), (x - .085, z - .008)], "y", y0, y1 - .06, "slate")
            k.bolts([(x + e, y, z - .008) for e in (-.064, .064) for y in seams(y0 + .06, y1 - .12, max(2, round((y1 - y0) / .16)))], -Z, .008)
        for i, y in enumerate(ys):
            g = w if y < 14.75 else 1.05
            with k.on(tier=1, r=.004):
                k.span(-g, g, y - .045, y + .045, z - .010, z + .002, "slate"); k.span(-g, g, y - .006, y + .006, z - .042, z - .008, "slate")
            k.bolts([(x, y + e, z - .010) for x in seams(-g + .06, g - .06, 14) if min(abs(x - q) for q in xs) > .10 for e in (-.027, .027)], -Z, .008)
        for x, y in covers:
            with k.on(tier=1, r=.004): k.span(x - .20, x + .20, y - .15, y + .15, z - .009, z + .002, "slate2"); k.span(x - .165, x + .165, y - .115, y + .115, z - .013, z - .006, "slate2")
            k.bolts([(x + a * .182, y + b, z - .009) for a in (-1, 1) for b in (-.12, -.04, .04, .12)] + [(x + a, y + b * .132, z - .009) for a in (-.11, -.037, .037, .11) for b in (-1, 1)], -Z, .008)
        with k.on(tier=1, r=.003):
            x, y = drain; k.lathe((x, y, z + .002), -Z, [(0, 0), (.062, 0), (.062, .012), (.044, .016), (.036, .008), (0, .008)], "cast", 24); k.cyl((x, y, z), (x, y, z - .052), .017, "steel", 14); k.lathe((x, y, z - .030), -Z, [(0, 0), (.026, 0), (.026, .014), (0, .014)], "steel", 6)
        k.bolts([(drain[0] + .053 * cos(t * tau / 6), drain[1] + .053 * sin(t * tau / 6), z - .010) for t in range(6)], -Z, .006)

    def visor(self, a, b, c, e, out, arms):
        """Sun visor over a pane, on a hinge bolted to the roof edge and held up by two stays. It folds down as an entry shutter."""
        k = self.k; n = normal([a, b, c, e]); n = n if n.z > 0 else -n; u = (b - a).normalized(); w = n.cross(u); w = w if w.z > 0 else -w; L = (b - a).length
        at = lambda q, up, off=0.0: (a + b) / 2 + u * q + w * up + n * off           # on the plate: along the edge, up the slope, off the face
        h = .085; f = L / 2 - .05; o = out.normalized(); g = o.cross(u).normalized(); g = g if g.z > 0 else -g
        with k.on(tier=2, r=.006):
            p, q = at(-f, h, .036), at(f, h, .036); r = [p, q, q + out, p + out]; k.slab(r if normal(r).dot(g) > 0 else r[::-1], .022, "slate2")
        with k.on(tier=1, r=.004):                                                          # its edges are folded down, or the plate would flutter
            k.box((p + q) / 2 + out - (o - u * o.dot(u)).normalized() * .008 - g * .008, (2 * f - .004, .012, .048), "slate2", basis(u, o))
            for e, i in ((p, .009), (q, -.009)): c = e + u * i - g * .004; k.beam(c + out * .09, c + out * .97, .012, .040, "slate2", g)      # along the slanted ends of the visors beside the middle one
            for e in (-.5, 0, .5) if L > 1.2 else (0,): c = (p + q) / 2 + u * e * f + g * .024; k.beam(c + out * .16, c + out * .88, .050, .012, "slate2", g)
        with k.on(tier=1, r=.004):
            k.cyl(at(-f + .02, h, .030), at(f - .02, h, .030), .014, "steel", 12)
            for q in seams(-f + .12, f - .12, 3 if L > 1.2 else 2): k.box(at(q, h + .012, .010), (.10, .085, .024), "graphite", basis(u, w))
            for q in arms:                                                                  # stay from the roof to the middle of the visor
                p0, p1 = at(q, h + .30, .022), at(q, h, .036) + out * .62 + g * .030; k.box(at(q, h + .30, .008), (.07, .07, .020), "graphite", basis(u, w)); k.cyl(p0, p1, .010, "steel", 10); k.box(p1 - g * .008, (.050, .060, .022), "graphite", basis(u, o)); k.cyl(p0 - u * .03, p0 + u * .03, .015, "steel", 10)
        k.bolts([at(q + e_, h + .036, .022) for q in seams(-f + .12, f - .12, 3 if L > 1.2 else 2) for e_ in (-.03, .03)], n, .009)

    def wipers(self, F):
        """Two wipers rest along the lower edge of the windscreen, out of the pilot's view. The blade lies on the glass."""
        k = self.k; a, b, c, e = F(1, -1), F(1, 1), F(2, 1), F(2, -1); n = normal([a, b, c, e]); n = n if n.y > 0 else -n; w = n.cross(X); w = w if w.z > 0 else -w
        for nm, x in (("port", -.66), ("starboard", .07)):
            o = (a + b) / 2 + X * x + w * .080
            W = self.body(f"Wiper {nm}", o, "hinge", "Cab", axis=tuple(-n), min=0, max=78, role="wiper", room="Cab and cell")
            at = lambda p, q, r: o + X * p + w * q + n * r; R = basis(X, w)
            with k.on(tier=1, r=.004): k.lathe(o - n * .004, n, [(0, 0), (.034, 0), (.034, .030), (.024, .038), (0, .038)], "graphite", 18)
            with k.on(body=W, tier=1, r=.003):
                k.lathe(at(0, 0, .034), n, [(0, 0), (.024, 0), (.024, .020), (.014, .026), (0, .026)], "graphite", 16)
                k.tube([at(0, 0, .048), at(.12, .014, .048), at(.24, .040, .045), at(.310, .062, .014), at(.335, .066, -.002)], .0075, "graphite", 8, 3)
                k.box(at(.335, .066, -.008), (.54, .012, .012), "graphite", R); k.box(at(.335, .066, -.0225), (.56, .006, .020), "rubber", R)

    def cell(self):
        """Bunk cell behind the cab. Same prism, thicker plate, small panes. 2.15 m to stand in."""
        k, P, (y0, y1) = self.k, CELL, CELL_Y
        loop = lambda q: [(x, z) for x, z in q] + [(-x, z) for x, z in reversed(q)]
        # Step ring where the wider cab bolts on
        oo = loop([(x + .025, z + (.025 if z > 4.9 else -.02 if z < 3 else 0)) for x, z in RING])
        ii = loop([(x - .14, z + (-.16 if z > 4.9 else .14 if z < 3 else 0)) for x, z in P])
        rr = loop([(x - .030, z + (-.030 if z > 4.9 else .030 if z < 3 else 0)) for x, z in RING])                   # its lip reaches over the plates of the cab
        with k.on(tier=2, r=.008):
            k.loft([[V((x, y, z)) for x, z in q] for q, y in ((oo, 12.72), (oo, 12.985), (rr, 12.985), (rr, 12.94), (ii, 12.94), (ii, 12.72))], "slate2", False, True)
            pp = [(x * .997, 3.7 + (z - 3.7) * .997) for x, z in loop(P)]                          # the aft ring stays open below, where the steps come up
            for i in range(len(pp) - 1): k.loft([[V((x, y, z)) for x, z in (pp[i], pp[i + 1], ii[i + 1], ii[i])] for y in (y0 - .004, y0 + .06)], "slate2")
        k.bolts([lerp((p[0] * .962, 12.72, 3.65 + (p[1] - 3.65) * .962), (q[0] * .962, 12.72, 3.65 + (q[1] - 3.65) * .962), j / 6) for p, q in zip(oo, oo[1:] + oo[:1]) for j in range(6)], -Y, .018)
        ys = (12.70, 11.24, 9.84, y0 + .02)
        for s in (1, -1):
            for a, b in zip(ys, ys[1:]):
                for i in range(3):
                    q = [V((s * P[i][0], a, P[i][1])), V((s * P[i][0], b, P[i][1])), V((s * P[i + 1][0], b, P[i + 1][1])), V((s * P[i + 1][0], a, P[i + 1][1]))]
                    win = (.30, .70, .42, .78) if i == 1 and a == ys[1] else (.22, .80, .38, .84) if i == 1 and a == ys[0] else None
                    m = ("graphite", "armour" if (a == ys[1]) == (s > 0) else "armour2", "slate2")[i]
                    q, nn = self.facet(q, .10, m, win, rivet=False)
                    if not win:
                        c = sum(q, V()) / 4
                        k.bolts([lerp(c, lerp(q[j], q[(j + 1) % 4], t), .93) for j in range(4) for t in ([.05, .37, .68] if (q[j] - q[(j + 1) % 4]).length > .9 else [.05, .55])], nn, .012)
            with k.on(tier=2, r=0):                                              # a splice behind every cross joint of the plates, set back one centimetre
                for y in ys[:-1]:
                    b = [miter([(s * x, z) for x, z in P], i, d * s) for d in (.012, .085) for i in range(4)]; k.loft([[V((x, y + e, z)) for x, z in b[:4] + b[:3:-1]] for e in (-.035, .035)], "rubber")
            # One long tank fairing below the bunk
            with k.on(tier=2, r=.030): k.span(s * 1.385, s * 1.84, 8.76, 12.56, 2.33, 2.98, "slate2")       # stops inside the wall, short of the room
            self.fairing(s); self.buttstraps(s)
            self.louvre((s * 1.5145, 8.34, 3.62), Y * s, V((-s * .052, 0, 1)), .66, .62, 7, .05)
        self.keelbox(y0)

    def keelbox(self, y0):
        """The box under the stair well and the belly of the cell. Side and bottom plates overlap, angles are bolted over both long
        edges and a cover plate over the seam in the middle."""
        k = self.k; low, side = 2.300, 1.250; P = [(y0 + .028, 1.495), (8.60, 1.495), (9.93, 2.297)]                      # run of the bottom, aft to forward
        line = lambda d: [miter(P, i, d) for i in range(3)]                       # d is upward from the outer face
        with k.on(tier=3, r=.005):
            for s in (1, -1): k.prism([(y0, 1.499), (8.60, 1.499), (9.92, 2.296), (9.92, 2.42), (y0, 2.42)], "x", *sorted((s * side, s * (side - .035))), "slate")
            k.prism(line(0) + line(.032)[::-1], "x", -side + .010, side - .010, "armour2")
            k.span(-1.27, 1.27, 9.88, 12.74, low, 2.350, "armour2")
        sec = lambda i, q: [(e, *miter(P, i, d)) for e, d in q]
        with k.on(tier=2, r=.003):
            for s in (1, -1): k.loft([[V((s * e, y, z)) for e, y, z in sec(i, ((side - .006, .066), (side + .010, .066), (side + .010, -.010), (side - .070, -.010), (side - .070, .003), (side - .006, .003)))] for i in range(3)], "slate2")
            k.loft([[V((e, y, z)) for e, y, z in sec(i, ((-.075, .003), (.075, .003), (.075, -.010), (-.075, -.010)))] for i in range(3)], "slate2")
            for y in (8.60, 9.30):                                              # frames across the wedge
                t = (y - 8.60) / 1.33; z = 1.495 + .802 * t; d = V((0, 1.33, .802)).normalized(); c = V((0, y + .10, z + .10 * .603)); n = V((0, d.z, -d.y))
                for x1, x2 in ((-1.18, -.075), (.075, 1.18)): k.box(((x1 + x2) / 2, *(c + n * .003)[1:]), (x2 - x1, .080, .014), "graphite", basis(X, d))
        for a, b in ((0, 1), (1, 2)):
            p, q = V((0, *P[a])), V((0, *P[b])); d = (q - p).normalized(); n = V((0, d.z, -d.y)); L = (q - p).length; m = round(L / .13); T = [p + d * (L * (j + .5) / m) for j in range(m)]
            k.bolts([t + n * .010 + X * x for t in T for x in (-.052, .052, -side + .034, side - .034)], n, .010)
            for s in (1, -1): k.bolts([t - n * .040 + X * s * (side + .010) for t in T], X * s, .010)
        # Aft bulkhead round the way through. The rubber of the joint lies on it
        x0, x1, z1 = PASS["x"][0] - .065, PASS["x"][1] + .065, PASS["z"][1] + .115; ya, yb = CELL_Y[0] - .0075, CELL_Y[0] + .034
        with k.on(tier=2, r=0):
            k.prism([(-1.235, 1.488), (x0, 1.488), (x0, 4.93), (-1.20, 4.93), (-1.40, 4.60), (-1.48, 3.10), (-1.235, 2.40)], "y", ya, yb, "graphite")
            k.prism([(1.235, 1.488), (x1, 1.488), (x1, 4.93), (1.20, 4.93), (1.40, 4.60), (1.48, 3.10), (1.235, 2.40)], "y", ya, yb, "graphite")
            k.span(x0 - .01, x1 + .01, ya, yb, z1, 4.93, "graphite")
        # Belly of the cell: angles along both long edges, stringers, frames, covers
        for s in (1, -1):
            u = V((s * (CELL[1][0] - CELL[0][0]) / (CELL[1][1] - CELL[0][1]), 0, 0)); e = [V((s * CELL[0][0], y, CELL[0][1])) for y in (9.86, 12.73)]
            self.lap(e, [u, u], (2.410, 2.410), low)
        self.under(10.02, 12.76, low, (-.62, .62), (10.20, 11.02, 11.90, 12.62), ((-.30, 10.61), (.30, 11.46), (-.30, 12.26)), 1.19, (0, 11.70))

    def roof(self):
        k = self.k
        with k.on(tier=3, r=.010):
            k.span(-1.19, 1.19, CELL_Y[0] + .01, 12.75, 4.98, 5.045, "slate2")
        k.plates((-1.15, CELL_Y[0] + .06, 5.045), X, Y, [0, 1.15, 2.30], [0, 1.50, 3.05, 4.62], .026, ["armour2", "armour"], .012, .011, back=0)
        with k.on(tier=1):
            k.plates((-1.24, CAB_Y + .04, 5.215), X, Y, [0, 1.24, 2.48], [0, 1.38], .026, ["armour", "armour2"], .012, .011)
        for s in (1, -1):
            self.lamp("work", (s * .92, 14.72, 5.31), (s * 1.9, 42, 1.0), .075, power=8, cone=36, label="Cab flood")
            with k.on(tier=0, r=.003):
                k.box((s * .92, 14.69, 5.235), (.05, .06, .05), "graphite")
            self.lamp("marker", (s * 1.3202, 14.0, 5.183), (s * 9, 14.0, 5.183), .022, "amber", .1, 150, "Cab marker", bezel=False)
