"""Body parts that several animals share: eyes, ears, jaws, hoofed limbs and the
loose pieces that ride on the skin. Each takes its measurements from the species.
"""
import numpy as np

from sculpt import Shape, capsule, ellipsoid, path, smoothstep, spline, vec


def lerp(a, b, t):
    return tuple(np.array(a) + (np.array(b) - np.array(a)) * t)


def shift(a, x=0, y=0, z=0):
    return (a[0] + x, a[1] + y, a[2] + z)


def table(*rows):
    at, size = zip(*rows)
    return lambda v: np.interp(v, at, size)


def rgb(*c):
    return np.array(c, np.float32)


def mix(a, b, t):
    return a + (b - a) * np.asarray(t, np.float32)[:, None]


def plates(points, size, seed=3):
    """Irregular cells for scales and scutes. Returns the distance to the nearest
    edge and to the centre as shares of the cell size, and a random value for each cell."""
    lattice = np.random.default_rng(seed).uniform(.12, .88, (32, 32, 32, 3)).astype(np.float32)
    shade = np.random.default_rng(seed + 1).uniform(-1, 1, (32, 32, 32)).astype(np.float32)
    p = (points * vec(1, 1, 1) / size).astype(np.float32)
    base = np.floor(p).astype(int)
    first = np.full(len(p), 9, np.float32)
    second = first.copy()
    tone = np.zeros(len(p), np.float32)
    for c in range(27):
        cell = base + np.array([c // 9 - 1, c // 3 % 3 - 1, c % 3 - 1])
        k = cell & 31
        d = np.linalg.norm(cell + lattice[k[:, 0], k[:, 1], k[:, 2]] - p, axis=1)
        near = d < first
        second = np.where(near, first, np.minimum(second, d))
        tone = np.where(near, shade[k[:, 0], k[:, 1], k[:, 2]], tone)
        first = np.minimum(first, d)
    return second - first, first, tone


# Limbs of hoofed animals. A limb is a dict of joints from the girdle to the toe.

def front(s, part, limb, size, outer=1):
    """Scapula, humerus, forearm and cannon with the tendons that drive them."""
    arm(s, part, limb, size, outer)
    c, f = limb['carpus'], limb['fetlock']
    q = lambda r: r * size
    # Knee: a boxy joint with the accessory bone standing behind it.
    s.add(part, ellipsoid(shift(c, 0, .010, .004), (q(.0265), q(.036), q(.0275))), .016)
    s.add(part, capsule(shift(c, outer * .004, .020, -.022), shift(c, outer * .003, .006, -.027), q(.0095), q(.0085)), .012)
    cannon(s, part, c, f, size)


def arm(s, part, limb, size, outer=1):
    """Everything above the wrist. Paws and hooves hang from the same muscles."""
    k, h, e, c = (limb[n] for n in ('crest', 'shoulder', 'elbow', 'carpus'))
    q = lambda r: r * size
    s.add(part, capsule(k, h, q(.030), q(.040), .004, (1, .2, .3), .62), .045)
    s.add(part, capsule(shift(lerp(k, h, .12), outer * .012), shift(lerp(k, h, .80), outer * .024), q(.011), q(.015)), .022)  # Spine of the blade
    s.add(part, capsule(shift(lerp(k, h, .15), 0, 0, .035), shift(h, 0, .02, .008), q(.030), q(.036), .008), .025)  # Supraspinatus
    s.add(part, capsule(shift(lerp(k, h, .15), 0, -.02, -.045), shift(h, outer * .008, -.005, -.03), q(.034), q(.036), .008), .025)  # Infraspinatus
    s.add(part, ellipsoid(shift(h, outer * .010, -.004, .004), (q(.040), q(.046), q(.042))), .03)  # Point of the shoulder
    s.add(part, capsule(shift(lerp(k, h, .35), 0, -.055, -.115), shift(e, outer * .004, .022, -.024), q(.056), q(.034), .012), .035)  # Triceps, long head
    s.add(part, capsule(shift(h, outer * .012, -.030, -.040), shift(e, outer * .012, .010, .000), q(.042), q(.032), .006), .022)  # Triceps, lateral head
    s.add(part, capsule(h, e, q(.042), q(.036)), .03)
    s.add(part, capsule(shift(e, 0, .018, -.040), shift(e, 0, .004, -.030), q(.016), q(.018)), .018)  # Olecranon
    s.add(part, capsule(shift(e, outer * .008, -.010, .030), shift(lerp(e, c, .72), 0, 0, .008), q(.034), q(.016), .006), .014)  # Extensors
    s.add(part, capsule(shift(e, -outer * .006, -.015, -.006), shift(lerp(e, c, .78), 0, 0, -.010), q(.036), q(.015), .004), .014)  # Flexors
    s.add(part, capsule(e, c, q(.026), q(.0195)), .02)


def thigh(s, part, limb, size):
    """Pelvis and everything down to the middle of the shank."""
    h, e, c = (limb[n] for n in ('shoulder', 'elbow', 'carpus'))
    q = lambda r: r * size
    at = lambda x, y, z: shift(h, q(x), q(y), q(z))
    knee = lambda x, y, z: shift(e, q(x), q(y), q(z))
    s.add('trunk', capsule(at(.006, .098, .185), at(.028, .068, .200), q(.022), q(.020)), .035)  # Point of the hip
    s.add('trunk', capsule(at(-.054, .020, -.210), at(-.042, -.010, -.205), q(.024), q(.022)), .03)  # Point of the buttock
    s.add(part, ellipsoid(at(-.017, .015, .060), (q(.080), q(.105), q(.125)), ((1, 0, 0), (0, .9, -.4), (0, .4, .9))), .05)  # Gluteals
    s.add(part, capsule(at(.013, .030, .135), knee(0, .028, .006), q(.062), q(.046), .010), .04)  # Quadriceps
    s.add(part, capsule(at(-.017, 0, -.100), knee(.004, -.030, -.085), q(.068), q(.040), .012), .035)  # Biceps femoris
    s.add(part, capsule(at(-.042, -.020, -.175), knee(-.012, -.105, -.165), q(.044), q(.023), .010), .022)  # Semitendinosus
    s.add(part, capsule(at(-.062, -.045, -.060), knee(-.050, -.020, -.060), q(.060), q(.040)), .04)  # Adductors
    s.add(part, ellipsoid(knee(.004, .006, .012), (q(.034), q(.038), q(.033))), .02)  # Patella
    s.add(part, capsule(at(.038, -.035, .220), knee(-.010, .010, .020), q(.010), q(.016)), .05)  # Flank fold
    s.add(part, capsule(knee(.004, -.030, -.012), shift(lerp(e, c, .70), .002, 0, .012), q(.034), q(.0185), .007), .014)  # Tibial muscles
    s.add(part, capsule(knee(-.004, -.020, -.055), shift(lerp(e, c, .62), 0, .020, -.028), q(.042), q(.018), .010), .016)  # Gastrocnemius
    s.add(part, capsule(e, c, q(.028), q(.0215)), .022)


def hock(s, part, limb, size):
    """Heel bone, the tendon that pulls it and the skin between tendon and shin."""
    e, c, f = (limb[n] for n in ('elbow', 'carpus', 'fetlock'))
    q = lambda r: r * size
    heel = shift(c, .001, q(.052), q(-.052))
    s.add(part, capsule(shift(lerp(e, c, .56), 0, .022, q(-.040)), heel, q(.0100), q(.0088)), .010)  # Achilles tendon
    s.add(part, capsule(shift(c, 0, .000, q(-.010)), heel, q(.0185), q(.0128)), .016)  # Calcaneus
    s.add(part, ellipsoid(shift(c, 0, .004, .002), (q(.0245), q(.038), q(.0285))), .018)
    s.add(part, capsule(heel, shift(lerp(c, f, .16), 0, 0, q(-.021)), q(.0100), q(.0088)), .010)  # Plantar ligament
    s.add(part, capsule(shift(lerp(e, c, .55), 0, .012, q(-.026)), shift(c, 0, .024, q(-.028)), q(.022), q(.020), 0, (1, 0, 0), .34), .012)  # Skin over the hollow


def hind(s, part, limb, size):
    thigh(s, part, limb, size)
    hock(s, part, limb, size)
    cannon(s, part, limb['carpus'], limb['fetlock'], 1.06 * size)


def cannon(s, part, c, f, size):
    q = lambda r: r * size
    s.add(part, capsule(c, f, q(.0170), q(.0155), 0, (1, 0, 0), .92), .018)
    s.add(part, capsule(shift(lerp(c, f, .06), 0, 0, -.019), shift(f, 0, .020, -.019), q(.0088), q(.0085)), .0055)  # Flexor tendons
    s.add(part, capsule(shift(lerp(c, f, .10), .009, 0, -.011), shift(lerp(c, f, .85), .010, 0, -.011), q(.0062), q(.0055)), .005)  # Suspensory
    s.add(part, ellipsoid(shift(f, 0, .002, .001), (q(.0232), q(.026), q(.0245))), .014)
    s.add(part, ellipsoid(shift(f, 0, -.004, -.018), (q(.017), q(.017), q(.014))), .012)  # Ergot


def hoof(s, part, limb, size=1, splay=1):
    """Two weight-bearing claws, a cleft between them and two dewclaws."""
    q = lambda r: r * size
    f, c = limb['fetlock'], limb['coronet']
    x, z = limb['toe'][0], limb['toe'][2]
    s.add(part, capsule(f, c, q(.0195), q(.0225), .001), .012)
    s.add(part, capsule(shift(f, 0, -.004, q(-.014)), shift(c, 0, .004, q(-.022)), q(.012), q(.015)), .014)  # Heel bulbs
    for side in (-1, 1):
        out = side * q(.0165) * splay
        s.add(part, capsule(shift(c, out * .7, .004, -.004), (x + out * 1.10, q(.030), z - q(.012)), q(.0165), q(.0175)), .006)
        s.add(part, claw((x + out, 0, z), side, size, splay), .0045)
        s.add(part, capsule(shift(f, side * q(.017), -.020, q(-.017)), shift(f, side * q(.023), q(-.050), q(-.027)), q(.0098), q(.0042), .001), .008)


def claw(at, side, size=1, splay=1):
    """A tapering horn wall on a flat sole, pointed at the toe and rounded at the heel."""
    x0, _, z0 = at

    def f(p):
        x, y, z = (p[0] - x0) / size, p[1] / size, (p[2] - z0) / size
        h = np.clip(y / .056, 0, 1)
        z = z + .62 * y  # The front wall lies back at a little under 60 degrees
        x = x - side * .12 * splay * np.maximum(z, 0)  # Toes splay
        back, toe = -.045 + .010 * h, .053 - .015 * h
        t = np.clip((z - back) / (toe - back), 0, 1)
        heel = np.sqrt(np.clip(1 - (1 - np.minimum(t / .34, 1)) ** 2, 0, 1))
        half = (.0160 - .0030 * h) * heel * np.clip(1 - t ** 2.7, 0, 1) ** .5
        # Flat inner face against the cleft, rounded outer wall.
        wall = np.abs(x + side * .001) - half
        rim = .049 - .014 * np.clip(1 - 1.6 * t, 0, 1)
        d = np.maximum(np.maximum(wall * .75, np.maximum(back - z, z - toe)), np.maximum(.0034 - y, y - rim))
        return (d - .0042) * size
    q = lambda r: r * size
    return Shape(f, (x0 - q(.035), -.004, z0 - q(.085)), (x0 + q(.035), q(.068), z0 + q(.075)))


def paw(s, part, limb, size, toes, pads=True):
    """Digits that carry the weight on their knuckles, over soft pads.

    toes are (sideways, length) at the ground, in metres from the middle of the paw."""
    q = lambda r: r * size
    c, f, k = (limb[n] for n in ('carpus', 'fetlock', 'coronet'))
    x, z = limb['toe'][0], limb['toe'][2]
    for out, reach in toes:
        root, knuckle = shift(f, .72 * out, q(.004), 0), (x + out, q(.040), z - q(.012) + .5 * reach)
        s.add(part, capsule(shift(c, .42 * out, -.004, 0), root, q(.0185), q(.0175)), .014)
        s.add(part, path([root, knuckle, (x + 1.10 * out, q(.021), z + reach)], (q(.0180), q(.0195), q(.0145))), .0065)
        if pads:
            s.add(part, ellipsoid((x + 1.08 * out, q(.0105), z + .93 * reach - q(.012)), (q(.0145), q(.0125), q(.0215))), .006)
    s.add(part, ellipsoid((k[0], q(.018), z - q(.020)), (q(.034), q(.0195), q(.029))), .012)  # Metacarpal pad


def talons(names, limb, bone, size, toes, level, length=.036, tone=.15):
    """Blunt claws that never draw back, one to each toe."""
    x, z = limb['toe'][0], limb['toe'][2]
    for tag, side in (('L', -1), ('R', 1)):
        for out, reach in toes:
            at = lambda dx, y, dz: (side * (x + 1.10 * out + dx), y * size, z + reach + dz * size)
            yield horn([at(0, .025, .004), at(.05 * out, .027, .018), at(.10 * out, .019, .5 * length + .012), at(.14 * out, .003, length + .010)],
                       (.0085 * size, .0088 * size, .0062 * size, .0012 * size), names.index(bone + tag), level, tone, squash=.72)


# The head

class Jaw:
    """A lower jaw sculpted a few degrees open, so that the lips do not fuse."""

    def __init__(self, skull, hinge, gape, corner, reach):
        self.skull, self.hinge, self.gape, self.corner, self.reach = skull, hinge, gape, corner, reach

    def __call__(self, x, h, u):
        a = np.radians(self.gape)
        dh, du = h - self.hinge[1], u - self.hinge[2]
        return self.skull(x, self.hinge[1] + dh * np.cos(a) + du * np.sin(a), self.hinge[2] + du * np.cos(a) - dh * np.sin(a))

    def mouth(self, end, root, top, low, wide=.022, vault=.010, floor=.006, trim=.0009):
        """A wedge between the lips that opens from the corner to the chin."""
        p, corner = self.skull, self.corner
        start = root
        low = p.local(self(0, end, low))[2]

        def f(q):
            x, h, u = p.local(q)
            t = (h - corner) / (end - corner)
            lo = np.interp(t, (0, 1), (start, low)).astype(np.float32)
            hi = np.interp(t, (0, 1), (start, top)).astype(np.float32)
            # Hollow the palate so the tongue has somewhere to lie.
            inner = np.clip(1 - (x / wide) ** 2, 0, 1) * smoothstep(0, .25, t) * smoothstep(1.0, .78, t)
            return np.maximum(np.maximum(u - hi - vault * inner, lo - floor * inner - u) - trim, corner - h)
        far = end - corner
        return Shape(f, p(0, corner + .19 * far, -.10) - vec(.10, .15, .19), p(0, corner + .53 * far, 0) + vec(.10, .14, .17))

    def tongue(self, names, level, start, length, width=.0135, depth=-.0565, thick=.0050):
        """Lies on the floor of the open jaw."""
        rows, sides = (12, 12) if level == 0 else (6, 8)
        t = np.linspace(0, 1, rows)[:, None]
        a = np.linspace(0, 2 * np.pi, sides, endpoint=False)[None]
        wide = width * np.sqrt(np.clip(1 - (2 * np.clip(t, .5, 1) - 1) ** 4, .0004, 1))
        x, u = wide * np.cos(a), depth + thick * np.sin(a) * wide / width + .004 * t
        h = np.broadcast_to(start + length * t, x.shape)
        p = np.array([self(*q) for q in np.column_stack([x.ravel(), h.ravel(), u.ravel()])])
        n = np.array([(np.cos(q) * .5, np.sin(q) * .87, np.sin(q) * .5) for q in np.tile(a[0], rows)])
        n /= np.linalg.norm(n, axis=1, keepdims=True)
        share = np.repeat(smoothstep(.1, .75, t[:, 0]), sides)
        bone, weight = one(len(p), (names.index('tongue'), share), (names.index('jaw'), 1 - share))
        return loose(p, n, strip(rows, sides, True), bone, weight, TONGUE, np.repeat(t[:, 0], sides))


class Eye:
    """A globe in a hole with two lids that slide over it. Measured on the right."""

    def __init__(self, skull, at, radius, aim=(.94, .30, .10), slant=(.97, .24), lids=(.68, .56), tear=(1, .006)):
        """aim is outward, forward and up. slant raises the inner corner.
        lids are the rest margins above and below the centre, in radii.
        tear is the size of the trough at the inner corner and how softly it is cut."""
        self.at, self.r, self.c, self.margin, self.tear = at, radius, skull(*at), lids, tear
        out = skull.f * aim[1] + skull.u * aim[2] + vec(aim[0], 0, 0)
        out /= np.linalg.norm(out)
        along = skull.f - out * (skull.f @ out)
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)
        rise *= np.sign(rise[1])
        self.out, self.along, self.rise = out, along * slant[0] + rise * slant[1], rise * slant[0] - along * slant[1]

    def almond(self, a, h):
        """Upper and lower lid margins across the opening, in eye radii."""
        t = np.clip(a / .93, -1, 1)
        top = self.margin[0] * (1 - np.abs(t) ** 2.4)
        low = -self.margin[1] * (1 - np.abs(t) ** 2.2) - .06 * t
        return np.where(h > (top + low) / 2, h - top, low - h)

    def sculpt(self, s, part='head'):
        c, out, along, rise, size = self.c, self.out, self.along, self.rise, self.r
        k = size / .0275

        def shell(q):
            d = [q[i] - c[i] for i in range(3)]
            return d, np.sqrt(sum(v * v for v in d))

        def lids(q):
            d, r = shell(q)
            front_ = sum(d[i] * out[i] for i in range(3))
            return np.maximum(np.abs(r - size - .0034 * k) - .0030 * k, .15 * size - front_)

        def opening(q):
            d, r = shell(q)
            a = sum(d[i] * along[i] for i in range(3)) / size
            h = sum(d[i] * rise[i] for i in range(3)) / size
            front_ = sum(d[i] * out[i] for i in range(3))
            return np.maximum(self.almond(a, h) * size, -front_)
        lo, hi = c - .037 * k, c + .037 * k
        s.cut(Shape(lambda q: shell(q)[1] - size - .0004, lo, hi), .001)
        s.add(part, Shape(lids, lo, hi), .010 * k)
        s.cut(Shape(opening, lo, hi), .0022 * k)
        # Tear trough at the inner corner and a crease above the upper lid.
        at = lambda a, h, f: c + (along * a + rise * h + out * f) * k
        s.cut(path([at(.0275, -.001, .0225), at(.037, -.006, .0170)], (.0026 * k * self.tear[0], .0014 * k * self.tear[0])), self.tear[1])
        s.cut(path([at(-.023, .0165, .0185), at(-.002, .0245, .0225), at(.021, .0175, .0190)], (.0008 * k, .0017 * k, .0008 * k)), .007 * k)

    def distance(self, points):
        """From the centre of the nearer eye, in radii."""
        return np.linalg.norm(np.column_stack([np.abs(points[:, 0]), points[:, 1:]]) - self.c, axis=1) / self.r

    def hinges(self):
        out = {}
        for tag, side in (('L', -1), ('R', 1)):
            turn = vec(1, side, side)  # A mirrored axis turns the other way
            out['upper' + tag] = (tuple(self.along * turn), 0)
            out['lower' + tag] = (tuple(-self.along * turn), 0)
        return out

    def weigh(self, points, weight):
        """Each lid slides round the globe, hinged at the corners."""
        for tag, side in (('L', -1), ('R', 1)):
            d = points * vec(side, 1, 1) - self.c
            r = np.linalg.norm(d, axis=1)
            a, v, f = d @ self.along / self.r, d @ self.rise / self.r, d @ self.out / self.r
            near = smoothstep(1.62, 1.30, r / self.r) * smoothstep(-.1, .25, f) * smoothstep(1.12, .72, np.abs(a))
            middle = .06 * (1 - np.clip(np.abs(a), 0, 1) ** 2)
            weight('upper' + tag, near * smoothstep(1.22, .70, v) * (v > middle))
            weight('lower' + tag, near * smoothstep(-1.10, -.62, v) * (v <= middle))

    def globes(self, names, level):
        rings, sides = ((18, 32), (10, 18), (6, 10), (4, 6))[level]
        for tag, side in (('L', -1), ('R', 1)):
            a = np.linspace(.001, 1.75, rings)[:, None]
            t = np.linspace(0, 2 * np.pi, sides, endpoint=False)[None]
            front_, i, j = np.cos(a) * np.ones_like(t), np.sin(a) * np.cos(t), np.sin(a) * np.sin(t)
            # The clear dome stands a little proud of the globe.
            r = self.r * (1 + .055 * np.exp(-(a / .52) ** 4))
            d = (front_[..., None] * self.out + i[..., None] * self.along + j[..., None] * self.rise).reshape(-1, 3)
            p = self.c + d * np.broadcast_to(r, front_.shape).reshape(-1, 1)
            mirror = vec(side, 1, 1)
            iris = .66
            bone, weight = one(len(p), (names.index('eye' + tag), 1))
            yield loose(p * mirror, d * mirror, strip(rings, sides, side > 0), bone, weight, GLOBE,
                        i.ravel() / iris, j.ravel() / iris)

    def lashes(self, names, rng, count=15, size=(.010, .0145)):
        for tag, side in (('L', -1), ('R', 1)):
            a = np.linspace(-.80, .36, count) + rng.normal(0, .02, count)
            v = self.margin[0] * (1 - np.abs(a / .93) ** 2.4)
            r = self.r + .0052
            a, v = a * self.r / r, v * self.r / r
            f = np.sqrt(np.clip(1 - a * a - v * v, 0, 1))
            mirror = vec(side, 1, 1)
            roots = (self.c + r * (a[:, None] * self.along + v[:, None] * self.rise + f[:, None] * self.out)) * mirror
            d = (.7 * a[:, None] * self.along + .05 * self.rise + self.out) * mirror
            bone, weight = one(count, (names.index('upper' + tag), 1))
            yield from blades(roots.astype(np.float32), d, np.tile(self.rise * mirror, (count, 1)), rng.uniform(*size, count),
                              np.full(count, .00055), bone, weight, 3, 9, np.tile(.35 * self.rise * mirror, (count, 1)))


class Ear:
    """A rolled leaf of skin: a closed tube at the skull, an open cup, a point."""

    def __init__(self, root, axis, front, length, half=.0500, roll=(2.75, .95), bow=.020, taper=2.6, waist=.50):
        self.root = np.asarray(root, np.float32)
        self.axis = vec(*axis)
        self.axis /= np.linalg.norm(self.axis)
        self.front = vec(*front)
        self.front -= self.axis * (self.front @ self.axis)
        self.front /= np.linalg.norm(self.front)
        self.wide = np.cross(self.axis, self.front)
        self.length, self.half, self.roll, self.bow, self.taper, self.waist = length, half, roll, bow, taper, waist

    def cup(self, t):
        """Half width of the ear along its length, and how far its edges curl round."""
        u = np.clip(t, 0, 1)
        half = self.half * (self.waist + (1 - self.waist) * smoothstep(0, .42, u)) * np.clip(1 - u ** self.taper, 0, 1) ** .72 + .0005
        return half, self.roll[0] + (self.roll[1] - self.roll[0]) * smoothstep(.02, .62, u)

    def sculpt(self, s):
        root, axis_, front_, wide = self.root, self.axis, self.front, self.wide
        k = self.half / .0500

        def f(q):
            d = [q[i] - root[i] for i in range(3)]
            t = sum(d[i] * axis_[i] for i in range(3)) / self.length
            a = sum(d[i] * front_[i] for i in range(3)) + self.bow * np.clip(t, 0, 1) ** 2
            b = sum(d[i] * wide[i] for i in range(3))
            u = np.clip(t, 0, 1)
            half, roll = self.cup(t)
            r = half / roll
            # Centre of the arc sits ahead of the back of the cup.
            a = a - r + .012 * k * (1 - u)
            angle = np.arctan2(b, -a)
            rho = np.sqrt(a * a + b * b)
            edge = np.abs(angle) - roll
            ends = np.sqrt((rho * np.cos(np.minimum(edge, 1.5)) - r) ** 2 + (rho * np.sin(np.minimum(edge, 1.5))) ** 2)
            sheet = np.where(edge > 0, ends, np.abs(rho - r))
            thick = .0030 - .0012 * u + .0014 * np.clip(edge / roll + 1, 0, 1) ** 6
            return np.maximum(np.maximum(sheet - thick, (t - .995) * self.length), -(t + .10) * self.length)
        tip = root + axis_ * self.length
        s.add('earroot', ellipsoid(root + (axis_ * .010 - front_ * .006) * k, (.021 * k, .024 * k, .023 * k)), .016)
        s.add('ear', Shape(f, np.minimum(root, tip) - .055 * k, np.maximum(root, tip) + .055 * k), .010)
        s.cut(path([root + (axis_ * .035 + front_ * .012) * k, root + (axis_ * .062 + front_ * .006) * k], (.0060 * k, .0085 * k)), .006)

    def sheets(self, volume, rows=26, turn=14):
        """Ears are too thin to remesh with the body. Lay their grid out by hand."""
        t = np.concatenate([[-.02, .06], np.linspace(.13, .985, rows - 2) ** .92])
        points = []
        for u in t:
            half, roll = self.cup(u)
            r = half / roll
            thick = .0030 - .0012 * max(u, 0)
            for face in (1, -1):
                for j in range(turn):
                    angle = face * roll * (2 * (j + .5) / turn - 1) * .995
                    rho = r + face * thick
                    a = r - rho * np.cos(angle) - .012 * self.half / .05 * (1 - np.clip(u, 0, 1)) - self.bow * np.clip(u, 0, 1) ** 2
                    points.append(self.root + self.axis * (u * self.length) + self.front * a + self.wide * (rho * np.sin(angle)))
        points = np.array(points, np.float32)
        n = 2 * turn
        points[2 * n:] = volume.settle(points[2 * n:], 5)
        f = [(r * n + i, r * n + (i + 1) % n, (r + 1) * n + (i + 1) % n, (r + 1) * n + i) for r in range(rows - 1) for i in range(n)]
        last = (rows - 1) * n
        f += [(last + i, last + i + 1, last + n - 2 - i, last + n - 1 - i) for i in range(turn - 1)]
        f = np.array(f)
        a, b, c = (points[f[n * 8:n * 14, i]] for i in range(3))
        if np.sum(np.cross(b - a, c - a) * volume.normal(a)) < 0:
            f = f[:, ::-1]
        return [('ear', points, f), ('ear', points * vec(-1, 1, 1), f[:, ::-1])]

    def near(self, x, y, z):
        """1 around the leaf, which the skin pass would dissolve."""
        d = [x - self.root[0], y - self.root[1], z - self.root[2]]
        t = sum(d[i] * self.axis[i] for i in range(3)) / self.length
        q = [d[i] - self.axis[i] * self.length * np.clip(t, .3, 1) for i in range(3)]
        return smoothstep(1.9, 1.3, np.sqrt(sum(v * v for v in q)) / self.half)

    def lining(self, points, normals):
        """Distance along the ear and how squarely the skin faces into the cup."""
        t = (np.column_stack([np.abs(points[:, 0]), points[:, 1:]]) - self.root) @ self.axis / self.length
        n = np.column_stack([normals[:, 0] * np.sign(points[:, 0] + 1e-9), normals[:, 1:]]) @ self.front
        return t, n

    def hinges(self):
        out = {}
        for tag, side in (('L', -1), ('R', 1)):
            for n in ('ear', 'tip'):
                out[n + tag] = (tuple(self.axis * vec(1, side, side)), 0)
        return out


# Wings, fins and other flat skins

def polyline(points, n=64, smooth=True):
    """Evenly sampled course through points, from a list of coordinates of any dimension."""
    points = np.asarray(points, np.float64)
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))])
    if smooth and len(points) > 2:
        return spline(np.column_stack([along / along[-1], points]), n, smooth=True)[1]
    t = np.linspace(0, 1, n)
    return np.column_stack([np.interp(t, along / along[-1], c) for c in points.T])


