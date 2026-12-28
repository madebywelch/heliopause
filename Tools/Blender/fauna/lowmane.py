"""Lowmane. Long flanking guard hairs shield a short-haired belly from crosswind.
The leading edge of the brow is one continuous plough, hollow under the lip.
"""
import numpy as np

from anatomy import Ear, Eye, Jaw, front, hind, hoof, locks, mix, region, rgb, skeleton  # noqa: F401 build.py asks for region
from sculpt import Frame, Sculpt, bump, ellipsoid, focus, loft, path, smoothstep, vec

NAME = 'Lowmane'
FRONT = dict(crest=(.130, 1.350, .300), shoulder=(.226, .941, .589), elbow=(.235, .683, .401),
             carpus=(.219, .371, .536), fetlock=(.218, .150, .488), coronet=(.219, .076, .528), toe=(.220, .0, .556))
REAR = dict(crest=(.110, 1.130, -.523), shoulder=(.176, 1.010, -.622), elbow=(.233, .721, -.425),
            carpus=(.206, .452, -.768), fetlock=(.207, .144, -.719), coronet=(.208, .078, -.684), toe=(.209, .0, -.654))

SKULL = Frame((0, .990, 1.110), -36)
EYE = Eye(SKULL, (.109, .061, .001), .0260, (.97, .29, .10), (.98, .17), (.57, .51))
EAR = Ear(SKULL(.110, -.060, .041), (.93, .39, -.38), (.21, -.29, .92), .137, .051, (2.60, 1.42), .019, 3.2, .64)
JAW = Jaw(SKULL, (.085, .018, -.048), 5, .271, (0, .366, -.118))
GAP = JAW.mouth(.450, -.069, -.081, -.066, .034, .014, .007, .0020)

SPINE = [(0, 1.115, -.550), (0, 1.115, -.398), (0, 1.130, -.240), (0, 1.155, -.045), (0, 1.190, .146), (0, 1.193, .344)]
NECK = [(0, 1.150, .510), (0, 1.135, .653), (0, 1.102, .790), (0, 1.067, .915), (0, 1.025, 1.022)]
TAIL = [(0, 1.105, -.898), (0, 1.058, -.956), (0, .973, -.982), (0, .892, -.994), (0, .816, -.997), (0, .744, -.998)]


