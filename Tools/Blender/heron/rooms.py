"""The rooms of the Heron, drawn with the Dray's joinery so both ships come from one yard.

Aft to fore: the crane seat that looks back at the load, the ladder to the bunk in the neck, a bench to port, store and air lock to
starboard, the pilot's seat. The owner's rules for ships hold here: nothing that cannot be used, no labels, no dead instruments."""
import sys
from pathlib import Path
HERE = Path(__file__).resolve().parent; sys.path.append(str(HERE.parent / "dray")); sys.dont_write_bytecode = True
import size
import plan
FLOOR, HEAD_Z = 2.45, 4.80
plan.CAB, plan.CREW_CEIL, plan.SEAT, plan.EYE = FLOOR, HEAD_Z, (0.0, 14.05), (0.0, 14.22, FLOOR + 1.24)
import numpy as np
from math import *
from mathutils import Matrix, Vector as V
from fitout import *
from cockpit import CabRoom

LOCK = dict(y=(9.02, 10.46), door=(9.33, 10.11), x=.46)                         # wall toward the aisle, and the opening in it
STORE = dict(x=(.48, .56), y=(7.42, 8.96), door=(7.45, 8.20), slide=.74)


class Rooms(CabRoom):
    """What stands beside each seat is drawn in the seat's own frame: the Dray's, with the pilot at Y 14.05 looking ahead."""
    def desk(self, crane):
        """Two consoles. The crane seat has the buttons of the load, both have the lever of the legs."""
        k, z = self.k, FLOOR; y0, y1 = 13.95, 14.90
        for s, n in ((1, "starboard"), (-1, "port")):
            x0, x1 = s * .475, s * .93
            with k.on(tier=2, r=.008): k.prism([(y0, z), (y1, z), (y1, z + .495), (y0, z + .455)], "x", x0, x1, "trim")
            with k.on(tier=2, r=.005): k.prism([(y0, z), (y1, z), (y1, z + .45), (y0, z + .41)], "x", x1 + s * .003, s * 1.45, "trim")
            with k.on(tier=1, r=.004): k.prism([(y0 + .05, z + .10), (y1 - .05, z + .10), (y1 - .05, z + .42), (y0 + .05, z + .38)], "x", x0 - s * .004, x0, "panel")
            self.block(f"Console {n}", min(x0, s * 1.45), max(x0, s * 1.45), y0, y1, z, z + .53)
            t = At(k, (s * 1.185, y0, z + .4115), X, V((0, y1 - y0, .04)))
            with k.on(tier=1, r=.004): t.box(-.19, .19, .10, .86, 0, .008, "trim")
        slope = V((0, y1 - y0, .04)).normalized(); L = hypot(y1 - y0, .04); a, b = (At(k, (s * .702, y0, z + .456), X, slope) for s in (-1, 1))
        for q in (a, b):
            with k.on(tier=1, r=.003): q.box(-.215, .215, .02, L - .02, 0, .006, "panel")
        a, b = a.turned(0, -.09, 0, "n", 0), b.turned(0, -.09, 0, "n", 0)
        with k.on(tier=1, r=.002): a.box(-.125, -.085, .535, .650, .006, .011, "cvoid")
        G = self.part("Leg lever", a(-.105, .592, -.010), "hinge", a.u, -26, 26, a(-.105, .592, .11), "Landing legs", "lever")
        with k.on(body=G, tier=1, r=.002): a.cyl((-.105, .592, .004), (-.105, .592, .095), .006, "csteel", 12); a.lathe((-.119, .592, .105), (1, 0, 0), [(0, 0), (.020, 0), (.024, .006), (.024, .022), (.020, .028), (0, .028)], "crubber", 24)
        if not crane: return
        # One round button lands her over the load or its place. Its lamp is lit while the four feet are free
        self.press(a, "Land", -.105, .79, .030, "chand", "Land over the load"); self.lamp_dot(a, .02, .79, .016, "Feet")
        for x, t, m, l in ((-.095, "Take", "chand", "Hold to take the load"), (.095, "Set down", "cream", "Hold to set it down")):
            with k.on(tier=1, r=.003): b.box(x - .072, x + .072, .700, .822, .006, .012, "cvoid")
            K_ = self.part(t, b(x, .76, .012), "slide", b.n * -1, 0, .008, b(x, .76, .035), l, "button")
            with k.on(body=K_, tier=1, r=.006): b.box(x - .062, x + .062, .710, .812, .010, .030, m, .008)
        for i in range(4): self.lamp_dot(b, -.105 + .07 * i, .625, .011, f"Pin {i + 1}")
        # The button that drops the load lies under a lid
        D = self.part("Drop lid", b(0, .525, .012), "hinge", b.u, 0, 105, b(0, .39, .05), "Lift the guard", "lid")
        with k.on(body=D, tier=1, r=.005): b.box(-.075, .075, .375, .515, .024, .046, "chand", .008); [b.box(q, q + .010, .375, .515, .008, .030, "chand", .002) for q in (-.075, .065)]
        self.press(b, "Drop", 0, .445, .026, "strap", "Drop the load", .008)

    def press(self, at, name, a, b, r, mat, label, c=.006):
        with self.k.on(tier=1, r=.002): at.lathe((a, b, c), (0, 0, 1), [(r * 1.08, 0), (r * 1.45, 0), (r * 1.38, .006), (r * 1.08, .006)], "csteel", 28, True)
        K_ = self.part(name, at(a, b, c), "slide", at.n * -1, 0, .005, at(a, b, .03), label, "button")
        with self.k.on(body=K_, tier=1, r=.002): at.lathe((a, b, c), (0, 0, 1), [(0, 0), (r, 0), (r, .008), (r * .85, .012), (0, .013)], mat, 28)

    def lamp_dot(self, at, a, b, r, name, c=.006):
        with self.k.on(tier=1, r=.001): at.lathe((a, b, c), (0, 0, 1), [(r, 0), (r * 1.35, 0), (r * 1.3, .004), (r, .004)], "csteel", 20, True)
        with self.k.on(tier=1, r=0): at.lathe((a, b, c), (0, 0, 1), [(0, 0), (r, 0), (r * .8, .003), (0, .004)], "pin lamp" if name.startswith("Pin") else "feet lamp", 20)

    def glass(self, name, at, a, b, w, h, page):
        """A screen. The game draws what is true at that moment, and it is dark while the ship is."""
        k, c, deep, e = self.k, -.016, .024, .012
        with k.on(tier=1, r=.004):
            o, i = at.round(a, b, w + 2 * e, h + 2 * e, .010), at.round(a, b, w, h, .004)
            k.loft([[at(*p, c) for p in o], [at(*p, c + deep) for p in o], [at(*p, c + deep) for p in i], [at(*p, c + deep - .010) for p in i]], "trim", True)
        with k.on(tier=1): k.poly([at(*p, c + deep - .0055) for p in i], "screen")
        self.screens.append(dict(name=name, page=page, p=tuple(at(a, b, c + deep - .0045)), u=tuple(at.u), v=tuple(at.v), w=w, h=h, body=k.body))

    def station(self, pages):
        """Tilted screens under the panes, as on the Dray, at the same reach."""
        k, E = self.k, V(plan.EYE)
        for s, n, two in ((-1, "port", pages[0]), (1, "starboard", pages[1])):
            p = V((s * .745, 15.02, FLOOR + .545)); nn = (E - p).normalized(); u = Z.cross(nn).normalized(); f = At(k, p, u, nn.cross(u))
            with k.on(tier=2, r=.010): f.slab(f.round(0, .004, .555, .305, .030), -.055, -.012, "panel")
            if len(two) == 1: self.glass(f"Screen {n}", f, 0, .012, .520, .270, two[0])
            else: [self.glass(f"Screen {n} {i + 1}", f, -.133 + .266 * i, .022, .232, .212, g) for i, g in enumerate(two)]
            with k.on(tier=1, r=.004): a = f(0, -.08, -.055); q = V((s * .70, 14.885, FLOOR + .38)); k.tube([a, a - f.n * .06, q + V((0, .06, 0)), q], .020, "trim", 12, bend=.04); k.box(q + V((0, .012, 0)), (.10, .022, .10), "trim")


