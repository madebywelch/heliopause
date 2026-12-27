"""Galekite: a scavenger that rides the wind along cliffs, in dense air at a fifth of a gee.

Why it looks like this:
- Eight kilograms weigh as little as a kilogram and a half on Earth, and the air
  is thick. A wing of bare skin carries that at a walking pace, so it soars where
  a bird would have to beat.
- The wing hangs on two very long fingers. The first is a stiff leading edge. The
  second is a batten through the middle. The edge behind them is loose and
  flutters. Elastic cords run from the bones to that edge and gather the skin
  when the wing closes.
- The arm folds twice, at the elbow and at the wrist, so it lands on its hands
  and walks on them with the fingers laid back along its flanks.
- It puts its head inside carcasses. The face is bare, creased and easy to clean.
  The bill is deep and narrow, with a hook to start a tear. The eyes look
  forward, because it judges distance on landing and on the ledge.
"""
import numpy as np

from anatomy import (Eye, Jaw, Raster, coons, course, hackles, harmonic, horn, locks, mix, plates, polyline, quilt, rgb, slab, table)
from sculpt import Frame, Sculpt, Shape, axis, blend, bump, capsule, ellipsoid, loft, path, smoothstep, vec

NAME = 'Galekite'
FRAMING = dict(frontHoofR='wristR', rearCannonR='footR', frontUpperR='armR')

# Skeleton in metres, right side. The body stands on its feet with the wings spread flat.
LEVEL = .355  # Height of the arm and the fingers
SHOULDER, ELBOW, WRIST, KNUCKLE = (.072, .350, .105), (.385, LEVEL, -.005), (.850, LEVEL, .150), (.952, LEVEL, .148)
FIRST = [(.952, .148), (1.450, .105), (1.900, -.030), (2.250, -.215)]  # Fingers, as (right, ahead)
SECOND = [(.952, .148), (1.205, -.105), (1.425, -.325), (1.575, -.545)]
HIP, KNEE, ANKLE, SOLE = (.046, .283, -.120), (.082, .190, -.036), (.076, .066, -.116), (.076, .018, -.082)
SPINE = dict(root=(0, .305, 0), chest=(0, .312, .040), breast=(0, .330, .175), rump=(0, .300, -.180))
NECK = [(0, .345, .160), (0, .374, .232), (0, .399, .300), (0, .417, .362), (0, .430, .414)]
TAIL = [(0, .302, -.180), (0, .303, -.275), (0, .303, -.370), (0, .303, -.470)]


def height(x, z):
    """The wing leaves the arm level and slopes down to meet the hips."""
    return LEVEL - .050 * smoothstep(.34, .05, x) * smoothstep(.07, -.17, z)


# Loose skin is five triangles between points that bones hold. The game stretches each
# one between wherever those points have gone, so a closed wing gathers instead of
# crumpling. Shoulder, elbow, wrist, knuckle, hip and the last joint of each finger.
HOLD = dict(S=(.072, .105), E=(.385, -.005), W=(.850, .150), K=(.952, .148), H=(.026, -.215), A=(1.900, -.030), B=(1.425, -.325))
SAIL = ('SEH', 'EHB', 'EKB', 'KAB', 'SEW')

SKULL = Frame((0, .436, .430), -14)
EYE = Eye(SKULL, (.0215, .036, .0085), .0128, aim=(.70, .70, .10), slant=(.95, .31), lids=(.60, .55), tear=(.8, .0015))
CORNER = .046
JAW = Jaw(SKULL, (.018, .010, -.022), 6, CORNER, (0, .180, -.034))
GAP = JAW.mouth(.196, -.0205, -.0262, -.0250, wide=.0085, vault=.0035, floor=.0030, trim=.0006)

TOES = ((-.024, .054), (.003, .064), (.030, .055))  # Sideways and ahead of the sole
THUMBS = ((-.016, .058), (.014, .064))

# The wing, seen from above as (right, ahead).

FINGER = {name: polyline(points, 400) for name, points in (('A', FIRST), ('B', SECOND))}
ARM = polyline([(p[0], p[2]) for p in (SHOULDER, ELBOW, WRIST, KNUCKLE)], 400, smooth=False)
TRAIL = polyline([(.026, -.215), (.300, -.300), (.760, -.372), (1.200, -.446), (1.575, -.545)], 400)
OUTER = polyline([(1.575, -.545), (1.690, -.420), (1.900, -.318), (2.110, -.250), (2.250, -.215)], 400)
FLANK = polyline([(.072, .105), (.056, -.050), (.026, -.215)], 60)
LEAD = polyline([(.052, .172), (.200, .148), (.440, .136), (.690, .150), (.850, .168)], 200)  # The cord before the arm

THICK = .0015  # Half the thickness of the skin


def girth(t, size):
    """Radius along a finger, with a knob at each joint."""
    knobs = .0022 * (bump(t, .36, .022) + bump(t, .70, .018)) + .0040 * bump(t, .0, .03)
    return size * np.interp(t, (0, .06, .36, .70, 1), (.0125, .0105, .0085, .0062, .0026)) + knobs * size


