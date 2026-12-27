"""Frostback: a heavy grazer of frozen meadows, built to stand still in the wind.

Why it looks like this:
- Heat is the whole budget. Mass is packed into a deep barrel, the neck is short
  and every part that could freeze is small and tucked into wool.
- The hump is fat over tall spines. It carries a low, heavy head all winter.
- Horns drop from a boss on the brow, pass the cheeks and turn forward. Swung
  from side to side they plough snow off the rosettes it eats.
- Guard hair hangs to the knee and closes round the legs when it lies down.
- Hooves are wide, round and hard at the rim, for crust and for ice.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, front, hind, hoof, horn, locks, mix, region, rgb, skeleton)  # noqa: F401 build.py asks for region
from sculpt import (Frame, Sculpt, bump, ellipsoid, focus, loft, path, smoothstep, vec)

NAME = 'Frostback'

FRONT = dict(crest=(.110, 1.220, .360), shoulder=(.215, .850, .560), elbow=(.222, .655, .415),
             carpus=(.208, .350, .505), fetlock=(.208, .140, .488), coronet=(.209, .078, .522), toe=(.210, .0, .548))
REAR = dict(crest=(.100, 1.060, -.500), shoulder=(.150, .930, -.640), elbow=(.232, .690, -.470),
            carpus=(.200, .430, -.765), fetlock=(.200, .145, -.712), coronet=(.201, .080, -.676), toe=(.202, .0, -.652))

SKULL = Frame((0, .985, 1.080), -40)
EYE = Eye(SKULL, (.0880, .105, .0120), .0245, (.95, .26, .06), (.99, .12), (.52, .54))
MOUTH = .318
JAW = Jaw(SKULL, (.080, .020, -.055), 5, MOUTH, (0, .40, -.120))
GAP = JAW.mouth(.480, -.0660, -.0740, -.0620, .040, .012, .007, .0020)
EAR = Ear(SKULL(.112, -.045, .012), (.93, .10, -.42), (.30, -.30, .80), .150, .0430, (2.5, 1.10), .014, 2.4, .6)

SPINE = [(0, 1.050, -.520), (0, 1.075, -.370), (0, 1.090, -.210), (0, 1.100, -.030), (0, 1.115, .150), (0, 1.110, .330)]
NECK = [(0, 1.050, .540), (0, 1.050, .670), (0, 1.045, .790), (0, 1.030, .890), (0, 1.010, .985)]
TAIL = [(0, 1.000, -.880), (0, .955, -.935), (0, .885, -.965), (0, .810, -.980), (0, .735, -.985), (0, .660, -.985)]


def body(s):
    # The barrel, with the wool that never leaves it.
    s.add('trunk', loft([
        (-.930, .960, .070, .090, .120, 2.0), (-.850, .925, .165, .170, .215, 2.1), (-.700, .905, .232, .205, .280, 2.2),
        (-.500, .895, .268, .215, .325, 2.25), (-.280, .885, .296, .235, .352, 2.25), (-.040, .885, .312, .265, .368, 2.25),
        (.180, .900, .306, .310, .375, 2.2), (.370, .920, .276, .335, .365, 2.15), (.530, .930, .228, .290, .330, 2.1),
        (.660, .930, .165, .205, .255, 2.0), (.780, .930, .070, .100, .130, 2.0)]))
    s.add('trunk', path([(0, 1.110, -.700), (0, 1.120, -.420), (0, 1.150, -.160), (0, 1.235, .080), (0, 1.290, .270), (0, 1.260, .440), (0, 1.170, .590)],
                        (.050, .050, .055, .070, .085, .080, .060)), .13)  # The hump
    s.add('trunk', ellipsoid((.150, .980, .420), (.120, .220, .180)), .12)  # Shoulder mass
    s.add('trunk', ellipsoid((.130, .930, -.660), (.130, .180, .170)), .10)
    s.add('trunk', path([(.215, .640, .420), (.262, .590, .180), (.262, .575, -.100), (.235, .610, -.380), (.200, .650, -.560)],
                        (.052, .060, .062, .056, .042)), .17)  # Skirt
    s.add('trunk', path([(0, .640, .640), (0, .560, .420), (0, .545, .100), (0, .570, -.260)], (.080, .080, .070, .060)), .12)
    # A neck like a wedge, hung with a beard.
    s.add('neck', path([(0, 1.060, .500), (0, 1.060, .680), (0, 1.045, .840), (0, 1.020, .980)], (.205, .180, .146, .110)), .09)
    s.add('neck', path([(0, .820, .640), (0, .820, .780), (0, .850, .900), (0, .870, .985)], (.125, .108, .082, .055)), .09)
    s.add('neck', path([(0, 1.190, .520), (0, 1.170, .700), (0, 1.130, .860), (0, 1.090, .985)], (.085, .075, .062, .048)), .08)
    s.add('trunk', ellipsoid((.080, .760, .620), (.110, .140, .100)), .10)
    s.add('tail', path([(0, 1.010, -.840)] + TAIL, (.070, .058, .050, .044, .040, .034, .016)), .06)


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', loft([
        (-.090, -.004, .078, .060, .070, 2.0), (-.020, .004, .106, .076, .086, 2.2), (.060, .006, .106, .070, .088, 2.3),
        (.140, .000, .088, .058, .080, 2.4), (.220, -.008, .070, .050, .066, 2.5), (.300, -.012, .066, .050, .056, 2.5),
        (.370, -.018, .072, .048, .050, 2.5), (.420, -.026, .071, .040, .040, 2.5), (.450, -.034, .055, .028, .030, 2.3),
        (.463, -.038, .034, .016, .018, 2.1)], p), .04)
    s.add('head', path([p(0, .090, .060), p(0, .200, .044), p(0, .320, .036)], (.030, .026, .026)), .04)  # Bridge
    # The boss: horn cores meeting over the brow.
    s.add('head', path([p(.012, .015, .074), p(.055, .006, .080), p(.098, .000, .070), p(.128, .002, .046)], (.036, .041, .039, .032)), .014)
    s.add('head', path([p(.060, .050, .040), p(.088, .078, .040), p(.094, .112, .038), p(.078, .150, .024)], (.018, .0165, .0150, .011)), .018)  # Orbit
    s.add('head', path([p(.092, .040, -.020), p(.096, .100, -.024), p(.080, .170, -.032), p(.064, .240, -.036)], (.017, .016, .014, .010)), .02)  # Cheekbone
    s.add('head', ellipsoid(p(.066, .070, -.072), (.034, .072, .062), ((1, 0, 0), p.f, p.u)), .025)  # Masseter
    s.add('head', path([p(.062, .120, -.066), p(.058, .200, -.066), p(.056, .270, -.064), p(.055, MOUTH + .006, -.064)], (.036, .031, .026, .017)), .025)
    s.add('jaw', path([jaw(.066, .040, -.100), jaw(.060, .130, -.112), jaw(.050, .230, -.104), jaw(.044, .330, -.094), jaw(.030, .405, -.086), jaw(.012, .436, -.080)],
                      (.032, .032, .027, .023, .021, .019)), .02)
    s.add('jaw', path([jaw(0, .100, -.106), jaw(0, .250, -.100), jaw(0, .360, -.090), jaw(0, .420, -.082)], (.044, .038, .032, .026)), .03)
    # A wide, square lip that crops close to the ground.
    s.add('head', path([p(.058, .300, -.052), p(.062, .370, -.052), p(.054, .425, -.054)], (.020, .021, .019)), .016)
    s.cut(GAP, .003)
    s.add('head', path([p(.055, MOUTH + .004, -.060), p(.063, .370, -.063), p(.062, .415, -.066), p(.044, .448, -.068), p(0, .458, -.068)],
                       (.009, .0125, .0140, .0145, .0145)), .010)
    s.add('jaw', path([jaw(.050, MOUTH + .008, -.072), jaw(.048, .370, -.074), jaw(.038, .415, -.073), jaw(.020, .438, -.071), jaw(0, .444, -.070)],
                      (.008, .0100, .0110, .0115, .0115)), .009)
    # Nostrils fold nearly shut against ice.
    s.add('head', path([p(.046, .452, -.030), p(.064, .430, -.008), p(.062, .395, .008), p(.050, .365, .008)], (.0125, .0140, .0130, .0100)), .014)
    s.cut(path([p(.034, .466, -.032), p(.054, .456, -.022), p(.0675, .432, -.006), p(.064, .402, .002)], (.0050, .0074, .0070, .0040)), .005)
    s.cut(path([p(0, .470, -.030), p(0, .464, -.066)], (.0026, .0034)), .009)
    EYE.sculpt(s)
    EAR.sculpt(s)


def sheets(volume):
    return EAR.sheets(volume, 20, 12)


def slack(x, y, z):
    return smoothstep(.45, .62, y) * (1 - smoothstep(1.00, 1.10, z)) * (1 - EAR.near(x, y, z))


def sculpt():
    s = Sculpt()
    body(s)
    front(s, 'front', FRONT, 1.52)
    hind(s, 'rear', REAR, 1.42)
    hoof(s, 'front', FRONT, 1.42, 1.2)
    hoof(s, 'rear', REAR, 1.34, 1.2)
    head(s)
    return s


def axes(fine=1.0):
    a = (focus(0, .38, .0030, .02, (EYE.c[0], .03, .0018)), focus(-.012, 1.42, .0050, .05, (.03, .10, .0021), (.90, .20, .0021)),
         focus(-1.04, 1.56, .0050, .05, (.55, .08, .0026), (-.66, .08, .0026), (1.24, .25, .0021)))
    return tuple(np.interp(np.linspace(0, len(v) - 1, int(len(v) / fine)), np.arange(len(v)), v) for v in a)


def layout():
    eye = EYE.c
    return (focus(0, .38, .0036, .06, (eye[0], .026, .0012)),
            focus(-.012, 1.42, .0086, .05, (.03, .05, .0030), (.26, .26, .0046), (eye[1], .026, .0012), (.70, .06, .0030)),
            focus(-1.04, 1.56, .0088, .05, (.50, .08, .0038), (-.73, .12, .0036), (-.98, .04, .0040), (eye[2], .026, .0012), (1.41, .06, .0030)))


THIN = ('ear',)
FACES = 32000
SEED = 14
LEVELS = (.30, .085, .024)
STRAND = (.040, .027, .018)
TEXELS = dict(head=1.9, jaw=1.8, ear=1.1, earroot=1.3, front=1.10, rear=1.05, neck=.80, trunk=.75, tail=.75)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    return skeleton(SPINE, NECK, TAIL, (0, .960, -.04), (0, .68, -.06), (0, 1.03, .56), (0, 1.00, -.82), SKULL, (0, .240, -.095),
                    (0, .380, -.025), (0, .34, -.02), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')))


def reach(points, part):
    y = points[:, 1]
    limb = np.interp(y, (.06, .11, .17, .38, .50, .65, .80), (.005, .012, .018, .022, .030, .050, .070))
    out = {'trunk': .095, 'neck': .075, 'tail': .035, 'head': .010, 'jaw': .010, 'ear': .014, 'earroot': .014}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .85 * smoothstep(.86, .62, y) * bump(z, -.10, .34) * (part == 'trunk'))
    weight('muzzle', smoothstep(.330, .425, h) * smoothstep(-.120, -.055, u) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    p = SKULL
    return [([p(.068, .300, -.034), p(.074, .240, -.036), p(.088, .180, -.050), p(.092, .140, -.080)], .0015, .0036)]


def wool(points, part):
    """How much of the thick coat covers a point. The face and lower legs are short haired."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    legs = part('front', 'rear') * smoothstep(.40, .52, y)
    poll = part('head', 'earroot') * smoothstep(.07, -.03, h - .30 * np.maximum(0, -u - .05)) + part('jaw') * smoothstep(.20, .08, h)
    return np.clip(part('trunk', 'neck', 'tail') + legs + poll + part('ear') * .5, 0, 1)


