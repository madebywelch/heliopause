"""Ferndiver: a shy browser that lives under the ferns, on a humid world at a fifth of a gee.

Why it looks like this:
- Everything about it says that it passes under things. The back is an arch that
  parts the fronds, the head hangs low in front of it like the point of a wedge,
  and the horns lie back along the line of the brow.
- The hind limbs are longer and far heavier than the fore. It leaves from a
  standstill with one drive of the haunches.
- It lives in shade, by scent and by sound. The eyes are large and dark with a
  wide pupil. In front of each lies a wet gland that it wipes on twigs.
- The coat is as dark as the ground above and carries no pattern. The only mark
  is a white flag under the tail, shown for a second to those who follow.

It is sculpted at twice its size, because the limbs of the pipeline are those of
an animal a metre tall. FaunaBuild.Size brings it down to 55 centimetres.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, front, hackles, hind, hoof, horn, locks, mix, region, rgb, skeleton,  # noqa: F401 build.py asks for region
                     table)
from sculpt import (Frame, Sculpt, Shape, axis, blend, bump, capsule, ellipsoid, loft, path, smoothstep, vec)

NAME = 'Ferndiver'

# Skeleton in metres, right side.
FRONT = dict(crest=(.058, 1.000, .300), shoulder=(.118, .770, .455), elbow=(.108, .625, .325),
             carpus=(.098, .345, .392), fetlock=(.096, .118, .378), coronet=(.096, .054, .414), toe=(.096, .0, .440))
REAR = dict(crest=(.082, 1.050, -.340), shoulder=(.100, .930, -.420), elbow=(.156, .705, -.235),
            carpus=(.116, .440, -.545), fetlock=(.110, .132, -.488), coronet=(.110, .058, -.444), toe=(.110, .0, -.416))

SKULL = Frame((0, 1.075, .775), -36)
EYE = Eye(SKULL, (.0395, .066, .0130), .0280, aim=(.87, .46, .12), tear=(.45, .003))
MOUTH = .166
JAW = Jaw(SKULL, (.038, .018, -.034), 5, MOUTH, (0, .216, -.062))
GAP = JAW.mouth(.244, -.0425, -.0478, -.0370, wide=.016, vault=.006, floor=.004)
EAR = Ear(SKULL(.040, -.030, .026), (.70, .60, -.42), (.50, .04, .86), .165, half=.0460, roll=(2.6, 1.05), taper=3.2)

SPINE = [(0, 1.020, -.335), (0, 1.080, -.235), (0, 1.108, -.120), (0, 1.098, .000), (0, 1.050, .130), (0, .985, .250)]
NECK = [(0, .935, .400), (0, .960, .500), (0, 1.000, .590), (0, 1.045, .668), (0, 1.072, .724)]
TAIL = [(0, .985, -.580), (0, .952, -.630), (0, .898, -.664), (0, .836, -.680), (0, .776, -.684), (0, .724, -.680)]


def body(s):
    s.add('trunk', loft([
        (-.600, .895, .028, .045, .060, 2.0), (-.530, .898, .100, .116, .134, 2.1), (-.425, .898, .146, .166, .176, 2.2),
        (-.300, .896, .156, .202, .190, 2.2), (-.170, .888, .164, .228, .206, 2.2), (-.030, .872, .172, .230, .224, 2.2),
        (.110, .854, .162, .208, .230, 2.2), (.240, .838, .136, .174, .220, 2.15), (.360, .832, .102, .138, .190, 2.1),
        (.460, .842, .060, .096, .126, 2.0), (.520, .856, .030, .050, .070, 2.0)]))
    s.add('trunk', path([(0, 1.010, -.52), (0, 1.080, -.37), (0, 1.126, -.22), (0, 1.136, -.07), (0, 1.098, .09), (0, 1.030, .23), (0, .972, .36)],
                        (.026, .024, .022, .021, .021, .022, .024)), .08)
    s.add('trunk', capsule((.046, 1.050, -.36), (.054, 1.055, .12), .044, .036, .008), .05)
    s.add('trunk', path([(0, .655, .42), (0, .626, .30), (0, .620, .16)], (.030, .036, .030)), .06)
    s.add('trunk', path([(.136, 1.030, -.130), (.172, .890, -.100), (.150, .765, .010), (.084, .672, .140)], (.014, .015, .014, .012)), .045)
    s.cut(ellipsoid((.194, .965, -.195), (.040, .070, .052)), .05)
    s.add('trunk', ellipsoid((.085, .850, .330), (.062, .150, .130)), .08)
    s.add('trunk', ellipsoid((.072, .885, -.460), (.088, .135, .120)), .07)
    s.add('trunk', ellipsoid((.048, .745, .440), (.052, .080, .052)), .07)
    # A short neck that carries the head level with the belly line of the arch.
    s.add('neck', path([(0, .930, .330), (0, .958, .470), (0, .998, .570), (0, 1.044, .655), (0, 1.070, .715)], (.098, .080, .064, .055, .052), (1, 0, 0), .84), .05)
    s.add('neck', path([(0, .770, .470), (0, .868, .548), (0, .952, .618), (0, 1.012, .690)], (.056, .048, .040, .032)), .06)
    s.add('neck', path([(.026, 1.060, .660), (.052, .990, .560), (.076, .925, .440), (.080, .905, .350)], (.024, .032, .042, .040)), .04)
    s.add('neck', path([(.036, 1.012, .700), (.046, .930, .610), (.060, .830, .520), (.090, .770, .470)], (.015, .020, .026, .032)), .028)
    s.add('tail', path([(0, .992, -.515)] + TAIL, (.050, .036, .027, .022, .018, .014, .007), (1, 0, 0), .92), .05)


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', ellipsoid(p(0, .002, .002), (.0495, .0500, .0600), ((1, 0, 0), p.u, p.f)), .028)
    s.add('head', loft([
        (-.028, .000, .0420, .0400, .0360, 2.0), (.030, .000, .0550, .0480, .0450, 2.1), (.072, -.003, .0530, .0490, .0480, 2.2),
        (.122, -.008, .0355, .0400, .0395, 2.2), (.165, -.013, .0255, .0320, .0310, 2.3), (.205, -.019, .0220, .0260, .0255, 2.4),
        (.230, -.025, .0190, .0200, .0205, 2.3), (.243, -.029, .0125, .0120, .0125, 2.1)], p), .026)
    s.add('head', capsule(p(.024, -.024, .010), p(.010, -.046, .014), .020, .017), .028)
    s.add('head', ellipsoid(p(0, .034, .036), (.044, .054, .020), ((1, 0, 0), p.f, p.u)), .022)  # Pad under the horns
    s.add('head', path([p(.0455, .028, .030), p(.0525, .052, .0400), p(.0510, .084, .0370), p(.0390, .112, .0220)], (.0078, .0080, .0074, .0055)), .020)
    s.add('head', path([p(.0495, .034, -.008), p(.0550, .052, -.0180), p(.0520, .086, -.0170), p(.0385, .112, -.0080)], (.0082, .0078, .0070, .0055)), .018)
    s.add('head', path([p(.050, .008, -.020), p(.056, .044, -.024), p(.047, .096, -.024), p(.033, .150, -.024)], (.0076, .0080, .0072, .0050)), .014)
    # The gland: a swollen rim ahead of the eye and below it. Its slit is drawn by relief().
    s.add('head', ellipsoid(p(.0385, .126, -.0050), (.0090, .0240, .0125), ((1, 0, 0), p.f, p.u)), .012)
    s.add('head', ellipsoid(p(.0300, .054, -.040), (.0170, .034, .031), ((1, 0, 0), p.f, p.u)), .014)
    s.add('head', path([p(.0290, .066, -.036), p(.0260, .118, -.0375), p(.0235, MOUTH + .001, -.0395)], (.0190, .0145, .0085)), .016)
    s.add('jaw', path([jaw(.0280, .072, -.0520), jaw(.0230, .122, -.0490), jaw(.0205, MOUTH + .001, -.0445)], (.0180, .0132, .0076)), .018)
    s.add('head', path([p(0, .034, -.042), p(0, .100, -.040), p(0, .150, -.038)], (.028, .023, .018)), .026)
    s.add('jaw', loft_jaw(jaw), .012)
    s.add('jaw', capsule(jaw(0, .200, -.0545), jaw(0, .216, -.0500), .0125, .0100), .010)
    s.cut(GAP, .0026)
    for pts, r, part in (
            ([p(.0235, MOUTH + .003, -.0385), p(.0240, .194, -.0412), p(.0200, .220, -.0430), p(0, .2350, -.0430)], (.0040, .0058, .0070, .0070), 'head'),
            ([jaw(.0205, MOUTH + .004, -.0425), jaw(.0190, .194, -.0425), jaw(.0125, .216, -.0420), jaw(0, .2240, -.0415)], (.0040, .0048, .0054, .0056), 'jaw')):
        s.add(part, path(pts, r), .006)
    s.add('head', path([p(.0165, .238, -.0230), p(.0235, .228, -.0100), p(.0220, .206, -.0010)], (.0058, .0066, .0046)), .010)
    s.cut(path([p(.0120, .2480, -.0235), p(.0215, .2410, -.0150), p(.0275, .2260, -.0040)], (.0036, .0058, .0034)), .0036)
    s.cut(path([p(0, .250, -.0230), p(0, .244, -.0420)], (.0017, .0022)), .006)
    EYE.sculpt(s)
    EAR.sculpt(s)


def loft_jaw(jaw):
    rows = [((.0330, .026, -.0420), .0135), ((.0325, .044, -.0630), .0122), ((.0260, .086, -.0680), .0112), ((.0185, .140, -.0625), .0104),
            ((.0125, .188, -.0560), .0100), ((.0050, .214, -.0510), .0088)]
    side = path([jaw(*q) for q, _ in rows], [r for _, r in rows], None)
    floor = path([jaw(0, .082, -.0600), jaw(0, .140, -.0575), jaw(0, .194, -.0535), jaw(0, .214, -.0505)], (.0155, .0150, .0125, .0100))
    return Shape(lambda q: blend(side.f(q), floor.f(q), .02), np.minimum(side.lo, floor.lo), np.maximum(side.hi, floor.hi))


def sheets(volume):
    return EAR.sheets(volume)


def slack(x, y, z):
    face = smoothstep(.690, .760, z) * smoothstep(.88, .95, y)
    tail = smoothstep(-.59, -.64, z)
    ear = smoothstep(1.095, 1.120, y) * smoothstep(.030, .055, x) * smoothstep(.55, .62, z)
    return smoothstep(.46, .66, y) * (1 - face) * (1 - .85 * tail) * (1 - ear)


def sculpt():
    s = Sculpt()
    body(s)
    front(s, 'front', FRONT, .76)
    hind(s, 'rear', REAR, .82)
    for part, limb in (('front', FRONT), ('rear', REAR)):
        hoof(s, part, limb, .82, .85)
    head(s)
    return s


def axes(fine=1.0):
    across = table((0, .0022), (.24, .0022))
    rise = table((0, .0014), (.07, .0015), (.18, .0023), (.50, .0030), (.62, .0042), (.86, .0036), (.90, .0016), (1.27, .0016))
    ahead = table((-.74, .0026), (-.59, .0022), (-.39, .0021), (-.34, .0040), (.30, .0040), (.35, .0021), (.47, .0021), (.52, .0034), (.62, .0030), (.70, .0016), (1.02, .0015))
    return axis(0, .25, lambda v: across(v) * fine), axis(-.012, 1.27, lambda v: rise(v) * fine), axis(-.73, 1.02, lambda v: ahead(v) * fine)


def layout():
    eye = EYE.c
    across = table((0, .0018), (.026, .0016), (.036, .0015), (.070, .0015), (.080, .0026), (.25, .0034))
    rise = table((0, .0024), (.07, .0026), (.17, .0040), (.34, .0036), (.42, .0032), (.52, .0036), (.62, .0066), (.80, .0068), (.855, .0018), (.955, .0017), (1.00, .0030),
                 (eye[1] - .042, .0021), (eye[1] - .029, .0011), (eye[1] + .029, .0011), (eye[1] + .042, .0021), (1.27, .0040))
    ahead = table((-.74, .0028), (-.63, .0030), (-.55, .0030), (-.39, .0032), (-.33, .0066), (.28, .0066), (.35, .0032), (.46, .0032), (.52, .0054), (.68, .0046),
                  (eye[2] - .042, .0021), (eye[2] - .029, .0011), (eye[2] + .029, .0011), (eye[2] + .042, .0021), (.88, .0020), (.915, .0013), (1.02, .0013))
    return axis(0, .25, across), axis(-.012, 1.27, rise), axis(-.73, 1.02, ahead)


THIN = ('ear',)
FACES = 23600
SEED = 8
LEVELS = (.30, .083, .021)
STRAND = (.62, .60, .55)
TEXELS = dict(head=2.0, jaw=2.0, ear=1.3, earroot=1.5, front=1.15, rear=1.05, neck=1.0, trunk=.85, tail=1.1)


def hinges():
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    return skeleton(SPINE, NECK, TAIL, (0, .93, -.06), (0, .76, -.04), (0, .945, .390), (0, .945, -.555), SKULL, (0, .125, -.054),
                    (0, .190, -.016), (0, .180, -.014), JAW, EYE, EAR, (('front', FRONT, 'spine5'), ('rear', REAR, 'pelvis')))


def reach(points, part):
    y = points[:, 1]
    limb = np.interp(y, (.045, .09, .14, .30, .40, .52, .66, .86), (.004, .009, .012, .012, .020, .024, .050, .056))
    out = {'trunk': .070, 'neck': .048, 'tail': .030, 'head': .008, 'jaw': .008, 'ear': .016, 'earroot': .014}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    weight('belly', .75 * smoothstep(.84, .69, y) * bump(z, -.02, .20) * (part == 'trunk'))
    weight('muzzle', smoothstep(.172, .226, h) * smoothstep(-.085, -.034, u) * (part == 'head'))
    EYE.weigh(points, weight)


def veins():
    p = SKULL
    return [([p(.030, .160, -.022), p(.038, .120, -.030), p(.044, .090, -.052)], .0011, .0026),
            ([(.060, .800, .520), (.130, .690, .440), (.140, .570, .390), (.120, .440, .390)], .0016, .0042),
            ([(.200, .700, -.190), (.180, .600, -.320), (.150, .500, -.490)], .0016, .0044)]


def gland(points):
    """The slit before the eye, 1 along its middle."""
    q = np.column_stack([np.abs(points[:, 0]), points[:, 1:]]) - SKULL(.0445, .126, -.0045)
    f, u = q @ SKULL.f, q @ SKULL.u
    return np.exp(-((f * .86 - u * .5) / .0170) ** 2 - ((u * .86 + f * .5) / .0052) ** 2)


def relief(points, part, noise):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    lump = noise(points, 26) * .0010 * part('trunk', 'neck', 'front', 'rear')
    fold = noise(points * vec(1, .35, 1), 60) * .0006
    pit = np.maximum(bump(z, .24, .09) * bump(y, .70, .09), bump(z, -.16, .08) * bump(y, .73, .09))
    crease = np.sin(2 * np.pi * (.8 * y + .6 * z + .014 * noise(points, 11)) / .022) * (.6 + .8 * noise(points, 22))
    lump += (fold + .0006 * pit * crease) * (y > .45) * (1 - part('ear', 'earroot'))
    r = EYE.distance(points)
    lump += .00045 * bump(r, 1.42, .17) * np.sin(r * 34 + 3 * noise(points, 70))
    lip = smoothstep(.160, .180, h) * bump(u, -.041, .016)
    lump += .0005 * lip * np.sin(2 * np.pi * (h + .003 * noise(points, 90)) / .0056)
    lump += .0010 * smoothstep(.205, .230, h) * noise(points, 110) * part('head')
    lump -= .0022 * smoothstep(.45, .95, gland(points)) * part('head')
    claw = smoothstep(.044, .037, y)
    return lump * (1 - claw) + claw * (.00016 * np.sin(2 * np.pi * y / .0065 + noise(points, 40)) + .0004 * noise(points * vec(1, .15, 1), 150))


def paint(points, normals, part, noise, cavity):
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 7), noise(points, 32)
    flank, back, buff = rgb(.118, .060, .032), rgb(.030, .022, .018), rgb(.27, .185, .115)
    dark, rust, white = rgb(.018, .015, .014), rgb(.215, .088, .036), rgb(.80, .77, .70)
    skin, horn_ = rgb(.052, .042, .042), rgb(.040, .033, .028)
    trunk, leg = part('trunk', 'neck', 'front', 'rear', 'tail'), part('front', 'rear')
    c = np.tile(flank, (len(points), 1))
    # As dark as leaf litter from above. The line of the back is almost black.
    top = smoothstep(-.10, .85, normals[:, 1] + .16 * fine + .05 * broad)
    c = mix(c, back, .92 * top * trunk * smoothstep(.70, .95, y - .25 * np.maximum(z - .35, 0)))
    c = mix(c, back, .80 * trunk * bump(x + .008 * fine, 0, .055) * smoothstep(.2, .6, normals[:, 1]))
    under = smoothstep(.10, -.60, normals[:, 1] + .10 * fine)
    c = mix(c, buff, .75 * under * part('trunk', 'neck') * smoothstep(.98, .80, y))
    c = mix(c, buff, .55 * part('neck') * bump(x, 0, .055) * smoothstep(.0, -.4, normals[:, 1]))
    # Dark stockings, a little warmer behind the knee.
    c = mix(c, rgb(.060, .034, .022), .85 * leg * smoothstep(.62, .40, y + .04 * fine))
    c = mix(c, dark, .80 * leg * smoothstep(.36, .18, y + .02 * fine))
    # The flag: white only where the tail faces the body, and between the haunches no wider than the tail covers.
    behind = smoothstep(.85, .55, normals[:, 2] + .06 * fine)
    seat = smoothstep(.030, .012, np.abs(x) + .010 * fine) * smoothstep(-.485, -.540, z) * smoothstep(.70, .76, y) * smoothstep(.995, .965, y)
    c = mix(c, white, np.clip(.96 * part('trunk', 'rear') * seat, 0, 1))
    c = mix(c, white, part('tail') * (1 - behind) * smoothstep(.97, .94, y))
    c = mix(c, dark, .90 * part('tail') * behind)
    # Face: a rusty brow and crown, a dark blade down the nose, a pale stroke over the eye.
    face = part('head', 'jaw', 'earroot')
    c = mix(c, rust, .85 * face * smoothstep(.000, .035, u + .006 * fine) * smoothstep(.12, .05, h))
    c = mix(c, dark, .85 * face * smoothstep(.021, .012, m + .003 * fine) * smoothstep(.055, .090, h) * smoothstep(-.012, .004, u))
    d = EYE.distance(points)
    c = mix(c, buff * 1.25, .80 * face * bump(d, 1.95, .24) * smoothstep(.1, .9, (u - EYE.at[2]) / EYE.r))
    c = mix(c, buff, .75 * face * smoothstep(-.030, -.046, u + .004 * fine) * smoothstep(.215, .170, h))
    outward = (np.column_stack([np.abs(x), y, z]) - EYE.c) @ EYE.out / EYE.r
    rim = face * smoothstep(1.52, 1.34, d + .06 * fine) * smoothstep(-.05, .25, outward)
    leather = face * smoothstep(.212, .228, h + .006 * fine + .012 * bump(u, .000, .012))
    lips = face * smoothstep(.160, .180, h) * bump(u, -.0415, .0095)
    # The gland leaves a dark, wet streak.
    slit = gland(points)
    wet = part('head') * smoothstep(.25, .62, slit + .05 * fine)
    bare = np.maximum(np.maximum(rim, leather), np.maximum(lips, wet))
    c = mix(c, skin * (1 + .25 * fine)[:, None], bare)
    c = mix(c, rgb(.008, .006, .006), wet * smoothstep(.55, .85, slit))
    t, n = EAR.lining(points, normals)
    ear = part('ear')
    inner = ear * smoothstep(.05, .35, n) * smoothstep(.06, .22, t)
    c = mix(c, back, .8 * ear * (1 - inner))
    c = mix(c, rgb(.26, .150, .110), .85 * inner)
    c = mix(c, buff, .6 * inner * bump(t, .30, .16))
    bare = np.maximum(bare, .8 * inner)
    lining = face * smoothstep(.0036, .0012, GAP.f(points.T)) * smoothstep(.0215, .0165, m)
    c = mix(c, rgb(.19, .070, .065) * (.25 + .75 * smoothstep(MOUTH, .22, h))[:, None], lining)
    bare = np.maximum(bare, lining)
    claw = leg * smoothstep(.0445, .0400, y)
    c = mix(c, horn_ * (1 + .35 * noise(points * vec(1, .15, 1), 120))[:, None], claw)
    code = np.where(claw > .5, .5, 1 - .25 * bare)
    c *= (1 - .55 * cavity * (1 - .4 * claw))[:, None]
    c *= (1 + .12 * fine + .10 * broad)[:, None]
    return np.clip(c, .004, .85), code


def flag(names, level, volume, skin):
    """Long white hair along the middle of the under side of the tail, and short dark hair that hides it at rest.

    The dark hair reaches round both sides and leans forward there, or the white shows as a stripe from the side.

    Many slender hanks end close beside their neighbours, so the raised tail has the outline of a plume."""
    rng, line = np.random.default_rng(11), np.array(TAIL)
    way = np.gradient(line, axis=0)
    tail = [i for i, name in enumerate(names) if name.startswith('tail')]
    for pale, count, turn, wide in ((1, (260, 100, 36)[level], .60, (.0046, .0066)), (0, (190, 80, 30)[level], 2.4, (.0065, .0100))):
        s = .08 + .90 * (np.arange(count) + rng.uniform(size=count)) / count
        a = np.pi * (1 - pale) + rng.uniform(-turn, turn, count)
        along = lambda rows: np.column_stack([np.interp(s * 5, np.arange(6), c) for c in rows.T])
        roots = (along(line) + np.column_stack([np.sin(a) * .022, np.zeros(count) - .004, np.cos(a) * .020])).astype(np.float32)
        for _ in range(12):
            roots = volume.settle(roots, 1)
        lie = along(way)
        lie /= np.linalg.norm(lie, axis=1, keepdims=True)
        if not pale:
            lie[:, 2] += .40 * np.abs(np.sin(a))  # Over the edge of the white
        bone, weight = skin(roots)
        # Hair bound to the rump as well would stay behind when the tail goes up.
        weight = weight * np.isin(bone, tail)
        weight = (weight / np.maximum(weight.sum(1, keepdims=True), 1e-6)).astype(np.float32)
        # Short at the root, longest past the middle, drawn in at the tip.
        size = np.interp(s, (.08, .25, .60, .85, 1), (.050, .072, .096, .086, .062)) if pale else np.full(count, .062)
        size = size * rng.uniform(.90, 1.08, count) if pale else size * rng.uniform(.75, 1.25, count)
        hair = locks(bone, weight, roots, volume.normal(roots), lie, size, rng.uniform(*wide, count) * (1, 1.6, 2.6)[level],
                     (3, 2, 1)[level], 6, lift=.10 if pale else .30, hang=.10 + .15 * pale, pale=pale)
        if pale:
            hair['t'][:, :3] *= .85  # Close to the tail at rest. Alarm fluffs it without standing it on end
        else:
            hair['x'][:, 3] = .012  # Short hair is drawn dark by the shader
        yield hair


def extras(names, level, volume, skin):
    out = list(EYE.globes(names, level))
    p, rng = SKULL, np.random.default_rng(3)
    for side in (-1, 1):  # Short, straight and ringed at the base
        at = lambda x, h, u: tuple(p(side * x, h, u))
        out.append(horn([at(.0185, .020, .036), at(.0205, .004, .066), at(.0215, -.018, .102), at(.0215, -.040, .134)], (.0105, .0092, .0062, .0014),
                        names.index('head'), level, .85, 9, sides=14, fine=4))
    if level == 3:
        return out
    out += flag(names, level, volume, skin)
    # A tuft between the horns.
    for hair in hackles(names, volume, skin, [tuple(p(0, h, .055)[1:]) for h in (.052, .030, .006, -.018)], (.034, .046, .044, .030), (110, 40, 14)[level],
                        (.0016, .0026, .0046)[level], 8, lay=.80, lift=.55, scatter=.0110, segments=(3, 2, 1)[level]):
        hair['x'][:, 3] = .012
        out.append(hair)
    if level > 1:
        return out
    out.append(JAW.tongue(names, level, .118, .104, width=.0098, depth=-.0405, thick=.0038))
    if level == 0:
        out += EYE.lashes(names, rng)
    return out
