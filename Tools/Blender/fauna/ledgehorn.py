"""Ledgehorn: a sure-footed climber of cliffs, built from the feet up.

Why it looks like this:
- Hunters own the open ground, so it owns the steep. Each toe is a hard horn rim
  round a soft grey sole that spreads under load and grips like rubber. The
  dewclaws reach down and back and brake on the way down.
- It pulls itself up. The blades and the muscle over them stand in a hump above
  a deep, narrow chest that lets it press against a wall.
- Cannons are short and knees are thick and callused, because it kneels to pass
  under an overhang and pushes up from there. All four feet fit on a plate.
- The neck is short and the head small, close over the fore feet. Only the horns
  are large. They sweep back and out, clear of the rock beside it.
- Slate above, pale below and at the rump: from under a cliff it is a shadow,
  and the young follow the pale patch from hold to hold.
"""
import functools

import numpy as np

from anatomy import (HORN, Ear, Eye, Jaw, arm, hackles, hind, lerp, locks, loose, mix, one, region, rgb, shift,  # noqa: F401 build.py asks for region
                     skeleton, strip)
from sculpt import (Frame, Sculpt, Shape, bump, capsule, ellipsoid, focus, loft, path, smoothstep, spline, vec)

NAME = 'Ledgehorn'

FRONT = dict(crest=(.046, .838, .190), shoulder=(.100, .650, .345), elbow=(.100, .492, .222),
             carpus=(.090, .284, .278), fetlock=(.090, .102, .262), coronet=(.091, .055, .290), toe=(.092, .0, .310))
REAR = dict(crest=(.060, .790, -.255), shoulder=(.078, .718, -.335), elbow=(.120, .545, -.212),
            carpus=(.104, .338, -.428), fetlock=(.100, .108, -.384), coronet=(.100, .057, -.352), toe=(.100, .0, -.332))

SKULL = Frame((0, .946, .652), -38)
EYE = Eye(SKULL, (.0395, .056, .0150), .0180, (.95, .28, .06), (.97, .20), (.66, .54))
MOUTH = .158
JAW = Jaw(SKULL, (.030, .014, -.026), 5, MOUTH, (0, .212, -.066))
GAP = JAW.mouth(.254, -.0345, -.0390, -.0290, .0135, .0060, .0040, .0007)
EAR = Ear(SKULL(.038, -.024, .012), (.93, .26, -.30), (.30, -.05, .95), .112, .0240, (2.65, 1.00), .012, 2.3, .55)

SPINE = [(0, .765, -.270), (0, .775, -.185), (0, .776, -.090), (0, .775, .010), (0, .785, .110), (0, .790, .200)]
NECK = [(0, .768, .310), (0, .808, .404), (0, .850, .493), (0, .891, .570), (0, .925, .620)]
TAIL = [(0, .752, -.432), (0, .742, -.466), (0, .722, -.494), (0, .697, -.514), (0, .670, -.526), (0, .642, -.532)]
LIMB = .79  # The shared limbs were measured on a taller animal

H = .60  # Head shapes are written in units of a skull 0.42 long

# Horn, from the brow over the back and outwards. Rows are place and half width.
CURVE = np.array([(.0270, .952, .664, .0330), (.0350, 1.020, .690, .0345), (.0540, 1.104, .674, .0325), (.0900, 1.172, .606, .0290),
                  (.1400, 1.200, .514, .0240), (.1960, 1.184, .426, .0180), (.2460, 1.140, .364, .0110), (.2780, 1.090, .336, .0022)])
ROOT = CURVE[0, :3].astype(np.float32)
KNOBS = 15


def P(x, h, u):
    return SKULL(x * H, h * H, u * H)


class Scaled:
    """Passes shapes to a sculpt at another size, so that shared limbs keep their proportions."""

    def __init__(self, sculpt, size):
        self.sculpt, self.size = sculpt, size

    def add(self, part, shape, k=.02):
        z = self.size
        self.sculpt.add(part, Shape(lambda q: shape.f([c / z for c in q]) * z, shape.lo * z, shape.hi * z), k * z)


def larger(limb):
    return {k: tuple(c / LIMB for c in v) for k, v in limb.items()}


