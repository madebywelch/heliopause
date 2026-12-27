"""Build the removable fuel cell, its receiver and Sounder's charging dock.

Run blender -b -t 2 -P Tools/Blender/fuel_cell.py. Append -- /tmp/cell for CPU studio renders.
Millimetres about the centre of the cell on right, up and forward axes. The face with the
charge window looks along -forward and the cell seats by sliding +forward onto its connector.
"""
import gzip
import io
from math import cos, radians, sin
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import trike  # noqa: E402
import trike_geometry as geometry  # noqa: E402
from trike_geometry import (  # noqa: E402
    bend, box, cap, fillet, flat, flex, forward, hose, letter, panel, profile, right, rod, round_, screw, skin,
    slot, spin, sweep, up)

DEST = trike.DEST.with_name("FuelCell.bytes")
# The first six finishes are FreightCase.Palette, shared with the trike. Gold is the contacts.
rubber, alloy, shell, orange, steel, dark, gold, blue = range(8)
trike.colors = trike.colors[:6] + (0xe0b054, 0x31525a)
sides = (-1, 1)
front = -forward
PIVOT = Vector((0, 52, 0))      # Bail, on the end frames above the centre of mass
GRIP = Vector((0, -45, -43))    # Centre of the folded grip
LEVER = Vector((121, 51, -49))  # Hinge of the locking lever
RUNNER = -48                    # Height of the drawer runners
WINDOW, READOUT, STEP = (-47, 33), (67, 33), 30.4


def face(z, u=right, v=up):
    return flat((0, 0, z), u, v, front)


def ring(mat, field, outer, inner, thick, roll=.8):
    skin(mat, field, outer, [inner], thick=thick, roll=roll)


# Cell

def extrusion():
    """One finned heatsink drawing swept between the end frames, with the cells potted inside."""
    top, back, low = 71, 47, -66
    loop = [(-24, low), (-24, -60)]
    # Five fins stand behind the grip, where an open hand never closes them off.
    for i in range(5):
        y = -57 + i * 8.6
        loop += [(-15, y), (-15, y + 4.8), (-24, y + 4.8), (-24, y + 8.6)]
    loop += [(-24, -13), (-42, -13), (-42, 60), (-36, top)]
    for i in range(8):
        z = -30 + i * 9.2
        loop += [(z, top), (z, top - 11), (z + 5.4, top - 11), (z + 5.4, top)]
    loop += [(back - 5, top), (back, top - 5)]
    for y in (52, 41):
        loop += [(back, y + 6), (back - 8, y + 6), (back - 8, y), (back, y)]
    for y in (-42, -53):
        loop += [(back, y + 6), (back - 8, y + 6), (back - 8, y), (back, y)]
    loop += [(back, low + 5), (back - 5, low)]
    cut = []
    for p in loop:  # Coincident corners would leave zero-area walls.
        if not cut or (Vector(p) - Vector(cut[-1])).length > .01:
            cut.append(p)
    sweep(alloy, [[Vector((x, y, z)) for z, y in cut] for x in (-143, 143)])
    for s in sides:
        # Compressed end gasket shows as a black line beside each casting.
        panel(rubber, (s * 141.4, 2, 9), (74, 134, 3), 10, .8, forward, up)


