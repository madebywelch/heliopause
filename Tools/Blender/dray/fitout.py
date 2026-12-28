"""Joinery and fittings for the rooms, drawn in the frame of the wall they stand against.

A wall frame has a to the right, b up and c out toward the person using it. Whatever a hand would move is a body of its
own with a hinge or a slide, and leaves a line in the list of things that can be touched.
"""
from hardware import *


class At:
    """A wall frame. u to the right, v up, n = u x v out of the wall."""
    def __init__(self, k, o, u, v=Z):
        self.k, self.o, self.u, self.v = k, V(o), V(u).normalized(), V(v).normalized()
        self.n = self.u.cross(self.v).normalized(); self.R = Matrix((self.u, self.v, self.n)).transposed()

    def __call__(self, a, b, c=0.0): return self.o + self.u * a + self.v * b + self.n * c
    def way(self, a, b, c): return self.u * a + self.v * b + self.n * c
    def turned(self, a, b, c, axis, deg):
        """The same frame moved to a point and turned about one of its own axes."""
        m = Matrix.Rotation(radians(deg), 3, {"u": self.u, "v": self.v, "n": self.n}[axis])
        return At(self.k, self(a, b, c), m @ self.u, m @ self.v)

    def box(self, a1, a2, b1, b2, c1, c2, mat, r=None): self.k.box(self((a1 + a2) / 2, (b1 + b2) / 2, (c1 + c2) / 2), (abs(a2 - a1), abs(b2 - b1), abs(c2 - c1)), mat, self.R, r)
    def soft(self, a1, a2, b1, b2, c1, c2, mat, r=.03, belly=0.0, seg=4): self.k.soft(self((a1 + a2) / 2, (b1 + b2) / 2, (c1 + c2) / 2), (abs(a2 - a1), abs(b2 - b1), abs(c2 - c1)), mat, r, self.R, seg, belly)
    def cyl(self, p, q, r, mat, seg=16, rb=None): self.k.cyl(self(*p), self(*q), r, mat, seg, rb)
    def lathe(self, p, d, prof, mat, seg=24, closed=False, r=None): self.k.lathe(self(*p), self.way(*d), prof, mat, seg, closed, r)
    def tube(self, pts, r, mat, seg=8, bend=None, smooth=5): self.k.tube([self(*p) for p in pts], r, mat, seg, smooth, bend)
    def text(self, s, a, b, size, mat, c=.0012, align=.5): self.k.text(s, self(a, b), self.u, self.v, size, mat, c, align)
    def bolts(self, pts, c=0.0, r=.007, mat="hbolt"): self.k.bolts([self(a, b, c) for a, b in pts], self.n, r, mat)
    def rect(self, a, b, w, h, mat, c=.0012): self.k.rect(self(a, b), self.u, self.v, w, h, mat, c)
    def slab(self, pts, c1, c2, mat, r=None): self.k.loft([[self(a, b, c1) for a, b in pts], [self(a, b, c2) for a, b in pts]], mat, r=r)
    def torus(self, p, d, R, r, mat, seg=28, tube=8): self.k.torus(self(*p), self.way(*d), R, r, mat, seg, tube)
    def round(self, a, b, w, h, r):
        """Outline of a panel with cut corners."""
        return [(a - w / 2 + r, b - h / 2), (a + w / 2 - r, b - h / 2), (a + w / 2, b - h / 2 + r), (a + w / 2, b + h / 2 - r), (a + w / 2 - r, b + h / 2), (a - w / 2 + r, b + h / 2), (a - w / 2, b + h / 2 - r), (a - w / 2, b - h / 2 + r)]