def shell(r):
    """Floor, ceiling, walls and what stands along them. In the ship's own frame."""
    k, z = r.k, FLOOR; hx0, hx1, hy0, hy1 = size.BUNK["hatch"]; bz = size.BUNK["z"]; TOP = HEAD_Z
    with k.on(tier=2, r=.004):
        k.span(-1.40, 1.40, 6.30, 12.02, z - .03, z, "lino"); k.span(-1.38, 1.38, 6.30, 12.02, z - .20, z - .035, "trim"); k.span(-1.30, 1.30, 6.27, 6.31, z - .006, z + .006, "csteel"); k.span(-1.2, 1.2, 12.0, 12.04, z - .006, z + .006, "csteel")
        for a, c in ((6.02, hy0 - .02), (hy1 + .02, 9.62), (9.64, 11.18)): k.span(-1.24, 1.24, a, c, TOP + .001, TOP + .016, "quilt")
        k.span(-1.24, hx0 - .04, hy0, hy1, TOP, TOP + .016, "quilt"); k.span(hx1 + .04, 1.24, hy0, hy1, TOP, TOP + .016, "quilt")
        for q in ((hx0 - .04, hx1 + .04, hy0 - .04, hy0 + .004), (hx0 - .04, hx1 + .04, hy1 - .004, hy1 + .036), (hx0 - .04, hx0 + .004, hy0, hy1), (hx1 - .004, hx1 + .04, hy0, hy1)): k.span(*q, TOP - .02, bz + .005, "sage")
    with k.on(tier=2, r=.003): k.span(-1.690, -1.676, 7.46, 10.50, z, 4.66, "cream")
    with k.on(tier=1, r=.003): k.span(-1.676, -1.664, 7.46, 10.50, z, z + .12, "trim")
    lock(r); store(r); bench(r); bunk(r)
    # The ladder stands under the port edge of the hatch and leaves 80 cm free beside it. Rails and steps of ash
    lx, ly = hx0 + .05, (hy0 + hy1) / 2
    for y in (ly - .27, ly + .27):
        with k.on(tier=2, r=.004): k.beam((lx - .10, y, z), (lx, y, bz + .02), .032, .075, "oak", X)
    for i in range(9):
        t = (i + 1) / 10.0
        with k.on(tier=2, r=.004): k.box(V((lx - .10 + .10 * t, ly, z + .02 + (bz - z) * t)), (.11, .52, .024), "oak")
    r.block("Ladder", lx - .14, lx + .04, ly - .31, ly + .31, z, bz, "ladder")
    up = At(k, (0, 0, TOP), Y, X)
    for y1_, y2_, x_ in ((8.45, 9.05, -.35), (9.75, 10.35, -.35), (6.45, 6.85, -.62), (6.45, 6.85, .62)): r.strip(up, y1_, y2_, x_ - .04, x_ + .04, "Cabin", "cabin", "cabinlamp", "trim", 1.0, .018)
    r.strip(up, 9.55, 9.90, 1.02, 1.10, "Lock", "lock", "cabinlamp", "trim", 1.0, .018); r.strip(At(k, (0, size.BUNK["y"][0] - .042, bz + .80), -X, Z), -.16, .16, -.02, .02, "Bunk", "bunk", "cabinlamp", "trim", .50, .016)
    r.rail(At(k, (.18, 0, TOP), Y, X), [(8.45, 0, 0), (8.45, 0, .10), (10.3, 0, .10), (10.3, 0, 0)], .015, "chand")          # to hold on to along the aisle


