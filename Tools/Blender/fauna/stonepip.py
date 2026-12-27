"""Stonepip: a round little burrower that lives by watching.

Why it looks like this:
- It weighs less than a kilogram and everything eats it, so it never goes further
  than a dash from a hole. Eyes sit high and wide on a flat head: they clear the
  rim of the burrow before anything else does, and they see the sky.
- Fore paws are spades with long claws. The upper arm is thick for its size.
- Loose cheeks carry a day's roots underground in one run.
- Upright it is a pillar on two broad haunches, with a pale front that the others
  see turn, all together, towards whatever is coming.

It is sculpted at four times life size, so that lids, lips and skin get the same
cells as those of a large animal. In the game its scale is about a quarter.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, arm, blades, hock, locks, mix, one, paw, region, rgb, shift, skeleton, talons,  # noqa: F401 build.py asks for region
                     thigh)
from ledgehorn import Scaled
from sculpt import (Frame, Sculpt, bump, ellipsoid, focus, loft, path, smoothstep, vec)

NAME = 'Stonepip'

FRONT = dict(crest=(.056, .372, .098), shoulder=(.100, .272, .188), elbow=(.118, .168, .104),
             carpus=(.106, .070, .168), fetlock=(.108, .031, .198), coronet=(.109, .024, .222), toe=(.109, .0, .240))
REAR = dict(crest=(.060, .350, -.170), shoulder=(.086, .262, -.196), elbow=(.150, .176, -.066),
            carpus=(.122, .064, -.226), fetlock=(.122, .030, -.140), coronet=(.122, .023, -.108), toe=(.122, .0, -.090))

SKULL = Frame((0, .408, .268), -20)
EYE = Eye(SKULL, (.0535, .062, .0270), .0215, (.88, .32, .30), (.98, .10), (.80, .76))
MOUTH = .102
JAW = Jaw(SKULL, (.030, .008, -.030), 4, MOUTH, (0, .138, -.062))
GAP = JAW.mouth(.180, -.0525, -.0560, -.0480, .0120, .0040, .0030, .0013)
EAR = Ear(SKULL(.0560, -.020, .036), (.66, .70, -.26), (.55, -.05, .80), .056, .0300, (2.15, 1.15), .005, 3.0, .85)

SPINE = [(0, .318, -.232), (0, .344, -.172), (0, .358, -.106), (0, .360, -.036), (0, .354, .034), (0, .342, .104)]
NECK = [(0, .312, .152), (0, .334, .180), (0, .356, .206), (0, .376, .232), (0, .393, .255)]
TAIL = [(0, .226, -.352), (0, .216, -.378), (0, .205, -.404), (0, .193, -.430), (0, .181, -.454), (0, .170, -.476)]

FORE_TOES = ((-.0270, .026), (-.0095, .036), (.0095, .036), (.0270, .026))
HIND_TOES = ((-.0270, .022), (-.0095, .030), (.0095, .030), (.0270, .022))
LIMB = .47


def larger(limb):
    return {k: tuple(c / LIMB for c in v) for k, v in limb.items()}


def body(s):
    # A pear: all haunch and belly, narrow where the shoulders pass through a hole.
    s.add('trunk', loft([
        (-.380, .210, .026, .040, .052, 2.0), (-.342, .214, .100, .100, .118, 2.1), (-.252, .226, .172, .166, .176, 2.2),
        (-.130, .238, .200, .186, .196, 2.2), (-.010, .244, .192, .172, .196, 2.2), (.090, .252, .162, .150, .186, 2.15),
        (.170, .264, .128, .126, .156, 2.1), (.235, .280, .084, .090, .104, 2.0), (.280, .292, .034, .044, .046, 2.0)]))
    s.add('trunk', ellipsoid((.108, .214, -.180), (.104, .132, .134)), .060)  # Haunch
    s.add('trunk', ellipsoid((.060, .280, .110), (.074, .096, .104)), .060)
    s.add('neck', path([(0, .296, .120), (0, .330, .176), (0, .364, .222), (0, .392, .256)], (.126, .112, .094, .078)), .050)
    s.add('neck', path([(0, .206, .200), (0, .260, .240), (0, .312, .268), (0, .346, .290)], (.080, .076, .064, .046)), .050)
    s.add('tail', path([(0, .244, -.318)] + TAIL, (.034, .027, .024, .022, .020, .017, .009)), .035)


def head(s):
    p, jaw = SKULL, JAW
    axes_ = ((1, 0, 0), p.f, p.u)
    s.add('head', loft([
        (-.058, -.004, .044, .036, .046, 2.0), (-.018, .000, .070, .052, .064, 2.1), (.030, .002, .077, .055, .068, 2.2),
        (.072, -.004, .068, .051, .060, 2.2), (.106, -.014, .051, .042, .046, 2.2), (.136, -.022, .038, .031, .034, 2.2),
        (.158, -.029, .027, .021, .024, 2.1), (.170, -.033, .013, .010, .012, 2.0)], p), .022)
    s.add('head', path([p(.034, .010, .042), p(.050, .044, .048), p(.046, .086, .038), p(.034, .108, .024)], (.0105, .0085, .0075, .0065)), .018)  # Brow
    s.add('head', ellipsoid(p(.0580, .052, -.040), (.040, .060, .044), axes_), .022)  # Pouch
    s.add('head', ellipsoid(p(.0440, .102, -.046), (.026, .034, .026), axes_), .018)
    s.add('head', path([p(.020, .128, -.038), p(.022, .150, -.042), p(.012, .166, -.044)], (.0175, .0165, .0125)), .010)  # Whisker pads
    s.add('jaw', path([jaw(.034, .030, -.068), jaw(.026, .075, -.074), jaw(.016, .115, -.070), jaw(.006, .142, -.066)], (.0200, .0185, .0155, .0120)), .014)
    s.add('jaw', path([jaw(0, .060, -.074), jaw(0, .110, -.070), jaw(0, .146, -.065)], (.024, .0190, .0130)), .012)
    s.cut(GAP, .0025)
    s.add('head', path([p(.0245, MOUTH + .004, -.0510), p(.0230, .132, -.0545), p(.0135, .158, -.0560), p(.004, .164, -.0555)], (.0050, .0066, .0074, .0070)), .006)
    s.add('jaw', path([jaw(.0220, MOUTH + .006, -.0560), jaw(.0180, .130, -.0575), jaw(.0090, .150, -.0575), jaw(0, .153, -.0570)], (.0044, .0054, .0058, .0058)), .005)
    s.add('head', ellipsoid(p(0, .167, -.018), (.0130, .0080, .0100), axes_), .006)  # Nose
    s.cut(path([p(.0045, .178, -.020), p(.0105, .171, -.0165), p(.0140, .162, -.0150)], (.0026, .0030, .0018)), .002)
    s.cut(path([p(0, .181, -.027), p(0, .177, -.056)], (.0018, .0028)), .005)
    EYE.sculpt(s)
    del s.steps[-2]  # No tear trough on so round an eye
    EAR.sculpt(s)


def sheets(volume):
    return EAR.sheets(volume, 14, 10)


def slack(x, y, z):
    face = smoothstep(.275, .325, z) * smoothstep(.28, .34, y)
    return smoothstep(.09, .16, y) * (1 - face) * (1 - .7 * smoothstep(-.33, -.37, z)) * (1 - EAR.near(x, y, z))


def sculpt():
    s = Sculpt()
    body(s)
    limbs = Scaled(s, LIMB)
    arm(limbs, 'front', larger(FRONT), 1.62, 1)
    thigh(limbs, 'rear', larger(REAR), 1.45)
    hock(limbs, 'rear', larger(REAR), 1.25)
    c, f = REAR['carpus'], REAR['fetlock']
    s.add('rear', path([c, f, REAR['coronet']], (.026, .024, .020)), .014)  # It rests on the whole of a long hind foot
    paw(s, 'front', FRONT, .58, FORE_TOES)
    paw(s, 'rear', REAR, .56, HIND_TOES)
    head(s)
    return s


def axes(fine=1.0):
    a = (focus(0, .235, .0024, .03, (EYE.c[0], .026, .0011)),
         focus(-.010, .520, .0030, .05, (.024, .034, .0014), (.390, .070, .0015), (EYE.c[1], .024, .0011)),
         focus(-.565, .490, .0030, .05, (.228, .046, .0015), (-.110, .050, .0016), (.380, .075, .0013), (EYE.c[2], .026, .0011)))
    return tuple(np.interp(np.linspace(0, len(v) - 1, int(len(v) / fine)), np.arange(len(v)), v) for v in a)


def layout():
    eye = EYE.c
    return (focus(0, .235, .0058, .06, (eye[0], .020, .0016), (.110, .034, .0036)),
            focus(-.010, .520, .0090, .06, (.020, .024, .0032), (eye[1], .020, .0016), (.360, .040, .0034)),
            focus(-.565, .490, .0098, .06, (.236, .036, .0034), (-.095, .036, .0036), (eye[2], .020, .0016), (.410, .030, .0030)))


THIN = ('ear',)
FACES = 5400
SEED = 11
LEVELS = (.33, .100, .026)
STRAND = (.115, .088, .062)
TEXELS = dict(head=1.8, jaw=1.5, ear=1.1, earroot=1.3, front=1.15, rear=1.0, neck=.90, trunk=.80, tail=.80)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    return skeleton(SPINE, NECK, TAIL, (0, .270, -.04), (0, .160, -.08), (0, .300, .16), (0, .240, -.340), SKULL, (0, .090, -.054),
                    (0, .130, -.030), (0, .12, -.02), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')))


def reach(points, part):
    limb = np.interp(points[:, 1], (.02, .05, .09, .15, .24), (.004, .010, .018, .030, .045))
    out = {'trunk': .050, 'neck': .038, 'tail': .022, 'head': .008, 'jaw': .007, 'ear': .012, 'earroot': .012}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .8 * smoothstep(.20, .11, y) * bump(z, -.08, .13) * (part == 'trunk'))
    weight('muzzle', smoothstep(.115, .152, h) * smoothstep(-.075, -.040, u) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    return []


def furred(points, part):
    """How much coat covers a point. Paws and nose are short haired."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    return np.clip(part('trunk', 'neck', 'tail', 'earroot') + part('front', 'rear') * smoothstep(.055, .100, y) +
                   part('head', 'jaw') * smoothstep(.135, .095, h) + .4 * part('ear'), 0, 1)


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    fur = furred(points, part)
    # Tufts lie back along the body and part over the haunch.
    lie = points * vec(1, .8, .32)
    lump = fur * (.0030 * noise(points, 16) + .0034 * noise(lie, 44) + .0020 * noise(lie + .7, 96)) * (1 - .82 * part('ear')) * (1 - .55 * part('head', 'jaw'))
    lump += (1 - fur) * (.0005 * noise(points, 90) + .0003 * noise(points, 210))
    r = EYE.distance(points)
    lump *= smoothstep(1.1, 1.7, r)
    lump += .0003 * bump(r, 1.42, .17) * np.sin(r * 26 + 3 * noise(points, 60)) * part('head')
    pads = part('front', 'rear') * smoothstep(.012, .004, y)
    return lump + pads * .0006 * noise(points, 170)