def body(s):
    # Tall shoulder spines anchor the head, the low back leaves room to gather the hind limbs.
    s.add('trunk', loft([
        (-.950, 1.006, .062, .074, .104, 2), (-.836, .994, .194, .164, .211, 2.2),
        (-.653, .985, .260, .224, .274, 2.2), (-.460, .986, .278, .235, .322, 2.1),
        (-.240, .975, .305, .265, .367, 2.1), (.007, .965, .314, .324, .364, 2.1),
        (.219, .983, .313, .392, .386, 2.2), (.415, .990, .292, .397, .406, 2.25),
        (.535, .997, .253, .355, .398, 2.3), (.702, 1.001, .204, .235, .312, 2.1),
        (.812, 1.010, .080, .130, .184, 2)]))
    s.add('trunk', path([(0, 1.194, -.482), (0, 1.204, -.239), (0, 1.311, .078), (0, 1.393, .316),
                         (0, 1.368, .513), (0, 1.235, .674)], (.045, .057, .071, .088, .073, .065)), .102)
    s.add('trunk', ellipsoid((.185, 1.055, .408), (.147, .263, .202)), .103)
    s.add('trunk', ellipsoid((.127, 1.021, -.627), (.160, .197, .192)), .093)
    # A double curtain, open under the belly. The scalloped hem survives into the far silhouette.
    s.add('trunk', path([(.221, .775, -.655), (.259, .742, -.397), (.272, .724, -.096), (.288, .714, .175),
                         (.273, .722, .402), (.240, .795, .545)], (.071, .082, .087, .081, .082, .062)), .117)
    s.add('trunk', path([(.259, .580, -.577), (.287, .464, -.409), (.293, .397, -.246), (.288, .428, -.033),
                         (.296, .410, .180), (.261, .492, .348)], (.052, .046, .049, .046, .052, .046)), .106)
    for z, edge, radius in ((-.580, .470, .066), (-.356, .397, .087), (-.145, .368, .079),
                            (.047, .391, .085), (.238, .372, .084), (.403, .456, .071)):
        s.add('trunk', path([(.264, .860, z), (.295, .618, z - .034), (.304, edge, z - .056)],
                            (radius, radius * .82, radius * .36), flat=(1, 0, 0), squash=.63), .095)
    s.add('neck', path(NECK, (.232, .221, .192, .166, .132)), .115)
    s.add('neck', path([(0, 1.283, .524), (0, 1.252, .701), (0, 1.196, .872), (0, 1.113, 1.039)],
                       (.101, .086, .083, .062)), .092)
    s.add('neck', path([(0, .797, .671), (0, .848, .800), (0, .889, .946), (0, .902, 1.052)],
                       (.158, .138, .114, .089)), .127)
    s.add('trunk', ellipsoid((.081, .731, .668), (.131, .159, .118)), .081)
    s.add('tail', path([(0, 1.120, -.820)] + TAIL, (.070, .053, .042, .037, .036, .031, .016)), .058)


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', loft([
        (-.117, .010, .062, .071, .079, 2), (-.029, .009, .122, .106, .106, 2.2),
        (.047, .002, .124, .091, .121, 2.3), (.114, .003, .111, .081, .108, 2.3),
        (.199, .004, .095, .063, .083, 2.5), (.282, .001, .081, .054, .069, 2.6),
        (.336, -.004, .084, .053, .059, 2.7), (.394, -.017, .079, .040, .045, 2.6),
        (.424, -.038, .051, .023, .027, 2.2)], p), .042)
    # The plate fans out ahead of the eyes. Its twin channels separate snow at the midline.
    frame = ((1, 0, 0), p.f, p.u)
    s.add('head', ellipsoid(p(0, .108, .088), (.145, .163, .044), frame), .018)
    s.add('head', path([p(0, .231, .087), p(.062, .214, .089), p(.105, .191, .086), p(.128, .156, .082)],
                       (.035, .037, .042, .032), flat=p.u, squash=.66), .012)
    s.add('head', path([p(0, .017, .116), p(0, .084, .126), p(0, .179, .119), p(0, .252, .077)],
                       (.014, .016, .014, .008)), .012)
    s.add('head', path([p(.072, .006, .048), p(.106, .043, .045), p(.116, .076, .039), p(.103, .117, .018)],
                       (.021, .018, .017, .012)), .014)
    s.add('head', path([p(.095, .052, -.029), p(.109, .089, -.032), p(.088, .158, -.037), p(.077, .222, -.042)],
                       (.021, .015, .013, .014)), .018)
    s.add('head', ellipsoid(p(.077, .093, -.067), (.043, .077, .064), ((1, 0, 0), p.f, p.u)), .020)
    s.add('jaw', path([jaw(.074, .054, -.109), jaw(.066, .141, -.125), jaw(.052, .238, -.116), jaw(.050, .329, -.101),
                      jaw(.041, .376, -.092), jaw(.022, .405, -.086)], (.036, .035, .030, .026, .023, .018)), .020)
    s.add('jaw', path([jaw(0, .099, -.112), jaw(0, .257, -.111), jaw(0, .363, -.100), jaw(0, .393, -.092)],
                      (.045, .039, .031, .023)), .031)
    s.add('head', path([p(.057, .228, -.051), p(.066, .302, -.058), p(.072, .358, -.054), p(.060, .396, -.052)],
                       (.030, .024, .024, .021)), .018)
    s.add('head', path([p(.073, .125, -.089), p(.072, .187, -.102), p(.070, .236, -.102), p(.065, .263, -.086)],
                       (.037, .034, .028, .016)), .018)
    s.cut(GAP, .003)
    s.add('head', path([p(.059, .270, -.061), p(.079, .337, -.067), p(.069, .379, -.070),
                        p(.038, .416, -.075), p(0, .422, -.075)], (.010, .013, .015, .015, .014)), .009)
    s.add('jaw', path([jaw(.055, .282, -.076), jaw(.051, .343, -.079), jaw(.042, .385, -.076),
                       jaw(.025, .404, -.076), jaw(0, .409, -.076)], (.010, .012, .013, .012, .011)), .010)
    # Raised rim above a narrow inlet, clear of the ground when pushing through snow.
    s.add('head', path([p(.045, .416, -.030), p(.067, .403, -.005), p(.074, .362, .014), p(.063, .326, .028)],
                       (.015, .016, .014, .012)), .012)
    s.cut(path([p(.039, .428, -.032), p(.061, .420, -.021), p(.077, .389, .006), p(.074, .358, .014)],
               (.005, .008, .008, .005)), .006)
    s.cut(path([p(0, .431, -.034), p(0, .429, -.069)], (.0031, .0042)), .006)
    EYE.sculpt(s)
    EAR.sculpt(s)


def sheets(volume):
    return EAR.sheets(volume, 20, 12)


