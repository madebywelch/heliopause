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
        self.faces = []
        self.touches, self.blocks, self.screens, self.plates, self.places, self.room = [], [], [], [], {}, ""

    # ---------------------------------------------------------------- registers
    @contextmanager
    def inside(self, group, room, body=""):
        """Everything drawn here belongs to one room. The game can hide a room by its group."""
        old = self.room, self.k.fasteners
        self.room, self.k.fasteners = room, group + " bolts" if " inside" in group else group          # HaulerSkin.Sheltered knows a room by that word or by its whole name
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

    def touchpad(self, name, at, a, b, fields, c=0.0):
        """A plate of dark glass that the game mounts here. Nothing is drawn: the wall stays flat and whole behind it."""
        self.plates.append(dict(name=name, body=self.k.body, room=self.room, p=tuple(at(a, b, c)), n=tuple(at.n), v=tuple(at.v), fields=list(fields)))

    def block(self, name, x1, x2, y1, y2, z1, z2, use="solid", body=None):
        self.blocks.append((name, x1, x2, y1, y2, z1, z2, self.k.body if body is None else body, use, self.room))

    def solid_face(self, name, at, width, height, back, front):
        """Thin fittings keep the frame and hinge of the face they protect."""
        corners = [at(x * width, y * height, front) for x, y in ((-.5, -.5), (.5, -.5), (.5, .5), (-.5, .5))]
        self.faces.append((name, corners, front - back, at(0, 0, back), self.k.body, self.room))

    # ---------------------------------------------------------------- lamps
    def strip(self, at, a1, a2, b1, b2, label, circuit, mat="cabinlamp", frame="trim", klm=1.0, depth=.022, cage=None, c=0.0, tier=2, group=None):
        """A flat lamp in a frame. Every switch has a group of glass of its own, which is the circuit unless group says another."""
        k = self.k; w = .010
        with k.on(tier=min(tier, 1), r=.003):
            for q in ((a1 - w, a2 + w, b1 - w, b1), (a1 - w, a2 + w, b2, b2 + w), (a1 - w, a1, b1, b2), (a2, a2 + w, b1, b2)): at.box(*q, c, c + depth, frame)
            at.box(a1, a2, b1, b2, c, c + depth * .4, frame, 0)
        with k.on(group="Lamps " + (group or circuit), tier=tier, r=.004): at.box(a1 + .002, a2 - .002, b1 + .002, b2 - .002, c + depth * .4 if k.lod < 2 else c, c + depth * .9, mat, .005)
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

    def chest(self, name, at, a1, a2, b1, b2, d, mat, cols, front=None, t=.016, pull="csteel", inner="trim", tier=2, top=True, swing=100):
        """A cupboard: carcass, then one front to a cell. cols is [(width share, [(height share, kind), ...]), ...] from the left and from the bottom. A third number says how far a drawer comes out."""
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
                # Two leaves where one would swing further than the room is wide
                m = (a + e) / 2; leaves = ((a + g, m - g / 2, "doorL"), (m + g / 2, e - g, "doorR")) if r[1] == "pair" else ((a + g, e - g, r[1]),)
                for p, q, kind in leaves: n += 1; self.front(f"{name} {n}", at, p, q, b + g, f - g, d - .012, kind, front, pull, inner, t, r[2] if len(r) > 2 else None, swing)
                b = f
            a = e

    def front(self, name, at, a1, a2, b1, b2, d, kind, mat, pull, inner, t, out=None, swing=100):
        k, w, h = self.k, a2 - a1, b2 - b1
        if kind == "open": return
        face = lambda: at.box(a1, a2, b1, b2, -.018, 0, mat, .004)
        if k.lod >= 2: return
        if kind == "blank":
            with k.on(tier=1): face()
            self.framed(at, a1 + .004, a2 - .004, b1 + .004, b2 - .004, 0, mat)
            return at.bolts([(a1 + .02, b1 + .02), (a2 - .02, b1 + .02), (a1 + .02, b2 - .02), (a2 - .02, b2 - .02)], .004, .005)
        if at(0, b1, 0).z - (DECK if at.o.y < 7.7 and at.o.x > 0 or at.o.y < 7.6 else CAB) < .45: k.wear("cargo", at(a1 + .02, b1 + .03, 0), at(a2 - .02, b1 + .03, 0), .07, .6, body=name)      # toes
        cx, cy, pw = (a1 + a2) / 2, (b1 + b2) / 2, min(.17, w * .45)
        if kind == "drawer":
            y = b2 - min(.055, h * .32); out = out or round(d * .82, 3)
            self.part(name, at(cx, cy, 0), "slide", at.n, 0, out, at(cx, y, .03), "Open drawer")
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
            self.part(name, at(*piv), "hinge", ax, 0, 88 if drop else 86 if flap else swing, at(*grip), "Open locker")
            with k.on(body=name, tier=1):
                face()
                self.pull(at, grip[0], grip[1], min(.14, h * .4) if not (flap or drop) else pw, 0, pull, not (flap or drop))
        if w > .2 and h > .13:                   # stiles and rails, so a front has a thickness and is not a plain card
            with k.on(body=name): self.framed(at, a1 + .004, a2 - .004, b1 + .004, b2 - .004, 0, mat)

    def framed(self, at, a1, a2, b1, b2, c, mat, w=.026, t=.004, r=.002):
        """Stiles and rails proud of a flat sheet, so that a door or a cover has a thickness."""
        with self.k.on(tier=1, r=r):
            for q in ((a1, a1 + w, b1, b2), (a2 - w, a2, b1, b2), (a1 + w - .001, a2 - w + .001, b1, b1 + w), (a1 + w - .001, a2 - w + .001, b2 - w, b2)): at.box(*q, c - .002, c + t, mat)

    # ---------------------------------------------------------------- controls
    def plate(self, at, a, b, w, h, c=0.0, mat="panel", t=.018, r=.012, bolt=True, tier=1):
        """A panel standing off its wall."""
        with self.k.on(tier=tier, r=.003): at.slab(at.round(a, b, w, h, r), c, c + t, mat)
        if bolt: at.bolts([(a + i * (w / 2 - .014), b + j * (h / 2 - .014)) for i in (-1, 1) for j in (-1, 1)], c + t, .0045)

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

    # ---------------------------------------------------------------- upholstery
    def padding(self, at, a1, a2, rows, c):
        """Stuffed panels one above the other, held by a flat steel frame."""
        for b1, b2 in zip(rows, rows[1:]): at.soft(a1 + .012, a2 - .012, b1 + .010, b2 - .010, c - .010, c + .034, "quilt", .020, .008)
        for q in ((a1 - .012, a1 + .012, rows[0], rows[-1]), (a2 - .012, a2 + .012, rows[0], rows[-1]), (a1, a2, rows[0] - .012, rows[0] + .010), (a1, a2, rows[-1] - .010, rows[-1] + .012)): at.box(*q, c - .002, c + .012, "hgun")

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


PAGES = dict(load=page_load, ground=page_ground, power=page_power, air=page_air, rear=page_rear)
