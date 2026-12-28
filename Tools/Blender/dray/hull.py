"""What people and cargo live in, seen from outside: the hold's skin, crew door, stair, stern ramp and the sprung cab."""
from hardware import *

RIBS = [HOLD[0] + i * (LOCK[1] - HOLD[0]) / 14 for i in range(15)]


class Hull(Fit):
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
        # Belly services: two drains, a cable duct, the hatches a fitter opens lying on his back
        with k.on(group="Hold belly", tier=1, r=.004):
            for x, r, m in ((-1.62, .034, "steel"), (-1.52, .024, "copper"), (1.58, .030, "steel")):      # slung under the ribs
                self.run([(x, y0 + .3, .936 - r), (x, y1 - .5, .936 - r)], r, m, base=Z, every=1.16)
            k.span(1.36, 1.50, y0 + .35, y1 - .6, .905, .937, "graphite")
            for i in (1, 4, 6, 9, 12):
                c = (RIBS[i] + RIBS[i + 1]) / 2
                k.span(-.52, .52, c - .36, c + .36, .950, .970, "armour2" if i % 3 else "orange")
                k.bolts([(a, c + b, .950) for a in (-.47, 0, .47) for b in (-.31, .31)], -Z, .012)
                for e in (-1, 1): self.latch((e * .30, c, .950), Y, -Z)
            for x, y in ((-1.80, 6.6), (1.80, 6.6), (-1.80, -7.4), (1.80, -7.4)):
                k.lathe((x, y, .969), -Z, [(0, 0), (.15, 0), (.15, .046), (.11, .056), (0, .046)], "chassis", 24)
        for i, x in ((3, -.75), (10, .75)):
            self.lamp("work", (x, RIBS[i] + .20, .945), (x, RIBS[i] + .20, 0), .045, power=2, cone=130, label="Belly")
        with k.on(group="Marks", tier=1):
            for i in (4, 9): k.text("DRAIN BEFORE\nOPENING", (0, (RIBS[i] + RIBS[i + 1]) / 2, .950), -X, Y, .075, "ink", .002)
            for x, y in ((-1.80, 6.6), (1.80, 6.6), (-1.80, -7.4), (1.80, -7.4)): k.text("JACK", (x, y + .24, .968), -X, Y, .07, "mark", .002)
        for s in (1, -1):
            for y in (-7.2, -4.4, -1.4, 2.0, 5.0): k.wear("cargo", (s * 2.55, y - .5, 1.0), (s * 2.55, y + .4, .98), .13, .75)      # what boots, chains and stones do to a sill
            for a, b in zip(RIBS, RIBS[1:]): self.run_off((s * 2.55, a + .12, 1.205), (s * 2.55, b - .12, 1.205), .27, .55 + .45 * abs(sin(a * 7 + s)))
            # Lift pads and tie rings along the sill
            for y in (6.9, 1.0, -.95, -5.9):
                with k.on(group="Sill", tier=1, r=.005):
                    k.span(s * 2.55, s * 2.572, y - .22, y + .22, .96, 1.18, "chassis")
                    k.torus((s * 2.605, y, 1.05), Y, .050, .013, "steel", 18, 8); k.box((s * 2.585, y, 1.10), (.03, .07, .05), "steel")
                k.bolts([(s * 2.572, y + p, z) for p in (-.17, .17) for z in (1.0, 1.14)], X * s, .015)
            self.flank(s)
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
            k.span(-2.19, 2.19, y0, y1, 4.36, 4.455, "slate", .010)
            x0, x1, z0, z1 = PASS["hull"]                                              # forward face, mostly behind the cell, with the way through to the steps
            for q in ((-2.50, x0, 1.21, 4.12), (x1, 2.50, 1.21, 4.12), (x0, x1, 1.21, z0), (x0, x1, z1, 4.12)): k.span(q[0], q[1], y1 - .05, y1 + .002, q[2], q[3], "slate2", .006)
        with k.on(group="Hold roof", tier=1, r=.005):
            for y in RIBS[1:-1]:
                k.span(-2.14, 2.14, y - .055, y + .055, 4.455, 4.49, "slate2")
        for y in RIBS[1:-1]:
            k.bolts([(x, y, 4.49) for x in seams(-2.0, 2.0, 6)], Z, .011)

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
        with k.on(group="Hold skin", tier=1, r=.003):
            end = door[0] - 1.45 if port else LOCK[1] - .4
            k.tube([(s * 2.680, HOLD[0] + .15, 2.06), (s * 2.680, end, 2.06)], .020, "steel", 8)      # lashing rail
            for y in RIBS:
                if y < end and y > HOLD[0] + .1:
                    k.box((s * 2.652, y, 2.06), (.055, .05, .06), "cast")
        if port:
            self.doorwall(DOOR["y"])

    # What each bay carries, from the stern forward. A yard repairs one plate at a time, so no two neighbours are alike
    LOW = {1: "vent box plain couplings strap plain vent hose step cover couplings plain cover vent".split(), -1: "cover plain vent step box couplings plain hose strap vent cover".split()}
    HIGH = {1: "press press press hatch patch number press press hatch dent number press press press".split(), -1: "press press press hatch dent number patch press press press number".split()}

    def bay(self, s, a, b, i):
        """One bay of pressed plate. The pressing stiffens it, the plate carries only itself."""
        k, n, u = self.k, X * s, Y * s
        m = ("slate", "slate", "slate2", "slate", "slate")[(i * 2 + (s > 0)) % 5]; high, low = self.HIGH[s][i], self.LOW[s][i]
        x, c, w = s * 2.500, (a + b) / 2, b - a - .14
        with k.on(group="Hold skin", tier=2, r=.008):
            k.span(s * 2.44, x + s * .008, a + .070, b - .070, 1.225, 1.635, "slate2")
            k.span(s * 2.44, x + s * .008, a + .070, b - .070, 3.655, 4.11, "slate2")
            if high != "dent" or k.lod: k.span(s * 2.44, x, a + .070, b - .070, 1.65, 3.64, m)
        if high == "dent" and k.lod == 0: self.dent(s, a + .070, b - .070, 1.65, 3.64, m, random.Random(i))
        if high in ("press", "patch") or high == "hatch":
            with k.on(group="Hold skin", tier=1, r=.012):
                for t in range(4):
                    q = a + .07 + w * (t + .5) / 4; top = 2.12 if high == "hatch" else 3.49
                    if low not in ("couplings", "cover", "box") or high != "hatch": k.span(x - s * .010, x + s * .022, q - w * .068, q + w * .068, 1.80 if low in ("plain", "vent", "step", "strap", "hose") else 2.02, top, m)
        if high == "number":                         # a smooth field for the number of the clamp overhead
            with k.on(group="Hold skin", tier=1, r=.012): k.span(x - s * .010, x + s * .020, a + .14, b - .14, 1.98, 3.49, m)
        if high == "hatch":
            y1, y2, z1, z2 = c - .40, c + .40, 2.22, 3.44
            with k.on(group="Hold skin", tier=1, r=.006): k.span(x - s * .004, x + s * .010, y1 - .025, y2 + .025, z1 - .025, z2 + .025, "rubber"); k.span(x, x + s * .024, y1, y2, z1, z2, "slate2"); k.span(x + s * .02, x + s * .034, y1 + .09, y2 - .09, z1 + .34, z2 - .10, "slate2")
            with k.on(group="Hold skin"):
                for z in (z1 + .16, z2 - .16): self.hinge((x + s * .024, y1 + .02, z), Z, n, .16)
                for z in (z1 + .20, z2 - .20): self.latch((x + s * .024, y2 - .06, z), Y, n)
                self.grab((x + s * .024, y2 - .06, 2.72), (x + s * .024, y2 - .06, 2.94), n, .055, .010, "orange", 0)
            k.bolts([(x + s * .024, y, z) for y in (y1 + .04, y2 - .04) for z in (z1 + .04, (z1 + z2) / 2, z2 - .04)], n, .009)
            with k.on(group="Marks", tier=0): k.text("CLAMP LINES\nVENT FIRST" if s > 0 else "BUS BARS\nMAIN OFF FIRST", (x + s * .024, c - .02, z1 + .17), u, Z, .045, "mark", .002)
            k.wear("touch", (x, y2 - .06, 2.5), (x, y2 - .06, 3.2), .14, .8); self.run_off((x, y1, z1 - .02), (x, y2, z1 - .02), .55, .8)
        if high == "patch":                          # somebody backed into it once
            p, q = c - .06 * s, 2.86
            with k.on(group="Hold skin", tier=1, r=.004): k.prism([(p - .36, q - .30), (p - .28, q - .38), (p + .30, q - .38), (p + .36, q - .32), (p + .36, q + .34), (p + .28, q + .40), (p - .30, q + .40), (p - .36, q + .34)], "x", x + s * .018, x + s * .028, "armour2")
            k.bolts([(x + s * .028, p + .325 * e, q + z) for e in (-1, 1) for z in seams(-.27, .30, 6)] + [(x + s * .028, p + y, q + z) for y in seams(-.24, .24, 5) for z in (-.345, .365)], n, .008)
            self.run_off((x, p - .34, q - .38), (x, p + .34, q - .38), .9, 1)
        # Between knee and shoulder, where a pilot walks past
        k_, kick = x + s * .008, 1.43
        if low == "vent":
            with k.on(group="Hold skin"): self.louvre((k_, c, kick), u, Z, .78, .30, 6, .045)
            self.run_off((k_, c - .38, 1.30), (k_, c + .38, 1.30), .30, 1); k.wear("heat", (k_, c - .3, 1.62), (k_, c + .3, 1.62), .22, .55, body="")
        elif low == "cover":
            with k.on(group="Hold skin", tier=1, r=.005): k.prism([(c - .33, 1.74), (c - .29, 1.70), (c + .29, 1.70), (c + .33, 1.74), (c + .33, 1.93), (c + .29, 1.97), (c - .29, 1.97), (c - .33, 1.93)], "x", x - s * .002, x + s * .016, "armour2" if i % 2 else "slate2")
            with k.on(group="Hold skin", tier=0, r=.002):
                for e in (-.28, -.10, .10, .28):
                    for z in (1.725, 1.945): k.lathe((x + s * .016, c + e, z), n, [(0, 0), (.015, 0), (.015, .005), (0, .006)], "steel", 12); k.box((x + s * .0220, c + e, z), (.002, .020, .004), "dark", Matrix.Rotation(e * 5, 3, "X"))
                k.tube([(x + s * .016, c - .07, 1.84), (x + s * .052, c - .07, 1.84), (x + s * .052, c + .07, 1.84), (x + s * .016, c + .07, 1.84)], .007, "steel", 8, bend=.02)
            with k.on(group="Marks", tier=0): k.text(("FILTER", "PUMP", "DRAIN")[i % 3], (x + s * .016, c + .19 * s, 1.835), u, Z, .035, "ink" if i % 2 else "mark", .002)
            k.wear("touch", (x, c - .1, 1.84), (x, c + .1, 1.84), .13, .8); self.run_off((x, c - .32, 1.70), (x, c + .32, 1.70), .42, 1)
        elif low == "couplings":
            with k.on(group="Hold skin", tier=1, r=.004): k.span(x - s * .002, x + s * .015, c - .34, c + .34, 1.70, 1.97, "armour2")
            for e, m2, t in ((-.23, "orange", "28 V"), (0, "teal", "AIR"), (.23, "steel", "WATER")):
                o = V((x + s * .015, c + e, 1.86))
                with k.on(group="Hold skin", tier=1, r=.003): k.lathe(o, n, [(0, 0), (.066, 0), (.066, .010), (.046, .014), (.046, .034), (0, .034)], "steel", 24); k.lathe(o + n * .030, n, [(0, 0), (.053, 0), (.053, .032), (.044, .040), (0, .040)], m2, 24)
                with k.on(group="Hold skin", tier=0, r=.002):
                    for q in range(3): k.box(o + n * .071, (.003, .016, .078), "graphite", Matrix.Rotation(q * tau / 3 + e, 3, "X")) if q == 0 else None
                    k.tube([o + n * .045 + Z * .052, o + n * .050 + Z * .075 + Y * .03, o + n * .020 + Z * .070 + Y * .062, o + Z * .060 + Y * .066], .0035, "steel", 6, 4)
                with k.on(group="Marks", tier=0): k.text(t, o - Z * .115, u, Z, .030, "ink", .002)
                k.wear("touch", o + n * .05, None, .08, .9); k.wear("oil", o - Z * .05, None, .07, .55)
            k.bolts([(x + s * .015, c + e, z) for e in (-.315, .315) for z in (1.725, 1.945)], n, .008); self.run_off((x, c - .32, 1.72), (x, c + .32, 1.72), .45, 1)
        elif low == "box":
            with k.on(group="Hold skin", tier=1, r=.008): k.span(x - s * .002, x + s * .105, c - .25, c + .25, 1.69, 1.96, "teal"); k.span(x + s * .10, x + s * .118, c - .235, c + .235, 1.705, 1.945, "teal")
            with k.on(group="Hold skin"):
                self.latch((x + s * .118, c, 1.925), Z, n)
                for e in (-.16, .16): self.hinge((x + s * .116, c + e, 1.71), Y, n, .09)
            with k.on(group="Marks", tier=0): k.text("SHACKLES" if s > 0 else "CHAIN", (x + s * .118, c, 1.80), u, Z, .036, "mark", .002)
            k.wear("touch", (x + s * .12, c - .1, 1.92), (x + s * .12, c + .1, 1.92), .12, .9); self.run_off((x, c - .25, 1.70), (x, c + .25, 1.70), .40, .9)
        elif low == "step":                          # a pocket for a boot and a bar for a glove
            with k.on(group="Hold skin", tier=1, r=.004):
                for q in ((-.21, -.18, 1.31, 1.55), (.18, .21, 1.31, 1.55), (-.18, .18, 1.31, 1.34), (-.18, .18, 1.52, 1.55)): k.span(k_ - s * .002, k_ + s * .045, c + q[0], c + q[1], q[2], q[3], "graphite")
                k.rect((k_, c, 1.43), u, Z, .37, .19, "dark", .001); k.cyl((k_ + s * .030, c - .19, 1.46), (k_ + s * .030, c + .19, 1.46), .012, "orange", 10)
            k.wear("touch", (k_ + s * .04, c - .16, 1.46), (k_ + s * .04, c + .16, 1.46), .09, 1)
        elif low == "strap":                         # two load straps thrown over the lashing rail
            for e, l, m2 in ((-.20, .46, "strap"), (.06, .58, "strap")):
                y = c + e
                with k.on(group="Hold skin", tier=1, r=0):
                    k.beam((s * 2.703, y, 2.083), (s * 2.703, y + .015, 2.06 - l), .050, .004, m2, n); k.beam((s * 2.656, y, 2.083), (s * 2.660, y - .02, 2.06 - l * .8), .050, .004, m2, n); k.box((s * 2.680, y, 2.082), (.050, .050, .004), m2)
                with k.on(group="Hold skin", tier=0, r=.004): k.box((s * 2.714, y + .012, 2.06 - l * .55), (.022, .066, .13), "steel"); k.box((s * 2.728, y + .012, 2.06 - l * .55 + .03), (.012, .060, .10), "graphite")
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
        k.bolts([(-2.505, y, z) for y in (a0 + .12, 5.15, 5.27, 5.72, 7.28, 7.82) for z in seams(1.30, 4.04, 7)], -X, .010)
        # Coaming in the one bright colour a pilot must find in a storm
        with k.on(group="Crew door frame", tier=2, r=.010):
            for y in (d[0], d[1]):
                k.box((-2.488, y, 2.375), (.164, .085, 2.44), "orange")
            for z in (1.200, 3.505):
                k.box((-2.488, sum(d) / 2, z), (.164, d[1] - d[0] + .083, .085), "orange")
        with k.on(group="Crew door frame", tier=2, r=.006):      # the leaf has cut corners, so the frame fills them
            for y, e in ((d[0] + .0425, 1), (d[1] - .0425, -1)):
                for z, g in ((1.2425, 1), (3.4625, -1)): k.prism([(y - e * .01, z - g * .01), (y + e * .107, z - g * .01), (y + e * .107, z), (y, z + g * .107), (y - e * .01, z + g * .107)], "x", -2.52, -2.43, "orange")
        k.bolts([(-2.570, y, z) for y in d for z in seams(1.40, 3.35, 6)] + [(-2.570, y, 3.505) for y in seams(d[0] + .12, d[1] - .12, 4)], -X, .011)
        # Track above and below. The leaf hangs from the upper one.
        with k.on(group="Crew door frame", tier=1, r=.004):
            for z, x, lip in ((3.665, -2.548, 1), (1.095, -2.60, -1)):
                k.span(-2.50, x, d[0] - 1.16, d[1] - .02, z - .035, z + .035, "steel" if z > 3 else "cast")
                k.span(x, -2.795 if z > 3 else -2.715, d[0] - 1.16, d[1] - .02, z + lip * .035, z + lip * .022, "steel" if z > 3 else "cast")
        k.wear("touch", (-2.70, d[0] - 1.1, 1.08), (-2.70, d[1], 1.08), .07, .7)
        self.grab((-2.505, 7.56, 1.75), (-2.505, 7.56, 2.75), -X, .085)
        self.grab((-2.505, d[0] - .02, 3.62 + .20), (-2.505, d[1] + .02, 3.62 + .20), -X, .06, .010, "steel")
        # Call panel ahead of the frame, at glove height from the stair
        with k.on(group="Crew door frame", tier=1, r=.005):
            k.box((-2.525, 7.72, 2.34), (.06, .17, .30), "graphite"); k.box((-2.558, 7.72, 2.40), (.010, .12, .10), "dark")
            k.cyl((-2.555, 7.695, 2.27), (-2.572, 7.695, 2.27), .020, "orange", 14); k.cyl((-2.555, 7.745, 2.27), (-2.572, 7.745, 2.27), .016, "green", 12)
        k.wear("touch", (-2.55, 7.70, 2.28), None, .16, 1)
        with k.on(group="Marks", tier=1):
            k.text("LOCK", (-2.5055, 7.62, 3.12), -Y, Z, .11, "mark"); k.text("PLUG DOOR\nSLIDES AFT", (-2.5055, 5.46, 2.72), -Y, Z, .055, "mark")
        yc = sum(d) / 2
        with k.on(group="Crew door frame", tier=1, r=.006):
            k.box((-2.552, yc, 3.98), (.10, .34, .11), "graphite")
        self.lamp("work", (-2.655, yc, 3.98), (-3.3, yc, 1.0), .055, power=4, cone=100, label="Crew door")

    def door(self):
        """Plug door. It comes out to clear the frame, then slides aft and lies flat on the hull, so nothing swings through the stair."""
        k, (a, b), (z0, z1) = self.k, DOOR["y"], DOOR["z"]
        g = .055
        a, b, z0, z1 = a + g, b - g, z0 + .005, z1 + .068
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
            k.span(X0, X0 + .020, a + .05, b - .05, z0 + .05, z1 - .05, "slate2")
        with k.on(group="Crew door", body=n, tier=1, r=.004):
            # Port light in a bolted ring, handwheel for when the power is gone
            k.lathe((X1, yc, 3.02), -X, [(.115, -.012), (.175, -.012), (.175, .016), (.115, .010)], "graphite", 28, True)
            k.disc((X1 - .002, yc, 3.02), -X, .117, "glass", 28)
            k.torus((X1 - .052, yc, 2.52), X, .135, .012, "orange", 28, 8); k.lathe((X1 - .014, yc, 2.52), -X, [(0, 0), (.045, 0), (.040, .040), (0, .044)], "steel", 18)
            for t in range(3):
                q = t * tau / 3 + .4
                k.beam((X1 - .046, yc, 2.52), (X1 - .052, yc + .13 * cos(q), 2.52 + .13 * sin(q)), .020, .010, "orange", X)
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
                k.span(s * 1.975, s * 1.995, y - .30, y - .02, 1.28, 4.155, "rubber")            # gasket land
                k.box((s * 2.30, y - .375, 2.45), (.19, .035, .36), "graphite"); k.box((s * 2.30, y - .395, 2.54), (.13, .008, .10), "dark")
                k.cyl((s * 2.26, y - .390, 2.38), (s * 2.26, y - .406, 2.38), .020, "green", 14); k.cyl((s * 2.34, y - .390, 2.38), (s * 2.34, y - .406, 2.38), .020, "orange", 14)
                k.span(s * 2.05, s * 2.55, y - .375, y - .36, 3.20, 3.95, "chassis")
                k.box((s * 1.42, y - .40, 4.31), (.24, .08, .14), "graphite")
            k.span(-1.97, 1.97, y - .32, y - .02, 4.155, 4.170, "rubber")
        self.run_off((-1.9, y - .36, 4.49), (1.9, y - .36, 4.49), .36, .8)
        for s in (1, -1):
            self.run_off((s * 2.0, y - .36, 4.49), (s * 2.6, y - .36, 4.49), .7, .9); self.run_off((s * 2.05, y - .375, 3.20), (s * 2.55, y - .375, 3.20), 1.1, 1); self.run_off((s * 2.60, y - .33, 4.49), (s * 2.60, y, 4.49), 1.2, .8)
            k.wear("cargo", (s * 2.0, y - .36, 1.0), (s * 2.0, y - .36, 2.6), .12, .85)
            k.wear("touch", (s * 2.30, y - .39, 2.40), None, .20, 1); k.wear("touch", (s * 1.99, y - .2, 1.3), (s * 1.99, y - .2, 2.3), .20, .9)
            k.bolts([(s * x, y - .375, z) for x in (2.10, 2.50) for z in (3.26, 3.58, 3.89)], -Y, .016)
            k.bolts([(s * x, y - .36, z) for x in (2.08, 2.54) for z in (1.06, 1.30, 1.75, 2.95, 4.12, 4.40)], -Y, .018)
            self.lamp("work", (s * 1.42, y - .48, 4.31), (s * 1.15, y - 4.4, .3), .070, power=9, cone=95, label="Ramp flood")
            # Clearance light at each corner so a driver can judge the width in the dark
            self.lamp("marker", (s * 2.12, y - .362, 1.62), (s * 2.12, y - 5, 1.62), .026, "amber", .1, 150, "Ramp edge", bezel=False)
        with k.on(group="Marks", tier=1):
            k.text("MAX 2.5 M", (0, y - .36, 4.31), X, Z, .17, "ink"); k.text("HOLD\nMAX\n4 T", (2.30, y - .375, 3.74), X, Z, .115, "ink")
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
                k.span(s * 2.55, s * (R["crank_x"] + .09), R["base"][0] - .16, R["base"][0] + .16, R["base"][1] - .175, R["base"][1] - .10, "chassis")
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
            self.front(); self.cell(); self.roof(); self.booms()

    def front(self):
        k = self.k
        Zs = [z for _, z in RING]
        F = lambda i, s: V((s * FACE[i][0], FACE[i][1], Zs[i]))
        C = lambda i, s: V((s * RING[i][0], FACE[i][2], Zs[i]))
        B = lambda i, s: V((s * RING[i][0], CAB_Y, Zs[i]))
        # The lower pane runs from behind the pilot's boots to the knee rail, so the ground under the nose stays in view
        self.facet([F(0, -1), F(0, 1), F(1, 1), F(1, -1)], .10, "armour", (.045, .955, .060, .945), .045)
        self.facet([F(1, -1), F(1, 1), F(2, 1), F(2, -1)], .10, "armour", (.050, .950, .060, .945))
        self.facet([F(2, -1), F(2, 1), F(3, 1), F(3, -1)], .10, "armour2")
        for s in (1, -1):
            self.facet([F(0, s), C(0, s), C(1, s), F(1, s)], .10, "armour", (.10, .90, .10, .925), .045)
            self.facet([F(1, s), C(1, s), C(2, s), F(2, s)], .10, "armour", (.075, .925, .065, .945))
            self.facet([F(2, s), C(2, s), C(3, s), F(3, s)], .10, "armour2")
            self.facet([C(0, s), B(0, s), B(1, s), C(1, s)], .10, "armour2")
            self.facet([C(1, s), B(1, s), B(2, s), C(2, s)], .10, "armour", (.075, .60, .10, .925))
            self.facet([C(2, s), B(2, s), B(3, s), C(3, s)], .10, "armour2")
            # Side plate detail: vent, step socket, data plate
            self.louvre((s * 1.6965, 13.36, 3.52), Y * s, V((-s * .062, 0, 1)), .30, .46, 6, .035)
            with k.on(tier=0, r=.004):
                k.box((s * 1.664, 13.36, 4.05), (.014, .30, .20), "armour2", Matrix.Rotation(-s * .062, 3, "Y"))
            # Avionics hatch below the side pane, tow eye, wash rail
            a, b, c, e = B(0, s), C(0, s), C(1, s), B(1, s); q = lambda u, v: lerp(lerp(a, b, u), lerp(e, c, u), v); nn = V((s * .9576, 0, -.288)).normalized()
            h = [q(u, v) for u, v in ((.26, .22), (.74, .22), (.74, .82), (.26, .82))]
            if normal(h).dot(nn) < 0: h.reverse()
            with k.on(tier=1, r=.005): k.slab(h, .014, "armour")
            k.bolts([lerp(h[i], h[(i + 1) % 4], t) + (sum(h, V()) / 4 - lerp(h[i], h[(i + 1) % 4], t)).normalized() * .035 + nn * .014 for i in range(4) for t in (0, .33, .66)], nn, .009)
            for u in (.36, .64): self.latch(q(u, .76) + nn * .014, q(0, 1) - q(0, 0), nn)
            with k.on(group="Marks", tier=1):
                w = (q(0, 1) - q(0, 0)).normalized()
                k.text("AVIONICS", q(.5, .50) + nn * .014, Y * s, w, .06, "ink", .002); k.text("NO STEP", q(.5, .10), Y * s, w, .05, "ink", .003)
        with k.on(tier=2, r=.008):
            k.span(-1.40, 1.40, CAB_Y + .02, 14.66, 2.165, 2.197, "graphite"); k.prism([(-1.32, CAB_Y), (1.32, CAB_Y), (1.32, 14.40), (.72, 15.20), (-.72, 15.20), (-1.32, 14.40)], "z", 5.15, 5.215, "slate2")
        # Nose floor pan, forward of the springs
        with k.on(tier=1, r=.006):
            k.prism([(-1.38, 14.64), (1.38, 14.64), (.86, 15.27), (-.86, 15.27)], "z", 2.17, 2.20, "graphite")
        self.wipers(F)
        a, b, c, e = F(2, -1), F(2, 1), F(3, 1), F(3, -1); self.visor(a, b, c, e, V((0, .56, .12)), (-.52, .52))
        for s in (1, -1): self.visor(F(2, s), C(2, s), C(3, s), F(3, s), V((s * .36, .54, .12)), (-.27, .27))

    def visor(self, a, b, c, e, out, arms):
        """Sun visor over a pane, on a hinge bolted to the roof edge and held up by two stays. It folds down as an entry shutter."""
        k = self.k; n = normal([a, b, c, e]); n = n if n.z > 0 else -n; u = (b - a).normalized(); w = n.cross(u); w = w if w.z > 0 else -w; L = (b - a).length
        at = lambda q, up, off=0.0: (a + b) / 2 + u * q + w * up + n * off           # on the plate: along the edge, up the slope, off the face
        h = .085; f = L / 2 - .05; o = out.normalized(); g = o.cross(u).normalized(); g = g if g.z > 0 else -g
        with k.on(tier=2, r=.006):
            p, q = at(-f, h, .036), at(f, h, .036); r = [p, q, q + out, p + out]; k.slab(r if normal(r).dot(g) > 0 else r[::-1], .022, "slate2")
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
        with k.on(tier=2, r=.010):
            k.loft([[V((x, 12.72, z)) for x, z in oo], [V((x, 12.94, z)) for x, z in oo], [V((x, 12.94, z)) for x, z in ii], [V((x, 12.72, z)) for x, z in ii]], "slate2", False, True)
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
            # Lockers hang below the bunk, opened from the ground
            for a, b, m in ((8.76, 9.76, "slate2"), (9.82, 11.10, "teal"), (11.16, 12.56, "bone")):
                self.locker(s * 1.385, s * 1.84, a, b, 2.33, 2.98, s, m)       # stops inside the wall, short of the room
            self.louvre((s * 1.5145, 8.34, 3.62), Y * s, V((-s * .052, 0, 1)), .66, .62, 7, .05)
            # Air and power umbilical socket
            with k.on(tier=1, r=.005):
                k.lathe((s * 1.512, 11.24, 3.36), X * s, [(0, 0), (.15, 0), (.15, .055), (.10, .075), (0, .08)], "orange", 24)
                k.tube([(s * 1.59, 11.24, 3.36), (s * 1.64, 11.5, 3.22), (s * 1.64, 12.2, 3.20), (s * 1.55, 12.70, 3.45)], .021, "cable", 8, 5)
            k.wear("touch", (s * 1.58, 11.24, 3.36), None, .2, .9)
            self.grab((s * 1.465, 10.0, 4.50), (s * 1.465, 12.6, 4.50), V((s * 1, 0, .12)), .085)
            for i in range(9):
                z = 1.55 + i * .36
                if z < 2.35: continue
                x = 1.861 if z < 2.98 else 1.54 - (z - 3.10) * .053 if z < 4.62 else 1.40
                self.rung((s * x, 9.60, z), (s * x, 9.24, z), X * s, .12)
        # Apron under the stair well and the belly plates
        with k.on(tier=3, r=.006):
            for s in (1, -1):
                q = [(s * 1.25, y0, 2.40), (s * 1.25, y0, 1.50), (s * 1.25, 8.60, 1.50), (s * 1.25, 9.90, 2.38)]
                k.slab(q if s > 0 else q[::-1], .035, "graphite")
            k.slab([(1.25, y0 + .028, 1.50), (-1.25, y0 + .028, 1.50), (-1.25, 8.60, 1.50), (1.25, 8.60, 1.50)], .03, "graphite"); k.slab([(1.25, 8.60, 1.50), (-1.25, 8.60, 1.50), (-1.25, 9.90, 2.31), (1.25, 9.90, 2.31)], .03, "graphite")
            k.span(-1.27, 1.27, 9.88, 12.72, 2.30, 2.345, "graphite")
        with k.on(group="Marks", tier=1):
            for s in (1, -1):
                u = Y * s
                k.text("CREW 2", (s * 1.5235, 10.54, 3.42), u, V((-s * .053, 0, 1)), .085, "ink", .002)
                k.text("AIR", (s * 1.5265, 10.95, 3.36), u, V((-s * .053, 0, 1)), .07, "ink", .002)

    def roof(self):
        k = self.k
        with k.on(tier=3, r=.010):
            k.span(-1.19, 1.19, CELL_Y[0] + .01, 12.71, 4.98, 5.045, "slate2")
        k.plates((-1.15, CELL_Y[0] + .06, 5.045), X, Y, [0, 1.15, 2.30], [0, 1.50, 3.05, 4.62], .026, ["armour2", "armour"], .012, .011, back=0)
        with k.on(tier=1):
            k.plates((-1.24, CAB_Y + .04, 5.215), X, Y, [0, 1.24, 2.48], [0, 1.38], .026, ["armour", "armour2"], .012, .011)
        with k.on(tier=1, r=.005):
            k.lathe((0, 11.30, 5.071), Z, [(0, 0), (.42, 0), (.42, .05), (.36, .085), (0, .095)], "slate2", 36); k.torus((0, 11.30, 5.20), Z, .15, .012, "orange", 24, 8); k.cyl((0, 11.30, 5.15), (0, 11.30, 5.20), .03, "steel", 12)
            for t in range(3):
                q = t * tau / 3; k.beam((0, 11.30, 5.195), (.145 * cos(q), 11.30 + .145 * sin(q), 5.20), .02, .01, "orange")
            k.box((.62, 13.55, 5.30), (.50, .62, .15), "graphite"); k.lathe((.62, 13.55, 5.375), Z, [(0, 0), (.19, 0), (.19, .02), (.16, .035), (0, .035)], "slate2", 28)
            for s in (1, -1):
                k.cyl((s * 1.06, 13.1, 5.24), (s * 1.06, 13.1 - .12, 6.02), .007, "cable", 6); k.cyl((s * 1.06, 13.1, 5.235), (s * 1.06, 13.1, 5.31), .020, "graphite", 10)
        k.bolts([(.39 * cos(t * tau / 10), 11.30 + .39 * sin(t * tau / 10), 5.121) for t in range(10)], Z, .012)
        for s in (1, -1):
            self.grab((s * 1.04, 9.10, 5.071), (s * 1.04, 12.5, 5.071), Z, .16, .015)
            self.lamp("work", (s * .92, 14.72, 5.31), (s * 1.9, 42, 1.0), .075, power=8, cone=36, label="Cab flood")
            with k.on(tier=0, r=.003):
                k.box((s * .92, 14.69, 5.235), (.05, .06, .05), "graphite")
            self.lamp("marker", (s * 1.3202, 14.0, 5.183), (s * 9, 14.0, 5.183), .022, "amber", .1, 150, "Cab marker", bezel=False)

    def booms(self):
        """Pods hide the ship's own stern from the seat, so two cameras stand out on booms."""
        k = self.k
        for s in (1, -1):
            c = V((s * 2.42, 15.02, 4.20))
            with k.on(tier=2, r=.010):
                k.box(c, (.24, .15, .98), "slate2")
            with k.on(tier=2, r=.006):
                k.tube([(s * 1.60, 14.72, 4.66), (s * 2.30, 15.02, 4.80), (s * 2.42, 15.02, 4.64)], .028, "graphite", 10, bend=.10)
                k.tube([(s * 1.70, 14.75, 3.40), (s * 2.30, 15.02, 3.58), (s * 2.42, 15.02, 3.74)], .022, "graphite", 10, bend=.08)
            with k.on(tier=1, r=.006):
                k.box(c + V((0, .083, 0)), (.20, .016, .90), "armour")
                k.box(c + V((0, -.078, .20)), (.17, .010, .36), "dark"); k.lathe(c + V((0, -.074, -.12)), -Y, [(0, 0), (.055, 0), (.055, .03), (.042, .03), (.040, .012), (0, .012)], "graphite", 20)
            self.lamp("work", c + V((0, -.100, -.34)), (s * 5.4, 4, .8), .055, power=5, cone=55, label="Boom flood")
