"""Steelwork that turns plain bars and boxes into fabricated beams: rolled sections with boxed nodes, stiffeners, corner angles, straps, covers."""
from hardware import *


class Hullwork(Fit):
    def rolled(self, a, b, w, h, mat, up=Z, tf=.026, tw=.020, every=.0, ends=.0):
        """I beam in the envelope of a plain bar. every spaces the web stiffeners, ends keeps them clear of whatever holds the beam."""
        k, a, b = self.k, V(a), V(b); d = (b - a).normalized(); L = (b - a).length; t = d.cross(V(up)).normalized().cross(d); s = d.cross(t)
        k.ibeam(a, b, w, h, mat, up, tw, tf)
        if not every: return
        m = max(1, round((L - 2 * ends) / every)); g = (w - tw) / 2
        with k.on(tier=min(k.tier, 1), r=.003):
            for i in range(m):
                for e in (-1, 1): k.box(a + d * (ends + (L - 2 * ends) * (i + .5) / m) + s * e * (tw / 2 + g / 2 - .005), (g - .006, .014, h - 2 * tf + .004), mat, Matrix((s, d, s.cross(d))).transposed())

    def chord(self, x, z, ys, c, long):
        """One chord of the spine: an I section between the nodes, boxed wherever an arm, a post or a diagonal lands. The box stands three millimetres out, like the cheek plates it is."""
        k = self.k
        if k.lod > 1: return k.span(x - c / 2, x + c / 2, ys[0], ys[-1], z - c / 2, z + c / 2, "chassis")
        e = [(.36 if y in long or y == ys[-1] else .27) for y in ys]
        for i, y in enumerate(ys):
            k.span(x - c / 2 - .003, x + c / 2 + .003, max(ys[0], y - e[i]), min(ys[-1], y + e[i]), z - c / 2 - .003, z + c / 2 + .003, "chassis")
            if i: self.rolled((x, ys[i - 1] + e[i - 1] - .01, z), (x, y - e[i] + .01, z), c, c, "chassis", Z, .038, .030, .34)

    def angles(self, x, y, h, z0, z1, mat, leg=.080, t=.014, tier=1):
        """Four corner angles on a square box of half width h."""
        k = self.k; p = [(h - leg, h - .003), (h - leg, h + t), (h + t, h + t), (h + t, h - leg), (h - .003, h - leg), (h - .003, h - .003)]
        with k.on(tier=tier, r=.004):
            for a in (-1, 1):
                for b in (-1, 1): k.prism([(x + a * u, y + b * v) for u, v in p], "z", z0, z1, mat)

    def cover(self, o, u, v, w, h, mat, t=.012, pitch=.13, r=.011):
        """Bolted cover plate on a flat wall, with a raised middle. u and v span the wall, their cross product points out of it."""
        k, o, u, v = self.k, V(o), V(u).normalized(), V(v).normalized(); n = u.cross(v); R = basis(u, v)
        with k.on(tier=1, r=.004):
            k.box(o + n * (t / 2 - .001), (w, h, t + .002), mat, R); k.box(o + n * (t + .003), (w - .11, h - .11, .010), mat, R)
        a, b = w / 2 - .028, h / 2 - .028; m, q = max(1, round(2 * a / pitch)), max(1, round(2 * b / pitch))
        k.bolts([o + n * t + u * p + v * e * b for p in seams(-a, a, m) for e in (-1, 1)] + [o + n * t + u * e * a + v * p for p in seams(-b, b, q)[1:-1] for e in (-1, 1)], n, r)

    def girder(self, y, top, bot, half, xs):
        """Both faces of the fore frame as a plate girder: a doubler along each flange and a stiffener on every web seam."""
        k = self.k
        at = lambda P, x: next(a[1] + (b[1] - a[1]) * (x - a[0]) / (b[0] - a[0]) for a, b in zip(P, P[1:]) if a[0] != b[0] and min(a[0], b[0]) <= x <= max(a[0], b[0]))
        for e in (1, -1):
            f0, f1 = sorted((y + e * (half - .003), y + e * (half + .012))); g0, g1 = sorted((y + e * (half - .002), y + e * (half + .034)))
            for s in (1, -1):
                for P, d in ((top, -1), (bot[::-1], 1)):
                    P = [p for p in P if p[0] <= 5.45]
                    for i in range(len(P) - 1):
                        q = [P[i], P[i + 1], (P[i + 1][0], P[i + 1][1] + d * .115), (P[i][0], P[i][1] + d * .115)]
                        with k.on(group="Fore frame", tier=1, r=.004): k.prism([(s * a, b) for a, b in q], "y", f0, f1, "chassis")
                        m = max(1, round((P[i + 1][0] - P[i][0]) / .17))
                        k.bolts([(s * (P[i][0] + (P[i + 1][0] - P[i][0]) * (j + .5) / m), y + e * (half + .012), P[i][1] + (P[i + 1][1] - P[i][1]) * (j + .5) / m + d * .075) for j in range(m)], Y * e, .012)
                with k.on(group="Fore frame", tier=1, r=.004):
                    for x in xs: k.span(s * x - .009, s * x + .009, g0, g1, at(bot, x) + .02, at(top, x) - .02, "chassis")

    def legbox(self, L, fore):
        """The outer box of a leg: corner angles, webs under the collars and covers over the bearings."""
        k, x, y, low, top = self.k, L["x"], L["y"], L["low"], L["top"]; hi = top - (.62 if fore else .10); mid = low + .62; s = L["s"]
        with k.on(group="Gear"):
            self.angles(x, y, .300, low + .05, top - .01, "chassis")
            with k.on(tier=1, r=.003):
                for z, d in ((low + .138, 1), (mid - .048, -1), (mid + .048, 1), (hi - .048, -1)):
                    for q in (-.150, .150):
                        for a in (-1, 1):
                            k.prism([(x + a * .297, z), (x + a * .346, z), (x + a * .297, z + d * .13)], "y", y + q - .007, y + q + .007, "chassis")
                            k.prism([(y + a * .297, z), (y + a * .346, z), (y + a * .297, z + d * .13)], "x", x + q - .007, x + q + .007, "chassis")
            z1 = hi - .05 if fore else 3.47
            for a in (1, -1) if fore else (s,):
                u = Y * a
                self.cover((x + a * .300, y, (low + .14 + mid - .05) / 2), u, Z, .24, .30, "chassis"); self.cover((x + a * .300, y, (mid + .05 + z1) / 2), u, Z, .24, z1 - mid - .16, "chassis")

    def sillwork(self, s, y0, y1, ribs):
        """The sill is a channel: a flange along both edges and a web plate under every rib of the hold."""
        k = self.k
        with k.on(group="Sill", tier=1, r=.005):
            for z in (.934, 1.166): k.span(s * 2.546, s * 2.575, y0 + .004, y1 - .004, z, z + .040, "chassis")
        with k.on(group="Sill", tier=1, r=.003):
            for y in ribs:
                if s > 0 or y < 4.6: k.span(s * 2.547, s * 2.570, y - .008, y + .008, .970, 1.170, "chassis")       # to port the lower door track runs here

    def headwall(self, y):
        """Forward end of the hold: a corner post to port, where the wall has no rib, short of the touch plate beside the crew door, and stiffened plates on both sides of the joint to the cell."""
        k = self.k
        with k.on(group="Hold skin", tier=1, r=.005): k.prism([(-2.500, y - .115), (-2.521, y - .115), (-2.521, y + .018), (-2.36, y + .018), (-2.36, y - .002), (-2.500, y - .002)], "z", 1.215, 4.10, "slate2")
        k.bolts([(-2.521, y - .08, z) for z in seams(1.30, 4.02, 9)], -X, .010); k.bolts([(-2.40, y + .018, z) for z in seams(1.30, 4.02, 9)], Y, .010)
        for s in (1, -1):
            x1, x2 = sorted((s * 1.60, s * 2.335))
            with k.on(group="Hold skin", tier=1, r=.005):
                for z0, z1, m in ((1.245, 1.635, "slate2"), (1.650, 3.640, "slate"), (3.655, 4.070, "slate2")): k.span(x1, x2, y - .002, y + .010, z0, z1, m)
            with k.on(group="Hold skin", tier=1, r=.009):
                for x in (1.74, 1.97, 2.20): k.span(s * x - .042, s * x + .042, y + .004, y + .026, 1.80, 3.49, "slate")
            k.bolts([(x, y + .010, z) for x in seams(x1 + .03, x2 - .03, 3) for z in (1.275, 1.605, 1.68, 3.61, 3.685, 4.04)] + [(x, y + .010, z) for x in (x1 + .03, x2 - .03) for z in seams(1.68, 3.61, 5)[1:-1]], Y, .010)

    def fairing(self, s):
        """Bands that hold the long tank fairing to the cell, and a joint cover on its outer face between them."""
        k = self.k
        for y in (9.20, 10.66, 12.12):
            with k.on(tier=1, r=.005): k.span(s * 1.46, s * 1.853, y - .042, y + .042, 2.317, 2.993, "graphite")
            k.bolts([(s * 1.853, y, z) for z in (2.40, 2.655, 2.91)], X * s, .013)
        for y in (9.93, 11.39): self.cover((s * 1.839, y, 2.655), Y * s, Z, .92, .40, "slate2", .010, .16, .010)

    def capstraps(self, a, c, ya, yc, cx, cz):
        """Straps over the eight joints of a nacelle's blunt cap. They end short of its nose, where an aft pod goes by on its way down."""
        k = self.k
        for i in range(8):
            p, q = V((a[i][0], ya, a[i][1])), V((c[i][0], yc, c[i][1])); d = (q - p).normalized(); r = V((p.x - cx, 0, p.z - cz)); n = (r - d * r.dot(d)).normalized(); w = d.cross(n)
            with k.on(group="Nacelles", tier=1, r=.005): k.beam(lerp(p, q, .02) + n * .050, lerp(p, q, .78) + n * .050, .10, .030, "slate2", n)
            k.bolts([lerp(p, q, t) + n * .065 + w * e for t in (.09, .30, .51, .72) for e in (-.030, .030)], n, .011)

    def sternpost(self, s, y):
        """Covers on the aft face of a stern post, over the bearing of the ramp shaft and the cable that runs up to the flood lamp."""
        with self.k.on(group="Stern frame"): self.cover((s * 2.30, y, 2.35), X, Z, .40, .92, "chassis", .012, .18, .012)

    def bent(self, a, b, m1, m2, off, w=.032, t=.010, pitch=.17, mat="armour2", rail=0):
        """Bent strap over the edge a to b where two plates meet. m1 and m2 are points on those plates, off is how far it stops short of either end.
        rail is how far a gutter stands out along the joint, sharp below and cut down at both ends."""
        k = self.k; d = (b - a).normalized(); a, b = a + d * off[0], b - d * off[1]; way = []
        for m, o in ((m1, m2), (m2, m1)):
            f = m - a; f = (f - d * f.dot(d)).normalized(); n = d.cross(f); way.append((f, n if n.dot(o - a) < 0 else -n))
        (f1, n1), (f2, n2) = way; c = (n1 + n2) / (1 + n1.dot(n2)); back = (f2 * w - n2 * .003, c * -.003, f1 * w - n1 * .003)
        nose = lambda h: (f1 * w + n1 * t, f1 * .020 + n1 * t, f1 * .020 + c * h, f2 * .010 + c * h, f2 * .020 + n2 * t, f2 * w + n2 * t, *back)
        run = [(p, nose(h)) for p, h in ((a, t + .003), (a + d * .05, rail), (b - d * .05, rail), (b, t + .003))] if rail else [(p, (f1 * w + n1 * t, c * t, f2 * w + n2 * t, *back)) for p in (a, b)]
        with k.on(tier=1, r=.003): k.loft([[p + q for q in s] for p, s in run], mat)
        j = max(1, round((b - a).length / pitch))
        for f, n in way: k.bolts([lerp(a, b, (i + .5) / j) + f * (w * .60) + n * t for i in range(j)], n, .008)

    def field(self, q, u1, u2, v1, v2, mat, t=.010, cut=.05):
        """Raised field pressed into a plate, its corners cut."""
        k = self.k; q = [V(p) for p in q]; n = normal(q); n = n if n.dot(sum(q, V()) / 4 - V((0, 12.2, 3.65))) > 0 else -n; at = lambda u, v: lerp(lerp(q[0], q[1], u), lerp(q[3], q[2], u), v)
        P = [at(u, v) for u, v in ((u1, v1), (u2, v1), (u2, v2), (u1, v2))]; ring = [P[i] + (P[j] - P[i]).normalized() * cut for i in range(4) for j in ((i - 1) % 4, (i + 1) % 4)]; m = sum(P, V()) / 4
        with k.on(tier=1, r=0): k.loft([[p - n * .002 for p in ring], [p + (m - p).normalized() * .014 + n * t for p in ring]], mat)

    def nosework(self, F, C, B):
        """The cab is a cage of posts with plates between them: a bent strap over every joint, a cast node where the straps meet, pressed fields where a plate has no pane."""
        k = self.k; mid = lambda *p: sum(p, V()) / len(p)
        for i, off in ((0, (.125, .045)), (1, (.045, .045)), (2, (.045, .11))):
            for s in (1, -1):
                f, c, r = mid(F(i, 1), F(i, -1), F(i + 1, 1), F(i + 1, -1)), mid(F(i, s), C(i, s), F(i + 1, s), C(i + 1, s)), mid(C(i, s), B(i, s), C(i + 1, s), B(i + 1, s))
                self.bent(F(i, s), F(i + 1, s), f, c, off); self.bent(C(i, s), C(i + 1, s), c, r, off)
        for i in (1, 2):
            f = lambda j: mid(F(j, 1), F(j, -1), F(j + 1, 1), F(j + 1, -1)); self.bent(F(i, -1), F(i, 1), f(i - 1), f(i), (.045, .045))
            for s in (1, -1):
                c, r = [lambda j, P=P: mid(P[0](j, s), P[1](j, s), P[0](j + 1, s), P[1](j + 1, s)) for P in ((F, C), (C, B))]
                self.bent(F(i, s), C(i, s), c(i - 1), c(i), (.045, .045)); self.bent(C(i, s), B(i, s), r(i - 1), r(i), (.045, .052), rail=(0, 0, .040)[i])
                for p, q in ((F(i, s), (f(i - 1), f(i), c(i - 1), c(i))), (C(i, s), (c(i - 1), c(i), r(i - 1), r(i)))):
                    n = (p - mid(*q)).normalized()
                    with k.on(tier=1, r=.003): k.lathe(p - n * .055, n, [(0, 0), (.056, 0), (.056, .036), (.034, .062), (0, .066)], "armour2", 20)
                    k.bolts([p + n * .011], n, .012)
        for s in (1, -1):
            low, side, brow = [[C(i, s), B(i, s), B(i + 1, s), C(i + 1, s)] for i in range(3)]
            for u1, u2 in ((.07, .49), (.53, .93)): self.field(low, u1, u2, .17, .88, "armour2"); self.field(brow, u1, u2, .16, .72, "armour2")
            self.field(side, .69, .93, .08, .92, "armour")

    def buttstraps(self, s):
        """Bolted straps over the two cross joints in the side of the cell, from the tank fairing up to the roof, and a gutter between them along the edge of the roof."""
        k = self.k; P = [lerp(V((*CELL[0], 0)), V((*CELL[1], 0)), .84), V((*CELL[1], 0)), V((*CELL[2], 0)), lerp(V((*CELL[2], 0)), V((*CELL[3], 0)), .90)]; P = [(s * p.x, p.y) for p in P]
        at = lambda d: [miter(P, i, d * s) for i in range(4)]; edge = lambda i, y: V((s * CELL[i][0], y, CELL[i][1]))
        for a, b in ((8.06, 9.785), (9.895, 11.185), (11.295, 12.68)): self.bent(edge(2, a), edge(2, b), edge(1, a), edge(3, a), (0, 0), mat="slate2", rail=.040)
        for y in (9.84, 11.24):
            with k.on(tier=1, r=.004): k.loft([[V((x, y + e, z)) for x, z in at(.004) + at(-.010)[::-1]] for e in (-.048, .048)], "slate2")
            o = at(-.010)
            for (a, b), m in (((1, 2), 7), ((2, 3), 2)):
                p, q = V((o[a][0], y, o[a][1])), V((o[b][0], y, o[b][1])); n = (q - p).cross(Y).normalized(); n = n if n.x * s > 0 else -n
                k.bolts([lerp(p, q, (j + .5) / m) + Y * e for j in range(m) for e in (-.028, .028)], n, .010)

    def ringwork(self, cx, cz, y, faces):
        """Rims along both edges of an engine's ring frame and webs across it, so that the open bar is a channel and not a square."""
        k = self.k; P = lambda d: octo(cx, cz, NAC["h"] - .015 - d, NAC["cut"] - .586 * d)
        with k.on(group="Nacelles", tier=1, r=.003):
            for f in faces:
                a, b = y + f * .073, y + f * .093
                for d, e in ((.001, .024), (.159, .182)): k.loft([[V((p[0], v, p[1])) for p in P(u)] for u, v in ((d, a), (d, b), (e, b), (e, a))], "chassis", False, True)
                o, i = [[V((p[0], y + f * .083, p[1])) for p in P(d)] for d in (.022, .161)]
                for j in range(8):
                    for t in (0, .5): k.beam(lerp(o[j], o[(j + 1) % 8], t), lerp(i[j], i[(j + 1) % 8], t), .014, .022, "chassis", Y)
        for f in faces: k.bolts([V((0, y + f * .075, 0)) + lerp(V((p[0], 0, p[1])), V((q[0], 0, q[1])), t) for p, q in zip(P(.092), P(.092)[1:] + P(.092)[:1]) for t in (.14, .36, .64, .86)], Y * f, .014)

    def bumperwork(self):
        """Cover plates along the top of the push bar, and a bolted flange where the yellow end caps meet the blocks."""
        k = self.k; z = lambda y: 1.49 - .02 * (y - 16.36) / .68
        with k.on(group="Bumper", tier=1, r=.004):
            for a, b in ((-1.27, -.43), (-.42, .42), (.43, 1.27)): k.slab([(a, 16.41, z(16.41)), (b, 16.41, z(16.41)), (b, 16.95, z(16.95)), (a, 16.95, z(16.95))], .012, "graphite", -.002)
            for s in (1, -1): k.prism([(16.036, 1.006), (16.888, 1.036), (16.963, 1.30), (16.892, 1.634), (16.036, 1.634)], "x", *sorted((s * 1.930, s * 1.975)), "graphite")
        k.bolts([(x + e, y, z(y) + .010) for x in (-.85, 0, .85) for e in (-.36, -.12, .12, .36) for y in (16.455, 16.905)], Z, .011)
        k.bolts([(s * 1.955, y, 1.634) for s in (1, -1) for y in (16.10, 16.28)], Z, .010); k.bolts([(s * 2.09, y, 1.62) for s in (1, -1) for y in (16.12, 16.46, 16.80)], Z, .014)
