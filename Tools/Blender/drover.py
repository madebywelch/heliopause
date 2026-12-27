"""Build the Drover, the open four-wheeler. Run blender -b -t 4 -P Tools/Blender/drover.py.
Append -- /tmp/drover.png for a CPU studio render, or -- check to skip the picture and print every clearance.

Millimetres on right, up and forward axes, as in trike.py. One corner is drawn once, ahead and to
starboard, and serves all four by reflection. Tyres, hub motors, headlamp and cell drawers are the trike's.
Hard points, travel and a few solved poses are packed with the meshes, so DroverModel.cs has none of its own.
"""
import gzip
import io
from math import atan2, cos, degrees, hypot, pi, radians, sin, tau
from pathlib import Path
from struct import pack
import sys

import bpy
from mathutils import Matrix, Vector as V
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import trike  # noqa: E402
import trike_geometry as geometry  # noqa: E402
from trike_geometry import (  # noqa: E402
    Field, bar, bend, bolt, box, cap, coarse, coil, fillet, flat, flex, forward, hose, letter, line, loft, panel,
    right, rod, round_, screw, seat, skin, slot, spin, sweep, up, weld)

DEST = trike.DEST.with_name("Drover.bytes")
# The first eight finishes are the trike's. Petrol is Sounder's own lacquer.
rubber, alloy, shell, orange, steel, dark, lamp, brake, petrol, web, cloth, reverse = range(12)
trike.colors = trike.colors[:8] + (0x31525a, 0xd8661f, 0x2b3136, 0xfefefe)
sides = (-1, 1)
# Furthest a drawn surface may stray at each level of detail. DroverModel swaps them as a pixel grows to match.
SLACK = (0, 3.5, 11, 36)
# From there on, finishes that look alike are drawn as one. Lamps keep their own.
FOLD = {steel: alloy, dark: rubber, cloth: rubber, web: orange, reverse: shell}

# Hard points. The wheel centre is drawn at its usual ride height, with a driver up and an empty bed.
AXLE, TRACK, HUB = 880, 610, 290
LOW_IN, LOW_OUT = V((224, 306, 0)), V((484, 204, 0))
UP_IN, UP_OUT = V((238, 452, 0)), V((464, 386, 0))
DROOP, BUMP, LOCK, REAR = 45, 175, 36, .4
SHOCK_LOW, SHOCK_TOP = V((370, 268, 0)), V((250, 640, 0))
# Found by search: over the full travel the rack end wants to move 0.1 mm, so bumps do not steer.
TIE, RACK = V((474, 306, 88)), V((234, 386.5, 88))
HOUSING, BALL = 124, 20                     # End of the rack housing, and where a gaiter meets the ball
WIRE, PERCH, COLLAR = 5.6, 34, 88           # Spring wire, lower seat above the foot, collar below the head
CELL = V((366, 432, -70))
HIP, RECLINE = V((0, 566, -85)), 18
WHEEL, COLUMN = V((0, 872, 236)), V((0, 748, 450))
FACE, TILT = V((0, 905, 440)), 26
ANKLE, PITCH, STROKE = V((93, 522, 600)), 35, 12     # Starboard boot on its pedal, toe up, and how far the pedal goes
SOLE, TOE = V((0, cos(radians(PITCH)), -sin(radians(PITCH)))), V((0, sin(radians(PITCH)), cos(radians(PITCH))))
HEEL = ANKLE - TOE * 110 - SOLE * 180       # Pedal hinge
RATIO = .6                                  # Turn of the steering wheel for a turn of the road wheels. More lifts a glove across the display
BED_Y, BED_LO, BED_HI, BED_W = 690, -1248, -652, 396
RECEIVERS = (-790, -1082)
CLAMP = V((252, 744, 0))
AIR, RINGS = V((432, 330, -505)), 3          # Foot of the starboard bottle, and the bellows under the suit's swivel
INLET = V((420, 775, -365))                 # Mouth of the service fitting, as in VehicleSpec.cs


# Corner mechanics

def swing(point, pin, angle):
    c, s = cos(angle), sin(angle)
    d = point - pin
    return pin + V((d.x * c - d.y * s, d.x * s + d.y * c, d.z))


def linkage(turn):
    """Lower ball, upper ball, tilt and hub when the lower arm has swung by turn. Two circles meet at the upper ball."""
    low = swing(LOW_OUT, LOW_IN, turn)
    b, c = (UP_OUT - UP_IN).length, (UP_OUT - LOW_OUT).length
    span = low - UP_IN
    d = span.length
    k = (b * b - c * c + d * d) / (2 * d)
    axis = span / d
    high = UP_IN + axis * k + V((-axis.y, axis.x, 0)) * (b * b - k * k) ** .5
    tilt = atan2(high.y - low.y, high.x - low.x) - atan2(UP_OUT.y - LOW_OUT.y, UP_OUT.x - LOW_OUT.x)
    return low, high, tilt, swing(V((TRACK, HUB, 0)) - LOW_OUT + low, low, tilt)


def solve(rise):
    lo, hi = -1., 1.
    for _ in range(50):
        mid = (lo + hi) / 2
        lo, hi = (mid, hi) if linkage(mid)[3].y < HUB + rise else (lo, mid)
    return (lo + hi) / 2


def about(point, angle, axis):
    return Matrix.Translation(point) @ Matrix.Rotation(angle, 4, axis) @ Matrix.Translation(-point)


def pose(rise=0, steer=0):
    """Transforms of the drawn corner about its axle. The rack slides until the tie rod has its cut length again."""
    turn = solve(rise)
    low, high, tilt, _ = linkage(turn)
    lean = atan2(high.y - UP_IN.y, high.x - UP_IN.x) - atan2(UP_OUT.y - UP_IN.y, UP_OUT.x - UP_IN.x)
    lower, upper = about(LOW_IN, turn, "Z"), about(UP_IN, lean, "Z")
    knuckle = about(low, radians(steer), (high - low).normalized()) @ Matrix.Translation(low) @ \
        Matrix.Rotation(tilt, 4, "Z") @ Matrix.Translation(-LOW_OUT)
    tie, length = knuckle @ TIE, (TIE - RACK).length
    dy, dz = tie.y - RACK.y, tie.z - RACK.z
    rack = V((tie.x - (length ** 2 - dy * dy - dz * dz) ** .5, RACK.y, RACK.z))
    return dict(lower=lower, upper=upper, knuckle=knuckle, tie=tie, rack=rack, foot=lower @ SHOCK_LOW, camber=degrees(tilt),
                hub=knuckle @ V((TRACK, HUB, 0)))


# Shared small parts

def tube(points, r=17, radius=70, mat=petrol, count=16):
    hose(mat, bend([V(p) for p in points], radius), r, count)


def mirrored(points, s):
    return [(p[0] * s, p[1], p[2]) for p in points]


def joint(p, axis, r=17):
    weld(petrol, p, axis, r, 3.2)


def cross(x, y, z, r=14, mat=petrol):
    rod(mat, (-x, y, z), (x, y, z), r, 1.5, 16)
    for s in sides:
        joint((s * (x - 4), y, z), right, r)


# One corner, drawn about its own axle

def lower_arm():
    """Boxed wishbone in the trike's cast finish, with a spring perch across its legs."""
    ball = LOW_OUT
    for s in sides:
        pin = LOW_IN + forward * s * 150
        rod(alloy, pin - forward * 26, pin + forward * 26, 21, 2.5, 24)
        rod(rubber, pin - forward * 31, pin + forward * 31, 15, 1.5, 18)
        tip = V((ball.x - 22, ball.y + 9, s * 14))
        hose(alloy, [pin.lerp(tip, k / 8) for k in range(9)], [15 + 2 * sin(k / 8 * pi) for k in range(9)], 16)
    for t in (.36, .62):
        a, b = ((LOW_IN + forward * s * 150).lerp(V((ball.x - 22, ball.y + 9, s * 14)), t) for s in sides)
        rod(alloy, a, b, 9, 1.5, 12)
    along = (LOW_OUT - LOW_IN).normalized()
    # Ball joint socket with its boot and split nut.
    panel(alloy, (ball.x - 16, ball.y + 6, 0), (62, 52, 30), 14, 4, along, forward)
    spin(alloy, (ball.x, ball.y - 14, 0), up, [(-6, 14), (-4, 22), (18, 23), (20, 20)], 24)
    spin(rubber, (ball.x, ball.y + 5, 0), up, [(0, 20), (5, 21), (10, 15), (14, 16), (18, 11)], 24)
    for s in sides:
        panel(alloy, SHOCK_LOW + forward * s * 21 - up * 14, (34, 50, 7), 9, 1.5, right, up)
        bolt(steel, SHOCK_LOW + forward * s * 24, forward * s, 6.5)
    panel(alloy, SHOCK_LOW - up * 34, (74, 78, 14), 9, 3, along, forward)


def upper_arm():
    ball = UP_OUT
    for s in sides:
        pin = UP_IN + forward * s * 126
        rod(alloy, pin - forward * 22, pin + forward * 22, 18, 2, 22)
        rod(rubber, pin - forward * 27, pin + forward * 27, 12, 1.5, 16)
        tip = V((ball.x - 18, ball.y + 5, s * 12))
        # The legs bow apart round the spring.
        hose(alloy, bend([pin, pin.lerp(tip, .45) + forward * s * 26, tip], 90), 12, 14)
    along = (UP_OUT - UP_IN).normalized()
    panel(alloy, (ball.x - 12, ball.y + 4, 0), (52, 44, 24), 11, 3, along, forward)
    spin(alloy, (ball.x, ball.y - 8, 0), up, [(0, 18), (2, 20), (20, 20), (22, 17), (22, -9), (31, -9), (32, 7)], 24, flats=6)
    spin(rubber, (ball.x, ball.y - 8, 0), -up, [(0, 18), (4, 19), (9, 13), (13, 10)], 24)