def lock(r):
    """A room of 1.3 by 1.4 m for two suits. The ship's skin is its outer wall."""
    k, z = r.k, FLOOR; (y0, y1), (d0, d1), x, TOP = LOCK["y"], LOCK["door"], LOCK["x"], HEAD_Z
    with k.on(tier=2, r=.004):
        # One header with a 12 mm rebate behind both jambs.
        left, right = d0 - .012, d1 + .012
        k.prism([(y0, z), (left, z), (left, z + 2.05), (right, z + 2.05), (right, z), (y1, z), (y1, TOP), (y0, TOP)], "x", x, x + .06, "cream")
        k.span(x, 1.80, y1, y1 + .06, z, TOP, "cream"); k.span(x + .005, 1.80, y0 - .025, y0 - .002, z, TOP, "hrib"); k.span(x + .06, 1.72, y0, y1, z, z + .012, "grip")
        for a, b in ((d0 - .05, d0), (d1, d1 + .05)): k.span(x - .015, x + .075, a, b, z, z + 2.09, "chand")
        k.span(x - .015, x + .075, d0 - .05, d1 + .05, z + 2.04, z + 2.09, "chand")
        k.span(x - .050, x - .012, d0 - .05, 10.86, z + 2.091, z + 2.15, "trim"); k.span(x - .050, x, 10.80, 10.86, z + 2.10, TOP, "trim")                        # the rail its door hangs on
    # The leaf slides ahead along the wall on the aisle side. Its window shows who is in the lock.
    # Shut, it laps both jambs by 30 mm: with 10 mm the rounded edges left a sight line through the running gap.
    # It slides 20 mm further for that, so the open doorway stays as wide.
    lap = .03
    D = r.part("Lock door", (x - .030, (d0 + d1) / 2, z + 1.0), "slide", Y, 0, .69 + lap, None, "Lock door", "door"); a, b = d0 + .23, d1 - .23
    with k.on(body=D, tier=2, r=.004): [k.span(x - .052, x - .0155, *q, "hteal") for q in ((d0 - lap, a, z + .02, z + 2.09), (b, d1 + lap, z + .02, z + 2.09), (a, b, z + .02, z + 1.18), (a, b, z + 1.62, z + 2.09))]; k.span(x - .038, x - .032, a - .01, b + .01, z + 1.17, z + 1.63, "glass")
    w = At(k, (x - .052, (d0 + d1) / 2, z), -Y)
    with k.on(body=D, tier=1, r=.004): [w.box(*q, -.033, .008, "trim") for q in ((-.185, -.155, 1.155, 1.645), (.155, .185, 1.155, 1.645), (-.155, .155, 1.155, 1.185), (-.155, .155, 1.615, 1.645))]; r.pull(w, -.27, 1.05, .26, 0, "chand", True)
    for n, *q in (("Lock wall aft of the door", x, x + .06, y0, d0, z, TOP), ("Lock wall ahead of the door", x, x + .06, d1, y1, z, TOP), ("Lock wall over the door", x, x + .06, d0, d1, z + 2.04, TOP), ("Lock forward wall", x, 1.70, y1, y1 + .06, z, TOP), ("Lock aft wall", x, 1.72, y0 - .02, y0, z, TOP)): r.block(n, *q)
    r.block("Lock door leaf", x - .052, x - .018, d0 - lap, d1 + lap, z + .02, z + 2.09, body=D)


