"""Build the panels, frames and fittings of a home for Home.bytes.

Run blender -b -t 4 -P Tools/Blender/home.py. Append -- /tmp/home for CPU studio renders.
Millimetres on right, up and forward axes, about the point that HomeShape gives each part. Walls
carry their inside towards forward. The top of a deck and of a roof is at zero.
"""
import gzip
import io
from math import cos, pi, radians, sin, tau
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import fuel_cell  # noqa: E402
import trike  # noqa: E402
from trike_geometry import (  # noqa: E402
    bar, bend, box, cap, fillet, flat, forward, hose, panel, profile, right, rod, round_, screw, skin, slot, spin, sweep, up)

DEST = trike.DEST.with_name("Home.bytes")
# HomeParts.cs names these finishes in this order.
rubber, alloy, enamel, orange, steel, dark, liner, tread, cloth, lining, glow, glass, screen, cells = range(14)
post_orange = 17  # After the procedural sand, peat and rime finishes.
rim_white = 19  # After the shelter entrance. Paint chosen for the walls leaves it white.
trike.colors = (0x24282a, 0x86857f, 0xcfc4ac, 0xd9702c, 0xb4bcbe, 0x1a1f22, 0xb6ae9d, 0x4c5050, 0xcdbf9e, 0xb5a27c,
                0xffd9a0, 0x9fc4cf, 0x0c1518, 0x20262c, 0xb87f4c, 0x2b211a, 0xe6eef2, 0xff9028, 0xd95618, 0xeceae2)
sides = (-1, 1)
front = -forward
CELL, HIGH, DEEP = 3000, 2750, 110
DOOR, HEAD = 1000, 2060          # Clear opening of a doorway
PANE = (0, HIGH / 2, 2320, 1590)  # Match HomeShape and the frost UVs in HomeGlass.
level = 0


def block(mat, x, y, z, r=14, bevel=5, u=right, v=up):
    """Rounded block between two corners given as (low, high) on each axis."""
    size = [b - a for a, b in (x, y, z)]
    mid = [(a + b) / 2 for a, b in (x, y, z)]
    if level == 2 or min(size) < 7:
        bar(mat, mid, size, u, v)
        return
    r = min(r, min(size[0], size[1]) * .45)
    panel(mat, mid, size, r, min(bevel, size[2] * .4, r * .7), u, v, None if level == 0 else 1)


def slab(mat, x, y, z, r=16, bevel=6):
    """The same, lying down, with its broad faces up and down."""
    size = (x[1] - x[0], z[1] - z[0], y[1] - y[0])
    mid = [(a + b) / 2 for a, b in (x, y, z)]
    if level == 2 or min(size) < 7:
        bar(mat, mid, size, right, forward)
        return
    r = min(r, min(size[0], size[1]) * .45)
    panel(mat, mid, size, r, min(bevel, size[2] * .4, r * .7), right, forward, None if level == 0 else 1)


def heads(points, axis, r=5):
    if level == 0:
        for p in points:
            cap(steel, p, axis, r, 8)


def camlock(x, y, z, s=1):
    """Quarter-turn lock that pulls two frames onto their gasket. The lever lies flush when it holds."""
    if level == 2:
        return
    block(steel, (x - 26, x + 26), (y - 74, y + 74), (z - 3, z + 5), 12, 2)
    block(orange, (x - 13, x + 13), (y - 52, y + 34), (z + 4, z + 15), 9, 3)
    if level == 0:
        spin(steel, (x, y - 40, z + 4), forward, [(0, 17), (12, 17), (14, 14), (14, -7), (9, -6)], 16, flats=6)


# Hard panels

def wall_frame(gaps=((-1500, 1500),), top=True):
    """Rolled edge frame with a black gasket between it and the cassettes."""
    for a, b in gaps:
        block(alloy, (a + 6, b - 6), (0, 92), (-52, 52), 12, 7)
    if top:
        # Reaches up into the tray of the roof, so no light passes the joint.
        block(alloy, (-1494, 1494), (HIGH - 90, HIGH + 24), (-52, 52), 12, 7)
    for s in sides:
        block(alloy, (s * 1455 - 42, s * 1455 + 42), (90, HIGH - 88), (-50, 50), 12, 7)
        for y in (560, 2140):
            camlock(s * 1392, y, 38)


def swage(x, y0, y1):
    """Shallow pressing with soft shoulders. A hard edge here would read as a crack from afar."""
    mid = Vector((x, (y0 + y1) / 2, 0))
    rings = [profile(mid + forward * z, right, up, 2 * (48 + g), y1 - y0 + 2 * g, 40 + g, 5 if level == 0 else 3)
             for z, g in ((-64, 0), (-62.5, 6), (-54, 19), (-50.5, 24), (-44, 24))]
    sweep(enamel, rings)


def cassette(x, y, outside=True):
    """Pressed sheet cassette with long swages. The sheet stands proud of a dark joint."""
    (x0, x1), (y0, y1) = x, y
    if not outside:
        block(liner, x, y, (30, 46), 22, 7)
        if level == 0 and y1 - y0 > 500:
            for px in (x0 + 45, x1 - 45):
                for py in (y0 + 45, y1 - 45):
                    screw(steel, (px, py, 46.5), forward, 6, 8)
        return
    block(enamel, x, y, (-52, -30), 24, 9)
    wide = x1 - x0
    count = max(1, round(wide / 230))
    if level < 2 and y1 - y0 > 380:
        for i in range(count):
            swage(x0 + wide * (i + .5) / count, y0 + 75, y1 - 75)
    heads([(px, py, -53) for px in (x0 + 34, x1 - 34) for py in (y0 + 34, y1 - 34)], front, 6)


def sheets(cells, outside=True):
    for x, y in cells:
        cassette(x, y, outside)


THIRDS = [(-1408, -478), (-465, 465), (478, 1408)]


def kick(x0, x1):
    """Scuff plates where boots and mud reach."""
    block(steel, (x0, x1), (100, 330), (-58, -36), 10, 4)
    heads([(x, y, -59) for x in (x0 + 40, (x0 + x1) / 2, x1 - 40) for y in (135, 295)], front, 5)
    block(rubber, (x0, x1), (96, 212), (28, 50), 10, 4)


def rail(x0, x1):
    """Service rail. Lamps, panels and cables clip into its slot."""
    block(alloy, (x0, x1), (1296, 1374), (30, 58), 10, 4)
    if level == 0:
        block(dark, (x0 + 20, x1 - 20), (1323, 1347), (54, 59.5), 3, 1)


def wall():
    wall_frame()
    block(dark, (-1420, 1420), (86, HIGH - 84), (-32, 32), 10, 3)
    sheets([(x, (342, 2650)) for x in THIRDS])
    kick(-1408, 1408)
    sheets([(x, y) for x in THIRDS for y in ((222, 1286), (1384, 2650))], False)
    rail(-1408, 1408)


def ring(mat, x, y, w, h, r, wide, z, roll=5):
    """Rounded frame around an opening, closed all round."""
    lo, hi = z
    at = flat((0, 0, hi), right, up, forward)
    arc = (5, 3, 2)[level]
    skin(mat, at, box(x, y, w + 2 * wide, h + 2 * wide, r + wide, None, arc), [box(x, y, w, h, r, None, arc)],
         thick=hi - lo, roll=min(roll, (hi - lo) * .3) if level < 2 else 1)


def window():
    x, y, w, h = PANE
    wall_frame()
    lo, hi = y - h / 2, y + h / 2
    # Insulated core in four pieces round the glass.
    for a, b in (((-1420, 1420), (86, lo - 40)), ((-1420, 1420), (hi + 40, HIGH - 84)),
                 ((-1420, -w / 2 - 40), (lo - 60, hi + 60)), ((w / 2 + 40, 1420), (lo - 60, hi + 60))):
        block(dark, a, b, (-32, 32), 6, 2)
    sheets([(t, (342, lo - 88)) for t in THIRDS] + [(t, (hi + 88, 2650)) for t in THIRDS])
    kick(-1408, 1408)
    for s in sides:
        a, b = sorted((s * (w / 2 + 92), s * 1408))
        block(enamel, (a, b), (lo - 76, hi + 76), (-52, -30), 24, 9)
        block(liner, (a, b), (lo - 76, hi + 76), (30, 46), 22, 7)
    sheets([(t, (222, lo - 88)) for t in THIRDS] + [(t, (hi + 88, 2650)) for t in THIRDS], False)
    # Square filler sheets behind the round corners of the frame.
    for mat, z in ((enamel, (-50, -32)), (liner, (30, 45))):
        arc = (5, 3, 2)[level]
        skin(mat, flat((0, 0, z[1]), right, up, forward), box(x, y, w + 176, h + 166, 10, None, 1), [box(x, y, w + 60, h + 60, 195, None, arc)],
             thick=z[1] - z[0], roll=3)
    # Two alloy frames clamp the glazing between fat gaskets.
    for z in ((-74, -40), (36, 62)):
        ring(alloy, x, y, w, h, 170, 84, z, 9)
    ring(rubber, x, y, w - 34, h - 34, 154, 24, (-66, -34), 6)
    ring(rubber, x, y, w - 34, h - 34, 154, 24, (28, 56), 6)
    ring(dark, x, y, w, h, 170, 40, (-41, 37), 2)
    if level == 0:
        for z, axis in ((-75, front), (63, forward)):
            for i in range(9):
                for s in sides:
                    screw(steel, (x - w * .42 + w * .105 * i, y + s * (h / 2 + 46), z), axis, 7, 8)
            for i in range(4):
                for s in sides:
                    screw(steel, (x + s * (w / 2 + 46), y - h * .3 + h * .2 * i, z), axis, 7, 8)
    # Sill inside, deep enough to lean on, and a drip rail over the glass outside.
    block(alloy, (-w / 2 - 60, w / 2 + 60), (lo - 118, lo - 92), (40, 132), 8, 5)
    slab(alloy, (-w / 2 - 110, w / 2 + 110), (hi + 88, hi + 100), (-128, -44), 6, 4)


def pane():
    x, y, w, h = PANE
    arc = (6, 3, 1)[level]
    for z in (-14, 10):
        skin(glass, flat((0, 0, z), right, up, forward), box(x, y, w - 20, h - 20, 160, None, arc), thick=6, roll=1)


def doorway(high):
    """Portal, header and guide rail shared by both doors."""
    half = DOOR / 2
    for s in sides:
        a, b = sorted((s * half, s * (half + 88)))
        block(alloy, (a, b), (0, high + 90), (-78, 66), 16, 8)
        block(rubber, *(sorted((s * (half - 9), s * (half + 6))), (30, high)), (-14, 14), 4, 2)
    block(alloy, (-half - 88, half + 88), (high, high + 104), (-80, 68), 16, 8)
    block(rubber, (-half, half), (high - 9, high + 6), (-14, 14), 4, 2)
    # Threshold with a worn steel plate. Low enough for a boot to miss.
    slab(steel, (-half, half), (-6, 12), (-96, 96), 8, 4)
    if level == 0:
        for i in range(7):
            slab(steel, (-half + 60, half - 60), (10, 15), (-80 + i * 26, -72 + i * 26), 3, 1.5)


def guide(z, high):
    block(steel, (-1330, 1330), (high + 22, high + 92), (z - 16, z + 34), 10, 5)
    block(alloy, (-1330, 1330), (high + 84, high + 126), (z - 20, z + 52), 10, 5)


def door():
    half = DOOR / 2
    wall_frame(((-1500, -half), (half, 1500)))
    for s in sides:
        a, b = sorted((s * (half + 80), s * 1420))
        block(dark, (a, b), (86, HIGH - 84), (-32, 32), 6, 2)
        a, b = sorted((s * (half + 98), s * 1408))
        cassette((a, b), (342, 2650))
        kick(a, b)
        cassette((a, b), (222, 1286), False)
        cassette((a, b), (1384, 2220), False)
        rail(a, b)
    block(dark, (-half - 90, half + 90), (HEAD + 80, HIGH - 84), (-32, 32), 6, 2)
    cassette((-half - 88, half + 88), (HEAD + 118, 2650))
    block(liner, (-1408, 1408), (2192, 2650), (30, 46), 22, 7)
    doorway(HEAD)
    guide(66, HEAD)
    # Grab rails on both sides, for a suit in the wind.
    for s in sides:
        for z, axis in ((-60, front),):
            x = s * (half + 190)
            path = [(x, 900, z), (x, 900, z - 62), (x, 1500, z - 62), (x, 1500, z)]
            hose(orange, bend([Vector(p) for p in path], 40, 30 if level else 15), 15, (12, 8, 5)[level])
    # Call plate beside the frame.
    block(dark, (half + 122, half + 178), (1130, 1270), (52, 66), 10, 4)
    block(dark, (-half - 178, -half - 122), (1130, 1270), (-72, -56), 10, 4)