def end_frame(s):
    out = (s, 0, 0)
    at = flat((s * 162, 0, 0), forward, up, out)
    outline = fillet([(-34, -64), (-27, -73), (38, -73), (53, -60), (53, 54), (38, 72), (-32, 72), (-43, 60), (-43, -8),
                      (-33, -18)], [5, 5, 8, 8, 8, 8, 8, 8, 6, 6], None, 4)
    # Lightening pockets leave a diagonal rib from the bail pivot to each foot.
    webs = [fillet(p, 5) for p in ([(-33, 30), (-33, 2), (-16, -10), (-16, 24)], [(16, 22), (43, 36), (43, 6), (16, -6)],
                                   [(-8, 14), (8, 14), (8, -26), (-8, -26)])]
    bolts = [(37, 57), (-29, 56), (41, -28), (-19, -26)]
    skin(alloy, at, outline, thick=20, roll=2.2, pockets=[(p, 6) for p in webs] +
         [(round_(u, v, 5.4, 14), 4) for u, v in bolts])
    for u, v in bolts:
        cap(steel, at.lift(u, v, -3.8), out, 2.7)
    # Drawer runner: hardened channel let into the casting, flared at the back.
    for v in (RUNNER - 7.2, RUNNER + 7.2):
        panel(steel, at.lift(14, v, 1.4), (76, 3.2, 5), 1.2, .7, forward, up)
    panel(dark, at.lift(14, RUNNER, .5), (78, 11.4, 1.6), 1.5, .4, forward, up)
    # Bail trunnion with a detent disc.
    pivot = Vector((s * 162, PIVOT.y, PIVOT.z))
    spin(steel, pivot, out, [(-2, 15), (.6, 15), (1.4, 14), (1.4, 8), (9.2, 8), (9.2, 12.6), (11.4, 12.6), (12, 11.6),
                             (12, -6), (9.6, -5.6)], 28, flats=6)
    # Elastomer corners take the drop. They stand proud of every casting.
    for y, z, a, b in ((-64, 42, 24, 20), (-64, -27, 24, 20), (64, 42, 24, 16), (64, -31, 24, 16)):
        panel(rubber, (s * 152.5, y + (-1.6 if y < 0 else 1.5), z), (24, a - 4, b), 5, 2.4, right, up)
    letter(shell, "HC-1", at, 24, -62, 8, .3, 0, s)


def armour():
    """Ivory front plate. Window, readout and lever are gasketed into it."""
    at = face(-51)
    outline = fillet([(-139, -15), (-126, -20), (126, -20), (139, -15), (139, 59), (132, 66), (-132, 66), (-139, 59)],
                     [6, 6, 6, 6, 5, 5, 5, 5], 26, 4)
    window, readout = box(*WINDOW, 163, 38, 9), box(*READOUT, 50, 38, 9)
    lever = fillet([(107, -14), (135, -14), (135, 57), (107, 57)], 7)
    fix = [(-129, -4), (98.4, -9), (98.4, 58)]
    skin(shell, at, outline, [window, readout, lever] + trike.lands(fix, 2.7), thick=9, roll=2, grid=24)
    trike.fixings(at, fix, 2.7)
    # Lever well.
    panel(dark, (121, 21, -43.4), (31, 74, 3), 6, .8)
    for (u, v), w in ((WINDOW, 163), (READOUT, 50)):
        ring(rubber, at.raised(1.3), box(u, v, w + 2.4, 40.4, 10), box(u, v, w - 6, 32, 7), 6, 1)
        ring(steel, at.raised(.2), box(u, v, w - 5.4, 32.6, 7), box(u, v, w - 9.4, 28.6, 5.4), 6, .7)
        panel(dark, (u, v, -43.6), (w - 8, 30, 2.4), 6, .5)
    # Blackened ribs between the light guides give each segment its own cell.
    for i in range(4):
        panel(dark, (WINDOW[0] + (i - 1.5) * STEP, WINDOW[1], -46.4), (2.4, 28, 5.2), .9, .5)
    letter(dark, "FUEL CELL", at, -73, 2.4, 17.5, .35)
    letter(dark, "4.8 kWh   96 V   24 kg", at, -73, -10.8, 8, .35)
    # Bar code and serial, printed where a handheld reader finds them.
    x = 12
    for i, w in enumerate((2, 1, 1, 3, 1, 2, 1, 1, 2, 3, 1, 1, 2, 1, 3, 1, 1, 2, 2, 1, 1, 3, 1, 2)):
        if i % 2 == 0:
            skin(dark, at.raised(.3), box(x + w * .6, 1, w * 1.2, 9.4, .2), depth=.3, roll=.1)
        x += w * 1.2 + .3
    letter(dark, "SN HC-0417-07", at, 36, -10, 7, .35)
    # Chevrons point the way the lever locks.
    for i in range(2):
        z = at.raised(.3)
        skin(orange, z, [Vector(p) for p in ((76 + i * 9, -12), (81 + i * 9, -4.5), (76 + i * 9, 3), (80 + i * 9, 3),
                                             (85 + i * 9, -4.5), (80 + i * 9, -12))], depth=.5, roll=.15)
    # Orange carrier strip along the upper edge joins the plate to the fins.
    panel(orange, (0, 64.6, -44.4), (236, 6.5, 9), 2.4, 1)
    for x in (-104, 0, 104):
        screw(steel, (x, 67.8, -44.4), up, 2.3)