def course(line, t):
    """Points at shares t of the samples of a polyline."""
    at = np.clip(t, 0, 1) * (len(line) - 1)
    return np.stack([np.interp(at, np.arange(len(line)), c) for c in line.T], -1)


def coons(front_, back, start, end, u, v):
    """A patch of flat skin stretched between four edges that meet at its corners.

    front_ and back run along u at v = 0 and 1, start and end along v at u = 0 and 1."""
    u, v = np.broadcast_arrays(np.asarray(u, np.float64), np.asarray(v, np.float64))
    a, b = u[..., None], v[..., None]
    corner = lambda line, i: line[0 if i == 0 else -1]
    flat = ((1 - a) * (1 - b) * corner(front_, 0) + a * (1 - b) * corner(front_, 1)
            + (1 - a) * b * corner(back, 0) + a * b * corner(back, 1))
    return (1 - b) * course(front_, u) + b * course(back, u) + (1 - a) * course(start, v) + a * course(end, v) - flat


def quilt(*grids):
    """Sew grids of flat points (rows, columns, 2) into one mesh. Points that coincide become one."""
    points, quads, base = [], [], 0
    for g in grids:
        rows, columns = g.shape[:2]
        k = np.arange(rows * columns).reshape(rows, columns) + base
        quads.append(np.stack([k[:-1, :-1], k[1:, :-1], k[1:, 1:], k[:-1, 1:]], -1).reshape(-1, 4))
        points.append(g.reshape(-1, 2))
        base += rows * columns
    points, quads = np.concatenate(points), np.concatenate(quads)
    _, first, index = np.unique(np.round(points / 2e-4).astype(int), axis=0, return_index=True, return_inverse=True)
    quads = index.ravel()[quads]
    points = points[first]
    # A fan meets in a point. Its first quads lose a corner but keep their area.
    area = np.cross(points[quads[:, 1]] - points[quads[:, 0]], points[quads[:, 2]] - points[quads[:, 0]]) + \
        np.cross(points[quads[:, 2]] - points[quads[:, 0]], points[quads[:, 3]] - points[quads[:, 0]])
    keep = np.abs(area) > 1e-9
    quads, area = quads[keep], area[keep]
    quads[area < 0] = quads[area < 0][:, ::-1]
    return points, [tuple(dict.fromkeys(q)) for q in quads.tolist()]