def store(r):
    """A small room behind a sliding door, with plain lockers and a lamp."""
    k, z = r.k, FLOOR; (x0, x1), (y0, y1), (d0, d1), TOP, head = STORE["x"], STORE["y"], STORE["door"], HEAD_Z, FLOOR + 2.0
    with k.on(tier=2, r=.003):
        for a, b in ((x0, x0 + .014), (x1 - .014, x1)): k.span(a, b, y0 - .06, d0, z, TOP, "cream"); k.span(a, b, d1, y1 + .04, z, TOP, "cream"); k.span(a, b, d0, d1, head, TOP, "cream")
        k.span(x0 + .003, 1.72, y0 - .05, y0, z, TOP, "cream"); k.span(x1, 1.70, y0 + .004, y1, z, z + .006, "lino")
        k.span(x1 - .004, 1.70, y1 - .31, y1 - .002, z, z + .064, "trim"); k.span(x1 - .005, 1.72, y1 - .33, y1 - .002, z + .06, TOP + .01, "sage")                    # tall, across the fore end
        k.span(1.38, 1.73, y0 + .002, y1 - .332, z + .003, z + .922, "sage"); k.span(1.60, 1.80, y0 - .002, y0 + .085, z + .94, TOP, "cream"); k.span(1.36, 1.74, y0 + .002, y1 - .331, z + .92, z + .95, "oak")          # low, under the skin
    with k.on(tier=1, r=.003):
        for y, e in ((d0 - .02, d0), (d1, d1 + .02)): k.span(x0 - .008, x0, y, e, z, head + .02, "trim"); k.span(x1, x1 + .008, y, e, z, head + .02, "trim")
        k.span(x0 - .008, x0, d0, d1, head, head + .02, "trim"); k.span(x1, x1 + .008, d0, d1, head, head + .02, "trim"); k.span(x0, x1, d0, d1, z, z + .006, "csteel")
    D = r.part("Store door", ((x0 + x1) / 2, (d0 + d1) / 2, z + 1.0), "slide", Y, 0, STORE["slide"], None, "Store door", "door")
    with k.on(body=D, tier=2, r=.004): k.span(x0 + .027, x1 - .027, d0 - .012, d1 + .012, z + .010, head + .015, "sage")
    with k.on(body=D, tier=1, r=.002):
        for x, u in ((x0 + .027, -Y), (x1 - .027, Y)): q = At(k, (x, (d0 + d1) / 2, z), u); s = 1 if u == Y else -1; q.slab(q.round(-s * .23, 1.10, .11, .26, .03), 0, .004, "cvoid"); q.box(-s * .23 - .010, -s * .23 + .010, 1.0, 1.2, 0, .005, "csteel")
    for n, *q in (("Store wall aft of the door", x0, x1, y0 - .06, d0, z, TOP), ("Store wall ahead of the door", x0, x1, d1, y1 + .06, z, TOP), ("Store wall over the door", x0, x1, d0, d1, head, TOP), ("Store aft wall", x0, 1.74, y0 - .06, y0, z, TOP), ("Store locker", x1, 1.72, y1 - .33, y1, z, TOP), ("Store low locker", 1.36, 1.74, y0, y1 - .33, z, z + .95)): r.block(n, *q)
    r.block("Store door leaf", x0 + .027, x1 - .027, d0 - .012, d1 + .012, z, head, body=D)
    r.strip(At(k, (0, 0, TOP), Y, X), 7.98, 8.38, 1.04, 1.12, "Store", "toilet", "cabinlamp", "trim", .6, .018)