class Fitout(Fit):
    def __init__(self, lod=0):
        super().__init__(lod)
        self.touches, self.blocks, self.screens, self.places, self.room = [], [], [], {}, ""

    # ---------------------------------------------------------------- registers
    @contextmanager
    def inside(self, group, room, body=""):
        """Everything drawn here belongs to one room. The game can hide a room by its group."""
        old = self.room, self.k.fasteners
        self.room, self.k.fasteners = room, group + " bolts"
        with self.k.on(group=group, body=body): yield self.k
        self.room, self.k.fasteners = old

    def part(self, name, pivot, kind, axis, lo, hi, grip, label, role="touch", parent=None, **kw):
        """Declare something a hand moves. grip is where the hand goes, in the rest pose."""
        self.body(name, pivot, kind, self.k.body if parent is None else parent, axis=tuple(V(axis).normalized()), min=lo, max=hi, role=role, room=self.room, **kw)
        if grip is not None:
            self.touches.append(dict(name=name, body=name, grip=tuple(grip), label=label, room=self.room, kind=role))
            if role not in ("needle",): self.k.wear("touch", grip, None, .075, .75, body=name)
        return name

    def control(self, name, grip, label, kind="button"):
        """A control that does not move enough to need a body."""
        self.touches.append(dict(name=name, body=self.k.body, grip=tuple(grip), label=label, room=self.room, kind=kind))

    def block(self, name, x1, x2, y1, y2, z1, z2, use="solid", body=None):
        self.blocks.append((name, x1, x2, y1, y2, z1, z2, self.k.body if body is None else body, use, self.room))

    # ---------------------------------------------------------------- lamps
    def strip(self, at, a1, a2, b1, b2, label, circuit, mat="cabinlamp", frame="trim", klm=1.0, depth=.022, cage=None, c=0.0, tier=2):
        """A flat lamp in a frame. Every circuit is its own finish and group, so the game can switch it."""
        k = self.k; w = .010
        with k.on(tier=min(tier, 1), r=.003):
            for q in ((a1 - w, a2 + w, b1 - w, b1), (a1 - w, a2 + w, b2, b2 + w), (a1 - w, a1, b1, b2), (a2, a2 + w, b1, b2)): at.box(*q, c, c + depth, frame)
            at.box(a1, a2, b1, b2, c, c + depth * .4, frame, 0)
        with k.on(group="Lamps " + circuit, tier=tier, r=.004): at.box(a1 + .002, a2 - .002, b1 + .002, b2 - .002, c + depth * .4 if k.lod < 2 else c, c + depth * .9, mat, .005)
        if cage:
            with k.on(tier=1, r=0):
                n = max(2, int(max(a2 - a1, b2 - b1) / .11))
                for i in range(n + 1):
                    t = i / n
                    if a2 - a1 > b2 - b1: at.tube([(a1 + (a2 - a1) * t, b1 - .012, c), (a1 + (a2 - a1) * t, b1 - .004, c + .055), (a1 + (a2 - a1) * t, b2 + .004, c + .055), (a1 + (a2 - a1) * t, b2 + .012, c)], .0035, cage, 6, .015)
                    else: at.tube([(a1 - .012, b1 + (b2 - b1) * t, c), (a1 - .004, b1 + (b2 - b1) * t, c + .055), (a2 + .004, b1 + (b2 - b1) * t, c + .055), (a2 + .012, b1 + (b2 - b1) * t, c)], .0035, cage, 6, .015)
                for q in ((b1 + b2) / 2,) if a2 - a1 > b2 - b1 else ((a1 + a2) / 2,):
                    at.cyl(*(((a1, q, c + .055), (a2, q, c + .055)) if a2 - a1 > b2 - b1 else ((q, b1, c + .055), (q, b2, c + .055))), .0035, cage, 6)
        self.lamps.append(dict(kind="room", p=tuple(at((a1 + a2) / 2, (b1 + b2) / 2, c + depth)), d=tuple(at.n), radius=round(max(a2 - a1, b2 - b1) / 2, 3), finish=mat, power=klm, cone=160, label=label, body=k.body, room=self.room, circuit=circuit, u=tuple(at.u), w=round(a2 - a1, 3), h=round(b2 - b1, 3)))

    # ---------------------------------------------------------------- joinery
    def pull(self, at, a, b, w, c=0.0, mat="csteel", upright=False):
        """A bent bar a glove can get behind."""
        with self.k.on(tier=1):
            e = (0, w / 2) if upright else (w / 2, 0)
            at.tube([(a - e[0], b - e[1], c), (a - e[0], b - e[1], c + .032), (a + e[0], b + e[1], c + .032), (a + e[0], b + e[1], c)], .0065, mat, 8, .014)
        with self.k.on(tier=0):
            for s in (-1, 1): at.lathe((a + s * e[0], b + s * e[1], c), (0, 0, 1), [(0, 0), (.012, 0), (.012, .003), (0, .004)], mat, 12, r=0)

    def chest(self, name, at, a1, a2, b1, b2, d, mat, cols, front=None, t=.016, pull="csteel", inner="trim", tier=2, top=True):
        """A cupboard: carcass, then one front to a cell. cols is [(width share, [(height share, kind, label), ...]), ...] from the left and from the bottom."""
        k, front = self.k, front or mat
        g = .0035
        with k.on(tier=tier, r=.003):
            at.box(a1, a1 + t, b1, b2, -d, -.021, mat); at.box(a2 - t, a2, b1, b2, -d, -.021, mat); at.box(a1 + t, a2 - t, b1, b1 + t, -d, -.021, mat)
            if top: at.box(a1 + t, a2 - t, b2 - t, b2, -d, -.021, mat)
        with k.on(tier=1, r=0): at.box(a1 + t, a2 - t, b1 + t, b2 - t, -d, -d + .010, inner)
        if k.lod >= 2:                           # from outside the ship a cupboard is a box
            at.box(a1, a2, b1, b2, -.021, 0, front, 0)
        W, a, n = sum(c[0] for c in cols), a1, 0
        for i, (share, rows) in enumerate(cols):
            e = a + (a2 - a1) * share / W
            if i:
                with k.on(tier=1, r=.002): at.box(a - t / 2, a + t / 2, b1 + t, b2 - t, -d + .010, -.021, mat)
            H, b = sum(r[0] for r in rows), b1
            for j, r in enumerate(rows):
                f = b + (b2 - b1) * r[0] / H
                if j:
                    with k.on(tier=1, r=.002): at.box(a + (t if not i else t / 2), e - (t if i == len(cols) - 1 else t / 2), b - t / 2, b + t / 2, -d + .010, -.021, mat)
                n += 1; self.front(f"{name} {n}", at, a + g, e - g, b + g, f - g, d - .012, r[1], r[2] if len(r) > 2 else "", r[3] if len(r) > 3 else front, pull, inner, t)
                b = f
            a = e

    def front(self, name, at, a1, a2, b1, b2, d, kind, label, mat, pull, inner, t):
        k, w, h = self.k, a2 - a1, b2 - b1
        if kind == "open": return
        face = lambda: at.box(a1, a2, b1, b2, -.018, 0, mat, .004)
        if k.lod >= 2: return
        if kind == "blank":
            with k.on(tier=1): face()
            return at.bolts([(a1 + .02, b1 + .02), (a2 - .02, b1 + .02), (a1 + .02, b2 - .02), (a2 - .02, b2 - .02)], 0, .005)
        if at(0, b1, 0).z - (DECK if at.o.y < 7.7 and at.o.x > 0 or at.o.y < 7.6 else CAB) < .45: k.wear("cargo", at(a1 + .02, b1 + .03, 0), at(a2 - .02, b1 + .03, 0), .07, .6, body=name)      # toes
        cx, cy, pw = (a1 + a2) / 2, (b1 + b2) / 2, min(.17, w * .45)
        if kind == "drawer":
            y = b2 - min(.055, h * .32); out = round(d * .82, 3)
            self.part(name, at(cx, cy, 0), "slide", at.n, 0, out, at(cx, y, .03), "Open " + (label or "drawer"))
            with k.on(body=name, tier=1):
                face(); self.pull(at, cx, y, pw, 0, pull)
                e = t + .004; s1, s2, z1, z2 = a1 + e, a2 - e, b1 + t * .5 + .010, b1 + max(.05, h * .72)
                with k.on(r=0):
                    at.box(s1, s1 + .006, z1, z2, -d + .012, -.018, inner); at.box(s2 - .006, s2, z1, z2, -d + .012, -.018, inner); at.box(s1, s2, z1, z1 + .005, -d + .012, -.018, inner); at.box(s1, s2, z1, z2, -d + .012, -d + .018, inner)
        else:
            left = kind in ("doorL",); flap, drop = kind == "flap", kind == "drop"
            if flap: piv, ax, grip = (cx, b2, 0), at.u * -1, (cx, b1 + .045, .03)
            elif drop: piv, ax, grip = (cx, b1, 0), at.u, (cx, b2 - .045, .03)
            elif left: piv, ax, grip = (a1, cy, 0), at.v * -1, (a2 - .045, cy, .03)
            else: piv, ax, grip = (a2, cy, 0), at.v, (a1 + .045, cy, .03)
            self.part(name, at(*piv), "hinge", ax, 0, 88 if drop else 86 if flap else 100, at(*grip), "Open " + (label or "locker"))
            with k.on(body=name, tier=1):
                face()
                self.pull(at, grip[0], grip[1], min(.14, h * .4) if not (flap or drop) else pw, 0, pull, not (flap or drop))
                with k.on(tier=0, r=.002):       # shallow pressed frame, so a door is not a plain card
                    m = .035
                    if w > .2 and h > .2 and not (flap or drop):
                        for q in ((a1 + m, a2 - m, b1 + m, b1 + m + .006), (a1 + m, a2 - m, b2 - m - .006, b2 - m), (a1 + m, a1 + m + .006, b1 + m, b2 - m), (a2 - m - .006, a2 - m, b1 + m, b2 - m)): at.box(*q, 0, .0025, mat, .001)
        if label and h > .07:
            with k.on(body=name, tier=0): at.text(label.upper(), a1 + .026, b1 + .022, .013, "cink" if mat in ("cream", "hliner") else "cmark", .001, 0)

    # ---------------------------------------------------------------- controls
    def plate(self, at, a, b, w, h, c=0.0, mat="panel", t=.018, r=.012, bolt=True, tier=1):
        """A panel standing off its wall."""
        with self.k.on(tier=tier, r=.003): at.slab(at.round(a, b, w, h, r), c, c + t, mat)
        if bolt: at.bolts([(a + i * (w / 2 - .014), b + j * (h / 2 - .014)) for i in (-1, 1) for j in (-1, 1)], c + t, .0045)

    def button(self, at, a, b, r=.014, mat="hand", name=None, label="", c=0.0):
        k = self.k
        with k.on(tier=0, r=.002): at.lathe((a, b, c), (0, 0, 1), [(r * 1.05, 0), (r * 1.45, 0), (r * 1.45, .006), (r * 1.05, .006)], "hsteel", 20, True)
        if name: self.part(name, at(a, b, c), "slide", at.n * -1, 0, .005, at(a, b, c + .012), label, "button")
        with k.on(tier=0, r=.002, body=name): at.lathe((a, b, c), (0, 0, 1), [(0, 0), (r, 0), (r, .012), (0, .013)], mat, 20)

    def toggle(self, at, a, b, name=None, label="", c=0.0, mat="csteel", s=1.0):
        k = self.k
        with k.on(tier=0, r=.001): at.lathe((a, b, c), (0, 0, 1), [(0, 0), (.0075 * s, 0), (.0075 * s, .004 * s), (.005 * s, .009 * s), (0, .009 * s)], mat, 12)
        if name: self.part(name, at(a, b, c + .006 * s), "hinge", at.u, 0, 36, at(a, b, c + .03 * s), label, "switch")
        q = at.turned(a, b, c + .006 * s, "u", 18)
        with k.on(tier=0, r=.001, body=name): q.lathe((0, 0, 0), (0, 0, 1), [(.0022 * s, 0), (.0040 * s, .022 * s), (.0025 * s, .026 * s), (0, .0265 * s)], mat, 10)

    def knob(self, at, a, b, r=.013, name=None, label="", c=0.0, mat="crubber"):
        k = self.k
        if name: self.part(name, at(a, b, c), "hinge", at.n, 0, 270, at(a, b, c + .02), label, "knob")
        with k.on(tier=0, r=.0015, body=name):
            at.lathe((a, b, c), (0, 0, 1), [(0, 0), (r * 1.15, 0), (r, .005), (r * .92, .020), (0, .020)], mat, 18); at.box(a - .001, a + .001, b, b + r * .85, c + .020, c + .0212, "cmark", 0)

    def dial(self, at, a, b, r, label, name=None, value=.5, c=0.0, face="cream", ink="cink"):
        """A needle that works without power. One full sweep is 240 degrees."""
        k = self.k
        with k.on(tier=1, r=.002):
            at.lathe((a, b, c), (0, 0, 1), [(0, 0), (r * 1.12, 0), (r * 1.12, .016), (r * .98, .022), (r * .98, .010), (0, .010)], "csteel", 32)
            at.lathe((a, b, c + .0101), (0, 0, 1), [(r * .97, 0), (0, .0002)], face, 32, r=0)
        with k.on(tier=0):
            for i in range(25):
                q = radians(210 - i * 10); l = .20 if i % 6 == 0 else .10
                p1, p2 = [(a + cos(q) * r * f, b + sin(q) * r * f) for f in (.90 - l, .90)]; w = r * (.028 if i % 6 == 0 else .014); d = (-sin(q) * w, cos(q) * w)
                k.poly([at(p1[0] - d[0], p1[1] - d[1], c + .0108), at(p2[0] - d[0], p2[1] - d[1], c + .0108), at(p2[0] + d[0], p2[1] + d[1], c + .0108), at(p1[0] + d[0], p1[1] + d[1], c + .0108)], ink if i < 20 else "hand")
            at.text(label, a, b - r * .45, r * .20, ink, c + .0110)
        n = name or label
        self.part("Needle " + n, at(a, b, c + .013), "hinge", at.n * -1, 0, 240, None, label, "needle", value=value)
        q = At(k, at(a, b, c + .0135), at.u * cos(radians(120)) + at.v * sin(radians(120)), at.u * -sin(radians(120)) + at.v * cos(radians(120)))
        with k.on(body="Needle " + n, tier=0, r=0):
            q.slab([(-.010, -r * .16), (.010, -r * .16), (.0022, r * .80), (-.0022, r * .80)] if r > .05 else [(-.0035, -r * .18), (.0035, -r * .18), (.0010, r * .80), (-.0010, r * .80)], 0, .0012, "hand"); q.lathe((0, 0, 0), (0, 0, 1), [(0, 0), (r * .09, 0), (r * .09, .003), (0, .003)], "crubber", 12)

    def display(self, name, at, a, b, w, h, page, c=0.0, bezel=.014, mat="panel", deep=.030, tier=1):
        """A screen with its labels and empty gauges printed in light. The game draws the values between them."""
        k = self.k
        with k.on(tier=tier, r=.004):
            o, i = at.round(a, b, w + 2 * bezel, h + 2 * bezel, .010), at.round(a, b, w, h, .004)
            k.loft([[at(*p, c) for p in o], [at(*p, c + deep) for p in o], [at(*p, c + deep) for p in i], [at(*p, c + deep - .006) for p in i]], mat, True)
        with k.on(tier=tier): k.poly([at(*p, c + deep - .0055) for p in i], "screen")
        s = At(k, at(a - w / 2, b - h / 2, c + deep - .0045), at.u, at.v)
        with k.on(group="Screens", tier=0): PAGES[page](s, w, h)
        self.screens.append(dict(name=name, page=page, p=tuple(s(w / 2, h / 2)), u=tuple(at.u), v=tuple(at.v), n=tuple(at.n), w=w, h=h, body=k.body, room=self.room))

    def rail(self, at, pts, r=.014, mat="hand", feet=True, bend=.05):
        """A grab rail with its feet. Paint is worn through where hands run."""
        with self.k.on(tier=1): at.tube(pts, r, mat, 10, bend)
        self.k.wear("touch", at(*lerp(V(pts[1]), V(pts[-2]), .06)), at(*lerp(V(pts[1]), V(pts[-2]), .94)), .05, 1)
        if feet:
            for p, q in ((pts[0], pts[1]), (pts[-1], pts[-2])): d = (V(q) - V(p)).normalized(); at.lathe(p, d, [(0, 0), (r * 2, 0), (r * 2, .006), (0, .007)], "hsteel", 14, r=0)

    # ---------------------------------------------------------------- loose things that are always there
    def bottle(self, at, a, b, r, h, mat="hand", c=0.0, bands=2):
        """A gas bottle standing in clips against its wall."""
        k = self.k; o = c + r + .025
        with k.on(tier=1, r=.004): at.lathe((a, b, o), (0, 1, 0), [(0, 0), (r * .8, 0), (r, r * .2), (r, h - r * .9), (r * .75, h - r * .28), (r * .3, h - .01), (r * .3, h + .03), (0, h + .03)], mat, 24)
        with k.on(tier=0, r=.002):
            at.lathe((a, b + h + .03, o), (0, 1, 0), [(0, 0), (r * .22, 0), (r * .30, .02), (r * .30, .05), (0, .052)], "hsteel", 14); at.cyl((a, b + h + .055, o), (a + r * .9, b + h + .055, o), .006, "hsteel", 8)
            for i in range(bands):
                y = b + h * (.25 + .45 * i); at.lathe((a, y, o), (0, 1, 0), [(r + .001, -.012), (r + .005, -.012), (r + .005, .012), (r + .001, .012)], "hgun", 24, True)
        with k.on(tier=1, r=.002):
            for i in range(bands): y = b + h * (.25 + .45 * i); at.box(a - r * .5, a + r * .5, y - .02, y + .02, c, c + .030, "hgun")

    def coil(self, at, a, b, w, h, mat, turns=5, r=.007, hook="hsteel", rnd=None):
        """Rope, strap or hose hung in loops on a hook."""
        k, rnd = self.k, rnd or random.Random(int(a * 977 + b * 131))
        with k.on(tier=1):
            for i in range(turns if k.lod == 0 else 1):                     # from the next room the loops are one thick hank
                q = [rnd.uniform(-1, 1) for _ in range(6)] if k.lod == 0 else [0] * 6; W, H = w / 2 * (1 - .05 * abs(q[0])), h * (1 - .10 * abs(q[1])); g = r if k.lod == 0 else r * 1.15 * turns ** .5; c = .020 + i * r * 1.6 if k.lod == 0 else .020 + turns * r * .8; o = b - .006 + .007 + g * .9
                at.tube([(a, o, c), (a + W * .45, b - .012, c), (a + W * .90, b - H * .25, c + .004 * q[2]), (a + W, b - H * .62, c + .006 * q[3]), (a + W * .45 * q[4] * .3, b - H, c + .006 * q[5]), (a - W, b - H * .62, c + .006 * q[2]), (a - W * .90, b - H * .25, c - .003 * q[3]), (a - W * .45, b - .012, c), (a, o, c)], g, mat, 7, None, 5)
            at.tube([(a, b - .02, -.012), (a, b - .006, .012), (a, b - .006, .04 + turns * r * 1.6), (a, b + .035, .055 + turns * r * 1.6)], .007, hook, 8, .012)

    def mug(self, p, mat="china", r=.040, h=.088, turn=0.0):
        k, p = self.k, V(p)
        with k.on(tier=0, r=.0015):
            k.lathe(p, Z, [(0, 0), (r * .8, 0), (r, .008), (r, h), (r - .004, h), (r - .004, .010), (0, .010)], mat, 22); q = Matrix.Rotation(turn, 3, "Z")
            k.tube([p + q @ V((r - .002, 0, h * .82)), p + q @ V((r + .026, 0, h * .74)), p + q @ V((r + .024, 0, h * .32)), p + q @ V((r - .002, 0, h * .24))], .0052, mat, 7, 4)

    def book(self, p, size, mat, yaw=0.0, paper="paper"):
        k, R = self.k, Matrix.Rotation(yaw, 3, "Z"); w, d, h = size; p = V(p)
        with k.on(tier=0, r=.0012): k.box(p + V((0, 0, h / 2)), (w - .006, d - .008, h - .005), paper, R, 0); k.box(p + V((0, 0, .0015)), (w, d, .003), mat, R); k.box(p + V((0, 0, h - .0015)), (w, d, .003), mat, R); k.box(p + R @ V((-w / 2 + .0015, 0, h / 2)), (.003, d, h), mat, R)

    def cushion(self, at, a1, a2, b1, b2, c1, c2, mat="hide", seams=0, r=.035, thread="belt"):
        """Stuffed panels sewn side by side."""
        n = seams + 1
        for i in range(n):
            if a2 - a1 >= b2 - b1: q = (a1 + (a2 - a1) * i / n, a1 + (a2 - a1) * (i + 1) / n, b1, b2)
            else: q = (a1, a2, b1 + (b2 - b1) * i / n, b1 + (b2 - b1) * (i + 1) / n)
            at.soft(*q, c1, c2, mat, r, .006)


