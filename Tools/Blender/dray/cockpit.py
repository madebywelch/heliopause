"""The cab: one seat between two low consoles, four screens under the windows, and nothing between the boots and the ground."""
from fitout import *

ZR = [z for _, z in RING]
NOSE = lambda i, s: V((s * FACE[i][0], FACE[i][1], ZR[i]))                  # the corners of the shell, as hull.py builds them
CORNER = lambda i, s: V((s * RING[i][0], FACE[i][2], ZR[i]))
REAR = lambda i, s: V((s * RING[i][0], CAB_Y, ZR[i]))
PANES = dict(chin=(.045, .955, .060, .945), front=(.050, .950, .060, .945), low=(.10, .90, .10, .925), quarter=(.075, .925, .065, .945), side=(.075, .60, .10, .925))


class CabRoom(Fitout):
    def cab_inside(self):
        with self.inside("Cab inside", "Cab and cell", "Cab"):
            self.cab_shell(); self.pilot_seat(); self.consoles(); self.binnacles(); self.overhead(); self.pedals(); self.cab_aft()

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
                for a, b, w in ((NOSE(1, s), NOSE(2, s), .085), (CORNER(1, s), CORNER(2, s), .095), (NOSE(0, s), NOSE(1, s), .070), (CORNER(0, s), CORNER(1, s), .080), (NOSE(1, s), CORNER(1, s), .070), (CORNER(1, s), REAR(1, s), .075), (NOSE(2, s), CORNER(2, s), .070), (CORNER(2, s), REAR(2, s), .070)):
                    a, b = inn(a), inn(b); m = (a + b) / 2; k.beam(a, b, w, .036, "trim", m - V((0, 13.6, 3.8)))
            for i, w in ((1, .070), (2, .075)): a, b = inn(NOSE(i, -1)), inn(NOSE(i, 1)); k.beam(a, b, w, .036, "trim", (a + b) / 2 - V((0, 13.6, 3.8)))
        # Floor with an edge of steel, and the drop to the nose pan in front of it
        with k.on(tier=2, r=.003): k.span(-1.455, 1.455, 12.935, 14.975, z - .018, z, "lino"); k.span(-1.44, 1.44, 12.95, 14.96, z - .10, z - .02, "trim")
        with k.on(tier=2, r=.004): k.prism([(-1.42, z - .005), (1.42, z - .005), (1.02, 2.215), (-1.02, 2.215)], "y", 14.975, 14.987, "trim")
        with k.on(tier=1, r=.002): k.span(-1.42, 1.42, 14.945, 14.995, z - .004, z + .004, "csteel")
        k.wear("touch", (0, 12.95, z), (0, 13.7, z), .30, .8); k.wear("touch", (-.2, 14.7, z), (.2, 14.7, z), .20, 1)
        # Headlining, sewn in fields
        P = [(-1.44, 12.95), (1.44, 12.95), (1.44, 14.82), (.72, 15.66), (-.72, 15.66), (-1.44, 14.82)]
        with k.on(tier=2, r=.004): k.prism(P, "z", CREW_CEIL, CREW_CEIL + .014, "quilt")
        with k.on(tier=0, r=.0015):
            for x in (-.72, 0, .72): k.span(x - .004, x + .004, 12.96, 14.80, CREW_CEIL - .003, CREW_CEIL, "trim")
            for y in (13.55, 14.15, 14.80): k.span(-1.42, 1.42, y - .004, y + .004, CREW_CEIL - .003, CREW_CEIL, "trim")
        # Solid wall behind the side panes
        for s in (1, -1):
            for i in (0, 1):
                (a, p), (b, q) = CABIN[i], CABIN[i + 1]; at = At(k, (s * a, 13.70 if s > 0 else 12.95, p), -Y * s, V((s * (b - a), 0, q - p))); h = hypot(b - a, q - p)
                with k.on(tier=2, r=.003): at.box(.003, .747, .003, h - .003, -.012, 0, "cream")
            with k.on(tier=2, r=.003): k.beam((s * 1.468, 13.70, z), (s * 1.468, 15.0, z), .02, .02, "trim")
        up = At(k, (0, 0, CREW_CEIL), Y, X)
        for s, n in ((1, "starboard"), (-1, "port")): self.strip(up, 13.10, 13.62, s * .95 - .04, s * .95 + .04, f"Cab {n}", "cab", "cabinlamp", "trim", .6, .018)
        for s, n in ((1, "starboard"), (-1, "port")): self.rail(At(k, (s * 1.36, 0, CREW_CEIL), Y, X), [(13.95, 0, 0), (13.95, 0, .08), (14.55, 0, .08), (14.55, 0, 0)], .012, "csteel")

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
        eu, ev = e / w, e / h
        if not win:
            with k.on(tier=2, r=.004): k.loft([[g(eu, ev), g(1 - eu, ev), g(1 - eu, 1 - ev), g(eu, 1 - ev)], [g(*p) - n * .008 for p in ((eu, ev), (1 - eu, ev), (1 - eu, 1 - ev), (eu, 1 - ev))]], "trim")
            return
        u0, u1, v0, v1 = win; w2, h2 = (at(u1, .5) - at(u0, .5)).length, (at(.5, v1) - at(.5, v0)).length; cu, cv = .11 / w2 * (u1 - u0), .11 / h2 * (v1 - v0)
        ring = [(u0 + cu, v0), (u1 - cu, v0), (u1, v0 + cv), (u1, v1 - cv), (u1 - cu, v1), (u0 + cu, v1), (u0, v1 - cv), (u0, v0 + cv)]
        a, b = min(eu, u0 - .012), min(ev, v0 - .012); a2, b2 = min(eu, 1 - u1 - .012), min(ev, 1 - v1 - .012); a, b, a2, b2 = [max(.004, x) for x in (a, b, a2, b2)]
        outer = [(a + cu * .2, b), (1 - a2 - cu * .2, b), (1 - a2, b + cv * .2), (1 - a2, 1 - b2 - cv * .2), (1 - a2 - cu * .2, 1 - b2), (a + cu * .2, 1 - b2), (a, 1 - b2 - cv * .2), (a, b + cv * .2)]
        with k.on(tier=2, r=0): k.loft([[g(*p) for p in outer], [g(*p) - n * .008 for p in outer], [g(*p) - n * .008 for p in ring], [g(*p) for p in ring]], "trim", False, True)
        with k.on(tier=1, r=.002):                                              # soft seal that rounds the edge of the reveal
            c = sum((g(*p) for p in ring), V()) / 8; pts = [g(*p) - n * .006 for p in ring]; pts = [p + (c - p).normalized() * -.004 for p in pts]; k.tube(pts + [pts[0], pts[1]], .0085, "crubber", 7, 1, cap=False)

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
            for i in range(4): B.soft(-.165, .165, .05 + .165 * i, .05 + .165 * (i + 1), -.030, .045, "hide", .030, .005)
            for s in (-1, 1): B.soft(s * .165, s * .262, .05, .60, -.030, .080, "hide", .040)
            B.soft(-.135, .135, .775, .955, -.045, .040, "hide", .040)
            with k.on(tier=1, r=.002):
                for s in (-1, 1): B.cyl((s * .06, .70, -.045), (s * .06, .82, -.030), .007, "csteel", 10)
            # Back of the shell: a cloth pocket with the charts, and a strap to pull up by
            with k.on(tier=1): B.soft(-.19, .19, .10, .36, -.100, -.072, "belt", .016); B.soft(-.185, .185, .345, .372, -.104, -.076, "hide", .010)
            with k.on(tier=0, r=.001):
                for a, t, w in ((-.10, .43, .15), (.05, .405, .17)): B.box(a - w / 2, a + w / 2, .20, t, -.092 + .006 * (a > 0), -.088 + .006 * (a > 0), "paper")
                B.tube([(-.12, .66, -.075), (-.10, .665, -.105), (.10, .665, -.105), (.12, .66, -.075)], .008, "belt", 8, .02)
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
        """What is switched before a flight or worked with a load. The hand finds each group by its shape."""
        k, z = self.k, CAB; y0, y1 = 13.95, 14.90
        for s, n in ((1, "starboard"), (-1, "port")):
            x0, x1 = s * .475, s * .93
            with k.on(tier=2, r=.008): k.prism([(y0, z), (y1, z), (y1, z + .495), (y0, z + .455)], "x", x0, x1, "trim")
            with k.on(tier=2, r=.005): k.prism([(y0, z), (y1, z), (y1, z + .45), (y0, z + .41)], "x", x1 + s * .003, s * 1.45, "trim")           # box under the sill
            with k.on(tier=1, r=.004):
                k.prism([(y0 + .05, z + .10), (y1 - .05, z + .10), (y1 - .05, z + .42), (y0 + .05, z + .38)], "x", x0 - s * .004, x0, "panel")
            self.block(f"Console {n}", min(x0, s * 1.45), max(x0, s * 1.45), y0, y1, z, z + .53)
        slope = V((0, y1 - y0, .04)).normalized(); mid = lambda s: (s * .702, y0, z + .456)
        # Port: engines, legs, brakes. Starboard: clamps, hoist, ramp
        a = At(k, mid(-1), X, slope); L = hypot(y1 - y0, .04)
        with k.on(tier=1, r=.003): a.box(-.215, .215, .02, L - .02, 0, .006, "panel")
        a = a.turned(0, -.09, 0, "n", 0)                                           # as near to the shoulder as the armrest allows
        for i, t in enumerate(("CORE", "PUMPS", "PORT", "STBD")): self.toggle(a, -.130 + .087 * i, .80, "Start " + t.lower(), {"CORE": "Reactor", "PUMPS": "Pumps", "PORT": "Port engine", "STBD": "Starboard engine"}[t], .006, "tool", 1.5); a.text(t, -.130 + .087 * i, .750, .012, "cmark", .0068)
        a.text("START", 0, .872, .016, "cmark", .0068); self._field(a, 0, .805, .40, .175)
        # Landing legs: a wheel shaped lever
        self._field(a, -.105, .60, .19, .19); a.text("LEGS", -.105, .672, .014, "cmark", .0068); a.text("UP", -.170, .640, .010, "cmark", .0068); a.text("DOWN", -.170, .545, .010, "cmark", .0068)
        with k.on(tier=1, r=.002): a.box(-.125, -.085, .535, .650, .006, .011, "cvoid")
        G = self.part("Leg lever", a(-.105, .592, -.010), "hinge", a.u, -26, 26, a(-.105, .592, .11), "Landing legs", "lever")
        with k.on(body=G, tier=1, r=.002): a.cyl((-.105, .592, .004), (-.105, .592, .095), .006, "csteel", 12); a.lathe((-.119, .592, .105), (1, 0, 0), [(0, 0), (.020, 0), (.024, .006), (.024, .022), (.020, .028), (0, .028)], "crubber", 24)
        self._field(a, .105, .60, .19, .19); a.text("BRAKE", .105, .672, .014, "cmark", .0068)
        H = self.part("Brake", a(.105, .60, .006), "slide", a.n, 0, .03, a(.105, .60, .05), "Parking brake", "lever")
        with k.on(body=H, tier=1, r=.004): a.cyl((.105, .60, -.004), (.105, .60, .035), .008, "csteel", 12); a.box(.055, .155, .588, .612, .035, .056, "chand", .008)
        self._field(a, 0, .39, .40, .16); a.text("RADIO", -.155, .455, .012, "cmark", .0068, 0)
        for i, t in enumerate(("VOLUME", "CHANNEL")): self.knob(a, -.13 + .11 * i, .39, .017, "Radio " + t.lower(), "Radio " + t.lower(), .006); a.text(t, -.13 + .11 * i, .335, .008, "cmark", .0068)
        a.text("SCREENS", .115, .455, .012, "cmark", .0068)
        for i, t in enumerate(("LEFT", "RIGHT")): self.knob(a, .07 + .09 * i, .39, .017, "Screens " + t.lower(), "Change the " + ("port" if not i else "starboard") + " screens", .006); a.text(t, .07 + .09 * i, .335, .008, "cmark", .0068)
        with k.on(tier=1, r=.003): a.lathe((.10, .205, .006), (0, 0, 1), [(.043, 0), (.056, 0), (.056, .016), (.047, .016)], "crubber", 28, True)                          # cup ring
        self.mug(a(.10, .205, .0065), "china", turn=-.6)
        self.book(a(-.09, .205, .007), (.15, .20, .016), "hide", .05)
        b = At(k, mid(1), X, slope)
        with k.on(tier=1, r=.003): b.box(-.215, .215, .02, L - .02, 0, .006, "panel")
        b = b.turned(0, -.09, 0, "n", 0)
        self._field(b, 0, .74, .40, .29); b.text("CLAMPS", 0, .868, .016, "cmark", .0068)
        for i in range(4):
            q = -.150 + .10 * i
            with k.on(tier=1, r=.001): b.box(q - .010, q + .010, .655, .795, .006, .0085, "cvoid")
            M = self.part(f"Clamp lever {i + 1}", b(q, .725, -.020), "hinge", b.u, -28, 28, b(q, .725, .12), f"Clamp {i + 1}", "lever")
            with k.on(body=M, tier=1, r=.002): b.cyl((q, .725, -.006), (q, .725, .095), .0055, "csteel", 10); b.lathe((q, .725, .090), (0, 0, 1), [(0, 0), (.012, .002), (.019, .014), (.019, .026), (.012, .037), (0, .040)], "chand" if i < 2 else "cream", 20)
            b.text(str(i + 1), q, .625, .018, "cmark", .0068); self.button(b, q, .555, .011, "green", f"Clamp lock {i + 1}", f"Lock clamp {i + 1}", .006)
        b.text("PINS", -.205, .555, .009, "cmark", .0068, 0)
        self._field(b, 0, .39, .40, .16); b.text("RAMP", -.15, .452, .012, "cmark", .0068); b.text("HOIST", .02, .452, .012, "cmark", .0068); b.text("HOLD AIR", .15, .452, .012, "cmark", .0068)
        self.toggle(b, -.15, .385, "Ramp switch", "Ramp", .006, "tool", 1.5); self.toggle(b, .02, .385, "Hoist power", "Hoist power", .006, "tool", 1.5); self.button(b, .15, .385, .016, "chand", "Hold air", "Empty or fill the hold", .006)
        self._field(b, 0, .19, .40, .17); b.text("LAMPS", 0, .258, .012, "cmark", .0068)
        for i, (t, g_) in enumerate((("HEAD", "head"), ("WORK", "work"), ("CARGO", "hold"), ("ENTRY", "lock"))): self.toggle(b, -.15 + .10 * i, .185, "Lamps " + g_, g_.capitalize() + " lamps", .006, "tool", 1.3); b.text(t, -.15 + .10 * i, .135, .010, "cmark", .0068)
        # Lids over the sill boxes, and slots that blow the side panes clear
        for s in (1, -1):
            t = At(k, (s * 1.185, y0, z + .4115), X, V((0, y1 - y0, .04)))
            with k.on(tier=1, r=.004): t.box(-.19, .19, .10, .62, 0, .008, "trim")
            for a in (-.12, .12): self.latch(t(a, .135, .008), t.v, t.n)
            with k.on(tier=0, r=.0008):
                for i in range(14): t.box(-.17 + .024 * i, -.158 + .024 * i, .74, .88, .0002, .0012, "cvoid", 0)
        with k.on(tier=1): k.cyl((-1.30, 14.08, z + .4460), (-1.10, 14.50, z + .4630), .021, "paper", 16); k.cyl((-1.36, 14.10, z + .4425), (-1.205, 14.52, z + .4600), .017, "paper", 14)      # rolled charts
        # A rag for the glass
        with k.on(tier=0): k.sheet(lambda u, v: V((1.10 + .20 * u + .012 * sin(7 * v), 14.12 + .24 * v + .010 * sin(9 * u), z + .432 + .02 * v * .5 + .010 * abs(sin(5 * u + 3 * v)) + .006 * sin(16 * v - 6 * u))), 18, 18, "linen", .002)

    def _field(self, at, a, b, w, h):
        """A thin printed line round switches that belong together."""
        with self.k.on(tier=0):
            for q in ((a, b - h / 2, w, .0012), (a, b + h / 2, w, .0012), (a - w / 2, b, .0012, h), (a + w / 2, b, .0012, h)): at.rect(*q, "cmark", .0066)

    # ---------------------------------------------------------------- screens
    def binnacles(self):
        """Two pairs of screens face the eye from just under the sill of the main panes. The middle stays open to the ground."""
        k, E = self.k, V(EYE)
        def facing(p, roll=0.0):
            n = (E - V(p)).normalized(); u = Z.cross(n).normalized(); return At(k, p, u, n.cross(u))
        for s, n, pages in ((-1, "port", ("load", "power")), (1, "starboard", ("ground", "air"))):
            p = V((s * .775, 15.13, CAB + .535)); f = facing(p)
            with k.on(tier=2, r=.010): f.slab(f.round(0, .004, .555, .305, .030), -.055, -.012, "panel")
            for i, g in enumerate(pages):
                self.display(f"Screen {n} {i + 1}", f, -.133 + .266 * i, .022, .232, .212, g, -.016, .012, "trim", .024)
            f.text("PORT SCREENS" if s < 0 else "STARBOARD SCREENS", -.145, -.135, .011, "cmark", -.0108)
            with k.on(tier=1, r=.004):                                             # one stout arm from the console
                a = f(0, -.08, -.055); q = V((s * .70, 14.885, CAB + .38)); k.tube([a, a - f.n * .06, q + V((0, .06, 0)), q], .020, "trim", 12, bend=.04); k.box(q + V((0, .012, 0)), (.10, .022, .10), "trim")
            m = V((s * 1.165, 14.97, CAB + 1.10)); f = facing(m)
            self.display(f"Rear view {n}", f, 0, 0, .205, .360, "rear", -.020, .012, "panel", .026)
            with k.on(tier=1, r=.003):
                c = lerp(self.inset(CORNER(1, s)), self.inset(CORNER(2, s)), .38); k.tube([f(0, -.02, -.020), f(0, -.02, -.055), c], .013, "trim", 10, bend=.03); k.box(f(0, -.02, -.026), (.07, .02, .07), "trim", f.R)

    def overhead(self):
        """Things needed seldom but fast hang above the pilot, within reach and out of the view."""
        k, z = self.k, CAB; p = V((0, 14.50, z + 1.735)); n = V((0, -.42, -.908)).normalized(); f = At(k, p, X, n.cross(X))
        with k.on(tier=2, r=.008): f.box(-.34, .34, -.20, .20, -.045, 0, "panel"); k.span(-.24, .24, 14.38, 14.66, z + 1.775, CREW_CEIL, "trim")
        rows = [("HEAD", "Head lamps"), ("WORK", "Work lamps"), ("BOOM", "Boom lamps"), ("CAB", "Cab lamps"), ("WIPER", "Wipers"), ("DEMIST", "Window heat")]
        for i, (t, l) in enumerate(rows): self.toggle(f, -.265 + .106 * i, .115, "Overhead " + t.lower(), l, 0, "tool", 1.4); f.text(t, -.265 + .106 * i, .070, .011, "cmark", .001)
        for i, (t, l) in enumerate((("COOL", "Radiators"), ("SHIELD", "Reactor shield"), ("BATT", "Batteries"), ("CROSS", "Bus tie"))): self.toggle(f, -.265 + .106 * i, .005, "Overhead " + t.lower(), l, 0, "tool", 1.4); f.text(t, -.265 + .106 * i, -.040, .011, "cmark", .001)
        self.knob(f, .175, .005, .018, "Cab heat", "Cab heat", 0); self.knob(f, .270, .005, .018, "Panel light", "Panel light", 0); f.text("HEAT", .175, -.040, .011, "cmark", .001); f.text("LIGHT", .270, -.040, .011, "cmark", .001)
        # Two that must never be hit by chance sit under covers
        for i, (t, l) in enumerate((("DROP ALL", "Drop all pods"), ("FIRE", "Fire bottles"))):
            a = -.20 + .20 * i; self.button(f, a, -.125, .020, "hand", t.capitalize() + " button", l, 0)
            C = self.part(t.capitalize() + " cover", f(a, -.088, .002), "hinge", f.u * -1, 0, 85, f(a, -.160, .038), "Lift the cover", "cover")
            with k.on(body=C, tier=1, r=.003):
                for q in ((a - .036, a - .032, -.162, -.090, .002, .030), (a + .032, a + .036, -.162, -.090, .002, .030), (a - .036, a + .036, -.162, -.090, .030, .034), (a - .036, a + .036, -.166, -.162, .002, .034)): f.box(*q, "chand")
            f.text(t, a, -.068, .011, "cmark", .001)      # on the pilot's side of the cover, open or shut
        self.block("Overhead panel", -.34, .34, 14.28, 14.72, z + 1.66, CREW_CEIL)
        self.display("Clock", f, .225, -.125, .150, .060, "clock", -.010, .008, "trim", .014)

    # ---------------------------------------------------------------- feet
    def pedals(self):
        """Two bars on arms over open glass. Between and below them is the ground."""
        k, z = self.k, CAB
        for s, n in ((1, "starboard"), (-1, "port")):
            P = self.part(f"Pedal {n}", (s * .165, 14.930, z + .055), "hinge", X, -14, 14, None, "Pedal", "pedal")
            with k.on(tier=1, r=.003): k.span(s * .165 - .045, s * .165 + .045, 14.895, 14.965, z, z + .020, "trim"); k.span(s * .165 - .040, s * .165 - .028, 14.910, 14.950, z + .020, z + .075, "trim"); k.span(s * .165 + .028, s * .165 + .040, 14.910, 14.950, z + .020, z + .075, "trim")
            with k.on(body=P, tier=1, r=.003):
                k.cyl((s * .165 - .044, 14.930, z + .055), (s * .165 + .044, 14.930, z + .055), .009, "csteel", 12)
                k.tube([(s * .165, 14.930, z + .055), (s * .165, 15.060, z + .100), (s * .165, 15.120, z + .180)], .012, "csteel", 10, bend=.04)
                R = Matrix.Rotation(radians(-32), 3, "X"); k.box((s * .165, 15.115, z + .180), (.115, .020, .150), "csteel", R)
                for i in range(4): k.box(V((s * .165, 15.115, z + .180)) + R @ V((0, -.012, -.054 + .036 * i)), (.100, .006, .012), "crubber", R, .002)
            k.wear("touch", (s * .165, 15.10, z + .18), None, .10, 1, body=P)

    # ---------------------------------------------------------------- behind the seat
    def cab_aft(self):
        k, z = self.k, CAB
        # Starboard: the ship's electronics in a rack, each box on its own rails
        r = At(k, (1.045, 13.690, z), -Y); w = .70
        with k.on(tier=2, r=.005): r.box(-.012, 0, 0, 1.98, -.40, .010, "trim"); r.box(w, w + .012, 0, 1.98, -.40, .010, "trim"); r.box(0, w, 0, .10, -.40, 0, "trim"); r.box(0, w, 1.96, 1.98, -.40, .010, "trim")
        self.block("Electronics rack", 1.035, 1.47, 12.97, 13.71, z, z + 1.98)
        b = .105
        for i, (h, m, kind) in enumerate(((.30, "sage", "drawer"), (.21, "panel", "box"), (.21, "cream", "box"), (.16, "panel", "vent"), (.21, "cream", "box"), (.21, "panel", "box"), (.16, "cream", "box"), (.18, "sage", "flap"), (.20, "panel", "vent"))):
            if kind in ("drawer", "flap"): self.front("Cab " + ("tools" if kind == "drawer" else "charts"), r, .004, w - .004, b, b + h - .006, .36, kind, "Tools" if kind == "drawer" else "Charts", m, "csteel", "trim", .016)
            else:
                with k.on(tier=1, r=.004): r.box(.004, w - .004, b, b + h - .006, -.36, 0, m)
                r.bolts([(a, b + e) for a in (.020, w - .020) for e in (.025, h - .031)], 0, .006, "csteel")
                with k.on(tier=0, r=.002):
                    if kind == "vent":
                        for j in range(int(w / .022) - 3): r.box(.045 + .022 * j, .053 + .022 * j, b + .03, b + h - .036, -.0005, .0008, "cvoid", 0)
                    else:
                        for a in (.075, w - .075): r.tube([(a, b + .04, 0), (a, b + .04, .034), (a, b + h - .046, .034), (a, b + h - .046, 0)], .0055, "csteel", 8, .012)
                        rr = random.Random(i)
                        for j in range(rr.randint(3, 6)): r.lathe((.16 + .028 * j, b + h - .045, 0), (0, 0, 1), [(0, 0), (.005, 0), (.004, .004), (0, .005)], rr.choice(("green", "green", "amber")), 10)
                        for j in range(rr.randint(1, 3)): self.knob(r, .20 + .085 * j, b + .075, .014)
                        r.text(("BUS", "RADIO", "", "SURVEY", "GUIDANCE", "AIR")[min(i - 1, 5)], .50, b + h * .45, .022, "cmark" if m == "panel" else "cink", .001)
            b += h
        # Port: a folding seat for a second pair of eyes, looking out of the side pane
        j = At(k, (-1.010, 13.045, z), -X)
        with k.on(tier=1, r=.004):
            for a in (-.20, .20): j.box(a - .016, a + .016, 0, 1.22, -.050, -.014, "csteel"); j.box(a * .5 - .012, a * .5 + .012, 1.10, 1.32, -.030, -.012, "csteel")
            j.box(-.24, .24, .50, 1.18, -.014, 0, "panel")
        self.cushion(j, -.225, .225, .54, 1.16, 0, .060, "hide", 2, .028); j.soft(-.13, .13, 1.24, 1.40, -.03, .045, "hide", .035)
        J = self.part("Jump seat", j(0, .455, .085), "hinge", j.u, 0, 90, j(0, .84, .15), "Fold down the seat", "seat")
        with k.on(tier=1, r=.003):
            for a in (-.235, .235): j.box(a - .008, a + .008, .40, .50, -.014, .105, "csteel")
        with k.on(body=J, tier=1, r=.004): j.box(-.222, .222, .470, .870, .128, .146, "panel")
        with k.on(body=J): j.soft(-.215, .215, .475, .865, .078, .128, "hide", .022)
        self.block("Jump seat back", -1.26, -.76, 12.98, 13.12, z, z + 1.40)
        # Wall over and beside it
        (a0, p0), (a1, p1) = CABIN[1], CABIN[2]; w = At(k, (-a0, 12.95, p0), Y, V((-(a1 - a0), 0, p1 - p0)))
        self.bottle(w, .62, .02, .050, .32, "chand"); w.text("FIRE", .62, .47, .030, "chand", .001)
        with k.on(tier=1, r=.008): w.box(.36, .52, .62, .80, 0, .075, "cream")
        with k.on(tier=0): w.rect(.44, .71, .070, .020, "chand", .0762); w.rect(.44, .71, .020, .070, "chand", .0764)
        with k.on(tier=0, r=.002):
            for a in (.62, .70): w.tube([(a, 1.36, 0), (a, 1.34, .05), (a, 1.375, .062)], .006, "csteel", 8, None, 3)
        self.coil(w, .66, 1.30, .10, .30, "hcable", 4, .005, "csteel")
        with k.on(tier=0, r=.0015):                                               # clipboard with the week's loads
            q = w.turned(.18, .95, .001, "n", 2); q.box(-.11, .11, -.155, .155, 0, .006, "oak"); q.rect(0, -.012, .195, .27, "paper", .0072); q.box(-.045, .045, .130, .160, .006, .016, "csteel")
            for i in range(9): q.rect(-.010 - .014 * (i % 2), .085 - .024 * i, .150 - .028 * (i % 2), .0035, "cink", .0078)
        # On the starboard post a picture somebody drew, held with a strip of tape
        c = self.inset(CORNER(1, -1)).lerp(self.inset(CORNER(2, -1)), .80)
        n = (V(EYE) - c).normalized(); u = Z.cross(n).normalized(); q = At(k, c + n * .030, u, n.cross(u)).turned(0, 0, 0, "n", -5)
        with k.on(tier=0): q.rect(0, 0, .095, .125, "paper", .001); q.rect(0, -.030, .080, .040, "hide", .0016); q.lathe((.018, .026, .0016), (0, 0, 1), [(.013, 0), (0, .0002)], "chand", 18, r=0); q.rect(0, .062, .035, .016, "cream", .0020)