def upright():
    """Everything that steers but does not turn: casting, axle stub, brake, steering arm and mudguard stays."""
    c, low, high = V((TRACK, HUB, 0)), LOW_OUT, UP_OUT
    rod(steel, low - up * 6, low + up * 32, 9, 2, 16)
    rod(steel, high - up * 32, high + up * 4, 8, 2, 16)
    # Cast upright, waisted between the two tapers, with a boss for the stub axle.
    drawn = fillet([(-24, 240), (24, 240), (40, 272), (42, 318), (24, 350), (-24, 350), (-42, 318), (-40, 272)], 12, None, 4)
    skin(alloy, flat((497, 0, 0), forward, up, right), drawn, thick=30, roll=3.5, pockets=[(slot(0, 334, 30, 10), 7)])
    for a, b in ((low + up * 34, V((486, 254, 0))), (high - up * 30, V((482, 340, 0)))):
        rod(alloy, a, b, 16, 3, 20)
    rod(alloy, c - right * 146, c - right * 100, 34, 3, 32)
    spin(steel, c - right * 146, -right, [(0, 27), (3, 27), (3, -21), (13, -21), (15, 18)], 24, flats=6)
    # Disc inside the rim, on the inner face of the hub motor.
    hub = V((TRACK - 107, HUB, 0))
    at = flat(hub + right * 4, forward, up, right)
    skin(steel, at, round_(0, 0, 137, 96), [round_(0, 0, 84, 48)] + [round_(r * sin(t), r * cos(t), 3, 8) for i in range(36)
         for r, t in (((102, i * tau / 36), (124, (i + .5) * tau / 36)))], thick=5, roll=.6)
    spin(alloy, hub - right, right, [(0, 58), (0, 90), (7, 90), (7, 58)], 48, True)
    for i in range(8):
        t = i * tau / 8
        cap(steel, hub - right + 74 * (up * cos(t) + forward * sin(t)), -right, 3.6)
    t = radians(-78)
    out, along = up * cos(t) + forward * sin(t), up * -sin(t) + forward * cos(t)
    grab = hub + out * 112
    panel(orange, grab - right * 15, (92, 48, 20), 11, 4, along, out)
    panel(dark, grab + right * 2, (76, 34, 17), 5, 1.5, along, out)
    for k in (-30, 30):
        cap(steel, grab - right * 25 + along * k, -right, 4)
    hose(alloy, [grab - right * 18 - out * 14, grab - right * 24 - out * 50, V((496, 306, -18))], 9, 12)
    # The steering arm takes the ball of the tie rod.
    hose(alloy, bend([V((490, 292, 24)), V((484, 300, 60)), TIE], 24), 11.5, 14)
    spin(alloy, TIE - up * 11, up, [(0, 13), (2, 15), (20, 15), (22, 13)], 20)
    # Motor lead and brake line land in one gland on the back of the casting.
    trike.plug(GLAND + right * 44, -right, 8)
    # Two stays carry the cycle mudguard, so it follows the wheel through bump and lock.
    for degrees_, foot in ((-30, -34), (24, 34)):
        t = radians(degrees_)
        foot, top = V((478, 326, foot)), c + right * -78 + 311 * (up * cos(t) + forward * sin(t))
        hose(steel, bend([foot, foot + V((-8, 86, (top.z - foot.z) * .25)), top + V((-46, -16, 0)), top], 26), 6.5, 12)
        bolt(steel, foot - right * 8, -right, 5)
        panel(steel, top - (up * cos(t) + forward * sin(t)) * -1, (44, 26, 5), 6, 1.2, right, forward * cos(t) - up * sin(t))


GLAND = V((440, 326, -26))


def mudguard():
    """The trike's pressed arch with its perforated doubler. The flap trails, so a rear one is hung the other way round."""
    c = V((TRACK, HUB, 0))
    field = trike.guard(c, 240, -62, 48, 318)
    trike.strap(field, -330, 252)
    for degrees_ in (-30, 24):
        u = radians(degrees_) * 318
        # A backing plate spreads the load of each stay.
        skin(alloy, field.raised(1.6), box(u, -78, 26, 54, 6), depth=2, roll=.6)
        for x in (-92, -64):
            cap(steel, field.lift(u, x, 1.4), field.normal(u, x), 3.8)
    a = radians(-62) * 318
    skin(rubber, field.raised(-4.2), fillet([(a - 66, -98), (a + 30, -100), (a + 30, 100), (a - 66, 98)], 10, 24), thick=5, roll=1.4,
         grid=30)
    skin(alloy, field.raised(1.6), box(a + 15, 0, 17, 196, 4, 24), depth=2, roll=.6)
    for x in (-80, -27, 27, 80):
        bolt(steel, field.lift(a + 15, x, 1.6), field.normal(a + 15, x), 3.6)


def ball_end(p, d):
    rod(steel, p + d * 6, p + d * 40, 6, 1, 12)
    spin(alloy, p + d * 28, d, [(0, -10), (8, -10), (9, 8)], 12, flats=6)
    spin(steel, p - up * 8, up, [(0, 11), (2, 14), (14, 14), (16, 11)], 18)
    spin(steel, p - up * 14, up, [(0, 6.4), (28, 6.4)], 12)


def tie_rod():
    """From the rack ball at the origin, out along the right axis to the steering arm."""
    end = right * (TIE - RACK).length
    rod(steel, right * 30, end - right * 30, 9, 1.5, 14)
    ball_end(V((0, 0, 0)), right)
    ball_end(end, -right)


def rack_end():
    """Ground inner rod, from the ball at the origin back into the housing."""
    rod(steel, right * -150, right * -8, 9, 1.5, 16)


def gaiter():
    """Rubber bellows from the housing to the ball, stretched to the gap between them."""
    n, length = 9, RACK.x - BALL - HOUSING
    spin(rubber, (0, 0, 0), right, [(-4, 20), (-4, 24), (5, 24)] +
         [(5 + (length - 14) * i / (2 * n), (23 if i % 2 else 17.5) - i * .45) for i in range(1, 2 * n)] +
         [(length - 7, 15.5), (length, 15.5), (length, 9.6)], 24)
    for x, r in ((-1, 24), (length - 5, 15.5)):
        spin(steel, (x, 0, 0), right, [(0, r), (0, r + 1.2), (4, r + 1.2), (4, r)], 24, True)


REST = (SHOCK_TOP - SHOCK_LOW).length


def damper_eye(w):
    rod(alloy, forward * -15, forward * 15, 17, 2, 20)
    rod(rubber, forward * -(w + 3), forward * (w + 3), 11, 1.5, 16)


def damper_body():
    """Hangs from the frame, so the reservoir and its gas stay sprung. Origin at the upper eye."""
    damper_eye(25)
    spin(dark, up * -14, -up, [(0, 16), (10, 23), (212, 23), (215, 20)], 28)
    for d, mat in ((COLLAR, alloy), (COLLAR - 11, steel)):
        spin(mat, up * -d, up, [(0, 37), (1, 39), (8, 39), (9, 37)], 36)
        for i in range(6):
            t = i * tau / 6
            panel(dark, up * (4.5 - d) + (right * cos(t) + forward * sin(t)) * 39, (7, 6, 1.6), 1.2, .4,
                  forward * cos(t) - right * sin(t), up, 1)
    can = up * -40 + forward * 52
    spin(alloy, can, -up, [(0, 13), (3, 17), (118, 17), (121, 13)], 24)
    spin(orange, can, up, [(-1, 12), (4, 12), (6, 9)], 18)
    panel(alloy, up * -26 + forward * 26, (20, 16, 56), 5, 2, right, up)
    shock_spring("high", REST)


def damper_rod():
    """Origin at the lower eye."""
    damper_eye(15)
    rod(steel, up * 10, up * (REST - 190), 9, 1.5, 18)
    spin(alloy, (0, 0, 0), up, [(PERCH - 12, 14), (PERCH - 7, 38), (PERCH, 39), (PERCH + 1, 30)], 32)
    spin(rubber, up * PERCH, up, [(0, 14), (8, 17), (22, 16), (34, 12)], 20)
    shock_spring("low")


def shock_spring(part, drop=0):
    """The coil is the trike's orange, wound twice as long. Only its live turns are squeezed."""
    if geometry.slack > 20:
        return
    coil(orange, up * (PERCH - drop), up * (REST - COLLAR - drop), 31, WIRE, 7, 9, 18, part)


# Frame

RAIL = [(178, 306, 1082), (178, 306, 722), (276, 306, 506), (276, 306, -506), (178, 306, -722), (178, 306, -1090)]
SILL = [(178, 624, 1082), (182, 624, 742), (292, 636, 478), (330, 576, 250), (330, 576, -548)]
TAIL = [(330, 576, -540), (184, 624, -742), (184, 624, -1090)]
# Lower than the design drawing. It leans back and draws in, and the helmet still clears a line to the dash hoop.
HOOP = [(278, 306, -500), (330, 576, -544), (336, 1010, -584), (222, 1616, -655)]
DASH = [(278, 306, 494), (290, 636, 478), (196, 966, 506)]