def slab(points, faces, level, half):
    """Give flat skin two faces and a rim. points are (right, ahead), level its height."""
    n = len(points)
    top = np.column_stack([points[:, 0], level + half, points[:, 1]])
    low = np.column_stack([points[:, 0], level - half, points[:, 1]])
    seen = {}
    for f in faces:
        for a, b in zip(f, f[1:] + f[:1]):
            seen[a, b] = seen.get((a, b), 0) + 1
    rim = [(a, b) for a, b in seen if (b, a) not in seen]
    # Counterclockwise from above in (right, ahead) is clockwise seen from outside.
    out = [tuple(reversed(f)) for f in faces] + [tuple(i + n for i in f) for f in faces] + [(a, b, b + n, a + n) for a, b in rim]
    return np.concatenate([top, low]).astype(np.float32), out


class Raster:
    """Values over a flat skin, sampled on a grid and read back between its cells."""

    def __init__(self, lo, hi, cell):
        self.lo, self.cell = np.asarray(lo, np.float64), cell
        self.shape = tuple(int(np.ceil((b - a) / cell)) + 1 for a, b in zip(lo, hi))
        self.x, self.z = (a + cell * np.arange(n) for a, n in zip(lo, self.shape))

    def points(self):
        return np.stack(np.meshgrid(self.x, self.z, indexing='ij'), -1).reshape(-1, 2)

    def near(self, line, values=()):
        """Distance from every cell to a sampled course, and values of the nearest sample."""
        cells, line = self.points().astype(np.float32), np.asarray(line, np.float32)
        best, which = np.empty(len(cells), np.float32), np.empty(len(cells), np.int32)
        for i in range(0, len(cells), 20000):
            d = ((cells[i:i + 20000, None] - line[None]) ** 2).sum(2)
            which[i:i + 20000] = d.argmin(1)
            best[i:i + 20000] = np.sqrt(d.min(1))
        return [best.reshape(self.shape)] + [np.asarray(v, np.float32)[which].reshape(self.shape) for v in values]

    def spread(self, points, values):
        """Scatter dense samples into the cells and fill the rest from their neighbours."""
        k = np.round((points - self.lo) / self.cell).astype(int)
        inside = np.all((k >= 0) & (k < self.shape), 1)
        flat = k[inside, 0] * self.shape[1] + k[inside, 1]
        size = self.shape[0] * self.shape[1]
        count = np.bincount(flat, minlength=size).reshape(self.shape).astype(np.float32)
        out = [np.bincount(flat, v[inside], size).reshape(self.shape).astype(np.float32) / np.maximum(count, 1) for v in values.T]
        full = count > 0
        for _ in range(12):
            roll = [(np.roll(full, s, a), [np.roll(o, s, a) for o in out]) for a in (0, 1) for s in (1, -1)]
            n = np.maximum(sum(r[0].astype(np.float32) for r in roll), 1)
            for i in range(len(out)):
                out[i] = np.where(full, out[i], sum(r[0] * r[1][i] for r in roll) / n)
            full = full | np.any([r[0] for r in roll], 0)
        return out

    def __call__(self, image, x, z):
        u = np.clip((x - self.lo[0]) / self.cell, 0, self.shape[0] - 1.001)
        v = np.clip((z - self.lo[1]) / self.cell, 0, self.shape[1] - 1.001)
        i, j = u.astype(int), v.astype(int)
        s, t = (u - i).astype(np.float32), (v - j).astype(np.float32)
        return (image[i, j] * (1 - s) * (1 - t) + image[i + 1, j] * s * (1 - t)
                + image[i, j + 1] * (1 - s) * t + image[i + 1, j + 1] * s * t)