def slack(x, y, z):
    return smoothstep(.42, .68, y) * smoothstep(1.090, .993, z) * (1 - EAR.near(x, y, z))


def sculpt():
    s = Sculpt()
    body(s)
    front(s, 'front', FRONT, 1.62)
    hind(s, 'rear', REAR, 1.50)
    # The high heel is joined to the shank by a thin fold over the tendon.
    s.add('rear', ellipsoid((.206, .508, -.806), (.025, .048, .044)), .019)
    hoof(s, 'front', FRONT, 1.40, 1.32)
    hoof(s, 'rear', REAR, 1.35, 1.30)
    head(s)
    return s


def axes(fine=1.0):
    a = (focus(0, .415, .0031, .02, (EYE.c[0], .032, .0018)), focus(-.012, 1.523, .005, .05, (.03, .10, .0021), (.931, .21, .0020)),
         focus(-1.090, 1.541, .0050, .05, (.56, .09, .0026), (-.65, .09, .0026), (1.256, .26, .0021)))
    return tuple(np.interp(np.linspace(0, len(v) - 1, int(len(v) / fine)), np.arange(len(v)), v) for v in a)


def layout():
    eye = EYE.c
    return (focus(0, .415, .0037, .06, (eye[0], .028, .0012)),
            focus(-.012, 1.523, .0086, .05, (.03, .05, .0030), (.288, .27, .0046), (eye[1], .026, .0012), (.754, .06, .0028), (.925, .081, .0027)),
            focus(-1.090, 1.541, .0088, .05, (.50, .08, .0038), (-.73, .12, .0036), (-.98, .04, .0040), (eye[2], .027, .0012), (1.36, .071, .0025)))


