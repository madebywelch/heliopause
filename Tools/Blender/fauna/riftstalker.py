"""Riftstalker: an ambush hunter that lives in fractured ground and kills by weight.

Why it looks like this:
- In low gravity a chase is decided by grip and by mass arriving at once, not by
  speed. The mass sits in the shoulders and neck. The loin is lean and arched, a
  spring for one leap.
- Broad paws carry claws that never draw back. The dewclaw is a hook for holding
  on once it has landed.
- The tail is a third of its length and heavy at the root. It turns the body in
  the air, where legs cannot.
- It hunts at the mouth of warm vents. A row of pits along the upper lip feels
  heat, so the eyes can stay small and deep under the brow.
- The coat is ash and basalt, split by rust lines like the rock it lies on.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, arm, blades, hackles, hock, horn, lerp, mix, one, paw, region, rgb, shift, skeleton,  # noqa: F401
                     talons, thigh)
from sculpt import (Frame, Sculpt, bump, capsule, ellipsoid, focus, loft, path, smoothstep, vec)

NAME = 'Riftstalker'

FRONT = dict(crest=(.078, 1.030, .335), shoulder=(.160, .770, .530), elbow=(.180, .555, .345),
             carpus=(.160, .200, .445), fetlock=(.163, .062, .492), coronet=(.165, .046, .535), toe=(.166, .0, .560))
REAR = dict(crest=(.080, .985, -.520), shoulder=(.104, .885, -.600), elbow=(.168, .600, -.425),
            carpus=(.150, .335, -.735), fetlock=(.155, .062, -.655), coronet=(.157, .046, -.612), toe=(.158, .0, -.587))

SKULL = Frame((0, .985, 1.075), -13)
EYE = Eye(SKULL, (.0605, .108, .0300), .0195, (.66, .70, .12), (.95, -.30), (.40, .50))
MOUTH = .135
JAW = Jaw(SKULL, (.060, -.005, -.050), 8, MOUTH, (0, .30, -.105))
GAP = JAW.mouth(.400, -.0600, -.0640, -.0560, .034, .014, .008, .0020)
EAR = Ear(SKULL(.078, -.028, .058), (.78, .70, -.34), (.50, .10, .85), .135, .0430, (2.4, 1.10), .012, 2.4, .7)

SPINE = [(0, .935, -.500), (0, .955, -.360), (0, .955, -.200), (0, .940, -.030), (0, .945, .150), (0, .955, .320)]
NECK = [(0, .925, .520), (0, .945, .650), (0, .965, .780), (0, .985, .900), (0, .992, 1.005)]
TAIL = [(0, .915, -.800), (0, .860, -1.020), (0, .755, -1.230), (0, .640, -1.430), (0, .555, -1.640), (0, .520, -1.880)]

FORE_TOES = ((-.047, .052), (-.017, .070), (.017, .070), (.047, .052))
HIND_TOES = ((-.042, .046), (-.015, .062), (.015, .062), (.042, .046))


def body(s):
    s.add('trunk', loft([
        (-.880, .905, .045, .050, .055, 2.0), (-.780, .895, .105, .090, .105, 2.1), (-.640, .885, .140, .110, .140, 2.2),
        (-.480, .885, .135, .112, .140, 2.2), (-.320, .880, .122, .108, .150, 2.2), (-.160, .850, .142, .130, .180, 2.2),
        (.020, .815, .188, .165, .228, 2.2), (.200, .800, .218, .185, .246, 2.2), (.360, .815, .214, .180, .240, 2.2),
        (.490, .845, .165, .155, .210, 2.1), (.600, .870, .110, .110, .150, 2.0), (.690, .880, .045, .055, .075, 2.0)]))
    # Spinous processes stand highest between the shoulder blades.
    s.add('trunk', path([(0, .970, -.640), (0, .990, -.360), (0, .975, -.120), (0, .985, .100), (0, 1.030, .290), (0, 1.030, .440),
                         (0, .995, .580)], (.022, .017, .016, .019, .026, .028, .024)), .07)
    s.add('trunk', capsule((.048, .955, -.540), (.062, .950, .240), .044, .046, .012), .05)  # Longissimus
    s.add('trunk', ellipsoid((.085, .930, .400), (.070, .085, .150)), .06)  # Trapezius over the blade
    s.add('trunk', path([(.060, .640, .560), (.055, .585, .420), (.040, .560, .230)], (.052, .055, .036)), .06)  # Pectorals
    s.add('trunk', path([(.120, .720, .200), (.150, .690, -.020), (.130, .725, -.230)], (.030, .032, .022)), .06)  # Oblique
    # Edge of the rib cage above a tucked waist.
    s.add('trunk', path([(.110, .960, -.170), (.146, .860, -.130), (.150, .740, -.020), (.090, .630, .120)], (.016, .019, .019, .014)), .04)
    s.add('trunk', path([(.080, .755, -.300), (.110, .720, -.400)], (.020, .024)), .06)  # Loose skin at the groin
    s.cut(ellipsoid((.170, .875, -.285), (.052, .072, .085)), .06)
    # A neck as wide as the skull.
    s.add('neck', path([(0, .905, .460), (0, .930, .620), (0, .950, .780), (0, .975, .920), (0, .985, 1.010)], (.170, .152, .120, .094, .074)), .07)
    s.add('neck', path([(.040, 1.015, .420), (.052, 1.030, .600), (.054, 1.035, .780), (.046, 1.045, .930), (.028, 1.050, 1.010)],
                       (.050, .054, .050, .042, .030)), .04)  # Splenius either side of the nape
    s.add('neck', path([(.135, .800, .530), (.112, .870, .690), (.090, .930, .850), (.074, .965, .990)], (.050, .052, .044, .032)), .03)  # Brachiocephalic
    s.add('neck', path([(.040, .690, .560), (.052, .790, .700), (.056, .865, .850), (.050, .915, .980)], (.050, .046, .038, .030)), .035)  # Sternocephalic
    s.add('neck', path([(0, .720, .620), (0, .800, .760), (0, .870, .900), (0, .905, .990)], (.052, .042, .034, .028)), .05)  # Windpipe and dewlap
    s.add('trunk', ellipsoid((.070, .700, .555), (.075, .090, .070)), .07)  # Breast
    s.add('tail', path([(0, .915, -.700)] + TAIL, (.092, .076, .062, .050, .041, .032, .012), (1, 0, 0), .86), .06)
    s.add('tail', path([(.040, .930, -.660), (.040, .895, -.860), (.024, .815, -1.080)], (.046, .040, .020)), .035)  # Muscle that swings it


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', loft([
        (-.085, .000, .056, .046, .048, 2.0), (-.030, .006, .082, .058, .062, 2.1), (.035, .006, .088, .058, .064, 2.2),
        (.095, .000, .074, .052, .058, 2.3), (.150, -.010, .059, .046, .046, 2.4), (.215, -.014, .053, .042, .042, 2.5),
        (.285, -.018, .052, .040, .040, 2.6), (.335, -.022, .046, .036, .036, 2.5), (.362, -.026, .034, .026, .028, 2.3),
        (.372, -.028, .022, .016, .018, 2.1)], p), .03)
    s.add('head', path([p(0, -.090, .040), p(0, -.030, .066), p(0, .045, .066)], (.013, .013, .008)), .025)  # Sagittal crest
    s.add('head', ellipsoid(p(.050, -.020, .034), (.040, .068, .040), ((1, 0, 0), p.f, p.u)), .025)  # Temporal muscle
    s.add('head', path([p(.050, -.085, .000), p(.076, -.055, -.028), p(.084, .000, -.030)], (.026, .028, .026)), .025)  # Jaw muscle behind the cheekbone
    s.add('head', ellipsoid(p(.066, .030, -.058), (.031, .066, .050), ((1, 0, 0), p.f, p.u)), .018)  # Masseter
    s.add('head', path([p(.088, -.020, -.014), p(.092, .040, -.016), p(.078, .098, -.014), p(.058, .150, -.022)], (.013, .015, .013, .009)), .014)  # Cheekbone
    # A heavy brow keeps the sun off a small eye and falls towards the nose.
    s.add('head', path([p(.070, .055, .046), p(.071, .090, .052), p(.058, .128, .042), p(.036, .160, .026)], (.013, .0145, .0125, .008)), .012)
    s.add('head', path([p(.0, .120, .046), p(.0, .200, .030), p(.0, .300, .022)], (.022, .021, .020)), .03)  # Bridge
    s.cut(ellipsoid(p(.072, .190, .014), (.020, .044, .018), ((1, 0, 0), p.f, p.u)), .022)  # Hollow behind the muzzle
    # Upper lip rolled over the teeth, swollen above the tusk.
    s.add('head', path([p(.066, .115, -.052), p(.057, .180, -.056), p(.053, .250, -.055), p(.049, .310, -.054), p(.032, .352, -.054), p(0, .364, -.052)],
                       (.017, .0150, .0150, .0155, .0145, .0130)), .012)
    s.add('head', ellipsoid(p(.044, .292, -.030), (.017, .036, .026), ((1, 0, 0), p.f, p.u)), .016)
    s.add('head', path([p(.052, .190, -.040), p(.047, .260, -.040), p(.034, .325, -.040)], (.014, .015, .015)), .012)
    # Mandible, deep at the back where it is loaded.
    s.add('jaw', path([jaw(.066, .000, -.072), jaw(.062, .060, -.100), jaw(.052, .130, -.108), jaw(.042, .210, -.100), jaw(.032, .280, -.092), jaw(.014, .322, -.086)],
                      (.026, .028, .025, .021, .020, .019)), .016)
    s.add('jaw', path([jaw(0, .060, -.105), jaw(0, .160, -.100), jaw(0, .260, -.092), jaw(0, .316, -.086)], (.034, .034, .027, .021)), .025)
    s.add('jaw', path([jaw(.058, MOUTH - .005, -.070), jaw(.050, .200, -.074), jaw(.040, .275, -.074), jaw(.022, .322, -.072), jaw(0, .334, -.072)],
                      (.012, .0110, .0110, .0110, .0110)), .010)
    s.add('head', ellipsoid(p(.054, .116, -.076), (.027, .054, .034), ((1, 0, 0), p.f, p.u)), .020)  # Cheek that closes the corner
    s.cut(GAP, .003)
    # Black folded skin at the corner of the mouth.
    s.add('head', path([p(.066, .100, -.056), p(.062, MOUTH + .010, -.060), p(.056, .170, -.063)], (.012, .010, .008)), .008)
    # Nose pad and comma nostrils.
    s.add('head', ellipsoid(p(0, .364, -.012), (.029, .015, .020), ((1, 0, 0), p.f, p.u)), .010)
    s.cut(path([p(.0100, .386, -.010), p(.0170, .376, -.011), p(.0265, .366, -.004)], (.0058, .0062, .0036)), .003)
    s.cut(path([p(0, .384, -.018), p(0, .378, -.060)], (.0020, .0026)), .006)
    for h, u, r in ((.190, -.034, .0052), (.216, -.036, .0058), (.243, -.036, .0060), (.270, -.036, .0056)):
        s.cut(ellipsoid(p(.0675, h, u), (.0125, r, r), ((1, 0, 0), p.f, p.u)), .004)  # Heat pits
    EYE.sculpt(s)
    EAR.sculpt(s)


def sheets(volume):
    return EAR.sheets(volume, 20, 12)


def slack(x, y, z):
    face = smoothstep(.99, 1.07, z)
    tail = smoothstep(-.84, -.94, z)
    return smoothstep(.36, .58, y + .55 * tail) * (1 - face) * (1 - .5 * tail) * (1 - EAR.near(x, y, z))


def sculpt():
    s = Sculpt()
    body(s)
    arm(s, 'front', FRONT, 1.72)
    c = FRONT['carpus']
    s.add('front', ellipsoid(shift(c, 0, .010, .002), (.041, .044, .038)), .02)
    s.add('front', capsule(shift(c, 0, .014, -.022), shift(c, 0, .002, -.040), .019, .017), .012)  # Accessory carpal
    s.add('front', path([shift(c, -.026, .010, -.004), shift(c, -.042, -.026, .004), shift(c, -.045, -.046, .018)], (.018, .017, .013)), .010)  # Thumb
    paw(s, 'front', FRONT, 1.22, FORE_TOES)
    thigh(s, 'rear', REAR, 1.20)
    hock(s, 'rear', REAR, 1.22)
    s.add('rear', capsule(REAR['carpus'], REAR['fetlock'], .0285, .0290, 0, (1, 0, 0), .86), .018)
    s.add('rear', capsule(shift(lerp(REAR['carpus'], REAR['fetlock'], .06), 0, 0, -.026), shift(REAR['fetlock'], 0, .02, -.022), .012, .011), .008)
    paw(s, 'rear', REAR, 1.12, HIND_TOES)
    head(s)
    return s


def axes(fine=1.0):
    eye = EYE.c
    return (focus(0, .30, .0026, .1), focus(-.012, 1.20, .0042, .05, (.03, .10, .0018), (eye[1], .12, .0017)),
            focus(-1.93, 1.50, .0042, .04, (FRONT['toe'][2], .08, .0022), (REAR['toe'][2], .08, .0022), (1.26, .22, .0017))) if fine == 1 else tuple(
                np.interp(np.linspace(0, len(a) - 1, int(len(a) / fine)), np.arange(len(a)), a) for a in axes())


def layout():
    eye = EYE.c
    return (focus(0, .30, .0036, .06, (eye[0], .024, .0012), (.045, .03, .0024)),
            focus(-.012, 1.20, .0070, .05, (.03, .05, .0024), (.32, .32, .0046), (.68, .10, .0052), (eye[1], .024, .0011), (.98, .11, .0025)),
            focus(-1.93, 1.50, .0072, .05, (-1.45, .40, .0062), (1.12, .10, .0034), (.50, .09, .0036), (-.66, .11, .0036), (FRONT['toe'][2] + .02, .08, .0026), (REAR['toe'][2] + .02, .08, .0026),
                  (eye[2], .024, .0011), (1.38, .09, .0023)))


THIN = ('ear',)
FACES = 33000
SEED = 10
LEVELS = (.30, .085, .024)
STRAND = (.030, .026, .024)
TEXELS = dict(head=1.9, jaw=1.8, ear=1.2, earroot=1.4, front=1.10, rear=1.05, neck=.95, trunk=.80, tail=.85)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    return skeleton(SPINE, NECK, TAIL, (0, .86, -.04), (0, .72, -.14), (0, .90, .52), (0, .90, -.78), SKULL, (0, .110, -.080),
                    (0, .290, -.020), (0, .25, -.02), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')))


def reach(points, part):
    y = points[:, 1]
    limb = np.interp(y, (.03, .07, .20, .34, .56, .80), (.010, .014, .020, .028, .050, .060))
    out = {'trunk': .075, 'neck': .070, 'tail': .060, 'head': .010, 'jaw': .010, 'ear': .012, 'earroot': .012}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .7 * smoothstep(.80, .66, y) * bump(z, -.16, .20) * (part == 'trunk'))
    # The muzzle wrinkles back off the tusks.
    weight('muzzle', .9 * smoothstep(.225, .320, h) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    return [([(.200, .640, .500), (.212, .540, .420), (.204, .430, .430), (.196, .320, .450)], .0022, .0055),
            ([(.205, .560, -.420), (.190, .480, -.560), (.175, .400, -.660)], .0020, .0050),
            ([SKULL(.060, .240, -.010), SKULL(.066, .200, -.018), SKULL(.080, .150, -.030)], .0012, .0028)]


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    body_ = part('trunk', 'neck', 'front', 'rear', 'tail')
    lump = noise(points, 22) * .0013 * body_ + noise(points * vec(1, .5, 1), 62) * .0007 * body_
    ribs = bump(z, .02, .16) * smoothstep(.08, .15, np.abs(x)) * bump(y, .80, .13) * part('trunk')
    lump += .0020 * ribs * np.sin(2 * np.pi * (z + .45 * y) / .058)
    # Skin gathers where the elbow, the groin and the throat fold.
    pit = np.maximum(bump(z, .30, .09) * bump(y, .62, .09), bump(z, -.36, .08) * bump(y, .72, .09))
    lump += .0010 * pit * np.sin(2 * np.pi * (.8 * y + .6 * z + .014 * noise(points, 11)) / .026)
    lump += .0014 * part('neck') * smoothstep(.06, .02, np.abs(x)) * smoothstep(.93, .82, y) * np.sin(2 * np.pi * (z + .5 * y + .004 * noise(points, 20)) / .030)
    # Snarl lines run back from the nose beside the bridge.
    snarl = smoothstep(.17, .22, h) * smoothstep(.335, .30, h) * smoothstep(-.035, .000, u) * smoothstep(.004, .016, m)
    lump += .0017 * snarl * np.sin(2 * np.pi * (h - .7 * u + .4 * m + .003 * noise(points, 40)) / .0165)
    r = EYE.distance(points)
    lump += .0005 * bump(r, 1.50, .20) * np.sin(r * 30 + 3 * noise(points, 70))
    lump += .0011 * smoothstep(.34, .36, h) * smoothstep(-.036, -.028, u) * noise(points, 160) * part('head')  # Pebbled nose
    # Old wounds from animals that fought back.
    for a, b, w in (((.21, .86, .47), (.20, .72, .40), .005), ((.20, .81, .50), (.20, .69, .44), .004), ((-.15, .92, -.55), (-.17, .80, -.50), .005),
                    ((-.052, 1.02, 1.29), (-.058, .955, 1.33), .003)):
        a, b = np.array(a), np.array(b)
        t = np.clip((points - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
        d = np.linalg.norm((points - a - t[:, None] * (b - a)) * vec(.35, 1, 1), axis=1)
        lump -= .0016 * np.exp(-(d / w) ** 2) * (np.sign(x) == np.sign(a[0]))
    # Pads are cracked leather.
    pad = part('front', 'rear') * smoothstep(.020, .008, y)
    return lump + .0006 * pad * noise(points, 130)


def cracks(points, noise):
    """Branching lines like fissures in rock, 1 on the line."""
    q = points * vec(0, .8, 1) + .050 * np.column_stack([noise(points + 7 * i, 6) for i in range(3)])
    main, twig = np.abs(noise(q * vec(1, .50, 1) + 3.1, 5.6)), np.abs(noise(q * vec(1, .7, 1) + 9.7, 12.5))
    # A fissure thins and closes along its length. Twigs only leave from one.
    width = .026 * smoothstep(-.25, .45, noise(points, 7))
    near = smoothstep(.30, .08, main)
    return np.maximum(smoothstep(width + .016, width * .35, main) * smoothstep(-.35, .0, noise(points, 7)), .8 * near * smoothstep(.055, .015, twig))


def flank_stripe(c, points, broad, fine):
    # Dip behind the shoulder blade, then climb over the tucked waist to the hip.
    x, y, z = points.T
    centre = .775 + .140 * smoothstep(.220, -.435, z) + .105 * smoothstep(.220, .650, z)
    taper = smoothstep(-.765, -.485, z) * smoothstep(.810, .535, z)
    width = (.034 + .016 * bump(z, .125, .300)) * taper
    distance = np.abs(y - centre + .012 * broad + .005 * fine)
    band = smoothstep(width + .009, .48 * width, distance) * taper * smoothstep(.055, .105, np.abs(x))
    pigment = rgb(.610, .078, .016) * (1 + .21 * broad + .13 * fine)[:, None]
    return mix(c, pigment, .83 * band)


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 6), noise(points, 34)
    ash, basalt, soot = rgb(.085, .073, .063), rgb(.032, .029, .028), rgb(.016, .015, .015)
    rust, pale, skin = rgb(.165, .062, .028), rgb(.215, .182, .140), rgb(.030, .025, .026)
    body_ = part('trunk', 'neck', 'front', 'rear', 'tail')
    c = np.tile(ash, (len(points), 1))
    c = mix(c, basalt, .92 * smoothstep(-.25, .65, normals[:, 1] + .30 * broad + .12 * fine))
    under = smoothstep(.10, -.62, normals[:, 1] + .12 * fine) * smoothstep(.84, .66, y - .32 * smoothstep(.55, .95, z)) * part('trunk', 'neck')
    c = mix(c, pale, .75 * under)
    c = mix(c, pale, .35 * part('front', 'rear') * smoothstep(.02, -.06, np.abs(x) - .150 + .02 * fine) * smoothstep(.24, .42, y))
    c = mix(c, ash * 1.5, .34 * smoothstep(.05, .45, noise(points * vec(1, .8, 1), 11)) * body_ * (1 - under))  # Lichen grey blotches
    # Rust fissures over the flank, each with a burnt edge.
    line = cracks(points, noise) * smoothstep(.50, .74, y + .06 * broad) * (1 - .8 * under) * body_ * smoothstep(1.02, .86, z)
    edge = smoothstep(.0, .35, line)
    c = mix(c, soot, .45 * edge)
    c = mix(c, rust * (1 + .5 * broad)[:, None], .78 * smoothstep(.55, 1.0, line))
    # Stockings, tail rings and a black tip.
    c = mix(c, soot, .85 * part('front', 'rear') * smoothstep(.34, .17, y + .03 * fine))
    rings = smoothstep(.15, .55, np.sin(27 * z + 1.2 * broad)) * smoothstep(-1.02, -1.20, z)
    c = mix(c, soot, .85 * part('tail') * np.maximum(rings, smoothstep(-1.66, -1.74, z)))
    c = mix(c, soot, .55 * smoothstep(.040, .010, np.abs(x) + .012 * fine) * smoothstep(.45, .9, normals[:, 1]) * part('trunk', 'neck'))
    face = part('head', 'jaw', 'earroot')
    c = mix(c, basalt, .85 * face)
    c = mix(c, soot, .85 * face * smoothstep(.18, .30, h + .02 * fine))
    c = mix(c, pale, .55 * face * bump(u + .10 * (h - .05), -.075, .030) * smoothstep(.17, .08, h) * smoothstep(-.09, -.02, h))
    c = mix(c, rust, .60 * face * bump(u - .42 * (h - .108), .064, .010) * smoothstep(.02, .06, h) * smoothstep(.17, .13, h))  # Brow fleck
    d = EYE.distance(points)
    c = mix(c, soot, .92 * face * smoothstep(2.6, 1.6, d + .1 * fine))
    rim = face * smoothstep(1.55, 1.36, d + .06 * fine)
    nose = part('head') * smoothstep(.336, .350, h + .004 * fine) * smoothstep(-.040, -.030, u)
    lips = face * smoothstep(.10, .14, h) * smoothstep(.013, .007, np.abs(GAP.f(points.T)) + .002 * fine)
    pits = part('head') * smoothstep(.0105, .0070, np.min([np.hypot(h - a, u - b) for a, b in ((.190, -.034), (.216, -.036), (.243, -.036), (.270, -.036))], 0)) * smoothstep(.040, .046, m)
    bare = np.maximum.reduce([rim, nose, lips, pits])
    c = mix(c, skin * (1 + .3 * fine)[:, None], bare)
    c = mix(c, rgb(.115, .035, .030), .8 * pits)
    lining = face * smoothstep(.0045, .0015, GAP.f(points.T)) * smoothstep(.052, .040, m + .7 * np.maximum(h - .29, 0))
    c = mix(c, rgb(.20, .055, .050) * (.25 + .75 * smoothstep(MOUTH, .32, h))[:, None], lining)
    bare = np.maximum(bare, lining)
    t, n = EAR.lining(points, normals)
    inner = part('ear') * smoothstep(.05, .35, n) * smoothstep(.06, .22, t)
    c = mix(c, soot, .7 * part('ear') * (1 - inner))
    c = mix(c, rgb(.17, .085, .070), .8 * inner)
    bare = np.maximum(bare, .8 * inner)
    pad = part('front', 'rear') * smoothstep(.022, .012, y + .004 * fine) * smoothstep(-.2, -.6, normals[:, 1])
    c = mix(c, skin, pad)
    bare = np.maximum(bare, pad)
    c *= (1 - .55 * cavity)[:, None]
    c *= (1 + .16 * fine + .10 * broad)[:, None]
    c = flank_stripe(c, points, broad, fine)
    return np.clip(c, .004, .8), 1 - .25 * bare


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level))
    if level == 3:
        return out
    head_, jaw_ = names.index('head'), names.index('jaw')
    p, jaw = SKULL, JAW
    for side in (-1, 1):
        P, J = (lambda x, h, u: p(side * x, h, u)), (lambda x, h, u: jaw(side * x, h, u))
        # Upper tusks lie outside the lower lip. Lower ones slot in front of them.
        out.append(horn([P(.0390, .300, -.040), P(.0425, .303, -.062), P(.0430, .298, -.088), P(.0410, .286, -.116)], (.0105, .0100, .0075, .0010), head_, level, .06, squash=.78))
        out.append(horn([J(.0270, .303, -.082), J(.0290, .312, -.064), J(.0290, .315, -.044), J(.0275, .311, -.026)], (.0090, .0085, .0060, .0009), jaw_, level, .06, squash=.8))
        if level > 1:
            continue
        for x, h, tall in ((.0085, .345, .011), (.0200, .338, .013)):
            out.append(horn([P(x, h, -.052), P(x, h + .001, -.062), P(x, h - .002, -.062 - tall)], (.0050, .0048, .0010), head_, level + 1, .04))
        for x, h, tall in ((.0070, .322, .010), (.0170, .318, .012)):
            out.append(horn([J(x, h, -.074), J(x, h + .001, -.062), J(x, h - .001, -.062 + tall)], (.0045, .0043, .0010), jaw_, level + 1, .04))
        # Shearing cheek teeth, just inside the lips.
        for i, h in enumerate(np.linspace(.255, .160, 5)):
            x = np.interp(h, (.16, .26), (.0480, .0410))
            size = (.8, 1, 1.25, 1.35, 1)[i]
            out.append(horn([P(x, h, -.050), P(x, h, -.060), P(x, h - .002, -.063 - .010 * size)], (.0078 * size, .0074 * size, .0012), head_, level + 1, .05, squash=.55))
            out.append(horn([J(x - .006, h + .006, -.082), J(x - .006, h + .006, -.068), J(x - .006, h + .004, -.064 + .009 * size)],
                            (.0070 * size, .0068 * size, .0012), jaw_, level + 1, .05, squash=.55))
    out += talons(names, FRONT, 'frontHoof', 1.22, FORE_TOES, level, .040, .82)
    out += talons(names, REAR, 'rearHoof', 1.12, HIND_TOES, level, .032, .82)
    c = FRONT['carpus']
    for tag, side in (('L', -1), ('R', 1)):
        at = lambda x, y, z: (side * (c[0] + x), c[1] + y, c[2] + z)
        out.append(horn([at(-.045, -.044, .014), at(-.048, -.060, .024), at(-.046, -.086, .026), at(-.040, -.104, .012)], (.0110, .0108, .0070, .0010),
                        names.index('frontCannon' + tag), level, .82, squash=.7))
    ridge = [(1.055, 1.010), (1.085, .900), (1.080, .760), (1.070, .600), (1.060, .440), (1.050, .280), (1.010, .100), (.995, -.120), (1.000, -.360),
             (.985, -.640), (.955, -.840), (.880, -1.060)]
    size = np.array([.026, .044, .058, .068, .074, .070, .056, .040, .034, .030, .030, .018])
    out += hackles(names, volume, skin, ridge, size, (420, 170, 60)[level], (.0015, .0024, .0045)[level], 11, .94, .30, .013, (4, 2, 1)[level])
    if level > 1:
        return out
    out.append(JAW.tongue(names, level, .105, .185, .026, -.074, .0065))
    if level == 0:
        # Whiskers.
        rng = np.random.default_rng(5)
        for side in (-1, 1):
            k = 14
            h, u = rng.uniform(.255, .325, k), rng.uniform(-.044, -.022, k)
            roots = np.array([p(side * .056, a, b) for a, b in zip(h, u)], np.float32)
            for _ in range(10):
                roots = volume.settle(roots, 1)
            n = volume.normal(roots)
            bone, weight = one(k, (names.index('muzzle'), 1))
            d = n + np.outer(rng.uniform(-.9, -.3, k), p.f) + np.outer(rng.uniform(-.4, .2, k), p.u)
            out += blades(roots, d, np.tile(p.u, (k, 1)), rng.uniform(.05, .11, k), np.full(k, .00045), bone, weight, 4, 6, rng.normal(0, .1, (k, 3)) - .15 * p.u)
    return out