def harmonic(count, faces, held, values, times=4000):
    """Values at every point of a mesh that run evenly between the points where they are held."""
    pairs = np.array(sorted({(a, b) for f in faces for a, b in zip(f, f[1:] + f[:1])} | {(b, a) for f in faces for a, b in zip(f, f[1:] + f[:1])}))
    degree = np.bincount(pairs[:, 0], minlength=count)[:, None]
    out = np.zeros((count, values.shape[1]))
    out[held] = values
    for _ in range(times):
        out = np.stack([np.bincount(pairs[:, 0], c[pairs[:, 1]], count) for c in out.T], 1) / degree
        out[held] = values
    return out


# Bones

SEGMENTS = ('shoulder', 'elbow', 'carpus', 'fetlock', 'coronet', 'toe')


def skeleton(spine, neck, tail, root, belly, chest, rump, skull, tongue, muzzle, face, jaw, eye, ear, limbs, more=()):
    """Name, parent, pivot and the far end of the segment that claims skin.

    limbs are (name, joints, girdle). Every animal answers to the same names."""
    out = [('root', None, root, None),
           ('spine3', 'root', spine[3], spine[4]), ('spine4', 'spine3', spine[4], spine[5]), ('spine5', 'spine4', spine[5], chest),
           ('spine2', 'spine3', spine[3], spine[2]), ('spine1', 'spine2', spine[2], spine[1]), ('spine0', 'spine1', spine[1], spine[0]),
           ('pelvis', 'spine0', spine[0], rump), ('belly', 'spine3', belly, None)]
    for i in range(4):
        out.append((f'neck{i}', f'neck{i - 1}' if i else 'spine5', neck[i], neck[i + 1]))
    out += [('head', 'neck3', neck[4], tuple(skull(*face))), ('jaw', 'head', tuple(skull(0, *jaw.hinge[1:])), tuple(skull(*jaw.reach))),
            ('tongue', 'jaw', tuple(skull(*tongue)), None), ('muzzle', 'head', tuple(skull(*muzzle)), None)]
    for i in range(5):
        out.append((f'tail{i}', f'tail{i - 1}' if i else 'pelvis', tail[i], tail[i + 1]))
    for tag, x in (('L', -1), ('R', 1)):
        side = lambda q: (x * q[0], q[1], q[2])
        for n in ('eye', 'upper', 'lower'):
            out.append((n + tag, 'head', side(eye.c), None))
        mid = ear.root + ear.axis * ear.length * .42 - ear.front * .01
        out.append(('ear' + tag, 'head', side(ear.root), side(mid)))
        out.append(('tip' + tag, 'ear' + tag, side(mid), side(ear.root + ear.axis * ear.length)))
        for name, limb, girdle in limbs:
            parent = girdle
            if name != 'rear':
                out.append((f'{name}Blade{tag}', girdle, side(limb['crest']), side(limb['shoulder'])))
                parent = f'{name}Blade{tag}'
            for n, a, b in zip(('Upper', 'Fore', 'Cannon', 'Pastern', 'Hoof'), SEGMENTS, SEGMENTS[1:]):
                out.append((f'{name}{n}{tag}', parent, side(limb[a]), side(limb[b])))
                parent = f'{name}{n}{tag}'
    return out + list(more)