def frame():
    for s in sides:
        tube(mirrored(RAIL, s), 18, 90)
        tube(mirrored(SILL, s), 16, 90)
        tube(mirrored(TAIL, s), 16, 80)
        for a in sides:
            for z in (a * AXLE - 126, a * AXLE + 126):
                rod(petrol, (s * 180, 306, z), (s * 180, 624, z), 12, 1.5, 14)
                joint((s * 180, 326, z), up, 12)
                joint((s * 180, 606, z), up, 12)
            # Pivot ears of both wishbones, bored in one setting.
            for y, pin, reach, gap in ((LOW_IN.y, LOW_IN.x, 150, 36), (UP_IN.y, UP_IN.x, 126, 31)):
                for k in sides:
                    at = a * AXLE + k * reach
                    for e in sides:
                        panel(alloy, (s * (pin + 176) / 2, y, at + e * gap), (pin - 150, 46, 7), 10, 1.6, right, up)
                        bolt(steel, (s * pin, y, at + e * (gap + 4)), forward * e, 6.5)
            # Triangulated bay.
            rod(petrol, (s * 180, 612, a * (AXLE + 126)), (s * 180, 318, a * (AXLE - 126)), 10, 1.5, 12)
            # Spring tower: a folded saddle over the upper rail.
            head = V((s * SHOCK_TOP.x, SHOCK_TOP.y, a * AXLE))
            for k in sides:
                sweep(alloy, [[V((s * x, y, a * AXLE + k * 32 + e)) for x, y in
                               ((172, 602), (204, 604), (262, 618), (274, 646), (258, 662), (172, 650))] for e in (-3.5, 3.5)])
                bolt(steel, head + forward * k * 35, forward * k, 6.5)
        # Centre bay stands up from the lower rail either side of the fuel cell drawer.
        for z in (152, -300):
            rod(petrol, (s * 276, 312, z), (s * 330, 570, z), 11, 1.5, 14)
            joint((s * 279, 326, z), up, 11)
        # Step bar: kicks the shins off the ground and keeps rocks away from the cells.
        tube([(s * 276, 300, 420), (s * 560, 296, 400), (s * 588, 296, 330), (s * 588, 296, -400), (s * 560, 296, -462),
              (s * 276, 300, -486)], 15, 60, orange)
        for z in (420, -486):
            weld(orange, (s * 296, 300, z), right, 15)
        rod(petrol, (s * 280, 304, -40), (s * 574, 297, -40), 11, 1.5, 14)
        tread = flat((s * 588, 312, -20), right, forward, up)
        skin(alloy, tread, box(0, 0, 74, 560, 12, 40), [slot(x, z, 40, 11, 90) for x in (-18, 18) for z in range(-240, 241, 60)],
             thick=4, roll=1.2)
        for z in (-255, 0, 255):
            screw(steel, tread.lift(0, z, -.6), up, 4.4)
        for z in range(-210, 211, 60):
            for x in (-18, 18):
                spin(steel, tread.at(x, z), up, [(-1, 5), (1.6, 4.4), (3, 3)], 10)
        # Hoop stay to the bed rail, between the two cases' straps.
        hip, foot = V((s * 288, 1276, -614)), V((s * 416, 722, -934))
        rod(petrol, hip, foot, 14, 1.5, 16)
        weld(petrol, hip.lerp(foot, .024), foot - hip, 14)
        panel(alloy, foot + V((-s * 9, -10, 0)), (60, 74, 10), 8, 2, forward, up)
        for z in (-18, 18):
            bolt(steel, foot + V((-s * 4, -32, z)), (s, 0, 0), 5)
        # Dash hoop, gusseted where it crosses the sill.
        weld(petrol, (s * 290, 636, 478), up, 17)
        for e in sides:
            sweep(alloy, [[V((s * x, y, 478 + e * 14 + k)) for x, y in ((300, 640), (277, 712), (262, 700), (250, 640))] for k in (-2, 2)])
        # Reflective tape on each hoop leg.
        for y in (1120, 1132):
            t = (y - 1010) / 630
            spin(orange, V((s * (336 - 114 * t), y, -584 - 71 * t)), V((-s * 114, 630, -71)).normalized(),
                 [(0, 21), (0, 21.8), (8, 21.8), (8, 21)], 24, True)
    tube(mirrored(HOOP, -1) + mirrored(HOOP, 1)[::-1], 21, 150, petrol, 20)
    tube(mirrored(DASH, 1) + mirrored(DASH, -1)[::-1], 15, 84)
    for z, y, x in ((1082, 306, 178), (1082, 624, 178), (742, 306, 186), (506, 306, 274), (-506, 306, 274), (-742, 306, 186), (-1090, 306, 178),
                    (-1090, 624, 184), (-742, 624, 184), (190, 306, 276), (-250, 306, 276)):
        cross(x, y, z)
    for z in (-742, -934, -1090):
        cross(378, 640, z, 13)
    cross(337, 1010, -584, 15)       # Harness bar
    cross(318, 1226, -606, 15)       # Headrest bar
    cross(262, 830, 495, 12)         # Column bar
    floor()


def floor():
    """Bare aluminium floor and belly pan, drilled where mud would sit."""
    pan = flat((0, 300, 0), right, forward, up)
    holes = [slot(x, z, 34, 12, 0) for x in (-200, -120, -40, 40, 120, 200) for z in range(250, 480, 38)]
    skin(alloy, pan, fillet([(-262, 204), (262, 204), (262, 505), (162, 718), (162, 890), (-162, 890), (-162, 718), (-262, 505)], 14, 40),
         holes, thick=4, roll=1.2)
    for z in range(530, 600, 22):
        panel(rubber, (0, 302, z), (330, 5, 10), 2, 1)
    belly = flat((0, 286, 0), right, forward, -up)
    skin(alloy, belly, fillet([(-262, -490), (262, -490), (262, 500), (164, 720), (164, 1000), (-164, 1000), (-164, 720), (-262, 500)], 16, 60),
         [slot(x, z, 60, 16, 90) for x in (-120, 0, 120) for z in (-380, -200, 0, 200, 380)], thick=5, roll=1.4)
    for s in sides:
        for z in (-440, -150, 150, 440):
            cap(steel, belly.lift(s * 240, z, .2), -up, 5)


def nose():
    """Ivory cowl over the driver's shins, the trike's headlamp hung below it, and a bull bar round both."""
    crest = line([(500, 800), (560, 768), (660, 706), (770, 668), (900, 655), (1092, 640)])
    half = line([(500, 226), (620, 204), (742, 178), (1092, 170)])
    lid = Field(lambda x, z: V((x, crest(z) - .0007 * x * x - .02 * max(0, abs(x) - half(z) + 34) ** 2, z)), up, (0, 900))
    run = [506 + (1090 - 506) * i / 22 for i in range(23)]
    drawn = fillet([(half(z), z) for z in run] + [(-half(z), z) for z in reversed(run)], [22 if i in (0, 22, 23, 45) else 0 for i in range(46)], 26)
    fix = [(s * (half(z) - 40), z) for s in sides for z in (546, 700, 860, 1056)]
    skin(shell, lid, drawn, trike.lands(fix) + [slot(x, 800, 82, 9, 90) for x in (-60, -36, -12, 12, 36, 60)], thick=3, roll=1.6, grid=26)
    trike.fixings(lid, fix)
    # A rubber bead closes the cowl to the dash.
    hose(rubber, [lid.lift(x, 507, -1) for x in range(-216, 217, 12)], 5.5, 10)
    letter(dark, "HELIOPAUSE", lid, 0, 1034, 30, .35, 180)
    letter(orange, "DROVER", lid, 0, 1062, 15, .35, 180)
    letter(dark, "08", lid, 0, 930, 76, .35, 180)
    letter(dark, "SURFACE UTILITY", lid, 0, 640, 11, .35)
    for s in sides:
        # Dzus latches either side open the cowl on its front hinge.
        for z in (620, 780):
            p, n = lid.at(s * (half(z) - 44), z), lid.normal(s * (half(z) - 44), z)
            spin(steel, p, n, [(-1, 13), (1.4, 13), (2, 12), (2, 9)], 24)
            along = forward - n * forward.dot(n)
            panel(orange, p + n * 3.4, (17, 5, 4), 1.6, .8, along.normalized(), n.cross(along).normalized())
    # The trike's own lamp housing, shifted onto the bow.
    first = len(geometry.verts)
    trike.headlamp()
    for i in range(first, len(geometry.verts)):
        x, z, y = geometry.verts[i]
        geometry.verts[i] = (x, z + .134, y - .386)
    for s in sides:
        rod(alloy, (s * 150, 468, 1006), (s * 180, 468, 1006), 9, 1.5, 14)
        # Bull bar. Each side is one bend from the lower rail to the sill, swept up to clear the toe of a steep ramp.
        tube([(s * 178, 306, 1078), (s * 190, 392, 1156), (s * 204, 500, 1222), (s * 200, 606, 1176), (s * 178, 624, 1078)], 16, 62, orange)
        for y, z in ((306, 1086), (624, 1086)):
            weld(orange, (s * 179, y, z), forward, 16)
        # Amber position lamp at the widest point.
        panel(dark, (s * 224, 462, 1204), (20, 78, 26), 7, 2.5)
        panel(orange, (s * 224, 462, 1219), (13, 64, 6), 4, 2)
    for y, z in ((424, 1180), (484, 1213)):
        rod(orange, (-194, y, z), (194, y, z), 13, 1.5, 16)
        for s in sides:
            weld(orange, (s * 184, y, z), right, 13)
    ring = [V((0, 424, 1214)) + V((30 * cos(t), 0, 30 * sin(t))) for t in (i * tau / 28 for i in range(28))]
    sweep(steel, [[p + (p - V((0, 424, 1214))).normalized() * 8 * cos(k * tau / 10) + up * 8 * sin(k * tau / 10) for k in range(10)]
                  for p in ring], True)


def steering_box(a):
    """Rack housing on its saddles, ahead of the front axle and behind the rear one."""
    z = a * (AXLE + RACK.z)
    y = RACK.y
    rod(alloy, (-HOUSING, y, z), (HOUSING, y, z), 25, 3, 28)
    for s in sides:
        panel(alloy, (s * 92, y - 32, z), (30, 40, 54), 6, 3)
        for k in sides:
            cap(steel, (s * 92, y - 12, z + k * 32), up, 4)
        rod(alloy, (s * 92, y - 46, z), (s * 178, y - 78, z), 10, 1.5, 14)
    if a > 0:
        panel(alloy, (0, y + 18, z), (74, 56, 62), 14, 5)
        return
    # The rear rack is driven by its own motor and locks straight at speed.
    rod(dark, (-86, y - 2, z + 47), (62, y - 2, z + 47), 23, 3, 28)
    for x in range(-70, 50, 12):
        spin(alloy, (x, y - 2, z + 47), right, [(0, 22), (0, 26), (4, 26), (4, 22)], 28, True)
    panel(alloy, (74, y - 1, z + 22), (26, 58, 98), 12, 4)
    back = flat((0, y + 3, z - 25.6), right, up, -forward)
    panel(alloy, (0, y + 3, z - 14), (112, 34, 22), 6, 2)
    trike.placard(back, 0, 0, 100, 27, [("REAR STEER", 7), ("STAND CLEAR OF WHEELS", 5)], 1)


def side_panels():
    """Pressed ivory sides ahead of the cells and behind them, screwed to the tubes so a cell bay can be cleaned out."""
    for s in sides:
        # Creased like the trike's flank, so the upper half catches light from above.
        wall = Field(lambda z, y: V((s * (373 - (hypot(y - 432, 40) - 40) * (.44 if y > 432 else .60)), y, z)), (s, 0, 0), (0, 500))
        for a, b, ahead in ((160, 452, True), (-498, -292, False)):
            outline = fillet([(a, 334), (b - (34 if ahead else 0), 334), (b, 372), (b, 540 if ahead else 548), (b - 14, 556), (a, 556)]
                             if ahead else [(a, 380), (a + 40, 334), (b, 334), (b, 556), (a, 556)], 13, 26)
            fix = [(a + 14, 540), (b - 18, 540), (a + 14 if ahead else a + 50, 350), (b - 52 if ahead else b - 14, 350)]
            vents = [slot(z, 388, 58, 10, 62) for z in range(300, 401, 22)] if ahead else []
            skin(shell, wall, outline, trike.lands(fix) + vents, thick=3, roll=1.6, grid=26)
            trike.fixings(wall, fix)
        letter(dark, "08", wall, -386, 490, 92, .35, 0, s)
        letter(dark, "HELIOPAUSE", wall, 300, 516, 21, .35, 0, s)
        letter(dark, "SURFACE UTILITY", wall, 300, 498, 8.4, .35, 0, s)
        letter(orange, "DROVER", wall, 218, 460, 15, .35, 0, s)


