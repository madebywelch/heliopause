"""Sailback: a slow browser of open, stony flats on a dry world with cold nights.

Why it looks like this:
- It is cold blooded. The sail is a radiator that also runs backwards: turned
  flank on to a low sun it warms the body an hour before its neighbours move,
  and at noon it sheds heat edge on. Long spines from the vertebrae hold a skin
  full of vessels.
- Water and fat live in the tail. A thick tail is a good season.
- Limbs sprawl from a wide, low barrel. The body can drop flat on warm ground
  and there is no height to fall from.
- A horn beak shears woody cushions close to the root. The jaw behind it is
  deep. Salt leaves through a gland behind each nostril.
- Scutes over the back turn thorns and slow the loss of water.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, lerp, mix, paw, plates, region as ordinary, rgb, shift, skeleton, talons)
from sculpt import (SOFT, Frame, Sculpt, Shape, bump, capsule, ellipsoid, focus, loft, path, smoothstep, spline, vec)

NAME = 'Sailback'

FRONT = dict(crest=(.080, .800, .360), shoulder=(.158, .655, .480), elbow=(.292, .450, .345),
             carpus=(.262, .125, .488), fetlock=(.264, .052, .530), coronet=(.267, .038, .568), toe=(.268, .0, .590))
REAR = dict(crest=(.080, .760, -.500), shoulder=(.128, .655, -.560), elbow=(.300, .480, -.385),
            carpus=(.266, .155, -.640), fetlock=(.268, .052, -.600), coronet=(.270, .038, -.560), toe=(.272, .0, -.538))
FORE_TOES = ((-.062, .020), (-.032, .052), (.004, .066), (.040, .056), (.070, .022))
HIND_TOES = ((-.056, .022), (-.026, .056), (.008, .074), (.044, .066), (.076, .028))

SKULL = Frame((0, .850, .905), -15)
EYE = Eye(SKULL, (.0835, .088, .0370), .0235, (.93, .26, .20), (.99, .10), (.60, .52))
MOUTH = .165
JAW = Jaw(SKULL, (.080, .010, -.045), 5, MOUTH, (0, .26, -.095))
GAP = JAW.mouth(.350, -.0560, -.0740, -.0600, .036, .012, .006, .0024)
EAR = Ear(SKULL(.106, -.052, .020), (.80, .52, -.66), (.55, -.05, .75), .150, .0540, (1.9, .70), .022, 2.0, .62)

SPINE = [(0, .735, -.500), (0, .750, -.360), (0, .755, -.200), (0, .755, -.030), (0, .765, .150), (0, .775, .320)]
NECK = [(0, .745, .520), (0, .768, .615), (0, .795, .705), (0, .822, .790), (0, .842, .860)]
TAIL = [(0, .665, -.800), (0, .610, -.985), (0, .515, -1.170), (0, .415, -1.350), (0, .350, -1.530), (0, .335, -1.730)]

RIBS = np.linspace(-.500, .440, 14)  # Roots of the spines that hold the sail
SAIL = [(-.530, .010), (-.440, .130), (-.320, .270), (-.180, .400), (-.020, .485), (.140, .500), (.270, .430), (.370, .300), (.440, .150), (.480, .010)]


def fan(z, y):
    """Where on the sail a point lies: its place along the back and its height."""
    # Spines spread away from the middle as they rise: z = base + up * lean(base).
    up = y - .800
    return (z - up * (.62 * .16 - .06)) / (1 + .62 * np.clip(up, 0, 1)), up


def lean(base):
    return .62 * (base + .16) - .06


def tall(base):
    _, rows = SAILS
    height = np.interp(base, _, rows[:, 0])
    # The edge sags between the spines.
    bay = np.interp(base, RIBS, np.arange(len(RIBS)))
    height = np.where((base < SAIL[0][0]) | (base > SAIL[-1][0]), -.05, height)
    return height * (1 - .105 * np.sin(np.pi * np.mod(bay, 1)) ** 1.3)


SAILS = spline(SAIL, 256, smooth=True)


def ribbing(base):
    """1 on a spine, falling to 0 in the skin between two."""
    bay = np.interp(base, RIBS, np.arange(len(RIBS)))
    near = np.abs(bay - np.round(bay))
    return np.exp(-(near / .115) ** 2)


def sail(s):
    def f(p):
        x = np.sqrt(np.maximum(p[0] * p[0] - SOFT * SOFT, 0))
        base, up = fan(p[2], p[1])
        height = tall(base)
        t = np.clip(up / np.maximum(height, .01), 0, 1)
        rib = ribbing(base)
        thick = .0022 + rib * (.0125 * (1 - t) ** 1.2 + .0022) + .009 * smoothstep(.10, .0, up)
        return np.maximum(x - thick, np.maximum(up - height, -.10 - up)) * .8
    s.add('sail', Shape(f, (-.05, .70, -.90), (.05, 1.32, .74)), .012)


def sheets(volume):
    """The sail is a thin sheet with a row of vertices on every spine."""
    bays, rows = 6, 17
    base = np.linspace(SAIL[0][0] + .012, SAIL[-1][0] - .012, bays * (len(RIBS) - 1) + 9)
    t = np.linspace(0, 1, rows) ** .9
    points = []
    for face in (1, -1):
        for b in base:
            height = tall(b)
            for u in t:
                up = -.035 + u * (height + .035 - .0015)
                points.append((face * .003 * (u < .999) + face * .0006, .800 + up, b + up * lean(b)))
    points = np.array(points, np.float32)
    n, m = len(base), rows
    # Leave the outline where it is and lift only the two faces onto the skin.
    edge = np.tile(np.arange(m), 2 * n) == m - 1
    settled = volume.settle(points, 6)
    points[:, 0] = np.where(edge, points[:, 0], settled[:, 0])
    f = []
    for i in range(n - 1):
        for j in range(m - 1):
            a = i * m + j
            f.append((a, a + 1, a + m + 1, a + m))
            a += n * m
            f.append((a, a + m, a + m + 1, a + 1))
        a = i * m + m - 1
        f.append((a, a + n * m, a + n * m + m, a + m))
    for i in (0, n - 1):  # Close the front and back edges
        for j in range(m - 1):
            a, b = i * m + j, i * m + j + n * m
            f.append((a, b, b + 1, a + 1) if i == 0 else (a, a + 1, b + 1, b))
    f = np.array(f)
    a, b, c = (points[f[(m - 1) * 4 * 2, i]] for i in range(3))
    if np.cross(b - a, c - a)[0] * points[f[(m - 1) * 4 * 2, 0], 0] < 0:
        f = f[:, ::-1]
    return EAR.sheets(volume, 22, 12) + [('sail', points, f)]


def body(s):
    s.add('trunk', loft([
        (-.860, .660, .060, .060, .062, 2.0), (-.760, .665, .112, .098, .105, 2.1), (-.620, .672, .158, .122, .140, 2.2),
        (-.460, .672, .196, .132, .180, 2.25), (-.280, .670, .228, .138, .212, 2.3), (-.080, .668, .248, .142, .232, 2.3),
        (.100, .670, .250, .146, .236, 2.3), (.270, .682, .228, .150, .226, 2.25), (.410, .700, .182, .142, .196, 2.2),
        (.530, .722, .132, .116, .150, 2.1), (.640, .740, .060, .062, .085, 2.0)]))
    s.add('trunk', path([(0, .770, -.640), (0, .795, -.380), (0, .800, -.100), (0, .805, .160), (0, .815, .380), (0, .800, .540)],
                        (.030, .026, .024, .026, .032, .034)), .08)
    s.add('trunk', capsule((.060, .775, -.500), (.066, .785, .300), .046, .046, .010), .06)
    s.add('trunk', path([(.150, .500, .330), (.110, .452, .160), (.120, .448, -.120), (.120, .490, -.360)], (.05, .055, .055, .045)), .08)  # Slack belly
    # Lateral fold where the belly skin has room for a season's fat.
    s.add('trunk', path([(.196, .610, .360), (.236, .560, .180), (.244, .550, -.060), (.220, .580, -.300), (.180, .625, -.470)],
                        (.012, .021, .023, .020, .010)), .028)
    s.add('trunk', ellipsoid((.140, .640, .440), (.085, .115, .105)), .07)  # Shoulder mass
    s.add('trunk', ellipsoid((.115, .640, -.590), (.080, .105, .125)), .06)  # Hip mass
    s.add('neck', path([(0, .735, .480), (0, .762, .620), (0, .800, .740), (0, .835, .850)], (.128, .112, .102, .090)), .06)
    s.add('neck', path([(.090, .690, .500), (.082, .735, .640), (.082, .780, .780), (.076, .820, .860)], (.052, .050, .044, .036)), .035)
    # A dewlap that flushes, folded when the head is down.
    s.add('neck', path([(0, .560, .560), (0, .600, .680), (0, .670, .800), (0, .720, .880)], (.030, .042, .036, .022), (1, 0, 0), .62), .06)
    s.add('tail', path([(0, .668, -.720)] + TAIL, (.108, .098, .104, .098, .072, .042, .010), (1, 0, 0), 1.12), .06)


def leg(s, part, limb, fore):
    """Upper limbs reach out sideways and carry the body slung between them."""
    h, e, c, f = (limb[n] for n in ('shoulder', 'elbow', 'carpus', 'fetlock'))
    if fore:
        s.add(part, capsule(limb['crest'], h, .040, .056, .008, (1, .3, .2), .7), .05)  # Blade
        s.add(part, capsule(shift(h, -.010, .030, -.060), shift(e, -.012, .010, -.018), .068, .052, .014), .04)  # Triceps
        s.add(part, capsule(shift(h, .010, .010, .030), shift(e, -.004, -.004, .012), .062, .046, .014), .035)  # Biceps
    else:
        s.add(part, capsule(shift(h, .010, .040, -.040), shift(e, -.010, .008, -.024), .074, .050, .014), .05)
        s.add(part, capsule(shift(h, .010, .010, .060), shift(e, -.006, .000, .016), .068, .046, .012), .04)
        s.add(part, capsule(shift(h, -.020, -.040, -.120), shift(e, -.030, -.060, -.070), .046, .034, .010), .04)  # Pull of the tail on the thigh
    s.add(part, ellipsoid(shift(e, .002, .004, -.004 if fore else .008), (.044, .046, .044)), .02)
    s.add(part, capsule(shift(e, .004, -.020, .012), shift(lerp(e, c, .80), .004, 0, .006), .044, .029, .010), .018)
    s.add(part, capsule(shift(e, -.012, -.020, -.014), shift(lerp(e, c, .78), -.006, 0, -.008), .042, .028, .008), .018)
    s.add(part, capsule(e, c, .036, .034), .02)
    s.add(part, ellipsoid(shift(c, 0, .004, 0), (.040, .038, .038)), .022)
    s.add(part, capsule(c, f, .036, .034, 0, (0, .4, 1), .8), .02)
    s.add(part, capsule(shift(c, 0, -.02, -.022), shift(f, 0, -.022, -.030), .026, .026), .02)  # Heel pad


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', loft([
        (-.110, -.006, .078, .056, .060, 2.0), (-.040, .000, .104, .066, .072, 2.2), (.040, .004, .106, .066, .070, 2.3),
        (.110, -.002, .090, .058, .060, 2.4), (.170, -.012, .071, .048, .046, 2.3), (.225, -.022, .054, .040, .036, 2.2),
        (.270, -.034, .038, .034, .030, 2.1), (.300, -.046, .023, .026, .026, 2.0), (.312, -.054, .012, .014, .018, 2.0)], p), .03)
    s.add('head', path([p(.062, .000, .056), p(.078, .050, .064), p(.080, .100, .066), p(.064, .148, .046)], (.015, .017, .0155, .010)), .016)  # Brow shelf
    s.add('head', path([p(.098, -.080, .010), p(.108, -.030, .022), p(.104, .030, .020)], (.020, .019, .014)), .020)
    s.add('head', path([p(.094, .030, -.010), p(.092, .100, -.014), p(.070, .160, -.026), p(.050, .210, -.032)], (.016, .016, .013, .009)), .016)  # Cheek ridge
    s.add('head', ellipsoid(p(.082, .030, -.056), (.032, .064, .046), ((1, 0, 0), p.f, p.u)), .022)  # Jaw muscle
    s.add('head', ellipsoid(p(.040, .205, .012), (.022, .040, .018), ((1, 0, 0), p.f, p.u)), .018)  # Salt gland
    # The beak: a hooked upper blade that shears outside the lower.
    s.add('head', path([p(.062, .150, -.050), p(.053, .205, -.054), p(.038, .255, -.060), p(.018, .292, -.068), p(0, .306, -.074)],
                       (.012, .0125, .0125, .0125, .0130)), .010)
    s.add('head', capsule(p(0, .292, -.052), p(0, .309, -.094), .0130, .0050), .010)
    s.add('jaw', path([jaw(.080, .010, -.066), jaw(.074, .070, -.092), jaw(.058, .140, -.098), jaw(.040, .205, -.092), jaw(.018, .255, -.082)],
                      (.028, .030, .025, .021, .017)), .018)
    s.add('jaw', path([jaw(0, .070, -.092), jaw(0, .160, -.092), jaw(0, .235, -.084), jaw(0, .272, -.070)], (.040, .036, .026, .013)), .025)
    s.add('jaw', path([jaw(.058, .160, -.072), jaw(.044, .210, -.072), jaw(.026, .252, -.068), jaw(0, .276, -.062)], (.011, .0115, .0110, .0105)), .009)
    s.add('head', ellipsoid(p(.070, .118, -.068), (.027, .066, .034), ((1, 0, 0), p.f, p.u)), .020)  # Cheek
    s.cut(GAP, .003)
    s.cut(path([p(.030, .272, -.016), p(.036, .262, -.018), p(.040, .248, -.024)], (.0052, .0068, .0040)), .004)  # Nostril
    s.cut(ellipsoid(p(.108, -.038, -.010), (.014, .020, .020), ((1, 0, 0), p.f, p.u)), .012)
    EYE.sculpt(s)
    EAR.sculpt(s)


def slack(x, y, z):
    face = smoothstep(.86, .95, z)
    tail = smoothstep(-1.10, -1.50, z)
    crest = smoothstep(.030, .012, x) * smoothstep(.79, .82, y)
    return smoothstep(.20, .42, y + .5 * smoothstep(-.80, -.95, z)) * (1 - face) * (1 - .6 * tail) * (1 - crest) * (1 - EAR.near(x, y, z))


def sculpt():
    s = Sculpt()
    body(s)
    leg(s, 'front', FRONT, True)
    paw(s, 'front', FRONT, 1.02, FORE_TOES)
    leg(s, 'rear', REAR, False)
    paw(s, 'rear', REAR, 1.02, HIND_TOES)
    head(s)
    sail(s)
    return s


def axes(fine=1.0):
    a = (focus(0, .42, .0026, .03, (0, .012, .0012), (EYE.c[0], .03, .0017)), focus(-.012, 1.33, .0040, .05, (.03, .10, .0019), (EYE.c[1], .10, .0018)),
         focus(-1.76, 1.24, .0042, .05, (FRONT['toe'][2], .09, .0024), (REAR['toe'][2], .09, .0024), (.98, .25, .0018)))
    return tuple(np.interp(np.linspace(0, len(v) - 1, int(len(v) / fine)), np.arange(len(v)), v) for v in a)


def layout():
    eye = EYE.c
    return (focus(0, .42, .0038, .06, (eye[0], .026, .0012), (.268, .09, .0030)),
            focus(-.012, 1.02, .0074, .05, (.03, .05, .0024), (.28, .26, .0048), (eye[1], .026, .0012), (.78, .05, .0030)),
            focus(-1.76, 1.24, .0074, .05, (.44, .13, .0042), (-.52, .14, .0042), (FRONT['toe'][2] + .02, .09, .0026), (REAR['toe'][2] + .02, .09, .0026),
                  (eye[2], .026, .0012), (1.14, .07, .0025)))


THIN = ('ear', 'sail')
FACES = 31000
SEED = 11
LEVELS = (.30, .085, .024)
STRAND = (.10, .08, .06)
TEXELS = dict(head=1.8, jaw=1.7, ear=1.2, earroot=1.4, front=1.05, rear=1.05, neck=1.0, trunk=.85, tail=.85, sail=1.0)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    fold = []
    for i, (at, parent) in enumerate(((-.400, 'spine1'), (-.180, 'spine2'), (.060, 'spine4'), (.300, 'spine5'))):
        height = .8 * float(tall(at))
        fold.append((f'sail{i}', parent, (0, .800, at), (0, .800 + height, at + height * lean(at))))
    return skeleton(SPINE, NECK, TAIL, (0, .690, -.04), (0, .53, -.08), (0, .75, .52), (0, .69, -.78), SKULL, (0, .130, -.080),
                    (0, .240, -.030), (0, .22, -.02), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')), fold)


def region(bone):
    return ('sail',) if bone.startswith('sail') else ordinary(bone)


def reach(points, part):
    y = points[:, 1]
    limb = np.interp(y, (.03, .07, .14, .30, .46, .66), (.010, .014, .024, .034, .050, .060))
    out = {'trunk': .085, 'neck': .060, 'tail': .070, 'head': .010, 'jaw': .010, 'ear': .020, 'earroot': .014, 'sail': .110}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .85 * smoothstep(.63, .50, y) * bump(z, -.04, .30) * (part == 'trunk'))
    weight('muzzle', .35 * smoothstep(.200, .270, h) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    out = []
    for i in range(1, len(RIBS) - 1):  # Vessels climb behind each spine and fork
        b = RIBS[i] + .018
        at = lambda up, off: (.004, .800 + up, b + off + up * lean(b + off))
        h = float(tall(b))
        out += [([at(.03, .0), at(.35 * h, .004), at(.62 * h, .010), at(.88 * h, .012)], .0011, .0030),
                ([at(.35 * h, .004), at(.55 * h, .026), at(.80 * h, .036)], .0009, .0024),
                ([at(.50 * h, .007), at(.66 * h, -.004), at(.86 * h, -.006)], .0007, .0020)]
    return out


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    lump = noise(points, 20) * .0014 * part('trunk', 'neck', 'tail', 'front', 'rear')
    # Scutes in uneven rows, largest over the back and along the tail.
    back = smoothstep(.56, .74, y + .02 * noise(points, 9)) * part('trunk', 'neck') + part('tail') * .8
    edge, _, tone = plates(points * vec(1, 1, .82), .034)
    dome = smoothstep(.02, .34, edge)
    lump += (.0036 + .0022 * tone) * dome * np.clip(back, 0, 1)
    small, _, _ = plates(points * vec(1, 1, .9), .0165, 9)
    fine = part('front', 'rear') * smoothstep(.05, .10, y) + (1 - np.clip(back, 0, 1)) * part('trunk', 'neck')
    lump += .0015 * smoothstep(.02, .34, small) * np.clip(fine, 0, 1)
    face = part('head', 'jaw', 'earroot')
    tiles, _, high = plates(points, .021, 5)
    horn = beak(points, h, u, face)
    lids = smoothstep(2.0, 1.5, EYE.distance(points))
    lump += (.0019 + .0010 * high) * smoothstep(.02, .30, tiles) * face * (1 - horn) * (1 - lids)
    lump += .0006 * lids * np.sin(EYE.distance(points) * 26 + 2 * noise(points, 60))
    lump += horn * (.0004 * np.sin(2 * np.pi * h / .009 + 2 * noise(points, 30)) + .0004 * noise(points * vec(1, .3, 1), 120))
    # Skin gathers across the throat and behind the elbow.
    lump += .0022 * part('neck') * smoothstep(.09, .03, np.abs(x)) * smoothstep(.76, .66, y) * np.sin(2 * np.pi * (z + .4 * y + .005 * noise(points, 16)) / .034)
    # The membrane is wrinkled across the spines.
    base, up = fan(z, y)
    lump += part('sail') * (1 - ribbing(base)) * .0005 * noise(np.column_stack([x * 0, up * 1.0, base * .35]), 70)
    return lump


def beak(points, h, u, face):
    """Horn covers the front of both jaws, back to the corner of the mouth."""
    rim = np.abs(GAP.f(points.T))
    return face * np.maximum(smoothstep(.232, .252, h + .25 * (-.05 - u)), smoothstep(.022, .015, rim) * smoothstep(.165, .185, h))


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 6), noise(points, 32)
    clay, umber, sand = rgb(.275, .150, .075), rgb(.085, .050, .032), rgb(.50, .375, .225)
    blood, bark, skin = rgb(.42, .115, .050), rgb(.035, .025, .020), rgb(.11, .070, .055)
    edge, _, tone = plates(points * vec(1, 1, .82), .034)
    c = np.tile(clay, (len(points), 1))
    under = smoothstep(-.05, -.75, normals[:, 1] + .15 * fine) * smoothstep(.66, .52, y)
    c = mix(c, umber, .70 * smoothstep(.10, .85, normals[:, 1] + .25 * broad))
    # Broken saddles across the back, one to every second spine.
    saddle = smoothstep(.10, .55, np.sin(2 * np.pi * (z + .028 * broad) / .235) + .35 * noise(points, 14)) * smoothstep(.54, .68, y + .05 * broad)
    c = mix(c, umber, .72 * saddle * part('trunk', 'tail', 'neck') * smoothstep(-1.75, -1.5, z))
    rings = smoothstep(.0, .5, np.sin(2 * np.pi * z / .150)) * part('tail') * smoothstep(-.90, -1.05, z)
    c = mix(c, bark, .55 * rings)
    c = mix(c, sand, .85 * under)
    flank = smoothstep(.045, .010, np.abs(y - .590 - .02 * np.sin(9 * z)) + .012 * fine) * part('trunk') * smoothstep(-.60, -.4, z)
    c = mix(c, sand, .55 * flank)
    c = mix(c, clay * 1.25, .5 * part('front', 'rear') * smoothstep(.45, .25, y))
    c *= (1 + .20 * tone * smoothstep(.50, .70, y))[:, None]
    c *= (.62 + .38 * smoothstep(.0, .16, edge) * 1.0)[:, None] ** np.clip(smoothstep(.56, .74, y) * part('trunk', 'neck', 'tail'), 0, 1)[:, None]
    # Sail: warm skin over dark vessels, pale spines, a burnt scalloped edge and two eyes.
    base, up = fan(z, y)
    t = np.clip(up / np.maximum(tall(base), .01), 0, 1)
    web = part('sail') * smoothstep(.0, .05, up)
    rib = ribbing(base)
    s = mix(np.tile(blood, (len(points), 1)), clay * 1.3, smoothstep(.55, .05, t + .10 * broad))
    s = mix(s, rgb(.55, .24, .075), .7 * bump(t, .60, .16) * (1 - rib))
    s = mix(s, sand * 1.05, .62 * rib * smoothstep(1.0, .2, t) + .20 * rib)
    s = mix(s, bark, .92 * smoothstep(.80, .93, t + .035 * fine))
    s = mix(s, sand, .8 * smoothstep(.965, .985, t) * rib)
    vessel = np.abs(noise(np.column_stack([x * 0, up * .5, base]), 24))
    s = mix(s, blood * .38, .55 * smoothstep(.10, .02, vessel) * (1 - rib) * smoothstep(.9, .7, t))
    c = mix(c, s, web)
    face = part('head', 'jaw', 'earroot')
    tiles, _, high = plates(points, .021, 5)
    c = mix(c, umber * 1.25, .70 * face * smoothstep(-.02, .04, u + .02 * broad))
    c = mix(c, sand, .75 * face * smoothstep(-.045, -.080, u + .008 * fine) * smoothstep(.20, .10, h))
    c = mix(c, blood * .8, .62 * face * bump(u + .16 * (h - .06), -.022, .012) * smoothstep(-.10, -.02, h) * smoothstep(.20, .14, h))
    c *= (1 - .32 * face * smoothstep(.12, .0, tiles) + .15 * high * face)[:, None]
    d = EYE.distance(points)
    c = mix(c, bark, .8 * face * smoothstep(1.9, 1.5, d + .1 * fine))
    c = mix(c, sand, .55 * face * bump(d, 2.15, .18))
    horn = beak(points, h, u, face)
    c = mix(c, rgb(.115, .080, .052) * (1 + .4 * noise(points * vec(1, .3, 1), 90))[:, None], horn)
    c = mix(c, rgb(.24, .175, .11), .5 * horn * smoothstep(.27, .20, h))
    throat = part('neck') * smoothstep(.085, .040, np.abs(x)) * smoothstep(.755, .690, y)
    c = mix(c, blood * .9, .60 * throat)
    rows, lit = EAR.lining(points, normals)
    ear = part('ear')
    c = mix(c, umber, .6 * ear)
    c = mix(c, blood, .8 * ear * smoothstep(0, .3, lit) * smoothstep(.05, .2, rows))
    c = mix(c, bark, .8 * ear * smoothstep(.80, .95, rows + .04 * fine))
    lining = face * smoothstep(.0045, .0015, GAP.f(points.T)) * smoothstep(.052, .040, m + .8 * np.maximum(h - .20, 0)) * (h > MOUTH - .01)
    c = mix(c, rgb(.22, .070, .060) * (.3 + .7 * smoothstep(MOUTH, .27, h))[:, None], lining)
    pad = part('front', 'rear') * smoothstep(.022, .010, y) * smoothstep(-.2, -.6, normals[:, 1])
    c = mix(c, skin, pad)
    # Scales read as hair code with a scale relief. Sail, throat and gums are bare.
    bare = np.maximum.reduce([web, lining, pad, .9 * throat, .9 * ear, face * smoothstep(1.6, 1.4, d)])
    code = np.where(horn > .5, .5, 1 - .25 * bare)
    c *= (1 - .45 * cavity * (1 - web))[:, None]
    c *= (1 + .09 * fine + .10 * broad)[:, None]
    return np.clip(c, .004, .8), code


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level))
    if level == 3:
        return out
    out += talons(names, FRONT, 'frontHoof', 1.02, FORE_TOES, level, .026, .62)
    out += talons(names, REAR, 'rearHoof', 1.02, HIND_TOES, level, .026, .62)
    if level < 2:
        out.append(JAW.tongue(names, level, .105, .135, .024, -.070, .0075))
    return out