def region(bone):
    """Parts of the sculpt whose skin a bone may claim."""
    if bone.startswith(('spine', 'pelvis')):
        return ('trunk',)
    for name in ('neck', 'head', 'jaw', 'tail', 'front', 'middle', 'rear'):
        if bone.startswith(name):
            return (name,)
    return ('ear', 'earroot')


# Loose parts

SKIN, GLOBE, QUILL, TONGUE, HORN = range(5)  # First value of the last vertex channel


def loose(p, n, faces, bone, weight, kind, a=0, b=0, c=0, raised=None):
    count = len(p)
    full = lambda v: np.broadcast_to(np.asarray(v, np.float32), (count,))
    return dict(p=np.asarray(p, np.float32), n=np.asarray(n, np.float32), uv=np.zeros((count, 2), np.float32),
                t=np.column_stack([np.zeros((count, 3)) if raised is None else raised, np.ones(count)]),
                b=bone, w=weight, x=np.column_stack([full(kind), full(a), full(b), full(c)]), faces=np.asarray(faces))


def one(count, *pairs):
    bone, weight = np.zeros((count, 4), np.uint8), np.zeros((count, 4), np.float32)
    for i, (index, amount) in enumerate(pairs):
        bone[:, i], weight[:, i] = index, amount
    return bone, weight