def body(s):
    s.add('trunk', loft([
        (-.472, .706, .020, .034, .044, 2.0), (-.425, .706, .072, .078, .092, 2.1), (-.340, .692, .106, .092, .118, 2.2),
        (-.240, .684, .112, .100, .134, 2.2), (-.130, .672, .126, .114, .172, 2.2), (-.010, .654, .141, .130, .200, 2.2),
        (.100, .646, .141, .152, .216, 2.15), (.200, .650, .118, .172, .222, 2.1), (.280, .660, .090, .168, .206, 2.0),
        (.345, .672, .062, .130, .166, 2.0), (.405, .680, .028, .070, .092, 2.0)]))
    # Tall spines carry the hump. The back falls away behind it.
    s.add('trunk', path([(0, .768, -.420), (0, .780, -.300), (0, .786, -.150), (0, .818, -.010), (0, .872, .085), (0, .912, .175),
                         (0, .908, .255), (0, .870, .330)], (.020, .019, .019, .024, .034, .041, .041, .034)), .055)
    s.add('trunk', capsule((.034, .776, -.300), (.040, .778, .110), .030, .031, .006), .040)  # Longissimus
    s.add('trunk', ellipsoid((.050, .832, .190), (.046, .074, .118)), .050)  # Trapezius
    s.add('trunk', ellipsoid((.092, .700, .180), (.050, .118, .108)), .060)  # Sling of the blade
    s.add('trunk', path([(0, .500, .372), (0, .462, .300), (0, .444, .200), (0, .448, .080), (0, .474, -.050)], (.036, .044, .044, .036, .024)), .060)  # Keel
    s.add('trunk', ellipsoid((.042, .570, .350), (.050, .080, .050)), .055)  # Breast
    s.add('trunk', path([(.098, .762, -.150), (.128, .672, -.120), (.114, .560, -.035), (.060, .480, .060)], (.012, .013, .012, .010)), .032)
    s.add('trunk', ellipsoid((.055, .690, -.370), (.058, .092, .088)), .050)
    s.cut(ellipsoid((.142, .726, -.190), (.034, .050, .046)), .040)  # Hollow of the flank
    # A short, deep neck that hangs from the hump like a crane.
    s.add('neck', path([(0, .764, .250), (0, .806, .368), (0, .848, .478), (0, .890, .562), (0, .924, .616)], (.112, .096, .074, .057, .047), (1, 0, 0), .84), .040)
    s.add('neck', path([(0, .900, .225), (0, .912, .345), (0, .934, .465), (0, .964, .560), (0, .980, .606)], (.036, .036, .029, .023, .019)), .050)
    s.add('neck', path([(0, .600, .390), (0, .684, .476), (0, .768, .562), (0, .836, .620), (0, .868, .650)], (.064, .058, .046, .036, .025)), .050)
    s.add('neck', path([(.022, .936, .588), (.050, .874, .480), (.070, .824, .360), (.062, .800, .240)], (.021, .032, .044, .038)), .030)
    s.add('neck', path([(.026, .888, .628), (.042, .808, .556), (.056, .722, .466), (.086, .660, .390)], (.014, .019, .025, .030)), .020)  # Brachiocephalic
    s.add('neck', ellipsoid((.076, .742, .352), (.046, .086, .066)), .050)  # Fills the hollow before the blade
    s.add('neck', path([(.018, .856, .640), (.024, .752, .572), (.024, .650, .480)], (.009, .013, .016)), .014)
    s.add('tail', path([(0, .762, -.400)] + TAIL, (.030, .024, .020, .018, .015, .012, .006), (1, 0, 0), .8), .030)