def boss(points, part):
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    core = np.hypot((h - .004) / .040, (u - .080) / .040)
    return part('head') * smoothstep(1.18, 1.02, core) * smoothstep(.040, .056, u + .30 * np.maximum(0, m - .08))


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    thick, crown = wool(points, part), boss(points, part)
    # Wool hangs in hanks that part and overlap.
    top = smoothstep(1.00, 1.18, y - .30 * np.abs(x))
    side, back = points * vec(1, .20, 1), points * vec(1, 1, .20)
    lump = thick * (1 - crown) * (.0058 * noise(points * vec(1, .5, .7), 9) + (1 - top) * (.0050 * noise(side, 26) + .0028 * noise(side + .7, 64))
                                  + top * (.0044 * noise(back, 26) + .0026 * noise(back + .7, 64)))
    short = (1 - thick) * (1 - crown)
    lump += short * (.0008 * noise(points, 40) + .0005 * noise(points * vec(1, .3, 1), 110)) * smoothstep(.10, .13, y)
    r = EYE.distance(points)
    lump += .0006 * bump(r, 1.45, .20) * np.sin(r * 30 + 3 * noise(points, 60)) * part('head')
    lump += .0010 * smoothstep(.34, .42, h) * noise(points, 90) * part('head')
    lip = smoothstep(.31, .34, h) * bump(u, -.068, .022)
    lump += .0007 * lip * np.sin(2 * np.pi * (h + .004 * noise(points, 80)) / .0075)
    lump += crown * (.0008 * np.sin(2 * np.pi * (m + .012 * noise(points, 26)) / .019) + .0016 * noise(points * vec(.3, 1, 1), 70))
    claw = smoothstep(.086, .076, y) * part('front', 'rear')
    lump *= 1 - .85 * part('ear')  # Thinner than a hank of wool
    return lump * (1 - claw) + claw * (.0004 * np.sin(2 * np.pi * y / .010 + noise(points, 40)) + .0005 * noise(points * vec(1, .15, 1), 120))