def strip(rows, sides, flip=False):
    """Quads as triangles between rings of vertices, wound outwards for Unity."""
    f = []
    for r in range(rows - 1):
        for i in range(sides):
            a, b = r * sides + i, r * sides + (i + 1) % sides
            f += [(a, a + sides, b), (b, a + sides, b + sides)]
    f = np.array(f)
    return f[:, ::-1] if flip else f


def horn(points, radii, bone, level, tone=0, rings=0, squash=1, sides=14, fine=5):
    """A bare tapering tube for tusks, claws and antlers, fixed to one bone.

    tone runs from pale ivory at 0 to black at 1. rings is growth bands per metre."""
    points = np.asarray(points, np.float64)
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))])
    sides, fine = max(4, sides >> level), max(1, fine >> level)
    rows = fine * (len(points) - 1) + 1
    t, dense = spline(np.column_stack([along, points, radii]), rows, smooth=True)
    line, r = dense[:, :3], np.maximum(dense[:, 3], 2e-4)
    axis = np.gradient(line, axis=0)
    axis /= np.linalg.norm(axis, axis=1, keepdims=True)
    # Carry one frame along the curve so the tube never twists.
    u = np.cross(axis[0], (0, 1, 0) if abs(axis[0][1]) < .9 else (1, 0, 0))
    frames = []
    for a in axis:
        u = u - a * (u @ a)
        u /= np.linalg.norm(u)
        frames.append((u, np.cross(a, u)))
    angle = 2 * np.pi * np.arange(sides) / sides
    p, n = [], []
    for at, size, (u, v) in zip(line, r, frames):
        p.append(at + size * (np.cos(angle)[:, None] * u * squash + np.sin(angle)[:, None] * v))
        n.append(np.cos(angle)[:, None] * u / squash + np.sin(angle)[:, None] * v)
    p, n = np.concatenate(p), np.concatenate(n)
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    f = strip(rows, sides)
    a, b, c = (p[f[0, i]] for i in range(3))
    if np.dot(np.cross(b - a, c - a), n[f[0, 0]]) < 0:
        f = f[:, ::-1]
    group, weight = one(len(p), (bone, 1))
    return loose(p, n, f, group, weight, HORN, np.repeat(t / t[-1], sides), tone, np.repeat(t * rings, sides))


