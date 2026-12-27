"""Build Sounder's cargo trike. Run blender -b -t 2 -P Tools/Blender/trike.py.
Append -- /tmp/trike.png for a CPU studio render of the exported parts.
"""
import gzip
import io
from math import asin, cos, hypot, pi, sin, radians, tau
from pathlib import Path
from struct import pack
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from trike_geometry import (  # noqa: E402
    Field, bar, basis, bend, bolt, box, cap, coil, emit, faces, fillet, flat, flex, forward, hose, letter, line, loft,
    panel, profile, right, rod, round_, screw, seat, skin, slot, slots, solid, spin, sweep, up, verts, weld)

DEST = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Models/Resources/Trike.bytes"
# Dimensions in mm, using the same right, up, forward axes as the simulation.
# First six finishes are FreightCase.Palette. Only lamps have a powered state.
rubber, alloy, shell, orange, steel, dark, lamp, brake = range(8)
colors = (0x23282b, 0x59646a, 0xe4dac6, 0xea7831, 0xbac3c5, 0x101b20, 0xfeffff, 0xfe4329)
sides = (-1, 1)

# Suspension hard points shared with TrikeModel.cs. The mesh is drawn at rest,
# with the wheels free to drop or rise by these amounts.
drop, bump = (20, 12), (120, 73)
swing = Vector((0, 285, -436))
damper_foot, damper_head = Vector((214, 356, -846)), Vector((214, 575, -816))
fork_seat, fork_collar, fork_wire = 524, 733, 5.2
shock_seat, shock_collar, shock_wire = 42, 199, 4.8


# Hardware

def clip(p, axis, radius, foot):
    """Cushioned P-clip around a line, bolted down through its folded tab."""
    p, axis, foot = Vector(p), Vector(axis).normalized(), Vector(foot).normalized()
    spin(rubber, p - axis * 6, axis, [(0, radius - .5), (0, radius + 1.6), (12, radius + 1.6), (12, radius - .5)],
         12, True)
    spin(steel, p - axis * 4.5, axis, [(0, radius + 1), (0, radius + 2.8), (9, radius + 2.8), (9, radius + 1)], 12, True)
    side = axis.cross(foot).normalized()
    panel(steel, p + side * (radius + 8) + foot * .6, (17, 9, 2.6), 2, .7, side, axis)
    cap(steel, p + side * (radius + 10) - foot * .8, -foot, 2.9)


def plug(p, axis, radius, collar=orange):
    """Bayonet connector: backshell, knurled coupling nut and receptacle flange."""
    p, axis = Vector(p), Vector(axis).normalized()
    r = radius
    spin(alloy, p, axis, [(0, r * 1.5), (3, r * 1.5), (3, r * 1.2), (7, r * 1.2)], 18)
    u, v = basis(axis)
    sweep(steel, [[p + axis * d + (u * cos(i * tau / 36) + v * sin(i * tau / 36)) * (r * k + (.9 if i % 2 else 0))
                   for i in range(36)] for d, k in ((6, 1.25), (7, 1.33), (18, 1.33), (19, 1.25))])
    spin(collar, p, axis, [(19, r * 1.28), (22, r * 1.28), (22, r)], 18)
    spin(dark, p, axis, [(20, r * 1.12), (30, r * 1.05), (36, r * .8), (44, r * .62)], 14)
    for i in range(4):
        t = pi / 4 + i * pi / 2
        screw(steel, p + (u * cos(t) + v * sin(t)) * r * 1.32 + axis * 3.4, axis, 1.9, 6)


def placard(field, u, v, w, h, lines, flip, turn=0):
    """Riveted stainless data plate with raised text."""
    skin(steel, field.raised(1.1), box(u, v, w, h, 3), roll=.5, depth=1.4)
    for a in (-1, 1):
        for b in (-1, 1):
            n = field.normal(u, v)
            p = field.at(u + a * (w / 2 - 4), v + b * (h / 2 - 4))
            spin(alloy, p, n, [(.8, 1.9), (1.7, 1.7), (2.1, .8)], 8)
    pitch = (h - 7) / len(lines)
    for i, (text, size) in enumerate(lines):
        letter(dark, text, field, u, v + h / 2 - 3.5 - pitch * (i + .5), size, 1.4, turn, flip)


def fixings(field, points, r=3.6, mat=steel):
    for u, v in points:
        screw(mat, field.lift(u, v, -.7), field.normal(u, v), r)


def lands(points, r=3.6):
    return [round_(u, v, r + .9, 12) for u, v in points]


# Wheels

def lug(center, half, phase, side, corners, s0=0):
    def at(x, s, r):
        t = phase + (s + s0) / 285
        return Vector(center) + right * (side * x) + r * (up * cos(t) + forward * sin(t))

    def rim(x):
        return 290 - 6.5 * abs(x / half) ** 3

    cx, cs = (sum(c) / len(corners) for c in zip(*corners))

    def grow(k):
        return [(x + (k if x > cx else -k), s + (k if s > cs else -k)) for x, s in corners]
    sweep(rubber, [[at(x, s, 249 if x > half - 5 else 273) for x, s in grow(1.6)],
                   [at(x, s, rim(x) - 1.4) for x, s in corners],
                   [at(x, s, rim(x)) for x, s in grow(-1.3)]])


def tyre(half):
    c = Vector((0, 0, 0))
    outer = [(half - 20, 172), (half - 13, 178), (half - 9, 184), (half - 6, 189), (half - 6, 193), (half - 9, 196),
             (half - 4, 205), (half - 1, 214), (half + .6, 224), (half + 1, 234), (half - 1, 246), (half - 1, 249),
             (half - 5, 252), (half - 9, 262), (half - 17, 270), (half * .5, 276.5), (half * .25, 278)]
    spin(rubber, c, right, outer + [(-x, r) for x, r in reversed(outer)], 84, True)
    pitch = 30
    for i in range(pitch):
        for s in sides:
            t = (i + (.5 if s < 0 else 0)) * tau / pitch
            a, b, d = half * .34, half * .42, half * .73
            lug(c, half, t, s, [(2.5, -15), (a, -5), (a, 20), (2.5, 10)])
            lug(c, half, t, s, [(4, 17), (a - 4, 26), (a - 4, 39), (4, 30)])
            # A sipe splits each intermediate block. It opens as the block squirms.
            lug(c, half, t, s, [(b, -20), (d, -12), (d, 3), (b, -5)])
            lug(c, half, t, s, [(b, -3), (d, 5), (d, 19), (b, 11)])
            e = half * .78
            lug(c, half, t, s, [(e, -28), (half + .5, -25), (half + .5, -3), (e, -3)])
            lug(c, half, t, s, [(e + 3, 6), (half - 1.5, 8), (half - 1.5, 22), (e + 3, 20)])
    wall = line([(184, half - 9), (189, half - 6), (205, half - 4), (214, half - 1), (224, half + .6),
                 (234, half + 1), (246, half - 1)])
    for s in sides:
        face = Field(lambda u, v, s=s: c + right * (s * wall(v)) +
                     v * (up * cos(u / 225) + forward * sin(u / 225)), (s, 0, 0), (0, 225))
        for k in range(2):
            u = k * pi * 225
            letter(shell, "HELIOPAUSE", face, u, 225, 21, 1.1, 0, s, True)
            letter(alloy, "REGOLITH GRIP", face, u + 330, 229, 11, .3, 0, s)
        letter(alloy, f"580 / {2 * half} R14  88Q  TUBELESS", face, 330, 214, 7.5, .3, 0, s)


def rim(half):
    lip = half - 14
    c = Vector((0, 0, 0))
    spin(alloy, c, right, [(-lip, 187), (lip, 187), (lip, 163), (lip - 8, 158), (lip - 26, 155),
                           (26 - lip, 155), (8 - lip, 158), (-lip, 163)], 60, True)
    for s in sides:
        a = s * right
        # Bolted beadlock. The ring stands clear of the bead so grit can fall out.
        spin(steel, c, a, [(lip - 1, 184), (lip + 2, 187), (lip + 5, 186), (lip + 6, 183), (lip + 6, 166),
                           (lip + 5, 163.5), (lip - 1, 163)], 60, True)
        for i in range(16):
            t = i * tau / 16
            cap(steel, a * (lip + 6) + 175 * (up * cos(t) + forward * sin(t)), a, 3.6)
        # Valve stem in its rubber grommet.
        t = radians(27)
        p = a * (lip - 12) + 149 * (up * cos(t) + forward * sin(t))
        rod(rubber, p, p + a * 10, 6, 1.5, 10)
        rod(steel, p, p + a * 24, 3.2, .8, 10)
        rod(dark, p + a * 17, p + a * 28, 4.2, 1, 10)


def wheel_face(s, dish, radius, windows, pockets=(), bore=None):
    face = Field(lambda p, q: Vector((s * dish(hypot(p, q)), q, p)), (s, 0, 0), (radius, 0))
    skin(alloy, face, round_(0, 0, radius, 96), windows + ([round_(0, 0, bore, 40)] if bore else []),
         depth=15, roll=2, grid=20, pockets=pockets)
    return face


def polar(points):
    return [(r * sin(radians(t)), r * cos(radians(t))) for r, t in points]


def front_wheel():
    half = 84
    tyre(half)
    rim(half)
    dish = line([(0, 36), (60, 36), (82, 29), (118, 38), (150, 57), (157, 60)])
    rod(dark, right * -52, right * 52, 72, 6, 40)
    for s in sides:
        a = s * right
        n = 10
        windows = [fillet(polar([(80, t - 8.5), (112, t - 11), (145, t - 12), (148, t), (145, t + 12), (112, t + 11),
                                 (80, t + 8.5)]), 7, 16) for t in (i * 360 / n for i in range(n))]
        lights = [slot(*polar([(126, t)])[0], 42, 9, 90 - t) for t in (180 / n + i * 360 / n for i in range(n))]
        wheel_face(s, dish, 157, windows, [(p, 4) for p in lights])
        spin(alloy, (0, 0, 0), a, [(30, 66), (36, 62), (75, 60), (78, 57), (78, 40), (80, 38), (86, 37), (88, 35),
                                   (88, 20)], 40)
        # Floating disc: wave edge, drilled face and eight sprung bobbins to the carrier.
        at = flat(a * 85, forward, up, a)
        wave = [Vector((r * sin(t), r * cos(t))) for i in range(96) for t in [i * tau / 96]
                for r in [143 + 1.8 * cos(12 * t)]]
        drill = [round_(*polar([(r, i * 360 / 40 + turn)])[0], 3.1, 8) for i in range(40)
                 for r, turn in (((114.5, 0), (133, 3)) if i % 2 else ((124, 1.5),))]
        skin(steel, at, wave, [round_(0, 0, 106.5, 64)] + drill, depth=5, roll=.6)
        fingers = [Vector((r * sin(t), r * cos(t))) for i in range(96) for t in [i * tau / 96]
                   for r in [94.5 + 13 * max(0, cos(8 * t)) ** 2]]
        carrier = flat(a * 83.6, forward, up, a)
        skin(alloy, carrier, fingers, [round_(0, 0, 58, 40)] +
             [box(*polar([(80, t)])[0], 15, 15, 5) for t in (22.5 + i * 45 for i in range(8))], depth=5, roll=1)
        for i in range(8):
            t = i * tau / 8
            p = 103.5 * (up * cos(t) + forward * sin(t))
            spin(steel, p, a, [(78.5, 7.5), (86.4, 7.5), (87, 6.8), (87, 4), (84, 4)], 14)
            t += pi / 8
            cap(steel, a * 83.6 + 66 * (up * cos(t) + forward * sin(t)), a, 3.6)