def frost(points, normals, noise):
    """Rime settles on what faces the sky."""
    return smoothstep(.10, .90, normals[:, 1] + .22 * noise(points, 7)) * smoothstep(.85, 1.15, points[:, 1])


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 5), noise(points, 30)
    top = smoothstep(1.00, 1.18, y - .30 * np.abs(x))
    strand = (1 - top) * noise(points * vec(1, .16, 1), 60) + top * noise(points * vec(1, 1, .16), 60)
    umber, peat, straw = rgb(.082, .050, .030), rgb(.026, .018, .013), rgb(.300, .215, .130)
    rime, cream, skin = rgb(.52, .53, .54), rgb(.40, .335, .25), rgb(.055, .042, .042)
    thick, crown = wool(points, part), boss(points, part)
    c = np.tile(umber, (len(points), 1))
    c = mix(c, peat, .85 * smoothstep(.98, .62, y + .10 * broad) * thick)
    # An old saddle of bleached wool behind the hump, where the sun and the snow lie.
    saddle = smoothstep(.06, .50, normals[:, 1] + .2 * broad) * bump(z, -.10, .34) * part('trunk') * smoothstep(.94, 1.06, y)
    c = mix(c, straw, .80 * saddle)
    c = mix(c, straw * .6, .45 * part('trunk', 'neck') * smoothstep(1.05, 1.22, y) * smoothstep(.0, .2, z))
    c = mix(c, rime, .36 * frost(points, normals, noise) * thick)
    c *= (1 + .34 * strand * thick)[:, None]
    # Short cream stockings below the skirt.
    legs = part('front', 'rear') * (1 - thick)
    c = mix(c, cream * .85, .86 * legs)
    c = mix(c, peat, .75 * legs * smoothstep(.20, .11, y + .02 * fine))
    face = part('head', 'jaw', 'earroot')
    bald = face * (1 - thick)
    c = mix(c, peat * 1.5, .80 * bald)
    c = mix(c, cream, .85 * face * smoothstep(.290, .345, h + .02 * fine + .16 * (-u - .05)) * smoothstep(-.17, -.02, u + .06))
    c = mix(c, cream, .55 * face * bump(EYE.distance(points), 2.25, .45) * smoothstep(.0, .6, (u - EYE.at[2]) / EYE.r * -1 + .4))
    d = EYE.distance(points)
    rim = face * smoothstep(1.60, 1.38, d + .06 * fine)
    pad = part('head') * smoothstep(.415, .436, h + .010 * fine + .22 * np.maximum(0, .030 - m)) * smoothstep(-.064, -.050, u)
    lips = face * smoothstep(.31, .345, h) * smoothstep(.0100, .0050, np.abs(GAP.f(points.T)) + .003 * fine)
    bare = np.maximum.reduce([rim, pad, lips])
    c = mix(c, skin * (1 + .3 * fine)[:, None], bare)
    lining = face * smoothstep(.0045, .0015, GAP.f(points.T)) * smoothstep(.060, .046, m + .8 * np.maximum(h - .39, 0))
    c = mix(c, rgb(.17, .070, .070) * (.25 + .75 * smoothstep(MOUTH, .43, h))[:, None], lining)
    bare = np.maximum(bare, lining)
    t, n = EAR.lining(points, normals)
    inner = part('ear') * smoothstep(.05, .35, n) * smoothstep(.10, .25, t)
    c = mix(c, straw, .55 * inner)
    c = mix(c, mix(np.tile(rgb(.21, .165, .115), (len(points), 1)), rgb(.070, .052, .040), smoothstep(.02, .13, m)) * (1 + .5 * noise(points * vec(.3, 1, 1), 60))[:, None], crown)
    claw = part('front', 'rear') * smoothstep(.086, .078, y)
    c = mix(c, rgb(.050, .042, .038) * (1 + .4 * noise(points * vec(1, .15, 1), 110))[:, None], claw)
    code = 1 - .25 * bare
    code = np.where(np.maximum(claw, crown) > .5, .5, code)
    c *= (1 - .62 * cavity * (1 - .85 * crown) * (1 - .45 * thick))[:, None]
    c *= (1 + .10 * fine + .08 * broad)[:, None]
    return np.clip(c, .004, .8), code