def paint(points, normals, part, noise, cavity):
    """A plain, light coat that the material dyes for each world: brown, grey, pale or sand."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 9), noise(points, 48)
    strand = noise(points * vec(1, .8, .28), 100)
    back, flank, cream, dark, skin = rgb(.150, .124, .098), rgb(.225, .184, .138), rgb(.52, .47, .38), rgb(.026, .021, .018), rgb(.085, .060, .055)
    fur = furred(points, part)
    c = np.tile(flank, (len(points), 1))
    top = smoothstep(-.10, .75, normals[:, 1] + .20 * fine) * smoothstep(.24, .34, y)
    c = mix(c, back, .85 * top * part('trunk', 'neck', 'head', 'earroot'))
    # Grizzled over the back, plain on the flank.
    c = mix(c, cream, .28 * top * smoothstep(.10, .55, fine) * part('trunk', 'neck'))
    # The front that the colony reads: chin, throat, breast and belly.
    front = smoothstep(.30, -.35, normals[:, 1] - .55 * normals[:, 2] + .10 * broad)
    low = smoothstep(.235, .165, y - .55 * np.maximum(z - .13, 0) + .012 * broad)
    c = mix(c, cream, .90 * np.clip(front * low, 0, 1) * part('trunk', 'neck'))
    c = mix(c, cream, .85 * part('jaw'))
    # Face: dark cap, pale ring and cheek, a dark line through the eye.
    face = part('head', 'earroot')
    d = EYE.distance(points)
    c = mix(c, dark * 2.4, .62 * face * smoothstep(.022, .046, u + .006 * fine) * smoothstep(-.04, .02, h) * smoothstep(.135, .085, h))
    c = mix(c, cream, .62 * face * bump(d, 1.90, .22))
    c = mix(c, cream, .72 * face * smoothstep(-.012, -.040, u + .006 * fine))
    c = mix(c, dark * 1.6, .85 * face * bump(u - .0245 + .16 * (h - .062), 0, .0085) * smoothstep(.95, 1.35, d) * smoothstep(-.035, .000, h) * smoothstep(.130, .108, h))
    c = mix(c, flank * 1.15, .6 * face * smoothstep(.10, .135, h) * smoothstep(-.03, -.01, u))
    leg = part('front', 'rear')
    c = mix(c, dark * 1.9, .80 * leg * smoothstep(.100, .050, y + .012 * fine))
    c = mix(c, dark, .90 * part('tail') * smoothstep(-.405, -.435, z + .010 * fine))
    rim = face * smoothstep(1.50, 1.30, d + .05 * fine)
    nose = part('head') * smoothstep(.0145, .0100, np.sqrt((m / 1.2) ** 2 + (h - .170) ** 2 + (u + .018) ** 2))
    pads = leg * smoothstep(.014, .008, y) * smoothstep(-.3, -.7, normals[:, 1])
    bare = np.maximum.reduce([rim, nose, pads])
    c = mix(c, skin * (1 + .3 * fine)[:, None], bare)
    c = mix(c, dark, .9 * rim)
    lining = part('head', 'jaw') * smoothstep(.0030, .0010, GAP.f(points.T)) * smoothstep(.0210, .0150, m)
    c = mix(c, rgb(.21, .080, .075), lining)
    bare = np.maximum(bare, lining)
    t, n = EAR.lining(points, normals)
    ear = part('ear')
    inner = ear * smoothstep(.05, .35, n) * smoothstep(.05, .22, t)
    c = mix(c, rgb(.33, .205, .165), .75 * inner)
    c = mix(c, dark * 2, .75 * ear * smoothstep(.74, .95, t + .04 * fine))
    bare = np.maximum(bare, .7 * inner)
    c *= (1 + .30 * strand * fur)[:, None]
    c *= (1 - .55 * cavity * (1 - .4 * fur))[:, None]
    c *= (1 + .10 * fine + .08 * broad)[:, None]
    return np.clip(c, .004, .8), 1 - .25 * bare


def coat(volume, count, seed):
    """Tufts that break the outline: cheeks, nape, flank, haunch and tail."""
    rng = np.random.default_rng(seed)
    points, quads = volume.surface()
    points = volume.metres(points)
    a, b, c = (points[quads[:, i]] for i in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    x, y, z = np.abs(a.T[0]), a.T[1], a.T[2]
    m, h, u = SKULL.local(a.T)
    face = (z > .255) & ((h > .020) & (u > -.030) | (h > .085)) & (y > .27)
    tail = smoothstep(-.372, -.392, z)
    cheek = bump(h, .035, .05) * bump(u, -.045, .035) * (z > .24)
    leg = (y < .085) & (z < .27)
    want = area * np.where(face | leg | (EAR.near(x, y, z) > .3), 0, .55 + 5 * tail + 1.6 * cheek + .5 * smoothstep(.13, .19, x)) * (1 - .6 * smoothstep(.02, .14, z) * smoothstep(.34, .24, y))
    pick = np.sort(rng.choice(len(a), count, replace=False, p=want / want.sum()))
    roots = volume.settle(a[pick], 2)
    n = volume.normal(roots)
    way = np.tile(vec(0, -.42, -1), (count, 1))
    lie = way - n * (way * n).sum(1)[:, None]
    lie /= np.maximum(np.linalg.norm(lie, axis=1, keepdims=True), 1e-6)
    breast = smoothstep(.02, .14, a[pick, 2]) * smoothstep(.34, .24, a[pick, 1])
    size = (.050 + .040 * tail[pick] + .006 * cheek[pick]) * (1 - .45 * breast) * rng.uniform(.65, 1.25, count)
    under = smoothstep(.10, -.45, n[:, 1] - .5 * n[:, 2])
    pale = np.where(tail[pick] > .5, 0, .12 + .55 * under + .14 * rng.uniform(-1, 1, count))
    return roots, n, lie.astype(np.float32), size, np.clip(pale, 0, 1)


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, min(3, level + 1)))
    out += list(talons(names, FRONT, 'frontHoof', .52, FORE_TOES, min(3, level + 1), .046, .55))
    if level == 3:
        return out
    if level < 2:
        out += list(talons(names, REAR, 'rearHoof', .46, HIND_TOES, level + 1, .024, .6))
    count = (1050, 240, 60)[level]
    roots, n, lie, size, pale = coat(volume, count, 5)
    bone, weight = skin(roots)
    rng = np.random.default_rng(8)
    out.append(locks(bone, weight, roots, n, lie, size * (1, 1.05, 1.15)[level], (.0030, .0076, .0150)[level] * rng.uniform(.8, 1.25, count),
                     (2, 1, 1)[level], 9, .52, .36, pale))
    if level == 0:
        # Whiskers feel the wall of the tunnel.
        for tag, side in (('L', -1), ('R', 1)):
            k = 9
            at = np.array([SKULL(side * .026, q, -.034 + .010 * np.sin(5 * i)) for i, q in enumerate(rng.uniform(.128, .152, k))], np.float32)
            at = volume.settle(at, 6)
            way = np.column_stack([side * rng.uniform(.8, 1.1, k), rng.uniform(-.45, .35, k), rng.uniform(-.15, .45, k)])
            bone, weight = one(k, (names.index('muzzle'), 1))
            out += blades(at, way, np.tile(vec(0, 1, 0), (k, 1)), rng.uniform(.060, .115, k), np.full(k, .00085), bone, weight, 3, 11 + side, np.tile(vec(0, -.16, -.10), (k, 1)))
    return out