def drive_wheel():
    half = 108
    tyre(half)
    rim(half)
    dish = line([(0, 80), (122, 80), (157, 87)])
    rod(dark, right * -84, right * 84, 118, 6, 48)
    for s in sides:
        a = s * right
        n = 14
        windows = [fillet(polar([(128, t - 8), (149, t - 8.5), (150, t), (149, t + 8.5), (128, t + 8), (127, t)]), 5)
                   for t in (i * 360 / n for i in range(n))]
        wheel_face(s, dish, 157, windows, (), 118)
        # Hub motor end bell. Radial fins sit in the airstream between spokes and cap.
        spin(alloy, (0, 0, 0), a, [(70, 121), (84, 121), (88, 118), (88, 108), (83, 104), (82, 62), (92, 58),
                                   (96, 56), (96, 20)], 60)
        for i in range(30):
            t = i * tau / 30
            d = up * cos(t) + forward * sin(t)
            sweep(alloy, [profile(a * x + d * r, d.cross(a), a, 4.2, h, 1.2, 1)
                          for r, x, h in ((58, 86, 14), (62, 90, 17), (96, 89, 15), (106, 86, 9))])
        spin(dark, (0, 0, 0), a, [(94, 53), (101, 53), (102.5, 51.5), (102.5, 27), (101, 25), (101, 21), (104, 19),
                                  (104, 8)], 40)
        for i in range(8):
            t = i * tau / 8
            cap(steel, a * 102.5 + 45 * (up * cos(t) + forward * sin(t)), a, 3)
        for i in range(10):
            t = (i + .5) * tau / 10
            cap(steel, a * 88 + 113 * (up * cos(t) + forward * sin(t)), a, 3.4)
        bolt(steel, a * 103.6, a, 2.6)
        disc = Field(lambda u, v, s=s: Vector((s * 102.5, v * cos(u / 34), v * sin(u / 34))), a, (0, 34))
        letter(steel, "HM-9  48 Nm", disc, 0, 34.5, 8, .25, 0, s)
        letter(steel, "SEALED UNIT", disc, pi * 34, 34.5, 8, .25, 180, s)


# Mudguards

def guard(center, width, start, end, r=314):
    """Pressed arch with a crowned skin and deep returned lips."""
    hw = width / 2
    scale = r

    def at(u, x):
        t = u / scale
        return Vector(center) + right * x + (r - 9 * abs(x / hw) ** 3) * (up * cos(t) + forward * sin(t))
    field = Field(at, up)
    a, b = radians(start) * scale, radians(end) * scale
    outline = fillet([(a, -hw), (b, -hw), (b, hw), (a, hw)], 24, 28)
    skin(shell, field, outline, thick=2.6, roll=1.2, grid=28)
    for s in sides:
        # Wired edge: the sheet turns down around a stiffening rod.
        lip = Field(lambda u, d, s=s: at(u, s * (hw - .8)) - (up * cos(u / scale) + forward * sin(u / scale)) * d,
                    (s, 0, 0))
        skin(shell, lip, fillet([(a + 16, 1), (b - 16, 1), (b - 24, 21), (a + 24, 21)], 6, 24), thick=2.4, roll=.8)
        path = [at(a + 22 + (b - a - 44) * i / 26, s * (hw - 2)) -
                (up * cos((a + 22 + (b - a - 44) * i / 26) / scale) +
                 forward * sin((a + 22 + (b - a - 44) * i / 26) / scale)) * 21 for i in range(27)]
        hose(dark, path, 3.6, 8)
    return field


def strap(field, a, b):
    """Doubler riveted along the crown, where the stays load the sheet."""
    seat = field.raised(2.4)
    n = max(2, int((b - a) / 70))
    pitch = (b - a) / n
    skin(alloy, seat, fillet([(a, -21), (b, -21), (b, 21), (a, 21)], 9, 20),
         [slot(a + pitch * (i + .5), 0, pitch * .55, 14) for i in range(n)], depth=2.6, roll=.9)
    for i in range(n + 1):
        u = min(max(a + pitch * i, a + 9), b - 9)
        spin(steel, seat.at(u, 0), seat.normal(u, 0), [(-.5, 4.6), (1, 4.2), (2, 2.4)], 12)


def stay(a, b, out):
    """Tube with crushed, drilled ends."""
    a, b, out = Vector(a), Vector(b), Vector(out).normalized()
    along = (b - a).normalized()
    rod(steel, a + along * 9, b - along * 9, 5, 1, 10)
    for p, sign in ((a, 1), (b, -1)):
        panel(steel, p + along * sign * 5, (30, 15, 4), 6, 1, along, out.cross(along).normalized(), 2)
        bolt(steel, p + out * 2, out, 4.2)


# Fork, bars and instruments

def caliper(s):
    """Radial four-piston caliper on the trailing side of the fork leg."""
    t = radians(-76)
    out, along = up * cos(t) + forward * sin(t), up * -sin(t) + forward * cos(t)
    c = Vector((0, 290, 795)) + out * 124
    at = flat(c + right * s * 118, along, out, (s, 0, 0))
    skin(orange, at, fillet([(-58, -28), (50, -28), (62, -12), (62, 14), (46, 30), (-46, 30), (-62, 14), (-62, -14)],
                            9, None, 3), thick=26, roll=3, pockets=[(slot(0, -12, 74, 14), 5)])
    for k in (-28, 28):
        spin(steel, at.at(k, 8), (s, 0, 0), [(-1, 15), (1.5, 15), (2.5, 14), (2.5, 9), (0, 8)], 20)
        spin(dark, at.at(k, 8), (s, 0, 0), [(-1, 8.5), (.8, 8)], 12)
    letter(shell, "HELIO", at, 0, 25.5, 9, .3, 0, s)
    # The bridge carries both halves over the disc, pads hang from two pins.
    for k in (-38, 0, 38):
        panel(orange, c + right * s * 84 + right * s * 4 + out * 27 + along * k, (34, 18, 9), 4, 2, right, along)
    for k in (-24, 24):
        rod(steel, c + right * s * 68 + out * 25 + along * k, c + right * s * 116 + out * 25 + along * k, 2.8, .6, 8)
    for x in (75, 90.5):
        panel(dark, c + right * s * x + out * 7, (92, 34, 6), 7, 1.2, along, out)
    panel(orange, c + right * s * 70 + out * 4, (108, 46, 7), 9, 2, along, out)
    for k in (-54, 54):
        cap(steel, c + right * (s * 118) + along * k + out * -6, (s, 0, 0), 4.4)
    # Cast lugs carry it from the lower leg.
    leg = Vector((s * 121, 0, 795))
    for y in (300, 384):
        panel(alloy, leg + up * y + forward * -40, (24, 26, 74), 7, 3, right, up)
    return c + right * s * 121 + along * 40 + out * 10


def slider(s):
    """Unsprung half of one fork leg, up to the threaded perch under the spring."""
    a = Vector((128 * s, 0, 795))
    # Machined slider with a cast foot, two casting ribs and a split axle clamp.
    spin(alloy, a, up, [(246, 17), (250, 24), (262, 30), (320, 31), (338, 28.5), (426, 27.5), (442, 30),
                        (466, 31), (470, 33.5), (482, 33.5), (485, 31), (485, 24)], 32)
    for z in (-1, 1):
        sweep(alloy, [profile(a + up * y + forward * z * 27, right, forward, 6, d, 2, 1)
                      for y, d in ((318, 4.5), (345, 17), (405, 15), (448, 5))])
    rod(alloy, a + right * -s * 34 + up * 290, a + right * s * 34 + up * 290, 41, 4, 32)
    rod(steel, a + right * -s * 38.8 + up * 290, a + right * s * 20 + up * 290, 23, 2, 24)
    spin(steel, a + right * s * 34 + up * 290, (s, 0, 0), [(-2, 29), (3, 29), (4, 27.5), (4, -21), (11, -21),
                                                           (12.5, 19), (12.5, -9), (3, -8.5)], 24, flats=6)
    panel(dark, a + up * 259, (68.6, 2.2, 20.4), 1, .3, right, forward)
    for k in (-20, 20):
        cap(steel, a + right * k + up * 262 + forward * 34, forward, 4.4)
    # Dust seal, threaded perch and lockring under an exposed spring.
    spin(rubber, a, up, [(483, 30), (494, 30), (497, 27), (500, 24), (500, 21)], 28)
    for y, r, mat in ((504, 34, alloy), (512.5, 35.5, steel)):
        spin(mat, a + up * y, up, [(0, r - 1), (1, r), (6.5, r), (7.5, r - 1)], 36)
        for i in range(6):
            t = i * tau / 6
            panel(dark, a + up * (y + 3.8) + (right * cos(t) + forward * sin(t)) * r, (7, 5, 1.4), 1.2, .4,
                  right * -sin(t) + forward * cos(t), up, 1)
    spin(alloy, a + up * 520, up, [(0, 35), (2, 36), (4, 36), (4, 24)], 32)


def fork_spring(s, part):
    a = Vector((128 * s, 0, 795))
    coil(orange, a + up * fork_seat, a + up * fork_collar, 29, fork_wire, 5, part=part)


def fork_leg(s):
    """Sprung half: hard chrome stanchion, spring collar and the tube held by both yokes."""
    a = Vector((128 * s, 0, 795))
    # The stanchion runs down inside the slider far enough to stay buried at full droop.
    rod(steel, a + up * 430, a + up * 850, 21, 2, 28)
    spin(alloy, a + up * fork_collar, up, [(0, 25), (0, 35), (2, 36.5), (9, 36.5), (12, 33)], 32)
    # Upper tube, clamped by both yokes. The preload cap stands above the top one.
    spin(dark, a, up, [(745, 29), (747, 31), (958, 31), (960, 30)], 32)
    for y in (795, 906):
        spin(alloy, a + up * y, up, [(-5, 30), (-5, 32.4), (5, 32.4), (5, 30)], 32, True)
    spin(steel, a + up * 958, up, [(0, 29), (4, 29), (5, 28), (5, -19), (15, -19), (16, 17), (16, 9), (12, 8)],
         24, flats=6)


def ferrule(p, axis):
    """Crimped end of a flexible line. TrikeModel draws the moving span between a pair of them."""
    spin(steel, p, axis, [(0, 4), (0, 6.4), (3, 6.8), (5, 6), (8, 6.8), (10, 6), (13, 6.8), (16, 6.4), (17, 4.5)], 14)


def yoke(y):
    outline = fillet([(-176, -20), (-154, -46), (-104, -46), (-66, -36), (-44, -56), (44, -56), (66, -36), (104, -46),
                      (154, -46), (176, -20), (176, 20), (154, 46), (104, 46), (66, 36), (44, 56), (-44, 56),
                      (-66, 36), (-104, 46), (-154, 46), (-176, 20)], 14, None, 3)
    top = flat((0, y + 19.5, 795), right, forward, up)
    skin(alloy, top, outline, thick=39, roll=3,
         pockets=[(fillet([(s * 66, -20), (s * 90, -27), (s * 90, 27), (s * 66, 20)], 5), 9) for s in sides])
    for s in sides:
        # Pinch split and its pair of socket bolts.
        panel(dark, (s * 168, y, 795), (18, 39.4, 2.4), 1, .3, right, up)
        for h in (-9, 9):
            cap(steel, (s * 160, y + h, 795 + 40), forward, 4.6)


def dash():
    # The instrument lens shares TrikeDash's steering-head coordinates.
    face = Vector((0, 1026, 662))
    vertical = up * cos(radians(42)) + forward * sin(radians(42))
    depth = right.cross(vertical)
    front = flat(face - depth * 3, right, vertical, -depth)
    panel(dark, face + depth * 4, (221, 117, 8), 11, 3, right, vertical)
    panel(rubber, face + depth * 10, (229, 125, 14), 14, 3, right, vertical)
    corners = [(x * 117, y * 65) for x in sides for y in sides]
    skin(alloy, front, box(0, 0, 256, 152, 13), [box(0, 0, 223, 119, 12)], thick=26, roll=1.8,
         pockets=[(round_(u, v, 5.2, 12), 2.8) for u, v in corners])
    for u, v in corners:
        screw(steel, front.lift(u, v, -.9), -depth, 3.8)
    # Sunshade folded around the top half of the housing.
    arc = fillet([(-129.5, -40), (-129.5, 77.5), (129.5, 77.5), (129.5, -40)], [0, 15, 15, 0], None, 6)
    run = [0]
    for a, b in zip(arc, arc[1:]):
        run.append(run[-1] + (b - a).length)

    def around(u, v):
        u = min(max(u, 0), run[-1] - .01)
        i = next(i for i in range(len(run) - 1) if u <= run[i + 1])
        p = arc[i].lerp(arc[i + 1], (u - run[i]) / (run[i + 1] - run[i]))
        return front.at(0, 0) + right * p.x + vertical * p.y - depth * v
    total = run[-1]
    top = Field(around, up, (total / 2, 0))
    skin(shell, top, fillet([(18, -22), (total - 18, -22), (total - 18, 2), (total - 100, 21), (100, 21), (18, 2)],
                            8, 8), thick=2.6, roll=1)
    # Heatsink and sealed connector behind the display.
    back = face + depth * 33
    panel(dark, back, (212, 118, 22), 14, 4, right, vertical)
    for i in range(15):
        panel(alloy, back + depth * 13 + right * (i * 12 - 84), (3.2, 88, 16), 1.2, .5, right, vertical)
    plug(back + depth * 9 - vertical * 48 + right * 60, depth, 9)
    hose(rubber, flex([back + depth * 50 - vertical * 48 + right * 60, (52, 950, 742), (30, 975, 770), (12, 978, 792),
                       (6, 955, 795)]), 5.4, 10)
    for s in sides:
        rod(alloy, (s * 62, 962, 782), (s * 62, 997, 696), 9, 2)
        spin(rubber, Vector((s * 62, 989, 716)), (Vector((0, 997, 696)) - Vector((0, 962, 782))).normalized(),
             [(0, 14), (3, 16), (14, 16), (17, 14)], 18)


