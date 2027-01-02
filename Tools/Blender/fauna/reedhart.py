"""Reedhart: a wary grazer of flooded sedge on a humid world at a fifth of a gee.

Why it looks like this:
- Weight is a fifth of what it would be on Earth but inertia is unchanged, so
  feet slip before legs break. Six narrow limbs with splayed hooves and working
  dewclaws give grip in mud. The cannons are long and thin.
- Air this wet stops sweat from drying. Heat leaves through thin ears, the bare
  throat and an arched nose full of folded membrane.
- It lives among banded reeds. Bars on the flank and a mane of coarse hair
  break up the back line while the head is down.
- Eyes sit wide on the skull with a level bar pupil, to watch the horizon while
  the mouth works at the roots.
"""
import numpy as np

from anatomy import (Ear, Eye, Jaw, arm, hock, hoof, lerp, locks, mix, region, rgb, shift, skeleton,  # noqa: F401 build.py asks for region
                     table, thigh)
from sculpt import (Frame, Sculpt, Shape, axis, blend, bump, capsule, ellipsoid, loft, path, smoothstep,
                    vec)

NAME = 'Reedhart'

# Skeleton in metres, right side. Everything else hangs from these points.
FRONT = dict(crest=(.070, 1.235, .455), shoulder=(.158, .985, .640), elbow=(.150, .800, .490),
             carpus=(.146, .440, .585), fetlock=(.146, .142, .568), coronet=(.147, .066, .612), toe=(.147, .0, .640))
MIDDLE = dict(crest=(.150, 1.120, -.030), shoulder=(.232, .915, .115), elbow=(.232, .745, -.020),
              carpus=(.236, .418, .055), fetlock=(.236, .138, .038), coronet=(.236, .064, .078), toe=(.236, .0, .105))
REAR = dict(crest=(.090, 1.120, -.540), shoulder=(.112, 1.030, -.640), elbow=(.172, .800, -.462),
            carpus=(.160, .512, -.800), fetlock=(.160, .152, -.738), coronet=(.160, .068, -.690), toe=(.160, .0, -.660))
LIMBS = (FRONT, MIDDLE, REAR)

CRANE = np.array((0, .070, .072))  # Neck added so the lips reach a root past the fore hooves


def crane(points):
    """Slide points up the neck, the more the nearer they are to the poll."""
    p = np.asarray(points, float)
    t = np.clip(((p[..., 1] - 1.11) * .69 + (p[..., 2] - .56) * .72) / .533, 0, 1)
    return p + t[..., None] * CRANE


SKULL = Frame(np.array((0, 1.488, .985)) + CRANE, -31)  # Braincase centre, looking down the face
EYE = Eye(SKULL, (.0440, .083, .015), .0275)  # Right, forward and up in the skull frame
MOUTH = .272  # Corner of the lips along the skull axis
JAW = Jaw(SKULL, (.045, .022, -.040), 5, MOUTH, (0, .36, -.10))
GAP = JAW.mouth(.420, -.0545, -.0610, -.0475)
EAR = Ear(SKULL(.047, -.026, .034), (.60, .70, -.39), (.45, .02, .89), .245)

SPINE = [(0, 1.095, -.520), (0, 1.110, -.380), (0, 1.115, -.220), (0, 1.115, -.040), (0, 1.125, .150), (0, 1.130, .330)]
NECK = crane([(0, 1.110, .560), (0, 1.190, .690), (0, 1.300, .800), (0, 1.412, .895), (0, 1.478, .945)])
TAIL = [(0, 1.095, -.850), (0, 1.045, -.925), (0, .955, -.975), (0, .850, -1.000), (0, .745, -1.012), (0, .650, -1.015)]