def patches():
    """Three pieces of skin: arm to second finger, between the fingers, and ahead of the arm.

    Lines of the mesh run along the bones, two of them close beside each finger."""
    point = lambda line, i: line[[0, -1][i]][None].repeat(2, 0)
    a = np.concatenate([[0, .06, .13], np.linspace(.20, .93, 17), [.965, .982, 1]])
    b = np.concatenate([[0, .05], np.linspace(.13, .97, 9), [1]])
    inner = coons(ARM, TRAIL, FLANK, FINGER['B'], *np.meshgrid(a, b, indexing='ij'))
    t = np.linspace(0, 1, 27) ** 1.15
    width = np.maximum(np.linalg.norm(course(FINGER['A'], t) - course(FINGER['B'], t), axis=1), 1e-3)
    near, far = girth(t, .85) / width, girth(t, 1) / width
    rows = []
    for u, n, f in zip(t, np.minimum(near, .16), np.minimum(far, .16)):
        rows.append(np.concatenate([[0, .55 * n, 1.15 * n], np.linspace(1.15 * n, 1 - 1.15 * f, 9)[1:-1], [1 - 1.15 * f, 1 - .55 * f, 1]]))
    v = np.array(rows)
    outer = coons(FINGER['B'], FINGER['A'], point(FINGER['A'], 0), OUTER, np.broadcast_to(t[:, None], v.shape), v)
    # The front of the first finger rounds off into the air.
    way = np.gradient(course(FINGER['A'], t), axis=0)
    out = np.column_stack([-way[:, 1], way[:, 0]]) / np.linalg.norm(way, axis=1)[:, None]
    brow = course(FINGER['A'], t)[:, None] + out[:, None] * (girth(t, 1)[:, None] * np.array([0, .6, .97]))[..., None]
    ahead = coons(ARM[:int(400 * .895)], LEAD, polyline([ARM[0], LEAD[0]], 9), polyline([ARM[int(400 * .895) - 1], LEAD[-1]], 9),
                  *np.meshgrid(np.concatenate([[0, .06], np.linspace(.13, 1, 15)]), np.linspace(0, 1, 5), indexing='ij'))
    return inner, outer, brow, ahead


class Skin:
    """Everything known about a place on the wing, from (right, ahead)."""

    def __init__(self):
        self.grid = Raster((0, -.60), (2.30, .24), .004)
        fine = np.linspace(0, 1, 700)
        u, v = np.meshgrid(fine, fine, indexing='ij')
        self.at, seen = {}, []
        for name, edges in (('inner', (ARM, TRAIL, FLANK, FINGER['B'])),
                            ('outer', (FINGER['B'], FINGER['A'], FINGER['A'][:1].repeat(2, 0), OUTER)),
                            ('ahead', (ARM[:358], LEAD, polyline([ARM[0], LEAD[0]], 9), polyline([ARM[357], LEAD[-1]], 9)))):
            seen.append(coons(*edges, u, v).reshape(-1, 2))
        kind = np.repeat([0, 1, 2], u.size)
        spots = np.concatenate(seen)
        # Which patch, along the arm or finger, and from bone to edge.
        self.kind, self.along, self.across = self.grid.spread(spots, np.column_stack([kind, np.tile(u.ravel(), 3), np.tile(v.ravel(), 3)]))
        share = np.linspace(0, 1, 400)
        self.a, self.ta = self.grid.near(FINGER['A'], [share])
        self.b, self.tb = self.grid.near(FINGER['B'], [share])
        self.arm, = self.grid.near(ARM)
        edge = np.concatenate([TRAIL, OUTER, FINGER['A'][::-1], LEAD[::-1], FLANK])
        self.rim, = self.grid.near(polyline(edge, 1600, smooth=False))
        self.free, = self.grid.near(np.concatenate([TRAIL, OUTER]))
        self.inside = self.enclosed(edge)

    def enclosed(self, edge):
        x, z = self.grid.points().T
        hit = np.zeros(len(x), bool)
        for (x0, z0), (x1, z1) in zip(edge, np.roll(edge, -1, 0)):
            if z0 != z1:
                hit ^= ((z0 > z) != (z1 > z)) & (x < (x1 - x0) * (z - z0) / (z1 - z0) + x0)
        return hit.reshape(self.grid.shape)

    def half(self, x, z):
        """Half the thickness of the skin. Negative beyond its edge."""
        if not hasattr(self, 'depth'):
            self.depth = np.where(self.inside, np.minimum(self.rim + .0006, THICK + .0011 * np.exp(-(self.free / .005) ** 2)), .0006 - self.rim).astype(np.float32)
        return self.grid(self.depth, x, z)

    def read(self, name, points):
        return self.grid(getattr(self, name), np.abs(points[:, 0]), points[:, 2])


WING = Skin()


def bones_of_finger(points, size, squash=.86):
    line = polyline(points, 26)
    return path([(x, LEVEL, z) for x, z in line], girth(np.linspace(0, 1, 26), size), (0, 1, 0), squash, 2)


def web():
    def f(p):
        half = WING.half(np.abs(p[0]), p[2])
        rise = np.abs(p[1] - height(np.abs(p[0]), p[2]))
        return np.where(half > 0, rise - half, np.sqrt(rise ** 2 + half * half))
    return Shape(f, (0, LEVEL - .062, -.57), (2.28, LEVEL + .012, .19))


FAN = polyline([(.012, -.185), (.030, -.250), (.070, -.350), (.098, -.420)], 60)  # Edge of the tail
END = polyline([(0, -.474), (.040, -.482), (.082, -.462), (.098, -.420)], 60)
FIN = .303


def vane_half(x, z):
    side = np.interp(z, FAN[::-1, 1], FAN[::-1, 0])
    behind = np.interp(x, END[:, 0], END[:, 1])
    inside = np.minimum(np.minimum(side - x, z - behind), -.180 - z)
    return np.minimum(inside + .0006, .0016)


def vane():
    def f(p):
        half = vane_half(np.abs(p[0]), p[2])
        return np.where(half > 0, np.abs(p[1] - FIN) - half, np.sqrt((p[1] - FIN) ** 2 + half * half))
    return Shape(f, (0, FIN - .012, -.49), (.11, FIN + .012, -.17))