def controls(s):
    bar = up * 1080 + forward * 564
    # Diamond-cut grip sleeve between a palm flange and an alloy bar-end weight.
    n = 34
    rings = []
    for j in range(39):
        r = 21.2 if j in (0, 38) else 21 + 1.15 * (j % 2)
        x = 254 + j * 3.1
        rings.append([bar + right * s * x + (r + (1.15 if i % 2 == j % 2 else 0)) *
                      (up * cos(i * tau / n) + forward * sin(i * tau / n)) for i in range(n)])
    sweep(rubber, rings)
    for x in (252, 370):
        spin(orange, bar + right * s * x, (s, 0, 0), [(-6, 23), (-5, 25), (4, 25), (5, 23)], 28)
        cap(steel, bar + right * s * (x - .5) + up * 24.2, up, 2.4)
    spin(alloy, bar + right * s * 375, (s, 0, 0), [(0, 22), (4, 22.5), (5, 20.5), (7, 20.5), (8, 22.5), (14, 21),
                                                   (17, 18), (17, -6), (12, -5.8)], 28, flats=6)
    # Lever perch, remote reservoir and forged lever.
    perch = Vector((s * 214, 1080, 585))
    rod(alloy, perch + forward * -21 - right * 13, perch + forward * -21 + right * 13, 24, 3, 24)
    panel(alloy, perch + forward * 12, (27, 34, 44), 8, 3)
    for y in (-12, 12):
        cap(steel, perch + up * y + forward * -42, -forward, 3.6)
    rod(alloy, perch + Vector((-s * 34, 2, 22)), perch + Vector((s * 14, 2, 22)), 14, 3, 20)
    well = perch + Vector((-s * 31, 44, 20))
    panel(shell, well, (58, 40, 26), 9, 2.5, right, forward)
    panel(dark, well + up * 15.5, (61, 43, 6), 10, 1.6, right, forward)
    for k in sides:
        screw(steel, well + up * 18.6 + right * k * 22, up, 3)
    rod(alloy, well - up * 32, well - up * 10, 8, 1.5, 12)
    spin(steel, well - forward * 19.6, -forward, [(0, 8.5), (2, 8.5), (2.6, 7.6), (2.6, 6), (1, 5.6)], 18)
    spin(orange, well - forward * 19.6, -forward, [(0, 6), (1.4, 5.6)], 12)
    letter(steel, "DOT 5.1", flat(well + up * 18.6, right, forward, up), 0, -9, 6.5, .2)
    pivot = perch + Vector((s * 10, -4, 36))
    spin(steel, pivot - up * 11, up, [(0, 6), (1, 7), (22, 7), (24, 5.4)], 14)
    lever = bend([pivot, (s * 246, 1067, 632), (s * 275, 1065, 641), (s * 372, 1064, 616)], 60)
    k = len(lever)
    hose(alloy, lever, [8 - 2.4 * j / k for j in range(k)], 12)
    spin(alloy, lever[-1] - right * s * 5, (s, 0, 0), [(0, 4), (2, 7), (6, 8.4), (10, 7), (12, 3)], 14)
    # Switch pod under the thumb. Red kill rocker to starboard, lamp selector to port.
    pod = Vector((s * 237, 1080, 562))
    panel(dark, pod, (58, 62, 22), 14, 3.5, forward, up)
    thumb = flat(pod - forward * 31.4, right, up, -forward)
    rod(dark, pod - forward * 33, pod - forward * 20, 10.5, 2, 18)
    panel(orange if s > 0 else steel, pod + Vector((0, 17, -31)), (13, 15, 7), 3, 1.5)
    rod(steel, pod + Vector((0, 0, -30)), pod + Vector((0, 0, -37)), 5.5, 1.2, 14)
    panel(rubber, pod + Vector((0, -17, -30)), (14, 9, 8), 3, 1.5)
    letter(shell, "RUN" if s > 0 else "BEAM", thumb, 0, 27, 5.5, .2)
    # Handguard skin and its spine.
    bow = line([(224, 646), (262, 668), (320, 676), (372, 664), (404, 636)])
    plate = Field(lambda x, y: Vector((s * x, y, bow(x) - .004 * (y - 1066) ** 2)), forward, (320, 1066))
    drawn = fillet([(232, 1085), (246, 1040), (292, 1022), (380, 1026), (403, 1050), (398, 1090), (352, 1116),
                    (268, 1116)], 16, 15)
    skin(shell, plate, drawn, [slot(x, 1094, 22, 6, 62) for x in (290, 305, 320, 335, 350)], thick=3.2, roll=1.4, grid=18)
    letter(dark, "07", plate, 356, 1062, 26, .35, 0, -s)
    hose(alloy, bend([(s * 389, 1080, 564), (s * 400, 1070, 596), (s * 396, 1062, 634), (s * 330, 1060, 664),
                      (s * 262, 1062, 656), (s * 222, 1072, 610)], 26), 6, 10)
    for x in (270, 378):
        cap(steel, plate.lift(x, 1062, -.4), plate.normal(x, 1062), 3.6)
    # Mirror on a locking stem.
        center = Vector((s * 304, 1226, 648))
    look = (Vector((0, 1636, 70)) - center).normalized() + Vector((0, 0, -1))
    look.normalize()
    across = up.cross(look).normalized()
    over = look.cross(across)
    frame = [(-74, 24), (-60, 38), (56, 38), (70, 22), (62, -26), (44, -38), (-48, -38), (-66, -24)]
    frame = [(x * s, y) for x, y in frame]
    stem = bend([perch + Vector((s * 9, 20, 4)), (s * 230, 1150, 612), (s * 262, 1190, 672), center - look * 38,
                 center - look * 18], 26)
    hose(steel, stem, 5, 10)
    spin(alloy, stem[0] - up * 4, up, [(0, 8), (2, -9), (10, -9), (12, 7)], 12, flats=6)
    spin(rubber, stem[0] + up * 8, up, [(0, 8), (6, 7.4), (16, 5)], 12)
    spin(rubber, center - look * 36, look, [(0, 9), (2, 11), (14, 12)], 16)
    glass = flat(center - look * 3, across, over, look)
    sweep(shell, [[center + look * d + across * p.x * k + over * p.y * k for p in fillet(frame, 14, None, 4)]
                  for d, k in ((-24, .45), (-21, .66), (-13, .88), (-5, .98), (-1, 1), (1, .99), (1, .93), (-9, .92))])
    skin(steel, glass, [p * .925 for p in fillet(frame, 14, None, 4)], roll=.8, depth=2)


def headlamp():
    width = line([(858, 232), (884, 300), (930, 334), (980, 340), (1012, 330)])
    height = line([(858, 104), (884, 138), (930, 152), (980, 154), (1012, 146)])
    middle = 907

    def section(z, i):
        return profile(Vector((0, middle, z)), right, up, width(z) - 2 * i, height(z) - 2 * i, height(z) * .38 - i, 7)

    def band(mat, a, b, wall=5):
        """Hollow moulding with rolled ends, open for the lamp and its wiring."""
        run = [(a, 1.6), (a + .5, .5), (a + 1.6, 0)] + [(a + (b - a) * i / 5, 0) for i in range(1, 5)] + \
            [(b - 1.6, 0), (b - .5, .5), (b, 1.6), (b, wall), (a, wall)]
        sweep(mat, [section(z, i) for z, i in run], True)
    sweep(dark, [section(z, 7) for z in (862, 884, 930, 958)])
    band(dark, 868, 896)
    band(shell, 899, 976)
    band(shell, 978.6, 1012)
    for i in range(11):
        # Cast fins shed the lamp heat behind the shell.
        panel(alloy, ((i - 5) * 22, middle, 876), (4, 116 - 2.2 * abs(i - 5) ** 1.6, 34), 1.6, .6, right, up)
    bezel = flat((0, middle, 1014), right, up, forward)
    skin(dark, bezel, box(0, 0, 316, 132, 50, None, 8), [round_(s * 85, 0, 47, 40) for s in sides] +
         [box(0, -3, 50, 84, 12)], thick=30, roll=3)
    for s in sides:
        for v in (-54, 54):
            screw(steel, bezel.lift(s * 32, v, -.2), forward, 3.4)
        screw(steel, bezel.lift(s * 146, 0, -.2), forward, 3.4)
        o = Vector((s * 85, middle, 0))
        # Reflector bowl, projector lens with moulded rings and a segmented position light.
        spin(steel, o, forward, [(966, 20), (968, 34), (977, 40), (992, 44), (1008, 46), (1008, 48), (962, 48),
                                 (960, 20)], 40, True)
        spin(lamp, o, forward, [(964, 26), (988, 26), (991, 25)] +
             [(992 + 8 * (1 - (r / 25) ** 2) + (.7 if i % 2 else 0), r) for i, r in
              enumerate((24, 21.5, 20.5, 17.5, 16.5, 13, 12, 8, 7, 1))], 32)
        spin(dark, o, forward, [(975, 27), (986, 30), (990, 30), (991, 28.5), (990, 26.4), (975, 26)], 32, True)
        for i in range(12):
            t = (i + .5) * tau / 12
            d = right * cos(t) + up * sin(t)
            panel(lamp, o + forward * 1001 + d * 39, (13, 4.4, 9), 1.6, .7, right * -sin(t) + up * cos(t), d)
        # Side cover with cooling slots, marker lens and yoke bracket.
        cover = flat((s * 167.4, middle, 938), forward, up, (s, 0, 0))
        skin(alloy, cover, box(0, 0, 62, 62, 9), [slot(z, 0, 40, 5.5, 72) for z in (-18, -7, 4, 15)], thick=4, roll=1.1)
        for z in sides:
            for y in sides:
                screw(steel, cover.lift(z * 25, y * 25, .1), (s, 0, 0), 2.6)
        panel(orange, (s * 167, middle, 995), (17, 42, 9), 6, 2.4, forward, up)
        for i in range(5):
            panel(orange, (s * 171.6, middle - 14 + i * 7, 995), (13, 2.6, 2), 1, .5, forward, up)
        arm = flat((s * 146, 852, 846), forward, up, (s, 0, 0))
        skin(alloy, arm, fillet([(-52, -18), (30, -18), (52, 6), (52, 30), (28, 30), (-10, 16), (-52, 16)], 7),
             [slot(4, -1, 34, 13)], thick=7, roll=1.4)
        for z in (-40, 38):
            bolt(steel, arm.at(z, 0 if z < 0 else 15), (s, 0, 0), 5)
    # Stone guard over the lenses.
    for y in (878, 936):
        hose(steel, bend([(-160, y, 990), (-158, y, 1034), (0, y, 1045), (158, y, 1034), (160, y, 990)], 24), 3.4, 8)
    for x in (-126, -42, 42, 126):
        rod(steel, (x, 872, 1039), (x, 942, 1039), 2.6, .6, 8)
    # Forward camera and rangefinder.
    panel(dark, (0, middle - 3, 1000), (48, 82, 8), 11, 2)
    for y, r in ((20, 14), (-20, 9)):
        spin(steel, (0, middle - 3 + y, 1003), forward, [(0, r + 3), (5, r + 3), (6, r + 2), (6, r), (3, r - 1)], 28)
        spin(dark, (0, middle - 3 + y, 1003), forward, [(0, r), (4, r - 1), (6.5, r * .6), (7.4, r * .2)], 24)
    letter(shell, "NAV 2", flat((0, middle - 3, 1004.2), right, up, forward), 0, -36, 7, .2, 0, -1)
    # Horn below the shell.
    spin(dark, (0, 806, 902), forward, [(-20, 18), (-16, 34), (0, 37), (6, 37), (9, 33), (9, 27), (5, 24), (7, 10)], 32)
    panel(steel, (0, 836, 884), (24, 60, 3), 6, .8)