def body(s):
    # Rib cage and gut. Deep forward for the lungs, tucked at the flank.
    s.add('trunk', loft([
        (-.880, 1.010, .030, .045, .060, 2.0), (-.800, 1.015, .098, .110, .120, 2.1), (-.680, 1.010, .150, .150, .150, 2.2),
        (-.520, 1.005, .158, .165, .160, 2.2), (-.360, .990, .160, .172, .178, 2.2), (-.200, .970, .188, .188, .212, 2.2),
        (-.020, .955, .216, .205, .240, 2.2), (.160, .955, .212, .212, .252, 2.2), (.320, .970, .178, .215, .262, 2.15),
        (.460, 1.000, .136, .200, .265, 2.1), (.570, 1.010, .098, .160, .235, 2.0), (.660, .990, .050, .090, .140, 2.0)]))
    # Spinous processes under the withers and the sacrum.
    s.add('trunk', path([(0, 1.165, -.62), (0, 1.172, -.36), (0, 1.160, -.10), (0, 1.185, .14), (0, 1.232, .36),
                         (0, 1.225, .50), (0, 1.190, .60)], (.020, .017, .015, .017, .022, .024, .02)), .07)
    s.add('trunk', capsule((.045, 1.125, -.50), (.055, 1.130, .22), .040, .036, .008), .05)  # Longissimus
    s.add('trunk', path([(0, .745, .60), (0, .712, .46), (0, .722, .30), (0, .752, .10)], (.035, .040, .034, .024)), .11)  # Keel, lost in the belly
    # Last ribs, costal arch and the fold of the flank.
    s.add('trunk', path([(.150, 1.090, -.235), (.196, .960, -.205), (.170, .830, -.080), (.090, .745, .080)],
                        (.016, .017, .016, .014)), .045)
    s.add('trunk', path([(.120, 1.110, -.400), (.150, 1.02, -.385), (.165, .880, -.400)], (.016, .013, .018)), .06)
    s.cut(ellipsoid((.215, 1.055, -.315), (.050, .070, .062)), .05)
    # Neck: vertebrae low in the mass, windpipe in front, cords either side.
    s.add('neck', path(crane([(0, 1.115, .50), (0, 1.170, .645), (0, 1.285, .765), (0, 1.410, .865), (0, 1.478, .935)]),
                       (.096, .083, .068, .060, .060), (1, 0, 0), .82), .05)
    s.add('neck', path(crane([(0, .905, .660), (0, 1.050, .750), (0, 1.200, .838), (0, 1.335, .915), (0, 1.392, .975)]),
                       (.050, .050, .045, .040, .032)), .07)
    s.add('neck', path(crane([(0, 1.215, .50), (0, 1.298, .640), (0, 1.420, .755), (0, 1.512, .855), (0, 1.553, .935)]),
                       (.026, .022, .019, .018, .020)), .055)
    s.add('neck', path(crane([(.028, 1.470, .900), (.058, 1.330, .775), (.088, 1.190, .640), (.092, 1.165, .520)]),
                       (.026, .034, .046, .040)), .04)  # Splenius and trapezius
    s.add('neck', path(crane([(.018, 1.440, .925), (.034, 1.300, .820), (.052, 1.140, .705), (.060, 1.040, .620)]),
                       (.040, .046, .062, .080)), .06)  # Deep cervical mass
    s.add('neck', path(crane([(.040, 1.392, .945), (.050, 1.250, .858), (.066, 1.095, .757), (.120, .975, .672)]),
                       (.017, .023, .030, .040)), .028)  # Brachiocephalic
    s.add('neck', path(crane([(.030, 1.352, .955), (.032, 1.180, .872), (.030, .985, .765), (.022, .870, .690)]),
                       (.012, .016, .020, .022)), .02)  # Sternocephalic, below the jugular groove
    # Bare gular pleats hang between the jaw and the breast.
    s.add('neck', path(crane([(0, 1.300, .952), (0, 1.150, .872), (0, 1.000, .790)]), (.010, .017, .013), (1, 0, 0), .55), .035)
    s.add('trunk', ellipsoid((.055, .865, .610), (.060, .085, .055)), .08)  # Breast
    # Sheets of muscle that sling the two forward girdles from the ribs.
    s.add('trunk', ellipsoid((.105, 1.050, .470), (.070, .170, .150)), .09)
    s.add('trunk', ellipsoid((.155, .960, .020), (.070, .160, .150)), .09)
    s.add('trunk', ellipsoid((.075, .990, -.700), (.085, .130, .130)), .07)
    # Tail root and the muscled tail that steers a turn.
    s.add('tail', path([(0, 1.115, -.76)] + TAIL, (.052, .043, .034, .028, .025, .024, .010), (1, 0, 0), .9), .05)


def knee(s, part, limb, size):
    """Two rows of flat bones between a flared forearm and the head of the cannon.

    Long and square in front, so the leg thickens into the joint instead of holding a ball."""
    e, c, f = (limb[n] for n in ('elbow', 'carpus', 'fetlock'))
    q = lambda r: r * size
    s.add(part, capsule(shift(lerp(e, c, .70), 0, 0, .001), shift(c, 0, .024, .002), q(.0180), q(.0212)), .030)  # Flare of the radius
    s.add(part, capsule(shift(c, 0, .024, .001), shift(c, 0, -.022, 0), q(.0215), q(.0198), 0, (0, 0, 1), .90), .020)
    for side in (-1, 1):
        s.add(part, capsule(shift(c, side * q(.0125), .030, .004), shift(c, side * q(.0110), -.026, .003), q(.0100), q(.0088)), .012)  # Edges of the box
    # The accessory bone is a lever. One muscle comes down to it, one band leaves it for the cannon.
    lever = shift(c, .002, .016, q(-.0255))
    s.add(part, path([shift(lerp(e, c, .62), .002, 0, q(-.020)), shift(c, .002, .052, q(-.0225)), lever], (q(.0100), q(.0078), q(.0080))), .010)
    s.add(part, path([lever, shift(c, .002, -.022, q(-.0225)), shift(lerp(c, f, .26), 0, 0, q(-.0195))], (q(.0080), q(.0078), q(.0080))), .008)
    s.add(part, path([shift(lerp(e, c, .66), .004, 0, q(.016)), shift(c, .003, .012, q(.0168)), shift(lerp(c, f, .30), .002, 0, q(.0135))],
                     (q(.0062), q(.0052), q(.0044))), .006)  # Extensor tendon