# ---------------------------------------------------------------- what is printed on the screens
def _frame(s, w, h, title):
    s.text(title, .010, h - .020, .013, "teallight", 0, 0); s.rect(w / 2, h - .036, w - .016, .0012, "teallight", 0)


def _bar(s, x, y, w, h, m="teallight", t=.0012):
    for q in ((x + w / 2, y, w, t), (x + w / 2, y + h, w, t), (x, y + h / 2, t, h), (x + w, y + h / 2, t, h)): s.rect(*q, m, 0)


def page_load(s, w, h):
    """Four clamps round the spine, the hold beneath, all empty until the game fills them."""
    _frame(s, w, h, "LOAD"); c, u = w * .30, h - .05
    s.rect(c, u * .52, .006, u * .86, "teallight", 0)
    for i, (x, y) in enumerate(((1, 1), (-1, 1), (1, -1), (-1, -1))):
        bw, bh = w * .20, u * .34; _bar(s, c + x * w * .15 - bw / 2, u * .54 + y * u * .23 - bh / 2, bw, bh); s.text(str(i + 1), c + x * w * .15, u * .54 + y * u * .23, .020, "teallight", 0)
    s.text("TONNES", w * .62, u * .93, .010, "teallight", 0, 0); s.text("BALANCE", w * .62, u * .55, .010, "teallight", 0, 0); s.rect(w * .79, u * .42, w * .34, .0012, "teallight", 0); s.rect(w * .79, u * .42, .0012, .020, "teallight", 0)
    for i in range(4): _bar(s, w * .62 + i * w * .088, u * .06, w * .066, u * .24)