def connector():
    """Floating blind-mate half: guide bushes, seal, two power sockets and a signal row."""
    back = flat((0, 0, 47), right, up, forward)
    skin(alloy, back.raised(5), fillet([(-92, -30), (92, -30), (92, 30), (-92, 30)], 9),
         [box(0, 0, 112, 38, 8)] + [round_(s * 74, 0, 9.6, 24) for s in sides], thick=5, roll=1.6)
    for s in sides:
        spin(steel, (s * 74, 0, 50), forward, [(0, 11), (2.6, 11), (3.2, 10), (1.4, 7), (-2.8, 6.4), (-2.8, 9)], 24, True)
        spin(dark, (s * 74, 0, 47.1), forward, [(0, 7), (.6, 7)], 14)
        for v in (-22, 22):
            screw(steel, (s * 74, v, 52.4), forward, 3)
    ring(rubber, back.raised(6.6), box(0, 0, 116, 42, 10), box(0, 0, 105, 31, 7), 7, 1.6)
    panel(dark, (0, 0, 45.4), (108, 34, 6), 6, .8)
    for s in sides:
        # Finger-proof collars around recessed gold barrels.
        spin(dark, (s * 36, 0, 48), forward, [(0, 12), (4.6, 12), (5.4, 11.2), (5.4, 8.4), (0, 8.2)], 24, True)
        spin(gold, (s * 36, 0, 48), forward, [(0, 8), (3.6, 7.6), (4, 7), (4, 5.4), (.6, 5)], 24)
    for i in range(10):
        for v in (-5, 5):
            panel(gold, ((i - 4.5) * 4, v, 49.4), (2.3, 5.6, 2.6), .7, .4)
    panel(dark, (0, 0, 49), (44, 3, 5), 1, .4)
    letter(orange, "96 V DC", back.raised(5), 0, -35.4 + 11, 6.4, .3, 0, -1)
    # Service port and relief valve share the finned back, clear of the seal.
    spin(steel, (112, 24, 46), forward, [(0, 9), (2, 9), (3, -7), (6, -7), (6.8, 5)], 18, flats=6)
    spin(orange, (-112, 24, 46), forward, [(0, 8), (3.6, 8), (4.4, 7), (4.4, 3), (2, 2.4)], 20)


def cell():
    extrusion()
    for s in sides:
        end_frame(s)
    armour()
    connector()
    # Feet: ribbed runners under the core, so it sits level on grit.
    for s in sides:
        panel(rubber, (s * 96, -69, 10), (54, 78, 12), 6, 2.4, right, forward)
        for i in range(6):
            panel(rubber, (s * 96, -74.6, -20 + i * 12), (46, 5, 2.6), 1.4, .8, right, forward)
    # Class plate under the fins, read when it lies on its back.
    low = flat((0, -66, 12), right, forward, -up)
    trike.placard(low, 0, 0, 96, 42, [("SOLID OXIDE  TYPE HC-1", 6.4), ("RECHARGE 96 V  60 A", 5.8),
                                      ("DO NOT OPEN", 6.4)], -1)