def fork_foot():
    """Everything that rises and falls with the front axle."""
    field = guard((0, 290, 795), 192, -64, 44)
    for u in (-250, 170):
        fixings(field, [(u, 62), (u, -62)])
    letter(dark, "TRANSIT 07", field, 118, 0, 25, .35, 90, -1)
    strap(field, -262, 86)
    for s in sides:
        slider(s)
        fork_spring(s, "low")
        joint = caliper(s)
        for z in (-1, 1):
            stay((s * 97, 552, 795 + z * 150), (s * 112, 432, 795 + z * 24), (s, 0, 0))
        # Hard line from the flexible hose to the banjo.
        hose(steel, flex([(s * 170, 466, 786), (s * 169, 448, 782), (s * 160, 418, 742), (s * 140, 385, 700), joint]), 3.2, 9)
        spin(steel, joint - right * s * 7, (s, 0, 0), [(0, 6), (0, 9), (9, 9), (9, -6.6), (14, -6.6), (14.5, 5)],
             12, flats=6)
        ferrule((s * 170, 482, 786), -up)
        rod(alloy, (s * 150, 474, 790), (s * 168, 474, 786), 5, 1, 10)


def steering():
    for s in sides:
        fork_leg(s)
        fork_spring(s, "high")
        controls(s)
        # Braided line: master cylinder, yoke bracket, then a flexible span down to the slider.
        run = flex([(s * 180, 1082, 607), (s * 174, 1050, 652), (s * 177, 1000, 772), (s * 181, 930, 838),
                    (s * 179, 830, 834), (s * 178, 756, 826)])
        hose(dark, run, 4.3, 9)
        ferrule((s * 178, 745, 826), up)
        rod(alloy, (s * 160, 762, 806), (s * 177, 762, 825), 5.5, 1, 10)
    yoke(764)
    yoke(938)
    dash()
    # One bar tube crosses both risers and sweeps back to the grips.
    hose(alloy, bend([(-376, 1080, 564), (-240, 1080, 564), (-203, 1080, 584), (-158, 1078, 676), (-98, 1026, 787),
                      (98, 1026, 787), (158, 1078, 676), (203, 1080, 584), (240, 1080, 564), (376, 1080, 564)], 48),
         14, 18)
    for s in sides:
        spin(alloy, (s * 55, 957, 787), up, [(0, 25), (3, 25), (6, 20), (46, 20), (50, 22)], 24)
        panel(alloy, (s * 55, 1015, 787), (40, 58, 21), 7, 2.5, right, forward)
        panel(alloy, (s * 55, 1036.5, 787), (40, 58, 20), 7, 5, right, forward)
        for x in (-12, 12):
            for z in (-21, 21):
                cap(steel, (s * 55 + x, 1046, 787 + z), up, 3.6)
    spin(steel, (0, 957, 795), up, [(0, 31), (3, 31), (3, -25), (14, -25), (16, 22), (16, 15), (10, 14)], 24, flats=6)
    headlamp()


# Chassis. Body half-width, shoulder crease and panel edges are drawn in side elevation.

half_width = line([(-560, 104), (-466, 168), (-296, 180), (-106, 168), (113, 160), (278, 188), (409, 171),
                   (501, 141), (590, 82)])
crease = line([(-560, 628), (-296, 636), (-60, 596), (113, 574), (280, 632), (420, 716), (590, 836)])
beltline = line([(-560, 655), (-466, 692), (-420, 705), (-357, 697), (-188, 684), (-47, 671), (92, 663), (165, 676),
                 (278, 712), (409, 786), (501, 838), (590, 864)])
sill = line([(-560, 580), (-466, 542), (-296, 536), (-106, 516), (113, 495), (285, 504), (405, 574), (500, 694),
             (590, 806)])


def flank(z, y):
    d = y - crease(z)
    g = hypot(d, 5) - 5
    return half_width(z) - (.30 * g + .0012 * d * d if d > 0 else .12 * g + .0009 * d * d)


def shoulder(z):
    return flank(z, beltline(z))


def side(s):
    return Field(lambda z, y: Vector((s * flank(z, y), y, z)), (s, 0, 0), (0, 600))


def deck_height(x, z):
    crown = line([(150, 9), (278, 19), (409, 23), (501, 23), (590, 14)])
    return beltline(z) + crown(z) * (1 - min(1, abs(x) / shoulder(z)) ** 2.4)


def region(lower, upper, r=13):
    """Panel between two raked shut lines, following the sill and the beltline."""
    (a, b), (c, d) = lower, upper
    n = max(3, int(abs(b - a) / 26))
    pts = [(a + (b - a) * i / n, sill(a + (b - a) * i / n)) for i in range(n + 1)]
    m = max(3, int(abs(d - c) / 26))
    pts += [(d + (c - d) * i / m, beltline(d + (c - d) * i / m) - 1.4) for i in range(m + 1)]
    return fillet(pts, r, 28)


def bay(z):
    """Fuel cell drawers cut the body back to its spine here. TrikeCells.Seat holds the matching pose."""
    return -212 <= z <= 162


def bodywork():
    # The liner is what shows through every shut line.
    stations = sorted([-545 + i * 27 for i in range(42)] + [-212.5, -212, 162, 162.5])
    rings = []
    for z in stations:
        low, high = sill(z) + 7, beltline(z) - 9
        edge = [Vector((flank(z, y) - 9, y, z)) for y in (low + (high - low) * i / 7 for i in range(8))]
        if bay(z):
            edge = [Vector((54, p.y, z)) for p in edge]
        reach = 54 if bay(z) else shoulder(z) - 9
        top = [Vector((x, deck_height(x, z) - 9, z)) for x in (reach * k for k in (.75, .4, 0, -.4, -.75))]
        rings.append(edge + top + [Vector((-p.x, p.y, p.z)) for p in reversed(edge)])
    sweep(dark, rings)

    for s in sides:
        skinfield = side(s)
        # Cowl with a ducted intake to the battery radiator.
        cowl = region((168, 584), (170, 586))
        fix = [(182, 522), (180, 644), (300, 708), (430, 782), (548, 838), (556, 796), (452, 652), (268, 512)]
        intake = fillet([(300, 536), (352, 552), (398, 590), (434, 646), (420, 668), (372, 640), (322, 610), (292, 574)],
                        9, 14)
        skin(shell, skinfield, cowl, lands(fix) + [intake], grid=26)
        fixings(skinfield, fix)
        inner = skinfield.raised(-5.2)
        for k in range(5):
            a = Vector((318 + k * 23, 557 + k * 18.5))
            b = a + Vector((7, 45 - 3 * k))
            path = [inner.at(a.x + (b.x - a.x) * i / 4, a.y + (b.y - a.y) * i / 4) for i in range(5)]
            n = inner.normal(a.x, a.y)
            sweep(alloy, [profile(p, (n + forward * .7).normalized(), (n * -.7 + forward).normalized(), 9, 2.6, 1, 1)
                          for p in path])
        # Knee pad moulded with grip ribs.
        pad = skinfield.raised(3.2)
        knee = fillet([(196, 604), (248, 617), (318, 664), (360, 700), (352, 736), (288, 703), (222, 674), (190, 652)],
                      14, 14)
        skin(rubber, pad, knee, roll=2.4, depth=4, grid=18)
        for k in range(7):
            u = 214 + k * 20
            lo, hi = 620 + k * 12.5, 660 + k * 11
            path = [pad.lift(u + 14 * i / 4, lo + (hi - lo) * i / 4, .4) for i in range(5)]
            sweep(rubber, [profile(p, pad.normal(u, lo), forward, 3.4, 5.5, 1.3, 1) for p in path])
        # Tail cover over the electronics bay.
        tail = region((-543, -218), (-543, -216))
        fix = [(-233, 558), (-231, 676), (-330, 679), (-452, 678), (-500, 612), (-350, 552)]
        vents = [slot(z, 652, 30, 7, 62) for z in (-400, -384, -368, -352)]
        skin(shell, skinfield, tail, lands(fix) + vents, grid=27)
        fixings(skinfield, fix)
        letter(dark, "07", skinfield, -291, 612, 58, .35, 0, s)
        letter(dark, "HELIOPAUSE", skinfield, 440, 767, 18, .35, 40, s)
        letter(dark, "SURFACE TRANSIT", skinfield, 450, 755, 7.6, .35, 40, s)
        # Lifting rail on cast stand-offs, also a lashing point.
        rail = [(196, 568), (244, 587), (330, 634), (424, 712), (506, 790)]
        path = flex([skinfield.lift(z, y, 25) for z, y in rail], 6)
        hose(orange, path, 8, 12)
        for (z, y), sign in ((rail[0], -1), (rail[-1], 1)):
            p, n = skinfield.at(z, y), skinfield.normal(z, y)
            spin(alloy, p, n, [(-1, 17), (3, 17), (6, 13), (20, 11.5)], 20)
            along = (path[-1] - path[-2] if sign > 0 else path[0] - path[1]).normalized()
            end = path[-1] if sign > 0 else path[0]
            spin(alloy, end - along * 14, along, [(0, 8.4), (1, 12), (22, 12), (25, 10), (25, 5), (22, 4.6)], 18)
            screw(steel, end + n * 11.6, n, 4)
        p, n = skinfield.at(*rail[2]), skinfield.normal(*rail[2])
        spin(alloy, p, n, [(-1, 15), (3, 15), (6, 11), (16, 10)], 18)
        spin(alloy, skinfield.lift(*rail[2], 25) - forward * 9, forward, [(0, 9), (1, 12), (17, 12), (18, 9)], 16)
        # Upper deck wings.
        top = Field(lambda x, z: Vector((s * x, deck_height(x, z), z)), up, (60, 400))
        n = 17
        edge = [(168 + (584 - 168) * i / n) for i in range(n + 1)]
        wing = [(shoulder(z) - 1.6, z) for z in edge] + [(line([(168, 56), (420, 52), (584, 34)])(z), z)
                                                         for z in reversed(edge)]
        fix = [(75, 300), (124, 320), (66, 556), (110, 466)]
        skin(shell, top, fillet(wing, 9, 26), lands(fix), grid=26)
        fixings(top, fix)

        # Bare tail deck under the manifold.
        base = Field(lambda x, z: Vector((s * x, deck_height(x, z), z)), up, (60, -500))
        edge = [-543 + i * 26 for i in range(10)]
        fix = [(24, -520), (92, -520), (24, -430), (112, -440)]
        skin(alloy, base, fillet([(shoulder(z) - 1.6, z) for z in edge] + [(1.3, -309), (1.3, -543)], 8, 24), lands(fix),
             grid=26, pockets=[(slot(60, -478, 62, 16), 4)])
        fixings(base, fix)

    # Pressed seat pan on rubber mounts closes the gap below the upholstery.
    pan = [-392 + i * 40 for i in range(15)]
    # It is thinner over the fuel cells, whose drawers reach up to it.
    sweep(dark, [profile(Vector((0, beltline(z) + rise, z)), right, up, 2 * shoulder(z) - 16, thick, 9, 2)
                 for z in pan for rise, thick in [(22, 29) if bay(z) else (14, 46)]])
    for s in sides:
        for z in (-330, -236):
            x = shoulder(z) - 10
            panel(rubber, (s * x, beltline(z) + 3, z), (34, 12, 20), 4, 1.5, forward, up)
        rail = [Vector((s * (shoulder(z) - 7), beltline(z) + 13, z)) for z in pan[1:]]
        hose(steel, rail, 4.5, 8)
    # Console spine between the wings, a touch lower than the paint.
    spine = Field(lambda x, z: Vector((x, deck_height(x, z) - 2, z)), up, (0, 400))
    trim = line([(168, 54), (420, 50), (584, 32)])
    edge = [272 + (582 - 272) * i / 12 for i in range(13)]
    fix = [(s * 37, z) for s in sides for z in (290, 352, 470)] + [(s * 22, 560) for s in sides]
    skin(alloy, spine, fillet([(trim(z) - 1.2, z) for z in edge] + [(1.2 - trim(z), z) for z in reversed(edge)], 8, 22),
         lands(fix, 3) + [round_(0, 412, 34, 40)], grid=20, pockets=[(slot(0, 520, 52, 20, 90), 5)])
    fixings(spine, fix, 3)
    n = spine.normal(0, 412)
    p = spine.at(0, 412)
    # Bayonet coolant filler for the inverter loop.
    spin(steel, p, n, [(-4, 33), (1, 33), (2.4, 31.5), (2.4, 28), (0, 27)], 40)
    spin(dark, p, n, [(-3, 27), (7, 27), (9, 25), (9, 20), (6.5, 18), (6.5, 4)], 36)
    grip = forward - n * forward.dot(n)
    panel(orange, p + n * 11, (44, 9, 12), 3.5, 2, grip.normalized(), right)
    letter(shell, "COOLANT", spine, 0, 366, 11, .3, 0, 1)
    letter(shell, "TURN TO LOCK", spine, 0, 452, 6, .3, 0, 1)
    panel(rubber, spine.lift(0, 520, -1.5), (16, 47, 5), 6, 1.6, right, spine.slopes(0, 520)[1].normalized())


