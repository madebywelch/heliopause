"""What carries the load: spine, fore frame, arms, keel rails and bumper."""
from hardware import *

LOW, HIGH = SPINE["low"], SPINE["high"]


class Structure(Fit):
    def spine(self):
        k, w, c, ys = self.k, SPINE["half"], SPINE["chord"], SPINE["nodes"]
        h = c / 2
        with k.on(group="Spine", tier=3, r=.012):
            for s in (1, -1):
                for z in (LOW, HIGH):
                    k.span(s * w - h, s * w + h, ys[0], ys[-1], z - h, z + h, "chassis")
        with k.on(group="Spine", tier=2, r=.008):
            for i, y in enumerate(ys):
                for s in (1, -1):
                    x = s * w
                    k.box((x, y, (LOW + HIGH) / 2), (.15, .16, HIGH - LOW - c), "chassis")
                    if i < len(ys) - 1:
                        z0, z1 = (LOW + h, HIGH - h) if i % 2 else (HIGH - h, LOW + h)
                        a, b = V((x, y + .13, z0)), V((x, ys[i + 1] - .13, z1)); d = (b - a).normalized()
                        k.beam(a - d * .05, b + d * .05, .11, .13, "chassis2" if (i * 5 + (s > 0)) % 7 == 2 else "chassis", X)
                for z in (LOW, HIGH):
                    k.box((0, y, z), (2 * w - c, .14, .15), "chassis")
                if i < len(ys) - 1:
                    s = 1 if i % 2 else -1
                    k.beam((s * (w - h), y + .09, LOW), (-s * (w - h), ys[i + 1] - .09, LOW), .07, .07, "chassis")
        # Gussets bolt outside the chords. Two rows of heads per plate, beads where the web members land.
        for i, y in enumerate(ys):
            for s in (1, -1) if i < len(ys) - 1 else ():
                x = s * (w + h)
                for z, q in ((LOW, 1), (HIGH, -1)):
                    if i == 0 or y in ARMS:
                        g = [(y - .34, z - .11), (y + .34, z - .11), (y + .34, z + .10), (y + .17, z + .34), (y - .17, z + .34), (y - .34, z + .10)] if q > 0 else [(y - .34, z + .11), (y + .34, z + .11), (y + .34, z - .10), (y + .17, z - .34), (y - .17, z - .34), (y - .34, z - .10)]
                        with k.on(group="Spine", tier=1, r=.004):
                            k.prism(g, "x", x, x + s * .020, "chassis")
                        k.bolts([(x + s * .020, y + a, z + q * b) for a in (-.27, -.16, .16, .27) for b in (-.06, .045)] + [(x + s * .020, y + a, z + q * .25) for a in (-.09, .09)], X * s, .017)
                    else:
                        with k.on(group="Spine", tier=1, r=.004):
                            k.span(x - s * .004, x + s * .012, y - .26, y + .26, z - .10, z + .10, "chassis")
                        k.bolts([(x + s * .012, y + a, z + b) for a in (-.20, -.08, .08, .20) for b in (-.055, .055)], X * s, .013)
                with k.on(group="Spine", tier=0):
                    for z, q in ((LOW + h, 1), (HIGH - h, -1)):
                        for a in (-1, 1):
                            k.weld([(s * w - .075, y + a * .084, z + q * .004), (s * w + .075, y + a * .084, z + q * .004)], .009)
                        k.weld([(s * w + s * .079, y - .08, z + q * .004), (s * w + s * .079, y + .08, z + q * .004)], .009)
                    if i < len(ys) - 1:                      # beads where the diagonal lands
                        for z, e in ((((LOW + h, HIGH - h) if i % 2 else (HIGH - h, LOW + h))[0], .13), (((LOW + h, HIGH - h) if i % 2 else (HIGH - h, LOW + h))[1], ys[i + 1] - y - .13)):
                            q = 1 if z < 5.6 else -1; k.weld([(s * w + s * .060, y + e - .09, z + q * .004), (s * w + s * .060, y + e + .09, z + q * .004)], .009)
        # Chord splices: this frame was shipped in three pieces
        for y in (-7.35, .45):
            for s in (1, -1):
                for z in (LOW, HIGH):
                    with k.on(group="Spine", tier=1, r=.004):
                        k.box((s * w, y, z), (c + .036, .46, c + .036), "chassis")
                    k.bolts([(s * (w + h + .018), y + a, z + b) for a in (-.17, -.06, .06, .17) for b in (-.07, .07)], X * s, .015)
                    k.bolts([(s * w + b, y + a, z + h + .018) for a in (-.17, -.06, .06, .17) for b in (-.07, .07)], Z, .015)
        for s in (1, -1):
            for z in (LOW, HIGH):
                for a, b in zip(ys, ys[1:]): self.run_off((s * (w + h), a + .1, z + h - .01), (s * (w + h), b - .1, z + h - .01), .30, .6 + .4 * abs(sin(a * 5)))
        # Hangers: the hold is a tenant of the frame, on ten pins
        for y in (4.05, 1.65, -1.85, -4.25, -7.70):
            for s in (1, -1):
                a, b = V((s * (w + .02), y, LOW - h - .03)), V((s * 1.62, y, 4.60))
                with k.on(group="Spine", tier=2, r=.006):
                    k.box((a.x, y, a.z), (.22, .30, .06), "chassis")
                    for q in (-.055, .055):
                        k.beam(a + Y * q, b + Y * q, .020, .15, "chassis", X)
                    k.box((s * 1.62, y, 4.525), (.26, .30, .05), "slate2"); k.box((s * 1.62, y, 4.585), (.16, .070, .09), "slate2")
                self.pin((s * 1.62, y, 4.60), Y, .030, .20)
                k.bolts([(s * 1.62 + p, y + q, 4.55) for p in (-.10, .10) for q in (-.12, .12)], Z, .014)

    def portal(self):
        """Fore cross frame. Spine, fore legs, lift engines and shield all meet here, so the ship is built outward from it."""
        k, y = self.k, LEGS[0]["y"]
        top = [(0, 6.56), (1.45, 6.56), (2.25, 6.26), (4.50, 5.76), (5.45, 5.70), (5.62, 5.55)]
        bot = [(5.62, 4.78), (5.45, 4.62), (4.35, 4.62), (2.50, 4.86), (1.62, 5.14), (1.36, 5.22), (0, 5.22)]
        full = lambda b: top + b[:-1] + [(-x, z) for x, z in reversed(b[:-1])] + [(-x, z) for x, z in reversed(top[1:])]
        holes = [(s * x, z, r) for s in (1, -1) for x, z, r in ((1.98, 5.70, .27), (2.80, 5.50, .25), (3.56, 5.33, .215), (4.24, 5.20, .165))]
        back = bot[:4] + [(1.62, 4.77), (1.36, 4.75), (0, 4.75)]
        with k.on(group="Fore frame", tier=3, r=.010):
            for a, prof in ((y - .43, back), (y + .37, bot)):
                k.web(full(prof), holes, "y", a, a + .06, "chassis")
            f = full(bot)
            for i in range(len(f)):
                p, q = V((f[i][0], y, f[i][1])), V((f[(i + 1) % len(f)][0], y, f[(i + 1) % len(f)][1]))
                n = Y.cross(q - p).normalized()
                k.beam(p, q, .94, .045, "chassis", n, .008)
        if k.lod == 2:                                                       # from far away a hole is a dark spot
            for x, z, r in holes:
                with k.on(group="Fore frame", tier=2):
                    for e in (y + .442, y - .442): k.disc((x, e, z), Y if e > y else -Y, r, "dark", 24)
        for x, z, r in holes:
            with k.on(group="Fore frame", tier=1, r=.004):
                k.lathe((x, y - .455, z), Y, [(r - .018, 0), (r + .030, 0), (r + .030, .025), (r + .001, .025), (r + .001, .885), (r + .030, .885), (r + .030, .91), (r - .018, .91)], "chassis", 28, True)
        for s in (1, -1):                                                     # streaks under the top edge and under every hole, on both faces of the frame
            for e in (y + .43, y - .43):
                for (x1, z1), (x2, z2) in zip(top, top[1:5]): self.run_off((s * x1, e, z1 - .02), (s * x2, e, z2 - .02), .75, .9)
                for x, z, r in holes[:4]: self.run_off((s * (x - r * .7), e, z - r * .7), (s * (x + r * .7), e, z - r * .7), .55, 1)
            self.run_off((s * 5.64, y - .4, 5.54), (s * 5.64, y + .4, 5.54), .8, 1)
            # Weld seams, bolted access covers and edge stiffeners on the front face
            f = y + .431
            with k.on(group="Fore frame", tier=0):
                for x in (1.45, 2.40, 3.20, 3.92, 4.62):
                    z0 = min(bot[i][1] + (bot[i + 1][1] - bot[i][1]) * (x - bot[i][0]) / (bot[i + 1][0] - bot[i][0]) for i in range(1, 6) if bot[i + 1][0] <= x <= bot[i][0])
                    z1 = max(top[i][1] + (top[i + 1][1] - top[i][1]) * (x - top[i][0]) / (top[i + 1][0] - top[i][0]) for i in range(5) if top[i][0] <= x <= top[i + 1][0])
                    k.weld([(s * x, f, z0 + .05), (s * x, f, z1 - .05)], .008)
                    k.bolts([(s * x + d, f, z) for d in (-.05, .05) for z in (z0 + .10, z1 - .10)], Y, .015)
            for x1, x2, z1, z2 in ((4.72, 5.34, 4.86, 5.46),):
                with k.on(group="Fore frame", tier=1, r=.005):
                    k.span(s * x1, s * x2, f, f + .018, z1, z2, "chassis")
                k.bolts([(s * (x1 + .05 + (x2 - x1 - .10) * a / 3), f + .018, z) for a in range(4) for z in (z1 + .05, z2 - .05)] + [(s * x, f + .018, (z1 + z2) / 2) for x in (x1 + .05, x2 - .05)], Y, .013)
                with k.on(tier=2): k.text("12"[s < 0], (s * 5.03, f + .018 if k.lod < 2 else f, 5.16), X * -1, Z, .34, "ink", .002 if k.lod < 2 else .012)
            # Spine lands on end plates
            for z in (LOW, HIGH):
                with k.on(group="Fore frame", tier=1, r=.005):
                    k.box((s * 1.15, y - .465, z - (.03 if z == HIGH else 0)), (.44, .068, .44), "chassis")
                k.bolts([(s * 1.15 + a, y - .499, z + b - (.03 if z == HIGH else 0)) for a in (-.18, .18) for b in (-.17, 0, .17)], -Y, .020)
            # Leg collar and the brace that takes landing drag back into the first arm
            x = 5.05
            with k.on(group="Fore frame", tier=2, r=.008):
                a, b = V((s * x, y - .33, 3.42)), V((s * 5.16, ARMS[0] + .06, 5.22)); d = (b - a).normalized()
                for e in (-.150, .150):           # twin bars, the jack passes between them
                    k.beam(a + X * e, b + X * e * .45, .045, .17, "chassis")
                k.box((s * x, y - .315, 3.44), (.38, .03, .40), "chassis"); k.box(b - d * .06 + Z * .02, (.24, .05, .26), "chassis")
            k.bolts([(s * x + p, y - .33, 3.44 + q) for p in (-.165, .165) for q in (-.15, .15)], -Y, .017)
            with k.on(group="Fore frame", tier=0):
                k.weld([(s * x - .16, y - .332, 3.52), (s * x - .14, y - .332, 3.52)], .010)
        self.shield(y)

    def shield(self, y):
        """Raked plate ahead of the frame. It takes entry flow and grit for whatever hangs behind it, and carries the name."""
        k = self.k
        with k.on(group="Shield", tier=3, r=.010):
            for s in (1, -1):
                for x1, x2, z0, z2, m in ((.012, 1.22, 6.02, 7.12, "armour"), (1.235, 2.36, 5.98, 7.12, "armour2" if s > 0 else "armour"), (2.375, 3.30, 6.16, 6.84, "armour" if s > 0 else "armour2")):
                    q = [V((s * x1, y + .86, z0)), V((s * x2, y + .80, z0)), V((s * x2, y + .42, z2)), V((s * x1, y + .48, z2))]
                    if s < 0: q.reverse()
                    k.slab(q, -.060 if normal(q).y < 0 else .060, m)
                    n = normal(q); n = n if n.y > 0 else -n
                    c = sum(q, V()) / 4
                    k.bolts([lerp(c, lerp(q[i], q[(i + 1) % 4], t), .92) + n * .060 for i in range(4) for t in (.04, .33, .67)], n, .018)
        with k.on(group="Shield", tier=1, r=.006):
            for s in (1, -1):
                for x, z in ((.62, 7.0), (1.80, 7.0), (2.84, 6.72)):
                    k.beam((s * x, y + .41, 6.02), (s * x, y + .81, 6.02), .07, .09, "chassis")
                    with k.on(tier=2): k.beam((s * x, y - .30, 6.10 if x > 2 else 6.55), (s * x, y + .585, z - .12), .07, .08, "chassis")
                    k.beam((s * x, y + .38, 5.98), (s * x, y + .44, z - .08), .06, .06, "chassis", X)
                k.beam((s * .05, y + .43, 7.17), (s * 2.40, y + .39, 7.17), .09, .09, "graphite")
                k.tube([(s * .10, y + .372, 7.155), (s * 2.3, y + .332, 7.155), (s * 2.42, y + .05, 6.90), (s * 2.2, y - .30, 6.36)], .014, "cable", 6, bend=.12)
                for x in (.30, .90, 1.50, 2.10): k.box((s * x, y + .380 - .0170 * x, 7.155), (.030, .055, .045), "steel")
        for s in (1, -1):
            for x in (.44, 1.10, 1.76, 2.26):
                self.lamp("work", (s * x, y + .47, 7.26), (s * x * 2.0, 34, 0), .085, power=9, cone=42, label="Brow flood")
                with k.on(group="Shield", tier=0, r=.003):
                    k.box((s * x, y + .42, 7.215), (.05, .05, .06), "graphite")
        a, b, c = V((-1.235, y + .86, 5.98)), V((-2.36, y + .80, 5.98)), V((-2.36, y + .42, 7.12))      # the port plate the name is on
        n = (b - a).cross(c - b).normalized(); up = (c - b).normalized(); up = (up - (b - a).normalized() * up.dot((b - a).normalized())).normalized()
        with k.on(group="Name", tier=2):
            k.text("DRAY", (a + b) / 2 + up * .60 + n * .060, (b - a), up, .31, "ink", .003 if k.lod < 2 else .014)
        # Mast, offset to port: range set and beacon
        with k.on(group="Shield", tier=1, r=.004):
            k.cyl((-2.95, y - .1, 6.05), (-2.95, y - .1, 7.30), .034, "graphite", 12)
            k.box((-2.95, y - .1, 7.06), (.46, .11, .18), "bone"); k.box((-2.95, y - .04, 7.06), (.40, .012, .13), "graphite")
            for i in range(3):
                k.cyl((2.62 + .12 * i, y - .1, 6.1), (2.62 + .12 * i, y - .15, 7.36 - .24 * i), .009, "cable", 6)
                k.cyl((2.62 + .12 * i, y - .1, 6.12), (2.62 + .12 * i, y - .1, 6.24), .022, "graphite", 8)
        self.lamp("beacon", (-2.95, y - .1, 7.33), (-2.95, y - .1, 9), .05, "red", 1, 180, "Mast beacon", tier=2)

    def arms(self):
        k = self.k
        zl = lambda x: ARM["low"][0] + (ARM["low"][1] - ARM["low"][0]) * (x - ARM["root"]) / (ARM["tip"] - ARM["root"])
        zh = lambda x: ARM["high"][0] + (ARM["high"][1] - ARM["high"][0]) * (x - ARM["root"]) / (ARM["tip"] - ARM["root"])
        x0, x1 = ARM["root"], ARM["tip"]
        holes = ((1.80, .27), (2.56, .22), (POD["x"], .16), (5.15, .09))
        for i, y in enumerate(ARMS):
            for s in (1, -1):
                with k.on(group="Arms", tier=3, r=.008):
                    k.web([(s * x0, zl(x0)), (s * x1, zl(x1)), (s * x1, zh(x1)), (s * x0, zh(x0))], [(s * x, (zl(x) + zh(x)) / 2, r) for x, r in holes], "y", y - .022, y + .022, "chassis", 24)
                    k.beam((s * x0, y, zl(x0)), (s * x1, y, zl(x1)), .26, .045, "chassis"); k.beam((s * x0, y, zh(x0)), (s * x1, y, zh(x1)), .26, .045, "chassis")
                if k.lod == 2:
                    for x, r in holes[:3]:
                        with k.on(group="Arms", tier=2):
                            for q in (1, -1): k.disc((s * x, y + q * .036, (zl(x) + zh(x)) / 2), Y * q, r, "dark", 24)
                with k.on(group="Arms", tier=1, r=.004):
                    for x, r in holes:
                        k.ring((s * x, y, (zl(x) + zh(x)) / 2), Y, r + .022, r - .004, .085, "chassis", 24)
                    for x in (2.18, POD["x"] - .76, POD["x"] + .76):
                        for q in (-1, 1):
                            k.span(s * x - .012, s * x + .012, y + q * .022, y + q * .125, zl(x) + .022, zh(x) - .022, "chassis", 0)
                    k.span(s * (x0 - .005), s * (x0 + .045), y - .33, y + .33, 4.80, 6.22, "chassis")
                for q in (.03, -.03):                    # water stands on the flanges and runs down the web
                    for xa, xb in ((x0, 2.6), (2.6, 4.0), (4.0, x1)): self.run_off((s * xa, y + q, zh(xa) - .02), (s * xb, y + q, zh(xb) - .02), .55, .75 + .25 * sin(i * 3 + xa))
                k.bolts([(s * (x0 + .045), y + a, z) for a in (-.27, -.18, .18, .27) for z in (4.90, 5.14, 5.38, 5.62, 5.86, 6.10)], X * s, .020)
                with k.on(group="Arms", tier=0):
                    for q in (-1, 1):
                        k.weld([(s * (x0 + .05), y + q * .026, zl(x0) + .026), (s * x1, y + q * .026, zl(x1) + .026)], .008)
                        k.weld([(s * (x0 + .05), y + q * .026, zh(x0) - .026), (s * x1, y + q * .026, zh(x1) - .026)], .008)
                        k.weld([(s * (x0 + .049), y + q * .026, zl(x0) + .03), (s * (x0 + .049), y + q * .026, zh(x0) - .03)], .010)
                # Slings, claws and boots take the paint off the lower flange first
                k.wear("cargo", (s * 2.4, y, zl(2.4) - .03), (s * 5.3, y, zl(5.3) - .03), .20, .60); k.wear("touch", (s * (x1 + .05), y, 5.10), None, .20, .75)
                # Tip: the widest thing beside a pod, so it is one of the three places that carry stripes
                with k.on(group="Arms", tier=2, r=.008):
                    k.span(s * x1, s * (x1 + .055), y - .15, y + .15, 5.03, 5.53, "chassis")
                self.stripes((s * (x1 + .055), y, 5.20), Y * s, Z, .28, .30, .15)
                with k.on(group="Arms"):
                    self.lamp("marker", (s * (x1 + .055), y, 5.45), (s * 9, y, 5.45), .026, "green" if s > 0 else "red", .1, 160, "Arm tip", bezel=False)
        # Winch beams tie each pair of arms and carry the spreader
        for n, (cx, cy, s) in enumerate(STATIONS):
            a, b = cy - 1.70 + .03, cy + 1.70 - .03
            with k.on(group="Winches", tier=2, r=.008):
                for q in (-1, 1):
                    k.span(cx + q * .76 - .07, cx + q * .76 + .07, a, b, 5.26, 5.48, "chassis")
                x = s * 5.27
                k.span(x - .06, x + .06, a, b, 5.16, 5.40, "chassis2" if n == 2 else "chassis")
            self.run_off((s * 5.33, a, 5.39), (s * 5.33, b, 5.39), .26, 1)
            with k.on(group="Winches", tier=1, r=.006):
                k.span(cx - .70, cx + .70, cy - .32, cy - .22, 5.27, 5.37, "chassis"); k.span(cx - .70, cx + .70, cy + .22, cy + .32, 5.27, 5.37, "chassis")
                k.cyl((cx - .66, cy, 5.44), (cx + .66, cy, 5.44), .045, "cast", 14); k.lathe((cx - .56, cy, 5.44), X, [(0, 0), (.20, 0), (.20, .022), (.125, .022), (.125, .54), (.20, .54), (.20, .58), (.125, .58), (.125, 1.098), (.20, 1.098), (.20, 1.12), (0, 1.12)], "steel", 28)
                k.lathe((cx + s * .60, cy, 5.44), X * s, [(0, 0), (.13, 0), (.13, .05), (.10, .06), (.10, .26), (.08, .29), (0, .29)], "orange", 24)
                k.box((cx - s * .64, cy, 5.44), (.10, .26, .30), "graphite")
                for t in range(16) if k.lod == 0 else ():        # laid rope, two layers in from each flange
                    for u in (-1, 1):
                        k.torus((cx + u * (.06 + .0285 * t), cy, 5.44), X, .134, .012, "cast", 24, 6)
            for u in (-1, 1):
                for v in (-1, 1):
                    x, yy = cx + u * SPREADER["fall_x"], cy + v * (SPREADER["fall_y"] - .11)
                    with k.on(group="Winches", tier=1, r=.004):
                        k.lathe((x - .022, yy, 5.20), X, [(.02, 0), (.115, 0), (.115, .010), (.098, .016), (.098, .028), (.115, .034), (.115, .044), (.02, .044)], "cast", 24, True)
                        for w in (-1, 1):
                            k.prism([(yy - .07, 5.12), (yy + .07, 5.12), (yy + .055, 5.34), (yy - .055, 5.34)], "x", x + w * .034 - .006, x + w * .034 + .006, "graphite")
                        k.box((x + u * .05, yy, 5.32), (.10, .10, .04), "graphite")
                        k.tube([(cx + u * .32, cy + v * .06, 5.57), (x, yy - v * .02, 5.31)], .010, "cast", 6)
                    self.pin((x, yy, 5.20), X, .018, .085)
            # The number stands in its own box in the middle, the load it may carry stands an arm's length away
            with k.on(group="Marks", tier=1): self.boxed(str(n + 1), (s * 5.330, cy, 5.28), Y * s, Z, .15); k.text("MAX 5 T", (s * 5.330, cy - 1.02, 5.28), Y * s, Z, .11, "ink", .002)

    def boxed(self, t, p, u, v, size, mat="ink", lift=.002):
        """A number in a frame, so that nobody reads it together with what is written beside it."""
        k, p, u, v = self.k, V(p), V(u).normalized(), V(v).normalized(); w, h, e = size * (len(t) * .93 + .35), size * 1.42, size * .10
        k.text(t, p, u, v, size, mat, lift)
        for a, b, c, d in ((0, h / 2, w + e, e), (0, -h / 2, w + e, e), (w / 2, 0, e, h - e), (-w / 2, 0, e, h - e)): k.rect(p + u * a + v * b, u, v, c, d, mat, lift)

    def keel(self):
        """Two rails run under the cab to the bumper. Batteries, water and air sit between them, all in reach from the ground."""
        k = self.k
        with k.on(group="Keel", tier=3, r=.008):
            for s in (1, -1):
                k.ibeam((s * 1.05, 7.86, 1.22), (s * 1.05, 16.40, 1.22), .24, .40, "chassis", tf=.045, tw=.03)
        with k.on(group="Keel", tier=2, r=.006):
            for y in (8.9, 11.68, 13.2, 14.95):
                k.box((0, y, 1.20), (2.08, .14, .24), "chassis")
            for s in (1, -1): self.run_off((s * 1.17, 7.95, 1.41), (s * 1.17, 16.3, 1.41), .40, .8)
            for y1, y2 in ((8.97, 11.60), (11.75, 13.13)):
                for s in (1, -1):
                    k.beam((s * .97, y1 - .06, 1.19 + .03 * s), (-s * .97, y2 + .06, 1.19 + .03 * s), .07, .05, "chassis")
        for s in (1, -1):
            for y in (8.4, 9.7, 11.0, 12.4, 13.9, 15.6):
                with k.on(group="Keel", tier=0, r=.002):
                    for q in (-1, 1):
                        k.box((s * 1.05 + q * .066, y, 1.22), (.10, .016, .31), "chassis")
            k.bolts([(s * 1.17, y + a, 1.02 + .0) for y in (8.9, 11.68, 13.2, 14.95) for a in (-.05, .05)], -Z, .014)
            for i, (y, m) in enumerate(((11.13, "armour2"), (12.12, "teal"))):
                self.locker(s * 1.20, s * 1.84, y - .46, y + .46, 1.06, 1.88, s, m)
                self.louvre((s * 1.862, y, 1.36), Y * s, Z, .62, .30, 5, .03)
                with k.on(group="Keel", tier=1, r=.004):
                    k.span(s * 1.155, s * 1.21, y - .3, y + .3, 1.05, 1.30, "graphite")
            for i, m in enumerate(("bone", "steel", "orange")):
                z = 1.24 + .245 * i
                with k.on(group="Keel", tier=2, r=.006):
                    k.lathe((s * 1.44, 12.82, z), Y, [(0, -.07), (.075, -.045), (.104, .01), (.104, 1.16), (.08, 1.22), (.034, 1.25), (.034, 1.30), (0, 1.30)], m, 24)
                with k.on(group="Keel", tier=0, r=.003):
                    k.cyl((s * 1.44, 14.12, z), (s * 1.44, 14.17, z), .040, "steel", 8); k.cyl((s * 1.44, 14.145, z), (s * 1.52, 14.145, z), .012, "copper", 8)
                    for y in (12.98, 13.86):
                        k.ring((s * 1.44, y, z), Y, .112, .1045, .05, "steel", 24)
            with k.on(group="Keel", tier=2, r=.004):
                for y in (12.98, 13.86):
                    k.box((s * 1.335, y, 1.48), (.022, .05, .86), "graphite"); k.box((s * 1.25, y, 1.09), (.20, .05, .05), "graphite")
                k.tube([(s * 1.52, 14.145, 1.24), (s * 1.52, 14.145, 1.78), (s * 1.30, 14.145, 1.86), (s * 1.10, 14.3, 1.50), (s * 1.10, 14.3, 1.41)], .012, "copper", 8, bend=.05)
        for i, (m, r) in enumerate((("steel", .030), ("copper", .022), ("cable", .026), ("steel", .018))):
            x = .22 + i * .10
            z = 1.319 + r; self.run([(x, 7.89, z), (x, 10.0, z), (x + .12, 10.4, z), (x + .12, 14.98, z)], r, m, base=-Z, every=1.3)       # they lie on the cross members
        # Spring units. The lower seat belongs to the rail, the upper one to the cab.
        for i, (s, y) in enumerate((s, y) for s in (1, -1) for y in SPRING["y"]):
            x, (z0, z1) = s * SPRING["x"], SPRING["z"]
            with k.on(group="Springs", tier=1, r=.004):
                k.box((x, y, 1.4375), (.38, .38, .037), "cast"); k.lathe((x, y, 1.456), Z, [(0, 0), (.115, 0), (.115, .03), (.070, .045), (.070, .30), (.058, .31), (0, .31)], "graphite", 20)
            k.bolts([(x + a, y + b, 1.458) for a in (-.15, .15) for b in (-.15, .15)], Z, .015)
            n = self.body(f"Cab spring {i + 1}", (x, y, z0 + .03), "stretch", "", toward="Cab", point=(x, y, z1 - .01), role="coil")
            with k.on(group="Springs", body=n, tier=1):
                k.coil((x, y, z0 + .055), (x, y, z1 - .035), .135, .021, 5.5, "orange")
            with k.on(group="Springs", body="Cab", tier=1, r=.004):
                k.box((x, y, z1 + .018), (.36, .36, .036), "cast"); k.cyl((x, y, z1), (x, y, z0 + .20), .040, "chrome", 16); k.cyl((x, y, z1), (x, y, z1 - .06), .085, "cast", 20)
            if k.lod > 1:                                # from far away a spring is a post
                with k.on(group="Springs", tier=3): k.box((x, y, 1.79), (.22, .22, .78), "orange" if k.lod == 2 else "graphite")
            k.wear("oil", (x, y, 1.77), None, .16, .7)
        self.bumper()

    def bumper(self):
        """A push bar that stays below the pilot's sight line. The drum lies in the bar, not on it."""
        k = self.k
        with k.on(group="Bumper", tier=3, r=.014):
            for z0, z1 in ((.98, 1.10), (1.37, 1.49)):
                k.prism([(16.36, z0), (16.98, z0 + .03 * (z0 < 1.2)), (17.04, z1 - .02 * (z0 > 1.2)), (16.36, z1)], "x", -1.92, 1.92, "graphite")
            for s in (1, -1):
                k.prism([(16.30, .98), (16.98, 1.01), (17.06, 1.30), (17.0, 1.66), (16.30, 1.70)], "x", s * 1.30, s * 1.94, "graphite")
                k.prism([(16.05, 1.02), (16.88, 1.05), (16.95, 1.30), (16.88, 1.62), (16.05, 1.62)], "x", s * 1.939, s * 2.20, "chassis")
            k.span(-1.90, 1.90, 16.36, 16.42, 1.08, 1.40, "graphite")
        for s in (1, -1):
            self.stripes((s * 2.202, 16.44, 1.32), Y * s, Z, .72, .50, .24)
            with k.on(group="Bumper", tier=1, r=.012):
                for x in (.58, 1.62):
                    k.box((s * x, 17.08, 1.24 if x < 1 else 1.33), (.30, .11, .50 if x < 1 else .62), "rubber")
                k.lathe((s * 1.13, 16.96, 1.24), Y, [(.055, 0), (.105, 0), (.105, .13), (.055, .13)], "orange", 24, True)
                k.span(s * .80, s * .86, 16.40, 16.98, 1.08, 1.40, "graphite"); k.span(s * .96, s * 1.31, 16.93, 16.968, 1.09, 1.39, "graphite")
            k.bolts([(s * x, 17.137, z) for x in (.50, .66) for z in (1.06, 1.42)] + [(s * x, 17.137, z) for x in (1.54, 1.70) for z in (1.10, 1.56)], Y, .015)
            for x in (1.45, 1.76):
                self.lamp("head", (s * x, 16.93, 1.80), (s * x * 1.5, 40, .3), .088, power=12, cone=36, label="Head lamp")
            with k.on(group="Bumper", tier=1, r=.008):
                k.span(s * 1.32, s * 1.90, 16.62, 16.82, 1.68, 1.92, "graphite")
            with k.on(group="Bumper"):
                self.lamp("marker", (s * 2.20, 16.75, 1.56), (s * 9, 16.75, 1.56), .024, "amber", .1, 160, "Bow marker", bezel=False)
        with k.on(group="Bumper", tier=1, r=.005):
            k.lathe((-.62, 16.70, 1.24), X, [(0, 0), (.125, 0), (.125, .03), (.078, .03), (.078, 1.21), (.125, 1.21), (.125, 1.24), (0, 1.24)], "steel", 24)
            k.lathe((-.80, 16.70, 1.24), X, [(0, 0), (.11, 0), (.11, .16), (0, .16)], "orange", 20)
            k.cyl((-.83, 16.70, 1.24), (.83, 16.70, 1.24), .035, "cast", 14); k.box((0, 17.03, 1.24), (.40, .07, .30), "steel"); k.box((0, 17.068, 1.24), (.26, .012, .07), "dark")
            for t in range(22) if k.lod == 0 else ():
                k.torus((-.55 + .052 * t, 16.70, 1.24), X, .090, .013, "cast", 20, 6)
            k.lathe((0, 17.10, 1.16), X, [(.030, -.016), (.052, -.016), (.052, .016), (.030, .016)], "orange", 16, True)
        k.wear("touch", (-1.9, 17.14, 1.3), (1.9, 17.14, 1.3), .30, .55)
        for s in (1, -1): k.wear("cargo", (s * 2.2, 16.3, 1.1), (s * 2.2, 16.95, 1.1), .16, .85); k.wear("cargo", (s * 1.17, 8.2, 1.42), (s * 1.17, 15.8, 1.42), .10, .55)