def shank(s, part, limb, size):
    """Cannon bone, the cords behind it and a fetlock no wider than its sesamoids."""
    c, f = limb['carpus'], limb['fetlock']
    q = lambda r: r * size
    s.add(part, capsule(c, f, q(.0172), q(.0152), -.0012, (1, 0, 0), .92), .022)
    s.add(part, path([shift(lerp(c, f, .06), 0, 0, q(-.0185)), shift(lerp(c, f, .55), 0, 0, q(-.0200)), shift(f, 0, .026, q(-.0195)), shift(f, 0, -.012, q(-.0200))],
                     (q(.0084), q(.0076), q(.0088), q(.0090))), .0055)  # Flexor tendons
    for side in (-1, 1):
        s.add(part, path([shift(lerp(c, f, .12), side * q(.0085), 0, q(-.010)), shift(lerp(c, f, .68), side * q(.0095), 0, q(-.011)),
                          shift(f, side * q(.0125), .004, q(-.012)), shift(f, side * q(.0090), -.030, q(.010))],
                         (q(.0058), q(.0052), q(.0068), q(.0044))), .006)  # Suspensory, round the sesamoids to the front
    s.add(part, capsule(shift(f, 0, .020, .001), shift(f, 0, -.012, .003), q(.0178), q(.0192)), .024)
    s.add(part, path([shift(lerp(c, f, .30), .002, 0, q(.0135)), shift(f, .001, .006, q(.0165)), shift(f, 0, -.034, q(.021))],
                     (q(.0044), q(.0046), q(.0050))), .006)  # Extensor tendon