saddle_plan = [(-424, 775, 210, 64, 0), (-403, 781, 307, 113, 1), (-357, 778, 360, 138, 1), (-308, 771, 374, 136, 1),
               (-188, 752, 366, 114, 1), (-47, 742, 324, 118, 1), (92, 740, 270, 128, 1), (187, 757, 226, 104, 1),
               (250, 761, 185, 78, 1), (270, 756, 146, 42, 0)]


def saddle():
    """Upholstery: fluted top panel, French seams, piping and a stapled skirt."""
    height, width, depth = (line([(row[0], row[k]) for row in saddle_plan]) for k in (1, 2, 3))
    flutes = [-300 + 44 * i for i in range(10)]
    seam, belt = radians(57), radians(103)

    def surface(z, t, plain=False):
        c, q = cos(t), sin(t)
        x = width(z) / 2 * abs(q) ** .72 * (1 if q > 0 else -1)
        y = height(z) + depth(z) / 2 * abs(c) ** .72 * (1 if c > 0 else -1)
        lift = 0
        if not plain:
            a = abs(t)
            if a < seam and z > -340:
                near = min(abs(z - f - 14 * cos(t * 1.55)) for f in flutes)
                lift = 3.2 * (1 - 2.718 ** -(near / 9) ** 2) * min(1, (seam - a) / .16) - 1
            lift -= 3 * 2.718 ** -((a - seam) * 42) ** 2 + 2.2 * 2.718 ** -((a - belt) * 55) ** 2
        r = Vector((x, y - height(z), 0))
        return Vector((x, y, z)) + r.normalized() * lift
    zs = sorted({-424, -418, -411, -403, -392, -378, -357, 262, 267, 270} | set(range(-340, 260, 8)))
    ts = [radians(a) for a in (0, 9, 18, 27, 36, 44, 50, 53, 55.5, 57, 58.5, 61, 65, 72, 80, 90, 98, 101, 103, 105, 108,
                               116, 128, 145, 165)]
    ring = ts + [pi] + [-t for t in reversed(ts[1:])]
    sweep(rubber, [[surface(z, t) for t in ring] for z in zs])
    for s in sides:
        # Contrast piping stands in the main seam. Thread rows run each side of it.
        hose(dark, [surface(z, s * seam) for z in range(-404, 258, 11)], 2.9, 7)
        for row in (seam - .052, seam + .052, belt - .045):
            for k in range(92 if row < 1.5 else 74):
                z = -396 + k * (7 if row < 1.5 else 8.7)
                a, b = (surface(z + d, s * row) for d in (0, 4.6))
                n = (a - Vector((0, height(z), z))).normalized()
                w = n.cross((b - a).normalized()) * .75
                m = (a + b) / 2 + n * 1.1
                ends = [a + w - n * .2, a - w - n * .2, b - w - n * .2, b + w - n * .2, m - w, m + w]
                order = [(0, 5, 4, 1), (2, 4, 5, 3), (1, 4, 2), (0, 3, 5)]
                if (ends[5] - ends[0]).cross(ends[4] - ends[5]).dot(n) < 0:
                    order = [poly[::-1] for poly in order]
                emit(shell, ends, order)
        # Woven maker's tab caught in the rear seam.
        p = surface(-330, s * (seam + .16))
        n = (p - Vector((0, height(-330), -330))).normalized()
        tab = flat(p + n * 1.2, forward, forward.cross(n).normalized() * -s, n)
        skin(orange, tab, box(0, -6, 34, 17, 1.5), depth=1.4, roll=.4)
        letter(dark, "SOUNDER", tab, 0, -6, 6.4, .2, 0, s)


def gusset(points, x, s, thick=5):
    skin(alloy, flat((s * x, 0, 0), forward, up, (s, 0, 0)), fillet(points, 9), thick=thick, roll=1)


def frame():
    for s in sides:
        # Downtube, sill and rising rear stay are one bend. Beads mark every joint.
        main = bend([(s * 96, 772, 520), (s * 128, 560, 372), (s * 139, 246, 322), (s * 143, 241, -84),
                     (s * 156, 470, -330), (s * 176, 566, -500), (s * 182, 584, -930)], 74)
        hose(alloy, main, 19, 18)
        top = bend([(s * 150, 470, -318), (s * 146, 505, -150), (s * 134, 478, 349)], 60)
        hose(alloy, top, 13, 14)
        for p, axis, r in (((s * 150, 470, -318), top[1] - top[0], 13), ((s * 134.6, 478.4, 333), forward, 13)):
            weld(alloy, p, axis, r)
        gusset([(326, 262), (232, 256), (246, 276), (300, 300), (330, 344)], 150, s)
        for z in (-69, 195):
            rod(steel, (s * 123, 258, z), (s * 200, 258, z), 15, 2)
            weld(alloy, (s * 162, 255, z), right, 15.5)
    for z, y, x in ((322, 246, 136), (-84, 241, 140), (-560, 578, 172), (-930, 584, 178)):
        rod(alloy, (-x, y, z), (x, y, z), 15, 2, 14)
        for s in sides:
            weld(alloy, (s * (x - 15), y, z), right, 15.5)
    # Steering head: cast neck, machined cups and a through-bolted spine.
    loft(alloy, [(452, 772, 128, 92, 30), (520, 806, 138, 100, 30), (590, 833, 128, 94, 28), (640, 842, 108, 90, 26),
                 (700, 846, 92, 88, 26), (795, 846, 74, 84, 24)])
    for y, h, r in ((783.7, 14, 56), (904.3, 14, 56)):
        spin(steel, (0, y, 795), up, [(0, r - 1.5), (1.5, r), (h - 1.5, r), (h, r - 1.5)], 40)
    spin(alloy, (0, 0, 795), up, [(797, 52), (799, 54), (812, 54), (822, 47), (880, 47), (890, 54), (903, 54),
                                  (904.5, 52)], 40)
    for s in sides:
        # Neck webs run into the head like a casting, with a hung data plate between them.
        for v, z0, z1 in ((872, 610, 752), (816, 630, 752)):
            sweep(alloy, [profile(Vector((s * (line([(590, 62), (640, 53), (700, 46), (795, 38)])(z)), y, z)), right, up,
                                  h, 8, 2.5, 1)
                          for z, y, h in ((z0, v - 6, 6), (z0 + 25, v, 14), (z1 - 25, v, 14), (z1, v, 10))])
        for z in (632, 716):
            bolt(steel, (s * line([(590, 63.4), (640, 53.4), (700, 45.6), (795, 37)])(z), 844, z), (s, 0, 0), 6)
    spin(steel, (0, 850, 748), -right, [(43, 3), (44, 5), (48, -5), (52, 3), (55, 3), (57, 1.6)], 12, flats=6)
    placard(flat((0, 891, 668), right, forward, up), 0, 0, 62, 34,
            [("HELIOPAUSE YARDS", 6), ("TRK-1  No. 0007", 6.5), ("GVW 410 kg  9.6 kWh", 5.5)], 1)


def powerpack():
    # Dark inner case behind the machined covers.
    loft(dark, [(-128, 372, 250, 236, 40), (-112, 372, 268, 262, 46), (300, 378, 268, 262, 46), (326, 382, 246, 230, 40)])
    # The tail rises over the brake housings so both can swing up beneath it.
    # Below the saddle the pack stays under the fuel cell drawers.
    loft(dark, [(-840, 548, 258, 66, 26), (-790, 548, 292, 84, 34), (-715, 545, 292, 92, 36), (-645, 500, 284, 176, 50),
                (-420, 484, 262, 216, 52), (-252, 457, 245, 224, 50), (-214, 426, 236, 170, 48), (-150, 414, 232, 174, 48)])
    # Ribbed end cover with the service plug and breather, seen past the front tyre.
    nose = flat((0, 378, 330), right, up, forward)
    fix = [(x, y) for x in (-106, 106) for y in (-88, 0, 88)]
    skin(alloy, nose, box(0, 0, 240, 206, 14), depth=16, roll=2.4,
         pockets=[(round_(u, v, 6.5, 14), 2.8) for u, v in fix] + [(box(0, 34, 150, 92, 14), 6)])
    for u, v in fix:
        cap(steel, nose.lift(u, v, -2.6), forward, 3.9)
    for i in range(9):
        panel(alloy, nose.at(-60 + i * 15, 34) - forward * 3, (4, 82, 8), 1.6, .8)
    plug(nose.at(-52, -56), forward, 13)
    hose(orange, flex([nose.at(-52, -56) + forward * 42, (-56, 306, 392), (-88, 250, 392), (-112, 236, 350)]), 8, 12)
    spin(steel, nose.at(48, -52), forward, [(-1, 24), (4, 24), (4, -19), (14, -19), (16, 15)], 24, flats=6)
    placard(nose, 0, -84, 92, 22, [("96 V  2 x 4.8 kWh", 6), ("ISOLATE FIRST", 5.4)], -1)
    for s in sides:
        plate = flat((s * 146, 0, 0), forward, up, (s, 0, 0))
        bore = (-44, 392)
        window = box(140, 408, 190, 124, 15)
        drawn = fillet([(-136, 300), (-96, 274), (262, 274), (296, 300), (302, 470), (278, 494), (-108, 494), (-136, 466)],
                       18, None, 4)
        fix = [(-122, 312), (-122, 456), (22, 288), (22, 480), (120, 288), (120, 482), (258, 288), (264, 480),
               (284, 392), (-60, 478)]
        skin(alloy, plate, drawn, [window, round_(*bore, 70, 48)], thick=20, roll=2.4,
             pockets=[(round_(u, v, 6.5, 14), 2.8) for u, v in fix])
        for u, v in fix:
            cap(steel, plate.lift(u, v, -2), (s, 0, 0), 3.9)
        # Radiator core: tubes across, folded fins between, mesh guard proud of both.
        panel(dark, (s * 131, 408, 140), (196, 130, 10), 8, 2, forward, up)
        for i in range(8):
            panel(alloy, (s * 139, 354 + i * 15.5, 140), (188, 4, 10), 1.6, .6, forward, up)
        for i in range(47):
            bar(steel, (s * 138, 408, 47.5 + i * 4), (1, 122, 6), forward, up)
        grille = plate.raised(4)
        skin(steel, grille, box(140, 408, 206, 140, 18), [box(140 + a * 48.3, 408 + b * 31, 90, 56, 9) for a in sides
                                                         for b in sides], thick=5, roll=1.4)
        for a in sides:
            for b in sides:
                cap(steel, grille.at(140 + a * 97, 408 + b * 64), (s, 0, 0), 2.8)
        # Traction inverter end cap with concentric relief and a bolted ring.
        o = Vector((0, bore[1], bore[0]))
        a = right * s
        spin(dark, o, a, [(126, 69), (140, 69), (141, 60)], 40)
        spin(alloy, o, a, [(132, 66), (152, 66), (154, 64), (154, 52), (151, 50), (151, 44), (158, 41), (160, 38),
                           (160, 24), (157, 22), (157, 6)], 40)
        for i in range(24):
            t = i * tau / 24
            d = up * cos(t) + forward * sin(t)
            sweep(alloy, [profile(o + a * x + d * r, d.cross(a), a, 3, h, 1, 1)
                          for r, x, h in ((42, 153, 10), (47, 154, 11), (53, 153, 6))])
        for i in range(8):
            t = (i + .5) * tau / 8
            cap(steel, o + a * 154 + 58 * (up * cos(t) + forward * sin(t)), a, 3)
        seal = Field(lambda u, v, s=s: o + right * (s * 160) + v * (up * cos(u / 31) + forward * sin(u / 31)), a, (0, 31))
        letter(orange, "HIGH VOLTAGE", seal, 0, 31, 8.4, .3, 0, s)
        letter(dark, "IP 69", seal, pi * 31, 31, 8.4, .3, 180, s)
        # Sealed high voltage run from inverter to the fuel cell bays.
        entry = Vector((s * 156, 326, -106))
        plug(entry - right * s * 2, a, 10)
        hose(orange, flex([entry + a * 40, entry + a * 50 + up * 22 - forward * 8, (s * 196, 420, -146),
                           (s * 178, 478, -156), (s * 158, 512, -150)]), 7.4, 12)
        clip((s * 194, 424, -147), up, 7.4, (-s, 0, 0))
        placard(plate, 190, 312, 78, 24, [("INVERTER 96 V DC", 6.4), ("COOLANT  EG 50 / 50", 5.6)], s)
        # Contactor box in the bay behind the inverter.
        crate = Vector((s * 128, 424, -262))
        panel(alloy, crate, (128, 96, 44), 10, 3, forward, up)
        panel(dark, crate + a * 24, (118, 86, 7), 8, 2, forward, up)
        for i in range(6):
            panel(dark, crate + a * 28 + forward * (i * 13 - 20) - up * 14, (5, 40, 6), 2, 1, forward, up)
        for z in (-50, 50):
            for y in (-34, 34):
                cap(steel, crate + a * 27 + forward * z + up * y, a, 3)
        letter(shell, "K1  96 V", flat(crate + a * 27.6, forward, up, a), 0, 24, 11, .2, 0, s)
        # Coolant hose with worm-drive clamps.
        coolant = flex([(s * 118, 498, 262), (s * 132, 522, 268), (s * 128, 548, 282), (s * 108, 566, 290)])
        hose(rubber, coolant, 13, 14)
        spin(steel, coolant[4], (coolant[5] - coolant[3]).normalized(),
             [(-5, 13.4), (-5, 14.6), (5, 14.6), (5, 13.4)], 20, True)
        panel(steel, coolant[4] + a * 15, (13, 9, 8), 2, 1, forward, up)