# Driver's place

AXIS = (WHEEL - COLUMN).normalized()
OVER = AXIS.cross(right).normalized()
OVER = OVER if OVER.y > 0 else -OVER
PINION = V((0, RACK.y + 44, AXLE + RACK.z - 6))


def knuckle_joint(p, d):
    spin(alloy, p - d * 24, d, [(0, 14), (2, 18), (16, 18), (20, 13), (28, 13), (32, 18), (46, 18), (48, 14)], 20)
    for k in sides:
        spin(steel, p, right * k, [(0, 6), (20, 6)], 10)


def shaft():
    """Lower steering shaft between its two joints. Origin at the pinion."""
    d = COLUMN - PINION
    rod(steel, d * .04, d * .96, 11, 1.5, 18)
    n = d.normalized()
    for k in range(3):
        # Splined slip joint.
        spin(alloy, d * .55 + n * k * 13, n, [(0, 13), (1, 15), (10, 15), (11, 13)], 24)
    knuckle_joint(V((0, 0, 0)), n)


def steering_wheel():
    """An open wheel the visor can see over. It turns with everything above the upper joint."""
    at = lambda x, y, d=0: WHEEL + right * x + OVER * y + AXIS * d  # noqa: E731
    knuckle_joint(COLUMN, AXIS)
    rod(alloy, COLUMN + AXIS * 18, WHEEL - AXIS * 26, 17, 2, 22)
    # Open at the top, so nothing crosses the display.
    hose(rubber, bend([at(-150, 92), at(-164, -58), at(-104, -84), at(104, -84), at(164, -58), at(150, 92)], 40), 14, 14)
    for s in sides:
        tip = at(s * 150, 92)
        spin(orange, tip, (tip - at(s * 153, 60)).normalized(), [(-12, 14.8), (0, 15.6), (6, 14.6), (9, 9)], 20)
    skin(alloy, flat(at(0, 0, 3), right, OVER, AXIS), fillet([(-150, -10), (-52, -34), (-30, -72), (30, -72), (52, -34), (150, -10),
                                                              (150, 16), (44, 40), (-44, 40), (-150, 16)], 14, None, 4),
         [slot(s * 96, 4, 58, 15) for s in sides] + [slot(0, -56, 26, 11)], thick=7, roll=1.8)
    spin(alloy, at(0, 0), AXIS, [(0, 40), (8, 40), (18, 34), (20, 32)], 32)
    spin(orange, at(0, 0, 20), AXIS, [(-2, 26), (3, 26), (6, 20), (6, 3)], 28)
    letter(dark, "HORN", flat(at(0, 0, 26.4), right, OVER, AXIS), 0, 0, 9, .2)
    for i in range(6):
        t = (i + .5) * tau / 6
        cap(steel, at(33 * cos(t), 33 * sin(t), 11), AXIS, 2.8)
    # Wrapped grips and thumb switches.
    for s in sides:
        hose(cloth, [at(s * (164 - 14 * (y + 58) / 150), y) for y in (-36, -16, 4, 24, 44, 64)], 16.5, 16)
        panel(dark, at(s * 126, 28, 6), (30, 38, 18), 6, 2.5, right, OVER)
        for k in range(2):
            panel(orange if s > 0 and k else steel, at(s * 126, 36 - 17 * k, 16), (12, 10, 5), 3, 1.4, right, OVER)


def dash():
    """The housing round the live instrument panel, a switch rail on each side and the column's upper bearing."""
    tilt = radians(TILT)
    out, over = V((0, sin(tilt), -cos(tilt))), V((0, cos(tilt), sin(tilt)))
    front = flat(FACE + out * 3, right, over, out)
    panel(dark, FACE - out * 4, (221, 117, 8), 11, 3, right, over)
    panel(rubber, FACE - out * 10, (229, 125, 14), 14, 3, right, over)
    corners = [(x * 117, y * 65) for x in sides for y in sides]
    skin(alloy, front, box(0, 0, 256, 152, 13), [box(0, 0, 223, 119, 12)], thick=26, roll=1.8,
         pockets=[(round_(u, v, 5.2, 12), 2.8) for u, v in corners])
    for u, v in corners:
        screw(steel, front.lift(u, v, -.9), out, 3.8)
    # Sunshade folded round the top half, and the heatsink behind.
    sweep(shell, [[front.at(0, 0) + right * x + over * y + out * d for x, y in
                   ((-131, 6), (-131, 79), (131, 79), (131, 6), (128.4, 6), (128.4, 76.4), (-128.4, 76.4), (-128.4, 6))] for d in (-22, 24)])
    panel(dark, FACE - out * 33, (212, 118, 22), 14, 4, right, over)
    for i in range(15):
        panel(alloy, FACE - out * 46 + right * (i * 12 - 84), (3.2, 88, 16), 1.2, .5, right, over)
    for s in sides:
        panel(alloy, V((s * 88, 905, 478)), (9, 132, 40), 4, 2, right, up)
        # Switch rail to starboard, isolator to port.
        rail = V((s * 186, 866, 474))
        panel(shell, rail, (96, 50, 34), 8, 3, right, over)
        for x in (-41, 41):
            screw(steel, rail + right * x + over * 16 + out * 16.4, out, 2.6)
        rod(alloy, (s * 186, 850, 482), (s * 186, 830, 495), 8, 1, 12)
    rail = V((0, 866, 474))
    for i in range(4):
        p = rail + right * (156 + i * 20) + out * 17 - over * 4
        spin(steel, p, out, [(0, 7), (3, 7), (3, 4)], 14)
        rod(steel, p, p + out * 15 + over * (5 if i % 2 else -5), 2.8, .8, 10)
        letter(dark, ("LAMP", "BED", "BCN", "PWR")[i], flat(p, right, over, out), 0, 15, 5.6, .5)
    p = rail - right * 186 + out * 17
    spin(alloy, p, out, [(0, 19), (4, 19), (6, 16)], 28)
    panel(orange, p + out * 13, (34, 11, 16), 4, 2.5, (right + over * .6).normalized(), (over - right * .6).normalized())
    letter(dark, "ISOLATE", flat(p, right, over, out), -30, 0, 6, .5, 90)
    letter(dark, "ON", flat(p, right, over, out), 31, 0, 7, .5)
    # Upper bearing hangs from the column bar.
    c = COLUMN + AXIS * 46
    spin(dark, c - AXIS * 15, AXIS, [(0, 18), (0, 27), (3, 30), (27, 30), (30, 27), (30, 18)], 28, True)
    for s in sides:
        rod(alloy, c + right * s * 26 + up * 8, (s * 60, 830, 495), 8, 1, 12)


def seat_form():
    """The folded shell as a surface, by station from the front of the pan, metres across and depth of padding."""
    drawn = [(538, 150), (524, 100), (510, 40), (498, -30), (494, -100), (497, -170), (512, -232), (548, -274), (604, -300),
             (680, -330), (770, -372), (870, -412), (970, -440), (1060, -462), (1130, -478)]
    spine = []
    for y, z in drawn:
        # Drawn for a more upright back. Lay it down about the hips to suit the lower hoop.
        a = radians(RECLINE - 14) * max(0, min(1, (y - 500) / 120)) * (z < -200)
        y, z = y - 606, z + 120
        spine.append((HIP.y + y * cos(a) + z * sin(a), HIP.z + z * cos(a) - y * sin(a)))
    path = []
    for a, b in zip(spine, spine[1:]):
        path += [V((0, a[0] + (b[0] - a[0]) * k / 3, a[1] + (b[1] - a[1]) * k / 3)) for k in range(3)]
    path.append(V((0, *spine[-1])))
    smooth = path[:]
    for _ in range(6):
        smooth = [smooth[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(smooth, smooth[1:], smooth[2:])] + [smooth[-1]]
    total = len(smooth) - 1

    def station(i, depth):
        t = (smooth[min(i + 1, total)] - smooth[max(i - 1, 0)]).normalized()
        n = t.cross(right).normalized()
        n = -n if n.dot(V((0, 1, .55))) < 0 else n
        return smooth[i] + n * depth, n

    def width(i):
        k = i / total
        return 236 - 26 * max(0, (k - .55) / .45) ** 1.5 - 12 * max(0, .15 - k) / .15

    def rise(i, x, w):
        k = i / total
        wing = 88 * min(1, max(0, (k - .02) / .22)) * (1 - .30 * max(0, (k - .7) / .3))
        return .0005 * x * x + wing * max(0, (abs(x) - .60 * w) / (.40 * w)) ** 1.7

    def surface(i, x, depth):
        """A bolster turns the sheet inwards as it climbs."""
        w = width(i)
        p, n = station(i, 0)
        return p + right * (x - .32 * rise(i, x, w) * (1 if x > 0 else -1)) + n * (rise(i, x, w) + depth)

    return surface, width, total


def seat_shell():
    """Loose pads on the shell. The back is open where the suit's life pack sits."""
    surface, width, total = seat_form()

    def sheet(mat, first, last, lo, hi, thick, lift, crown=0):
        rings = []
        for i in range(first, last + 1):
            w = width(i)
            end = min(1, min(i - first, last - i) / 1.6 + .35)
            top, low = [], []
            for k in range(23):
                x = lo * w + (hi - lo) * w * k / 22
                e = min(1, .35 + 5 * min(x - lo * w, hi * w - x) / (abs(hi - lo) * w))
                top.append(surface(i, x, lift + (thick + crown) * e * end))
                low.append(surface(i, x, lift))
            rings.append(top + low[::-1])
        sweep(mat, rings)
    sheet(petrol, 0, total, -1, 1, 5, -34)
    for s in sides:
        hose(alloy, [surface(i, s * width(i), -31) for i in range(total + 1)], 5, 10)
        # Contrast stitching along the bolster of the thigh pad.
        for i in range(3, 18):
            a, b = surface(i, s * width(i) * .70, 3.4), surface(i + 1, s * width(i + 1) * .70, 3.4)
            rod(shell, a.lerp(b, .15), a.lerp(b, .72), 1.1, .3, 6)
    # Pads: thigh, hip, a deep roll for the small of the back under the life pack, and a pillar behind each shoulder.
    sheet(cloth, 1, 19, -.93, .93, 30, -27, 4)
    sheet(cloth, 20, 26, -.93, .93, 34, -27, 6)
    sheet(cloth, 27, 32, -.90, .90, 74, -27, 8)
    for s in sides:
        lo, hi = sorted((s * .75, s * .97))
        sheet(cloth, 33, total - 1, lo, hi, 88, -27, 4)
    sheet(rubber, 33, total - 1, -.70, .70, 5, -28)
    for i in range(4, 18, 3):
        hose(dark, [surface(i, width(i) * .56 * k / 8, 7) for k in range(-8, 9)], 2.6, 8)
    # Slider rails and feet.
    for s in sides:
        panel(alloy, (s * 150, 344, -5), (26, 32, 420), 5, 3)
        for z in (-172, 160):
            panel(alloy, (s * 150, 388, z), (34, 70, 44), 6, 3)
            bolt(steel, (s * 168, 378, z), (s, 0, 0), 6)
    # Headrest on its own bar, close behind the dome.
    tip = V((0, cos(radians(12)), -sin(radians(12))))
    panel(cloth, (0, 1214, -522), (204, 128, 54), 28, 11, right, tip)
    panel(alloy, (0, 1212, -553), (150, 84, 12), 8, 2, right, tip)
    for s in sides:
        panel(alloy, (s * 52, 1222, -578), (30, 40, 44), 5, 2)


LAP = V((246, 470, -190))                   # Where each half of the belt is bolted to the seat


def belt_loose():
    """The lap belt of an empty seat. Both halves lie open across the sides of the pan, buckle out."""
    surface, width, _ = seat_form()
    for s in sides:
        run = [surface(i, s * width(i) * k, 9) for i, k in ((15, .98), (14, .84), (12, .72), (10, .60), (8, .52), (6, .50))]
        path = flex([V((s * LAP.x, LAP.y, LAP.z)), *run], 6)
        ribbon(path, forward, 22)
        end, along = path[-1], (path[-1] - path[-3]).normalized()
        n = along.cross(right * s).normalized()
        n = n if n.y > 0 else -n
        panel(steel, end + along * 16 + n * 3, (44, 40, 8), 5, 2, along, n.cross(along))
        if s > 0:
            panel(orange, end + along * 14 + n * 8, (20, 20, 4), 3, 1.2, along, n.cross(along))


def belt_worn():
    """Fastened over the driver's hips, in the fold between belly and thighs, with its tail tucked under the port half."""
    over = V((0, -.55, .83))
    half = [LAP, V((226, 556, -166)), V((207, 640, -122)), V((176, 702, -72)), V((120, 731, -36)), V((52, 738, -24)), V((0, 739, -22))]
    for s in sides:
        ribbon(flex([V((s * p.x, p.y, p.z)) for p in half], 6), over, 22)
        # Length adjuster.
        q = V((s * 149, 719, -53))
        panel(steel, q + V((0, 2, 2)), (30, 50, 6), 4, 1.6, (V((s * 120, 731, -36)) - V((s * 176, 702, -72))).normalized(), -over)
    n = V((0, .83, .55))
    ribbon(flex([p + n * 4 - over * 6 for p in (V((-30, 738, -24)), V((-110, 733, -35)), V((-168, 710, -62)))], 5), over, 20)
    panel(steel, half[-1] + n * 7, (74, 52, 12), 7, 2.5, right, -over)
    panel(orange, half[-1] + n * 14 + right * 10, (34, 30, 5), 5, 1.6, right, -over)
    bar(dark, half[-1] + n * 14 - right * 24, (4, 36, 1.6), right, -over)


def ribbon(path, wide, half, mat=web, thick=1.4):
    """Flat webbing. Wide is the way its face lies across the path."""
    rings = []
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(0, i - 1)]).normalized()
        w = (wide - t * wide.dot(t)).normalized()
        n = t.cross(w)
        rings.append([p + n * h + w * x for h, x in ((-thick, -half), (thick, -half), (thick, half), (-thick, half))])
    sweep(mat, rings)


