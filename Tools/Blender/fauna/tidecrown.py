"""Tidecrown: a wader of long, shallow tides on a world pulled by a near moon.

Why it looks like this:
- Six stilts keep a compact body above the flood. Below the knee they are bare
  scale, as on a wading bird, so nothing holds the water.
- Hooves splay wide on mud, joined by a web, and close again as they lift.
- The neck reaches the bed from full height. The nose hangs over the lip as a
  soft trunk that feels for shoots and shuts against the swell.
- The coat is short, oiled and ringed like light on a sea floor.
- A deep, flat tail steers when the tide lifts the animal off its feet.
- Both parents carry the crown. It breaks up the head among standing reeds and
  is shed and grown again with the season.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, front, hind, hoof, horn, locks, mix, plates, region, rgb, skeleton)  # noqa: F401 build.py asks for region
from sculpt import (Frame, Sculpt, bump, capsule, ellipsoid, focus, loft, path, smoothstep, vec)

NAME = 'Tidecrown'

FRONT = dict(crest=(.075, 1.385, .390), shoulder=(.146, 1.125, .580), elbow=(.140, .930, .440),
             carpus=(.154, .520, .560), fetlock=(.160, .165, .545), coronet=(.162, .070, .592), toe=(.163, .0, .622))
MIDDLE = dict(crest=(.140, 1.270, -.045), shoulder=(.214, 1.060, .105), elbow=(.220, .875, -.025),
              carpus=(.232, .490, .052), fetlock=(.240, .158, .036), coronet=(.242, .068, .080), toe=(.243, .0, .108))
REAR = dict(crest=(.085, 1.275, -.465), shoulder=(.108, 1.185, -.560), elbow=(.166, .925, -.385),
            carpus=(.158, .595, -.735), fetlock=(.165, .172, -.672), coronet=(.167, .070, -.626), toe=(.168, .0, -.597))

SKULL = Frame((0, 1.815, .970), -27)
EYE = Eye(SKULL, (.0450, .078, .0120), .0270, (.95, .22, .10), (.98, .18), (.66, .54))
MOUTH = .250
JAW = Jaw(SKULL, (.044, .015, -.045), 5, MOUTH, (0, .33, -.100))
GAP = JAW.mouth(.400, -.0600, -.0720, -.0560, .024, .009, .006, .0014)
EAR = Ear(SKULL(.046, -.038, .020), (.93, .02, -.36), (.15, -.25, .90), .225, .0400, (2.7, .90), .030, 2.2, .55)

SPINE = [(0, 1.265, -.440), (0, 1.275, -.310), (0, 1.280, -.170), (0, 1.285, -.020), (0, 1.300, .150), (0, 1.310, .320)]
NECK = [(0, 1.290, .540), (0, 1.370, .690), (0, 1.505, .785), (0, 1.665, .835), (0, 1.800, .905)]
TAIL = [(0, 1.215, -.740), (0, 1.150, -.850), (0, 1.055, -.945), (0, .945, -1.015), (0, .835, -1.065), (0, .735, -1.100)]


def body(s):
    s.add('trunk', loft([
        (-.790, 1.205, .030, .045, .060, 2.0), (-.710, 1.200, .096, .104, .120, 2.1), (-.590, 1.190, .144, .138, .155, 2.2),
        (-.440, 1.175, .152, .148, .172, 2.2), (-.290, 1.155, .160, .152, .198, 2.2), (-.110, 1.130, .190, .170, .240, 2.2),
        (.070, 1.115, .204, .190, .275, 2.2), (.250, 1.120, .190, .210, .300, 2.15), (.410, 1.145, .154, .205, .305, 2.05),
        (.530, 1.170, .110, .170, .260, 2.0), (.640, 1.165, .050, .090, .140, 2.0)]))
    s.add('trunk', path([(0, 1.325, -.560), (0, 1.335, -.300), (0, 1.330, -.080), (0, 1.350, .130), (0, 1.395, .320), (0, 1.385, .470), (0, 1.340, .580)],
                        (.022, .018, .017, .019, .025, .027, .024)), .07)
    s.add('trunk', capsule((.045, 1.290, -.440), (.056, 1.300, .220), .042, .038, .008), .05)
    # The breastbone runs forward as a keel, like a boat.
    s.add('trunk', path([(0, .905, .640), (0, .835, .500), (0, .815, .300), (0, .845, .080)], (.034, .044, .040, .028)), .07)
    s.add('trunk', path([(.140, 1.240, -.180), (.178, 1.130, -.150), (.160, .980, -.030), (.080, .880, .140)], (.016, .018, .018, .014)), .045)
    s.cut(ellipsoid((.200, 1.215, -.270), (.048, .070, .060)), .05)
    s.add('neck', path([(0, 1.285, .480), (0, 1.350, .660), (0, 1.480, .765), (0, 1.650, .820), (0, 1.790, .890)],
                       (.112, .090, .069, .057, .056), (1, 0, 0), .82), .05)
    s.add('neck', path([(0, 1.030, .620), (0, 1.170, .735), (0, 1.350, .825), (0, 1.540, .880), (0, 1.695, .940)],
                       (.058, .055, .047, .040, .034)), .07)  # Windpipe
    s.add('neck', path([(.030, 1.770, .855), (.054, 1.620, .765), (.084, 1.450, .680), (.092, 1.350, .520)], (.026, .034, .046, .042)), .04)
    s.add('neck', path([(.040, 1.715, .900), (.046, 1.550, .850), (.062, 1.350, .770), (.118, 1.150, .650)], (.017, .022, .029, .040)), .028)
    s.add('neck', path([(.030, 1.680, .925), (.032, 1.480, .875), (.030, 1.250, .785), (.024, 1.060, .680)], (.013, .017, .021, .024)), .02)
    s.add('trunk', ellipsoid((.055, 1.010, .570), (.064, .100, .060)), .08)
    s.add('trunk', ellipsoid((.100, 1.200, .410), (.070, .170, .145)), .09)
    s.add('trunk', ellipsoid((.148, 1.110, .015), (.068, .155, .145)), .09)
    s.add('trunk', ellipsoid((.075, 1.150, -.620), (.085, .125, .125)), .07)
    # The rudder: narrow from behind, deep from the side.
    s.add('tail', path([(0, 1.240, -.680)] + TAIL, (.060, .056, .060, .068, .068, .054, .014), (1, 0, 0), .42), .05)


def web(s, part, limb, size):
    x, z = limb['toe'][0], limb['toe'][2]
    s.add(part, ellipsoid((x, .026 * size, z - .006 * size), (.030 * size, .022, .036 * size)), .020)


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', loft([
        (-.055, .000, .042, .040, .044, 2.0), (.000, .004, .057, .050, .058, 2.1), (.060, .002, .058, .046, .058, 2.2),
        (.125, -.004, .047, .042, .050, 2.3), (.190, -.006, .041, .048, .046, 2.2), (.250, -.006, .046, .060, .044, 2.2),
        (.305, -.014, .050, .062, .044, 2.2), (.355, -.032, .049, .054, .040, 2.2), (.395, -.058, .042, .042, .032, 2.1),
        (.420, -.082, .030, .028, .022, 2.0), (.430, -.094, .016, .014, .012, 2.0)], p), .03)
    s.add('head', capsule(p(.028, -.030, .010), p(.012, -.056, .018), .024, .020), .03)
    s.add('head', path([p(.012, .015, .046), p(.028, .012, .060), p(.036, .008, .076)], (.022, .021, .0190)), .016)  # Pedicles of the crown
    s.add('head', path([p(.0480, .034, .032), p(.0555, .060, .0410), p(.0550, .094, .0390), p(.0420, .126, .025)], (.0090, .0095, .0090, .0060)), .022)
    s.add('head', path([p(.052, .040, -.008), p(.0585, .062, -.016), p(.0570, .096, -.016), p(.0435, .128, -.008)], (.0090, .0082, .0075, .0060)), .020)
    s.add('head', path([p(.054, .010, -.026), p(.062, .050, -.026), p(.055, .110, -.028), p(.043, .180, -.030)], (.0085, .0090, .0085, .0060)), .014)
    s.cut(ellipsoid(p(.053, .160, .014), (.012, .036, .018), ((1, 0, 0), p.f, p.u)), .02)
    s.add('head', ellipsoid(p(.0370, .060, -.056), (.0205, .046, .042), ((1, 0, 0), p.f, p.u)), .016)
    s.add('head', path([p(.036, .075, -.052), p(.0325, .140, -.054), p(.0310, .200, -.054), p(.0310, MOUTH + .002, -.056)], (.026, .0205, .0165, .0120)), .02)
    s.add('jaw', path([jaw(.036, .080, -.072), jaw(.0310, .140, -.071), jaw(.0275, .200, -.067), jaw(.0265, MOUTH + .002, -.063)], (.026, .0200, .0165, .0110)), .024)
    s.add('head', path([p(0, .040, -.056), p(0, .130, -.056), p(0, .225, -.054)], (.034, .030, .024)), .03)
    s.add('jaw', path([jaw(.042, .028, -.058), jaw(.040, .055, -.092), jaw(.033, .110, -.100), jaw(.026, .190, -.090), jaw(.021, .270, -.080), jaw(.012, .335, -.074)],
                      (.0165, .0155, .0145, .0140, .0145, .0140)), .014)
    s.add('jaw', path([jaw(0, .110, -.088), jaw(0, .200, -.084), jaw(0, .290, -.076), jaw(0, .348, -.070)], (.021, .021, .018, .014)), .02)
    s.cut(GAP, .003)
    s.add('head', path([p(.0300, MOUTH + .004, -.0525), p(.0390, .310, -.054), p(.0400, .355, -.066), p(.0300, .395, -.086), p(0, .418, -.098)],
                       (.0055, .0085, .0100, .0105, .0105)), .009)  # Hem of the trunk
    s.add('jaw', path([jaw(.0265, MOUTH + .006, -.0600), jaw(.0255, .300, -.0610), jaw(.0190, .338, -.0615), jaw(0, .358, -.0610)], (.0050, .0062, .0072, .0078)), .008)
    # Tube nostrils, opening down and forward.
    for x, h, u in ((.0185, .410, -.066),):
        s.add('head', path([p(x + .004, .360, -.022), p(x + .004, .395, -.040), p(x, .418, -.066)], (.0190, .0195, .0165)), .014)
        s.cut(path([p(x + .001, .370, -.044), p(x + .001, .402, -.056), p(x, .432, -.080)], (.0070, .0105, .0115)), .004)
    s.cut(path([p(0, .425, -.040), p(0, .425, -.100)], (.0030, .0036)), .010)
    EYE.sculpt(s)
    EAR.sculpt(s)


def sheets(volume):
    return EAR.sheets(volume)


def slack(x, y, z):
    face = smoothstep(.86, .97, z) * smoothstep(1.60, 1.70, y)
    tail = smoothstep(-.80, -.90, z)
    return smoothstep(.68, .92, y) * (1 - face) * (1 - .8 * tail) * (1 - EAR.near(x, y, z))


def sculpt():
    s = Sculpt()
    body(s)
    front(s, 'front', FRONT, .98)
    front(s, 'middle', MIDDLE, .84)
    hind(s, 'rear', REAR, .96)
    for part, limb, size in (('front', FRONT, 1.16), ('middle', MIDDLE, 1.10), ('rear', REAR, 1.12)):
        hoof(s, part, limb, size, 1.75)
        web(s, part, limb, size)
    head(s)
    return s


def axes(fine=1.0):
    a = (focus(0, .35, .0028, .03, (.03, .06, .0018)), focus(-.012, 1.95, .0044, .05, (.03, .10, .0017), (.45, .20, .0030), (1.79, .17, .0018)),
         focus(-1.13, 1.40, .0042, .05, (.60, .08, .0024), (.08, .07, .0024), (-.64, .08, .0024), (1.10, .27, .0018)))
    return tuple(np.interp(np.linspace(0, len(v) - 1, int(len(v) / fine)), np.arange(len(v)), v) for v in a)


def layout():
    eye = EYE.c
    return (focus(0, .35, .0030, .03, (.05, .04, .0025), (eye[0], .030, .0012)),
            focus(-.012, 1.95, .0080, .05, (.03, .05, .0027), (.44, .42, .0048), (eye[1], .030, .0012), (1.52, .20, .0048), (1.70, .09, .0028), (1.87, .04, .0026)),
            focus(-1.13, 1.40, .0080, .06, (.55, .10, .0032), (.02, .11, .0031), (-.68, .10, .0032), (.74, .14, .0044), (eye[2], .030, .0012), (1.00, .04, .0026), (1.33, .06, .0022)))


THIN = ('ear',)
FACES = 33000
SEED = 3
LEVELS = (.30, .085, .024)
STRAND = (.055, .060, .035)
TEXELS = dict(head=1.9, jaw=1.9, ear=1.2, earroot=1.5, front=1.15, middle=1.15, rear=1.05, neck=1.0, trunk=.85, tail=.9)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    return skeleton(SPINE, NECK, TAIL, (0, 1.180, -.04), (0, 1.00, -.06), (0, 1.27, .52), (0, 1.22, -.72), SKULL, (0, .185, -.082),
                    (0, .310, -.020), (0, .28, -.02), JAW, EYE, EAR,
                    (('front', FRONT, 'spine5'), ('middle', MIDDLE, 'spine3'), ('rear', REAR, 'pelvis')))


def reach(points, part):
    y = points[:, 1]
    limb = np.interp(y, (.05, .11, .18, .44, .54, .74, .95, 1.15), (.005, .010, .014, .014, .022, .026, .055, .060))
    out = {'trunk': .075, 'neck': .055, 'tail': .045, 'head': .009, 'jaw': .008, 'ear': .018, 'earroot': .014}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .75 * smoothstep(1.08, .90, y) * bump(z, -.10, .22) * (part == 'trunk'))
    # The whole trunk of the nose moves, not only its lip.
    weight('muzzle', smoothstep(.235, .370, h) * smoothstep(-.135, -.060, u) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    p = SKULL
    return [([p(.045, .235, -.034), p(.050, .195, -.036), p(.055, .155, -.050), p(.056, .120, -.084)], .0014, .0032),
            ([(.075, 1.120, .680), (.176, 1.000, .560), (.190, .860, .520), (.170, .720, .550), (.168, .600, .565)], .0022, .0052),
            ([(.225, .910, -.340), (.212, .820, -.440), (.200, .710, -.590), (.190, .620, -.700)], .0020, .0050)]


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    lump = noise(points, 24) * .0009 * part('trunk', 'neck', 'front', 'middle', 'rear')
    lump += noise(points * vec(1, .35, 1), 58) * .0004 * (y > .65) * (1 - part('ear', 'earroot'))
    ribs = bump(z, -.02, .17) * smoothstep(.09, .16, np.abs(x)) * bump(y, 1.12, .12) * part('trunk')
    lump += .0013 * ribs * np.sin(2 * np.pi * (z + .42 * y) / .052)
    # Below the knee, square scutes down the front and small scales behind.
    legs = part('front', 'middle', 'rear') * smoothstep(.62, .50, y)
    edge, _, tone = plates(points * vec(1.2, .75, 1.2), .0135, 7)
    lump += legs * (.0013 + .0004 * tone) * smoothstep(.02, .30, edge) * smoothstep(.06, .09, y)
    r = EYE.distance(points)
    lump += .00045 * bump(r, 1.42, .17) * np.sin(r * 34 + 3 * noise(points, 70)) * part('head')
    # The nose wrinkles across itself where it shortens.
    nose = part('head') * smoothstep(.20, .27, h) * smoothstep(-.075, -.045, u - .5 * np.minimum(0, .33 - h))
    lump += .0010 * nose * np.sin(2 * np.pi * (h - .35 * u + .010 * noise(points, 24)) / .0155) * smoothstep(-.5, .3, noise(points, 20))
    lump += .0009 * nose * noise(points * vec(1, 1, 1), 48)
    lump += .0007 * smoothstep(.30, .36, h) * noise(points, 100) * part('head')
    # Rays stiffen the edge of the tail.
    lump += .0016 * part('tail') * smoothstep(-.86, -.98, z) * np.sin(2 * np.pi * (.75 * y - .66 * z + .003 * noise(points, 20)) / .024)
    claw = smoothstep(.058, .050, y) * part('front', 'middle', 'rear')
    return lump * (1 - claw) + claw * (.0002 * np.sin(2 * np.pi * y / .0078 + noise(points, 40)) + .0004 * noise(points * vec(1, .15, 1), 140))


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 6), noise(points, 32)
    slate, deep, pearl = rgb(.120, .135, .135), rgb(.030, .037, .042), rgb(.47, .47, .43)
    foam, weed, skin = rgb(.38, .42, .42), rgb(.090, .085, .045), rgb(.050, .046, .052)
    flush, horny = rgb(.255, .120, .100), rgb(.052, .048, .048)
    trunk = part('trunk', 'neck', 'front', 'middle', 'rear', 'tail')
    c = np.tile(slate, (len(points), 1))
    c = mix(c, deep, .92 * smoothstep(-.05, .72, normals[:, 1] + .22 * broad) * trunk)
    under = smoothstep(.22, -.50, normals[:, 1] + .10 * fine) * smoothstep(1.24, 1.02, y - .75 * np.maximum(z - .56, 0)) * part('trunk', 'neck', 'front', 'middle', 'rear')
    c = mix(c, pearl, .88 * under)
    c = mix(c, pearl, .55 * smoothstep(1.22, .96, y + .06 * broad) * smoothstep(.62, .85, y) * trunk)
    # Rings of light: pale open loops with a dark heart, small on the neck, broken near the belly.
    warped = points + .012 * np.column_stack([noise(points + 5 * i, 14) for i in range(3)])
    edge, middle, tone = plates(warped * vec(.55, 1, .86), .066, 13)
    keep = smoothstep(-.70, -.30, tone + .35 * broad) * smoothstep(.0, .10, edge)
    ring = bump(middle, .37 + .06 * tone, .085) * keep
    heart = smoothstep(.36, .20, middle) * keep
    where = trunk * smoothstep(.72, .90, y) * smoothstep(1.62, 1.42, y)
    c = mix(c, foam, .54 * ring * where * (1 - .7 * under))
    c = mix(c, deep, .70 * heart * where * (1 - .5 * under))
    # Bare lower legs, dark, with a rime of salt at the high water line.
    legs = part('front', 'middle', 'rear')
    c = mix(c, horny * 1.1, .93 * legs * smoothstep(.66, .54, y + .03 * fine))
    c = mix(c, foam, .36 * legs * bump(y + .012 * noise(points, 50), .545, .020))
    c = mix(c, flush * .6, .26 * legs * bump(y, .505, .05))
    c = mix(c, deep, .7 * part('tail') * smoothstep(1.02, .86, y + .02 * fine))
    face = part('head', 'jaw', 'earroot')
    c = mix(c, deep, .84 * face * smoothstep(-.020, .026, u + .010 * fine))
    c = mix(c, pearl, .72 * face * smoothstep(-.028, -.062, u + .008 * fine) * smoothstep(.27, .17, h))
    d = EYE.distance(points)
    c = mix(c, pearl, .75 * face * bump(d, 2.02, .26) * smoothstep(-.2, .6, (u - EYE.at[2]) / EYE.r + .9))
    c = mix(c, deep, .92 * face * bump(u + .24 * (h - .09), -.004, .010) * smoothstep(.09, .11, h) * smoothstep(.25, .16, h))
    rim = face * smoothstep(1.55, 1.36, d + .06 * fine)
    nose = part('head') * smoothstep(.300, .345, h - .55 * (u + .05) + .012 * fine)
    lips = face * smoothstep(.245, .275, h) * smoothstep(.0105, .0055, np.abs(GAP.f(points.T)) + .003 * fine)
    bare = np.maximum.reduce([rim, nose, lips])
    c = mix(c, skin * (1 + .3 * fine)[:, None], bare)
    c = mix(c, flush * .8, .50 * nose * smoothstep(.05, -.3, noise(points, 22)))
    t, n = EAR.lining(points, normals)
    ear = part('ear')
    inner = ear * smoothstep(.05, .35, n) * smoothstep(.06, .22, t)
    c = mix(c, deep, .75 * ear * (1 - inner))
    c = mix(c, flush * 1.1, .8 * inner)
    c = mix(c, pearl, .7 * ear * smoothstep(.80, .95, t + .03 * fine))
    lining = face * smoothstep(.0045, .0015, GAP.f(points.T)) * smoothstep(.0315, .0255, m + .35 * np.maximum(h - .33, 0)) * (h < .40)
    c = mix(c, rgb(.19, .070, .070) * (.25 + .75 * smoothstep(MOUTH, .36, h))[:, None], lining)
    # Algae where the pedicles meet the crown.
    c = mix(c, weed, .55 * part('head') * smoothstep(.062, .078, u) * smoothstep(.06, .03, h))
    claw = legs * smoothstep(.058, .052, y)
    c = mix(c, rgb(.065, .058, .050) * (1 + .35 * noise(points * vec(1, .15, 1), 120))[:, None], claw)
    scale = legs * smoothstep(.62, .52, y)
    bare = np.maximum.reduce([bare, .8 * inner, lining, scale])
    code = np.where(claw > .5, .5, 1 - .25 * bare)
    c *= (1 - .58 * cavity * (1 - .4 * claw))[:, None]
    c *= (1 + .08 * fine + .08 * broad)[:, None]
    return np.clip(c, .004, .8), code


def crown(names, level):
    """Two beams that rise, open and close again into a ring, with tines on the outside."""
    head_ = names.index('head')
    beam = [tuple(SKULL(.0350, .008, .060)), tuple(SKULL(.0470, .000, .118)), (.082, 1.985, .980), (.146, 2.040, .930), (.198, 2.112, .932), (.205, 2.190, .995), (.168, 2.255, 1.070), (.110, 2.290, 1.120)]
    tines = (([(.050, 1.925, 1.008), (.074, 1.955, 1.060), (.074, 2.010, 1.108), (.064, 2.075, 1.124)], .0118),
             ([(.134, 2.030, .938), (.172, 2.062, .845), (.172, 2.130, .775), (.158, 2.215, .765)], .0118),
             ([(.176, 2.070, .920), (.248, 2.110, .905), (.292, 2.185, .925), (.300, 2.270, .965)], .0112),
             ([(.200, 2.140, .950), (.180, 2.215, .905), (.168, 2.300, .900)], .0096),
             ([(.203, 2.200, 1.005), (.246, 2.265, 1.030), (.258, 2.335, 1.060)], .0088),
             ([(.170, 2.110, .780), (.205, 2.165, .735), (.218, 2.220, .735)], .0068),
             ([(.284, 2.170, .920), (.318, 2.205, .880), (.332, 2.255, .870)], .0062),
             ([(.150, 2.268, 1.088), (.150, 2.325, 1.130), (.138, 2.375, 1.140)], .0066))
    rng = np.random.default_rng(4)
    for side in (-1, 1):
        turn = lambda q: [(side * (a + rng.normal(0, .003)), b + rng.normal(0, .004), c + rng.normal(0, .004)) for a, b, c in q]
        yield horn(turn(beam), (.0240, .0195, .0178, .0165, .0150, .0128, .0088, .0020), head_, level, .16, 9, 1, 16, 6)
        for line, r in tines[:(8, 8, 5)[level]]:
            yield horn(turn(line), np.linspace(1, .16, len(line)) ** .8 * r, head_, level, .10, 9, 1, 12, 5)


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level))
    if level == 3:
        # The crown is the animal from far away.
        out += [h for i, h in enumerate(crown(names, 2)) if i % 6 < 4]
        return out
    out += crown(names, level)
    # A fringe down the front of the neck, matted like weed.
    rng = np.random.default_rng(6)
    count = (420, 170, 60)[level]
    t = rng.uniform(0, 1, count)
    line = np.array([(1.70, .985), (1.55, .925), (1.38, .880), (1.20, .805), (1.06, .730), (.94, .690)])
    s = t * (len(line) - 1)
    roots = np.column_stack([rng.normal(0, .017, count), np.interp(s, np.arange(6), line[:, 0]), np.interp(s, np.arange(6), line[:, 1])]).astype(np.float32)
    for _ in range(25):
        roots = volume.settle(roots, 1)
    n = volume.normal(roots)
    lie = np.tile(vec(0, -1, -.15), (count, 1))
    lie = lie - n * (lie * n).sum(1)[:, None]
    size = np.interp(t, (0, .35, .8, 1), (.030, .085, .125, .07)) * rng.uniform(.6, 1.25, count)
    bone, weight = skin(roots)
    out.append(locks(bone, weight, roots, n, lie, size, rng.uniform(.7, 1.2, count) * (.0050, .0076, .0110)[level], (4, 3, 2)[level], 12, .10))
    if level > 1:
        return out
    out.append(JAW.tongue(names, level, .175, .160, .0125, -.066))
    if level == 0:
        out += EYE.lashes(names, rng, 16, (.012, .018))
    return out