def body(s):
    s.add('trunk', loft([
        (-.215, .300, .014, .014, .016, 2.0), (-.170, .301, .040, .034, .038, 2.0), (-.100, .302, .060, .050, .058, 2.1),
        (-.020, .305, .072, .054, .070, 2.1), (.060, .312, .083, .057, .084, 2.1), (.120, .322, .078, .056, .086, 2.1),
        (.170, .335, .054, .044, .066, 2.0), (.205, .347, .034, .032, .040, 2.0)]))
    # The muscles that beat the wing hang on a keel. They are a quarter of the animal.
    s.add('trunk', path([(0, .236, .150), (0, .216, .080), (0, .224, .000), (0, .246, -.070)], (.012, .013, .012, .010)), .045)
    s.add('trunk', ellipsoid((.043, .262, .070), (.046, .050, .092)), .035)
    s.add('trunk', capsule((.052, .285, .110), (.150, .338, .078), .038, .021, .006), .035)
    s.add('trunk', capsule((.030, .362, .060), (.140, .360, .082), .024, .019, .004), .030)  # Deltoid
    s.add('trunk', capsule((.026, .352, -.100), (.050, .358, .090), .018, .022, .003), .035)  # Blade and back
    s.add('trunk', ellipsoid((.040, .288, -.120), (.030, .038, .050)), .030)
    s.add('neck', path([(0, .334, .110), (0, .360, .205), (0, .386, .275), (0, .407, .340), (0, .424, .400)],
                       (.050, .036, .027, .0235, .0245), (1, 0, 0), .90), .035)
    s.add('neck', path([(0, .300, .190), (0, .345, .262), (0, .376, .325), (0, .398, .385)], (.024, .018, .015, .013)), .022)  # Windpipe and crop
    s.add('neck', path([(.016, .398, .300), (.026, .366, .232), (.034, .336, .170)], (.012, .016, .020)), .020)
    s.add('tail', path([(0, .300, -.150)] + TAIL, (.036, .024, .014, .0095, .0040), (1, 0, 0), .92), .020)
    for x, z in ((.036, -.462), (.076, -.436)):  # Rays of the tail
        s.add('tail', path([(.004, FIN, -.215), (.5 * x, FIN, -.330), (x, FIN, z)], (.0042, .0034, .0014)), .004)


def arm(s):
    s.add('arm', capsule(SHOULDER, ELBOW, .0270, .0175, .0050), .022)
    s.add('arm', capsule((.120, .352, .066), (.330, .357, .010), .0170, .0120, .0060), .012)  # Biceps
    s.add('arm', ellipsoid(ELBOW, (.0200, .0165, .0195)), .010)
    s.add('arm', capsule(ELBOW, WRIST, .0135, .0095, .0010), .012)
    s.add('arm', capsule((.400, .357, .012), (.660, .357, .098), .0135, .0072, .0045), .010)  # Extensors
    s.add('arm', capsule((.392, .349, -.006), (.700, .350, .096), .0115, .0065, .0030), .010)
    s.add('hand', ellipsoid(WRIST, (.0195, .0140, .0175)), .010)
    s.add('hand', capsule(WRIST, KNUCKLE, .0125, .0120, .0005), .010)
    s.add('hand', ellipsoid((KNUCKLE[0] - .004, LEVEL, KNUCKLE[2]), (.0170, .0135, .0160)), .008)
    # It walks on a pad under the wrist, with two short claws ahead of it.
    s.add('hand', ellipsoid((.866, LEVEL - .0105, .150), (.0240, .0085, .0170)), .008)
    for x, z in THUMBS:
        root = (.858 + .5 * x, LEVEL - .003, .160)
        s.add('hand', path([root, (.858 + .85 * x, LEVEL - .001, .160 + .5 * z), (.858 + x, LEVEL - .008, .160 + .78 * z)], (.0088, .0080, .0056)), .006)


