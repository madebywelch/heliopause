"""What runs along the frame: bottles, reactor, radiators, pipes, cable tray and the walk to reach them."""
from hardware import *


class Systems(Fit):
    def bottles(self):
        k = self.k
        self.valves = []
        for s in (1, -1):
            for y1, l, m in ((6.55, 3.20, "bone"), (2.75, 3.20, "teal"), (-1.05, 3.20, "bone")):
                x = s * .455; z = 5.60; r = .385
                with k.on(group="Bottles", tier=2, r=.006):
                    k.lathe((x, y1, z), -Y, [(0, -.24), (.09, -.235), (.23, -.18), (.335, -.085), (r, .03), (r, l - .03), (.335, l + .085), (.23, l + .18), (.09, l + .235), (0, l + .24)], m, 36)
                with k.on(group="Bottles", tier=1, r=.004):
                    for t in (.12, .5, .88):
                        k.ring((x, y1 - l * t, z), Y, r + .012, r - .002, .06, "steel", 36)
                        with k.on(tier=2): k.box((x, y1 - l * t, z - r - .055), (.22, .09, .15), "graphite"); k.span(0, s * 1.02, y1 - l * t - .05, y1 - l * t + .05, 5.02, 5.10, "graphite")      # a bearer from chord to chord
                        k.box((x + s * (r + .02), y1 - l * t, z), (.05, .07, .10), "cast")
                    k.cyl((x, y1 - l - .22, z), (x, y1 - l - .31, z), .045, "steel", 14)
                self.valves.append((x, y1 - l - .31, z))
        # Each bottle drops into its header, the headers run aft under the arms to the engines
        for s in (1, -1):
            for i, (x, y, z) in enumerate(v for v in self.valves if v[0] * s > 0):
                h = 1 if i == 1 else 0
                hx = s * (1.92 + .20 * h)
                self.run([(x, y, z), (x, y - .10, z), (x, y - .10, 5.16), (s * .92, y - .10, 5.16), (s * 1.34, y - .10, 5.16), (hx, y - .10, 4.72 + .0), (hx, y - .40, 4.72)], .032, "copper" if h else "steel", bend=.08, clamps=False)
                self.flange((s * 1.33, y - .10, 5.16), X * s, .032)
            for h, (r, m, y0) in enumerate(((.058, "steel", 2.60), (.050, "copper", -.80))):
                hx = s * (1.92 + .20 * h)
                self.run([(hx, y0, 4.72), (hx, -5.05 - .10 * h, 4.72), (s * (2.60 + .1 * h), -5.55, 4.62 + .10 * h), (s * 3.10, -5.80, 4.66 + .10 * h), (s * 3.42, -6.02, 4.72 + .1 * h)], r, m, bend=.30, base=-Z, every=1.0)
                with k.on(group="Pipes", tier=1, r=.004):
                    k.cyl((hx, y0 + .06, 4.72), (hx, y0 - .02, 4.72), r * 1.25, "cast", 16)
                self.flange((hx, -4.30, 4.72), Y, r)
            with k.on(group="Pipes", tier=1, r=.004):
                for y in (3.35, 2.20, .35, -.75, -2.40, -3.70):
                    k.box((s * 2.02, y, 4.632), (.44, .06, .060), "slate2"); k.span(s * 1.99, s * 2.05, y - .05, y + .05, 4.450, 4.61, "slate2")
                k.box((s * 1.92, -3.35, 4.725), (.16, .22, .18), "orange"); k.cyl((s * 1.92, -3.35, 4.80), (s * 1.92, -3.35, 4.88), .02, "steel", 10)
                k.torus((s * 1.92, -3.35, 4.875), Z, .070, .011, "orange", 20, 8); k.box((s * 1.92, -3.35, 4.875), (.14, .016, .010), "orange"); k.box((s * 1.92, -3.35, 4.875), (.016, .14, .010), "orange")

    def reactor(self):
        k, z = self.k, 5.62
        with k.on(group="Reactor", tier=2, r=.008):
            k.lathe((0, -8.62, z), -Y, [(0, 0), (.70, 0), (.74, .05), (.74, .38), (.66, .44), (0, .44)], "graphite", 40)      # shadow shield toward the crew
            k.lathe((0, -9.20, z), -Y, [(0, -.12), (.30, -.10), (.50, 0), (.59, .15), (.59, 2.62), (.50, 2.80), (.30, 2.92), (.30, 3.05), (0, 3.05)], "bone", 48)
        with k.on(group="Reactor", tier=1, r=.005):
            for y in (-9.42, -10.02, -10.62, -11.22, -11.72):
                k.ring((0, y, z), Y, .64, .585, .075, "steel", 48)
            for j in range(12):
                q = j * tau / 12 + .13
                k.cyl((.625 * cos(q), -9.26, z + .625 * sin(q)), (.625 * cos(q), -11.86, z + .625 * sin(q)), .020, "copper", 10)
            k.torus((0, -9.26, z), Y, .625, .032, "copper", 48, 10); k.torus((0, -11.86, z), Y, .625, .032, "copper", 48, 10)
            for y in (-8.75, -9.72, -11.45):
                for s in (1, -1):
                    k.beam((s * .43, y, z - .33), (s * 1.03, y, 4.99), .06, .09, "graphite", Y)
        for s in (1, -1):                        # hot legs to both engines, cold legs back over the top
            self.run([(s * .52, -12.06, z - .22), (s * .52, -12.55, z - .22), (s * 1.34, -12.55, z - .22), (s * 2.2, -12.40, z - .28), (s * 3.05, -11.90, z - .30), (s * 3.42, -11.55, z - .32), (s * 3.95, -11.28, z - .34)], .070, "steel", bend=.22, clamps=False)
            self.run([(s * .30, -12.06, z + .24), (s * .30, -12.72, z + .24), (s * 1.34, -12.72, z + .24), (s * 2.2, -12.58, z + .16), (s * 3.10, -12.05, z + .12), (s * 3.42, -11.72, z + .10), (s * 3.95, -11.46, z + .06)], .055, "copper", bend=.20, clamps=False)
            self.flange((s * 1.75, -12.475, z - .25), (s * .86, .15, -.06), .070); self.flange((s * 1.72, -12.655, z + .205), (s * .86, .14, -.08), .055)
        # Aft face. The one door a hauler crew never opens themselves.
        y = SPINE["nodes"][0] - .09
        with k.on(group="Reactor", tier=2, r=.008):
            k.box((0, y, 5.65), (1.98, .05, 1.20), "armour2")
            for s in (1, -1):                      # four brackets from the end posts of the spine
                for q in (5.20, 6.08): k.span(s * .90, s * 1.10, y + .015, y + .13, q - .05, q + .05, "chassis"); k.cyl((0, y - .02, 5.65), (0, y - .11, 5.65), .47, "cast", 40)
        with k.on(group="Reactor", tier=1, r=.006):
            k.cyl((0, y - .10, 5.65), (0, y - .145, 5.65), .40, "orange", 40)
            k.cyl((0, y - .14, 5.65), (0, y - .148, 5.65), .062, "ink", 24)
            f = y - .1465
            for j in range(3):
                a0 = pi / 2 + j * tau / 3
                p = [(.10, a0 - .52 + 1.04 * i / 8) for i in range(9)] + [(.28, a0 + .52 - 1.04 * i / 8) for i in range(9)]
                k.poly([V((r * cos(q), f, 5.65 + r * sin(q))) for r, q in (p[::-1])], "ink", .001)
            k.box((0, y + .02, 4.94), (1.9, .06, .10), "chassis")
        k.bolts([(.90 * a, y - .025, 5.65 + .52 * b) for a in (-1, -.5, .5, 1) for b in (-1, 1)] + [(a, y - .025, 5.65 + b) for a in (-.90, .90) for b in (-.18, .18)], -Y, .017)
        k.bolts([(.435 * cos(j * tau / 16), y - .11, 5.65 + .435 * sin(j * tau / 16)) for j in range(16)], -Y, .016)
        with k.on(group="Marks", tier=1):
            k.text("CORE", (-.68, y - .025, 6.02), X, Z, .10, "ink", .002); k.text("30 M", (.70, y - .025, 6.02), X, Z, .10, "ink", .002)      # up in the corners, where the lid hides them from nobody
        for s in (1, -1):
            self.lamp("marker", (s * 1.15, SPINE["nodes"][0] - .0003, 6.40), (s * 1.15, -30, 6.40), .034, "red", .2, 160, "Stern marker", bezel=False)
        self.lamp("beacon", (0, -13.30, 6.530), (0, -13.30, 9), .045, "red", 1, 180, "Stern beacon")

    def radiators(self):
        k = self.k
        n = 6
        for i in range(n):
            y1 = 6.55 - i * 2.05; y0 = y1 - 1.94
            with k.on(group="Radiators", tier=3, r=.006):
                k.span(-1.33, 1.33, y0, y1, 6.625, 6.665, "slate2", .006)
            with k.on(group="Radiators", tier=2, r=0):
                m = (26, 14, 7, 0)[k.lod]
                for j in range(m):
                    x = -1.26 + j * 2.52 / max(1, m - 1)
                    k.span(x - .006, x + .006, y0 + .07, y1 - .07, 6.665, 6.755, "graphite", 0)
            with k.on(group="Radiators", tier=1, r=.004):
                for s in (1, -1):
                    k.cyl((s * 1.355, y0 + .02, 6.70), (s * 1.355, y1 - .02, 6.70), .035, "steel", 14)
                    with k.on(tier=2): k.box((s * 1.15, y1 - .22, 6.58), (.12, .10, .10), "cast"); k.box((s * 1.15, y0 + .22, 6.58), (.12, .10, .10), "cast")
                    if i < n - 1:
                        k.tube([(s * 1.355, y0 + .03, 6.70), (s * 1.39, y0 - .055, 6.70), (s * 1.355, y0 - .14, 6.70)], .020, "cable", 8, 4)
                for y in (y0 + .02, y1 - .02):
                    k.span(-1.32, 1.32, y - .014, y + .014, 6.66, 6.745, "slate2")

    def walk(self):
        """Service walk down the port edge, cable tray down the starboard one."""
        k = self.k
        ys = [6.40 - 1.80 * i for i in range(7)]
        with k.on(group="Service walk", tier=2, r=.005):
            for a, b in zip(ys, ys[1:]):
                k.span(-1.985, -1.525, b + .010, a - .010, 6.50, 6.532, "tread")
        with k.on(group="Service walk", tier=2, r=.004):
            for y in ys:
                k.beam((-1.27, y, 6.467), (-2.02, y, 6.467), .06, .07, "chassis"); k.beam((-1.30, y, 6.12), (-1.90, y, 6.43), .035, .05, "chassis", Y)
            k.span(-2.005, -1.990, ys[-1], ys[0], 6.50, 6.60, "chassis")
        with k.on(group="Service walk", tier=2):       # the rail stays to the far level: it is half the outline up there
            t = 1 if k.lod < 2 else 1.5
            for y in ys:
                k.cyl((-2.005, y, 6.46), (-2.005, y, 7.46), .019 * t, "chassis", 10)
            for z, r in ((7.03, .014), (7.46, .019)):
                k.tube([(-2.005, ys[0], z), (-2.005, ys[-1], z)], r * t, "chassis", 10)
        with k.on(group="Service walk", tier=1):
            k.tube([(-2.005, ys[0], 7.03), (-2.005, ys[0] + .02, 7.03), (-1.52, ys[0] + .02, 7.03)], .014, "chassis", 10, bend=.02); k.tube([(-2.005, ys[-1], 7.46), (-1.52, ys[-1], 7.46), (-1.52, ys[-1], 6.46)], .019, "chassis", 10, bend=.10)
        k.wear("touch", (-2.0, ys[0], 7.46), (-2.0, ys[-1], 7.46), .06, .8); k.wear("touch", (-1.75, ys[0], 6.53), (-1.75, ys[-1], 6.53), .24, .75)
        k.bolts([(-1.98 + .44 * q, a - e, 6.532) for a in ys[:-1] for e in (.06, 1.74) for q in (.06, .94)], Z, .010)
        # Ladder from the hold roof to the walk, reached from the door hoop
        for x in (-2.44, -2.04):
            with k.on(group="Service walk", tier=1, r=.003):
                k.tube([(x, 7.42, 4.30), (x, 7.42, 6.90), (x, 7.20, 7.12)], .018, "chassis", 10, bend=.10)
        for z in [4.55 + .30 * i for i in range(8)]:
            with k.on(group="Service walk", tier=1):
                k.cyl((-2.44, 7.42, z), (-2.04, 7.42, z), .013, "steel", 8)
            k.wear("touch", (-2.38, 7.42, z), (-2.10, 7.42, z), .06, 1)
        with k.on(group="Service walk", tier=1, r=.004):
            k.span(-2.46, -1.50, 6.41, 7.36, 6.50, 6.532, "tread"); k.beam((-1.27, 6.95, 6.467), (-2.44, 6.95, 6.467), .06, .07, "chassis")
            k.cyl((-2.44, 7.42, 5.60), (-2.44, 7.76, 5.60), .014, "chassis", 8); k.cyl((-2.04, 7.42, 5.60), (-2.04, 7.76, 5.60), .014, "chassis", 8)
            k.cyl((-2.44, 6.43, 6.53), (-2.44, 6.43, 7.46), .019, "chassis", 10); k.tube([(-2.44, 7.16, 7.46), (-2.44, 6.43, 7.46), (-2.005, 6.40, 7.46)], .019, "chassis", 10, bend=.08)
        # Tray: rungs, side rails, and the looms that lie in it, tied down every other rung
        x0, x1, z = 1.50, 1.92, 6.28
        with k.on(group="Cable tray", tier=2, r=.003):
            for x in (x0, x1):
                k.span(x - .010, x + .010, -8.10, 7.50, z, z + .11, "steel")
        with k.on(group="Cable tray", tier=1, r=.002):
            for i in range(52):
                k.span(x0, x1, 7.40 - .30 * i - .015, 7.40 - .30 * i + .015, z + .005, z + .022, "steel")
        with k.on(group="Cable tray", tier=2, r=.004):
            for y in SPINE["nodes"][3:-1]:
                k.beam((1.27, y, z - .023), (x1 + .02, y, z - .023), .05, .05, "chassis")
        r = random.Random(11)
        with k.on(group="Cable tray", tier=1):
            for i in range(9):
                x = x0 + .035 + .044 * i; w = r.choice((.012, .016, .020))
                pts = [(x + r.uniform(-.008, .008), 7.50 - 1.55 * j, z + .022 + w + r.uniform(0, .003)) for j in range(11)]
                k.tube(pts, w, ("cable", "cable", "orange", "cable", "copper", "cable", "teal", "cable", "cable")[i], 7, 3)
        # Power and signal for each winch leave the tray at the fore arm and lie on its top flange
        for cx, cy, s in STATIONS:
            y = cy + 1.70
            zt = lambda x: ARM["high"][0] + (ARM["high"][1] - ARM["high"][0]) * (x - ARM["root"]) / (ARM["tip"] - ARM["root"]) + .040
            for i, (w, m) in enumerate(((.016, "cable"), (.012, "orange"))):
                q = y - .05 - .035 * i; a = [(1.86, q, 6.36), (2.02, q, 6.37), (2.16, q, zt(2.16))] if s > 0 else [(1.40, q, zt(1.40)), (2.16, q, zt(2.16))]
                p = a + [(4.72, q, zt(4.72)), (4.86 - .03 * i, q - .10, 5.50), (4.86 - .03 * i, cy + .30, 5.50), (4.84 - .03 * i, cy + .16, 5.47)]
                self.run([(s * u, v, z) for u, v, z in p], w, m, bend=.08, base=-Z, every=.8)
        # Looms over the hold roof, from the lock to the engines
        for s in (1, -1):
            for i, m in enumerate(("cable", "orange", "cable", "copper")):
                r = .018 + .004 * (i % 2); z = 4.489 + r; self.run([(s * (.30 + .11 * i), 7.30, z), (s * (.30 + .11 * i), -7.6, z), (s * (.42 + .11 * i), -8.3, z)], r, m, base=-Z, every=1.1643, bend=.2)      # they lie on the ribs of the roof

    def stowage(self):
        """What a working ship hangs outside, only where no pod ever swings."""
        k = self.k
        for s in (1, -1):
            x = s * 2.53
            for y1, y2, m in ((-6.40, -5.80, "teal"),):
                self.locker(s * 2.4955, x + s * .40, y1 - .28, y2 + .02, 2.24, 2.94, s, m)
            for i in range(5):
                yy = -8.10 + .28 * i
                with k.on(group="Stowage", tier=1):
                    k.cyl((s * 2.49, yy, 3.42), (x + s * .15, yy, 3.45), .012, "steel", 8)
                    w = i % 2
                    q = .013 if w else .020; t = 3.449 + q; k.tube([(x + s * .085, yy, t), (x + s * .090, yy - .055, 3.41), (x + s * .095, yy - .085, 3.0), (x + s * .095, yy, 2.50 + .06 * (i % 3)), (x + s * .095, yy + .085, 3.0), (x + s * .090, yy + .055, 3.41), (x + s * .085, yy, t)], q, "steel" if w else "strap", 7, 5)
            with k.on(group="Stowage", tier=1, r=.005):
                y = .333                              # hose reel in the middle of its bay, the end led down to a coupling
                k.lathe((s * 2.49, y, 2.95), X * s, [(0, 0), (.07, 0), (.07, .06), (.27, .062), (.27, .085), (.148, .095), (.148, .185), (.27, .195), (.27, .22), (0, .22)], "graphite", 28)
                for i in range(3 if k.lod == 0 else 1):
                    k.torus((s * (2.600 + .030 * i), y, 2.95), X, .167 + .03 * (i % 2), .018 if k.lod == 0 else .045, "rubber", 28, 8)
                k.tube([(s * 2.63, y + .19, 2.92), (s * 2.63, y + .21, 2.5), (s * 2.615, y + .14, 2.17), (s * 2.60, y + .02, 1.98), (s * 2.545, y - .04, 1.86)], .016, "rubber", 8, 5)
                k.lathe((s * 2.498, y - .06, 1.84), X * s, [(0, 0), (.07, 0), (.07, .012), (.040, .016), (.040, .060), (0, .062)], "steel", 20)
            k.wear("touch", (s * 2.6, .30, 1.86), None, .16, .9)
            with k.on(group="Marks", tier=1):
                for y, a in ((3.825, "1" if s > 0 else "2"), (-1.997, "3" if s > 0 else "4")):
                    with k.on(tier=2): k.text(a, (s * (2.520 if k.lod < 2 else 2.500), y, 2.72), Y * s, Z, 1.05, "mark", .002 if k.lod < 2 else .012, weight=.15)
                    k.text("HANGING LOAD\nKEEP CLEAR", (s * 2.508, y, 3.92), Y * s, Z, .075, "mark", .002)