def cells():
    """Cradle plates tie each drawer between the rails."""
    for s in sides:
        for z in (-200, 200):
            skin(alloy, flat((s * CELL.x, CELL.y, CELL.z + z), right * s, up, forward), fillet(
                [(-88, -112), (-62, -124), (56, -92), (64, 78), (-10, 134), (-46, 134), (-66, 76)], 12),
                [slot(-6, -20, 70, 26, 90), round_(-6, 60, 14, 20)], thick=6, roll=1.4)
        panel(alloy, (s * (CELL.x - 4), CELL.y - 96, CELL.z), (104, 8, 396), 3, 1.5)
        letter(shell, "CELL " + ("1" if s < 0 else "2"), flat((s * 347.4, 576, CELL.z), forward, up, (s, 0, 0)), 0, 0, 15, .4, 0, s)
        # High voltage lead to the inverter.
        trike.plug(V((s * 262, 444, CELL.z - 120)), (-s, 0, 0), 9)
        hose(orange, flex([(s * 222, 444, CELL.z - 120), (s * 212, 432, CELL.z - 160), (s * 236, 372, -290), (s * 250, 358, -350),
                           (s * 250, 358, -500), (s * 200, 366, -590), (s * 130, 400, -650), (s * 120, 420, -672)]), 7.5, 12)
        # Two leads in one stack, clipped to the lower rail.
        for z in (-370, -490, 230):
            panel(rubber, (s * 250, 347, z), (24, 44, 14), 8, 2)
            panel(steel, (s * 250, 347, z), (27, 47, 9), 9, 1.5)
            panel(steel, (s * 262, 328, z), (26, 5, 14), 2, 1)


# Working end

def powerpack():
    """Inverter and coolant between the rear wishbones, stepped up over the rear rack and lifted out through the bed."""
    loft(petrol, [(-872, 456, 268, 214, 20), (-860, 456, 292, 238, 26), (-668, 456, 292, 238, 26), (-656, 456, 268, 214, 20)])
    loft(petrol, [(-1064, 503, 268, 128, 18), (-1052, 503, 292, 146, 22), (-850, 503, 292, 146, 22)])
    for i in range(8):
        panel(alloy, (0, 456, -684 - i * 23), (322, 206, 6), 12, 1.4)
    for i in range(8):
        panel(alloy, (0, 503, -884 - i * 23), (318, 132, 6), 12, 1.4)
    back = flat((0, 503, -1068), right, up, -forward)
    skin(alloy, back, box(0, 0, 262, 124, 12), [round_(s * 66, 0, 46, 40) for s in sides], thick=8, roll=2)
    letter(dark, "96 V", back, 0, 46, 11, .35)
    for s in sides:
        o = back.at(s * 66, 0)
        spin(dark, o + forward * 3, forward, [(0, 46), (24, 46)], 32)
        for i in range(9):
            t = i * tau / 9
            d = right * cos(t) + up * sin(t)
            bar(rubber, o + d * 27 + forward * 8, (38, 13, 3), d, (d.cross(forward) + forward * .6).normalized())
        spin(alloy, o - forward, -forward, [(-8, 13), (0, 13), (3, 10)], 24)
        for r in (28, 45):
            hose(steel, [o - forward * 8 + r * (right * cos(i * tau / 30) + up * sin(i * tau / 30)) for i in range(31)], 1.8, 6)
        for i in range(3):
            t = i * tau / 3 + .5
            rod(steel, o - forward * 8, o - forward * 8 + 45 * (right * cos(t) + up * sin(t)), 1.8, .4, 6)
        # Orange leads fan out to the four hub motors along the lower rails.
        for a in sides:
            start = V((s * 146, 500 - 40 * (a > 0), -700 - 40 * (a > 0)))
            trike.plug(start, (s, 0, 0), 9)
            path = [start + right * s * 42] + ([V((s * x, y, z)) for x, y, z in (
                (206, 452, -690), (236, 366, -600), (250, 338, -500), (250, 338, -350), (250, 338, 0), (250, 338, 300), (250, 338, 440),
                (210, 350, 600), (212, 366, 742))] if a > 0 else [V((s * 214, 512, -712)), V((s * 212, 440, -770))])
            hose(orange, flex(path + [pigtail(s, a)]), 7.5, 12)
            spin(rubber, pigtail(s, a) - right * s * 6, right * s, [(0, 10), (2, 12), (14, 12), (18, 9)], 16)


def pigtail(s, a):
    return V((s * PIGTAIL.x, PIGTAIL.y, a * (AXLE + PIGTAIL.z)))


PIGTAIL = V((210, 376, -62))    # Where a hub motor's lead leaves the frame, about its axle