def head(s):
    jaw = lambda x, h, u: JAW(x * H, h * H, u * H)
    tube = lambda points, radii: path([P(*q) for q in points], [r * H for r in radii])
    under = lambda points, radii: path([jaw(*q) for q in points], [r * H for r in radii])
    axes = ((1, 0, 0), SKULL.f, SKULL.u)
    s.add('head', ellipsoid(P(0, .000, .000), (.062 * H, .066 * H, .070 * H), axes), .018)
    # Short and deep, with a bowed bridge that warms thin air and a narrow, nimble muzzle.
    s.add('head', loft([(h * H, c * H, w * H, t * H, b * H, e) for h, c, w, t, b, e in (
        (-.045, .000, .050, .046, .050, 2.0), (.030, .004, .074, .062, .070, 2.1), (.100, .000, .074, .068, .078, 2.2),
        (.165, -.006, .060, .072, .066, 2.3), (.230, -.010, .050, .068, .054, 2.3), (.290, -.016, .0455, .059, .046, 2.35),
        (.335, -.024, .0440, .050, .041, 2.4), (.372, -.034, .0415, .038, .034, 2.4), (.398, -.042, .0330, .026, .025, 2.2), (.410, -.046, .0220, .015, .016, 2.0))], SKULL), .018)
    s.add('head', tube([(0, .11, .062), (0, .20, .062), (0, .29, .042), (0, .35, .020)], (.013, .014, .013, .011)), .016)
    # Horn cores rise from a thick brow and meet between the eyes.
    s.add('head', tube([(.020, .080, .050), (.030, .045, .056)], (.030, .036)), .014)
    s.add('head', path([tuple(CURVE[0, :3]), tuple(CURVE[0, :3] * .72 + CURVE[1, :3] * .28)], (.0360, .0365)), .012)
    s.add('head', tube([(.052, .040, .042), (.066, .078, .052), (.065, .120, .046), (.050, .155, .026)], (.0115, .0120, .0110, .0080)), .012)  # Brow
    s.add('head', tube([(.060, .050, -.012), (.069, .080, -.018), (.066, .118, -.016), (.050, .152, -.006)], (.0115, .0100, .0092, .0070)), .012)
    s.add('head', tube([(.064, .014, -.030), (.074, .058, -.032), (.064, .125, -.034), (.048, .210, -.034), (.042, .260, -.034)], (.0110, .0110, .0100, .0080, .0055)), .010)
    s.cut(ellipsoid(P(.060, .180, .006), (.013 * H, .042 * H, .019 * H), axes), .012)
    s.add('head', ellipsoid(P(.045, .072, -.064), (.027 * H, .058 * H, .052 * H), axes), .012)  # Masseter
    s.add('head', tube([(.044, .080, -.054), (.041, .150, -.054), (.038, .215, -.053), (.0365, MOUTH / H + .002, -.053)], (.029, .0245, .0190, .0125)), .012)
    s.add('jaw', under([(.043, .070, -.080), (.037, .150, -.076), (.032, .215, -.068), (.030, MOUTH / H + .002, -.061)], (.027, .0220, .0175, .0110)), .014)
    for points, radii in (([(.050, .028, -.058), (.050, .052, -.094), (.042, .105, -.104), (.032, .190, -.094), (.024, .270, -.084), (.016, .335, -.077), (.006, .366, -.072)],
                           (.0165, .0160, .0155, .0150, .0150, .0150, .0135)),
                          ([(0, .100, -.094), (0, .200, -.086), (0, .300, -.079), (0, .362, -.074)], (.024, .024, .0205, .0165))):
        s.add('jaw', under(points, radii), .010)
    s.add('jaw', under([(0, .336, -.080), (0, .370, -.074)], (.0190, .0150)), .008)
    s.add('head', tube([(.0290, .245, -.040), (.0310, .310, -.044), (.0280, .365, -.052)], (.0165, .0165, .0150)), .008)
    s.cut(GAP, .002)
    s.add('head', tube([(.0365, MOUTH / H + .004, -.0510), (.0390, .305, -.0545), (.0380, .345, -.0600), (.0275, .384, -.0655), (0, .3985, -.0660)],
                       (.0055, .0082, .0100, .0108, .0110)), .005)
    s.add('jaw', under([(.0320, MOUTH / H + .006, -.0570), (.0300, .305, -.0590), (.0260, .345, -.0605), (.0170, .374, -.0605), (0, .3840, -.0600)],
                       (.0055, .0064, .0072, .0078, .0080)), .005)
    # Comma nostrils, close together above a split lip that picks moss from a crack.
    s.add('head', tube([(.0270, .394, -.040), (.0390, .380, -.018), (.0390, .350, .000), (.0320, .325, .006)], (.0088, .0100, .0092, .0066)), .008)
    s.cut(tube([(.0165, .409, -.040), (.0310, .403, -.028), (.0430, .381, -.0085), (.0425, .354, -.0015)], (.0042, .0066, .0064, .0034)), .003)
    s.cut(tube([(.0310, .403, -.028), (.020, .370, -.026)], (.0058, .0046)), .002)
    s.cut(tube([(0, .418, -.038), (0, .410, -.068)], (.0032, .0048)), .005)
    EYE.sculpt(s)
    del s.steps[-2]  # The shared tear trough is finer than a cell on so small an eye
    at = lambda a, h, f: EYE.c + (EYE.along * a + EYE.rise * h + EYE.out * f) * EYE.r
    s.cut(path([at(1.00, -.04, .80), at(1.30, -.20, .62)], (.0022, .0014)), .004)
    EAR.sculpt(s)


TOE = .076  # Length of one claw along the ground


def cloven(s, part, limb, size=1.0):
    """Two blunt claws set apart, each a hard rim round a soft sole, and two dewclaws that work."""
    f, c = limb['fetlock'], limb['coronet']
    x, z = limb['toe'][0], limb['toe'][2]
    q = lambda r: r * size
    s.add(part, capsule(f, c, q(.0175), q(.0205), .001), .010)
    s.add(part, capsule(shift(f, 0, -.004, q(-.012)), shift(c, 0, .000, q(-.020)), q(.0115), q(.0150)), .012)
    for side in (-1, 1):
        out = side * q(SPLIT)
        s.add(part, capsule(shift(c, out * .55, .004, -.002), (x + out * 1.02, q(.029), z - q(.006)), q(.0155), q(.0160)), .006)
        s.add(part, ellipsoid((x + out, q(.0290), z - q(.004)), (q(.0168), q(.0125), q(.0300)), ((1, 0, 0), (0, 1, .34), (0, -.34, 1))), .006)
        s.add(part, Shape(*wall((x + out, z), side, size)), .0030)
        s.add(part, Shape(*pad((x + out, z), side, size)), .0016)
        # Dewclaws hang low and point back, clear of the pastern.
        s.add(part, path([shift(f, side * q(.011), q(-.008), q(-.012)), shift(f, side * q(.018), q(-.028), q(-.025)), shift(f, side * q(.021), q(-.048), q(-.031))],
                         (q(.0110), q(.0098), q(.0044))), .008)