def bench(r):
    """A plain bench of ash on closed cupboards with a lamp over it. The electronics will find their place here."""
    k, z = r.k, FLOOR; y0, y1 = 8.16, 10.41
    with k.on(tier=2, r=.004):
        k.span(-1.68, -1.10, y0 + .03, y1 - .03, z, z + .074, "trim"); k.span(-1.682, -1.05, y0 + .01, y1 - .01, z + .07, z + .862, "hteal"); k.span(-1.70, -1.02, y0, y1, z + .86, z + .90, "oak")
        k.span(-1.69, -1.40, y0 + .20, y1 - .20, 4.12, 4.15, "trim")
        k.span(-1.68, -1.10, 7.46, 8.12, z, z + .064, "trim"); k.span(-1.68, -1.06, 7.45, 8.13, z + .06, z + 1.022, "sage"); k.span(-1.70, -1.04, 7.44, 8.14, z + 1.02, z + 1.05, "oak")
    with k.on(tier=1, r=.002): [k.span(-1.0495, -1.0475, y - .003, y + .003, z + .09, z + .84, "cvoid") for y in (8.91, 9.66)]
    r.strip(At(k, (0, 0, 4.12), Y, X), y0 + .35, y1 - .35, -1.56, -1.48, "Bench", "bench", "cabinlamp", "trim", 1.0, .018)
    r.block("Bench", -1.75, -1.02, y0, y1, z, z + .90); r.block("Crew locker", -1.75, -1.04, 7.44, 8.14, z, z + 1.05); r.block("Shelf over the bench", -1.72, -1.40, y0 + .2, y1 - .2, 4.09, 4.15)


def bunk(r):
    """One lies with the head to the hatch, between two round windows, and can sit up in the aft half."""
    k = r.k; hx0, hx1, hy0, hy1 = size.BUNK["hatch"]; bz = size.BUNK["z"]; y0, y1 = size.BUNK["y"]; W = size.BUNK["half"]
    with k.on(tier=2, r=.006): k.span(-W, W, y0 - .006, y1, bz - .03, bz, "trim"); k.span(-W, W, y0 - .03, y0, bz - .03, bz + .34, "sage"); [k.span(s * W, s * (W - .03), y0, hy1, bz, bz + .16, "oak") for s in (-1, 1)]
    # Seat the floor 4 mm under both sides of the 40 mm hatch surround.
    with k.on(tier=2, r=.004): k.span(-W, hx0 - .036, y1, hy1, bz - .03, bz, "trim"); k.span(hx1 + .036, W, y1, hy1, bz - .03, bz, "trim"); k.span(-W, W, hy1, hy1 + .03, bz - .10, bz + .30, "sage")
    with k.on(tier=2, r=.006): k.soft((0, (y0 + y1) / 2 - .01, bz + .067), (1.05, y1 - y0 - .06, .136), "linen", .05); k.soft((0, y0 + .72, bz + .145), (1.09, 1.32, .035), "blanket", .016); k.soft((0, y1 - .22, bz + .185), (.62, .34, .11), "linen", .05)
    r.block("Bunk", -.54, .54, y0, y1, bz, bz + .16); r.block("Bunk floor port", -W, hx0, y0, hy1, bz - .06, bz, "floor"); r.block("Bunk floor starboard", hx1, W, y0, hy1, bz - .06, bz, "floor"); r.block("Bunk floor", hx0, hx1, y0, hy0, bz - .06, bz, "floor")
    r.block("Ceiling port", -1.55, hx0, 6.0, 11.2, HEAD_Z, HEAD_Z + .05, "ceiling"); r.block("Ceiling starboard", hx1, 1.55, 6.0, 11.2, HEAD_Z, HEAD_Z + .05, "ceiling"); r.block("Ceiling aft", hx0, hx1, 6.0, hy0, HEAD_Z, HEAD_Z + .05, "ceiling"); r.block("Ceiling fore", hx0, hx1, hy1, 11.2, HEAD_Z, HEAD_Z + .05, "ceiling")