def bed():
    """Flat tray between the wheels. The receivers are the trike's, so a case drops onto either machine."""
    mid, long = (BED_LO + BED_HI) / 2, BED_HI - BED_LO
    top = flat((0, BED_Y, mid), right, forward, up)
    pattern = [slot(s * x, z, 58, 13, 90, 4) for s in sides for x in (300, 342) for z in range(-220, 221, 88)]
    skin(shell, top, box(0, 0, 2 * BED_W, long, 26, None, 5), pattern, thick=24, roll=3.5)
    for z in (-235, 0, 235):
        panel(alloy, (0, BED_Y - 34, mid + z), (2 * BED_W - 40, 24, 40), 6, 2.5)
    for s in sides:
        # Slotted side rails take a strap hook every 60 mm and stop a loose box at the wheel.
        rail = flat((s * (BED_W + 2), 0, 0), forward, up, (s, 0, 0))
        a, b = BED_LO + 6, BED_HI - 6
        skin(alloy, rail, fillet([(a, 664), (b, 664), (b, 742), (b - 14, 756), (a + 14, 756), (a, 742)], 9),
             [slot(z, 734, 40, 15) for z in range(a + 40, b - 20, 60)] + [round_(z, 684, 5, 12) for z in range(a + 30, b, 88)], thick=5, roll=1.3)
        for z in range(a + 30, b, 88):
            cap(steel, rail.at(z, 684), (s, 0, 0), 4.4)
        hose(orange, [(s * (BED_W + 1), 757, b - 10), (s * (BED_W + 1), 757, a + 10)], 5.5, 10)
        letter(shell, "NO STEP", rail, b - 60, 708, 13, .4, 0, s)
        # Tail lamp under each corner: red marker and stop lamp, then the reversing lamp.
        o = V((s * 294, 640, -1238))
        panel(dark, o, (190, 52, 34), 15, 5)
        panel(brake, o - forward * 17 - right * s * 20, (128, 32, 8), 8, 2.5)
        for i in range(18):
            bar(brake, o + V((i * 6.6 - 56.1 - s * 20, 0, -21.4)), (3.6, 25, 3.4), right, up, .8)
        panel(reverse, o + right * s * 68 - forward * 17, (30, 32, 8), 7, 2.5)
        skin(alloy, flat(o - forward * 18, right, up, -forward), box(0, 0, 182, 46, 14), [box(0, 0, 170, 35, 9)], thick=5, roll=1.4)
        for z in (BED_LO + 46, BED_HI - 46):
            eye = V((s * 356, BED_Y + 3, z))
            panel(steel, eye, (42, 42, 6), 7, 1.8, right, forward)
            hose(steel, [eye + V((15 * cos(t), 15 * sin(t) + 2, 0)) for t in (i * pi / 14 for i in range(15))], 4, 10)
            for k in sides:
                screw(steel, eye + V((k * 14, 3, 14)), up, 3)
    # Low bulkhead: expanded mesh keeps a sliding case out of the seat.
    head = flat((0, 0, BED_HI + 2), right, up, forward)
    holes = [fillet([(x - 26, y), (x, y - 15), (x + 26, y), (x, y + 15)], 3) for j, y in enumerate(range(724, 880, 38))
             for x in [k * 66 + (33 if j % 2 else 0) for k in range(-6, 6 + (j % 2 == 0))] if abs(x) < 350]
    skin(alloy, head, fillet([(-382, 668), (382, 668), (382, 860), (356, 902), (-356, 902), (-382, 860)], 16, 40), holes, thick=4, roll=1.2)
    for z, mark in zip(RECEIVERS, "AB"):
        for s in sides:
            panel(steel, (s * 158, BED_Y + 14, z), (108, 28, 214), 9, 3)
            panel(rubber, (s * 158, BED_Y + 31, z), (92, 10, 200), 4, 2)
            for i in range(9):
                panel(rubber, (s * 158, BED_Y + 33.4, z + (i - 4) * 21), (86, 5.2, 11), 2, 1)
            for k in sides:
                at = V((s * CLAMP.x, CLAMP.y, z + k * 88))
                panel(alloy, at - up * 45, (30, 24, 74), 7, 3)
                rod(steel, at - forward * 38, at + forward * 38, 5.5, 1, 10)
                for e in sides:
                    panel(alloy, at + V((0, -17, e * 33)), (26, 58, 6), 9, 1.5, right, up)
        letter(dark, "RECEIVER " + mark, top, 0, z - mid + 62, 17, .4)
        letter(orange, "MAX 60 kg", top, 0, z - mid - 74, 15, .4)
    # Tail beam with plate and two recovery hooks.
    panel(alloy, (0, 634, -1236), (250, 58, 18), 9, 3)
    trike.placard(flat((0, 634, -1245.6), right, up, -forward), 0, 0, 96, 46, [("SR-08", 17), ("REG. SOUNDER", 6)], 1)
    for s in sides:
        hook = V((s * 92, 634, -1246))
        for x in (-14, 14):
            bolt(steel, hook + right * x, -forward, 5)
        hose(orange, bend([hook, hook + V((0, 0, -26)), hook + V((0, 30, -26)), hook + V((0, 30, -6))], 14), 7, 10)
        rod(petrol, (s * 184, 622, -1088), (s * 112, 634, -1228), 11, 1.5, 12)


def clamps():
    """Both over-centre levers on one side of a receiver, shut. Origin on their pin, starboard side."""
    for k in sides:
        rod(steel, (0, 0, k * 88 - 22), (0, 0, k * 88 + 22), 9, 1.5, 14)
        panel(alloy, (-11, 14, k * 88), (7, 44, 26), 3, 1.5)
        panel(orange, (13, 24, k * 88), (12, 60, 36), 5, 2.5)
        panel(alloy, (1, 30, k * 88), (22, 10, 22), 3, 1.5)
        for i in range(4):
            panel(orange, (19.4, 24 + i * 8, k * 88), (26, 3, 2.4), 1, .5, forward, up)


def straps():
    """Two ratchet straps over a locked case, hooked to both side rails. Origin on the bed under its centre."""
    lid, hook = 36 + 180 + 93, 44
    w = BED_W + 2
    path = bend([V((s * x, y, 0)) for s, run in ((-1, 1), (1, -1)) for x, y in ((w - 10, hook + 8), (238, lid - 14), (216, lid + 2))[::run]], 20)
    for z in (-78, 78):
        ribbon([p + forward * z for p in path], forward, 19)
        for s in sides:
            tip = V((s * w, hook - 2, z))
            hose(steel, bend([tip + V((-s * 18, 16, 0)), tip + V((-s * 8, 2, 0)), tip + V((s * 9, 0, 0)), tip + V((s * 9, 16, 0))], 6), 4, 10)
            panel(steel, tip + V((-s * 19, 20, 0)), (14, 5, 44), 2, 1, V((s * .6, -.8, 0)).normalized(), V((s * .8, .6, 0)).normalized())
        # Ratchet on the starboard fall.
        a, b = V((238, lid - 14, z)), V((w - 10, hook + 8, z))
        d = (b - a).normalized()
        n = V((-d.y, d.x, 0))
        o = a.lerp(b, .40) + n * 9
        for k in sides:
            panel(steel, o + forward * k * 24, (84, 18, 4), 6, 1, d, n)
        rod(steel, o - forward * 28 + d * 14, o + forward * 28 + d * 14, 8, 1, 14)
        panel(orange, o - d * 14 + n * 9, (52, 6, 38), 2.4, 1.2, d, n)
        rod(rubber, o - d * 42 + n * 9 - forward * 25, o - d * 42 + n * 9 + forward * 25, 6, 1.5, 14)


def bottles():
    """The trike's two bottles, one behind each shoulder. They share one line, with the suit's swivel to starboard."""
    for s in sides:
        o = V((s * AIR.x, AIR.y, AIR.z))
        trike.bottle(o, s)
        for y in (400, 566):
            t = (y + 343 - 576) / 434
            x, z = 330 + 6 * min(1, t), -544 - 40 * min(1, t)
            rod(alloy, (s * x, y + 343, z), (o.x, y + 343, o.z), 13, 2, 14)
            spin(rubber, o + up * y, up, [(0, 63), (0, 69.4), (27, 69.4), (27, 63)], 40, True)
            spin(steel, o + up * y, up, [(4, 69), (4, 71.4), (5, 72), (22, 72), (23, 71.4), (23, 69)], 40, True)
            spin(alloy, V((s * x, y + 330, z)), up, [(0, 19), (0, 26), (26, 26), (26, 19)], 24, True)
        trike.bottle_valve(o, s)
    # Behind the hoop and ahead of the first case.
    y = AIR.y + 724
    hose(steel, bend([(-AIR.x, y, AIR.z), (-AIR.x, y, -633), (AIR.x, y, -633), (AIR.x, y, AIR.z)], 24), 10, 14)
    for x in (-150, 150):
        trike.clip((x, y, -633), right, 10, up)
        panel(alloy, (x, y - 26, -611), (24, 34, 56), 5, 2)
    trike.swivel(AIR.x, AIR.z, AIR.y + 729, RINGS)


def inlet():
    """Shelf on the starboard sill for the hold's service line. TrikeService builds the fitting that stands on it."""
    x, y, z = INLET
    panel(alloy, (x, y - 155, z), (178, 10, 96), 4, 2)
    for k in sides:
        sweep(alloy, [[V((a, b, z + k * 34 + e)) for a, b in ((322, 566), (346, 572), (x + 60, y - 160), (322, y - 160))] for e in (-3, 3)])
        for a in (-68, 68):
            bolt(steel, V((x + a, y - 150, z + k * 38)), up, 4.4)
    # Air climbs to the starboard bottle. The charging lead dives behind the side panel to the inverter.
    hose(rubber, flex([(x + 64, y - 150, z - 30), (x + 96, y - 110, z - 46), (AIR.x + 96, 800, AIR.z + 40), (AIR.x + 90, 980, AIR.z + 26),
                       (AIR.x + 40, AIR.y + 712, AIR.z)]), 6, 12)
    hose(orange, flex([(x - 30, y - 158, z), (x - 34, 560, z - 6), (300, 500, z - 40), (262, 420, -470), (250, 372, -540)]), 7.5, 12)


def light_bar():
    """Work lamps look both ways from under the hoop, where dust and hands seldom reach."""
    y, z = 1575, -651
    panel(dark, (0, y, z), (316, 42, 50), 12, 5)
    for i in range(23):
        panel(alloy, ((i - 11) * 12.5, y + 22, z), (3, 7, 40), 1, .5, right, up)
    for s in sides:
        spin(alloy, (s * 128, 1616, z - 4), right, [(-13, 21), (-13, 26), (13, 26), (13, 21)], 24, True)
        panel(alloy, (s * 128, 1600, z - 3), (26, 26, 36), 5, 2)
        for a in sides:
            f = forward * a
            for x in (74, 118):
                o = V((s * x, y, z)) + f * 24
                spin(steel, o, f, [(-2, 17), (3, 18), (4, 17), (4, 15), (1, 14)], 24)
                spin(lamp, o, f, [(0, 14.6), (3, 12), (4, 3)], 20)
    for a in sides:
        panel(orange, V((0, y, z)) + forward * a * 25, (74, 24, 7), 6, 2.4)
        for i in range(9):
            bar(orange, V(((i - 4) * 7.4, y, z)) + forward * a * 29, (3.6, 18, 2.4), right, up, .5)
    # Whip aerial with its spring foot.
    p = V((-300, 1400, -628))
    panel(alloy, p + right * 16, (40, 30, 26), 6, 2)
    coil(steel, p + V((-4, 12, 0)), p + V((-5, 58, -1)), 7, 1.8, 6, 7, 12)
    hose(dark, [p + V((-5 - i * i * .10, 54 + i * 25, -1 - i * i * .3)) for i in range(11)], [2.4 - .13 * i for i in range(11)], 7)


def pedal(s):
    """Floor-hinged plate under the sole. Drive to starboard, brake to port. Origin on the hinge."""
    c = TOE * 122 + SOLE * 3
    panel(alloy, c, (100, 206, 8), 12, 2, right, TOE)
    for k in sides:
        panel(alloy, right * k * 22 + TOE * 14, (9, 40, 7), 3, 1.4, right, TOE)
    for i in range(7):
        panel(rubber if s > 0 else steel, c + SOLE * 4 + TOE * (i * 27 - 74), (86, 9, 4), 1.8, 1, right, TOE)
    rod(steel, right * -60, right * 60, 6, 1, 14)
    letter(shell, "DRIVE" if s > 0 else "BRAKE", flat(c + SOLE * 4 - TOE * 90, right, TOE, SOLE), 0, 0, 10, .3)