def bail():
    """Forged arms and an overmoulded grip, sized for the suit's closed glove."""
    reach = GRIP - PIVOT
    along = reach.normalized()
    across = right.cross(along)
    for s in sides:
        at = flat(PIVOT + right * s * 170.6, along, across, (s, 0, 0))
        n = reach.length
        arm = fillet([(-14, -9), (-9, -14), (9, -14), (20, -9), (n - 14, -7.5), (n + 6, -10), (n + 11, 0), (n + 6, 10),
                      (n - 14, 7.5), (20, 9), (9, 14), (-9, 14), (-14, 9)], [6] * 13, None, 3)
        skin(alloy, at, arm, [slot(n * .5, 0, 38, 6), round_(0, 0, 8.7, 20)], thick=6, roll=1.3)
        spin(steel, PIVOT + reach + right * s * 171, (s, 0, 0), [(-1, 6.4), (1, 6.4), (1.8, 5.2), (1.8, -3.4), (.2, -3)],
             18, flats=6)
    g = GRIP
    rod(steel, g - right * 168, g + right * 168, 6.4, 1, 20)
    for s in sides:
        spin(alloy, g + right * s * 63, (s, 0, 0), [(0, 15.4), (1.4, 16.6), (6, 16.6), (8, 14), (16, 9), (18, 7)], 28)
        spin(orange, g + right * s * 61, (s, 0, 0), [(-3, 16), (-2.4, 17), (1.4, 17), (2, 16)], 28)
    # Moulded sleeve, flat front and back with flutes under the fingers.
    rings = []
    for x in range(-60, 61, 4):
        size = 34 - .5 * (abs(x) / 60) ** 4 - (1.1 if x % 8 and abs(x) < 50 else 0)
        rings.append(profile(g + right * x, up, forward, size, size, 12, 5))
    sweep(rubber, rings)


def lever():
    """Over-centre lever. Its cam throws the dog that holds the cell on the connector."""
    at = flat(LEVER + front * 2.4, right, -up, front)
    skin(orange, at, fillet([(-11.5, -4), (11.5, -4), (11.5, 38), (9.6, 62), (-9.6, 62), (-11.5, 38)], [5, 5, 14, 6, 6, 14]),
         [slot(0, 31.5, 24, 7.4, 90)], thick=6.6, roll=1.6)
    # Rolled lip for a gloved finger.
    for i in range(4):
        panel(orange, at.lift(0, 47 + i * 4, .9), (15, 1.8, 2.4), .8, .5, right, up)
    panel(orange, at.lift(0, 60.5, -1.4), (18, 6, 10), 2.4, 1.2, right, up)
    rod(steel, LEVER - right * 14.4, LEVER + right * 14.4, 4.4, .8, 16)
    # Curled eyes wrap the pin and run down into the plate.
    for s in sides:
        eye = [(5.6 * cos(t), 5.6 * sin(t)) for t in (radians(-20 + i * 20) for i in range(11))]
        eye += [(-5.6, -8), (-2.6, -8), (-2.4, -4), (3, -4)]
        sweep(orange, [[LEVER + right * (s * 9 + x) - front * z + up * y for z, y in eye] for x in (-2.7, 2.7)])
    letter(dark, "LOCK", at.raised(.2), 0, 11, 5.4, .25, 180, -1)


def segments():
    for i in range(5):
        c = (WINDOW[0] + (i - 2) * STEP, WINDOW[1], -46)
        panel(i, c, (26.8, 25.6, 5), 3.4, 1.2)
        for k in range(5):  # Prisms spread the emitter so a cell reads from across the hold.
            panel(i, (c[0] + (k - 2) * 5, c[1], -48.7), (3.4, 21.6, 1.4), .9, .5)


# Receiver