def footboard(s):
    top = flat((s * 261, 290, 65), right, forward, up)
    holes = [slot(x, z, 30, 13) for x in (-46, 46) for z in range(-160, 170, 40)]
    fix = [(x, z) for x in (-66, 66) for z in (-176, 176)]
    skin(alloy, top, box(0, 0, 160, 404, 40, None, 6), holes, thick=4, roll=1.4,
         pockets=[(round_(u, v, 5, 10), 2.4) for u, v in fix])
    for u, v in fix:
        screw(steel, top.lift(u, v, -.8), up, 3.8)
    # Folded rim keeps a boot aboard.
    arc = box(0, 0, 160, 404, 40, 30, 6)
    ring = []
    for p in arc:
        n = Vector((max(-1, min(1, (abs(p.x) - 40) / 40 if abs(p.x) > 40 else 0)) * (1 if p.x > 0 else -1), 0,
                    max(-1, min(1, (abs(p.y) - 162) / 40 if abs(p.y) > 162 else 0)) * (1 if p.y > 0 else -1)))
        n.normalize()
        c = top.at(p.x, p.y)
        ring.append([c + n * a + up * b for a, b in ((-3, -14), (0, -14), (0, 6), (-1, 8), (-3, 8), (-4, 6))])
    sweep(alloy, ring, True)
    # Cleated rubber down the middle.
    panel(rubber, (s * 261, 291.5, 65), (56, 366, 5), 12, 1.5, right, forward)
    for i in range(16):
        for x in (-19, 0, 19):
            z = 65 - 169 + i * 22.5
            spin(rubber, (s * 261 + x, 293, z), up, [(0, 7.6), (3.8, 6)], 8)
    for z in (-69, 195):
        rod(steel, (s * 190, 272, z), (s * 326, 272, z), 9, 1.5, 12)
        panel(alloy, (s * 197, 266, z), (16, 34, 42), 5, 2)
        bolt(steel, (s * 197, 266, z + 21), forward, 5)


def pedals():
    # Forged rear brake pedal to starboard, park pawl lever to port.
    for s, tip in ((1, (252, 330, 318)), (-1, (246, 338, 318))):
        pivot = Vector((s * 176, 272, 236))
        rod(steel, pivot - right * 30, pivot + right * 14, 11, 1.5, 16)
        path = bend([pivot, (s * 190, 268, 290), (s * 200, 300, 330), (s * tip[0], tip[1], tip[2])], 24)
        hose(alloy, path, [9 - 2.5 * i / len(path) for i in range(len(path))], 10)
        end = Vector((s * tip[0], tip[1] + 4, tip[2]))
        panel(rubber if s > 0 else orange, end, (54, 28, 12), 6, 3, right, forward)
        for i in range(4):
            panel(steel if s > 0 else alloy, end + up * 6 + right * (i * 11 - 16.5), (3, 22, 2.6), 1, .6, right, forward)
        coil(steel, (s * 170, 262, 250), (s * 168, 262, 318), 6, 1.2, 8, 5, 10)


def skid():
    height = line([(-150, 246), (-104, 214), (-60, 205), (250, 205), (312, 212), (352, 250), (366, 290)])
    ribs = (-90, -45, 0, 45, 90)

    def at(x, z):
        bead = max((max(0, 1 - ((x - r) / 9) ** 2) ** 2 for r in ribs))
        return Vector((x, height(z) - 3.4 * bead - .0004 * x * x, z))
    field = Field(at, -up)
    holes = [slot(x, z, 40, 15, 90, 4) for x in (-67, -22, 22, 67) for z in (-20, 60, 140, 220)]
    fix = [(x, z) for x in (-118, 118) for z in (-90, 40, 170, 285)]
    skin(alloy, field, fillet([(-134, -140), (134, -140), (134, 330), (104, 362), (-104, 362), (-134, 330)], 20, 15),
         holes, depth=6, roll=1.2, grid=15, pockets=[(round_(u, v, 8, 12), 2.6) for u, v in fix])
    for u, v in fix:
        cap(steel, field.lift(u, v, -2), field.normal(u, v), 4.2)
    # Forged recovery eye through the front cross tube.
    eye = Vector((0, 268, 372))
    rings = []
    for i in range(24):
        t = i * tau / 24
        d = up * cos(t) + forward * sin(t)
        rings.append([eye + d * (22 + 7.5 * cos(k * tau / 8)) + right * 7.5 * sin(k * tau / 8) for k in range(8)])
    sweep(orange, rings, True)
    rod(steel, (0, 262, 318), (0, 266, 352), 11, 2, 14)


def deck():
    bodywork()
    saddle()
    frame()
    powerpack()
    skid()
    for s in sides:
        footboard(s)
    pedals()


def pivots():
    """Swing arm bearing carried under the frame on a cast hanger."""
    y, z = swing.y, swing.z
    rod(alloy, (-160, y, z), (160, y, z), 20, 2, 20)
    for s in sides:
        a = right * s
        hanger = [(-316, 452), (-404, 508), (-480, 548), (-474, 268), (-436, 246), (-398, 268), (-372, 380)]
        skin(alloy, flat((s * 167, 0, 0), forward, up, a), fillet(hanger, 16),
             [fillet([(-388, 420), (-446, 446), (-446, 336), (-412, 326)], 12)], thick=9, roll=1.6)
        weld(alloy, (s * 170, y, z), right, 23)
        rod(alloy, (s * 160, y, z), (s * 194, y, z), 23, 2, 24)
        spin(steel, (0, y, z), a, [(190, 12), (249, 12), (252, 17), (252, -12), (262, -12), (263, 10)], 24, flats=6)
        # Upper damper eye under the tray, and the frame end of the flexible brake line.
        head = Vector((s * damper_head.x, damper_head.y, damper_head.z))
        panel(alloy, head + up * 21, (44, 30, 52), 8, 3)
        for k in (-18.5, 18.5):
            panel(alloy, head + right * k, (34, 44, 6), 6, 1, forward, up)
        bolt(steel, head + a * 21, a, 6)
        rod(alloy, (s * 176, 566, -560), (s * 172, 548, -560), 6, 1, 10)
        ferrule((s * 172, 536, -560), up)


def arm(s):
    """One rear corner: half the brake housing, disc, caliper and a swing arm on its own bearing."""
    c = Vector((0, 290, -795))
    a = right * s
    rod(alloy, c + a * 14, c + a * 281.4, 30, 3, 28)
    spin(dark, c, a, [(20, 64), (24, 88), (34, 100)] +
         [(x, r) for i in range(5) for x, r in ((38 + 20 * i, 103), (42 + 20 * i, 103), (46 + 20 * i, 92),
                                                (54 + 20 * i, 92))] + [(138, 103), (142, 92), (146, 72), (150, 60)], 40)
    spin(steel, c, a, [(158, 66), (158, 120), (159, 121), (163, 121), (164, 120), (164, 66)], 52, True)
    spin(alloy, c, a, [(150, 52), (166, 52), (168, 50), (172, 40), (178, 38)], 36)
    for i in range(6):
        t = i * tau / 6
        cap(steel, c + a * 163.6 + 72 * (up * cos(t) + forward * sin(t)), a, 3.4)
    grab = c + a * 161 + forward * 104 + up * 18
    panel(orange, grab, (62, 74, 42), 13, 5, forward, up)
    panel(dark, grab + forward * -8, (50, 76, 9), 8, 1, forward, up)
    for y in (-22, 22):
        cap(steel, grab + a * 20.6 + up * y + forward * 12, a, 4)
    ferrule(grab + up * 51 + forward * 18, -up)
    # Cast arm: deep outer pocket with diagonal ribs, bearing boss at each end.
    side_view = flat((s * 243, 0, 0), forward, up, (s, 0, 0))
    drawn = fillet([(-852, 250), (-795, 232), (-738, 238), (-560, 246), (-436, 252), (-404, 268), (-404, 302),
                    (-440, 318), (-560, 350), (-660, 366), (-760, 360), (-850, 340), (-862, 292)], 22, None, 4)
    web = [fillet(p, 8) for p in ([(-734, 262), (-672, 264), (-692, 332), (-734, 328)],
                                  [(-650, 264), (-572, 268), (-592, 328), (-670, 336)],
                                  [(-550, 270), (-484, 274), (-494, 304), (-568, 322)])]
    skin(alloy, side_view, drawn, thick=40, roll=4, pockets=[(p, 13) for p in web])
    for z, y, r in ((-795, 290, 42), (swing.z, swing.y, 27)):
        spin(alloy, (0, y, z), a, [(196, r - 2), (198, r), (247, r), (249, r - 2), (249, r * .66)], 32)
    spin(steel, c, a, [(248, 26), (251, 26), (251, -22), (262, -22), (264, 20)], 24, flats=6)
    foot = Vector((s * damper_foot.x, damper_foot.y, damper_foot.z))
    panel(alloy, foot - up * 24, (44, 26, 46), 8, 3)
    for k in (-18.5, 18.5):
        panel(alloy, foot + right * k - up * 4, (34, 46, 6), 6, 1, forward, up)
    bolt(steel, foot + a * 21, a, 6)


# Coil-over with a piggyback reservoir, drawn upright with its lower eye at the origin.

def shock_spring(part):
    coil(orange, up * shock_seat, up * shock_collar, 28, shock_wire, 4, part=part)