def head(s):
    p, jaw = SKULL, JAW
    s.add('head', ellipsoid(p(0, .000, .000), (.056, .056, .072), ((1, 0, 0), p.u, p.f)), .03)
    # The face is a vault over the nasal chamber that rolls down to the lip.
    s.add('head', loft([
        (-.030, .000, .046, .044, .040, 2.0), (.040, .000, .056, .050, .052, 2.1), (.100, -.006, .052, .054, .056, 2.2),
        (.165, -.004, .0425, .060, .050, 2.3), (.230, -.002, .0370, .062, .044, 2.3), (.290, -.007, .0355, .057, .038, 2.3),
        (.335, -.014, .0375, .051, .036, 2.4), (.375, -.024, .0385, .043, .032, 2.5), (.402, -.032, .0330, .030, .025, 2.3),
        (.412, -.034, .0240, .018, .016, 2.1)], p), .03)
    s.add('head', path([p(0, .10, .050), p(0, .18, .057), p(0, .27, .054), p(0, .345, .034)], (.008, .010, .011, .010)), .03)
    s.add('head', capsule(p(.030, -.030, .010), p(.012, -.058, .020), .024, .020), .03)  # Nuchal crest
    s.add('head', ellipsoid(p(0, .078, .030), (.057, .064, .023), ((1, 0, 0), p.f, p.u)), .028)  # Frontal plate
    # Orbit: a bony ring that stands clear of the skull, hollow above and behind.
    s.add('head', path([p(.0480, .040, .032), p(.0545, .066, .0415), p(.0540, .098, .0395), p(.0420, .130, .026)],
                       (.0085, .0085, .0080, .0060)), .022)
    s.add('head', path([p(.052, .046, -.004), p(.0585, .066, -.012), p(.0570, .100, -.012), p(.0435, .132, -.004)],
                       (.0090, .0082, .0075, .0060)), .020)
    s.add('head', path([p(.055, .012, -.022), p(.064, .050, -.020), p(.057, .110, -.022), p(.042, .190, -.024), p(.036, .240, -.024)],
                       (.0085, .0090, .0085, .0065, .0045)), .014)  # Zygomatic arch and facial crest
    s.cut(ellipsoid(p(.062, .030, .026), (.013, .020, .016)), .018)  # Temple
    s.cut(ellipsoid(p(.055, .165, .010), (.012, .040, .017), ((1, 0, 0), p.f, p.u)), .02)  # Hollow before the eye
    s.add('head', ellipsoid(p(.0370, .066, -.052), (.0205, .044, .040), ((1, 0, 0), p.f, p.u)), .016)  # Masseter
    s.add('head', path([p(.036, .075, -.046), p(.0335, .150, -.047), p(.0320, .215, -.047), p(.0310, MOUTH + .002, -.049)],
                       (.026, .0205, .0165, .0110)), .02)  # Cheek
    s.add('jaw', path([jaw(.036, .085, -.066), jaw(.0310, .150, -.064), jaw(.0275, .215, -.060), jaw(.0265, MOUTH + .002, -.056)],
                      (.026, .0200, .0165, .0100)), .024)
    s.add('head', path([p(0, .040, -.052), p(0, .130, -.050), p(0, .235, -.048)], (.034, .030, .022)), .03)
    # Lower jaw, authored open. The slot between the lips keeps topology apart.
    s.add('jaw', loft_jaw(jaw), .014)
    s.add('jaw', capsule(jaw(0, .345, -.070), jaw(0, .372, -.064), .0165, .0130), .012)  # Chin
    s.add('head', path([p(.0235, .245, -.036), p(.0250, .310, -.038), p(.0230, .365, -.044)], (.0150, .0150, .0140)), .012)  # Gum line
    s.cut(GAP, .003)
    for pts, r, part in (
            ([p(.0305, MOUTH + .004, -.0465), p(.0330, .315, -.049), p(.0330, .352, -.053), p(.0245, .388, -.057), p(0, .4015, -.0575)],
             (.0050, .0075, .0092, .0098, .0100), 'head'),
            ([jaw(.0265, MOUTH + .006, -.0525), jaw(.0255, .315, -.0545), jaw(.0225, .350, -.0560), jaw(.0150, .377, -.0560), jaw(0, .3860, -.0555)],
             (.0050, .0058, .0066, .0070, .0072), 'jaw')):
        s.add(part, path(pts, r), .007)  # Lips
    # Slit nostrils that can close in rain, each under a flared wing.
    s.add('head', path([p(.0255, .398, -.030), p(.0365, .385, -.010), p(.0365, .356, .006), p(.030, .330, .010)],
                       (.0080, .0092, .0085, .0060)), .012)
    s.cut(path([p(.0190, .413, -.030), p(.0325, .405, -.018), p(.0415, .384, -.0015), p(.0405, .356, .0045)],
               (.0036, .0056, .0056, .0030)), .004)
    s.cut(path([p(.0325, .405, -.018), p(.020, .370, -.020)], (.0050, .0040)), .003)
    s.cut(path([p(0, .420, -.030), p(0, .412, -.055)], (.0022, .0030)), .008)  # Philtrum
    EYE.sculpt(s)
    EAR.sculpt(s)


def loft_jaw(jaw):
    rows = [((.043, .030, -.050), .0165), ((.0430, .048, -.082), .0150), ((.0360, .100, -.0915), .0140), ((.0270, .190, -.0830), .0135),
            ((.0200, .270, -.0750), .0140), ((.0130, .335, -.0690), .0140), ((.006, .368, -.0650), .0125)]
    side = path([jaw(*q) for q, _ in rows], [r for _, r in rows], None)
    floor = path([jaw(0, .110, -.082), jaw(0, .200, -.076), jaw(0, .300, -.070), jaw(0, .360, -.0655)], (.020, .020, .0170, .0130))
    return Shape(lambda q: blend(side.f(q), floor.f(q), .02), np.minimum(side.lo, floor.lo), np.maximum(side.hi, floor.hi))


def sheets(volume):
    return EAR.sheets(volume)


def slack(x, y, z):
    """Loose over muscle, bound to bone below the forearm and on the face."""
    face = smoothstep(.915, 1.025, z) * smoothstep(1.27, 1.37, y + .4 * (z - 1.02))
    tail = smoothstep(-.88, -.94, z)
    ear = smoothstep(1.575, 1.605, y) * smoothstep(.030, .055, x)
    return smoothstep(.58, .80, y) * (1 - face) * (1 - .8 * tail) * (1 - ear)


def sculpt():
    s = Sculpt()
    body(s)
    for part, limb, size in (('front', FRONT, 1.0), ('middle', MIDDLE, .84)):
        arm(s, part, limb, size)
        knee(s, part, limb, size)
        shank(s, part, limb, size)
    thigh(s, 'rear', REAR, 1.0)
    hock(s, 'rear', REAR, 1.0)
    shank(s, 'rear', REAR, 1.06)
    for part, limb in (('front', FRONT), ('middle', MIDDLE), ('rear', REAR)):
        hoof(s, part, limb)
    head(s)
    return s