THIN = ('ear',)
FACES = 31000
SEED = 19
LEVELS = (.33, .093, .028)
STRAND = (.062, .039, .024)
TEXELS = dict(head=2.05, jaw=1.70, ear=1.18, earroot=1.15, front=1.10, rear=1.05, neck=.83, trunk=.78, tail=.72)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    ends = [(f'hem{i}{side}', parent, (sign * .29, .775, z), None)
            for side, sign in (('L', -1), ('R', 1))
            for i, (parent, z) in enumerate((('spine5', .30), ('spine3', -.04), ('spine1', -.42)))]
    return skeleton(SPINE, NECK, TAIL, (0, .981, -.04), (0, .68, -.06), (0, 1.14, .55), (0, 1.10, -.82), SKULL, (0, .219, -.109),
                    (0, .352, -.031), (0, .314, -.023), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')), ends)


def reach(points, part):
    limb = np.interp(points[:, 1], (.06, .11, .17, .38, .50, .65, .80), (.005, .012, .018, .022, .030, .050, .070))
    widths = {'trunk': .092, 'neck': .074, 'tail': .032, 'head': .010, 'jaw': .010, 'ear': .015, 'earroot': .015}
    return np.select([part == n for n in widths], list(widths.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    _, h, u = SKULL.local(points.T)
    weight('belly', .82 * smoothstep(.89, .63, y) * bump(z, -.10, .34) * (part == 'trunk'))
    weight('muzzle', smoothstep(.289, .398, h) * smoothstep(-.122, -.055, u) * (part == 'head'))
    EYE.weigh(points, weight)
    # Ribs take the root. The three overlapping pendulums carry the two free ends.
    hem = smoothstep(.176, .226, np.abs(x)) * smoothstep(.81, .550, y) * (part == 'trunk')
    for sign, side in ((-1, 'L'), (1, 'R')):
        share = hem * (x * sign > 0)
        front_part = smoothstep(-.050, .308, z)
        back_part = smoothstep(-.020, -.419, z)
        weight('hem1' + side, share)
        weight('hem0' + side, share * front_part)
        weight('hem2' + side, share * back_part)


def veins():
    return [([SKULL(.080, .276, -.036), SKULL(.090, .185, -.045), SKULL(.110, .137, -.061), SKULL(.109, .090, -.085)], .0012, .0032)]


def layers(points, part):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    limbs = part('front', 'rear')
    inward = smoothstep(.222, .161, np.abs(x)) * smoothstep(.108, .177, y) * smoothstep(.912, .640, y) * limbs
    belly = smoothstep(.239, .139, np.abs(x)) * smoothstep(.812, .670, y) * part('trunk')
    wool = part('trunk', 'neck', 'tail') - belly + limbs * smoothstep(.173, .485, y) * (1 - inward)
    wool += part('head', 'earroot') * smoothstep(.025, -.047, h) + part('ear') * .36
    shield = part('head') * smoothstep(.032, .059, u) * smoothstep(-.071, -.005, h) * smoothstep(.267, .230, h)
    return np.clip(wool, 0, 1), shield, inward, belly


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    wool, shield, inward, belly = layers(points, part)
    # On the sides, locks part and overlap. Across the withers they comb backwards.
    top = smoothstep(1.108, 1.279, y - .38 * np.abs(x) - .20 * z)
    down, swept = points * vec(1, .19, 1), points * vec(1, 1, .18)
    coarse = (.0053 * noise(points * vec(.85, .42, .79), 8) +
              (1 - top) * (.0047 * noise(down, 30) + .0025 * noise(down + .33, 60)) +
              top * (.0040 * noise(swept, 22) + .0026 * noise(swept, 62)))
    short = .0008 * noise(points, 42) + .0004 * noise(down, 113)
    # Stay inside the 4.5 mm bake cage even on the domed withers.
    lift = wool * (.0024 * np.tanh(coarse / .0024)) + (1 - wool) * short * (1 - .62 * inward)
    grain = np.sin(2 * np.pi * (h + .45 * np.abs(m) + .003 * noise(points, 63)) / .013)
    lift = lift * (1 - shield) + shield * (.00058 * grain + .00050 * noise(points, 120))
    lips = smoothstep(.27, .32, h) * bump(u, -.074, .025)
    lift += part('head', 'jaw') * (.00085 * smoothstep(.32, .40, h) * noise(points, 81) +
                                  .0006 * lips * np.sin((h + .004 * noise(points, 67)) * 810))
    claw = part('front', 'rear') * smoothstep(.092, .076, y)
    return lift * (1 - .80 * part('ear')) * (1 - claw) + .00045 * claw * np.sin(615 * y + noise(points, 38))


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    wool, shield, inward, belly = layers(points, part)
    broad, fine = noise(points, 5), noise(points, 35)
    mid = y + .054 * broad + .020 * fine
    oak, peat, straw = rgb(.075, .043, .024), rgb(.022, .014, .011), rgb(.322, .249, .175)
    skin, bridge = rgb(.038, .024, .023), rgb(.112, .086, .072)
    c = mix(np.tile(peat, (len(points), 1)), oak, smoothstep(.54, 1.118, mid))
    # Pale tips on the inclined mantle, a fork of fawn behind each cheek.
    collar = bump(z - .31 * (y - 1.0), .604, .111) * smoothstep(.712, 1.12, mid)
    ridge = smoothstep(1.118, 1.410, mid) * smoothstep(.04, .56, normals[:, 1])
    c = mix(c, straw, wool * (.42 * collar + .43 * ridge))
    c *= (1 + wool * .39 * noise(points * vec(1, .160, 1), 67))[:, None]
    c = mix(c, bridge, .80 * belly)
    legs = part('front', 'rear')
    c = mix(c, oak, legs * smoothstep(.45, .22, y))
    c = mix(c, rgb(.119, .074, .067), inward)
    face = part('head', 'jaw', 'earroot')
    orbit = EYE.distance(points)
    c = mix(c, bridge, .54 * face)
    c = mix(c, straw, face * (.40 * bump(orbit, 2.07, .31) + .30 * smoothstep(.245, .360, h)))
    # A broken cheek stripe runs from the tear duct to the underside of the jaw.
    streak = bump(h + .92 * u + .006 * fine, .069, .019) * smoothstep(-.006, -.043, u)
    c = mix(c, straw, .73 * face * streak)
    c = mix(c, peat, face * (.72 * bump(h, .192, .044) * smoothstep(.061, -.018, u)))
    rim = face * smoothstep(1.61, 1.42, orbit + .06 * fine)
    nostril = part('head') * smoothstep(.364, .400, h + .009 * fine + .19 * np.abs(m)) * smoothstep(-.065, -.041, u)
    lip = face * smoothstep(.273, .32, h) * smoothstep(.010, .005, np.abs(GAP.f(points.T)) + .003 * fine)
    bare = np.maximum.reduce([rim, nostril, lip])
    c = mix(c, skin * (1 + .27 * fine)[:, None], bare)
    lining = face * smoothstep(.005, .001, GAP.f(points.T)) * smoothstep(.064, .045, np.abs(m) + .86 * np.maximum(h - .371, 0))
    c = mix(c, rgb(.19, .071, .068) * (.29 + .71 * smoothstep(.265, .40, h))[:, None], lining)
    t, n = EAR.lining(points, normals)
    ear = part('ear') * smoothstep(.09, .35, n) * smoothstep(.10, .25, t)
    c = mix(c, rgb(.236, .133, .086), .69 * ear)
    # The leading edge is rubbed smooth. Wear follows the grain of the brow.
    edge = smoothstep(.167, .251, h + .21 * np.abs(m) + .021 * fine) + .22 * bump(m, 0, .025)
    plate = mix(np.tile(rgb(.060, .044, .043), (len(points), 1)), rgb(.358, .285, .192), .82 * edge)
    c = mix(c, plate * (1 + .29 * noise(points * vec(.47, 1, 1), 89))[:, None], shield)
    claw = legs * smoothstep(.089, .078, y)
    c = mix(c, rgb(.051, .044, .041) * (1 + .39 * noise(points * vec(1, .15, 1), 113))[:, None], claw)
    code = np.where(np.maximum(claw, shield) > .5, .5, 1 - .25 * np.maximum.reduce([bare, lining, inward, ear]))
    c *= (1 - .61 * cavity * (1 - .86 * shield) * (1 - .47 * wool))[:, None]
    c *= (1 + .12 * fine + .094 * broad)[:, None]
    return np.clip(c, .004, .82), code


def coat(volume, seed, count, width):
    """Sample by surface area. The longest hanks grow out of the low skirt, clear of the feet."""
    rng = np.random.default_rng(seed)
    points, quads = volume.surface()
    points = volume.metres(points)
    a, b, c = (points[quads[:, i]] for i in range(3))
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    x, y, z = np.abs(a[:, 0]), a[:, 1], a[:, 2]
    m, h, u = SKULL.local(a.T)
    mask = ((z > 1.01) & (h > -.043)) | (EAR.near(x, y, z) > 0)
    parting = y + .095 * np.sin(18 * z + .6 * np.cos(8 * y)) + .036 * np.sin(42 * z + 4 * y)
    panel = smoothstep(.246, .303, x) * smoothstep(1.06, .652, parting) * smoothstep(.754, .521, np.abs(z))
    outer = smoothstep(.208, .232, x) * bump(y, .366, .119)
    tail = smoothstep(-.94, -.976, z) * smoothstep(1.02, .825, y)
    bib = smoothstep(.566, .784, z) * smoothstep(.970, .738, y)
    back = smoothstep(1.00, 1.176, y)
    visible = np.maximum.reduce([smoothstep(.184, .254, x), smoothstep(.733, .918, y), tail, bib])
    want = area * visible * smoothstep(.169, .251, y) * np.where(mask, 0, .88 + 2.56 * panel + 1.6 * outer + 2.0 * bib + 4 * tail)
    pick = np.sort(rng.choice(len(a), count, replace=False, p=want / want.sum()))
    roots = volume.settle(a[pick], 2)
    n = volume.normal(roots)
    down = np.array([0, -1, -.113]) + np.outer(smoothstep(.41, .92, n[:, 1]), (0, 0, -1.34))
    down += np.outer(bib[pick], (0, 0, -.304))
    lie = down - n * (down * n).sum(1)[:, None]
    lie /= np.maximum(np.linalg.norm(lie, axis=1, keepdims=True), 1e-6)
    fall = .56 + .38 * panel[pick] + .45 * bib[pick]
    size = (.082 + .063 * (1 - back) + .122 * panel + .039 * tail + .096 * bib)[pick] * rng.uniform(.62, 1.29, count)
    edge = .117 + .025 * np.cos(25 * roots[:, 2]) + .014 * np.sin(9 * roots[:, 2]) + rng.uniform(0, .131, count) ** 1.13
    size = np.minimum(size, np.maximum(.020, (roots[:, 1] - edge) / (1.07 + fall)))
    pale = .018 + .23 * back[pick] + .46 * rng.uniform(size=count) ** 6 + .33 * bump(roots[:, 2], .629, .11)
    broad = rng.uniform(.72, 1.28, count) * width * np.interp(size, (.024, .213), (.52, 1.19))
    return roots, n, lie.astype(np.float32), size, broad, pale, fall


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level))
    if level == 3:
        return out
    roots, n, lie, size, width, pale, fall = coat(volume, 24, (5060, 1610, 443)[level], (.0090, .0165, .025)[level])
    bone, weight = skin(roots)
    out.append(locks(bone, weight, roots, n, lie, size, width, (4, 3, 2)[level], 47, .204, fall, pale))
    if level < 2:
        out.append(JAW.tongue(names, level, .225, .150, .032, -.089, .0085))
    if level == 0:
        out += EYE.lashes(names, np.random.default_rng(33), 16, (.014, .022))
    return out