def receiver():
    """Drawer slot shared by the trike and the dock, in the frame of a seated cell."""
    # Back wall carries the plug half on a floating plate.
    wall = face(58)
    skin(alloy, wall, box(0, 0, 354, 158, 12), [slot(x, y, 42, 9) for x in (-130, 130) for y in (52, 38, -52)],
         thick=8, roll=1.6, pockets=[(box(s * 73, 0, 46, 60, 8), 2.5) for s in sides])
    skin(steel, face(55.4), box(0, 0, 196, 72, 10), thick=2.6, roll=.8)
    # Male contacts enter the cell before the seal closes. Everything here fits inside its recess.
    panel(dark, (0, 0, 55.3), (101, 27, 3), 5, .8)
    for s in sides:
        spin(gold, (s * 36, 0, 54), front, [(-1, 4.8), (1.8, 4.8), (3, 3.6)], 20)
        spin(steel, (s * 74, 0, 55.6), front, [(0, 9), (1.4, 9), (2, 5.9), (4.4, 5.6), (6.4, 3.6), (6.8, 2)], 24)
        for v in (-24, 24):
            screw(steel, (s * 90, v, 55.2), front, 3)
    for i in range(10):
        for v in (-5, 5):
            panel(gold, ((i - 4.5) * 4, v, 53.3), (1.9, 4.6, 1.4), .6, .3)
    letter(orange, "96 V DC   KEEP DRY", face(58), 0, 60, 9, .35)
    for s in sides:
        # Side plates with a hardened runner and its lead-in ramp.
        at = flat((s * 175.6, 0, 0), forward, up, (-s, 0, 0))
        skin(alloy, at, box(8, 0, 104, 158, 6), [slot(14, 32, 52, 15)], thick=5, roll=1.2)
        x = s * 175.6
        path = [(-28, 3.2, 4), (-23, 5.6, 9.6), (54, 5.6, 9.6)]
        sweep(steel, [profile(Vector((x - s * w / 2, RUNNER, z)), right, up, w, h, 1.4, 2) for z, h, w in path])
        for z in (-8, 14, 36):
            screw(steel, (x - s * 9.7, RUNNER, z), (-s, 0, 0), 2)
        # Spring plunger that pushes the cell out against the hand.
        spin(dark, (s * 126, -20, 57), front, [(0, 9), (3, 9), (3.6, 8), (3.6, 5)], 18)
        rod(steel, (s * 126, -20, 57), (s * 126, -20, 49.4), 4, .8, 12)
    # Floor with drain slots, roof lip and a latch keeper for the lever's dog.
    ground = flat((0, -78, 0), right, forward, up)
    skin(alloy, ground, box(0, 6, 354, 104, 6), [slot(x, z, 40, 8) for x in range(-140, 141, 56) for z in (-22, 6, 34)],
         thick=4, roll=1.1)
    roof = flat((0, 79, 0), right, forward, -up)
    skin(alloy, roof, box(0, 14, 354, 88, 6), thick=4, roll=1.1)
    panel(steel, (119, 77, -38), (36, 8, 12), 2.6, 1)
    panel(dark, (119, 75.4, -39), (18, 6, 7), 1.6, .5)
    for k in sides:
        screw(steel, (119 + k * 13, 73.2, -38), -up, 2)
    # Bezel meets the bodywork. Its orange teeth show which way the drawer runs.
    lip = face(-46)
    skin(dark, lip, box(0, 0, 378, 178, 15), [box(0, 0, 350, 156, 9)], thick=9, roll=2.6, grid=None)
    skin(steel, face(-47.4), box(0, 0, 359, 165, 11), [box(0, 0, 350.6, 156.6, 9)], thick=3, roll=.7)
    for x in (-182, 182):
        for y in (-62, 62):
            screw(steel, lip.lift(x, y, -.5), front, 3)
    for s in sides:
        for i in range(3):
            panel(orange, (s * 182, -8 + i * 8, -46.6), (6, 4, 1.8), 1, .5)


# Dock

PITCH_X, PITCH_Y = 400, 192
SLOTS = [(x * PITCH_X / 2, y * PITCH_Y / 2 - 42) for y in (1, -1) for x in (-1, 1)]