def leg(s):
    s.add('leg', capsule(HIP, KNEE, .0300, .0175, .0060), .030)
    s.add('leg', capsule((.050, .270, -.150), (.082, .170, -.068), .0190, .0100, .0040), .018)
    s.add('leg', ellipsoid(KNEE, (.0135, .0150, .0145)), .010)
    s.add('leg', capsule((.082, .182, -.046), (.077, .100, -.096), .0165, .0078, .0045), .012)
    s.add('leg', capsule(KNEE, ANKLE, .0100, .0068), .010)
    s.add('leg', capsule((.080, .130, -.094), (.076, .072, -.128), .0060, .0045), .006)
    s.add('leg', ellipsoid(ANKLE, (.0085, .0100, .0100)), .008)
    s.add('leg', capsule(ANKLE, SOLE, .0070, .0085), .008)
    s.add('leg', ellipsoid((SOLE[0], .0125, SOLE[2] - .004), (.0135, .0095, .0150)), .008)
    x, _, z = SOLE
    for out, far in TOES:
        s.add('leg', path([(x + .3 * out, .014, z), (x + .75 * out, .0175, z + .45 * far), (x + out, .0085, z + far)], (.0070, .0066, .0050)), .0045)
        for t, y in ((.42, .0100), (.86, .0065)):
            s.add('leg', ellipsoid((x + (.3 + .7 * t) * out, y, z + t * far), (.0066, .0056, .0082)), .004)  # Pads
    s.add('leg', path([(x - .004, .014, z - .006), (x - .010, .0150, z - .024), (x - .014, .0075, z - .042)], (.0070, .0062, .0046)), .0045)


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', ellipsoid(p(0, -.002, .003), (.0290, .0290, .0330), ((1, 0, 0), p.u, p.f)), .016)
    s.add('head', loft([
        (-.024, .003, .0180, .0190, .0180, 2.0), (.004, .003, .0275, .0275, .0240, 2.1), (.030, .001, .0240, .0285, .0235, 2.2),
        (.054, -.002, .0155, .0295, .0208, 2.2), (.082, -.004, .0112, .0315, .0202, 2.2), (.115, -.006, .0094, .0300, .0188, 2.2),
        (.150, -.010, .0080, .0240, .0158, 2.2), (.178, -.016, .0066, .0160, .0108, 2.1), (.196, -.022, .0050, .0090, .0065, 2.0)], p), .012)
    # A keel on the bill grows with age. It stiffens a jaw that pulls sideways.
    s.add('head', path([p(0, -.022, .0240), p(0, .014, .0300), p(0, .050, .0285), p(0, .088, .0285), p(0, .124, .0225), p(0, .160, .0100)],
                       (.0036, .0044, .0046, .0044, .0040, .0034)), .009)
    s.add('head', path([p(.0170, .010, .0225), p(.0255, .030, .0225), p(.0225, .052, .0190), p(.0120, .068, .0150)],
                       (.0052, .0064, .0056, .0030)), .008)  # Brow
    s.add('head', path([p(.0245, .004, -.0060), p(.0255, .026, -.0110), p(.0170, .052, -.0120)], (.0058, .0060, .0040)), .010)  # Cheekbone
    s.add('head', ellipsoid(p(.0175, .034, .0050), (.0150, .0215, .0185), ((1, 0, 0), p.f, p.u)), .010)  # Flesh of the socket
    s.cut(ellipsoid(p(.0190, .072, .0030), (.0050, .0140, .0070), ((1, 0, 0), p.f, p.u)), .010)
    s.add('head', ellipsoid(p(.0170, .014, -.0200), (.0110, .0190, .0140), ((1, 0, 0), p.f, p.u)), .010)  # Jaw muscle
    s.add('jaw', path([jaw(.0145, .012, -.0295), jaw(.0112, .050, -.0325), jaw(.0068, .100, -.0335), jaw(.0034, .150, -.0328), jaw(.0008, .184, -.0308)],
                      (.0082, .0084, .0084, .0070, .0040)), .010)
    s.add('jaw', path([jaw(0, .040, -.0360), jaw(0, .096, -.0440), jaw(0, .140, -.0400), jaw(0, .184, -.0320)], (.0110, .0086, .0070, .0036)), .012)
    s.cut(GAP, .0015)
    # The hook comes last, so that the parting of the jaws leaves it whole.
    s.add('head', path([p(0, .180, -.0140), p(0, .200, -.0205), p(0, .2115, -.0310), p(0, .2125, -.0420)], (.0072, .0066, .0046, .0015)), .008)
    s.cut(path([p(.0122, .078, .0105), p(.0118, .088, .0080), p(.0108, .097, .0065)], (.0014, .0024, .0012)), .003)  # Nostril
    EYE.sculpt(s)


def sculpt():
    s = Sculpt()
    s.add('web', web(), 0)
    s.add('spar', bones_of_finger(FIRST, 1), .006)
    s.add('spar', bones_of_finger(SECOND, .85), .006)
    s.add('vane', vane(), 0)
    body(s)
    arm(s)
    leg(s)
    head(s)
    return s


def sheets(volume):
    out = []
    points, faces = quilt(*patches())
    half = np.maximum(WING.half(*points.T), .0006)
    for line, near, share, size in ((FINGER['A'], WING.a, WING.ta, 1), (FINGER['B'], WING.b, WING.tb, .85)):
        d = np.sqrt(((points[:, None] - line[None]) ** 2).sum(2))
        r = girth(d.argmin(1) / 399, size)
        half = np.maximum(half, .86 * np.sqrt(np.maximum(r * r - d.min(1) ** 2, 0)))
    out.append(('web', *slab(points, faces, height(*points.T), half)))
    rows, across = np.linspace(-.200, -.470, 15), np.linspace(0, 1, 7)
    grid = []
    for t in np.linspace(0, 1, 15):
        a, b = np.array((0, -.200 + t * (END[0, 1] + .200))), np.append(course(FAN, .14 + .86 * t), ())
        line = a + (b - a) * across[:, None]
        # The last row follows the end of the fan.
        line[:, 1] += smoothstep(.75, 1, t) * (np.interp(line[:, 0], END[:, 0], END[:, 1]) - line[:, 1])
        grid.append(line)
    points, faces = quilt(np.array(grid))
    out.append(('vane', *slab(points, faces, FIN, np.maximum(vane_half(*points.T), .0006))))
    return [m for part, p, f in out for m in ((part, p, f), (part, p * vec(-1, 1, 1), [tuple(reversed(q)) for q in f]))]


def slack(x, y, z):
    """Only the trunk and the root of the neck have loose skin."""
    wing = smoothstep(.014, .006, np.abs(y - height(x, z))) * smoothstep(.024, .034, x) * smoothstep(.12, .09, z)
    return (1 - wing) * smoothstep(.115, .075, x) * smoothstep(.215, .235, y) * smoothstep(.30, .22, z) * smoothstep(-.20, -.165, z)


def axes(fine=1.0):
    across = table((0, .0010), (.040, .0010), (.055, .0022), (.12, .0028), (.82, .0026), (.90, .0022), (1.0, .0028), (2.3, .0034))
    rise = table((0, .0011), (.030, .0011), (.05, .0020), (.292, .0022), (.300, .0010), (.367, .0009), (.374, .0016), (.39, .0011), (.480, .0011))
    ahead = table((-.62, .0028), (-.13, .0024), (-.10, .0014), (.00, .0018), (.02, .0026), (.13, .0024), (.24, .0024), (.36, .0020), (.40, .0011), (.65, .0011))
    return (axis(0, 2.29, lambda v: across(v) * fine), axis(-.006, .482, lambda v: rise(v) * fine), axis(-.58, .652, lambda v: ahead(v) * fine))