def pedal_feet():
    """Hinge lugs on the floor, with a return spring wound round each pin."""
    for s in sides:
        for k in sides:
            panel(alloy, (s * HEEL.x + k * 57, HEEL.y - 1, HEEL.z), (26, 26, 6), 4, 1.4, forward, up)
            coil(steel, V((s * HEEL.x + k * 33, HEEL.y, HEEL.z)), V((s * HEEL.x + k * 52, HEEL.y, HEEL.z)), 8.6, 1.3, 3, 6, 12)


# What the game loads, in this order, with the pivot of each part in its own drawing.
O = V((0, 0, 0))
STATIC = {
    "Frame": lambda: (frame(), nose(), side_panels(), steering_box(1)),
    "Cockpit": lambda: (dash(), seat_shell(), cells(), pedal_feet()),
    "Bed": lambda: (bed(), powerpack(), steering_box(-1), bottles(), inlet(), light_bar()),
}
MOVING = {
    "Steering wheel": (steering_wheel, WHEEL), "Shaft": (shaft, O), "Drive pedal": (lambda: pedal(1), O), "Brake pedal": (lambda: pedal(-1), O),
    "Lower arm": (lower_arm, LOW_IN), "Upper arm": (upper_arm, UP_IN), "Upright": (upright, LOW_OUT), "Mudguard": (mudguard, V((TRACK, HUB, 0))),
    "Damper body": (damper_body, O), "Damper rod": (damper_rod, O), "Damper spring": (lambda: shock_spring("middle"), up * (PERCH + seat(WIRE))),
    "Tie rod": (tie_rod, O), "Rack end": (rack_end, O), "Gaiter": (gaiter, O), "Clamps": (clamps, O), "Straps": (straps, O),
    "Belt loose": (belt_loose, O), "Belt worn": (belt_worn, O),
    "Drive wheel": (trike.drive_wheel, O),
}


def lead(line, knuckle):
    """Sprung loop from the frame to one upright: the motor's orange lead, and a brake line above it. DroverModel draws the same curve."""
    lift = up * 16 * line
    a, d = PIGTAIL + lift, knuckle @ (GLAND + lift * .8)
    b, c = a + V((70, 8, -40)), d + knuckle.to_3x3() @ V((-30, 10, -112))
    return [a * (1 - t) ** 3 + b * 3 * t * (1 - t) ** 2 + c * 3 * t * t * (1 - t) + d * t ** 3 for t in (i / 14 for i in range(15))]


def knee():
    """Where a thigh of 391 mm and a shin of 316 mm meet, bent up and a little outwards."""
    hip = HIP + right * 114
    span, a, b = ANKLE - hip, 391, 316
    d = span.length
    along = (a * a - b * b + d * d) / (2 * d)
    pole = V((.30, 1, .1))
    side = (pole - span / d * pole.dot(span / d)).normalized()
    return hip + span / d * along + side * (a * a - along * along) ** .5