def door_rim():
    """Raised frame outside a door that leads into the open. Match HomeShape.Rim*."""
    # Clear of the grab rails, which reach 705 from the middle, and of a flight's handrails at 714.
    half, top, r = 760, 2250, 90
    steps = (8, 4, 2)[level]
    path = [(Vector((half, -4, 0)), right)]
    for s, first in ((1, 0), (-1, pi / 2)):
        for i in range(steps + 1):
            t = first + pi / 2 * i / steps
            out = right * cos(t) + up * sin(t)
            path.append((Vector((s * (half - r), top - r, 0)) + out * r, out))
    path.append((Vector((-half, -4, 0)), -right))
    for mat, (a, b), (z0, z1), edge in ((rim_white, (10, 240), (-400, -30), 26), (orange, (0, 14), (-392, -240), 5),
                                        (dark, (0, 14), (-242, -30), 2)):
        section = box((a + b) / 2, (z0 + z1) / 2, b - a, z1 - z0, edge, None, (4, 2, 1)[level])
        sweep(mat, [[p + out * q.x + forward * q.y for q in section] for p, out in path])


def leaf(high=HEAD, skin_mat=enamel, inner=liner):
    """Starboard half of a sliding door, from the seal in the middle outwards."""
    x = (4, 552)
    # The upper half is pierced for a narrow light, so nobody opens into somebody.
    arc = (4, 2, 1)[level]
    hole = box(300, 1560, 150, 420, 60, None, arc)

    def sheet(mat, x0, x1, y0, y1, z0, z1, r):
        skin(mat, flat((0, 0, z1), right, up, forward), box((x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, r, None, arc),
             [hole], thick=z1 - z0, roll=min(3, (z1 - z0) * .3))
    block(dark, (x[0] + 6, x[1] - 6), (24, 648), (76, 104), 10, 3)
    sheet(dark, x[0] + 6, x[1] - 6, 648, high + 30, 78, 102, 6)
    for z, mat in (((66, 80), skin_mat), ((100, 114), inner)):
        block(mat, (x[0] + 12, x[1] - 12), (34, 640), z, 22, 5)
        sheet(mat, x[0] + 12, x[1] - 12, 656, high + 20, *z, 22)
    for a, b in ((x[0], x[0] + 44), (x[1] - 44, x[1])):
        block(alloy, (a, b), (16, high + 40), (64, 116), 8, 4)
    block(rubber, (-3, 9), (20, high + 30), (76, 104), 4, 2)
    for y in (16, high - 4):
        block(alloy, (x[0] + 4, x[1] - 4), (y, y + 44), (64, 116), 8, 4)
    # Recessed pull.
    ring(steel, 128, 1100, 56, 260, 26, 16, (112, 121), 3)
    block(dark, (102, 154), (972, 1228), (108, 114.5), 20, 1)
    ring(alloy, 300, 1560, 150, 420, 60, 26, (60, 120), 4)
    for s in sides:
        if level < 2:
            spin(steel, (278 + s * 170, high + 62, 90), forward, [(0, 30), (4, 34), (16, 34), (20, 30)], 16)


def leaf_glass():
    for z in (72, 104):
        skin(glass, flat((0, 0, z), right, up, forward), box(300, 1560, 152, 422, 60, None, (4, 2, 1)[level]), thick=4, roll=1)


def deck():
    """Tread plates on a rolled frame, with sockets for four screw legs."""
    lo = -245
    for s in sides:
        slab(alloy, (-1498, 1498), (lo, -14), sorted((s * 1498, s * 1420)), 10, 8)
        slab(alloy, sorted((s * 1498, s * 1420)), (lo, -14), (-1424, 1424), 10, 8)
    slab(dark, (-1430, 1430), (-60, -16), (-1430, 1430), 10, 3)
    count = 2 if level < 2 else 1
    step = 2996 / count
    for i in range(count):
        for j in range(count):
            a, b = -1498 + i * step, -1498 + j * step
            slab(tread, (a + 4, a + step - 4), (-18, 0), (b + 4, b + step - 4), 26, 5)
            if level == 0:
                # Raised bars give a boot something to turn on.
                for k in range(11):
                    z = b + 150 + k * 120
                    slab(tread, (a + 110 + 60 * (k % 2), a + step - 110 - 60 * (1 - k % 2)), (-2, 3.2), (z - 7, z + 7), 6, 1.6)
                for px in (a + 44, a + step - 44):
                    for pz in (b + 44, b + step - 44):
                        spin(steel, (px, -.5, pz), up, [(0, 17), (1.6, 16), (1.6, -8), (-1, -7)], 14, flats=6)
    if level < 2:
        for i in (-1, 0, 1):
            slab(alloy, (-1424, 1424), (lo + 20, -58), (i * 720 - 34, i * 720 + 34), 8, 5)
        for x in sides:
            for z in sides:
                spin(alloy, (x * 1400, lo - 46, z * 1400), up, [(0, 62), (10, 70), (190, 70)], 20 if level == 0 else 10)


def roof():
    """Standing-seam cover over an insulated tray, finished as a ceiling below."""
    lo = -248
    for s in sides:
        slab(alloy, (-1498, 1498), (lo, -26), sorted((s * 1498, s * 1428)), 10, 8)
        slab(alloy, sorted((s * 1498, s * 1428)), (lo, -26), (-1432, 1432), 10, 8)
    slab(dark, (-1434, 1434), (-210, -40), (-1434, 1434), 10, 3)
    for i in range(3):
        a = -1498 + i * 999
        slab(enamel, (a + 5, a + 994), (-44, -10), (-1494, 1494), 30, 9)
        if level < 2:
            for k in range(3):
                c = a + 999 * (k + .5) / 3
                slab(enamel, (c - 70, c + 70), (-20, -2), (-1400, 1400), 60, 7)
        heads([(a + p, -9, z) for p in (40, 959) for z in (-1440, 0, 1440)], up, 6)
    for i in range(3):
        a = -1424 + i * 949.4
        slab(liner, (a + 5, a + 944), (lo, lo + 18), (-1420, 1420), 24, 7)
    if level == 0:
        for i in (1, 2):
            c = -1424 + i * 949.4
            slab(alloy, (c - 16, c + 16), (lo - 4, lo + 12), (-1420, 1420), 6, 3)


def rim():
    """Closes the edge of a floor or roof where no neighbour stands."""
    block(alloy, (-1500, 1500), (-256, 4), (-66, 40), 12, 9)
    block(enamel, (-1430, 1430), (-214, -44), (-80, -60), 24, 7)
    slab(tread, (-1500, 1500), (-3, 7), (-92, 42), 6, 4)
    heads([(x, -128, -81) for x in range(-1360, 1361, 340)], front, 6)


def node():
    block(alloy, (-86, 86), (-264, 6), (-86, 86), 26, 12)
    slab(tread, (-80, 80), (0, 9), (-80, 80), 20, 4)
    if level < 2:
        for a, u in ((front, right), (right, forward), (forward, right), (-right, forward)):
            panel(steel, Vector((0, -128, 0)) + a * 87, (92, 150, 6), 14, 2, up.cross(a), up, 2)


def post():
    """Corner and joint post. Gaskets run down all four faces."""
    block(alloy, (-72, 72), (0, HIGH), (-72, 72), 30, 9, right, up)
    if level == 2:
        return
    for a in (forward, right, front, -right):
        u = up.cross(a)
        panel(rubber, Vector((0, HIGH / 2, 0)) + a * 71, (26, HIGH - 90, 6), 6, 2, u, up, 1)
    slab(steel, (-92, 92), (0, 14), (-92, 92), 20, 5)
    slab(steel, (-86, 86), (HIGH - 14, HIGH), (-86, 86), 20, 5)


# Folding panels

def quilt(mat, back, width, y0, y1, ribs, swell, thick, lie=False):
    """Air-stiffened fabric: tubes sewn side by side, pinched where the webbing runs across."""
    nu, nv = ((10, 26), (5, 9), (2, 2))[level]
    half = width / 2
    xs = [-half + width * i / (ribs * nu) for i in range(ribs * nu + 1)]
    ys = [y0 + (y1 - y0) * j / nv for j in range(nv + 1)]
    webs = [y0 + (y1 - y0) * k / 3 for k in (1, 2)]
    for face, m, base in ((-1, mat, -thick), (1, back, thick)):
        rings = []
        for y in ys:
            edge = min(1, (y - y0) / 120 + .12, (y1 - y) / 120 + .12) ** .5
            pinch = min([1] + [.45 + .55 * min(1, abs(y - w) / 90) for w in webs]) if level < 2 else 1
            outer = [(x, base + face * swell * edge * pinch * abs(sin((x + half) / width * ribs * pi)) ** .55) for x in xs]
            line = [(xs[-1], 0), (xs[0], 0)]
            if lie:
                rings.append([Vector((x, z, y)) for x, z in outer + line])
            else:
                rings.append([Vector((x, y, z)) for x, z in outer + line])
        sweep(m, rings)


def field_frame(gaps=((-1500, 1500),)):
    """Light tube frame with moulded corners and one orange tab at each end."""
    n = (16, 8, 5)[level]
    for a, b in gaps:
        rod(alloy, (a + 20, 34, 0), (b - 20, 34, 0), 26, 3, n)
    rod(alloy, (-1470, HIGH - 32, 0), (1470, HIGH - 32, 0), 26, 3, n)
    for s in sides:
        rod(alloy, (s * 1462, 20, 0), (s * 1462, HIGH - 20, 0), 26, 3, n)
        for y in (50, HIGH - 50):
            block(steel, (s * 1450 - 58, s * 1450 + 58), (y - 58, y + 58), (-40, 40), 22, 8)
        if level < 2:
            for y in (880, 1900):
                block(orange, (s * 1418 - 16, s * 1418 + 16), (y - 70, y + 70), (-44, -36), 12, 3)
                block(orange, (s * 1418 - 16, s * 1418 + 16), (y - 70, y + 70), (36, 44), 12, 3)


def curtain(x0, x1, y0, y1):
    """The airtight membrane between the tubes. It laps over every joint."""
    bar(lining, ((x0 + x1) / 2, (y0 + y1) / 2, 0), (x1 - x0, y1 - y0, 14), right, up)


def field_wall():
    field_frame()
    curtain(-1500, 1500, -30, HIGH + 30)
    quilt(cloth, lining, 2850, 60, HIGH - 58, 7, 42, 10)
    if level < 2:
        for y in (957, 1853):
            block(alloy, (-1424, 1424), (y - 14, y + 14), (-46, -30), 6, 2)
            block(alloy, (-1424, 1424), (y - 14, y + 14), (30, 46), 6, 2)


def flue(x, y, out, high):
    """From the top of the case through a collar in the cloth to a rain cap outside.

    An open leaf reaches 1062 across and 121 inwards, and the rail starts at 2082. The pipe passes
    before the leaf and goes through the wall beyond it, below the rail.
    """
    n = (28, 14)[level]
    spin(steel, (x, y, 160), up, [(0, 46), (22, 46), (28, 40), (28, 30)], n)
    hose(alloy, bend([Vector(p) for p in ((x, y, 160), (x, high - 150, 160), (out, high, 160), (out, high, 0))],
                     70, 15 if level == 0 else 30), 30, n // 2)
    wall = Vector((out, high, 0))
    for axis in (forward, front):
        # The cloth swells to 52, so the flange lies just before it.
        spin(steel, wall, axis, [(0, 92), (58, 92), (64, 86), (64, 48), (84, 48), (88, 44), (88, 30)], n)
        heads([wall + axis * 64 + (right * cos(t) + up * sin(t)) * 70 for t in (pi / 4 + i * pi / 2 for i in range(4))], axis, 5)
    spin(dark, wall, front, [(80, 40), (150, 40)], n)
    spin(enamel, wall, front, [(126, 40), (112, 78), (118, 84), (144, 80), (160, 56), (166, 16)], n)


def field_door():
    half = DOOR / 2
    field_frame(((-1500, -half), (half, 1500)))
    curtain(-1500, 1500, HEAD + 60, HIGH + 30)
    for s in sides:
        curtain(*sorted((s * (half + 20), s * 1500)), -30, HEAD + 60)
        middle = s * (half + 1420) / 2
        first = len(trike.verts)
        quilt(cloth, lining, 1420 - half - 70, 60, HIGH - 58, 2, 40, 10)
        # The sheet is drawn about zero. Carry it to its side of the door.
        for i in range(first, len(trike.verts)):
            x, z, y = trike.verts[i]
            trike.verts[i] = (x + (middle + s * 24) * .001, z, y)
    block(cloth, (-half - 60, half + 60), (HEAD + 110, HIGH - 58), (-40, 40), 40, 14)
    doorway(HEAD)
    guide(66, HEAD)
    # Everything a night needs hangs beside the door: air, light and a place for a cell.
    x = (half + 150, half + 620)
    block(dark, (x[0] - 12, x[1] + 12), (520, 1500), (48, 78), 30, 6)
    block(enamel, x, (540, 1480), (70, 236), 40, 16)
    block(rubber, (x[0] + 30, x[1] - 30), (508, 548), (84, 220), 14, 6)
    at = flat((0, 0, 237), right, up, forward)
    c = (x[0] + x[1]) / 2
    if level < 2:
        ring(steel, c, 1240, 230, 230, 114, 26, (232, 246), 4)
        block(dark, (c - 112, c + 112), (1128, 1352), (228, 239), 100, 2)
        for i in range(6):
            y = 1150 + i * 36
            wide = 108 * (1 - ((y - 1240) / 116) ** 2) ** .5
            block(alloy, (c - wide, c + wide), (y - 5, y + 5), (238, 246), 4, 2)
        ring(alloy, c, 780, 372, 178, 18, 18, (232, 246), 4)
        block(dark, (c - 184, c + 184), (693, 867), (230, 238), 14, 2)
        for i in range(3):
            block(orange, (c - 40 + i * 40 - 9, c - 40 + i * 40 + 9), (980, 1010), (234, 242), 5, 2)
        flue(x[1] - 70, 1470, 1200, 1815)
    # Light over the door, inside and out.
    block(alloy, (-250, 250), (HEAD + 150, HEAD + 236), (96, 150), 22, 7)
    block(alloy, (-190, 190), (HEAD + 150, HEAD + 222), (-126, -72), 22, 7)


def field_glow():
    block(glow, (-226, 226), (HEAD + 166, HEAD + 220), (140, 158), 16, 5)
    block(glow, (-168, 168), (HEAD + 164, HEAD + 208), (-134, -118), 14, 5)


def field_leaf():
    leaf(HEAD, cloth, lining)


def field_floor():
    n = (14, 8, 5)[level]
    for s in sides:
        rod(alloy, (-1470, -58, s * 1455), (1470, -58, s * 1455), 34, 3, n)
        rod(alloy, (s * 1455, -58, -1470), (s * 1455, -58, 1470), 34, 3, n)
    slab(dark, (-1500, 1500), (-76, -20), (-1500, 1500), 20, 6)
    strips = 6 if level < 2 else 1
    for i in range(strips):
        a = -1476 + i * 2952 / strips
        slab(tread, (a + 5, a + 2952 / strips - 5), (-28, 0), (-1476, 1476), 24, 7)
    for x in sides:
        for z in sides:
            slab(steel, (x * 1430 - 66, x * 1430 + 66), (-96, 5), (z * 1430 - 66, z * 1430 + 66), 20, 8)
            if level < 2:
                spin(alloy, (x * 1400, -170, z * 1400), up, [(0, 52), (8, 58), (110, 58)], 14 if level == 0 else 8)


def field_roof():
    """A shallow vault over two bows. Rain and sand leave it on their own."""
    n = (14, 8, 5)[level]
    first = len(trike.verts)
    quilt(cloth, lining, 2880, -1450, 1450, 7, 34, 12, True)
    for i in range(first, len(trike.verts)):
        x, z, y = trike.verts[i]
        trike.verts[i] = (x, z, -y - .150 + .115 * (1 - (x / 1.45) ** 2))
    for z in ((-960, 0, 960) if level < 2 else ()):
        path = [Vector((x, -206 + 115 * (1 - (x / 1450) ** 2), z)) for x in range(-1450, 1451, 290)]
        hose(alloy, path, 16, 8)
    # A flat membrane under the vault, and gables that close it at both ends.
    bar(lining, (0, -238, 0), (3000, 3000, 14), right, forward)
    arc = [(x, -166 + 115 * (1 - (x / 1440) ** 2)) for x in range(-1440, 1441, 160 if level < 2 else 720)]
    for s in sides:
        sweep(cloth, [[Vector((x, y, s * 1448 + d)) for x, y in arc + [(1440, -214), (-1440, -214)]] for d in (-12, 12)])
    for s in sides:
        rod(alloy, (-1470, -196, s * 1455), (1470, -196, s * 1455), 32, 3, n)
        rod(alloy, (s * 1455, -196, -1470), (s * 1455, -196, 1470), 32, 3, n)
        for x in sides:
            slab(steel, (x * 1450 - 62, x * 1450 + 62), (-240, -130), (s * 1450 - 62, s * 1450 + 62), 20, 8)


def field_rim():
    """Storm skirt that laces the roof and the floor to the walls."""
    n = (12, 6, 4)[level]
    rod(alloy, (-1500, -190, 0), (1500, -190, 0), 30, 3, n)
    block(cloth, (-1490, 1490), (-262, -120), (-52, -34), 30, 6)
    if level < 2:
        for x in range(-1300, 1301, 520):
            block(orange, (x - 16, x + 16), (-236, -140), (-60, -50), 8, 3)


def field_post():
    n = (16, 8, 5)[level]
    rod(alloy, (0, 0, 0), (0, HIGH, 0), 40, 4, n)
    for y in (40, 1375, HIGH - 40):
        spin(steel, (0, y - 45, 0), up, [(0, 46), (6, 52), (84, 52), (90, 46)], n)
    if level < 2:
        for y in (700, 2050):
            spin(orange, (0, y - 30, 0), up, [(0, 42), (4, 46), (56, 46), (60, 42)], n)


# Under and beside the house

def leg():
    """One metre of jacking screw. Stretched to the ground, so the thread stays a texture of rings."""
    count = (26, 9, 1)[level]
    rings = []
    for i in range(count):
        a, b = i / count, (i + .5) / count
        rings += [(a * 1000, 29), (b * 1000, 29 if level == 2 else 24)]
    spin(steel, (0, -1000, 0), up, rings + [(1000, 29)], (16, 8, 5)[level])


def pad():
    n = (28, 14, 8)[level]
    spin(alloy, (0, 0, 0), up, [(-14, 158), (0, 168), (14, 166), (26, 146), (40, 70), (74, 52), (92, 50), (92, 34)], n)
    if level < 2:
        spin(rubber, (0, -22, 0), up, [(0, 150), (0, 162), (12, 164)], n)
        for i in range(8 if level == 0 else 4):
            t = i * tau / (8 if level == 0 else 4)
            d = right * cos(t) + forward * sin(t)
            panel(alloy, d * 100 + up * 36, (74, 40, 10), 6, 2, d, up, 1)


def step():
    """One tread of open grating, front edge at zero, going back under the next."""
    slab(alloy, (-660, 660), (-44, 0), (-292, -262), 6, 4)
    slab(alloy, (-660, 660), (-44, 0), (-30, 0), 6, 4)
    for s in sides:
        slab(alloy, sorted((s * 660, s * 626)), (-44, 0), (-280, -10), 6, 4)
    if level == 2:
        slab(tread, (-640, 640), (-30, -4), (-270, -20), 4, 2)
        return
    for i in range(18 if level == 0 else 7):
        x = -590 + i * 1180 / (17 if level == 0 else 6)
        slab(tread, (x - (5 if level == 0 else 40), x + (5 if level == 0 else 40)), (-32, -1.5), (-268, -26), 2, 1)
    slab(orange, (-600, 600), (-1, 3), (-24, -6), 6, 1.5)


def stringer():
    """One metre of side plate, stretched along the flight."""
    for s in sides:
        block(alloy, sorted((s * 672, s * 704)), (-150, 26), (0, 1000), 8, 5, right, up)


def handrail():
    for s in sides:
        rod(alloy, (s * 690, 940, 0), (s * 690, 940, 1000), 19, 2, (14, 8, 5)[level])
        rod(alloy, (s * 690, 520, 0), (s * 690, 520, 1000), 11, 2, (10, 6, 4)[level])


def stanchion():
    for s in sides:
        rod(alloy, (s * 690, -60, 0), (s * 690, 940, 0), 17, 2, (14, 8, 5)[level])
        if level < 2:
            spin(steel, (s * 690, 925, 0), up, [(0, 21), (6, 24), (24, 24), (30, 21)], 14)


# Fittings

def lamp():
    """Caged bulkhead light. Its plate lies at zero and it looks forward."""
    block(alloy, (-168, 168), (-92, 92), (0, 22), 34, 7)
    block(enamel, (-150, 150), (-76, 76), (18, 46), 40, 8)
    if level == 0:
        for x in (-140, 140):
            for y in (-64, 64):
                screw(steel, (x, y, 23), forward, 6)
        for i in range(-2, 3):
            path = [Vector((i * 52, -70, 40)), Vector((i * 52, -66, 92)), Vector((i * 52, 66, 92)), Vector((i * 52, 70, 40))]
            hose(steel, bend(path, 30, 30), 4.5, 7)
        for y in (-30, 30):
            rod(steel, (-128, y, 93), (128, y, 93), 4, .8, 7)


def lens():
    block(glow, (-126, 126), (-54, 54), (40, 80), 44, 18)


def locker():
    """Double-door store on a plinth. Stands with its back at the wall."""
    block(dark, (-420, 420), (0, 92), (-236, 214), 12, 5)
    block(enamel, (-440, 440), (80, 1850), (-258, 206), 26, 12)
    for s in sides:
        x = sorted((s * 8, s * 424))
        block(enamel, x, (110, 1826), (200, 232), 24, 9)
        for lo, hi in ((180, 860), (930, 1750)):
            block(enamel, (x[0] + 60, x[1] - 60), (lo, hi), (222, 240), 28, 7)
        block(dark, sorted((s * 26, s * 74)), (930, 1190), (228, 236), 14, 2)
        block(orange, sorted((s * 34, s * 66)), (960, 1150), (234, 258), 12, 6)
        if level == 0:
            for y in (240, 960, 1690):
                rod(steel, (s * 432, y - 40, 214), (s * 432, y + 40, 214), 13, 2, 12)
            for i in range(6):
                block(dark, (x[0] + 140, x[1] - 140), (1610 + i * 22, 1618 + i * 22), (238, 241.5), 3, 1)
    for s in sides:
        block(alloy, sorted((s * 446, s * 398)), (76, 1856), (-262, -200), 12, 5)
        block(alloy, sorted((s * 446, s * 398)), (76, 1856), (160, 212), 12, 5)
    block(rubber, (-436, 436), (1846, 1864), (-240, 196), 10, 4)


def air_unit():
    """Scrubber and compressor in one case. Draws low, blows high."""
    block(dark, (-320, 320), (0, 70), (-210, 190), 14, 5)
    block(enamel, (-345, 345), (60, 1060), (-236, 200), 36, 14)
    block(alloy, (-330, 330), (1048, 1088), (-222, 186), 24, 9)
    if level == 2:
        return
    # Fan behind a guard.
    c = (0, 720)
    ring(alloy, *c, 430, 430, 214, 36, (194, 216), 6)
    block(dark, (-216, 216), (504, 936), (188, 203), 200, 3)
    n = 28 if level == 0 else 14
    spin(steel, (0, 720, 203), forward, [(0, 62), (8, 62), (12, 52), (12, 0.1)], n)
    for i in range(7):
        t = i * tau / 7
        d = right * cos(t) + up * sin(t)
        w = right * -sin(t) + up * cos(t)
        panel(alloy, Vector((0, 720, 202)) + d * 130, (132, 62, 5), 20, 1.6, d, (w + forward * .42).normalized(), 2)
    for r in (90, 150, 206):
        spin(steel, (0, 720, 214), forward, [(0, r - 3), (0, r + 3), (5, r + 3), (5, r - 3)], n, True)
    # Filter drawer and gauges.
    block(enamel, (-290, 290), (130, 410), (194, 218), 22, 8)
    block(orange, (-90, 90), (252, 290), (214, 246), 14, 7)
    if level == 0:
        for i in range(9):
            block(dark, (-256, 256), (152 + i * 9, 156 + i * 9), (216, 219.5), 2, .8)
        for i, m in enumerate((steel, dark)):
            spin(m, (-250 + i * 0, 1000, 198), forward, [(0, 38 - i * 6), (10 + i, 38 - i * 6), (12 + i, 32 - i * 6)], 24)
        for x in (150, 206, 262):
            block(dark, (x - 18, x + 18), (982, 1018), (196, 206), 8, 2)
    for s in sides:
        path = [Vector((s * 250, 1080, -90)), Vector((s * 250, 1260, -90)), Vector((s * 250, 1330, -160)), Vector((s * 250, 1400, -262))]
        hose(rubber if s < 0 else alloy, bend(path, 80, 30), 34 if s < 0 else 22, 14 if level == 0 else 8)
        spin(steel, (s * 250, 1086, -90), up, [(0, 44), (6, 50), (26, 50), (32, 42)], 18)


def plate():
    """Home panel: a thick bezel round the glass that the game writes on."""
    block(alloy, (-205, 205), (-155, 155), (0, 18), 30, 6)
    ring(enamel, 0, 0, 344, 240, 14, 24, (12, 44), 6)
    block(screen, (-176, 176), (-124, 124), (16, 30), 14, 2)
    if level == 0:
        for x in (-184, 184):
            for y in (-134, 134):
                screw(steel, (x, y, 45), forward, 6)
    hose(rubber, bend([Vector(p) for p in ((-120, 150, 14), (-120, 260, 14), (-120, 320, 10))], 30, 30), 11, 8)


# Power

def ground_feet(reach, height, drop=230):
    """Four splayed arms on screw feet that bite into sloping ground."""
    for x in sides:
        for z in sides:
            d = Vector((x, 0, z)).normalized()
            tip = d * reach
            bar(alloy, (tip * .53) + up * (height * .55), (56, 34, reach * .93), d.cross(up), up)
            if level < 2:
                rod(steel, tip + up * (height * .9), tip - up * drop, 15, 3, 12 if level == 0 else 6)
                spin(alloy, tip - up * 8, up, [(0, 84), (8, 92), (20, 92), (32, 40), (54, 34)], 20 if level == 0 else 9)


def solar_stand():
    """Pedestal and slew drive. A round head, so it never has to turn with the panel."""
    n = (28, 14, 7)[level]
    ground_feet(560, 120)
    spin(alloy, (0, 20, 0), up, [(0, 118), (14, 130), (120, 130), (150, 78), (170, 66), (1180, 60), (1200, 84), (1250, 92)], n)
    spin(enamel, (0, 1270, 0), up, [(0, 92), (6, 104), (74, 110), (120, 92), (128, 60)], n)
    spin(dark, (0, 1262, 0), up, [(0, 86), (10, 86)], n)
    if level == 2:
        return
    # The slew ball that the torque tube runs through.
    spin(enamel, (0, 1420 - 92, 0), up, [(20, 30), (30, 50), (56, 66), (92, 72), (128, 66), (154, 50), (164, 30)], n)
    block(enamel, (-92, 92), (640, 900), (52, 150), 18, 7)
    block(dark, (-66, 66), (700, 860), (146, 153), 10, 2)
    block(orange, (-60, 60), (662, 684), (148, 154), 6, 2)
    hose(rubber, bend([Vector(p) for p in ((40, 650, 110), (40, 470, 120), (30, 240, 128), (0, 160, 130))], 60, 30), 14, 10 if level == 0 else 6)
    hose(rubber, bend([Vector(p) for p in ((-40, 890, 110), (-44, 1060, 116), (-20, 1300, 84))], 60, 30), 11, 8 if level == 0 else 6)
    if level == 0:
        for i in range(8):
            t = i * tau / 8
            cap(steel, (104 * cos(t), 140, 104 * sin(t)), up, 9, 10)


def leaf_face(w, h, m):
    """Frame, backsheet and cells of one leaf. The face of the frame lies at 14, its back at -34."""
    for y in (22, h - 22):
        block(alloy, (-w / 2, w / 2), (y - 22, y + 22), (-34, 14), 7, 4)
    for x in (-w / 2 + 20, 0, w / 2 - 20):
        block(alloy, (x - 20, x + 20), (44, h - 44), (-34, 14), 7, 4)
    # Backsheet, then the cells in two fields of six by eight.
    bar(dark, (0, m, -8), (w - 40, h - 40, 10), right, up)
    for s in sides:
        c = s * (w / 4 - 5)
        if level == 2:
            bar(cells, (c, m, 1), (w / 2 - 56, h - 80, 9), right, up)
            continue
        cols, rows = (6, 8) if level == 0 else (3, 4)
        sx, sy = (w / 2 - 52) / cols, (h - 76) / rows
        for i in range(cols):
            for j in range(rows):
                bar(cells, (c + (i - (cols - 1) / 2) * sx, m + (j - (rows - 1) / 2) * sy, 1), (sx - 9, sy - 9, 9), right, up)


def solar_face():
    """Dark matte cells behind dusty glass in a worn frame. The lower edge lies at zero."""
    w, h = 2500, 1800
    m = h / 2
    first = len(trike.verts)
    leaf_face(w, h, m)
    if level < 2:
        tracker(w, h, m)
    # The tube is the hinge. The glass lies a hand's width in front of it.
    for i in range(first, len(trike.verts)):
        x, z, y = trike.verts[i]
        trike.verts[i] = (x, z + .112, y)


def tracker(w, h, m):
    """Torque tube through the slew ball, two hat rails and their clamps."""
    n = 18 if level == 0 else 9
    rod(steel, (-900, m, -112), (900, m, -112), 34, 4, n)
    for x in (-780, 780):
        block(alloy, (x - 32, x + 32), (160, h - 160), (-74, -34), 8, 4)
        block(steel, (x - 60, x + 60), (m - 62, m + 62), (-154, -70), 16, 6)
    if level == 0:
        for x in (-w / 2 + 22, w / 2 - 22):
            for y in (22, h - 22):
                screw(steel, (x, y, 14.6), forward, 8)
        for x in (-w / 4, w / 4):
            block(dark, (x - 70, x + 70), (m + 160, m + 300), (-46, -12), 12, 4)
        hose(rubber, bend([Vector(p) for p in ((w / 4, m + 170, -40), (w / 4 - 60, m + 60, -90), (180, m + 20, -120), (60, m - 40, -110))], 60, 30), 10, 8)


def turbine():
    """Three metre mast with the generator on top, stayed to four screw feet."""
    n = (28, 14, 7)[level]
    ground_feet(620, 130)
    spin(alloy, (0, 20, 0), up, [(0, 128), (14, 142), (130, 142), (165, 92), (190, 80), (2500, 56), (2520, 70), (2560, 70)], n)
    spin(enamel, (0, 2560, 0), up, [(0, 110), (12, 132), (300, 138), (340, 118), (352, 74), (392, 62)], n)
    if level == 2:
        return
    for i in range(3):
        spin(dark, (0, 2610 + i * 76, 0), up, [(0, 139), (4, 140.5), (20, 140.5), (24, 139)], n)
    for x in sides:
        for z in sides:
            d = Vector((x, 0, z)).normalized()
            rod(steel, d * 96 + up * 1240, d * 590 + up * 120, 9, 2, 8 if level == 0 else 5)
    spin(steel, (0, 1210, 0), up, [(0, 78), (6, 104), (46, 104), (52, 78)], n)
    block(enamel, (-98, 98), (1380, 1700), (58, 170), 20, 8)
    block(dark, (-66, 66), (1560, 1660), (166, 173), 10, 2)
    block(orange, (-64, 64), (1408, 1432), (168, 174), 6, 2)
    hose(rubber, bend([Vector(p) for p in ((50, 1390, 110), (50, 900, 100), (44, 260, 108), (0, 170, 142))], 80, 30), 14, 10 if level == 0 else 6)
    hose(rubber, bend([Vector(p) for p in ((-50, 1690, 110), (-52, 2200, 82), (-60, 2600, 120))], 80, 30), 12, 8 if level == 0 else 6)


def rotor():
    """Three swept blades, 1.8 m across and 2.5 m high. The lower ends lie at zero."""
    n = (18, 10, 6)[level]
    rod(steel, (0, -30, 0), (0, 2440, 0), 40, 5, n)
    spin(enamel, (0, 2420, 0), up, [(0, 70), (10, 84), (60, 74), (96, 34), (100, 6)], n)
    steps = (18, 8, 4)[level]
    chord, thick = 232, 40
    section = [(-.5, 0), (-.38, .34), (-.16, .5), (.12, .42), (.36, .17), (.5, 0), (.36, -.17), (.12, -.42), (-.16, -.5), (-.38, -.34)]
    if level == 2:
        section = section[::2] + section[-1:]
    for b in range(3):
        def frame(y):
            t = b * tau / 3 + (y / 2500 - .5) * radians(58)
            out = Vector((sin(t), 0, cos(t)))
            return out, out.cross(up)
        for lo, hi, mat in ((0, 170, orange), (170, 2330, enamel), (2330, 2500, orange)):
            count = steps if mat == enamel else 2
            rings = []
            for i in range(count + 1):
                y = lo + (hi - lo) * i / count
                out, way = frame(y)
                end = min(1, .62 + min(y, 2500 - y) / 150)
                rings.append([out * (882 + thick * end * q) + up * y + way * chord * end * p for p, q in section])
            sweep(mat, rings)
        for y in (560, 1940):
            out, way = frame(y)
            # A flat arm that meets the air edge on.
            c = up * y
            sweep(alloy, [[c + out * r + way * w * p + up * 13 * q for p, q in ((-.5, 0), (-.2, 1), (.2, 1), (.5, 0), (.2, -1), (-.2, -1))]
                          for r, w in ((36, 104), (440, 84), (872, 74))])
    if level < 2:
        for y in (560, 1940):
            spin(steel, (0, y - 32, 0), up, [(0, 52), (6, 66), (58, 66), (64, 52)], n)


def battery():
    """Knee-high cabinet with carrying bars. Its five lights sit where a cell has them."""
    block(dark, (-360, 360), (0, 70), (-206, 196), 14, 5)
    block(enamel, (-380, 380), (58, 900), (-232, 206), 34, 13)
    block(alloy, (-366, 366), (888, 940), (-220, 194), 24, 10)
    if level == 2:
        block(dark, (-190, 190), (690, 780), (204, 232), 12, 3)
        return
    # The window, set back in a dark bezel.
    ring(alloy, 0, 735, 336, 66, 20, 20, (200, 240), 5)
    block(dark, (-172, 172), (698, 772), (202, 230), 14, 2)
    # Two service doors over the cell stacks.
    for s in sides:
        x = sorted((s * 14, s * 344))
        block(enamel, x, (108, 640), (200, 226), 22, 8)
        block(orange, sorted((s * 40, s * 74)), (330, 430), (222, 244), 10, 5)
        for i in range(5):
            block(dark, (x[0] + 96, x[1] - 60), (150 + i * 26, 160 + i * 26), (224, 228), 3, 1)
        if level == 0:
            for y in (140, 608):
                for px in (x[0] + 22, x[1] - 22):
                    screw(steel, (px, y, 226.5), forward, 7)
        # Bars at both ends to lift it by.
        path = [Vector((s * 378, 560, -120)), Vector((s * 430, 560, -120)), Vector((s * 430, 560, 110)), Vector((s * 378, 560, 110))]
        hose(steel, bend(path, 30, 30), 13, 12 if level == 0 else 7)
    for x in (-250, -190):
        spin(steel, (x, 936, -130), up, [(0, 34), (4, 40), (22, 40), (28, 30)], 18)
        path = [Vector((x, 960, -130)), Vector((x, 1010, -130)), Vector((x, 1040, -170)), Vector((x, 1060, -262))]
        hose(rubber, bend(path, 46, 30), 17, 12 if level == 0 else 7)


def light():
    block(glow, (-23, 23), (-10, 10), (0, 7), 5, 2)


def power_post():
    """Ground post: a lever above, the plug's holster below and the cable drum under the case.

    All of it stays within 250 of the middle, so that it can stand against a wall."""
    n = (32, 16, 8)[level]
    block(alloy, (-250, 250), (-10, 26), (-250, 250), 30, 6, right, up)
    if level < 2:
        for x in sides:
            for z in (-205, 205):
                rod(steel, (x * 218, 44, z), (x * 218, -150, z), 14, 3, 10)
                spin(steel, (x * 218, 26, z), up, [(0, 26), (6, 26), (8, 20), (22, 18)], 12, flats=6)
    # The drum turns between two cheeks that carry the case, with its cable wound on.
    hub = (235, -10)
    spin(dark, (-168, *hub), right, [(0, 142), (336, 142)], n)
    count = (11, 6, 1)[level]
    for i in range(count):
        c = -168 + 336 * (i + .5) / count
        w = 336 / count
        spin(rubber, (c - w / 2, *hub), right, [(w * .04, 142), (w * .22, 160), (w * .5, 167), (w * .78, 160), (w * .96, 142)], n)
    for s in sides:
        spin(alloy, (s * 176 - 8, *hub), right, [(0, 184), (4, 194), (12, 194), (16, 184)], n)
        block(alloy, (s * 206 - 11, s * 206 + 11), (20, 446), (-150, 60), 12, 5, right, up)
        spin(steel, (s * 222 - 10, *hub), right, [(0, 44), (5, 50), (15, 50), (20, 44)], n // 2)
    block(alloy, (-219, 219), (438, 472), (-236, 60), 14, 6)
    block(enamel, (-170, 170), (466, 1120), (-230, 30), 40, 16)
    block(alloy, (-182, 182), (1108, 1172), (-244, 50), 40, 14)
    if level == 2:
        return
    # Escutcheon with three marked places for the lever.
    block(alloy, (-104, 104), (810, 1068), (24, 46), 22, 5)
    block(dark, (-24, 24), (846, 1022), (40, 50), 20, 2)
    for y in (878, 934, 990):
        block(post_orange, (52, 84), (y - 4, y + 4), (44, 49), 3, 1)
    # Holster for the plug, with a lip under its collar.
    block(dark, (-84, 84), (602, 806), (24, 50), 30, 6)
    ring(post_orange, 0, 712, 128, 128, 63, 18, (40, 62), 4)
    # Where the cable leaves, under a rubber boot.
    spin(steel, (0, 505, 18), forward, [(0, 62), (16, 62), (22, 54), (32, 50)], n // 2 * 2)
    spin(rubber, (0, 505, 44), forward, [(0, 46), (10, 48), (32, 34), (46, 25)], n // 2 * 2)
    if level == 0:
        for x in (-86, 86):
            for y in (828, 1050):
                screw(steel, (x, y, 47), forward, 7)
        for x in (-146, 146):
            for y in (500, 1080):
                screw(steel, (x, y, 30.5), forward, 7)
        for s in sides:
            for y in (90, 380):
                screw(steel, (s * 217.5, y, -45), s * right, 9)


def lever():
    """The post's lever, about its pivot. Level is off."""
    n = (18, 10, 6)[level]
    rod(steel, (0, 0, -20), (0, 0, 150), 11, 2, n)
    spin(post_orange, (0, 0, 128), forward, [(0, 14), (6, 24), (44, 28), (58, 24), (64, 10)], n)
    rod(steel, (-22, 0, 0), (22, 0, 0), 16, 3, n)


def plug():
    """Three-pin connector as thick as a forearm. The face lies at zero, the cable leaves forward."""
    n = (28, 14, 7)[level]
    spin(steel, (0, 0, 0), forward, [(0, 56), (4, 64), (46, 66), (50, 60)], n)
    spin(orange, (0, 0, 46), forward, [(0, 60), (4, 74), (40, 74), (46, 62)], n)
    spin(alloy, (0, 0, 90), forward, [(0, 60), (50, 54), (70, 44)], n)
    spin(rubber, (0, 0, 152), forward, [(0, 46), (10, 48), (40, 34), (62, 24)], n)
    if level == 2:
        return
    # Ribs on the locking ring, and a bail to pull it by.
    for i in range(12 if level == 0 else 6):
        t = i * tau / (12 if level == 0 else 6)
        d = right * cos(t) + up * sin(t)
        bar(orange, d * 75 + forward * 68, (12, 8, 32), d.cross(forward), d)
    path = [Vector(p) for p in ((-52, 20, 104), (-52, 96, 112), (52, 96, 112), (52, 20, 104))]
    hose(steel, bend(path, 26, 30), 9, 10 if level == 0 else 6)
    if level == 0:
        for i in range(3):
            t = i * tau / 3 + pi / 2
            spin(dark, (30 * cos(t), 30 * sin(t), 0), forward, [(0, 12), (-1, 12)], 12)


def cell_dock():
    """Stand with two drawers for fuel cells at the height of a hand."""
    block(dark, (-400, 400), (0, 80), (-176, 146), 14, 5)
    block(enamel, (-420, 420), (68, 700), (-200, 160), 32, 12)
    block(enamel, (-420, 420), (1020, 1110), (-200, 160), 30, 12)
    for s in sides:
        block(enamel, sorted((s * 396, s * 420)), (690, 1030), (-200, 160), 10, 4)
    block(enamel, (-13, 13), (690, 1030), (-190, 150), 8, 3)
    block(dark, (-404, 404), (690, 1030), (-196, 50), 8, 2)
    block(alloy, (-408, 408), (1100, 1142), (-188, 148), 24, 9)
    if level == 2:
        return
    for s in sides:
        # Sills that a cell slides in over.
        block(steel, sorted((s * 20, s * 390)), (738, 764), (60, 172), 6, 3)
        block(rubber, sorted((s * 20, s * 390)), (950, 962), (60, 164), 4, 2)
        x = sorted((s * 30, s * 388))
        block(enamel, x, (120, 660), (154, 178), 22, 8)
        for i in range(7):
            block(dark, (x[0] + 60, x[1] - 60), (180 + i * 24, 189 + i * 24), (176, 180), 3, 1)
        block(orange, sorted((s * 60, s * 96)), (520, 610), (174, 192), 9, 4)
        if level == 0:
            for y in (144, 636):
                for px in (x[0] + 22, x[1] - 22):
                    screw(steel, (px, y, 178.5), forward, 7)
    path = [Vector((300, 1130, -110)), Vector((300, 1200, -110)), Vector((300, 1226, -160)), Vector((300, 1240, -246))]
    hose(rubber, bend(path, 46, 30), 20, 12 if level == 0 else 7)
    spin(steel, (300, 1138, -110), up, [(0, 36), (5, 42), (22, 42), (28, 32)], 18)


# Works and furniture

def press():
    """Soil press: an auger lifts the ground into a hopper and a ram makes blocks of it."""
    n = (24, 12, 7)[level]
    block(alloy, (-520, 520), (60, 130), (-380, 380), 24, 8)
    for x in sides:
        for z in sides:
            rod(steel, (x * 460, 130, z * 320), (x * 460, -240, z * 320), 20, 3, n // 2)
            if level < 2:
                spin(alloy, (x * 460, -8, z * 320), up, [(0, 92), (8, 100), (20, 100), (32, 44), (60, 38)], n)
    # Two columns and a crosshead carry the ram.
    for s in sides:
        rod(steel, (s * 150 + 170, 120, 0), (s * 150 + 170, 1390, 0), 34, 4, n)
        spin(alloy, (s * 150 + 170, 1376, 0), up, [(0, 50), (6, 56), (40, 56), (46, 40)], n)
    block(enamel, (-60, 400), (1180, 1370), (-150, 150), 34, 14)
    spin(dark, (170, 1370, 0), up, [(0, 92), (10, 98), (190, 98), (206, 80), (214, 30)], n)
    block(enamel, (-40, 380), (130, 470), (-170, 170), 28, 10)
    block(dark, (10, 330), (464, 480), (-120, 120), 12, 3)
    # Hopper over the auger, open at the top.
    rings = []
    for y, w in ((560, 90), (820, 210), (1010, 230), (1010, 206), (820, 186), (600, 70)):
        rings.append([Vector((-330 + x * w, y, z * w)) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    sweep(enamel, rings)
    rod(alloy, (-330, -210, 0), (-330, 640, 0), 74, 6, n)
    if level < 2:
        for i in range(5 if level == 0 else 2):
            y = -190 + i * 34
            spin(steel, (-330, y, 0), up, [(0, 78), (5, 104), (10, 104), (13, 78)], n)
        hose(rubber, bend([Vector(p) for p in ((-330, 600, 60), (-250, 540, 130), (-120, 520, 130), (-30, 470, 110))], 70, 30), 46, 14 if level == 0 else 8)
        # Ram drive: a pump, its two hoses and a gauge.
        block(enamel, (-470, -150), (130, 430), (180, 350), 26, 9)
        block(orange, (-440, -400), (170, 390), (346, 356), 9, 3)
        for i in range(6 if level == 0 else 3):
            block(dark, (-370, -180), (170 + i * 38, 184 + i * 38), (348, 353), 4, 1)
        for x in (-40, 40):
            path = [Vector(p) for p in ((-260 + x, 430, 270), (-240 + x, 760, 250), (120 + x, 1120, 170), (170 + x, 1430, 96))]
            hose(rubber, bend(path, 120, 24), 15, 10 if level == 0 else 6)
        spin(steel, (330, 1275, 150), forward, [(0, 44), (16, 44), (20, 36)], n)
    # Roller table that the finished blocks leave on.
    for s in sides:
        block(alloy, (380, 520), (380, 430), sorted((s * 150, s * 178)), 6, 3)
    if level < 2:
        for x in (410, 480):
            rod(steel, (x, 420, -150), (x, 420, 150), 22, 2, n // 2)
    block(orange, (-52, -46), (1220, 1330), (-90, 90), 1, .4)


def ram():
    """The plate that comes down on the mould. Its face lies at zero."""
    n = (20, 10, 6)[level]
    block(steel, (-140, 140), (0, 60), (-110, 110), 16, 6)
    rod(steel, (0, 50, 0), (0, 660, 0), 42, 3, n)
    block(alloy, (-210, 210), (56, 110), (-60, 60), 16, 6)


def bale():
    """One layer of pressed blocks on two runners."""
    for z in (-190, 190):
        slab(dark, (-330, 330), (0, 26), (z - 30, z + 30), 6, 2)
    count = (4, 3) if level < 2 else (1, 1)
    w, d = 660 / count[0], 480 / count[1]
    for i in range(count[0]):
        for j in range(count[1]):
            x, z = -330 + i * w, -240 + j * d
            slab(cloth, (x + 5, x + w - 5), (26, 126), (z + 5, z + d - 5), 10, 6)
            if level == 0:
                slab(lining, (x + 34, x + w - 34), (124, 127), (z + 34, z + d - 34), 12, 1)


def bunk():
    """Folding cot with a thin mattress, a blanket and a case for boots below."""
    n = (14, 8, 5)[level]
    for z in (-400, 400):
        rod(alloy, (-980, 400, z), (980, 400, z), 22, 3, n)
    for x in (-960, 0, 960):
        for s in sides:
            rod(alloy, (x, 0, s * 380), (x, 400, s * 400), 17, 2, n)
            if level < 2:
                spin(rubber, (x, 0, s * 380), up, [(0, 26), (20, 28), (34, 22)], n)
        rod(alloy, (x, 380, -400), (x, 380, 400), 16, 2, n)
    slab(dark, (-970, 970), (392, 412), (-396, 396), 40, 5)
    slab(cloth, (-965, 965), (410, 505), (-390, 390), 70, 34)
    slab(lining, (-290, 975), (470, 524), (-402, 402), 60, 24)
    slab(cloth, (-930, -560), (490, 590), (-280, 280), 80, 44)
    if level < 2:
        slab(orange, (-330, -290), (505, 527), (-398, 398), 8, 4)
        block(enamel, (120, 760), (20, 250), (-300, 100), 30, 12)
        block(alloy, (120, 760), (150, 162), (-304, 104), 8, 2)
        for x in (260, 620):
            block(orange, (x - 22, x + 22), (130, 190), (100, 112), 8, 3)
        for z in (-404, 404):
            for y in (480, 640):
                rod(alloy, (-985, y, -400), (-985, y, 400), 13, 2, n)
        for s in sides:
            rod(alloy, (-985, 400, s * 400), (-985, 650, s * 400), 15, 2, n)


def table():
    """Folding table with what an evening leaves on it."""
    n = (14, 8, 5)[level]
    slab(liner, (-600, 600), (716, 742), (-350, 350), 46, 8)
    slab(alloy, (-588, 588), (690, 718), (-338, 338), 40, 6)
    for x in sides:
        for z in sides:
            rod(alloy, (x * 540, 0, z * 300), (x * 500, 700, z * 280), 18, 2, n)
        rod(alloy, (x * 524, 180, -295), (x * 524, 180, 295), 11, 2, n)
    if level == 2:
        return
    # A mug, a case of tools and a slate with a dark face.
    spin(orange, (-390, 742, 120), up, [(0, 34), (3, 40), (88, 42), (92, 40), (90, 36), (8, 34)], n * 2)
    if level == 0:
        hose(orange, bend([Vector(p) for p in ((-352, 814, 120), (-320, 814, 120), (-320, 764, 120), (-354, 764, 120))], 16, 24), 5, 8)
    slab(enamel, (110, 470), (742, 830), (-200, 40), 22, 8)
    slab(alloy, (108, 472), (782, 789), (-202, 42), 22, 2)
    slab(steel, (240, 340), (828, 846), (-96, -72), 6, 3)
    slab(dark, (-210, 30), (742, 754), (-170, 0), 14, 3)
    slab(screen, (-198, 18), (753, 755), (-158, -12), 8, 1)
    slab(lining, (-120, 60), (742, 748), (120, 250), 3, 1)


def chair():
    """Camp chair: bent tube, laced cloth. It looks along forward."""
    n = (12, 8, 5)[level]
    for s in sides:
        x = s * 250
        path = [Vector(p) for p in ((x, 0, 230), (x, 440, 220), (x, 455, -190), (x, 900, -290))]
        hose(alloy, bend(path, 60, 24), 15, n)
        rod(alloy, (x, 455, -190), (x, 0, -260), 14, 2, n)
        if level < 2:
            for z in (230, -260):
                spin(rubber, (x, 0, z), up, [(0, 22), (16, 24), (28, 18)], n)
    rod(alloy, (-250, 150, 226), (250, 150, 226), 11, 2, n)
    rod(alloy, (-250, 150, -236), (250, 150, -236), 11, 2, n)
    slab(cloth, (-244, 244), (432, 462), (-180, 224), 30, 12)
    tilt = Vector((0, 445, -100)).normalized()
    panel(cloth, (0, 710, -252), (488, 330, 26), 40, 10, right, tilt, None if level == 0 else 1)
    if level < 2:
        panel(lining, (0, 640, -224), (380, 40, 8), 10, 3, right, tilt, 1)


def shelf():
    """Two boards on a rail, with the small things of a home. Its plate lies at zero."""
    for y in (0, 340):
        slab(liner, (-540, 540), (y - 12, y + 12), (6, 250), 18, 5)
        block(alloy, (-540, 540), (y - 12, y + 34), (244, 252), 4, 2)
    for x in (-470, 470):
        block(alloy, (x - 16, x + 16), (-60, 400), (0, 18), 6, 3)
        for y in (0, 340):
            bar(alloy, (x, y - 34, 118), (14, 34, 220), right, up)
    if level == 2:
        return
    n = 18 if level == 0 else 9
    slab(enamel, (-500, -230), (12, 170), (30, 230), 16, 8)
    slab(alloy, (-502, -228), (118, 126), (28, 232), 16, 2)
    slab(orange, (-180, 40), (12, 110), (40, 220), 20, 9)
    slab(dark, (-160, 20), (110, 178), (52, 208), 12, 5)
    for i, (x, r, h, mat) in enumerate(((130, 46, 200, steel), (240, 46, 200, steel), (370, 60, 130, enamel))):
        spin(mat, (x, 12, 130), up, [(0, r - 6), (6, r), (h - 26, r), (h - 6, r * .55), (h, r * .5), (h + 22, r * .5), (h + 24, r * .3)], n)
    for i, (w, h, mat) in enumerate(((34, 210, lining), (44, 230, enamel), (30, 190, orange), (52, 220, dark), (38, 206, cloth), (46, 224, lining))):
        x = -496 + sum((34, 44, 30, 52, 38, 46)[:i]) + i * 3
        block(mat, (x, x + w), (352, 352 + h), (50, 210), 4, 2)
    # A coil of line, hung over a small case.
    for i in range(3):
        spin(orange, (90, 362 + i * 22, 130), up, [(0, 84), (4, 96), (14, 96), (18, 84), (14, 72), (4, 72)], n, True)
    slab(enamel, (260, 500), (352, 470), (40, 226), 18, 8)
    slab(steel, (350, 410), (404, 430), (224, 236), 6, 3)


# What follows from a roof

def eave():
    """Edge of a roof with a gutter in front, so the wall below lies in a line of shade."""
    rim()
    slab(enamel, (-1500, 1500), (-26, -6), (-214, -60), 8, 5)
    block(alloy, (-1500, 1500), (-150, -14), (-222, -210), 4, 2)
    slab(alloy, (-1500, 1500), (-150, -140), (-344, -210), 4, 2)
    block(alloy, (-1500, 1500), (-150, -36), (-352, -340), 5, 3)
    if level < 2:
        slab(dark, (-1500, 1500), (-140, -134), (-340, -222), 2, 1)
        rod(alloy, (-1500, -34, -346), (1500, -34, -346), 13, 2, 10 if level == 0 else 6)
        for x in (-1050, -350, 350, 1050):
            block(steel, (x - 14, x + 14), (-170, -150), (-346, -84), 5, 2)
            block(steel, (x - 14, x + 14), (-44, -30), (-350, -206), 4, 2)


def eave_corner():
    """Fills the outer corner where two gutters meet, towards back and left."""
    slab(enamel, (-214, 0), (-26, -6), (-214, 0), 8, 5)
    slab(alloy, (-352, 0), (-150, -140), (-352, 0), 5, 2)
    block(alloy, (-352, 0), (-150, -36), (-352, -340), 5, 3)
    block(alloy, (-352, -340), (-150, -36), (-352, 0), 5, 3, right, up)
    if level < 2:
        rod(alloy, (-346, -34, -346), (0, -34, -346), 13, 2, 8)
        rod(alloy, (-346, -34, -346), (-346, -34, 0), 13, 2, 8)
        slab(steel, (-372, -316), (-160, -20), (-372, -316), 12, 4)


def downpipe():
    """From the gutter to the foot of the wall, one storey down."""
    n = (18, 10, 6)[level]
    path = [Vector(p) for p in ((230, -140, -280), (230, -230, -280), (230, -330, -112), (230, -3120, -112), (230, -3200, -220))]
    hose(alloy, bend(path, 70, 24), 42, n)
    if level == 2:
        return
    spin(alloy, (230, -166, -280), up, [(0, 46), (4, 60), (30, 62), (34, 46)], n)
    for y in (-620, -1700, -2780):
        spin(steel, (230, y, -112), up, [(0, 44), (3, 50), (31, 50), (34, 44)], n)
        block(steel, (212, 248), (y, y + 34), (-80, -50), 5, 2)


def cowl():
    """The air unit's breath on the roof: a rain cap on a flashed pipe."""
    n = (24, 12, 7)[level]
    slab(alloy, (-190, 190), (-6, 14), (-190, 190), 24, 5)
    spin(alloy, (0, 0, 0), up, [(8, 128), (20, 118), (60, 104), (330, 104)], n)
    spin(dark, (0, 300, 0), up, [(0, 96), (110, 96)], n)
    spin(enamel, (0, 390, 0), up, [(0, 104), (-16, 176), (-8, 182), (30, 168), (66, 92), (74, 20)], n)
    if level < 2:
        for i in range(4):
            t = i * tau / 4 + .4
            rod(steel, (100 * cos(t), 320, 100 * sin(t)), (100 * cos(t), 396, 100 * sin(t)), 8, 1, 6)
        spin(steel, (0, 150, 0), up, [(0, 104), (3, 111), (27, 111), (30, 104)], n)


def hatch():
    """Service hatch with its hinges, a grab bar and a run of conduit."""
    slab(alloy, (-420, 420), (-6, 70), (-420, 420), 40, 10)
    slab(enamel, (-396, 396), (66, 116), (-396, 396), 60, 18)
    if level == 2:
        return
    for x in (-250, 250):
        slab(steel, (x - 50, x + 50), (60, 128), (384, 446), 10, 5)
    path = [Vector(p) for p in ((-130, 112, -300), (-130, 190, -300), (130, 190, -300), (130, 112, -300))]
    hose(orange, bend(path, 34, 24), 13, 10 if level == 0 else 6)
    path = [Vector(p) for p in ((420, 30, 180), (760, 30, 180), (760, 30, 1300))]
    hose(rubber, bend(path, 80, 24), 18, 10 if level == 0 else 6)
    for z in (420, 860):
        slab(steel, (728, 792), (-4, 52), (z - 14, z + 14), 6, 3)


# The large array

# Twenty leaves on one mast. HomeArray.cs moves these parts and has the same measures. Two halves turn
# on one torque tube. Each carries an inner row and, on a hinge behind it, an outer row. In each row two
# leaves fold over the middle one from either side, 52 a leaf, so every hinge stands off by half of what
# lies between its leaves. No sheet is thinner or shorter than on the small panel.
WIDE, TALL, EDGE = 2500, 1800, 1265
LOW, NECK, BACK = 16, 68, -36        # Height of the hinges above the cells: right wing, left wing, outer leaves
RAILS = (780, -660)                  # Uneven, so the arms of the other half pass between
SPAR, SPARS = -69, (450, 1350)       # Locking spars run out behind the right and the left wing
SWING = Vector((1100, 0, 770))       # Pivots of the four legs


def round_count(*n):
    return n[level]


def pipe(mat, a, axis, length, outer, inner, n):
    """An open tube, so that the next one runs in it."""
    spin(mat, a, axis, [(0, outer), (length, outer), (length, inner), (0, inner)], n, True)


def shift(first, y, z):
    for i in range(first, len(trike.verts)):
        a, c, b = trike.verts[i]
        trike.verts[i] = (a, c + z * .001, b + y * .001)


def ear(s, z, reach, mate=False):
    """Two hinge ears on the edge of a leaf. The mating ears sit right beside them."""
    if level == 2:
        return
    for k in sides:
        y = TALL / 2 + k * (reach - (56 if mate else 0))
        lo, hi = min(-32, z - 8), max(-20, z + 8)
        block(steel, sorted((s * (WIDE / 2 + 3), s * (WIDE / 2 + 11))), (y - 24, y + 24), (lo, hi), 4, 2)
        # The foot grips the frame below its face.
        block(steel, sorted((s * (WIDE / 2 - 6), s * (WIDE / 2 + 6))), (y - 24, y + 24), (-30, 8), 4, 2)
        rod(steel, (s * EDGE, y - 25, z), (s * EDGE, y + 25, z), 10, 1.5, 12 if level == 0 else 6)


def ribs():
    """Stiffeners in the hollow back of a leaf, and the shoes that a spar bears on."""
    if level == 2:
        return
    for x in (-937, -312, 312, 937):
        block(alloy, (x - 18, x + 18), (46, TALL - 46), (-31, -11), 5, 2)
    if level == 0:
        for x in (-650, 650):
            block(rubber, (x - 60, x + 60), (SPARS[0] - 34, SPARS[0] + 34), (-33, -11), 8, 2)
        block(dark, (-120, -40), (TALL / 2 - 70, TALL / 2 + 70), (-32, -11), 8, 3)


def array_near():
    """Leaf beside the middle one, right wing."""
    leaf_face(WIDE, TALL, TALL / 2)
    ribs()
    ear(-1, LOW, 600, True)
    ear(1, BACK, 300)


def array_over():
    """Leaf beside the middle one, left wing. It folds over the right wing, so its hinge stands higher."""
    leaf_face(WIDE, TALL, TALL / 2)
    ribs()
    ear(1, NECK, 600, True)
    ear(-1, BACK, 300)


def array_outer():
    """Last leaf of a wing. Half a turn makes the one of the other side."""
    leaf_face(WIDE, TALL, TALL / 2)
    ribs()
    ear(-1, BACK, 300, True)


def row_frame(lo, hi, braces):
    """Middle leaf with its hinges on two rails, and the housings of two locking spars."""
    leaf_face(WIDE, TALL, TALL / 2)
    ear(1, LOW, 600)
    ear(-1, NECK, 600)
    n = round_count(16, 8, 5)
    for x in RAILS:
        # The housings run through, so a rail is three lengths between them.
        for a, b in ((lo, SPARS[0] - 28.5), (SPARS[0] + 28.5, SPARS[1] - 28.5), (SPARS[1] + 28.5, hi)):
            block(steel, (x - 35, x + 35), (a, b), (-104, -33), 8, 4)
        if level == 0:
            for y in (330, 590, 760, 1040, 1210, 1540):
                block(dark, (x - 36.5, x + 36.5), (y - 45, y + 45), (-86, -52), 12, 1)
    for y in braces:
        block(alloy, (-1225, 1225), (y - 24, y + 24), (-92, -32), 6, 3)
    for y, s in zip(SPARS, (1, -1)):
        pipe(alloy, (-1215 * s, y, SPAR), right * s, 2450, 31, 27, n)
        if level < 2:
            pipe(orange, (1195 * s, y, SPAR), right * s, 44, 33.5, 27, n)
            for x in RAILS:
                pipe(steel, (x - 46, y, SPAR), right, 92, 34.5, 28, n)
    if level == 0:
        for x in RAILS:
            for y in braces:
                for k in sides:
                    cap(steel, (x + k * 48, y, -91.5), front, 5, 8)
        block(dark, (-330, -90), (560, 740), (-88, -33), 14, 5)
        block(orange, (-250, -170), (640, 664), (-91, -86), 4, 2)
        hose(rubber, bend([Vector(p) for p in ((-320, 690, -60), (-460, 690, -60), (-460, 610, -60), (-630, 610, -60))], 30, 30), 9, 8)


def array_half():
    """Inner row on two arms that ride on the torque tube. Zero is the tube, up runs outwards, the cells look forward."""
    first = len(trike.verts)
    axis = TALL + 75
    row_frame(6, axis - 50, (70, 900, 1720))
    n = round_count(20, 10, 6)
    for x in RAILS:
        for s in sides:
            # Cheeks of the hinge that carries the outer row.
            bar(steel, (x + s * 27, axis - 25, -104), (70, 62, 13), up, forward)
            rod(steel, (x + s * 20.5, axis, -109), (x + s * 34, axis, -109), 32, 2, n)
        rod(alloy, (x - 42, axis, -109), (x + 42, axis, -109), 11, 2, 10 if level == 0 else 6)
    # One shaft turns both hinges, so the row cannot rack.
    rod(steel, (RAILS[1] + 34, axis, -109), (RAILS[0] - 34, axis, -109), 13, 2, 10 if level == 0 else 5)
    if level < 2:
        rod(enamel, (-150, axis, -109), (90, axis, -109), 31, 5, n)
        rod(orange, (-172, axis, -109), (-150, axis, -109), 26, 3, n)
        bar(steel, (-30, axis - 60, -72), (90, 110, 10), right, up)
    shift(first, 15, 720)
    for x in RAILS:
        outline = fillet([(-112, -132), (112, -132), (156, -60), (156, 90), (110, 240), (110, 662), (16, 662), (16, 604), (-110, 604), (-110, 240), (-156, 90), (-156, -60)],
                         34 if level < 2 else 0, None, 4 if level == 0 else 2)
        holes = [round_(0, 0, 113, round_count(32, 16, 8))]
        if level < 2:
            holes.append(slot(0, 400, 270, 110, 90, 6 if level == 0 else 3))
        skin(alloy, flat((x + 25, 0, 0), up, forward, right), outline, holes, thick=50, roll=3 if level == 0 else 0)
        if level < 2:
            pipe(steel, (x - 31, 0, 0), right, 62, 142, 113, round_count(32, 16, 8))
        if level == 0:
            for i in range(10):
                t = i * tau / 10
                for s in sides:
                    cap(steel, (x + s * 31, 128 * cos(t), 128 * sin(t)), right * s, 6, 8)


def array_row():
    """Outer row. Zero is its hinge, up runs outwards."""
    first = len(trike.verts)
    row_frame(117, TALL - 40, (180, 900, 1720))
    n = round_count(20, 10, 6)
    for x in RAILS:
        # Tongue between the two cheeks.
        pipe(steel, (x - 17, 45, -109), right, 34, 32, 13, n)
        bar(steel, (x, 88, -84), (62, 46, 33), up, forward)
    shift(first, -45, 109)


def array_spar():
    """First tube of a locking spar, out towards the right."""
    n = round_count(14, 8, 5)
    pipe(steel, (0, 0, 0), right, 2350, 25, 21, n)
    if level == 0:
        pipe(dark, (2310, 0, 0), right, 34, 25.8, 21, n)


def array_tip():
    n = round_count(14, 8, 5)
    rod(alloy, (0, 0, 0), (2262, 0, 0), 18, 2, n)
    rod(orange, (2255, 0, 0), (2300, 0, 0), 19.5, 4, n)


def array_head():
    """Slew drive, yoke and torque tube. Zero is the middle of the tube."""
    n = round_count(36, 18, 8)
    spin(steel, (0, -408, 0), up, [(0, 176), (6, 190), (40, 190), (46, 184)], n)
    spin(dark, (0, -362, 0), up, [(0, 172), (10, 172)], n)
    spin(enamel, (0, -352, 0), up, [(0, 184), (8, 194), (70, 194), (96, 176), (150, 150), (270, 140)], n)
    # Housing of the tilt drive.
    rod(enamel, (-290, 0, 0), (290, 0, 0), 196, 26, n)
    rod(steel, (-905, 0, 0), (905, 0, 0), 107, 6, n)
    for s in sides:
        rod(steel, (s * 286, 0, 0), (s * 322, 0, 0), 164, 5, n)
        rod(orange, (s * 556, 0, 0), (s * 590, 0, 0), 150, 5, n)
        rod(alloy, (s * 842, 0, 0), (s * 900, 0, 0), 140, 8, n)
        if level == 0:
            for i in range(12):
                t = i * tau / 12
                cap(steel, (s * 322, 142 * cos(t), 142 * sin(t)), right * s, 8, 8)
            for i in range(8):
                t = i * tau / 8
                cap(steel, (s * 900, 110 * cos(t), 110 * sin(t)), right * s, 8, 8)
    if level == 2:
        return
    # Drive motor along the housing and an eye for the crane. All of it stays within 270 of the tube,
    # where the folded rows pass.
    rod(dark, (10, 212, 0), (236, 212, 0), 52, 8, 20 if level == 0 else 10)
    rod(orange, (236, 212, 0), (258, 212, 0), 42, 6, 20 if level == 0 else 10)
    block(enamel, (-20, 200), (150, 212), (-80, 80), 16, 6)
    block(steel, (-190, -90), (170, 206), (-60, 60), 10, 4)
    pipe(steel, (-152, 222, 0), right, 24, 44, 22, 20 if level == 0 else 10)


def array_mid():
    """Second tube of the mast. Its foot is at zero."""
    n = round_count(36, 18, 8)
    pipe(alloy, (0, 0, 0), up, 1812, 178, 160, n)
    pipe(steel, (0, 1800, 0), up, 34, 194, 160, n)
    if level < 2:
        pipe(orange, (0, 700, 0), up, 26, 179, 170, n)


def array_inner():
    """Third tube, up to the slew drive. Its foot is at zero."""
    n = round_count(36, 18, 8)
    spin(steel, (0, 0, 0), up, [(0, 146), (6, 154), (1780, 154)], n)


def array_collar():
    """Slides up the mast and spreads the four stays. Zero is the line of their pins."""
    n = round_count(36, 18, 8)
    pipe(enamel, (0, -58, 0), up, 116, 236, 204, n)
    for s in sides:
        pipe(steel, (0, s * 58 - 8, 0), up, 16, 246, 204, n)
    for x in sides:
        for z in sides:
            d = Vector((x * SWING.x, 0, z * SWING.z)).normalized()
            w = d.cross(up)
            for s in sides:
                bar(steel, d * 274 + w * s * 25, (100, 62, 12), d, up)
            rod(alloy, d * 300 - w * 36, d * 300 + w * 36, 10, 2, 10 if level == 0 else 5)


def array_stay():
    """Outer tube of a stay, from the pin at zero forward."""
    n = round_count(18, 9, 6)
    pipe(steel, (-17, 0, 0), right, 34, 30, 12, n)
    spin(steel, (0, 0, 24), forward, [(0, 17), (26, 17), (44, 33), (52, 33)], n)
    pipe(alloy, (0, 0, 74), forward, 906, 34, 27, n)
    pipe(orange, (0, 0, 940), forward, 44, 38, 27, n)


def array_rod():
    """Inner tube of a stay, from the pin on the collar forward."""
    n = round_count(18, 9, 6)
    pipe(steel, (-17, 0, 0), right, 34, 30, 12, n)
    spin(steel, (0, 0, 24), forward, [(0, 17), (26, 17), (34, 23), (930, 23)], n)


def array_leg():
    """Swings out from the pallet on the pin at zero. The nut at its end lifts and levels."""
    n = round_count(24, 12, 7)
    pipe(steel, (0, -66, 0), up, 132, 68, 24, n)
    block(alloy, (-54, 54), (-62, 62), (50, 1185), 14, 6)
    pipe(steel, (0, -72, 1240), up, 144, 74, 27, n)
    if level < 2:
        for y in (-66, 66):
            slab(steel, (-46, 46), (y - 5, y + 5), (56, 420), 10, 2)
        block(orange, (-55.5, 55.5), (-40, 40), (900, 960), 6, 2)
        pipe(orange, (0, 70, 1240), up, 40, 62, 27, n)
    if level == 0:
        for z in (110, 200, 290, 380):
            for x in (-30, 30):
                cap(steel, (x, 71, z), up, 6, 8)
        for s in sides:
            for z in (520, 700):
                block(dark, sorted((s * 53, s * 55)), (-34, 34), (z - 60, z + 60), 14, .8)


def array_jack():
    """Screw on a broad shoe. The sole is at zero."""
    n = round_count(28, 14, 8)
    spin(alloy, (0, 0, 0), up, [(0, 150), (0, 164), (16, 166), (28, 146), (44, 66), (80, 42), (92, 24)], n)
    rings = []
    count = round_count(20, 7, 1)
    for i in range(count):
        a, b = i / count, (i + .5) / count
        rings += [(86 + a * 480, 22), (86 + b * 480, 22 if level == 2 else 18.5)]
    spin(steel, (0, 0, 0), up, rings + [(566, 22), (574, 14)], round_count(16, 8, 5))
    if level < 2:
        spin(rubber, (0, -10, 0), up, [(0, 146), (0, 158), (12, 160)], n)


def array_base():
    """The pallet that it travels on is the foot that it stands on. Forks go in from the front and the back."""
    n = round_count(36, 18, 8)
    lx, lz = 895, 575
    for z in (-430, 0, 430):
        slab(alloy, (-lx, lx), (0, 104), (z - 60, z + 60), 14, 6)
    # A beam all round, a deck of tread plate between.
    for s in sides:
        slab(enamel, (-lx, lx), (98, 286), sorted((s * lz, s * (lz - 120))), 20, 9)
        slab(enamel, sorted((s * lx, s * (lx - 120))), (98, 286), (-lz + 110, lz - 110), 20, 9)
    slab(tread, (-lx + 100, lx - 100), (150, 276), (-lz + 100, lz - 100), 6, 3)
    for x in sides:
        for z in sides:
            pin = Vector((x * SWING.x, 0, z * SWING.z))
            mid = Vector((x * 960, 0, z * 640))
            d = (pin - mid).normalized()
            for y in (106, 282):
                bar(steel, mid + up * y, ((pin - mid).length * 2, 130, 14), d, up.cross(d))
                rod(steel, pin + up * (y - 7), pin + up * (y + 7), 72, 2, round_count(20, 10, 6))
            rod(alloy, pin + up * 99, pin + up * 298, 20, 3, 12 if level == 0 else 6)
            # Fork of the stay above the leg.
            d = pin.normalized()
            w = d.cross(up)
            for s in sides:
                bar(steel, pin + up * 322 + w * s * 25, (66, 90, 12), d, up)
            rod(alloy, pin + up * 340 - w * 36, pin + up * 340 + w * 36, 10, 2, 10 if level == 0 else 5)
    # Mast foot and the outer tube.
    spin(steel, (0, 270, 0), up, [(0, 268), (14, 272), (22, 262), (24, 226), (52, 200)], n)
    pipe(alloy, (0, 280, 0), up, 1846, 200, 182, n)
    pipe(steel, (0, 2064, 0), up, 62, 218, 182, n)
    # Saddles that the folded halves rest on.
    for s in sides:
        slab(alloy, (-110, 110), (270, 630), sorted((s * 415, s * 535)), 16, 6)
        slab(rubber, (-130, 130), (625, 652), sorted((s * 405, s * 545)), 12, 5)
    # Drive case with its display, and the winch of the mast.
    block(enamel, (500, 880), (284, 1120), (-185, 185), 30, 10)
    block(dark, (510, 870), (270, 300), (-178, 178), 14, 4)
    if level < 2:
        for s in sides:
            z = sorted((s * 183, s * 196))
            block(alloy, (536, 844), (800, 1060), z, 20, 4)
            z = sorted((s * 194, s * 199))
            block(screen, (560, 820), (824, 1036), z, 10, 1)
            block(orange, (640, 740), (700, 730), sorted((s * 183, s * 203)), 8, 3)
        rod(dark, (-720, 392, -150), (-720, 392, 150), 104, 8, n)
        for s in sides:
            rod(enamel, (-720, 392, s * 150), (-720, 392, s * 178), 118, 6, n)
        block(steel, (-820, -620), (270, 330), (-170, 170), 12, 4)
        hose(rubber, bend([Vector(p) for p in ((520, 420, 60), (400, 420, 60), (330, 320, 40), (240, 300, 20))], 60, 30), 20, 10 if level == 0 else 6)
        for s in sides:
            for x in (-360, 360):
                block(dark, (x - 120, x + 120), (132, 236), sorted((s * (lz - 4), s * (lz + 2.5))), 16, 1)
            block(orange, (-90, 90), (170, 206), sorted((s * (lz - 4), s * (lz + 4))), 8, 1.5)
    if level == 0:
        for i in range(12):
            t = i * tau / 12
            cap(steel, (246 * cos(t), 292, 246 * sin(t)), up, 9, 10)
        for s in sides:
            for x in (-820, -600, 600, 820):
                cap(steel, (x, 192, s * lz), forward * s, 10, 10)


# HomeParts.cs reads the parts in this order, three levels of detail each.
PARTS = (deck, wall, window, door, leaf, roof, field_floor, field_wall, field_roof, field_door, field_leaf,
         rim, node, post, field_rim, field_post, leg, pad, step, stringer, handrail, stanchion,
         lamp, locker, air_unit, plate, pane, leaf_glass, field_glow, lens,
         solar_stand, solar_face, turbine, rotor, battery, light, power_post, lever, plug, cell_dock,
         press, ram, bale, bunk, table, chair, shelf, eave, eave_corner, downpipe, cowl, hatch,
         array_base, array_mid, array_inner, array_head, array_collar, array_stay, array_rod, array_leg, array_jack,
         array_half, array_row, array_near, array_over, array_outer, array_spar, array_tip, door_rim)
BUDGET = (24000, 9000, 2000)


def studio(path, parts):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 20
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1100, 760
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.36, .38, .42)
    bpy.ops.object.light_add(type="SUN", rotation=(radians(52), radians(8), radians(38)))
    bpy.context.object.data.energy = 3.2
    bpy.ops.object.camera_add()
    camera = scene.camera = bpy.context.object
    camera.data.lens = 40
    for obj in parts.values():
        obj.hide_render = True

    def shot(name, groups, eye, target):
        shown = []
        for part, at, turn in groups:
            copy = parts[part].copy()
            copy.location = (at[0], at[2], at[1])
            copy.rotation_euler = (0, 0, -radians(turn))
            copy.hide_render = False
            bpy.context.collection.objects.link(copy)
            shown.append(copy)
        camera.location = (eye[0], eye[2], eye[1])
        camera.rotation_euler = (Vector((target[0], target[2], target[1])) - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = f"{path}-{name}.png"
        bpy.ops.render.render(write_still=True)
        for copy in shown:
            bpy.data.objects.remove(copy)

    def room(names, roofed):
        floor_, walls_, roof_, post_, rim_ = names
        group = [(floor_, (0, 0, 0), 0)]
        for side, (at, turn) in enumerate((((0, 0, -1.5), 0), ((-1.5, 0, 0), 90), ((0, 0, 1.5), 180), ((1.5, 0, 0), 270))):
            group.append((walls_[side], at, turn))
            group.append((rim_, at, turn))
            if roofed:
                group.append((rim_, (at[0], 3, at[2]), turn))
        for x in sides:
            for z in sides:
                group.append((post_, (x * 1.5, 0, z * 1.5), 0))
                if names[0] == "deck":
                    group += [("node", (x * 1.5, y, z * 1.5), 0) for y in ((0, 3) if roofed else (0,))]
        if roofed:
            group.append((roof_, (0, 3, 0), 0))
        return group
    hard = ("deck", ("door", "window", "wall", "wall"), "roof", "post", "rim")
    soft = ("field_floor", ("field_door", "field_wall", "field_wall", "field_wall"), "field_roof", "field_post", "field_rim")
    leaves = [("leaf", (.35, 0, -1.5), 0)]
    shot("room", room(hard, True) + leaves, (-5.6, 2.6, -6.4), (0, 1.2, 0))
    shot("shelter", room(soft, True) + [("field_glow", (0, 0, -1.5), 0)], (4.4, 2.4, -6.4), (0, 1.25, 0))
    inside = [("deck", (0, 0, 0), 0), ("wall", (-1.5, 0, 0), 90), ("wall", (0, 0, 1.5), 180), ("window", (1.5, 0, 0), 270),
              ("post", (-1.5, 0, 1.5), 0), ("post", (1.5, 0, 1.5), 0), ("locker", (-1.1, 0, .6), 90), ("air_unit", (.2, 0, 1.12), 180),
              ("lamp", (-1.44, 2.2, -.4), 90), ("lens", (-1.44, 2.2, -.4), 90), ("plate", (.95, 1.62, 1.43), 180)]
    shot("inside", inside, (.6, 1.7, -4.2), (0, 1.1, .8))
    shot("fittings", [("locker", (-1.1, 0, 0), 180), ("air_unit", (0, 0, 0), 180), ("lamp", (.9, 1.4, 0), 180), ("lens", (.9, 1.4, 0), 180),
                      ("plate", (.9, .8, 0), 180), ("pad", (1.6, .02, 0), 0), ("step", (1.9, .6, .3), 0)], (.4, 1.5, -3.6), (.2, .85, 0))
    shot("outside", [("wall", (0, 0, 0), 0), ("post", (-1.5, 0, 0), 0), ("post", (1.5, 0, 0), 0), ("rim", (0, 3, 0), 0)],
         (1.6, 1.5, -2.6), (.2, 1.0, 0))
    # The face lies back on its hinge as it does at noon in the studio.
    parts["solar_face"].data.transform(Matrix.Translation((0, 0, 1.42)) @ Matrix.Rotation(radians(38), 4, "X") @ Matrix.Translation((0, 0, -.9)))
    shot("power", [("solar_stand", (-2.2, 0, .6), 180), ("solar_face", (-2.2, 0, .6), 180), ("battery", (-.1, 0, 0), 180), ("power_post", (1, 0, 0), 180),
                   ("lever", (1, .98, -.165), 180), ("cell_dock", (2.1, 0, 0), 180)] + [("light", (-.1 + (i - 2) * .062, .735, -.238), 180) for i in range(5)],
         (.6, 1.6, -5.4), (.1, .8, 0))
    shot("turbine", [("turbine", (0, 0, 0), 180), ("rotor", (0, 2.95, 0), 20)], (2.2, 1.5, -7), (0, 2.7, 0))
    shot("post", [("power_post", (0, 0, 0), 160), ("lever", (.06, .98, -.155), 160), ("plug", (-.55, .7, -.2), 220)], (-.9, 1.3, -1.7), (-.1, .7, 0))
    shot("works", [("press", (-.6, 0, 0), 180), ("ram", (-.77, .86, 0), 180), ("bale", (.6, 0, 0), 170), ("bale", (.6, .126, 0), 168), ("cowl", (1.5, 0, 0), 0), ("hatch", (2.4, 0, .2), 200)],
         (.4, 1.8, -4.6), (.7, .6, 0))
    shot("furniture", [("bunk", (-1.5, 0, .2), 180), ("table", (.5, 0, 0), 180), ("chair", (1.5, 0, .1), 215), ("shelf", (2.6, 1.0, 0), 180)], (.4, 1.7, -4.6), (.4, .6, 0))
    shot("eave", [("wall", (0, 0, 0), 0), ("post", (-1.5, 0, 0), 0), ("post", (1.5, 0, 0), 0), ("eave", (0, 3, 0), 0), ("eave", (-1.5, 3, 1.5), 90),
                  ("eave_corner", (-1.5, 3, 0), 0), ("downpipe", (-1.5, 3, 0), 0), ("wall", (-1.5, 0, 1.5), 90), ("roof", (0, 3, 1.5), 0), ("cowl", (.3, 3, 1.2), 0)],
         (-3.4, 2.4, -4.2), (-.4, 1.9, 0))
    shot("field", room(soft, False)[:1] + [("field_wall", (0, 0, 1.5), 180), ("field_door", (-1.5, 0, 0), 90), ("field_glow", (-1.5, 0, 0), 90)],
         (1.7, 1.7, -3.4), (-.5, 1.1, .4))


def build():
    global level
    bpy.ops.wm.read_factory_settings(use_empty=True)
    stream = io.BytesIO()
    stream.write(b"HHB1")
    parts = {}
    for draw in PARTS:
        for level in range(3):
            draw()
            if level == 0:
                fuel_cell.facet()
            obj = trike.export(stream, draw.__name__ if level == 0 else f"{draw.__name__} {level}")
            count = sum(len(p.vertices) - 2 for p in obj.data.polygons)
            assert count <= BUDGET[level], (draw.__name__, level, count)
            if level == 0:
                parts[draw.__name__] = obj
            else:
                obj.hide_render = True
    data = gzip.compress(stream.getvalue(), mtime=0)
    print(f"Home.bytes {len(data)} bytes")
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)
    if "--" in sys.argv:
        studio(sys.argv[sys.argv.index("--") + 1], parts)


if __name__ == "__main__":
    build()