def layout():
    eye = EYE.c
    across = table((0, .0012), (.028, .0014), (.05, .0026), (.12, .0040), (.80, .0050), (.84, .0024), (.98, .0024), (1.02, .0050), (2.3, .0100))
    rise = table((0, .0013), (.030, .0013), (.05, .0030), (.20, .0034), (.31, .0030), (.330, .0015), (.39, .0015),
                 (eye[1] - .017, .0011), (eye[1] - .012, .0006), (eye[1] + .012, .0006), (eye[1] + .017, .0011), (.482, .0016))
    ahead = table((-.62, .0070), (-.16, .0040), (-.13, .0020), (-.02, .0020), (.00, .0034), (.13, .0040), (.145, .0028), (.24, .0026), (.36, .0024), (.40, .0018),
                  (eye[2] - .017, .0011), (eye[2] - .012, .0006), (eye[2] + .012, .0006), (eye[2] + .018, .0011), (.52, .0016), (.65, .0014))
    return axis(0, 1.02, across), axis(-.006, .482, rise), axis(-.50, .652, ahead)


SOFT = .0015  # The bill is too narrow for the usual round crease
THIN = ('web', 'spar', 'vane')
FACES = 8300
SEED = 11
LEVELS = (.27, .068, .018)
STRAND = (.33, .25, .16)
TEXELS = dict(head=3.4, jaw=3.4, neck=1.5, trunk=1.2, tail=1.3, vane=1.1, arm=1.2, hand=1.7, leg=1.7, web=1.0, spar=1.0)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges())


def bones():
    p = SKULL
    out = [('root', None, SPINE['root'], (0, .306, .050)), ('chest', 'root', SPINE['chest'], SPINE['breast']), ('belly', 'root', (0, .305, -.030), SPINE['rump'])]
    for i in range(4):
        out.append((f'neck{i}', f'neck{i - 1}' if i else 'chest', NECK[i], NECK[i + 1]))
    out += [('head', 'neck3', NECK[4], tuple(p(0, .170, -.005))), ('jaw', 'head', tuple(p(0, *JAW.hinge[1:])), tuple(p(*JAW.reach))),
            ('tongue', 'jaw', tuple(p(0, .050, -.026)), None), ('muzzle', 'head', tuple(p(0, .150, -.010)), None)]
    for i in range(3):
        out.append((f'tail{i}', f'tail{i - 1}' if i else 'belly', TAIL[i], TAIL[i + 1]))
    flat = lambda q: (q[0], float(height(*q)), q[1])
    for tag, x in (('L', -1), ('R', 1)):
        side = lambda q: (x * q[0], q[1], q[2])
        for n in ('eye', 'upper', 'lower'):
            out.append((n + tag, 'head', side(EYE.c), None))
        out += [('arm' + tag, 'chest', side(SHOULDER), side(ELBOW)), ('fore' + tag, 'arm' + tag, side(ELBOW), side(WRIST)),
                ('wrist' + tag, 'fore' + tag, side(WRIST), side(KNUCKLE))]
        for finger, line in (('A', FIRST), ('B', SECOND)):
            for i in range(3):
                out.append((f'finger{finger}{i}{tag}', f'finger{finger}{i - 1}{tag}' if i else 'wrist' + tag, side(flat(line[i])), side(flat(line[i + 1]))))
        for i, corners in enumerate(SAIL):
            out.append((f'membrane{i}{tag}', 'chest', side(flat(np.mean([HOLD[c] for c in corners], 0))), None))
        out += [('thigh' + tag, 'belly', side(HIP), side(KNEE)), ('shin' + tag, 'thigh' + tag, side(KNEE), side(ANKLE)),
                ('foot' + tag, 'shin' + tag, side(ANKLE), side((SOLE[0], .010, SOLE[2] + .05)))]
    return out


def region(bone):
    for names, parts in ((('root', 'chest', 'belly'), ('trunk',)), (('neck',), ('neck',)), (('head',), ('head',)), (('jaw',), ('jaw',)),
                         (('tail',), ('tail', 'vane')), (('arm', 'fore'), ('arm', 'web')), (('wrist',), ('hand',)),
                         (('finger',), ('spar', 'web'))):
        if bone.startswith(names):
            return parts
    return ('leg',)


def reach(points, part):
    out = {'trunk': .045, 'neck': .032, 'tail': .022, 'vane': .022, 'head': .005, 'jaw': .005, 'arm': .024, 'hand': .010, 'leg': .011}
    return np.select([part == n for n in out], list(out.values()), .02)


def special(points, part, weight):
    m, h, u = SKULL.local(points.T)
    EYE.weigh(points, weight)
    weight('muzzle', 0 * h)


def side_of(flat, p, q):
    """Metres from the line between two held points, towards the tip of the wing."""
    p, q = np.array(HOLD[p]), np.array(HOLD[q])
    way = (q - p) / np.linalg.norm(q - p)
    return (flat[:, 0] - p[0]) * -way[1] + (flat[:, 1] - p[1]) * way[0]