SPLIT = .0176  # Half the distance between the two claws


def rounded(r, *sides):
    """A convex solid from the distances to its sides, with every edge rounded."""
    q = [d + r for d in sides]
    return np.sqrt(sum(np.maximum(d, 0) ** 2 for d in q)) + np.minimum(functools.reduce(np.maximum, q), 0) - r


def outline(z, back, toe, half):
    """Half width of a claw along its length: blunt at the toe, full at the heel."""
    t = np.clip((z - back) / (toe - back), 0, 1)
    return half * np.sqrt(np.clip(1 - (1 - np.minimum(t / .30, 1)) ** 2, 0, 1)) * np.clip(1 - t ** 3.4, 0, 1) ** .5


def within(at, side, size, lean, f):
    """A shape in the frame of one claw, spread at the toe and leaning back."""
    x0, z0 = at

    def g(p):
        x, y, z = (p[0] - x0) / size, p[1] / size, (p[2] - z0) / size
        z = z + lean * y
        x = x - side * .17 * np.maximum(z + .008, 0) + side * .08 * y
        return f(x, y, z) * size
    r = .064 * size
    return g, (x0 - r, -.004, z0 - r), (x0 + r, .050 * size, z0 + r)


def wall(at, side, size):
    """Horn on the front and the flanks, high at the toe and low at the heel."""
    def f(x, y, z):
        h = np.clip(y / .034, 0, 1)
        back, toe = -.031 + .003 * h, .043 - .006 * h
        top = .014 + .017 * smoothstep(-.030, .026, z)
        return rounded(.0042, (np.abs(x) - outline(z, back, toe, .0178 - .0020 * h)) * .8, back - z, z - toe, y - top, .0022 - y)
    return within(at, side, size, .42, f)


def pad(at, side, size):
    """The sole: grey rubber that shows as a lip under the rim and swells at the heel."""
    def f(x, y, z):
        slab = rounded(.0028, (np.abs(x) - outline(z, -.036, .0425, .0176)) * .8, -.036 - z, z - .0425, y - .0060, .0002 - y)
        heel = np.sqrt((x / .0158) ** 2 + ((y - .0120) / .0122) ** 2 + ((z + .0300) / .0165) ** 2) - 1
        return np.minimum(slab, heel * .0122)
    return within(at, side, size, .20, f)


def knuckle(s, limb):
    """The wrist it kneels on: broad, flat in front and padded."""
    c = limb['carpus']
    s.add('front', ellipsoid(shift(c, .001, .004, .007), (.0300, .0370, .0245)), .012)
    s.add('front', ellipsoid(shift(c, 0, -.008, .021), (.0215, .0275, .0125)), .007)
    s.add('front', capsule(shift(c, 0, .010, -.016), shift(c, 0, -.030, -.015), .0120, .0095), .010)


def cannon(s, part, c, f, size):
    s.add(part, capsule(c, f, .0165 * size, .0150 * size, 0, (1, 0, 0), .92), .013)
    s.add(part, capsule(shift(lerp(c, f, .06), 0, 0, -.015), shift(f, 0, .016, -.015), .0080 * size, .0080 * size), .0045)
    s.add(part, ellipsoid(shift(f, 0, .002, .001), (.0205 * size, .0230 * size, .0215 * size)), .011)


def sheets(volume):
    return EAR.sheets(volume, 20, 10)


def slack(x, y, z):
    face = smoothstep(.630, .705, z) * smoothstep(.75, .83, y)
    tail = smoothstep(-.44, -.48, z)
    return smoothstep(.40, .56, y) * (1 - face) * (1 - .8 * tail) * (1 - EAR.near(x, y, z)) * (1 - .55 * smoothstep(.80, .95, y))


def sculpt():
    s = Sculpt()
    body(s)
    limbs = Scaled(s, LIMB)
    arm(limbs, 'front', larger(FRONT), 1.14, 1)
    cannon(s, 'front', FRONT['carpus'], FRONT['fetlock'], 1.20)
    knuckle(s, FRONT)
    hind(limbs, 'rear', larger(REAR), 1.12)
    s.add('rear', ellipsoid(shift(REAR['elbow'], -.010, .070, -.060), (.050, .100, .085)), .045)  # The push comes from here
    cloven(s, 'front', FRONT, 1.05)
    cloven(s, 'rear', REAR, .98)
    head(s)
    return s