def page_ground(s, w, h):
    """Height, sink rate and slope: the three numbers of a landing."""
    _frame(s, w, h, "GROUND"); u = h - .05
    s.text("M", w * .52, u * .74, .014, "teallight", 0); s.text("M/S DOWN", w * .06, u * .40, .010, "teallight", 0, 0); s.text("SLOPE", w * .06, u * .12, .010, "teallight", 0, 0)
    for i in range(17): s.rect(w * (.90 if i % 4 else .885), u * (.06 + .055 * i), w * (.05 if i % 4 else .08), .0012, "teallight", 0)
    s.rect(w * .74, u * .5, .0012, u * .9, "teallight", 0)


def page_power(s, w, h):
    _frame(s, w, h, "POWER"); u = h - .05
    for i, n in enumerate(("CORE", "PORT", "STBD", "HEAT")): _bar(s, w * (.08 + .23 * i), u * .18, w * .13, u * .74); s.text(n, w * (.145 + .23 * i), u * .09, .0095, "teallight", 0)


def page_air(s, w, h):
    """The four rooms and the five openings between them, drawn as the ship lies."""
    _frame(s, w, h, "AIR"); u = h - .05
    x = [w * q for q in (.06, .46, .60, .94)]
    for a, b in zip(x, x[1:]): _bar(s, a, u * .34, b - a - .004, u * .34)
    _bar(s, x[2] + .012, u * .68, w * .10, u * .16)
    for a, b, n in ((x[0], x[1], "HOLD"), (x[1], x[2], "LOCK"), (x[2], x[3], "CABIN")): s.text(n, (a + b) / 2, u * .22, .0095, "teallight", 0)
    s.text("KPA", w * .06, u * .08, .0095, "teallight", 0, 0)


def page_rear(s, w, h):
    s.text("REAR", .008, h - .014, .010, "teallight", 0, 0)
    for q in (-1, 1): s.rect(w / 2 + q * w * .22, h * .16, .0012, h * .2, "teallight", 0)


def page_clock(s, w, h):
    s.text("SHIP TIME", .008, h - .012, .008, "teallight", 0, 0); s.text(":", w / 2, h * .4, .02, "teallight", 0)


PAGES = dict(load=page_load, ground=page_ground, power=page_power, air=page_air, rear=page_rear, clock=page_clock)
GLYPH[":"] = [[(2.0, 1.2), (2.0, 2.0)], [(2.0, 4.0), (2.0, 4.8)]]