def drape(points, names, w):
    """Bones hold the skin along their length. In between it runs evenly from one to the next,
    and where nothing holds it a sail bone takes over."""
    flat, faces = quilt(*patches())
    n = len(flat)
    held, rows = [], []
    order = ('chest', 'root', 'belly', 'thighR', 'armR', 'foreR', 'wristR') + tuple(f'finger{f}{i}R' for f in 'AB' for i in range(3))
    slot = {k: i for i, k in enumerate(order)}

    def chain(line, joints, bone_names, soft):
        """Shares along a chain, handed over softly at each joint."""
        t = np.linalg.norm(np.diff(line, axis=0), axis=1)
        t = np.concatenate([[0], np.cumsum(t)])
        stops = [t[((line - np.asarray(j)) ** 2).sum(1).argmin()] for j in joints]
        out = np.zeros((len(line), len(order)))
        left = np.ones(len(line))
        for name, stop in zip(bone_names, stops):
            step = smoothstep(stop - soft, stop + soft, t)
            out[:, slot[name]] += left * (1 - step)
            left = left * step
        out[:, slot[bone_names[-1]]] += left
        return out
    lines = [(ARM, chain(ARM, [(ELBOW[0], ELBOW[2]), (WRIST[0], WRIST[2])], ('armR', 'foreR', 'wristR'), .030)),
             (FINGER['A'], chain(FINGER['A'], FIRST[1:3], ('fingerA0R', 'fingerA1R', 'fingerA2R'), .035)),
             (FINGER['B'], chain(FINGER['B'], SECOND[1:3], ('fingerB0R', 'fingerB1R', 'fingerB2R'), .035)),
             (FLANK, chain(FLANK, [(.066, .040), (.052, -.080), (.032, -.190)], ('chest', 'root', 'belly', 'thighR'), .050))]
    side = np.zeros((len(LEAD), len(order)))
    t = np.linspace(0, 1, len(LEAD))[:, None]
    side[:, slot['chest']] = (1 - smoothstep(.04, .34, t))[:, 0]
    side[:, slot['armR']] = (smoothstep(.04, .34, t) * (1 - smoothstep(.40, .75, t)))[:, 0]
    side[:, slot['foreR']] = smoothstep(.40, .75, t)[:, 0]
    lines.append((LEAD, side))
    best, taken = np.full(n, 9.), np.zeros((n, len(order)))
    for line, shares in lines:
        d = np.sqrt(((flat[:, None] - line[None]) ** 2).sum(2))
        k = d.argmin(1)
        nearer = d.min(1) < best - 1e-6
        best = np.where(nearer, d.min(1), best)
        taken[nearer] = shares[k[nearer]]
    # The whole width of a finger goes with its bone.
    a = np.sqrt(((flat[:, None] - FINGER['A'][None]) ** 2).sum(2))
    b = np.sqrt(((flat[:, None] - FINGER['B'][None]) ** 2).sum(2))
    hold = (best < 1e-3) | (a.min(1) < 1.2 * girth(a.argmin(1) / 399, 1)) | (b.min(1) < 1.2 * girth(b.argmin(1) / 399, .85))
    base = harmonic(n, faces, np.nonzero(hold)[0], taken[hold])
    # A hand's breadth from the nearest bone the skin belongs to its triangle alone.
    away = np.minimum(np.minimum(a.min(1), b.min(1)), best)
    away[hold] = 0

    kind = np.round(WING.grid(WING.kind, *flat.T))
    past_hip, past_batten = smoothstep(-.05, .05, side_of(flat, 'E', 'H')), smoothstep(-.05, .05, side_of(flat, 'E', 'B'))
    inner = kind == 0
    share = np.stack([inner * (1 - past_hip), inner * past_hip * (1 - past_batten), inner * past_hip * past_batten, kind == 1, kind == 2], 1)
    fill = smoothstep(0, .10, away)[:, None] * share
    # Match every point of both faces to the flat mesh.
    q = np.column_stack([np.abs(points[:, 0]), points[:, 2]])
    level_ = np.abs(points[:, 1] - height(*q.T)) < .016
    near_ = np.nonzero(level_)[0]
    d = np.stack([((q[i] - flat) ** 2).sum(1) for i in near_])
    k, ok = d.argmin(1), d.min(1) < 1e-8
    near_, k = near_[ok], k[ok]
    w[near_] = 0
    for tag, side_ in (('L', -1), ('R', 1)):
        here = points[near_, 0] * side_ > 0
        i, j = near_[here], k[here]
        for name, c in slot.items():
            target = names.index(name[:-1] + tag if name.endswith('R') else name)
            w[i, target] += (base[j, c] * (1 - fill[j].sum(1))).astype(np.float32)
        for m in range(len(SAIL)):
            w[i, names.index(f'membrane{m}{tag}')] = fill[j, m].astype(np.float32)
    # Four bones are all a point can keep. Fade the weakest so that the cut leaves no seam.
    top = np.sort(w[near_], 1)[:, -5:]
    w[near_] = np.maximum(w[near_] - top[:, :1], 0) + 1e-9
    w[near_] /= w[near_].sum(1, keepdims=True)
    print('draped', len(near_), 'points of', int(level_.sum()))
    return w


def veins():
    return []


def vessels(points, noise):
    """Vessels and cords of the wing, each from 0 to 1."""
    kind, along, across = (WING.read(n, points) for n in ('kind', 'along', 'across'))
    x, z = np.abs(points[:, 0]), points[:, 2]
    flat = np.column_stack([x, np.zeros_like(x), z])
    # A trunk vessel follows each bone. Branches leave it for the edge, wander and thin out.
    wander = .040 * noise(flat + 4, 4) + .0045 * noise(flat, 13)
    lane = (along + wander) * np.where(kind < .5, 11.0, 8.0) + 1.2 * across * (kind > .5)
    # Each branch parts in two on its way to the edge.
    off = np.abs(np.abs(np.mod(lane, 1) - .5) - .21 * smoothstep(.34, .95, across + .10 * np.sin(5 * np.floor(lane))))
    pitch = np.where(kind < .5, .095, .125) * np.where(kind < .5, .8 + .4 * across, .25 + .9 * along)  # Metres from one branch to the next
    width = .0024 * (1.15 - .80 * across) + .0003
    branch = np.exp(-((off * pitch) / width) ** 2) * smoothstep(1.02, .75, across) * smoothstep(.02, .06, across)
    edge, _, _ = plates(flat + np.column_stack([.010 * noise(flat, 30), 0 * x, .010 * noise(flat + 9, 30)]), .042, 11)
    mesh = np.exp(-(edge / .040) ** 2) * .55
    # Elastic cords fan out to the loose edge.
    cord = .5 + .5 * np.sin(2 * np.pi * (along * np.where(kind < .5, 52, 60) + 1.6 * noise(flat, 9)))
    cord *= smoothstep(.10, .45, across) * (kind < 1.5)
    ahead = kind > 1.5
    return np.where(ahead, .3 * branch, branch), np.where(ahead, .4 * mesh, mesh), cord, kind, along, across