def axes(fine=1.0):
    a = (focus(0, .200, .0021, .03, (EYE.c[0], .024, .00072)),
         focus(-.010, 1.120, .0034, .05, (.022, .050, .0012), (.270, .090, .0020), (.900, .120, .0014), (EYE.c[1], .022, .00072)),
         focus(-.560, .900, .0034, .05, (.298, .060, .0012), (-.345, .060, .0012), (-.42, .05, .0018), (.755, .115, .0014), (EYE.c[2], .026, .00072)))
    return tuple(np.interp(np.linspace(0, len(v) - 1, int(len(v) / fine)), np.arange(len(v)), v) for v in a)


def layout():
    eye = EYE.c
    return (focus(0, .200, .0026, .05, (eye[0], .017, .0008)),
            focus(-.010, 1.120, .0056, .05, (.022, .034, .0016), (.190, .200, .0034), (eye[1], .017, .0008), (.840, .040, .0017), (.480, .05, .0030)),
            focus(-.560, .900, .0058, .05, (.298, .048, .0017), (-.345, .050, .0017), (-.430, .050, .0026), (-.51, .03, .0024), (eye[2], .017, .0008), (.842, .045, .0014)))


THIN = ('ear',)
FACES = 27000
SEED = 11
LEVELS = (.32, .088, .027)
STRAND = (.045, .034, .026)
TEXELS = dict(head=2.0, jaw=1.9, ear=1.4, earroot=1.6, front=1.35, rear=1.25, neck=.95, trunk=.80, tail=.80)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    """Horns and beard are bones of their own, so that one mesh serves a kid, a ewe and an old ram.
    The game sizes them. They come last because the shared motion code does not know them."""
    more = [('hornR', 'head', ROOT, None), ('hornL', 'head', tuple(ROOT * vec(-1, 1, 1)), None), ('beard', 'jaw', tuple(JAW(0, .150, -.056)), None)]
    return skeleton(SPINE, NECK, TAIL, (0, .690, -.02), (0, .520, -.03), (0, .740, .32), (0, .720, -.42), SKULL, (0, .115, -.044),
                    (0, .195, -.014), (0, .19, -.012), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')), more)


def reach(points, part):
    y = points[:, 1]
    limb = np.interp(y, (.04, .075, .12, .26, .33, .45, .58, .72), (.003, .007, .011, .013, .017, .024, .042, .050))
    out = {'trunk': .060, 'neck': .046, 'tail': .022, 'head': .006, 'jaw': .006, 'ear': .010, 'earroot': .010}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .75 * smoothstep(.62, .50, y) * bump(z, -.05, .16) * (part == 'trunk'))
    weight('muzzle', smoothstep(.170, .228, h) * smoothstep(-.070, -.028, u) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    return [([P(.052, .245, -.032), P(.058, .200, -.032), P(.066, .160, -.050), P(.066, .110, -.085)], .0009, .0021),
            ([P(.058, .200, -.032), P(.058, .180, .000), P(.055, .150, .014)], .0007, .0018),
            ([(.108, .500, .300), (.112, .410, .275), (.106, .320, .285)], .0012, .0034),
            ([(.150, .520, -.200), (.138, .440, -.290), (.120, .370, -.390)], .0012, .0034)]


def horny(points, part):
    """The rim of each claw and the dewclaws, and what lies inside the rim."""
    x, y, z = points.T
    legs = part('front', 'rear')
    claw, sole = np.zeros(len(points)), np.zeros(len(points))
    for limb, size, on in ((FRONT, 1.05, z > 0), (REAR, .98, z < 0)):
        near = np.nonzero(on & (y < .085))[0]
        q = np.array([np.abs(x[near]), y[near], z[near]])
        hard, soft, dew = (np.full(len(near), 1.) for _ in range(3))
        for side in (-1, 1):
            at = limb['toe'][0] + side * SPLIT * size, limb['toe'][2]
            hard = np.minimum(hard, wall(at, side, size)[0](q))
            soft = np.minimum(soft, pad(at, side, size)[0](q))
            f = limb['fetlock']
            dew = np.minimum(dew, capsule(shift(f, side * .0185 * size, -.031 * size, -.0265 * size), shift(f, side * .021 * size, -.049 * size, -.031 * size), .0094 * size, .0044 * size).f(q))
        sole[near] = smoothstep(.0010, -.0006, soft - hard) * smoothstep(.0030, .0012, soft)
        claw[near] = np.maximum(smoothstep(.0022, .0006, hard) * smoothstep(.034 * size, .031 * size, y[near]), smoothstep(.0030, .0010, dew)) * (1 - sole[near])
    return claw * legs, sole * legs


def callus(points):
    """Bare skin over the front of the knee."""
    c = FRONT['carpus']
    return smoothstep(1.15, .75, np.sqrt(((np.abs(points[:, 0]) - c[0]) / .021) ** 2 + ((points[:, 1] - c[1] + .006) / .030) ** 2)) * smoothstep(c[2] + .006, c[2] + .018, points[:, 2])


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    coat = part('trunk', 'neck', 'front', 'rear', 'tail')
    lump = noise(points, 34) * .0009 * coat
    # A short dense coat that parts in slabs over the shoulder, the breast and the haunch.
    lie = points * vec(1, .30, .75)
    lump += (.0011 * noise(lie, 46) + .0007 * noise(lie + .7, 105)) * coat * smoothstep(.40, .56, y)
    crest = bump(np.abs(x), 0, .030) * part('trunk', 'neck') * smoothstep(.77, .83, y - .25 * np.maximum(z - .3, 0))
    lump += .0016 * crest * (1 + noise(points * vec(1, 1, .25), 60))
    fold = np.maximum(bump(z, .22, .06) * bump(y, .50, .06), bump(z, -.21, .05) * bump(y, .55, .06))
    lump += .0005 * fold * np.sin(2 * np.pi * (.8 * y + .6 * z + .010 * noise(points, 15)) / .017)
    r = EYE.distance(points)
    lump += .0003 * bump(r, 1.42, .17) * np.sin(r * 32 + 3 * noise(points, 100)) * part('head')
    lip = smoothstep(.155, .180, h) * bump(u, -.034, .013)
    lump += .0004 * lip * np.sin(2 * np.pi * (h + .002 * noise(points, 130)) / .0042)
    lump += .0006 * smoothstep(.17, .21, h) * noise(points, 140) * part('head')
    knee = callus(points) * part('front')
    lump = lump * (1 - knee) + knee * (.0008 * noise(points, 170) + .0002 * np.sin(2 * np.pi * (y + .003 * noise(points, 60)) / .0065))
    claw, sole = horny(points, part)
    lump *= (1 - claw) * (1 - sole)
    # Growth bands run round the horn wall. The sole is a grid of fine creases.
    lump += claw * (.00013 * np.sin(2 * np.pi * y / .0034 + 2.2 * noise(points, 50)) + .0004 * noise(points * vec(1, .2, 1), 190))
    lump += sole * (.0004 * noise(points, 260) + .00035 * np.sin(2 * np.pi * (z + .25 * np.abs(x)) / .0042 + 2 * noise(points, 90)))
    return lump


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 8), noise(points, 44)
    lie = noise(points * vec(1, .22, .7), 70)
    slate, umber, soot = rgb(.098, .080, .066), rgb(.046, .036, .029), rgb(.013, .011, .010)
    chalk, straw, skin = rgb(.56, .51, .43), rgb(.215, .165, .115), rgb(.060, .048, .048)
    body_ = part('trunk', 'neck', 'front', 'rear', 'tail')
    c = np.tile(slate, (len(points), 1))
    # Slate over the back, warmer on the flank, and a dark band where flank meets belly.
    side = np.abs(x) + .012 * broad
    c = mix(c, umber, .85 * smoothstep(.66, .82, y - .12 * np.maximum(z - .25, 0) + .02 * broad) * part('trunk', 'neck'))
    c = mix(c, straw, .55 * smoothstep(.76, .60, y + .02 * broad) * smoothstep(.40, .50, y) * part('trunk', 'rear'))
    c = mix(c, straw * .8, .45 * part('neck') * smoothstep(.38, .60, z) * smoothstep(.0, -.6, normals[:, 1] - .3 * normals[:, 2]))
    keel = y - np.interp(z, (-.34, -.20, 0, .20, .30), (.590, .560, .512, .482, .500))
    belly = smoothstep(.012, -.016, keel + .008 * broad + .006 * fine) * part('trunk') * smoothstep(.20, .08, z)  # The breast stays the colour of the elbows beside it
    c = mix(c, soot * 1.7, .85 * bump(keel - .030 + .008 * broad, 0, .024) * part('trunk') * smoothstep(-.30, -.20, z) * smoothstep(.32, .22, z))
    c = mix(c, chalk, .92 * belly)
    # The pale rump that the next in line follows.
    rump = part('trunk', 'rear', 'tail') * smoothstep(-.350, -.400, z + .010 * fine + .30 * np.maximum(0, .56 - y)) * smoothstep(.52, .58, y) * smoothstep(.784, .760, y + .006 * fine)
    c = mix(c, chalk, .94 * rump)
    # One dark line from the poll to the tail.
    line = bump(side, 0, .0185) * smoothstep(.74, .78, y) * part('trunk', 'neck', 'tail') + part('tail') * smoothstep(.2, .7, -normals[:, 2] + .5 * normals[:, 1]) * .8
    c = mix(c, soot, .92 * np.clip(line, 0, 1))
    # Dark fronts and pale backs to the legs.
    leg = part('front', 'rear')
    shin = smoothstep(-.35, .35, normals[:, 2] + .3 * np.sign(x) * normals[:, 0] + .2 * fine)
    c = mix(c, soot * 2.0, .82 * leg * smoothstep(.51, .31, y + .02 * broad) * shin)
    c = mix(c, chalk * .55, .66 * leg * smoothstep(.47, .30, y + .02 * broad) * (1 - shin))
    c = mix(c, chalk * .55, .55 * part('front', 'rear') * smoothstep(-.2, -.7, np.sign(x) * normals[:, 0]) * smoothstep(.62, .50, y))
    # Dark face with a pale cheek, eye ring and chin.
    face = part('head', 'jaw', 'earroot')
    c = mix(c, umber * .75, .85 * face * smoothstep(-.012, .014, u + .006 * fine))
    c = mix(c, soot * 1.5, .70 * face * bump(m, 0, .017) * smoothstep(.02, .05, h) * smoothstep(-.005, .010, u))
    c = mix(c, chalk, .66 * face * bump(u, -.030, .017) * smoothstep(.170, .100, h) * smoothstep(-.02, .03, h))
    c = mix(c, chalk, .75 * part('jaw') * smoothstep(.22, .18, h))
    d = EYE.distance(points)
    c = mix(c, chalk, .42 * face * bump(d, 1.98, .26) * smoothstep(-.9, .4, (u - EYE.at[2]) / EYE.r + .4 * fine))
    c = mix(c, soot, .92 * face * bump(u + .20 * (h - .066), .000, .0062) * smoothstep(.066, .080, h) * smoothstep(.160, .110, h))
    rim = face * smoothstep(1.52, 1.34, d + .06 * fine)
    nose = part('head') * smoothstep(.212, .226, h + .004 * fine + .10 * np.maximum(0, .012 - m)) * smoothstep(-.040, -.030, u)
    lips = face * smoothstep(.156, .176, h) * smoothstep(.0060, .0028, np.abs(GAP.f(points.T)) + .002 * fine)
    knee = callus(points) * part('front')
    bare = np.maximum.reduce([rim, nose, lips, knee])
    c = mix(c, skin * (1 + .3 * fine)[:, None], bare)
    c = mix(c, rgb(.150, .122, .104) * (1 + .35 * noise(points, 120))[:, None], .85 * knee)
    t, n = EAR.lining(points, normals)
    ear = part('ear')
    inner = ear * smoothstep(.05, .35, n) * smoothstep(.06, .22, t)
    c = mix(c, umber, .6 * ear * (1 - inner))
    c = mix(c, rgb(.20, .130, .100), .75 * inner)
    c = mix(c, soot, .85 * ear * smoothstep(.80, .97, t + .03 * fine))
    bare = np.maximum(bare, .7 * inner)
    lining = face * smoothstep(.0028, .0009, GAP.f(points.T)) * smoothstep(.0205, .0160, m + .35 * np.maximum(h - .21, 0))
    c = mix(c, rgb(.19, .068, .064) * (.25 + .75 * smoothstep(MOUTH, .22, h))[:, None], lining)
    bare = np.maximum(bare, lining)
    claw, sole = horny(points, part)
    c = mix(c, rgb(.026, .022, .020) * (1 + .5 * noise(points * vec(1, .2, 1), 150))[:, None], claw)
    # Worn pale along the edge that bites.
    c = mix(c, rgb(.24, .205, .165), .65 * claw * smoothstep(.0065, .0020, y + .0015 * fine))
    c = mix(c, rgb(.108, .103, .100) * (1 + .28 * noise(points, 200))[:, None], sole)
    bare = np.maximum(bare, sole)
    code = 1 - .25 * bare
    code = np.where(claw > .5, .5, code)
    c *= (1 + .20 * lie * body_ * (1 - bare))[:, None]
    c *= (1 - .60 * cavity * (1 - .4 * claw))[:, None]
    c *= (1 + .10 * fine + .08 * broad)[:, None]
    return np.clip(c, .004, .8), code