def hackles(names, volume, skin, ridge, size, count, width, seed, lay=.86, lift=.50, scatter=.0075, segments=4):
    """Stiff hair rooted along a line of (y, z) on the back. size is its length at each point."""
    rng = np.random.default_rng(seed)
    ridge = np.array(ridge)
    s, at = np.sort(rng.uniform(0, len(ridge) - 1, count)), np.arange(len(ridge))
    roots = np.column_stack([rng.normal(0, scatter, count), np.interp(s, at, ridge[:, 0]), np.interp(s, at, ridge[:, 1])]).astype(np.float32)
    for _ in range(25):
        roots = volume.settle(roots, 1)
    n = volume.normal(roots)
    lie = np.gradient(ridge, axis=0)
    lie = np.column_stack([np.zeros(count), np.interp(s, at, lie[:, 0]), np.interp(s, at, lie[:, 1])])
    lie /= np.linalg.norm(lie, axis=1, keepdims=True)
    d = lie * lay + n * lift + np.column_stack([rng.normal(0, .10, count), np.zeros(count), np.zeros(count)])
    lengths = np.interp(s, at, size) * rng.uniform(.72, 1.18, count)
    bone, weight = skin(roots)
    yield from blades(roots - n * .004, d, n, lengths, rng.uniform(.7, 1.15, count) * width, bone, weight, segments, seed + 2,
                      -.12 * n + rng.normal(0, .05, (count, 3)))