def solid(points, part, noise):
    """How much stops the light: bone and flesh wholly, blood and cords in part."""
    branch, mesh, cord, kind, along, across = vessels(points, noise)
    skin = part('web')
    flat = np.column_stack([np.abs(points[:, 0]), 0 * points[:, 0], points[:, 2]])
    # Thicker beside the bones and the flank, in blotches, and in bars across the outer wing.
    shade = .30 * branch + .12 * mesh + .06 * cord + .20 * smoothstep(.006, .001, WING.read('free', points))
    shade += .13 * smoothstep(-.10, .55, noise(flat + 6, 5.5)) + .16 * smoothstep(.30, 0, across) * (kind < 1.5) + .12 * smoothstep(.55, .05, flat[:, 0])
    shade += .15 * smoothstep(.35, .8, np.sin(2 * np.pi * (along * 3.1 + .35 * noise(flat, 5)))) * (kind == 1) * smoothstep(.1, .4, across)
    vane_ = part('vane')
    return np.clip(1 - skin - vane_ + (skin + vane_) * np.clip(.30 + shade, 0, 1), 0, 1)


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    skin = part('web')
    branch, mesh, cord, kind, along, across = vessels(points, noise)
    lump = skin * (.00048 * branch + .00012 * mesh + .00008 * cord + .0004 * noise(points, 18))
    lump += .0010 * noise(points, 34) * part('trunk') + .0004 * noise(points, 60) * part('neck', 'arm', 'leg')
    lump += .0006 * part('arm', 'hand') * np.sin(2 * np.pi * (x + .004 * noise(points, 30)) / .013) * smoothstep(.45, .75, noise(points, 12) + .5)
    # Bare neck and face: rings of loose skin, then a net of creases.
    ring = np.sin(2 * np.pi * ((z * .80 + y * .60) + .0035 * noise(points, 40)) / .0115)
    bare = part('neck') * smoothstep(.245, .300, z)
    lump += .0011 * bare * ring * (.6 + .6 * noise(points, 25))
    face = part('head', 'jaw') * smoothstep(.076, .062, h - .25 * u + .003 * noise(points, 30))
    edge, _, _ = plates(points + .003 * np.column_stack([noise(points, 60), noise(points + 5, 60), noise(points + 9, 60)]), .0085, 5)
    lump += .00045 * face * (smoothstep(0, .30, edge) - .7) + .0005 * face * noise(points * vec(1, 2.2, .8), 70)
    r = EYE.distance(points)
    lump += .00035 * bump(r, 1.55, .25) * np.sin(r * 26 + 3 * noise(points, 90)) * part('head')
    # The bill grows in layers from its base, scored along its length.
    bill = part('head', 'jaw') * smoothstep(.066, .076, h - .25 * u + .003 * noise(points, 30))
    lump += bill * (.00022 * np.sin(2 * np.pi * (h + .8 * m + .002 * noise(points, 60)) / .0072) + .00035 * noise(points * vec(1, 1, .12), 190))
    scale = part('leg') * smoothstep(.150, .110, y)
    edge, _, _ = plates(points, .0065, 8)
    lump += scale * .00050 * (smoothstep(0, .25, edge) - .6)
    return lump