def dock():
    """Wall cabinet with four receivers, a bus header and a hard conduit to the overhead."""
    lo, hi, w = -258, 232, 846
    # Backbone and tie-down feet sit on the liner at z=95.
    panel(dark, (0, (lo + hi) / 2, 84), (w - 20, hi - lo - 16, 20), 26, 5)
    # Cheeks and shelves are one ivory cabinet with open receivers.
    at = face(-38)
    holes = [box(x, y, 366, 166, 12) for x, y in SLOTS]
    head = box(0, 193, 372, 50, 9)
    outline = fillet([(-w / 2, lo + 26), (-w / 2 + 26, lo), (w / 2 - 26, lo), (w / 2, lo + 26), (w / 2, hi - 34),
                      (w / 2 - 34, hi), (-w / 2 + 34, hi), (-w / 2, hi - 34)], 14, 40, 4)
    fix = [(s * 411, y) for s in sides for y in (-228, -138, 54, 150)] + [(0, 60), (0, -144)]
    vents = [slot(s * (262 + i * 16), 193, 32, 7, 90) for s in sides for i in range(7)]
    skin(shell, at, outline, holes + [head] + vents + trike.lands(fix, 3.6), thick=4, roll=2.2, grid=48)
    trike.fixings(at, fix, 3.6)
    # Folded return from the face to the liner.
    sweep(shell, [[Vector((p.x * k, (p.y + 13) * k - 13, z)) for p in outline] for z, k in ((-36, .9999), (30, 1), (76, 1))] +
          [[Vector((p.x * k, (p.y + 13) * k - 13, z)) for p in outline] for z, k in ((76, .985), (-34, .985))], True)
    for s in sides:
        # Bumper rails keep a passing handlebar off the cells.
        hose(orange, bend([(s * 428, -206, -30), (s * 428, -206, -72), (s * 428, 164, -72), (s * 428, 164, -30)], 26), 8, 14)
        for y in (-206, 164):
            spin(alloy, (s * 428, y, -40), front, [(0, 16), (4, 16), (6, 12), (12, 10)], 20)
            panel(alloy, (s * 424, y, -34), (30, 40, 12), 7, 2)
        for y in (-190, 130):
            panel(alloy, (s * 437, y, 78), (52, 64, 14), 9, 3)
            for k in sides:
                cap(steel, (s * 449, y + k * 18, 71), front, 5)
    # Status header: glass, bezel and a pair of bus lamps the runtime leaves unlit.
    panel(dark, (0, 193, -36.5), (366, 46, 5), 8, .8)
    ring(alloy, face(-41), box(0, 193, 384, 62, 13), box(0, 193, 356, 36, 6), 5, 1.6)
    for x in (-181, 181):
        for y in (170, 216):
            screw(steel, (x, y, -41.2), front, 2.6)
    for i, (x, y) in enumerate(SLOTS):
        letter(dark, str(i + 1), at, x - 194 if x < 0 else x + 194, y + 66, 22, .4)
    letter(dark, "FUEL CELLS", at, 0, -246, 15, .4)
    letter(orange, "SHIP BUS  96 V DC", at, -318, -246, 9, .4)
    letter(dark, "SEAT UNTIL LATCHED", at, 318, -246, 9, .4)
    # Bus feed: isolator box on the cabinet, armoured conduit up the liner.
    panel(blue, (-300, 262, 58), (150, 70, 70), 12, 4)
    lid = face(21)
    skin(alloy, lid, box(-300, 262, 132, 54, 9), thick=4, roll=1.4,
         pockets=[(round_(-300 + a * 57, 262 + b * 18, 4.6, 12), 1.6) for a in sides for b in sides])
    for a in sides:
        for b in sides:
            screw(steel, lid.lift(-300 + a * 57, 262 + b * 18, -1), front, 3.2)
    letter(shell, "FC BUS", lid, -300, 262, 17, .35)
    for x, r, mat in ((-332, 15, orange), (-284, 11, alloy)):
        hose(mat, bend([(x, 290, 62), (x, 420, 62), (x, 640, 62), (x, 900, 62)], 30), r, 16)
        spin(steel, (x, 294, 62), up, [(0, r + 6), (4, r + 6), (6, -r - 5), (18, -r - 5), (20, r + 1)], 24, flats=6)
        for y in (470, 730):
            trike.clip((x, y, 62), up, r, (0, 0, 1))
    # Coolant pair loops through the back plate on the other side.
    for i, x in enumerate((282, 322)):
        hose(rubber, flex([(x, 216, 40), (x, 252, 44), (x - 6, 330, 72), (x - 10, 470, 74), (x - 10, 700, 74),
                           (x - 10, 900, 74)]), 12, 14)
        spin(steel, (x, 232, 42), up, [(0, 12.6), (0, 14.6), (12, 14.6), (12, 12.6)], 20, True)
        spin(alloy if i else blue, (x - 10, 520, 74), up, [(0, 12.4), (0, 15), (26, 15), (26, 12.4)], 20, True)