def axes(fine=1.0):
    """Sampling for the sculpt. Finest over the face, the lids and the hooves."""
    across = table((0, .0024), (.30, .0024))
    rise = table((0, .0015), (.08, .0016), (.20, .0026), (.60, .0032), (.75, .0045), (1.12, .0045), (1.29, .0017), (1.86, .0017))
    ahead = table((-1.06, .0036), (-.82, .0030), (-.76, .0022), (-.60, .0022), (-.56, .0042), (.02, .0042), (.05, .0024),
                  (.15, .0024), (.19, .0045), (.55, .0045), (.58, .0024), (.68, .0024), (.72, .0040), (.90, .0030), (.99, .0016), (1.48, .0016))
    return (axis(0, .37, lambda v: across(v) * fine), axis(-.012, 1.86, lambda v: rise(v) * fine),
            axis(-1.06, 1.48, lambda v: ahead(v) * fine))


def layout():
    """Edge flow for the game mesh. A cell here is a quarter of a polygon edge."""
    eye = EYE.c
    across = table((0, .0027), (.06, .0025), (.10, .0028), (.25, .0030), (.37, .0034))
    rise = table((0, .0026), (.08, .0028), (.20, .0044), (.40, .0042), (.52, .0042), (.62, .0062), (.72, .0076), (1.20, .0076), (1.33, .0032),
                 (eye[1] - .038, .0022), (eye[1] - .026, .0010), (eye[1] + .026, .0010), (eye[1] + .038, .0022), (1.86, .0040))
    ahead = table((-1.06, .0030), (-.88, .0030), (-.82, .0036), (-.70, .0032), (-.63, .0032), (-.54, .0070), (-.04, .0070), (.02, .0032),
                  (.10, .0032), (.17, .0074), (.47, .0074), (.55, .0032), (.66, .0032), (.74, .0056), (.92, .0056), (1.01, .0036),
                  (eye[2] - .038, .0022), (eye[2] - .028, .0011), (eye[2] + .028, .0011), (eye[2] + .040, .0022), (1.31, .0025), (1.35, .0019), (1.48, .0019))
    return axis(0, .37, across), axis(-.012, 1.86, rise), axis(-1.06, 1.48, ahead)


THIN = ('ear',)  # Meshed by sheets() instead of the remesher
FACES = 26500  # Quads in the nearest level
SEED = 24  # The remesher varies. None searches for a good one, which takes minutes
LEVELS = (.30, .085, .024)  # Share of triangles kept further away
STRAND = (.045, .033, .024)  # Colour of the mane in a sketch
TEXELS = dict(head=1.9, jaw=1.9, ear=1.3, earroot=1.5, front=1.15, middle=1.15, rear=1.05, neck=1.0, trunk=.85, tail=.9)


def hinges():
    """Axes that are not simply the animal's right, and turns that undo the pose
    the mouth was sculpted in. A positive turn closes a lid or opens the jaw."""
    return dict(jaw=((1, 0, 0), -JAW.gape), **EYE.hinges(), **EAR.hinges())


def bones():
    return skeleton(SPINE, NECK, TAIL, (0, 1.02, -.04), (0, .86, -.12), (0, 1.09, .54), (0, 1.06, -.80), SKULL, (0, .200, -.075),
                    (0, .330, -.020), (0, .30, -.02), JAW, EYE, EAR,
                    (('front', FRONT, 'spine5'), ('middle', MIDDLE, 'spine3'), ('rear', REAR, 'pelvis')))


def reach(points, part):
    """How far the skin over a joint shares its bend, in metres."""
    y = points[:, 1]
    limb = np.interp(y, (.05, .10, .16, .38, .46, .62, .80, 1.0), (.004, .010, .014, .014, .022, .026, .055, .060))
    out = {'trunk': .075, 'neck': .055, 'tail': .035, 'head': .008, 'jaw': .008, 'ear': .016, 'earroot': .014}
    return np.select([part == n for n in out], list(out.values()), limb)