def coat(volume, count, seed, wide):
    """Guard hair: where each hank is rooted, how long it is and which way it lies."""
    rng = np.random.default_rng(seed)
    points, quads = volume.surface()
    points = volume.metres(points)
    a, b, c = (points[quads[:, i]] for i in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    x, y, z = np.abs(a.T[0]), a.T[1], a.T[2]
    m, h, u = SKULL.local(a.T)
    # Roots would come out through the far side of the ear.
    face = (z > .98) & (h > -.01) & (u > -.13) | (EAR.near(x, y, z) > 0)
    skirt = bump(y, .62, .17) * smoothstep(.08, .16, x + .4 * np.maximum(0, z - .45))
    beard = smoothstep(.62, .80, z) * smoothstep(1.02, .84, y) * smoothstep(.76, .82, y + .25 * (z - .62))
    tail = smoothstep(-.90, -.94, z) * smoothstep(.98, .80, y)
    leg = (y < .46) & (np.abs(z - .10) > .30)
    feather = bump(y, .19, .05) * (y < .30) * .55
    length = np.where(leg, .055 * feather / .55, .075 + .055 * smoothstep(1.15, .85, y) + .155 * skirt + .12 * beard + .14 * tail)
    want = area * np.where(face, 0, np.where(leg, 3.5 * feather, .65 + 2.6 * skirt + 1.8 * beard + 6 * tail))
    pick = np.sort(rng.choice(len(a), count, replace=False, p=want / want.sum()))
    roots = volume.settle(a[pick], 2)
    n = volume.normal(roots)
    down = np.array([0, -1, 0]) + np.outer(smoothstep(.55, .95, n[:, 1]), (0, 0, -1.2)) + np.array([0, 0, -.22])
    down += np.outer(smoothstep(.55, .85, roots[:, 2]), (0, 0, -.75))  # The beard blows back, not into the mouth
    lie = down - n * (down * n).sum(1)[:, None]
    lie /= np.maximum(np.linalg.norm(lie, axis=1, keepdims=True), 1e-6)
    size = length[pick] * rng.uniform(.65, 1.25, count)
    # Fresh underwool shows through here and there. The beard is the darkest hair.
    pale = np.where(roots[:, 1] < .46, .75, .04 + .70 * smoothstep(.98, 1.18, roots[:, 1])) + .5 * rng.uniform(0, 1, count) ** 4
    return roots, n, lie.astype(np.float32), size, rng.uniform(.75, 1.25, count) * wide * np.interp(size, (.03, .30), (.55, 1.25)), pale, .55 + .7 * beard[pick]


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level))
    if level == 3:
        return out
    head_ = names.index('head')
    p = SKULL
    for side in (-1, 1):
        P = lambda x, h, u: p(side * x, h, u)
        out.append(horn([P(.075, .002, .072), P(.128, .002, .048), P(.166, .030, -.020), P(.180, .092, -.090), P(.176, .180, -.122), P(.170, .262, -.100), P(.172, .318, -.052)],
                        (.034, .0365, .0325, .0275, .0215, .0140, .0020), head_, level, .60, 24, .86, 18, 6))
    roots, n, lie, size, width, pale, hang = coat(volume, (5200, 1700, 460)[level], 21, (.0125, .0180, .0270)[level])
    bone, weight = skin(roots)
    out.append(locks(bone, weight, roots, n, lie, size, width, (4, 3, 2)[level], 31, .14, hang, pale))
    if level < 2:
        out.append(JAW.tongue(names, level, .235, .175, .030, -.080, .0085))
    if level == 0:
        out += EYE.lashes(names, np.random.default_rng(3), 16, (.012, .019))
    return out