# What a hand moves in the game. The two seats are drawn by one hand, so the crane's things get a name of their own.
MOVING = {"Store door", "Lock door", "Pilot seat", "Take", "Set down", "Land", "Drop", "Drop lid", "Leg lever"}
OUT, LAMPS, SCREENS, BODIES, TOUCH, BLOCKS = [], [], [], {}, [], []
T, HALF = Matrix.Translation, Matrix.Rotation(pi, 4, "Z")
PILOT = T((0, 11.00 - 14.05, 0)); CRANE = T((0, 7.02 + 14.05, 0)) @ HALF
PROPS = {"paper", "cmark", "cink", "line", "hink"}                              # charts in the seat's pocket and every letter


def draw(lod, fn, M=Matrix(), crane=False):
    """Draw something in its own frame, then set it into the Heron."""
    r = Rooms(lod); r.k.body = ""
    with r.inside("Heron", "Heron"): fn(r)
    R, off = np.array(M)[:3, :3], np.array(M)[:3, 3]; at = lambda p: tuple(R @ np.array(p, float) + off); way = lambda d: tuple(R @ np.array(d, float))
    def home(b):
        while b and b not in MOVING: b = r.bodies[b]["parent"]
        return b
    call = lambda b: "" if not b else ("Crane seat" if b == "Pilot seat" else "Crane leg lever" if b == "Leg lever" else b) if crane else b
    for (group, body, fin), parts in r.k.out.items():
        if fin in PROPS: continue
        P = np.concatenate([p for p, _ in parts]).astype("f8") @ R.T + off; N = np.concatenate([n for _, n in parts]).astype("f8") @ R.T
        OUT.append((call(home(body)), group, fin, P.reshape(-1, 3, 3), N.reshape(-1, 3, 3)))
    for n, b in r.bodies.items():
        if n in MOVING: BODIES[call(n)] = dict(kind=b["kind"], pivot=at(b["pivot"]), axis=way(b["axis"]), min=b["min"], max=b["max"], parent=call(home(b["parent"])))
    for q in r.screens: SCREENS.append(dict(name="Crane " + q["name"].lower() if crane else q["name"], page=q["page"], body=call(home(q["body"])), center=at(q["p"]), right=way(q["u"]), up=way(q["v"]), width=q["w"], height=q["h"]))
    for l in r.lamps:
        if l["kind"] == "room": LAMPS.append(dict(p=at(l["p"]), d=way(l["d"]), along=way(l["u"]), w=l["w"], h=l["h"], power=l["power"], label=l["label"]))
    for t in r.touches:
        if t["body"] in MOVING: TOUCH.append(dict(name=call(t["name"]), label=t["label"], body=call(t["body"]), grip=at(t["grip"])))
    for n, x1, x2, y1, y2, z1, z2, b, use, _ in r.blocks:
        a, c = at((x1, y1, z1)), at((x2, y2, z2)); BLOCKS.append(("Crane " + n.lower() if crane else n, *[f(a[k], c[k]) for k in range(3) for f in (min, max)], call(home(b)), use))


def all_of(lod=0):
    for q in (OUT, LAMPS, SCREENS, BODIES, TOUCH, BLOCKS): q.clear()
    draw(lod, shell)
    draw(lod, lambda r: (r.pilot_seat(), r.desk(False), r.station((("legs",), ("load",)))), PILOT)
    draw(lod, lambda r: (r.pilot_seat(), r.desk(True), r.station((("frame",), ("load", "legs")))), CRANE, True)