def damper_eye(p):
    rod(alloy, p - right * 13, p + right * 13, 16, 2, 20)
    rod(rubber, p - right * 15, p + right * 15, 11, 1.5, 16)


def damper_body():
    damper_eye(Vector())
    spin(dark, (0, 0, 0), up, [(12, 14), (20, 22), (96, 22), (98, 20)], 24)
    for d, r, mat in ((24, 34, steel), (33, 35, alloy)):
        spin(mat, up * d, up, [(0, r - 1), (1, r), (7, r), (8, r - 1)], 32)
        for i in range(6):
            t = i * tau / 6
            u, v = basis(up)
            panel(dark, up * (d + 4) + (u * cos(t) + v * sin(t)) * r, (6, 5, 1.4), 1, .3, v * cos(t) - u * sin(t), up, 1)
    rod(alloy, (0, 14, -50), (0, 118, -50), 14, 4, 20)
    spin(orange, (0, 118, -50), up, [(-1, 11), (3, 11), (5, 9), (5, 5)], 18)
    panel(alloy, (0, 19, -28), (20, 14, 44), 5, 2)
    shock_spring("low")


def damper_rod():
    head = up * (damper_head - damper_foot).length
    damper_eye(head)
    rod(steel, up * 76, head - up * 10, 8, 1, 16)
    spin(alloy, up * shock_collar, up, [(0, 24), (0, 34), (2, 35), (5, 35), (7, 28), (10, 14)], 32)
    shock_spring("high")


def rack():
    pivots()
    # Folded tray, slotted lashing rails and a two-rail receiver.
    for z in (-560, -765, -970):
        panel(alloy, (0, 624, z), (500, 46, 34), 9, 3, right, up)
    top = flat((0, 672, -765), right, forward, up)
    pattern = [slot(x, z, 60, 13, 90, 4) for x in (-60, 0, 60) for z in (-150, 0, 150) if x or z] +         [slot(x, z, 46, 11, 0, 4) for x in (-206, 206) for z in (-196, 196)]
    skin(shell, top, box(0, 0, 532, 464, 46, None, 5), pattern, thick=26, roll=4)
    skin(alloy, flat((0, 650, -765), right, forward, up), box(0, 0, 520, 452, 42, None, 5), thick=8, roll=2)
    for s in sides:
        # The arch is fixed to the body, so it stands clear of the tyre at full bump.
        field = guard((396 * s, 345, -795), 226, -64, 60, 341)
        # Moulded tread where a boot lands when climbing over the wheel.
        tread = field.raised(2.8)
        skin(rubber, tread, box(35, 0, 176, 172, 16, 26), depth=3, roll=1.2, grid=26)
        for i in range(8):
            for k in (-1, 0, 1):
                u = 35 + (i - 3.5) * 20
                panel(rubber, tread.lift(u, k * 54, .6), (44, 9, 3.6), 3, 1.1, right, tread.slopes(u, 0)[0].normalized())
        letter(dark, "NO LASHING", field, -150, 0, 15, .35, -90, -1)
        rail = flat((s * 268, 0, 0), forward, up, (s, 0, 0))
        skin(alloy, rail, fillet([(-990, 640), (-540, 640), (-526, 664), (-540, 694), (-990, 694), (-1002, 668)], 9),
             [slot(z, 676, 34, 13) for z in (-970, -910, -765, -620, -560)] +
             [round_(z, 655, 4.6, 10) for z in range(-960, -539, 60)], thick=5, roll=1.2)
        for z in range(-960, -539, 60):
            cap(steel, rail.at(z, 655), (s, 0, 0), 4)
        # Folding D rings at the four corners.
        for z in (-940, -590):
            ring = bend([(s * 222, 681, z - 20), (s * 246, 681, z - 20), (s * 246, 681, z + 20), (s * 222, 681, z + 20)], 14)
            hose(steel, ring + [Vector((s * 222, 681, z - 18))], 3.6, 8)
            panel(alloy, (s * 224, 676, z), (18, 34, 10), 4, 1.5, right, forward)
            for k in (-11, 11):
                cap(steel, (s * 224, 680.5, z + k), up, 2.6, 6)
        # Feet bear on ribbed strips at y=716.
        panel(steel, (s * 158, 690, -765), (108, 268, 38), 10, 3, right, forward)
        panel(rubber, (s * 158, 709, -765), (92, 252, 10), 7, 2, right, forward)
        for i in range(12):
            panel(rubber, (s * 158, 713.4, -765 + (i - 5.5) * 20), (86, 11, 5.2), 2.5, 1, right, forward)
        # Over-centre clamps stand outside the 460 x 260 mm footprint.
        for z in (-865, -665):
            panel(alloy, (247 * s, 698, z), (26, 54, 62), 9, 3)
            for k in (-20, 20):
                rod(steel, (s * 236, 728, z + k), (s * 262, 728, z + k), 5.5, 1, 10)
            panel(alloy, (244 * s, 731, z), (15, 44, 26), 6, 2)
            panel(orange, (257 * s, 729, z), (12, 62, 34), 5, 2.5)
            for k in range(4):
                panel(orange, (263.4 * s, 712 + k * 8, z), (24, 3, 2.4), 1, .5, forward, up)
            rod(steel, (258 * s, 703, z), (270 * s, 703, z), 6, 1, 10)
            cap(steel, (s * 260, 684, z - 22), (s, 0, 0), 3.4)
            cap(steel, (s * 260, 684, z + 22), (s, 0, 0), 3.4)
        # Folded brackets bolt the arch to the rail, with a stay to the rear hoop.
        for z in (-893, -697):
            y = 345 + (341 ** 2 - (z + 795) ** 2) ** .5
            panel(alloy, (s * 276.5, y + 2, z), (7, 26, 36), 3, 1, right, up)
            panel(alloy, (s * 294, y + 1, z), (40, 36, 6), 5, 1.5, right, forward)
            for k in (-9, 9):
                cap(steel, (s * 302, y + 4, z + k), up, 3)
        stay((s * 280, 562, -1040), (s * 200, 585, -930), (-s, 0, 0))
        # Elastomer skirt keeps the rear tread from flinging grit onto a following rider.
        x = 396 * s
        flap = Field(lambda x, y: Vector((x, y, -1109)), -forward, (x, 400))
        skin(rubber, flap, fillet([(x - 100, 318), (x + 100, 318), (x + 106, 506), (x - 106, 506)],
                                  16, 24), thick=6, roll=1.6, grid=24)
        letter(rubber, "SOUNDER", flap, x, 380, 34, 1.6, 0, 1, True)
        letter(rubber, "KEEP 12 M CLEAR", flap, x, 344, 13, 1.2, 0, 1, True)
        panel(alloy, (x, 492, -1112), (206, 20, 5), 4, 1.4)
        for dx in (-84, -28, 28, 84):
            bolt(steel, (x + dx, 492, -1114.6), -forward, 4.2)
        # Tail lamp: gasketed housing, red outer lens over moulded prisms.
        o = Vector((129 * s, 616, -994))
        panel(dark, o, (196, 62, 38), 19, 5)
        skin(alloy, flat(o - forward * 20, right, up, -forward), box(0, 0, 186, 54, 17), [box(0, 0, 162, 32, 10)],
             thick=6, roll=1.6)
        panel(brake, o - forward * 20, (160, 30, 7), 9, 2.5)
        for i in range(23):
            bar(brake, o + Vector(((i - 11) * 6.6, 0, -24)), (3.6, 23, 3.4), right, up, .8)
        for x in sides:
            screw(steel, o + Vector((x * 87, 0, -20.4)), -forward, 2.8)
        # Recovery hook on a doubled bracket.
        hook = Vector((s * 60, 566, -988))
        panel(alloy, hook + forward * 8, (46, 58, 12), 8, 2.5)
        for y in (-18, 18):
            bolt(steel, hook + up * y + forward * 1.6 - right * 14, -forward, 5)
        hose(orange, bend([hook + forward * 4, hook + Vector((0, 0, -34)), hook + Vector((0, 32, -34)),
                           hook + Vector((0, 32, -10))], 15), 7, 10)
    # Machine plate between the receiver strips.
    plate = flat((0, 672, -765), right, forward, up)
    letter(dark, "RECEIVER A", plate, 0, 108, 20, .4)
    letter(orange, "MAX 60 kg", plate, 0, -112, 20, .4)
    tail = flat((0, 616, -986), right, up, -forward)
    panel(alloy, (0, 616, -982), (56, 62, 9), 6, 2)
    placard(tail.raised(.6), 0, 0, 52, 40, [("SR-07", 13), ("REG. SOUNDER", 5)], 1)


def bottle(o, s):
    """Breathing air, standing over o on one side of either vehicle."""
    # Wound pressure vessel in a painted overwrap with a rolled base ring.
    spin(dark, o, up, [(341, 34), (343, 44), (353, 50), (355, 48)], 32)
    spin(shell, o, up, [(342, 30), (349, 46), (361, 58), (375, 65), (386, 67), (446, 67), (447, 66.2), (449, 66.2),
                        (450, 67), (536, 67), (537, 66.2), (539, 66.2), (540, 67), (606, 67), (628, 63), (645, 53),
                        (657, 38), (662, 24)], 40)
    spin(orange, o, up, [(586, 67.1), (588, 67.6), (604, 67.6), (606, 67.1)], 40)
    label = Field(lambda u, y: o + up * y + 67 * (right * s * cos(u / 67) + forward * sin(u / 67)), (s, 0, 0), (0, 490))
    letter(dark, "O2", label, 0, 502, 40, .35, 0, s)
    letter(dark, "BREATHING AIR", label, 0, 470, 10.5, .35, 0, s)
    letter(dark, "300 bar  6.8 L  EXP 09/41", label, 0, 457, 6, .35, 0, s)


def bottle_valve(o, s):
    """Valve body, burst disc and a contents gauge that faces the rider."""
    spin(orange, o, up, [(656, 31), (658, 33), (676, 33), (679, 30)], 36)
    rod(alloy, o + up * 676, o + up * 742, 19, 3, 20)
    panel(alloy, o + up * 712, (44, 30, 44), 8, 3)
    face = (forward * .6 + right * s * .55 + up * .58).normalized()
    dial = o + up * 706 + forward * 30 + right * s * 12
    rod(steel, o + up * 706, dial, 5, 1, 10)
    spin(steel, dial, face, [(-8, 15), (-6, 17), (3, 17), (4.4, 16), (4.4, 14), (2, 13.4)], 28)
    spin(shell, dial, face, [(-2, 13.6), (2.1, 13.4)], 24)
    across = up.cross(face).normalized()
    over = face.cross(across)
    clock = flat(dial + face * 2.1, across, over, face)
    for k in range(9):
        t = radians(-130 + k * 32.5)
        q = Vector((sin(t), cos(t)))
        panel(brake if k < 2 else dark, clock.at(q.x * 11, q.y * 11) + face * .2, (.9, 3.4, .5), .3, .1,
              across * q.y - over * q.x, across * q.x + over * q.y, 1)
    needle = Vector((.64, .77))
    panel(orange, clock.at(needle.x * 4, needle.y * 4) + face * .7, (1.4, 13, .6), .5, .15,
          across * needle.y - over * needle.x, across * needle.x + over * needle.y, 1)
    rod(brake, o + up * 716 - right * s * 20, o + up * 716 - right * s * 36, 7, 1.2, 6)


def swivel(x, z, low, rings):
    """Standpipe on a bottle's valve. The hose to a suit leaves straight up at rings * 9 + 154 over its foot."""
    top = low + 37 + 9 * rings
    rod(steel, (x, low, z), (x, top + 98, z), 17)
    spin(steel, (x, low + 13, z), up, [(0, 26), (3, 27), (3, -24), (15, -24), (17, 21)], 24, flats=6)
    spin(dark, (x, 0, z), up, [(low + 29, 20), (low + 31, 22)] +
         [(low + 37 + 9 * i + d, r) for i in range(rings) for d, r in ((0, 21.6), (3, 23.6), (6, 23.6))] +
         [(top + 2, 22), (top + 4, 20)], 24)
    spin(orange, (x, 0, z), up, [(top + 3, 25), (top + 6, 30), (top + 12, 31), (top + 52, 31), (top + 58, 30), (top + 62, 25)], 32)
    for i in range(12):
        t = i * tau / 12
        d = right * cos(t) + forward * sin(t)
        panel(orange, (x + d.x * 31, top + 32, z + d.z * 31), (5, 34, 4), 1.8, .9, up.cross(d), up)
    spin(alloy, (x, 0, z), up, [(top + 55, 24), (top + 58, 26), (top + 70, 26), (top + 71, 23), (top + 75, 23), (top + 76, 26), (top + 96, 26),
                              (top + 99, 24)], 32)
    spin(steel, (x, 0, z), up, [(top + 91, 18), (top + 113, 18), (top + 117, 15), (top + 117, 9), (top + 91, 9)], 24, True)