def paint(points, normals, part, noise, cavity):
    """Linear reflectance and what the surface is: 1 hair, .75 bare skin, .5 horn."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 9), noise(points, 48)
    back, breast, ruff = rgb(.058, .043, .034), rgb(.31, .225, .140), rgb(.44, .34, .225)
    skin, blush, dark = rgb(.185, .100, .070), rgb(.33, .125, .085), rgb(.040, .028, .024)
    sail, bone = rgb(.190, .098, .056), rgb(.080, .046, .032)
    horn_, pale = rgb(.060, .048, .042), rgb(.42, .335, .215)
    trunk = part('trunk')
    under = smoothstep(.25, -.35, normals[:, 1] + .12 * fine)
    c = np.tile(back, (len(points), 1))
    c = mix(c, breast, trunk * under * smoothstep(-.17, -.02, z + .02 * broad))
    c = mix(c, back * 1.5, .5 * trunk * smoothstep(-.05, .35, fine) * (1 - under))
    collar = np.maximum(trunk, part('neck')) * bump(z + .02 * fine - .10 * (y - .33), .195, .050)
    c = mix(c, ruff, np.clip(1.1 * collar, 0, 1))
    neck = part('neck') * smoothstep(.235, .275, z + .010 * fine)
    face = part('head', 'jaw')
    bare = np.maximum(neck, face)
    c = mix(c, skin * (1 + .30 * fine)[:, None], bare)
    c = mix(c, blush, bare * smoothstep(.0, .5, broad + .6 * fine) * .75)
    c = mix(c, blush * 1.25, .7 * face * bump(EYE.distance(points), 1.9, .55))
    c = mix(c, dark, .75 * face * smoothstep(1.55, 1.25, EYE.distance(points)))
    c = mix(c, dark, .60 * face * smoothstep(.018, .032, u + .004 * fine) * smoothstep(.06, .02, h))
    bill = face * smoothstep(.066, .076, h - .25 * u + .003 * noise(points, 30))
    c = mix(c, mix(np.tile(horn_, (len(points), 1)), pale, smoothstep(.085, .175, h + .012 * broad + .4 * (u + .01))), bill)
    c *= (1 + .35 * bill * noise(points * vec(1, 1, .12), 120))[:, None]
    # Arms, hands and legs are leather with a thin coat above the elbow.
    limb = part('arm', 'hand')
    c = mix(c, mix(np.tile(back, (len(points), 1)), skin * .62, smoothstep(.16, .34, x + .02 * broad)), limb)
    leg_ = part('leg')
    c = mix(c, skin * .75, leg_ * smoothstep(.155, .125, y + .010 * fine))
    c = mix(c, dark, .45 * part('hand'))
    # The wing: warm skin, dark along the bones, barred towards the edge.
    web_, spar = part('web', 'vane'), part('spar')
    branch, mesh, cord, kind, along, across = vessels(points, noise)
    flat = np.column_stack([x, 0 * x, z])
    c = mix(c, sail * (1 + .42 * noise(flat, 6) + .20 * noise(flat, 26))[:, None], web_)
    wing = part('web')
    c = mix(c, rgb(.33, .185, .100), wing * .75 * bump(across + .05 * noise(flat, 8), .56, .17) * (kind < 1.5) * smoothstep(-.35, .30, noise(flat + 3, 3.4) + .15))
    c = mix(c, dark, wing * .62 * smoothstep(.050, .008, WING.read('free', points) + .020 * noise(flat, 14)))
    c = mix(c, bone, np.clip(wing * (.85 * branch + .40 * mesh + .10 * cord), 0, 1))
    c = mix(c, bone, spar * (.9 - .25 * fine))
    c = mix(c, dark, .5 * wing * (kind > 1.5))
    c = mix(c, bone, .45 * wing * smoothstep(.35, .8, np.sin(2 * np.pi * (along * 3.1 + .35 * noise(flat, 5)))) * (kind == 1) * smoothstep(.1, .4, across))
    c = mix(c, dark, .5 * part('vane') * smoothstep(-.42, -.47, z + .015 * fine))
    lining = face * smoothstep(.0025, .0008, GAP.f(points.T)) * smoothstep(.0105, .0075, m) * smoothstep(.19, .16, h)
    c = mix(c, rgb(.19, .070, .062) * (.3 + .7 * smoothstep(CORNER, .13, h))[:, None], lining)
    hair = np.maximum(trunk, np.maximum(part('neck') * (1 - neck), limb * smoothstep(.34, .16, x + .02 * broad)))
    hair = np.maximum(hair, np.maximum(leg_ * smoothstep(.125, .155, y), .8 * part('tail') * smoothstep(-.30, -.20, z)))
    code = .75 + .25 * np.clip(hair, 0, 1)
    code = np.where(bill > .5, .5, code)
    c *= (1 - .55 * cavity * (1 - .7 * wing))[:, None]
    c *= (1 + .10 * fine + .07 * broad)[:, None]
    return np.clip(c, .004, .8), code


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, min(level + 1, 3)))
    if level == 3:
        return out
    x, _, z = SOLE
    for tag, side in (('L', -1), ('R', 1)):
        for px, far in TOES + ((-.014, -.042),):
            way, tip = np.sign(far), z + far
            at = lambda dx, y, dz: (side * (x + px + dx), y, tip + way * dz)
            out.append(horn([at(0, .0090, -.002), at(.05 * px, .0125, .007), at(.12 * px, .0090, .016), at(.16 * px, .0015, .021)],
                            (.0040, .0042, .0028, .0006), names.index('foot' + tag), level, .85, sides=10, fine=3))
        for px, far in THUMBS:
            at = lambda dx, y, dz: (side * (.858 + px + dx), LEVEL + y, .160 + .78 * far + dz)
            out.append(horn([at(0, -.007, -.003), at(.05 * px, -.004, .008), at(.12 * px, -.008, .018), at(.16 * px, -.017, .023)],
                            (.0046, .0047, .0031, .0006), names.index('wrist' + tag), level, .85, sides=10, fine=3))
    # A ruff of stiff plumes hides the seam between the coat and the bare neck, and warms the shoulders.
    count = (170, 80, 30)[level]
    rng = np.random.default_rng(4)
    a = rng.uniform(-2.9, 2.9, count)  # Round the neck from the nape
    s = np.sort(rng.uniform(0, 1, count))
    c = np.column_stack([np.zeros(count), .358 - .014 * s, .238 - .070 * s])
    roots = (c + np.column_stack([np.sin(a), .85 * np.cos(a), -.60 * np.cos(a)]) * (.034 + .022 * s)[:, None]).astype(np.float32)
    for _ in range(25):
        roots = volume.settle(roots, 1)
    n = volume.normal(roots)
    lie = np.array((0, -.25, -1)) - n * (n @ np.array((0, -.25, -1)))[:, None]
    bone, weight = skin(roots)
    out.append(locks(bone, weight, roots, n, lie, rng.uniform(.060, .105, count), rng.uniform(.0052, .0085, count) * (1, 1.4, 2.2)[level],
                     (4, 2, 1)[level], 6, lift=.55, hang=.20, pale=np.clip(.75 - .7 * s + rng.normal(0, .15, count), 0, 1)))
    if level > 1:
        return out
    out += hackles(names, volume, skin, [(.470, .418), (.463, .392), (.448, .362), (.432, .335)], (.018, .026, .024, .016), (46, 18)[level], (.0008, .0014)[level], 9,
                   scatter=.0040, segments=(3, 1)[level])
    out.append(JAW.tongue(names, level, .055, .085, width=.0052, depth=-.0262, thick=.0024))
    return out