def special(points, part, weight):
    """Soft tissue and features that no bone segment describes."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    # Belly wall and the slack skin of the flank.
    gut = .75 * smoothstep(.93, .76, y) * bump(z, -.10, .24) * (part == 'trunk')
    weight('belly', gut)
    # Lips and nostril wings. The upper lip gathers stems.
    snout = smoothstep(.285, .385, h) * smoothstep(-.115, -.045, u) * (part == 'head')
    weight('muzzle', snout)
    EYE.weigh(points, weight)


def veins():
    """Rough courses for the vessels that stand up under a thin coat."""
    p = SKULL
    return [([p(.045, .245, -.030), p(.050, .200, -.030), p(.055, .160, -.045), p(.058, .130, -.075), p(.052, .090, -.100)], .0015, .0032),
            ([p(.050, .200, -.030), p(.050, .180, .000), p(.048, .150, .012)], .0011, .0026),
            ([p(.045, .265, -.020), p(.043, .290, .000), p(.040, .300, .020)], .0009, .0024),
            ([(.075, .980, .720), (.180, .860, .600), (.195, .720, .560), (.172, .600, .590), (.165, .500, .590)], .0022, .0050),
            ([(.120, .720, .330), (.150, .730, .180), (.158, .745, .060)], .0012, .0080),
            ([(.150, .730, .180), (.190, .800, .240), (.210, .880, .260)], .0016, .0045),
            ([(.230, .780, -.420), (.215, .690, -.520), (.200, .600, -.640), (.190, .520, -.760)], .0020, .0050),
            ([(.255, .720, .030), (.262, .600, .020), (.262, .500, .040)], .0017, .0045)]


def relief(points, part, noise):
    """Height in metres added to the sculpt before baking."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    lump = noise(points, 26) * .0011 * part('trunk', 'neck', 'front', 'middle', 'rear')
    # Muscle grain and loose skin where joints open and close.
    fold = noise(points * vec(1, .35, 1), 60) * .0007
    pit = np.maximum(bump(z, .36, .10) * bump(y, .82, .10), bump(z, -.36, .08) * bump(y, .84, .10))
    crease = np.sin(2 * np.pi * (.8 * y + .6 * z + .014 * noise(points, 11)) / .024) * (.6 + .8 * noise(points, 22))
    lump += (fold + .0006 * pit * crease) * (y > .55) * (1 - part('ear', 'earroot'))
    # Pleats on the throat run round the windpipe.
    axis_ = (y - .905) * .82 - (z - .690) * -.57
    front_ = smoothstep(.055, .015, np.abs(x)) * part('neck') * smoothstep(-.02, .07, z - (.690 + (y - .905) * .655))
    # Loose skin folds where it likes: bunches of uneven pleats with slack between them.
    gather = smoothstep(-.35, .45, noise(points * vec(.3, 1, 1), 8))
    lump += .0011 * front_ * gather * np.sin(2 * np.pi * (axis_ + .020 * noise(points, 9) + .25 * np.abs(x)) / .037)
    lump += .0006 * front_ * noise(points * vec(.5, 1, 1), 38)
    # Ribs under a tight flank.
    ribs = bump(z, -.05, .20) * smoothstep(.10, .17, np.abs(x)) * bump(y, .95, .13) * part('trunk')
    lump += .0016 * ribs * np.sin(2 * np.pi * (z + .42 * y) / .052)
    # Wrinkled lids, lips and the leather between the nostrils.
    r = EYE.distance(points)
    lump += .00045 * bump(r, 1.42, .17) * np.sin(r * 34 + 3 * noise(points, 70))
    lip = smoothstep(.27, .30, h) * bump(u, -.055, .020)
    lump += .0006 * lip * np.sin(2 * np.pi * (h + .003 * noise(points, 90)) / .0062)
    lump += .0010 * smoothstep(.24, .33, h) * noise(points, 95) * part('head')
    # Rings of growth on the horn.
    horn = smoothstep(.052, .044, y)
    lump = lump * (1 - horn) + horn * (.00018 * np.sin(2 * np.pi * y / .0075 + noise(points, 40)) + .0004 * noise(points * vec(1, .15, 1), 150))
    return lump