def air():
    for s in sides:
        x = s * 240
        o = Vector((x, 0, -419))
        bottle(o, s)
        for y in (387, 568):
            # Rolled strap over a rubber liner, drawn up by a T-bolt.
            rod(alloy, (s * 146, y + 13, -419), (x, y + 13, -419), 20)
            spin(rubber, o + up * y, up, [(0, 66), (0, 69.4), (27, 69.4), (27, 66)], 40, True)
            spin(steel, o + up * y, up, [(4, 69), (4, 71.4), (5, 72), (22, 72), (23, 71.4), (23, 69)], 40, True)
            t = radians(38)
            d = right * s * cos(t) + forward * sin(t)
            w = up.cross(d)
            for k in (-15, 15):
                panel(steel, o + up * (y + 13.5) + d * 77 + w * k, (16, 19, 4), 4, 1, d, up, 2)
            rod(steel, o + up * (y + 13.5) + d * 79 - w * 26, o + up * (y + 13.5) + d * 79 + w * 28, 3.4, .8, 10)
            spin(steel, o + up * (y + 13.5) + d * 79 + w * 17, w, [(0, 5), (0, -6.4), (6, -6.4), (7, 5)], 12, flats=6)
        bottle_valve(o, s)
    hose(steel, bend([(-240, 724, -419), (-240, 724, -499), (240, 724, -499), (240, 724, -419)], 24), 10, 14)
    for x in (-150, 150):
        clip((x, 724, -499), right, 10, up)
        panel(alloy, (x, 700, -505), (24, 40, 22), 5, 2)
    # Vertical swivel above the highest point of the loaded case.
    swivel(240, -419, 729, 26)


def export(stream, name, origin=(0, 0, 0), crease=53):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    for i, color in enumerate(colors):
        material = bpy.data.materials.get(str(i)) or bpy.data.materials.new(str(i))
        material.diffuse_color = [((color >> j & 255) / 255) ** 2.2 for j in (16, 8, 0)] + [1]
        material.roughness = .35 if i != rubber else .65
        material.metallic = .73 if i in (alloy, steel) else .1
        shader = material.node_tree.nodes.get("Principled BSDF")
        shader.inputs["Base Color"].default_value = material.diffuse_color
        shader.inputs["Metallic"].default_value = material.metallic
        shader.inputs["Roughness"].default_value = material.roughness
        mesh.materials.append(material)
    mesh.polygons.foreach_set("material_index", slots)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=[face for face, closed in zip(bm.faces, solid) if closed])
    bm.normal_update()
    for face in bm.faces:
        face.smooth = True
    for edge in bm.edges:
        edge.smooth = edge.calc_face_angle(0) < radians(crease)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    assert not mesh.validate()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    # Weight split normals by area, or every flat face shades like a pillow into its bevels.
    weighted = obj.modifiers.new("Area", "WEIGHTED_NORMAL")
    weighted.keep_sharp, weighted.weight = True, 90
    shaded = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    obj.modifiers.clear()
    obj.data = mesh = shaded
    surfaces = [({}, []) for _ in colors]
    pts = mesh.vertices
    normals = mesh.corner_normals
    for tri in mesh.loop_triangles:
        if not tri.area:
            # A distant mesh may fold a sliver flat. The full one never does.
            assert crease != 53, (name, tri.center)
            continue
        for li in reversed(tri.loops):  # Blender Z up to Unity Y up changes handedness.
            x, z, y = pts[mesh.loops[li].vertex_index].co
            nx, nz, ny = normals[li].vector
            vertex = pack("<6f", x - origin[0], y - origin[1], z - origin[2], nx, ny, nz)
            unique, indices = surfaces[tri.material_index]
            indices.append(unique.setdefault(vertex, len(unique)))
    # Each finish owns a run of vertices, so 16-bit indices still reach a larger mesh.
    used = [(i, unique, indices) for i, (unique, indices) in enumerate(surfaces) if indices]
    total = sum(len(unique) for _, unique, _ in used)
    stream.write(pack("<II", total, len(used)))
    for _, unique, _ in used:
        assert len(unique) < 65536
        stream.write(b"".join(unique))
    first = 0
    for i, unique, indices in used:
        stream.write(pack("<III", i, len(indices), first))
        stream.write(pack(f"<{len(indices)}H", *indices))
        first += len(unique)
    print(f"{name}: {total} vertices, {len(mesh.loop_triangles)} triangles")
    verts.clear()
    faces.clear()
    slots.clear()
    solid.clear()
    return obj


def preview(path):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 7
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1000, 640
    scene.render.resolution_percentage = 100
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.35, .38, .42)
    bpy.ops.mesh.primitive_plane_add(size=35)

    def aim(obj):
        obj.rotation_euler = (Vector((0, 0, .5)) - obj.location).to_track_quat("-Z", "Y").to_euler()

    for point, power in [((3, 2, 4), 440), ((-2, -3, 3), 550), ((0, 0, 5), 200)]:
        bpy.ops.object.light_add(type="AREA", location=point)
        softbox = bpy.context.object
        softbox.data.energy = power
        softbox.data.size = 3.5
        aim(softbox)
    bpy.ops.object.camera_add(location=(3.6, 2.4, 1.9))
    scene.camera = bpy.context.object
    scene.camera.data.lens = 61
    aim(scene.camera)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def check_clearance(part):
    def tree(obj, *moves, skip=lambda x, y, z: False):
        """Moves run in order: an angle about x or the steering axis, or a rise, all about a point in mm."""
        points = [(v.co + obj.location) * 1000 for v in obj.data.vertices]
        for kind, amount, x, y, z in moves:
            at = Vector((x, z, y))
            if kind == "rise":
                points = [p + Vector((0, 0, amount)) for p in points]
            else:
                turn = Matrix.Rotation(amount, 3, "X" if kind == "roll" else "Z")
                points = [at + turn @ (p - at) for p in points]
        faces = [f.vertices[:] for f in obj.data.polygons if not all(skip(q.x, q.z, q.y) for q in (points[i] for i in f.vertices))]
        return BVHTree.FromPolygons(points, faces), points, faces

    chassis, fork, foot, front = (part[k] for k in ("Chassis", "Fork", "Fork foot", "Front wheel"))
    # The receiver pad touches the case. Allow no metal through its footprint.
    for vertex in chassis.data.vertices:
        x, z, y = vertex.co
        assert abs(x) >= .23 or abs(z + .765) >= .13 or y <= .716001, vertex.co
    pinned = lambda x, y, z: hypot(y - swing.y, z - swing.z) < 30  # noqa: E731
    body, bearing = tree(chassis), tree(chassis, skip=pinned)
    # A stanchion belongs inside its slider.
    head = tree(fork, skip=lambda x, y, z: hypot(abs(x) - 128, z - 795) < 22)
    clash = []

    def apart(a, b, *where):
        for face, _ in a[0].overlap(b[0])[:1]:
            x, z, y = a[1][a[2][face][0]]
            clash.append((*where, f"at {x:.0f} {y:.0f} {z:.0f}"))
    for steer in range(-36, 37, 6):
        turn = ("steer", radians(steer), 0, 0, 795)
        apart(body, tree(fork, turn), "Steering head binds", steer)
        for rise in (-drop[0], 0, 45, 90, bump[0]):
            lift = ("rise", rise, 0, 0, 0)
            apart(body, tree(foot, lift, turn), "Fork foot hits chassis", steer, rise)
            apart(body, tree(front, lift, turn), "Tire hits chassis", steer, rise)
    for rise in (-drop[0], 0, 45, 90, bump[0]):
        lift = ("rise", rise, 0, 0, 0)
        apart(head, tree(foot, lift), "Fork foot hits yoke", rise)
        for spin_ in (0, 5, 17, 34):
            wheel = tree(front, ("roll", radians(spin_), 0, 290, 795), lift)
            apart(tree(foot, lift), wheel, "Axle or guard rubs front tire", rise, spin_)
            apart(head, wheel, "Front tire hits fork", rise)
    reach = swing.z + 795
    corners = {}
    for s, name in ((-1, "Port arm"), (1, "Starboard arm")):
        wheel = part["Drive wheel"] if s > 0 else part["Port wheel"]
        for rise in (-drop[1], 0, 25, 50, bump[1]):
            angle = asin((290 - swing.y + rise) / reach) - asin((290 - swing.y) / reach)
            swung = ("roll", -angle, 0, swing.y, swing.z)
            corners[s, rise] = tree(part[name], swung)
            apart(bearing, tree(part[name], swung, skip=pinned), "Swing arm hits chassis", s, rise)
            for spin_ in (0, 5, 17, 34):
                moved = tree(wheel, ("roll", radians(spin_), 0, 290, -795), swung)
                apart(body, moved, "Rear drive interference", s, rise, spin_)
                apart(corners[s, rise], moved, "Swing arm rubs tire", s, rise, spin_)
    for (s, rise), one in corners.items():
        for (k, other), two in corners.items():
            if s < k:
                apart(one, two, "Rear housings touch", rise, other)
    assert not clash, "\n".join(map(str, clash))


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    stream = io.BytesIO()
    stream.write(b"TRK3")
    part = {}

    def finish(name, origin=(0, 0, 0), at=None):
        """Origin is the moving part's pivot in the drawing. At is where a part drawn at its own pivot sits."""
        part[name] = obj = export(stream, name, tuple(k * .001 for k in origin))
        if at:
            obj.location = (at[0] * .001, at[2] * .001, at[1] * .001)
    # TrikeModel.cs reads the parts in this order and hangs them at these pivots.
    deck()
    rack()
    air()
    finish("Chassis")
    steering()
    finish("Fork", (0, 290, 795))
    fork_foot()
    finish("Fork foot", (0, 290, 795))
    for s in sides:
        fork_spring(s, "middle")
    finish("Fork springs", (0, fork_seat + seat(fork_wire), 795))
    front_wheel()
    finish("Front wheel", at=(0, 290, 795))
    arm(-1)
    finish("Port arm", swing)
    arm(1)
    finish("Starboard arm", swing)
    damper_body()
    finish("Damper body")
    damper_rod()
    finish("Damper rod", (0, (damper_head - damper_foot).length, 0))
    shock_spring("middle")
    finish("Damper spring", (0, shock_seat + seat(shock_wire), 0))
    drive_wheel()
    finish("Drive wheel", at=(389, 290, -795))
    scene = bpy.context.collection
    for s in sides:
        for name in ("Damper body", "Damper rod", "Damper spring"):
            copy = part[name].copy()
            scene.objects.link(copy)
            tilt = up.rotation_difference(damper_head - damper_foot).angle
            copy.location = (s * damper_foot.x * .001, damper_foot.z * .001, damper_foot.y * .001)
            copy.rotation_euler = (-tilt, 0, 0)
    for name in ("Damper body", "Damper rod", "Damper spring"):
        scene.objects.unlink(part[name])
    part["Port wheel"] = part["Drive wheel"].copy()
    scene.objects.link(part["Port wheel"])
    part["Port wheel"].location.x *= -1
    for obj in scene.objects:
        if obj.rotation_euler.x:
            continue
        for vertex in obj.data.vertices:
            x, z, y = vertex.co + obj.location
            assert abs(x) <= .52 and abs(z) <= 1.125 and -.001 <= y <= 1.5, (obj.name, x, y, z)
    check_clearance(part)
    data = gzip.compress(stream.getvalue(), mtime=0)
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)
    if "--" in sys.argv:
        preview(sys.argv[sys.argv.index("--") + 1])


if __name__ == "__main__":
    build()