def horns(names, level):
    """Knobs stand on the front of the curve, wide apart at the root and crowded at the tip."""
    rows, sides = ((150, 22), (62, 14), (30, 8), (10, 5))[level]
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(CURVE[:, :3], axis=0), axis=1))])
    t, dense = spline(np.column_stack([along, CURVE]), rows, smooth=True)
    line, r, t = dense[:, :3], np.maximum(dense[:, 3], 6e-4), t / t[-1]
    axis = np.gradient(line, axis=0)
    axis /= np.linalg.norm(axis, axis=1, keepdims=True)
    # Carry one frame up the curve, so that the knobs stay on its outer side.
    out_, front = vec(0, .30, 1.), []
    for a in axis:
        out_ = out_ - a * (out_ @ a)
        out_ = out_ / np.linalg.norm(out_)
        front.append(out_)
    front = np.array(front)
    side = np.cross(axis, front)
    beat = KNOBS * t ** .86
    # Each year swells slowly and ends in a steep step.
    year = np.mod(beat, 1)
    ridge = np.where(year < .74, (year / .74) ** 2.2, smoothstep(1, .74, year)) * smoothstep(1.0, .80, t) * smoothstep(.10, .24, t)
    angle = 2 * np.pi * np.arange(sides) / sides
    p = []
    for at, size, lift, f, s in zip(line, r, ridge, front, side):
        ahead = np.clip(np.cos(angle), 0, 1) ** 1.2
        # Keeled behind, broad and flat in front.
        radius = size * (1 - .10 * np.cos(2 * angle) - .13 * np.cos(angle)) * (1 + (.04 + .19 * ahead) * lift)
        p.append(at + radius[:, None] * (np.cos(angle)[:, None] * f * 1.12 + np.sin(angle)[:, None] * s * .84))
    p = np.array(p)
    du, dv = np.gradient(p, axis=0), np.roll(p, -1, 1) - np.roll(p, 1, 1)
    n = np.cross(du, dv)
    n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-12)
    out = p - line[:, None]
    n *= np.sign((n * out).sum(2, keepdims=True) + 1e-12)
    p, n = p.reshape(-1, 3), n.reshape(-1, 3)
    f = strip(rows, sides)
    a, b, c = (p[f[len(f) // 3, i]] for i in range(3))
    if np.dot(np.cross(b - a, c - a), n[f[len(f) // 3, 0]]) < 0:
        f = f[:, ::-1]
    for tag, x in (('R', 1), ('L', -1)):
        mirror = vec(x, 1, 1)
        bone, weight = one(len(p), (names.index('horn' + tag), 1))
        yield loose(p * mirror, n * mirror, f if x > 0 else f[:, ::-1], bone, weight, HORN, np.repeat(t, sides), .62, np.repeat(beat - .25, sides))


def beard(names, level, volume):
    """Hangs from the chin of an old animal. The game hides it on the others."""
    count, segments, wide = ((95, 4, .0040), (46, 3, .0060), (18, 2, .0100))[level]
    rng = np.random.default_rng(12)
    h, x = rng.uniform(.105, .196, count), rng.normal(0, .0065, count)
    roots = np.array([JAW(a, b, -.056) for a, b in zip(x, h)], np.float32)
    for _ in range(12):
        roots = volume.settle(roots, 1)
    n = volume.normal(roots)
    size = (.050 + .075 * bump(h, .160, .034)) * rng.uniform(.7, 1.15, count)
    lie = np.tile(vec(0, -1, -.30), (count, 1)) / np.float32(1.044)
    bone, weight = one(count, (names.index('beard'), 1))
    return locks(bone, weight, roots, n, lie, size, wide * rng.uniform(.8, 1.2, count), segments, 5, .05, .35, .10 + .35 * rng.uniform(size=count))


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level)) + list(horns(names, level))
    if level == 3:
        return out
    # A stiff ridge over the hump, and the tuft of the tail.
    ridge = [(.985, .575), (.963, .485), (.946, .360), (.948, .265), (.951, .180), (.906, .090), (.842, -.010), (.815, -.110)]
    out += hackles(names, volume, skin, ridge, (.016, .026, .038, .052, .058, .048, .030, .014), (300, 120, 44)[level], (.0011, .0018, .0032)[level], 7, .92, .36, .0070, (3, 2, 1)[level])
    rng = np.random.default_rng(9)
    count = (150, 60, 22)[level]
    s = rng.uniform(1.4, 5, count)
    line = np.array(TAIL)
    roots = np.column_stack([np.interp(s, np.arange(6), line[:, i]) for i in range(3)]).astype(np.float32) + rng.normal(0, .010, (count, 3)).astype(np.float32)
    roots = volume.settle(roots, 5)
    n = volume.normal(roots)
    lie = np.tile(vec(0, -.86, -.50), (count, 1))
    bone, weight = skin(roots)
    out.append(locks(bone, weight, roots, n, lie, rng.uniform(.035, .070, count), (.0045, .0068, .0110)[level] * rng.uniform(.8, 1.2, count),
                     (3, 2, 2)[level], 6, .20, .30, .05))
    out.append(beard(names, level, volume))
    if level < 2:
        out.append(JAW.tongue(names, level, .118, .098, .0088, -.0345, .0030))
    if level == 0:
        out += EYE.lashes(names, rng, 14, (.0065, .0100))
    return out