def paint(points, normals, part, noise, cavity):
    """Linear reflectance and what the surface is: 1 hair, .75 bare skin, .5 horn, .35 wet."""
    x, y, z = points.T
    m, h, u = SKULL.local(points.T)
    m = np.abs(m)
    broad, fine = noise(points, 7), noise(points, 32)
    flank, back, cream = rgb(.205, .140, .082), rgb(.060, .046, .034), rgb(.47, .385, .27)
    dark, bark = rgb(.030, .025, .022), rgb(.105, .074, .050)
    skin, flush, horn = rgb(.085, .062, .064), rgb(.235, .108, .080), rgb(.055, .043, .034)
    trunk = part('trunk', 'neck', 'front', 'middle', 'rear', 'tail')
    # Countershading follows the form, not height alone.
    under = smoothstep(.34, -.42, normals[:, 1] + .10 * fine) * smoothstep(1.06, .86, y - .55 * np.maximum(z - .62, 0))
    top = smoothstep(.12, .80, normals[:, 1] + .14 * fine) * smoothstep(.98, 1.10, y)
    c = np.tile(flank, (len(points), 1))
    c = mix(c, back, .94 * top * trunk)
    c = mix(c, cream, .85 * under * part('trunk', 'neck', 'front', 'middle', 'rear'))
    # The flank pales towards the belly before it turns under.
    c = mix(c, cream, .34 * smoothstep(1.04, .80, y + .05 * broad) * smoothstep(.55, .75, y) * trunk)
    # Reed bars: uneven stems that split and lean, strongest on the haunch.
    lean = z + .22 * (y - 1) * np.sign(z + .1) + .022 * broad + .007 * fine
    stem = np.abs(np.mod(lean / .098 + .35 * np.sin(lean * 9), 1) - .5) * 2
    width = .30 + .14 * noise(points * vec(1, .5, 1), 9)
    bars = smoothstep(width + .16, width - .02, stem) * smoothstep(.70, .86, y) * smoothstep(1.24, 1.10, y - .95 * np.maximum(z - .4, 0))
    bars *= (.25 + .75 * smoothstep(.74, .42, z)) * smoothstep(1.02, .92, z) * trunk * (.55 + .45 * smoothstep(.35, -.45, z)) * smoothstep(-.35, .15, noise(points, 5) + .45)
    edge = smoothstep(width + .42, width + .18, stem) * bars.clip(0, 1)
    c = mix(c, dark, .86 * bars)
    c = mix(c, cream, .30 * edge * (1 - bars))
    # Join the bars under a brown saddle. Follow the dip behind the withers
    # and let the lower edge run a little farther down each dark stem.
    umber = rgb(.039, .019, .012)
    hem = np.interp(z, [-.86, -.64, -.26, .12, .44, .64], [1.10, 1.035, 1.055, 1.025, 1.085, 1.19])
    saddle = smoothstep(-.045, .045, y - hem + .028 * bars + .025 * broad + .009 * fine)
    saddle *= smoothstep(-.86, -.72, z) * smoothstep(.69, .48, z) * trunk
    c = mix(c, umber, .94 * saddle)
    # Dark stockings with two pale bands, like cut reeds.
    leg = part('front', 'middle', 'rear')
    c = mix(c, bark, .75 * leg * smoothstep(.72, .50, y + .04 * fine))
    c = mix(c, dark, .85 * leg * smoothstep(.40, .24, y + .02 * fine))
    for at in (.330, .560):  # Off the joints, which a pale ring would turn into balls
        c = mix(c, cream, .30 * leg * bump(y + .012 * noise(points, 60) + .010 * broad, at, .019))
    # Face: a dark vault, pale cheek, an eye mask and bare lips.
    face = part('head', 'jaw', 'earroot')
    c = mix(c, back, .80 * face * smoothstep(-.018, .030, u + .010 * fine) * smoothstep(-.02, .06, h))
    c = mix(c, cream, .62 * face * bump(u, -.050, .030) * smoothstep(.30, .16, h) * smoothstep(-.02, .06, h))
    c = mix(c, cream, .70 * part('jaw') * smoothstep(.36, .28, h))
    d = EYE.distance(points)
    c = mix(c, cream, .60 * face * bump(d, 1.95, .22) * smoothstep(-.3, .5, (u - EYE.at[2]) / EYE.r * -1 + .8))
    # Sweep from the ear root through the eye, tapering above the pale jaw.
    centre = np.interp(h, [-.026, EYE.at[1], .16, .30], [.034, EYE.at[2], -.006, -.020])
    span = np.interp(h, [-.055, -.016, .083, .16, .30], [.008, .031, .046, .032, .002])
    mask = smoothstep(span + .009, span - .008, np.abs(u - centre + .005 * fine))
    mask *= smoothstep(-.066, -.026, h) * smoothstep(.305, .254, h) * smoothstep(.013, .035, m)
    c = mix(c, umber, .98 * face * mask)
    rim = face * smoothstep(1.55, 1.36, d + .06 * fine)
    leather = face * smoothstep(.318, .352, h + .010 * fine - .35 * np.abs(u + .03) * (u < -.03) + .02 * bump(u, .005, .02))
    lips = face * smoothstep(.262, .292, h) * bump(u, -.0565, .0125)
    bare = np.maximum(np.maximum(rim, leather), lips)
    c = mix(c, skin * (1 + .25 * fine)[:, None], bare)
    c = mix(c, rgb(.24, .115, .10), .55 * leather * smoothstep(.02, -.25, fine))  # Pigment is patchy
    # Throat: bare pleats that flush with heat.
    throat = part('neck')
    gular = throat * smoothstep(.052, .026, np.abs(x) + .012 * fine + .012 * broad) * smoothstep(-.012, .030, z - (.690 + (y - .905) * .655) + .010 * broad)
    gular *= .45 + .55 * smoothstep(-.45, .35, noise(points, 13))  # Blood comes up in patches
    gular *= smoothstep(.93, .99, y) * smoothstep(1.44, 1.38, y)
    c = mix(c, flush * (1 + .3 * fine)[:, None], .92 * gular)
    bare = np.maximum(bare, gular)
    # Ears: dark rims and tips over a thin flushed lining.
    t, n = EAR.lining(points, normals)
    ear = part('ear')
    inner = ear * smoothstep(.05, .35, n) * smoothstep(.06, .22, t)
    c = mix(c, back, .6 * ear * (1 - inner))
    c = mix(c, flush * 1.25, .85 * inner)
    c = mix(c, dark, .85 * ear * smoothstep(.76, .97, t + .03 * fine))
    bare = np.maximum(bare, .8 * inner)
    # Mouth lining, darker towards the throat.
    lining = face * smoothstep(.0045, .0015, GAP.f(points.T)) * smoothstep(.0305, .0245, m + .35 * np.maximum(h - .35, 0))
    c = mix(c, rgb(.20, .070, .065) * (.25 + .75 * smoothstep(MOUTH, .38, h))[:, None], lining)
    bare = np.maximum(bare, lining)
    # Tail tip, dewclaws and hooves.
    c = mix(c, dark, .9 * part('tail') * smoothstep(.86, .74, y))
    claw = leg * smoothstep(.0535, .0485, y)
    c = mix(c, horn * (1 + .35 * noise(points * vec(1, .15, 1), 120))[:, None], claw)
    code = 1 - .25 * bare
    code = np.where(claw > .5, .5, code)
    # Mouth and nostril linings are wet, pink and dark with depth.
    c *= (1 - .62 * cavity * (1 - .4 * claw))[:, None]
    c *= (1 + .10 * fine + .08 * broad)[:, None]
    return np.clip(c, .004, .8), code


