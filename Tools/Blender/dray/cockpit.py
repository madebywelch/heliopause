"""The cab: one seat between two low consoles, four screens under the windows, and nothing between the boots and the ground."""
from cabinwork import *

ZR = [z for _, z in RING]
NOSE = lambda i, s: V((s * FACE[i][0], FACE[i][1], ZR[i]))                  # the corners of the shell, as hull.py builds them
CORNER = lambda i, s: V((s * RING[i][0], FACE[i][2], ZR[i]))
REAR = lambda i, s: V((s * RING[i][0], CAB_Y, ZR[i]))
PANES = dict(chin=(.045, .955, .060, .945), front=(.050, .950, .060, .945), low=(.10, .90, .10, .925), quarter=(.075, .925, .065, .945), side=(.075, .60, .10, .925))


class CabRoom(Cabinwork):
    def cab_inside(self):
        with self.inside("Cab inside", "Cab and cell", "Cab"):
            self.cab_shell(); self.pilot_seat(); self.consoles(); self.binnacles(); self.cab_aft()

    # ---------------------------------------------------------------- shell
    def cab_shell(self):
        k, z = self.k, CAB
        faces = [[NOSE(0, -1), NOSE(0, 1), NOSE(1, 1), NOSE(1, -1)], [NOSE(1, -1), NOSE(1, 1), NOSE(2, 1), NOSE(2, -1)], [NOSE(2, -1), NOSE(2, 1), NOSE(3, 1), NOSE(3, -1)]]
        wins = [PANES["chin"], PANES["front"], None]
        for s in (1, -1):
            faces += [[NOSE(0, s), CORNER(0, s), CORNER(1, s), NOSE(1, s)], [NOSE(1, s), CORNER(1, s), CORNER(2, s), NOSE(2, s)], [NOSE(2, s), CORNER(2, s), CORNER(3, s), NOSE(3, s)],
                      [CORNER(0, s), REAR(0, s), REAR(1, s), CORNER(1, s)], [CORNER(1, s), REAR(1, s), REAR(2, s), CORNER(2, s)]]
            wins += [PANES["low"], PANES["quarter"], None, None, PANES["side"]]
        # Dull dark lining round every pane, so no lamp or sleeve shows in the glass
        self.planes = []
        for q, w in zip(faces, wins): self.lining(q, w, draw=w is not None or max(p.z for p in q) < 4.0)      # the brow is behind the headlining
        inn = lambda p: self.inset(p)
        with k.on(tier=2, r=.008):
            for s in (1, -1):
                for a, b, w in ((NOSE(1, s), NOSE(2, s), .085), (CORNER(1, s), CORNER(2, s), .095), (NOSE(0, s), NOSE(1, s), .136), (CORNER(0, s), CORNER(1, s), .080), (NOSE(1, s), CORNER(1, s), .070), (CORNER(1, s), REAR(1, s), .075), (NOSE(2, s), CORNER(2, s), .070), (CORNER(2, s), REAR(2, s), .070)):
                    a, b = inn(a), inn(b); m = (a + b) / 2; k.beam(a, b, w, .036, "trim", m - V((0, 13.6, 3.8)))
                    self.capping(a, b, w, m)
            for i, w in ((1, .070), (2, .075)): a, b = inn(NOSE(i, -1)), inn(NOSE(i, 1)); k.beam(a, b, w, .036, "trim", (a + b) / 2 - V((0, 13.6, 3.8))); self.capping(a, b, w, (a + b) / 2)
        # No plate of the outer skin shows in a room: the brow above the panes gets the same lining, down the sides as well
        keep = list(self.planes)
        up = lambda F, s: lerp(F(2, s), F(3, s), .45)                               # it ends just over the headlining
        for q in [[NOSE(2, -1), NOSE(2, 1), up(NOSE, 1), up(NOSE, -1)]] + [f for s in (1, -1) for f in ([NOSE(2, s), CORNER(2, s), up(CORNER, s), up(NOSE, s)], [CORNER(2, s), REAR(2, s), up(REAR, s), up(CORNER, s)])]: self.lining(q, None, e=.004)
        with k.on(tier=2, r=.002): k.prism([(-1.13, 14.986), (1.13, 14.986), (.815, 15.262), (-.815, 15.262)], "z", 2.204, 2.212, "trim")        # pan over the belly plate, under the pane at his feet
        P = [(1.385, 14.675), (.865, 15.243), (-.865, 15.243), (-1.385, 14.675)]
        with k.on(tier=2, r=0): k.loft([[V((*miter(P, i, d), h)) for d, h in ((.048, 2.203), (.054, 2.203), (.054, 2.292), (-.004, 2.306), (-.010, 2.300), (.048, 2.286))] for i in range(4)], "trim")      # its edge, up to the lining below the panes
        for q in [[NOSE(0, -1), NOSE(0, 1), NOSE(1, 1), NOSE(1, -1)]] + [[NOSE(0, s), CORNER(0, s), CORNER(1, s), NOSE(1, s)] for s in (1, -1)]: self.lining([q[0], q[1], lerp(q[1], q[2], .055), lerp(q[0], q[3], .055)], None, e=.004)
        self.planes = keep
        self.planes = keep
        self.ring_casing(); self.ring_seal()
        # Floor with an edge of steel, and the drop to the nose pan in front of it
        with k.on(tier=2, r=.003): k.span(-1.455, 1.455, 12.935, 14.975, z - .018, z, "lino"); k.span(-1.44, 1.44, 12.95, 14.96, z - .10, z - .02, "trim")
        with k.on(tier=2, r=.004): q = [(1.45, z - .005), (1.45, 2.50), (1.36, 2.40), (1.25, 2.30), (1.11, 2.205)]; k.prism(q + [(-x, h) for x, h in reversed(q)], "y", 14.975, 14.987, "trim")       # out to the plates of the nose on both sides
        with k.on(tier=1, r=.002): k.span(-1.42, 1.42, 14.945, 14.995, z - .004, z + .004, "csteel")
        k.wear("touch", (0, 12.95, z), (0, 13.7, z), .30, .8); k.wear("touch", (-.2, 14.7, z), (.2, 14.7, z), .20, 1)
        # Headlining, sewn in fields
        P = [(-1.44, 12.93), (1.44, 12.93), (1.44, 14.82), (.72, 15.66), (-.72, 15.66), (-1.44, 14.82)]
        with k.on(tier=2, r=.004): k.prism(P, "z", CREW_CEIL, CREW_CEIL + .014, "quilt")
        lining = At(k, (0, 0, CREW_CEIL), Y, X)
        with k.on(tier=1):
            for a1, a2 in ((12.972, 13.542), (13.558, 14.142), (14.158, 14.792)):
                for b1, b2 in ((-1.410, -.728), (-.712, -.008), (.008, .712), (.728, 1.410)): lining.soft(a1, a2, b1, b2, -.008, .010, "quilt", .010, .003)
        with k.on(tier=0, r=.0015):
            for x in (-.72, 0, .72): k.span(x - .004, x + .004, 12.96, 14.80, CREW_CEIL - .003, CREW_CEIL, "trim")
            for y in (13.55, 14.15, 14.80): k.span(-1.42, 1.42, y - .004, y + .004, CREW_CEIL - .003, CREW_CEIL, "trim")
        # The ring between cell and cab stands higher than both ceilings. A flat panel closes it, and a bead lies where the linings meet its sides
        with k.on(tier=2, r=.004): k.span(-1.19, 1.19, 12.708, 12.962, CREW_CEIL - .012, CREW_CEIL + .110, "trim")
        with k.on(tier=1, r=0):
            rim = [(x - .004, q) for x, q in CABIN]; k.tube([(-x, 12.946, q) for x, q in rim] + [(x, 12.946, q) for x, q in rim[::-1]], .014, "crubber", 8, 1, cap=False)
        # Solid wall behind the side panes
        for s in (1, -1):
            for i in (0, 1):
                (a, p), (b, q) = CABIN[i], CABIN[i + 1]; at = At(k, (s * a, 13.70 if s > 0 else 12.95, p), -Y * s, V((s * (b - a), 0, q - p))); h = hypot(b - a, q - p)
                with k.on(tier=2, r=.003): at.box(.003, .747, .003, h - .003, -.012, 0, "cream")
            with k.on(tier=2, r=.003): k.beam((s * 1.468, 13.70, z), (s * 1.468, 15.0, z), .02, .02, "trim")
        up = At(k, (0, 0, CREW_CEIL), Y, X)
        for s, n in ((1, "starboard"), (-1, "port")): self.strip(up, 13.10, 13.62, s * .95 - .04, s * .95 + .04, f"Cab {n}", "cab", "cabinlamp", "trim", .6, .018)
        for s, n in ((1, "starboard"), (-1, "port")): self.rail(At(k, (s * 1.36, 0, CREW_CEIL), Y, X), [(13.95, 0, 0), (13.95, 0, .08), (14.55, 0, .08), (14.55, 0, 0)], .012, "csteel")

    def capping(self, a, b, w, m):
        """Screwed capping down the middle of a window post, narrower than the post so that no pane loses anything."""
        k = self.k; d = (b - a).normalized(); n = V((0, 13.6, 3.8)) - m; n = (n - d * n.dot(d)).normalized(); a, b = a + d * .075, b - d * .075; j = max(2, round((b - a).length / .22))
        with k.on(tier=0, r=.003): k.beam(a + n * .020, b + n * .020, w * .50, .012, "trim", n)
        k.bolts([lerp(a, b, (i + .5) / j) + n * .026 for i in range(j)], n, .0055, "csteel")

    def ring_casing(self):
        """The frame between cell and cab is part of the hull. In the room it wears a casing: a flat inner face and a flange to the lining on either side."""
        k = self.k; z1 = CREW_CEIL - .006; at = lambda P, z: next(a + (b - a) * (z - p) / (q - p) for (a, p), (b, q) in zip(P, P[1:]) if z <= q + 1e-6)
        ring = [(1.140, 2.490), (1.400, 3.100), (1.320, 4.620), (1.060, 4.900)]; hs = (CAB - .010, 3.100, 3.130, 4.580, 4.620, 4.700, z1); wall = [(LINER[0][0], 2.60)] + LINER; cab = [(CABIN[0][0], 2.60)] + CABIN
        inner = [(at(ring, z) - .012, z) for z in hs]
        for s in (1, -1):
            for y1, y2, outer in ((12.7015, 12.7180, [(at(wall, z) + .015, z) for z in hs]), (12.9415, 12.9560, [(at(cab, z) + .012, z) for z in hs]), (12.7100, 12.9500, [(x + .015, z) for x, z in inner])):
                with k.on(tier=2, r=.003): k.prism([(s * x, z) for x, z in inner + outer[::-1]], "y", y1, y2, "trim")

    def ring_seal(self):
        """Rubber in the joint between the ring frame and the lining of the cab, down both sides. It reaches behind both, so the joint stays dark."""
        for s in (1, -1):
            for (a, p), (b, q) in zip(CABIN, CABIN[1:]):
                d = V((s * (b - a), 0, q - p)).normalized(); n = V((s * d.z, 0, -s * d.x)); n = n if n.x * s > 0 else -n
                with self.k.on(tier=2, r=.004): self.k.beam(V((s * a, 12.950, p)) + n * .022 - d * .012, V((s * b, 12.950, q)) + n * .022 + d * .012, .052, .036, "crubber", Y)

    def lining(self, quad, win, t=.104, e=.055, draw=True):
        """The same slab mathematics as the shell's facet, one skin further in."""
        k, q = self.k, [V(p) for p in quad]; n = normal(q)
        if (sum(q, V()) / 4 - V((0, 12.2, 3.65))).dot(n) < 0:
            q, n = [q[1], q[0], q[3], q[2]], -n
            if win: win = (1 - win[1], 1 - win[0], win[2], win[3])
        self.planes.append((n, n.dot(q[0]) - t - .010, [tuple(p) for p in q]))
        if not draw: return
        c = sum(q, V()) / 4; q = [c + (p - c) * (1 - .009 / max(.2, (p - c).length)) for p in q]
        at = lambda u, v: lerp(lerp(q[0], q[1], u), lerp(q[3], q[2], u), v)
        w, h = (at(1, .5) - at(0, .5)).length, (at(.5, 1) - at(.5, 0)).length
        g = lambda u, v: at(u, v) - n * t
        # The horizontal glazing beads lap only 37 mm onto each sheet. Return
        # the reveal under the bead, even along the rake below the side panes.
        eu, ev = e / w, min(e, .024) / h
        if not win:
            with k.on(tier=2, r=.004): k.loft([[g(eu, ev), g(1 - eu, ev), g(1 - eu, 1 - ev), g(eu, 1 - ev)], [g(*p) - n * .008 for p in ((eu, ev), (1 - eu, ev), (1 - eu, 1 - ev), (eu, 1 - ev))]], "trim")
            return
        u0, u1, v0, v1 = win; w2, h2 = (at(u1, .5) - at(u0, .5)).length, (at(.5, v1) - at(.5, v0)).length; cu, cv = .11 / w2 * (u1 - u0), .11 / h2 * (v1 - v0)
        ring = [(u0 + cu, v0), (u1 - cu, v0), (u1, v0 + cv), (u1, v1 - cv), (u1 - cu, v1), (u0 + cu, v1), (u0, v1 - cv), (u0, v0 + cv)]
        a, b = min(eu, u0 - .012), min(ev, v0 - .012); a2, b2 = min(eu, 1 - u1 - .012), min(ev, 1 - v1 - .012); a, b, a2, b2 = [max(.004, x) for x in (a, b, a2, b2)]
        outer = [(a + cu * .2, b), (1 - a2 - cu * .2, b), (1 - a2, b + cv * .2), (1 - a2, 1 - b2 - cv * .2), (1 - a2 - cu * .2, 1 - b2), (a + cu * .2, 1 - b2), (a, 1 - b2 - cv * .2), (a, b + cv * .2)]
        with k.on(tier=2, r=0): k.loft([[g(*p) for p in outer], [g(*p) - n * .008 for p in outer], [g(*p) - n * .008 for p in ring], [g(*p) for p in ring]], "trim", False, True)
        c = sum((g(*p) for p in ring), V()) / 8; o = lambda p, e, d: at(*p) - n * d + (c - g(*p)).normalized() * e
        with k.on(tier=2, r=0): k.loft([[o(p, e, d) for p in ring] for e, d in ((-.003, .066), (.006, .066), (.006, t + .008), (-.003, t + .008))], "trim", False, True); k.loft([[o(p, e, d) for p in ring] for e, d in ((.0185, .036), (.0215, .036), (.0215, .068), (.003, .068), (.003, .064), (.0185, .064))], "crubber", False, True)       # a sleeve from the seal of the pane to the lining, over the cut edge of the armour
        with k.on(tier=1, r=.002):                                              # soft seal that rounds the edge of the reveal
            pts = [g(*p) - n * .006 for p in ring]; pts = [p + (c - p).normalized() * -.004 for p in pts]; k.tube(pts + [pts[0], pts[1]], .0100, "crubber", 7, 1, cap=False)

    def inset(self, p):
        """Where the inner faces of the plates round a corner meet."""
        A, b = [], []
        for n, d, pts in self.planes:
            if any((V(q) - V(p)).length < 1e-4 for q in pts): A.append(tuple(n)); b.append(d - n.dot(V(p)))
        x = np.linalg.lstsq(np.array(A), np.array(b), rcond=None)[0]
        return V(p) + V(x)

    # ---------------------------------------------------------------- seat
    def pilot_seat(self):
        k, z = self.k, CAB; x, y = SEAT
        with k.on(tier=1, r=.003):
            for s in (-1, 1): k.span(x + s * .20 - .022, x + s * .20 + .022, y - .52, y + .40, z, z + .022, "csteel"); k.span(x + s * .20 - .006, x + s * .20 + .006, y - .50, y + .38, z + .022, z + .024, "cvoid", 0)
        S = self.part("Pilot seat", (x, y, z + .03), "slide", -Y, 0, .30, (x - .27, y + .20, z + .30), "Slide the seat", "seat")
        with k.on(body=S, tier=2, r=.006):
            for s in (-1, 1): k.span(x + s * .20 - .032, x + s * .20 + .032, y - .22, y + .24, z + .024, z + .052, "trim")
            k.span(x - .22, x + .22, y - .16, y + .18, z + .052, z + .072, "trim"); k.lathe((x, y, z + .072), Z, [(0, 0), (.085, 0), (.075, .02), (.055, .05), (.055, .22), (.085, .26), (0, .26)], "trim", 24)
        with k.on(body=S, tier=1):
            for i in range(5): k.torus((x, y, z + .115 + .036 * i), Z, .066, .015, "crubber", 26, 8)              # bellows over the damper
        with k.on(body=S, tier=2, r=.008): k.prism([(y - .27, z + .33), (y + .27, z + .33), (y + .33, z + .40), (y + .33, z + .425), (y - .27, z + .425)], "x", x - .265, x + .265, "panel")
        with k.on(body=S):
            c = At(k, (x, y, z), X, Y)                                            # n up
            for a1, a2 in ((-.165, 0), (0, .165)): c.soft(a1, a2, -.22, .30, .425, .505, "hide", .032, .006)
            for s in (-1, 1): c.soft(s * .165, s * .265, -.22, .30, .425, .535, "hide", .040)
            B = At(k, (x, y - .235, z + .44), -X).turned(0, 0, 0, "u", 9 * -1)                                      # n faces forward, leans back nine degrees
            with k.on(tier=2, r=.010): B.slab([(-.26, .02), (.26, .02), (.27, .58), (.17, .76), (-.17, .76), (-.27, .58)], -.075, -.030, "trim")
            with k.on(tier=1, r=.006):                                       # the back is a shell with two pressed covers over its frame
                B.slab([(-.205, .065), (.205, .065), (.210, .325), (-.210, .325)], -.087, -.073, "trim"); B.slab([(-.210, .340), (.210, .340), (.214, .560), (.132, .708), (-.132, .708), (-.214, .560)], -.087, -.073, "trim")
                for s in (-1, 1): B.slab([(s * .222, .075), (s * .240, .075), (s * .246, .565), (s * .228, .565)][::s], -.083, -.073, "csteel")
            for i in range(4): B.soft(-.165, .165, .05 + .165 * i, .05 + .165 * (i + 1), -.030, .045, "hide", .030, .005)
            for s in (-1, 1): B.soft(s * .165, s * .262, .05, .60, -.030, .080, "hide", .040)
            B.soft(-.135, .135, .775, .955, -.045, .040, "hide", .040)
            with k.on(tier=1, r=.002):
                for s in (-1, 1): B.cyl((s * .06, .70, -.045), (s * .06, .82, -.030), .007, "csteel", 10)
            # Harness, thrown over the back and across the pan
            with k.on(tier=1):
                for s in (-1, 1):
                    k.sheet(lambda u, v, s=s: B(s * (.095 - .035 * v) + (u - .5) * .046, .715 - .60 * v, .052 + .012 * sin(pi * v)), 1, 12, "belt", .003)
                    k.sheet(lambda u, v, s=s: c(s * (.262 - .20 * v), -.12 + .10 * v + (u - .5) * .046, .548 - .016 * v - .010 * sin(pi * v)), 1, 8, "belt", .003)
                    k.sheet(lambda u, v, s=s: B(s * .095 + (u - .5) * .046, .715 + .045 * sin(v * pi), .052 - .135 * v), 1, 8, "belt", .003)
            with k.on(tier=0, r=.004): c.box(-.068, .068, -.055, .025, .506, .542, "csteel"); c.lathe((0, -.015, .542), (0, 0, 1), [(0, 0), (.024, 0), (.022, .008), (0, .008)], "chand", 20)
            for s in (-1, 1):
                with k.on(tier=0, r=.002): B.box(s * .095 - .030, s * .095 + .030, .30, .335, .058, .066, "csteel")
            with k.on(tier=1, r=.003): k.tube([(x - .24, y + .26, z + .345), (x - .24, y + .30, z + .30), (x - .24, y + .36, z + .29), (x - .10, y + .36, z + .29)], .008, "csteel", 8, bend=.02)
            k.wear("touch", c(0, .25, .5), None, .22, .6); k.wear("touch", B(0, .4, .04), None, .25, .5)
        for s, n in ((1, "starboard"), (-1, "port")):
            A = self.part(f"Armrest {n}", (x + s * .345, y - .30, z + .655), "hinge", X, 0, 80, (x + s * .345, y + .14, z + .70), "Armrest", "armrest", parent=S)
            with k.on(body=S, tier=1, r=.004): k.beam((x + s * .275, y - .27, z + .40), (x + s * .345, y - .32, z + .64), .045, .03, "trim", Y); k.cyl((x + s * .27, y - .30, z + .655), (x + s * .37, y - .30, z + .655), .018, "csteel", 16)
            with k.on(body=A, tier=1, r=.004): k.span(x + s * .345 - .030, x + s * .345 + .030, y - .285, y + .20, z + .635, z + .655, "trim"); k.soft((x + s * .345, y - .03, z + .678), (.082, .44, .048), "hide", .022)
            # Sticks stand on their own bracket ahead of the pad, so an arm folds without moving a control
            with k.on(body=S, tier=1, r=.004):
                k.beam((x + s * .27, y + .20, z + .375), (x + s * .345, y + .375, z + .56), .050, .028, "trim", X); k.box((x + s * .345, y + .405, z + .600), (.088, .125, .075), "panel", None, .010)
                k.lathe((x + s * .345, y + .41, z + .637), Z, [(.018, 0), (.036, 0), (.030, .012), (.022, .030), (.018, .030)], "crubber", 22)
            nm = "Stick" if s > 0 else "Throttle"
            G = self.part(nm, (x + s * .345, y + .41, z + .640), "ball", X, -14, 14, (x + s * .345, y + .415, z + .735), "Attitude" if s > 0 else "Lift and side thrust", "stick", parent=S)
            with k.on(body=G, tier=1, r=.002):
                p = At(k, (x + s * .345, y + .41, z + .640), X, Y).turned(0, 0, 0, "u", -8); p.cyl((0, 0, 0), (0, 0, .055), .0085, "csteel", 12)
                p.lathe((0, 0, .046), (0, 0, 1), [(0, 0), (.021, .002), (.023, .012), (.0185, .030), (.0195, .075), (.0225, .110), (.0205, .128), (.010, .134), (0, .134)], "crubber", 22); p.box(-.010, .010, -.006, .014, .176, .186, "chand", .003); p.box(-.006, .006, .017, .025, .135, .160, "chand", .002)
        self.places["hands"] = dict(stick="Stick", throttle="Throttle")
        self.block("Pilot seat", x - .28, x + .28, y - .36, y + .32, z, z + 1.40, body=S)

    # ---------------------------------------------------------------- consoles
    def consoles(self):
        """Two low consoles: a pad for the elbow, then a clean deck with one plate of glass where the hand falls. The rest is on the screens."""
        k, z = self.k, CAB; y0, y1 = 13.95, 14.90; L = hypot(y1 - y0, .04); slope = V((0, y1 - y0, .04)).normalized()
        for s, n, fields in ((1, "starboard", ("wipers", "work lamps", "lamps cab")), (-1, "port", ("reactor", "drive"))):
            x0, x1 = s * .475, s * .93
            with k.on(tier=2, r=.014): k.prism([(y0, z), (y1, z), (y1, z + .495), (y0, z + .455)], "x", x0, x1, "trim")
            with k.on(tier=2, r=.010): k.prism([(y0, z), (y1, z), (y1, z + .45), (y0, z + .41)], "x", x1 + s * .003, s * 1.45, "trim")           # box under the sill
            with k.on(tier=1, r=.004): k.prism([(y0 + .05, z + .10), (y1 - .05, z + .10), (y1 - .05, z + .42), (y0 + .05, z + .38)], "x", x0 - s * .004, x0, "panel")
            self.block(f"Console {n}", min(x0, s * 1.45), max(x0, s * 1.45), y0, y1, z, z + .53)
            end = At(k, (0, y0, z), X)                                              # framed covers at the aft ends, over a toe strip
            for p, q, h in ((s * .487, s * .918, .436), (s * .948, s * 1.436, .390)):
                p, q = min(p, q), max(p, q); self.framed(end, p, q, .082, h, 0, "trim", .034, .005)
                with k.on(tier=1, r=.002): end.box(p, q, .002, .074, -.002, .005, "crubber")
            a = At(k, (s * .702, y0, z + .456), X, slope)
            with k.on(tier=1, r=0): a.box(-.206, .206, .026, L - .026, 0, .0012, "cvoid")                                                        # the shadow line both insets lie in
            with k.on(tier=1): a.soft(-.202, .202, .030, .455, -.012, .024, "hide", .018, .004)
            with k.on(tier=1, r=.006): a.box(-.202, .202, .463, L - .030, -.004, .008, "panel")
            self.touchpad(f"Helm {n}", a, s * (.200 - .010 - (.020 + .072 * len(fields)) / 2), .805, fields, .008)      # beyond the glove on the stick
            t = At(k, (s * 1.193, y0, z + .4115), X, slope)                      # lid of the sill in two lengths, with one long slot that keeps the side pane clear
            with k.on(tier=1, r=.005): t.box(-.246, .246, .018, .455, -.004, .007, "trim"); t.box(-.246, .246, .463, L - .018, -.004, .007, "trim")
            with k.on(tier=0, r=0): e = s * .205; t.box(e - .006, e + .006, .53, L - .085, .0068, .0076, "cvoid")
            k.wear("touch", a(0, .25, .02), None, .16, .5)

    # ---------------------------------------------------------------- screens
    def binnacles(self):
        """Two pairs of screens face the eye from just under the sill of the main panes. The middle stays open to the ground."""
        k, E = self.k, V(EYE)
        def facing(p, roll=0.0):
            n = (E - V(p)).normalized(); u = Z.cross(n).normalized(); return At(k, p, u, n.cross(u))
        for s, n, pages in ((-1, "port", ("load", "power")), (1, "starboard", ("ground", "air"))):
            p = V((s * .775, 15.13, CAB + .535)); f = facing(p)
            with k.on(tier=2, r=.010): f.slab(f.round(0, .004, .555, .305, .030), -.055, -.012, "panel")
            with k.on(tier=0, r=.002):                                             # a hood over the pair, inside the box that DrayBinnacle.cs lifts
                f.box(-.246, .246, .1440, .1510, -.030, .022, "panel")
            self.solid_face(f"Screen pair {n}", f, .555, .305, -.055, .008)
            for i, g in enumerate(pages):
                self.display(f"Screen {n} {i + 1}", f, -.133 + .266 * i, .022, .232, .212, g, -.016, .012, "trim", .024)
            with k.on(tier=1, r=.004):                                             # one stout arm from the console
                a = f(0, -.08, -.055); q = V((s * .70, 14.885, CAB + .38)); k.tube([a, a - f.n * .06, q + V((0, .06, 0)), q], .020, "trim", 12, bend=.04); k.box(q + V((0, .012, 0)), (.10, .022, .10), "trim")
            m = V((s * 1.165, 14.97, CAB + 1.10)); f = facing(m)
            self.solid_face(f"Rear view {n}", f, .229, .384, -.020, .006); self.housing(f, 0, .229, .384, -.020)
            self.display(f"Rear view {n}", f, 0, 0, .205, .360, "rear", -.020, .012, "panel", .026)
            with k.on(tier=1, r=.003):
                c = lerp(self.inset(CORNER(1, s)), self.inset(CORNER(2, s)), .38); k.tube([f(0, -.02, -.020), f(0, -.02, -.055), c], .013, "trim", 10, bend=.03); k.box(f(0, -.02, -.030), (.07, .07, .02), "trim", f.R)

    def housing(self, f, b, w, h, back):
        """The deeper back of a screen with its cooling ribs, smaller than the face so that it hides nothing from the pilot."""
        with self.k.on(tier=0, r=.003):
            f.slab(f.round(0, b, w - .070, h - .070, .024), back - .017, back + .002, "panel")
            for i in range(5): f.box(-w * .30, w * .30, b - .052 + .026 * i - .004, b - .052 + .026 * i + .004, back - .025, back - .015, "panel")

    # ---------------------------------------------------------------- behind the seat
    def cab_aft(self):
        k, z = self.k, CAB
        # Starboard: a plain steel locker where the ship's electronics will stand
        r = At(k, (1.045, 13.690, z), -Y); w = .70
        with k.on(tier=2, r=.005): r.box(0, w, 0, .08, -.40, -.02, "trim")
        self.chest("Cab locker", r, 0, w, .08, 1.98, .40, "sage", [(1, [(.62, "pair"), (1.3, "pair")])])
        self.block("Cab locker", 1.035, 1.47, 12.97, 13.71, z, z + 1.98)
        # Port: two stuffed panels to lean on, under the side pane's sill and up the wall behind it
        (a0, p0), (a1, p1) = CABIN[1], CABIN[2]; w = At(k, (-a0, 12.95, p0), Y, V((-(a1 - a0), 0, p1 - p0)))
        with k.on(tier=1, r=.004): self.padding(w, .10, .72, (.08, .56, 1.04, 1.50), 0)
