"""Fittings used all over the ship, and the register of everything the game must know about."""
from plan import *
from kit import *


class Fit:
    """Base of the ship. Geometry goes to self.k, facts go to the registers below."""
    def __init__(self, lod=0):
        self.k = Kit(lod)
        self.bodies, self.lamps, self.ports = {}, [], []

    def body(self, name, pivot, kind, parent="", **kw):
        """Declare a moving part. The pivot is in the build frame, in the parked pose."""
        self.bodies[name] = dict(pivot=tuple(pivot), kind=kind, parent=parent, **kw)
        self.k.pivots[name] = tuple(pivot)
        return name

    # ---------------------------------------------------------------- light
    def lamp(self, kind, p, to, r=0.08, mat="lens", power=0.0, cone=60, label="", bezel=True, tier=2):
        """A lens you can see and a line in the lamp table. power is lumens in thousands."""
        k, p, d = self.k, V(p), (V(to) - V(p)).normalized()
        with k.on(tier=tier):
            if bezel:
                with k.on(tier=min(tier, 1)):
                    k.lathe(p - d * r * 1.3, d, [(0, 0), (r * .75, 0), (r * 1.28, r * .7), (r * 1.28, r * 1.42), (r * 1.05, r * 1.42), (r * 1.02, r * 1.1), (0, r * 1.1)], "graphite", 24, r=.003)
            k.disc(p + d * r * .02, d, r * 1.0, mat, 20, r * .10)
        self.lamps.append(dict(kind=kind, p=tuple(p + d * r * .2), d=tuple(d), radius=r, finish=mat, power=power, cone=cone, label=label, body=k.body))

    # ---------------------------------------------------------------- small hardware
    def stripes(self, p, u, v, w, h, pitch=0.16, lift=0.002, mat="ink"):
        """Diagonal warning paint over the ochre. Used in three places on the whole ship."""
        k, p, u, v = self.k, V(p), V(u).normalized(), V(v).normalized()
        n = u.cross(v)
        s = -h
        while s < w:
            q = [(s, 0), (s + pitch / 2, 0), (s + pitch / 2 + h, h), (s + h, h)]
            q = _clip(_clip(q, 0), w, -1)
            if len(q) > 2:
                k.poly([p + u * (x - w / 2) + v * (y - h / 2) for x, y in q], mat, lift)
            s += pitch

    def run_off(self, a, b, l=.8, s=1.0):
        """Rain and dust leave streaks below a joint, a vent or a row of bolts. a to b is the edge they start from, l how far down they reach."""
        self.k.wear("run", a, b, l, s)

    def grab(self, a, b, n, out=0.07, r=0.013, mat="orange", tier=1):
        """Grab rail on two feet. Gloves take the paint off it first."""
        k, a, b, n = self.k, V(a), V(b), V(n).normalized()
        with k.on(tier=tier):
            k.tube([a, a + n * out, b + n * out, b], r, mat, 8, bend=out * .6)
            for q in (a, b):
                k.cyl(q, q + n * .008, r * 2.2, "steel", 12)
        k.wear("touch", lerp(a, b, .2) + n * out, lerp(a, b, .8) + n * out, .06, .9)

    def rung(self, a, b, n, out=0.13):
        k = self.k
        self.grab(a, b, n, out, .014, "steel")
        k.wear("touch", lerp(a, b, .1) + V(n) * out, lerp(a, b, .9) + V(n) * out, .05, 1)

    def latch(self, p, u, n, s=1.0):
        k, p, u, n = self.k, V(p), V(u).normalized(), V(n).normalized()
        R = basis(u, n.cross(u))
        with k.on(tier=0, r=.003):
            k.box(p + n * .008 * s, (.085 * s, .050 * s, .016 * s), "graphite", R)
            k.box(p + n * .021 * s + u * .010 * s, (.060 * s, .024 * s, .012 * s), "orange", R)
        k.wear("touch", p, None, .09 * s, .7)

    def hinge(self, p, axis, n, l=0.10):
        k, p, a, n = self.k, V(p), V(axis).normalized(), V(n).normalized()
        with k.on(tier=0, r=.002):
            k.cyl(p - a * l / 2 + n * .010, p + a * l / 2 + n * .010, .011, "steel", 10)
            k.box(p + n * .004, (l * .9, .055, .008), "steel", basis(a, n.cross(a)))

    def louvre(self, o, u, v, w, h, n, depth=0.05, mat="graphite", slat="slate2"):
        """Framed vent. The blades lean so rain and grit run off."""
        k, o, u, v = self.k, V(o), V(u).normalized(), V(v).normalized()
        d = u.cross(v)
        R = basis(u, v)
        with k.on(r=.004):
            if k.lod > 1:
                return k.box(o + d * depth / 2, (w, h, depth), mat, R)
            t = .035
            for s in (-1, 1):
                k.box(o + u * s * (w - t) / 2 + d * depth / 2, (t, h, depth), mat, R)
                k.box(o + v * s * (h - t) / 2 + d * depth / 2, (w - 2 * t, t, depth), mat, R)
            k.rect(o, u, v, w - t, h - t, "dark", .001)
            pitch = (h - 2 * t) / n
            B = R @ Matrix.Rotation(radians(38), 3, "X")
            for i in range(n):
                k.box(o + v * (-h / 2 + t + pitch * (i + .5)) + d * depth * .5, (w - 2 * t, min(pitch * 1.05, depth * 1.1), .006), slat, B, 0)

    def locker(self, x1, x2, y1, y2, z1, z2, s, mat, body=None):
        """Outside locker with a lipped lid facing side s."""
        k = self.k
        x = max(x1, x2) if s > 0 else min(x1, x2)
        with k.on(tier=2, r=.010):
            k.span(x1, x2, y1, y2, z1, z2, mat)
        with k.on(tier=1, r=.006):
            k.span(x, x + s * .022, y1 + .035, y2 - .035, z1 + .035, z2 - .035, mat)
        with k.on(tier=0, r=.003):
            k.span(x + s * .020, x + s * .032, y1 + .11, y2 - .11, z1 + .16, z2 - .13, "slate2" if mat != "slate2" else "graphite")
        for y in (y1 + .16, y2 - .16):
            self.latch((x + s * .022, y, z2 - .075), Z, X * s)
            self.hinge((x + s * .018, y, z1 + .035), Y, X * s, .12)
        k.bolts([(x + s * .022, y, z) for y in (y1 + .06, y2 - .06) for z in seams(z1 + .07, z2 - .07, max(1, int((z2 - z1) / .28)))], X * s, .010)
        k.wear("touch", (x, (y1 + y2) / 2 - .2, z2 - .06), (x, (y1 + y2) / 2 + .2, z2 - .06), .22, .55)

    def clamp(self, p, d, r, base, mat="steel"):
        """Saddle that holds a pipe to the structure behind it. base points at that structure."""
        k, p, d, base = self.k, V(p), V(d).normalized(), V(base).normalized()
        with k.on(tier=0, r=.002):
            k.lathe(p, d, [(r + .001, -.014), (r + .006, -.014), (r + .006, .014), (r + .001, .014)], mat, 14, True)
            k.box(p + base * (r + .012), (.030, r * 2.6 + .03, .020), mat, basis(d, base.cross(d)))

    def run(self, pts, r, mat, bend=None, every=0.9, base=None, tier=1, clamps=True):
        """A pipe with saddles along its straight legs."""
        k = self.k
        pts = [V(p) for p in pts]
        with k.on(tier=tier):
            k.tube(pts, r, mat, 12 if r > .04 else 8, bend=bend or r * 3.2)
        if clamps and k.lod == 0 and base is not None:
            for a, b in zip(pts, pts[1:]):
                L = (b - a).length
                m = int(L / every)
                for i in range(m):
                    self.clamp(lerp(a, b, (i + .5) / m), b - a, r, base)

    def flange(self, p, d, r, mat="steel", n=8, t=0.03):
        """Bolted pipe joint."""
        k, p, d = self.k, V(p), V(d).normalized()
        with k.on(tier=1, r=.003):
            k.lathe(p - d * t, d, [(r * .9, 0), (r * 1.55, 0), (r * 1.55, t * .96), (r * .9, t * .96)], mat, 20, True)
            k.lathe(p, d, [(r * .9, t * .04), (r * 1.55, t * .04), (r * 1.55, t), (r * .9, t)], mat, 20, True)
        u, w = frame(d)
        k.bolts([p + d * t + (u * cos(i * tau / n) + w * sin(i * tau / n)) * r * 1.3 for i in range(n)], d, r * .13)

    def ram(self, a, b, r, split, group, names=None, bodies=None, eye=0.05, width=0.10, axis=X, rod=None, mats=("graphite", "chrome"), tail=None):
        """Hydraulic cylinder from pin a to pin b in the parked pose. Barrel and rod are two bodies that always aim at each other."""
        k, a, b, axis = self.k, V(a), V(b), V(axis).normalized()
        d = (b - a).normalized(); L = (b - a).length
        rod = rod or r * .56
        if names:
            A, B = bodies
            self.body(names[0], a, "aim", A, toward=B, point=tuple(b), role="barrel", mate=names[1])
            self.body(names[1], b, "aim", B, toward=A, point=tuple(a), role="rod", mate=names[0])
        n0, n1 = names or (k.body, k.body)
        with k.on(group=group, body=n0, r=.004):
            k.lathe(a - axis * width / 2, axis, [(eye * .45, 0), (eye, 0), (eye, width), (eye * .45, width)], "cast", 20, True)
            e = eye * .8
            k.lathe(a + d * e, d, [(0, 0), (r * .8, 0), (r, r * .3), (r, L * split - e - .05), (r * 1.14, L * split - e - .05), (r * 1.14, L * split - e), (rod * 1.02, L * split - e)], mats[0], 24)
            with k.on(tier=0):
                o = d.cross(axis).normalized(); o = o if o.z > 0 else -o        # ports face up, never into the structure beside the ram
                for q in (.10, .82):
                    c = a + d * (e + (L * split - e) * q)
                    k.ring(c, d, r * 1.10, r * .96, .035, mats[0], 24)
                    k.cyl(c + o * r * .9, c + o * (r + .035), .016, "steel", 8)
                o = o * (r + .030)
                k.tube([a + d * (e + .1 * (L * split - e)) + o, a + d * (e + .82 * (L * split - e)) + o], .008, "steel", 6)
        with k.on(group=group, body=n1, r=.004):
            k.lathe(b - axis * width / 2, axis, [(eye * .45, 0), (eye, 0), (eye, width), (eye * .45, width)], "cast", 20, True)
            k.cyl(b - d * eye * .8, a + d * (tail or max(eye * 1.6, L * split * .30)), rod, mats[1], 18)
        k.wear("oil", a + d * L * split, a + d * (L * split + .12), r * 1.6, .8, body=n0)

    def pin(self, p, axis, r, l, mat="steel"):
        k, p, a = self.k, V(p), V(axis).normalized()
        with k.on(tier=1, r=.004):
            k.cyl(p - a * l / 2, p + a * l / 2, r, mat, 16)
        with k.on(tier=0, r=.002):
            for s in (-1, 1):
                k.cyl(p + a * s * l / 2, p + a * s * (l / 2 + .010), r * 1.35, "fastener", 12)


def _clip(q, x, sign=1):
    """Sutherland-Hodgman against a vertical line."""
    out = []
    for a, b in zip(q, q[1:] + q[:1]):
        ia, ib = (a[0] - x) * sign >= -1e-9, (b[0] - x) * sign >= -1e-9
        if ia: out.append(a)
        if ia != ib:
            t = (x - a[0]) / (b[0] - a[0]); out.append((x, a[1] + (b[1] - a[1]) * t))
    return out