def extras(names, level, volume, skin):
    """Loose parts for one level of detail: globes, tongue, lashes and crest."""
    out = list(EYE.globes(names, level))
    if level == 3:
        return out
    # Mane: coarse hanks from the poll to the middle of the back. They lean along
    # the neck and part to both sides, the longest over the crest.
    rng = np.random.default_rng(3)
    ridge = np.array([(1.600, .925), (1.560, .865), (1.500, .800), (1.420, .730), (1.340, .660), (1.280, .580), (1.250, .480),
                      (1.240, .380), (1.215, .240), (1.195, .080), (1.185, -.060)])
    ridge = crane(np.column_stack([np.zeros(len(ridge)), ridge]))[:, 1:]
    size = np.array([.050, .072, .092, .104, .125, .215, .335, .310, .145, .048, .018])
    count = (860, 290, 90)[level]
    s, at = np.sort(rng.uniform(0, len(ridge) - 1, count)), np.arange(len(ridge))
    aside = rng.normal(0, .0110, count)
    roots = np.column_stack([aside, np.interp(s, at, ridge[:, 0]), np.interp(s, at, ridge[:, 1])]).astype(np.float32)
    for _ in range(25):
        roots = volume.settle(roots, 1)
    n = volume.normal(roots)
    lie = np.gradient(ridge, axis=0)
    lie = np.column_stack([np.zeros(count), np.interp(s, at, lie[:, 0]), np.interp(s, at, lie[:, 1])])
    lie /= np.linalg.norm(lie, axis=1, keepdims=True)
    # Comb the longest locks aft together, leaving room for the alarm lift.
    withers = bump(roots[:, 2], .43, .18)
    lie[:, 2] -= .48 * withers
    lie[:, 0] += 26 * aside + rng.normal(0, .16, count)
    lie /= np.linalg.norm(lie, axis=1, keepdims=True)
    lengths = np.interp(s, at, size) * rng.uniform(.60, 1.20, count)
    widths = rng.uniform(.0030, .0052, count) * (1, 1.7, 3.0)[level]
    # Between the blades it has to stand up to be seen over them.
    bone, weight = skin(roots)
    out.append(locks(bone, weight, roots, n, lie.astype(np.float32), lengths, widths, (3, 3, 2)[level], 5, (.50 + .62 * withers)[:, None], .30 - .18 * withers, .30 * rng.uniform(size=count) ** 3))
    if level > 1:
        return out
    out.append(JAW.tongue(names, level, .190, .172))
    if level == 0:
        out += EYE.lashes(names, rng)
    return out