def blades(roots, directions, faces, lengths, widths, bone, weight, segments, seed, curl):
    """Stiff three-sided hairs. The tangent carries the way they rise."""
    rng = np.random.default_rng(seed)
    for k in range(len(roots)):
        d = directions[k] / np.linalg.norm(directions[k])
        across = np.cross(d, faces[k])
        across /= np.linalg.norm(across)
        up = np.cross(across, d)
        t = np.linspace(0, 1, segments + 1)
        spine = roots[k] + d * (t * lengths[k])[:, None] + curl[k] * (t * t * lengths[k])[:, None]
        r = widths[k] * np.sqrt(np.clip(1 - t ** 2.2, 0, 1)) + 1e-5
        ring = np.array([across, -.5 * across + .5 * up, -.5 * across - .5 * up])
        p = (spine[:, None] + r[:, None, None] * ring[None]).reshape(-1, 3)
        n = np.tile(ring / np.linalg.norm(ring, axis=1, keepdims=True), (segments + 1, 1))
        f = strip(segments + 1, 3)
        a, b, c = (p[f[0, i]] for i in range(3))
        if np.dot(np.cross(b - a, c - a), n[f[0, 0]] + n[f[0, 1]] + n[f[0, 2]]) < 0:
            f = f[:, ::-1]
        yield loose(p, n, f, np.tile(bone[k], (len(p), 1)), np.tile(weight[k], (len(p), 1)), QUILL,
                    np.repeat(t, 3), rng.uniform(), lengths[k], np.tile(up * np.sign(up[1] + 1e-9), (len(p), 1)))


def locks(bone, weight, roots, normals, lie, lengths, widths, segments, seed, lift=.25, hang=.55, pale=0):
    """Tapering hanks of guard hair. They leave the skin along lie and fall under their weight.

    pale is the share of the lighter hair colour in each hank."""
    rng = np.random.default_rng(seed)
    n, unit_ = len(roots), lambda v: v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)
    d = unit_(lie + lift * normals + rng.normal(0, .075, (n, 3)))
    across = unit_(np.cross(d, normals))
    t = np.linspace(0, 1, segments + 1)[None, :, None]
    size, curl = lengths[:, None, None], rng.normal(0, .055, (n, 1, 1))
    line = (roots - .010 * normals)[:, None] + size * (d[:, None] * t + (np.broadcast_to(hang, (n,))[:, None, None] * np.array([0, -1, 0]) - .06 * normals[:, None]) * t ** 2
                                                      + across[:, None] * curl * np.sin(3.5 * t + 1))
    way = unit_(np.gradient(line, axis=1))
    side = unit_(np.cross(way, np.broadcast_to(normals[:, None], way.shape)))
    up = np.cross(side, way)
    r = widths[:, None, None] * (.55 + .9 * t) * np.sqrt(np.clip(1 - t ** 3, 0, 1)) + 1e-5
    # A shallow triangle: a rounded front and a flat back against the body.
    ring = np.stack([side * r, up * r * .45, -side * r], 2)
    p = (line[:, :, None] + ring).reshape(-1, 3)
    # Shade a hank mostly like the coat it lies on, so that hair reads as mass.
    face = np.stack([side * .75, up, -side * .75], 2)
    # Hair that grows downwards still shows the side of its hanks to the world.
    out = normals * vec(1, 0, 1) + vec(0, 1, 0) * np.maximum(normals[:, 1:2], .12)
    shade = unit_(face * .30 + unit_(out)[:, None, None] * .95).reshape(-1, 3)
    m = 3 * (segments + 1)
    f = strip(segments + 1, 3)
    a, b, c = (p[f[0, i]] for i in range(3))
    if np.dot(np.cross(b - a, c - a), p[f[0, 0]] - line[0, 0]) < 0:
        f = f[:, ::-1]
    faces = (f[None] + m * np.arange(n)[:, None, None]).reshape(-1, 3)
    each = lambda v: np.repeat(v, m, 0)
    hanks = loose(p, shade, faces, each(bone), each(weight), QUILL, np.tile(np.repeat(t.ravel(), 3), n), each(rng.uniform(size=n)), each(lengths),
                  each(normals))
    hanks['uv'][:, 0] = each(np.broadcast_to(np.asarray(pale, np.float32), (n,)))
    hanks['uv'][:, 1] = np.tile((1, 0, -1), n * (segments + 1))  # Across the ribbon, for the shader to comb
    return hanks