# Export

def facet():
    """Join coplanar triangles into one face, so area weighting keeps every flat truly flat.

    Slivers between a bevel and a screw hole otherwise lose that vote to the bevel, and the
    borrowed slope runs across the whole triangle as a dark spike.
    """
    drawn = bpy.data.meshes.new("Drawn")
    drawn.from_pydata(geometry.verts, [], geometry.faces)
    whole = set()
    while True:
        bm = bmesh.new()
        bm.from_mesh(drawn)
        shut, mark = bm.faces.layers.int.new("closed"), bm.verts.layers.int.new("drawn")
        for f, mat, closed in zip(bm.faces, geometry.slots, geometry.solid):
            f.material_index, f[shut] = mat, closed
        for i, v in enumerate(bm.verts):
            v[mark] = i
        # Shortest edges go first. The cuts that must stay between two holes are then long ones,
        # and no small scrap is left beside a hole to shade on its own.
        edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(1) < radians(.02) and
                 frozenset(v[mark] for v in e.verts) not in whole]
        for e in sorted(edges, key=lambda e: e.calc_length()):
            if e.is_valid and len(e.link_faces) == 2:
                a, b = e.link_faces
                if a != b and a.material_index == b.material_index:
                    bmesh.utils.face_join((a, b))
        joined = bpy.data.meshes.new("Joined")
        bm.to_mesh(joined)
        # Points in line along an edge can leave a triangle with no area. Keep those few as drawn.
        bm.faces.ensure_lookup_table()
        thin = {t.polygon_index for t in joined.loop_triangles if t.area <= 1e-12}
        bpy.data.meshes.remove(joined)
        if not thin:
            break
        for i in thin:
            ring = [v[mark] for v in bm.faces[i].verts]
            whole |= {frozenset((a, b)) for a in ring for b in ring if a != b}
        bm.free()
    bm.verts.index_update()
    geometry.verts[:] = [v.co.copy() for v in bm.verts]
    geometry.slots[:] = [f.material_index for f in bm.faces]
    geometry.solid[:] = [bool(f[shut]) for f in bm.faces]
    geometry.faces[:] = [tuple(v.index for v in f.verts) for f in bm.faces]
    bm.free()
    bpy.data.meshes.remove(drawn)