def check(part):
    """No part may touch another through full travel, lock and swing. Joints are meant to meet, so faces round one are left out."""
    import numpy as np
    clash = []

    def cloud(name):
        mesh = part[name].data
        mesh.calc_loop_triangles()
        p, f = np.empty(len(mesh.vertices) * 3), np.empty(len(mesh.loop_triangles) * 3, int)
        mesh.vertices.foreach_get("co", p)
        mesh.loop_triangles.foreach_get("vertices", f)
        return p.reshape(-1, 3)[:, (0, 2, 1)] * 1000, f.reshape(-1, 3)

    def sketch(draw):
        """A quick solid that is not exported."""
        draw()
        p = np.array(geometry.verts)[:, (0, 2, 1)] * 1000
        f = np.array([(q[0], q[i], q[i + 1]) for q in geometry.faces for i in range(1, len(q) - 1)])
        for queue in (geometry.verts, geometry.faces, geometry.slots, geometry.solid):
            queue.clear()
        return p, f

    def near(p, spots):
        """Within a radius of a point, or of a line through it along the wishbone pins."""
        hit = np.zeros(len(p), bool)
        for spot, r, *along in spots:
            d = np.abs(p) - np.abs(np.array(spot)) if along else p - np.array(spot)
            hit |= (np.linalg.norm(d[:, :2], axis=1) < r) & (np.abs(d[:, 2]) < 200) if along else np.linalg.norm(d, axis=1) < r
        return hit

    def tree(shape, matrix=Matrix(), skip=()):
        p, f = shape
        m = np.array(matrix)
        p = p @ m[:3, :3].T + m[:3, 3]
        if skip:
            f = f[~near(p, skip)[f].all(1)]
        return BVHTree.FromPolygons(p.tolist(), f.tolist()), p, f

    def apart(a, b, *where):
        for i, k in a[0].overlap(b[0])[:1]:
            # The smaller of the two faces says best where.
            face = min((a[1][a[2][i]], b[1][b[2][k]]), key=lambda q: np.ptp(q, 0).sum())
            clash.append((*where, "at %.0f %.0f %.0f" % tuple(face.mean(0))))
    shapes = {name: cloud(name) for name in part}
    fixed = {name: shapes[name] for name in STATIC}
    import fuel_cell  # Imported here because it sets its own finishes, and the export is done.
    for s, name in zip(sides, ("Port cell", "Starboard cell")):
        fuel_cell.receiver()
        p, f = sketch(lambda: None)
        fixed[name] = (p @ np.array(Matrix.Rotation(radians(-90 * s), 3, "Y")).T + np.array((s * CELL.x, CELL.y, CELL.z)), f)
    pins = [((*(pin + forward * AXLE),), r, 1) for pin, r in ((LOW_IN, 44), (UP_IN, 40), (SHOCK_TOP, 46))]
    whole = {name: tree(shape) for name, shape in fixed.items()}
    body = {name: tree(shape, skip=pins) for name, shape in fixed.items()}

    # Corners. The pairs within one are the same on all four, and only the mudguard hangs two ways.
    rises = (-DROOP, 0, 45, 90, 135, BUMP)
    for steer in [k * 6 for k in range(-6, 7)] + [-LOCK * REAR, LOCK * REAR]:
        for rise in rises:
            p = pose(rise, steer)
            hub, foot, lean = p["hub"], p["foot"], up.rotation_difference(SHOCK_TOP - p["foot"]).to_matrix().to_4x4()
            low, high = p["knuckle"] @ LOW_OUT, p["knuckle"] @ UP_OUT
            pinned = [(q, r) for q, r in ((low, 60), (high, 60), (foot, 60))] + [(LOW_IN, 44, 1), (UP_IN, 40, 1), (SHOCK_TOP, 46, 1)]
            stub = [(hub + p["knuckle"].to_3x3() @ (right * -x), 64) for x in (100, 125, 150)]
            rod_ = Matrix.Translation(p["rack"]) @ right.rotation_difference(p["tie"] - p["rack"]).to_matrix().to_4x4()
            squeeze = ((SHOCK_TOP - foot).length - REST) / (REST - COLLAR - PERCH - 2 * seat(WIRE)) + 1
            spring = Matrix.Translation(foot) @ lean @ Matrix.Translation(up * (PERCH + seat(WIRE))) @ \
                Matrix.Diagonal((1, squeeze, 1, 1)) @ Matrix.Translation(-up * (PERCH + seat(WIRE)))
            stretch = (p["rack"].x - BALL - HOUSING) / (RACK.x - BALL - HOUSING)
            turned = Matrix.Translation((TRACK, HUB, 0)) @ Matrix.Diagonal((1, 1, -1, 1)) @ Matrix.Translation((-TRACK, -HUB, 0))
            ends = [(p["tie"], 44), (p["rack"], 60)]
            placed = {
                "Lower arm": (p["lower"], pinned), "Upper arm": (p["upper"], pinned), "Upright": (p["knuckle"], pinned + stub + ends),
                "Mudguard": (p["knuckle"], ()), "Rear mudguard": (p["knuckle"] @ turned, ()),
                "Drive wheel": (p["knuckle"] @ Matrix.Translation((TRACK, HUB, 0)), stub),
                "Damper body": (Matrix.Translation(SHOCK_TOP) @ lean, pinned), "Damper rod": (Matrix.Translation(foot) @ lean, pinned),
                "Damper spring": (spring, ()), "Tie rod": (rod_, ends),
                "Gaiter": (Matrix.Translation((HOUSING, RACK.y, RACK.z)) @ Matrix.Diagonal((stretch, 1, 1, 1)), ends + [((HOUSING, RACK.y, RACK.z), 32)]),
            }
            shapes["Rear mudguard"] = shapes["Mudguard"]
            made = {name: tree(shapes[name], m, skip) for name, (m, skip) in placed.items()}
            for i, name in enumerate(("Motor lead", "Brake line")):
                path = lead(i, p["knuckle"])
                made[name] = tree(sketch(lambda: hose(orange, path, 4 if i else 7.5, 8)), Matrix(), [(path[0], 40), (path[-1], 46)])
            names = [n for n in made if abs(steer) == LOCK * REAR or n != "Rear mudguard"]
            family = {"Damper body", "Damper rod", "Damper spring"}
            for i, a in enumerate(names):
                for b in names[i + 1:]:
                    if {a, b} <= family or {a, b} == {"Mudguard", "Rear mudguard"} or {a, b} == {"Motor lead", "Brake line"} or \
                            {a, b} in ({"Upright", "Mudguard"}, {"Upright", "Rear mudguard"}):
                        continue
                    apart(made[a], made[b], a, b, "rise", rise, "steer", steer)
            for a in sides:
                if a < 0 and abs(steer) > LOCK * REAR + .1:
                    continue
                for s in sides:
                    seen = Matrix.Diagonal((s, 1, a, 1)) @ Matrix.Translation((0, 0, AXLE))
                    for name, (m, skip) in placed.items():
                        if name == ("Mudguard" if a < 0 else "Rear mudguard"):
                            continue
                        spots = [(seen @ V(q[0]), *q[1:]) for q in skip]
                        moved = tree(shapes[name], seen @ m, spots)
                        for other, still in (body if name in ("Lower arm", "Upper arm", *family) else whole).items():
                            if name == "Gaiter" and other in ("Frame", "Bed"):
                                still = tree(fixed[other], skip=[(seen @ V((HOUSING, RACK.y, RACK.z)), 40)])
                            apart(moved, still, name, other, "corner", s, a, "rise", rise, "steer", steer)
                    for i in range(2):
                        path = [seen @ q for q in lead(i, p["knuckle"])]
                        moved = tree(sketch(lambda: hose(orange, path, 4 if i else 7.5, 8)), Matrix(), [(path[0], 40)])
                        for other, still in whole.items():
                            apart(moved, still, "Lead", other, "corner", s, a, "rise", rise, "steer", steer)
            if steer in (0, LOCK) and rise in (-DROOP, 0, BUMP):
                print("POSE rise %4d steer %3d camber %+.1f damper %.0f rack %.1f hub %s" % (
                    rise, steer, p["camber"], (SHOCK_TOP - foot).length, p["rack"].x, [round(c) for c in hub]))

    # The driver's place. Legs are two capsules a side.
    legs = {}
    for s in sides:
        hip, bend_, ankle = (V((s * q.x, q.y, q.z)) for q in (HIP + right * 114, knee(), ANKLE))
        legs[s] = tree(sketch(lambda: (rod(cloth, hip, bend_, 84, 20, 20), rod(cloth, bend_, ankle, 68, 20, 20))))
    print("SEAT hip %s knee %s ankle %s" % tuple([round(c) for c in q] for q in (HIP + right * 114, knee(), ANKLE)))
    collar = [(COLUMN, 60), (COLUMN + AXIS * 60, 60)]
    for turn in range(-round(LOCK * RATIO), round(LOCK * RATIO) + 1, 6):
        wheel = tree(shapes["Steering wheel"], about(WHEEL, radians(turn), AXIS), collar)
        for name, still in whole.items():
            apart(wheel, still, "Steering wheel", name, "turn", turn)
        for s in sides:
            apart(wheel, legs[s], "Steering wheel", "leg", s, "turn", turn)
    shaft_ = tree(shapes["Shaft"], Matrix.Translation(PINION), [(PINION, 60)])
    for name, still in whole.items():
        apart(shaft_, still, "Shaft", name)
    for s in sides:
        apart(shaft_, legs[s], "Shaft", "leg", s)
        apart(legs[s], tree(fixed["Frame"]), "Leg", "Frame", s)
        apart(legs[s], tree(fixed["Cockpit"], skip=[(HIP + right * s * 114, 260)]), "Leg", "Cockpit", s)
        for push in (0, STROKE):
            hinge = V((s * HEEL.x, HEEL.y, HEEL.z))
            plate = tree(shapes["Drive pedal" if s > 0 else "Brake pedal"], Matrix.Translation(hinge) @ Matrix.Rotation(radians(push), 4, "X"),
                         [(hinge + right * k, 24) for k in range(-60, 61, 20)])
            for name, still in whole.items():
                apart(plate, still, "Pedal", name, s, push)
            apart(plate, shaft_, "Pedal", "Shaft", s, push)

    # The bed. A case stands on its pads and touches nothing else.
    for z in RECEIVERS:
        crate = tree(sketch(lambda: panel(shell, (0, BED_Y + 216.5, z), (460, 360, 260), 30, 8, right, up)))
        belts = tree(shapes["Straps"], Matrix.Translation((0, BED_Y, z)))
        for name, still in whole.items():
            apart(crate, still, "Case", name, z)
            apart(tree(shapes["Straps"], Matrix.Translation((0, BED_Y, z)), [(V((s * (BED_W + 2), BED_Y + 44, z + k)), 60) for s in sides for k in (-78, 78)]),
                  still, "Straps", name, z)
        for s in sides:
            for open_ in (0, 100):
                lever = tree(shapes["Clamps"], Matrix.Diagonal((s, 1, 1, 1)) @ Matrix.Translation(CLAMP + forward * z) @
                             Matrix.Rotation(radians(-open_), 4, "Z"), [(V((CLAMP.x * s, CLAMP.y, z + k + e)), 15) for k in (-88, 88) for e in range(-24, 25, 6)])
                for name, still in whole.items():
                    apart(lever, still, "Clamps", name, z, open_)
                apart(lever, crate, "Clamps", "case", z, open_)
                if not open_:
                    apart(lever, belts, "Clamps", "straps", z)

    # The dome stays under a straight line from the hoop to the dash hoop.
    a, b = V((0, HOOP[-1][1], HOOP[-1][2])), V((0, DASH[-1][1], DASH[-1][2]))
    n = V((0, (b - a).z, (a - b).y)).normalized()
    q = radians(-RECLINE)
    dome = HIP + V((0, 663 * cos(q) - 4 * sin(q), 663 * sin(q) + 4 * cos(q)))
    axes = V((0, cos(q), sin(q))), V((0, -sin(q), cos(q)))
    room = (a - dome).dot(n) + 18 - hypot(213.5 * axes[0].dot(n), 165 * axes[1].dot(n))
    eye = HIP + V((0, 710 * cos(q) - 14 * sin(q), 710 * sin(q) + 14 * cos(q)))
    print("EYE %s, dome clears the line from hoop to dash by %.0f mm" % ([round(c) for c in eye], room))
    if room < 5:
        clash.append(("Dome", "hoop line", round(room)))
    low, high = (tuple(int(k) for k in f([f(shapes[n][0], 0) for n in STATIC], 0)) for f in (np.min, np.max))
    print("SIZE", low, high)
    if not (abs(low[0]) < 640 and low[1] > 270 and low[2] > -1290 and high[1] < 1725 and high[2] < 1290):
        clash.append(("Outside its envelope", "", low, high))
    seen = {}
    for hit in clash:
        seen.setdefault(hit[:2], []).append(hit)
    for pair, hits in seen.items():
        print("CLASH", *pair, len(hits), *hits[0][2:], "|", *hits[-1][2:])
    return not clash


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    stream, part, table = io.BytesIO(), {}, {}
    stream.write(b"DRV3")
    metres = lambda *points: stream.write(b"".join(pack("<3f", *(c * .001 for c in p)) for p in points))  # noqa: E731
    # DroverKit reads these in the same order.
    metres(V((TRACK, HUB, AXLE)), LOW_IN, LOW_OUT, UP_IN, UP_OUT, SHOCK_LOW, SHOCK_TOP, TIE, RACK, PIGTAIL, GLAND,
           WHEEL, COLUMN, PINION, HEEL, ANKLE, V((CLAMP.x, CLAMP.y, BED_Y)), V((DROOP, BUMP, HOUSING)),
           V((RACK.x - BALL - HOUSING, PERCH + seat(WIRE), REST - COLLAR - PERCH - 2 * seat(WIRE))), V((BALL, REST, 0)),
           V((AIR.x, AIR.y + 729 + 9 * RINGS + 154, AIR.z)))
    stream.write(pack(f"<5f{len(SLACK)}f", LOCK, REAR, RATIO, PITCH, STROKE, *SLACK))
    for name, (draw, origin) in {**{k: (v, O) for k, v in STATIC.items()}, **MOVING}.items():
        table[name] = []
        for level, slack in enumerate(SLACK):
            coarse(slack, (lamp, brake))
            draw()
            if slack > 10:
                geometry.slots[:] = [FOLD.get(k, k) for k in geometry.slots]
            if not geometry.verts:
                stream.write(pack("<II", 0, 0))
                table[name].append(0)
                continue
            obj = trike.export(stream, f"{name} {level}", tuple(k * .001 for k in origin), 53 if not slack else 72)
            table[name].append(len(obj.data.loop_triangles))
            if level:
                bpy.data.objects.remove(obj)
            else:
                part[name] = obj
    coarse(0)
    # A few poses from this solver, for the game's own to be held against.
    proof = [(rise, steer) for rise in (-DROOP, 0, 80, BUMP) for steer in (-LOCK, 0, 14)]
    stream.write(pack("<I", len(proof)))
    for rise, steer in proof:
        p = pose(rise, steer)
        metres(V((rise, steer * 1000, 0)), p["hub"], p["tie"], p["rack"], p["foot"], p["knuckle"].to_3x3() @ up * 1000, p["knuckle"].to_3x3() @ forward * 1000)
    four = ("Lower arm", "Upper arm", "Upright", "Mudguard", "Damper body", "Damper rod", "Damper spring", "Tie rod", "Rack end", "Gaiter",
            "Clamps", "Drive wheel")
    for name, counts in table.items():
        print(f"{name:<16}", *(f"{n:>8}" for n in counts))
    print("WHOLE           ", *(f"{sum(c[i] * (4 if n in four else 1) for n, c in table.items() if n not in ('Straps', 'Belt worn')):>8}" for i in range(len(SLACK))))
    clear = check(part)
    print("CLEAR" if clear else "BINDS")
    data = gzip.compress(stream.getvalue(), mtime=0)
    print(len(data), "bytes")
    if "--" in sys.argv and sys.argv[-1] != "check":
        studio(part, sys.argv[-1])
    assert clear or "--" in sys.argv
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)


def studio(part, path):
    """The exported parts at rest, in trike.py's studio."""
    stage = lambda m: Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1))) @ m @ \
        Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # noqa: E731
    scene = bpy.context.scene.collection

    def put(name, matrix):
        obj = part[name].copy()
        scene.objects.link(obj)
        matrix = stage(matrix)
        matrix.translation *= .001
        obj.matrix_world = matrix
    lean = up.rotation_difference(SHOCK_TOP - SHOCK_LOW).to_matrix().to_4x4()
    for s in sides:
        for a in sides:
            seen = Matrix.Diagonal((s, 1, a, 1)) @ Matrix.Translation((0, 0, AXLE))
            for name in ("Lower arm", "Upper arm", "Upright"):
                put(name, seen)
            put("Mudguard", seen if a > 0 else seen @ Matrix.Diagonal((1, 1, -1, 1)))
            put("Drive wheel", Matrix.Translation((s * TRACK, HUB, a * AXLE)))
            put("Damper body", seen @ Matrix.Translation(SHOCK_TOP) @ lean)
            for name in ("Damper rod", "Damper spring"):
                put(name, seen @ Matrix.Translation(SHOCK_LOW) @ lean)
            put("Tie rod", seen @ Matrix.Translation(RACK) @ right.rotation_difference(TIE - RACK).to_matrix().to_4x4())
            put("Rack end", seen @ Matrix.Translation(RACK))
            put("Gaiter", seen @ Matrix.Translation((HOUSING, RACK.y, RACK.z)))
        for z in RECEIVERS:
            put("Clamps", Matrix.Diagonal((s, 1, 1, 1)) @ Matrix.Translation(CLAMP + forward * z))
        put("Drive pedal" if s > 0 else "Brake pedal", Matrix.Translation((s * HEEL.x, HEEL.y, HEEL.z)))
    put("Shaft", Matrix.Translation(PINION))
    put("Straps", Matrix.Translation((0, BED_Y, RECEIVERS[0])))
    for name in MOVING:
        if name != "Steering wheel":
            scene.objects.unlink(part[name]) if part[name].name in scene.objects else None
    trike.preview(path)


if __name__ == "__main__":
    build()