def check(parts):
    """The seated cell and its whole stroke clear the receiver, and the bail clears the cell."""
    def tree(obj, matrix=Matrix()):
        points = [matrix @ (v.co + obj.location) for v in obj.data.vertices]
        return BVHTree.FromPolygons(points, [f.vertices[:] for f in obj.data.polygons])

    def swing(obj, degrees):
        about = Matrix.Translation(obj.location)
        return tree(obj, about @ Matrix.Rotation(radians(degrees), 4, "X") @ about.inverted())

    body, slot_ = tree(parts["Cell"]), tree(parts["Receiver"])
    for travel in (0, .004, .02, .05, .09, .13):
        moved = tree(parts["Cell"], Matrix.Translation((0, -travel, 0)))
        hits = moved.overlap(slot_)
        assert not hits, ("Cell binds in its receiver", travel, len(hits),
                          [tuple(round(c * 1000) for c in parts["Receiver"].data.polygons[b].center) for _, b in hits[:4]])
    folded = tree(parts["Bail"])
    assert not folded.overlap(slot_), "Folded bail hits the receiver"
    for turn in (0, 20, 45, 67, 90, 120, 157.6):
        hits = swing(parts["Bail"], -turn).overlap(body)
        assert not hits, ("Bail strikes the cell", turn, [tuple(round(c * 1000) for c in
                          parts["Cell"].data.polygons[b].center) for _, b in hits[:4]])
    for turn in (0, 30, 75):
        assert not swing(parts["Lever"], -turn).overlap(folded), ("Lever strikes the bail", turn)


def studio(path, parts):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1100, 720
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.30, .33, .37)
    glow = bpy.data.materials.new("Charge")
    glow.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = (.08, .9, .62, 1)
    glow.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 2.4
    for i in range(5):
        parts["Segments"].data.materials[i] = glow
    bpy.ops.mesh.primitive_plane_add(size=9, location=(0, 0, -.0751))
    stage = bpy.context.object

    def aim(obj, target):
        obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()
    for point, power in [((.9, -1.2, 1.3), 26), ((-1.2, -.6, .8), 16), ((.2, 1.2, 1.2), 20)]:
        bpy.ops.object.light_add(type="AREA", location=point)
        bpy.context.object.data.energy = power
        bpy.context.object.data.size = .9
        aim(bpy.context.object, (0, 0, 0))
    bpy.ops.object.camera_add()
    scene.camera = bpy.context.object
    scene.camera.data.lens = 62
    group = [parts[k] for k in ("Cell", "Bail", "Lever", "Segments")]

    def shot(name, eye, target, show, turn=0):
        for obj in parts.values():
            obj.hide_render = obj not in show
        parts["Bail"].rotation_euler.x = -radians(turn)
        scene.camera.location = eye
        aim(scene.camera, target)
        scene.render.filepath = f"{path}-{name}.png"
        bpy.ops.render.render(write_still=True)
    shot("front", (.30, -.80, .34), (0, 0, .0), group)
    shot("carry", (-.34, -.78, .40), (0, 0, .05), group, 157.6)
    shot("back", (-.36, .70, .34), (0, 0, 0), group)
    stage.hide_render = True
    shot("receiver", (.32, -.86, .36), (0, 0, 0), [parts["Receiver"]])
    shot("fitted", (.32, -.86, .30), (0, 0, 0), [parts["Receiver"]] + group)
    shot("dock", (.8, -1.9, .6), (0, 0, .05), [parts["Dock"]])


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    stream = io.BytesIO()
    stream.write(b"HFC1")
    parts = {}
    for name, draw, origin in (("Cell", cell, None), ("Bail", bail, PIVOT), ("Lever", lever, LEVER),
                               ("Segments", segments, None), ("Receiver", receiver, None), ("Dock", dock, None)):
        draw()
        facet()
        at = (origin or Vector()) * .001
        parts[name] = trike.export(stream, name, at)
        parts[name].data.transform(Matrix.Translation((-at.x, -at.z, -at.y)))
        parts[name].location = (at.x, at.z, at.y)
    for name in ("Cell", "Bail", "Lever", "Segments"):
        for vertex in parts[name].data.vertices:
            x, z, y = (vertex.co + parts[name].location) * 1000
            assert abs(x) <= 174.2 and -77 <= y <= 77 and -62 <= z <= 58, (name, x, y, z)
    check(parts)
    data = gzip.compress(stream.getvalue(), mtime=0)
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)
    if "--" in sys.argv:
        studio(sys.argv[sys.argv.index("--") + 1], parts)


if __name__ == "__main__":
    build()
