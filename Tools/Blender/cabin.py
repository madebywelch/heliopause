"""Generate the Heliopause cabin FBX with Blender 5.3 in background mode.

From the project root, run
    blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/cabin.py -- Assets/Heliopause/Models/Cabin.fbx

Use metres in ship coordinates (+X starboard, +Y up, +Z forward). The importer
applies a half-turn about Y. Keep material and group names in sync with Shipyard.
Stow and ReadingBulb are independently toggled at runtime.
"""

import argparse
import itertools
import math
import random
import sys
from math import cos, pi, radians, sin
from pathlib import Path

import bpy
from mathutils import Matrix as M
from mathutils import Vector as V
from mathutils import geometry

palette = {
    "Bone": "D7CCB8",
    "Trim": "8E8575",
    "Steel": "999997",
    "DarkSteel": "4A4742",
    "Black": "191C20",
    "Rubber": "28292B",
    "Navy": "313C51",
    "Wool": "A7421C",
    "Ivory": "E7DAC1",
    "Wood": "DCA564",
    "Leather": "795035",
    "Orange": "D6541F",
    "Coffee": "33190C",
    "Lamp": "FFC47A",
}


def create_materials():
    # Viewport colours only. Unity supplies the production materials by name.
    mats = {}
    for name, col in palette.items():
        mat = bpy.data.materials.new(name)
        mat.diffuse_color = (*[(int(col[i : i + 2], 16) / 255) ** 2.2 for i in [0, 2, 4]], 1)
        mat.metallic = 0.72 if "Steel" in name else 0.1
        mat.roughness = 0.3 if "Steel" in name else 0.55
        mats[name] = mat
    return mats


X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))


def rx(a):
    return M.Rotation(radians(a), 3, "X")


def ry(a):
    return M.Rotation(radians(a), 3, "Y")


def rz(a):
    return M.Rotation(radians(a), 3, "Z")


IDENTITY = M.Identity(3)
scene = {}
hinge_origins = {}


def group(name):
    global verts, norms, faces, idx, mnames, uvs
    verts, norms, faces, idx, mnames, uvs = scene.setdefault(name, ([], [], [], [], [], []))


def vert(p, n, uv):
    # Swap Y and Z for Blender. face() reverses the winding to match.
    verts.append((p.x, p.z, p.y))
    norms.append((n.x, n.z, n.y))
    uvs.append(uv)


def face(mat, *inds):
    if mat not in mnames:
        mnames.append(mat)
    idx.append(mnames.index(mat))
    faces.append(inds[::-1])


def box(p, dim, m="Bone", r=0.009, s=1, rot=IDENTITY):
    """Round a box by projecting its face grids onto a filleted core."""
    p = V(p)
    half = V(dim) * 0.5
    r = min(r, min(half) * 0.97)
    core = half - V((r, r, r))
    for axis in range(3):
        i, j = (axis + 1) % 3, (axis + 2) % 3
        a, b = half[i], half[j]
        c = half[axis]

        def points(extent):
            if r == 0:
                return [-extent, extent]
            return [-extent + r * (k / s) for k in range(s + 1)] + [
                extent - r * (1 - k / s) for k in range(s + 1)
            ]

        u = points(a)
        v = points(b)
        for sign in [-1, 1]:
            o = len(verts)
            for ix, x in enumerate(u):
                for iy, y in enumerate(v):
                    q = V((0, 0, 0))
                    q[axis] = sign * c
                    q[i] = x
                    q[j] = y
                    if r:
                        near = V([max(-core[k], min(core[k], q[k])) for k in range(3)])
                        norm = (q - near).normalized()
                        q = near + norm * r
                    else:
                        norm = V((int(axis == 0), int(axis == 1), int(axis == 2))) * sign
                    t = rot @ q + p
                    uv = (t.z, t.x) if axis == 1 else (t.z, t.y) if axis == 0 else (t.x, t.y)
                    vert(t, rot @ norm, uv)
                    if ix * iy:
                        b0 = o + (ix - 1) * len(v) + iy - 1
                        bb = (b0, b0 + len(v), b0 + len(v) + 1, b0 + 1)
                        face(m, *(bb if sign == 1 else bb[::-1]))


def lathe(p, profile, m="Steel", n=24, axis=Y):
    # profile pairs radius,y, outward from center at bottom to top
    p = V(p)
    axis = V(axis).normalized()
    u = axis.cross(Z if abs(axis.z) < 0.85 else X).normalized()
    w = u.cross(axis)
    dirs = [u * cos(i * 2 * pi / n) + w * sin(i * 2 * pi / n) for i in range(n + 1)]
    for (a, b), (c, d) in itertools.pairwise(profile):
        if a == c and b == d:
            continue
        o = len(verts)
        for i, f in enumerate(dirs):
            norm = (f * (d - b) + axis * (a - c)).normalized()
            for rr, h in ((a, b), (c, d)):
                point = p + f * rr + axis * h
                uv = (f.dot(u) * rr, f.dot(w) * rr) if b == d else (i / n * 2 * pi * max(a, c), h)
                vert(point, norm, uv)
            if i:
                k = o + 2 * (i - 1)
                if a == 0:
                    face(m, k, k + 1, k + 3)
                elif c == 0:
                    face(m, k, k + 1, k + 2)
                else:
                    face(m, k, k + 1, k + 3, k + 2)


def cyl(p, r, h, m="Steel", axis=Y, n=20, bev=0.0009):
    b = min(bev, r * 0.25, h * 0.22)
    t = h * 0.5
    lathe(p, [(0, -t), (r - b, -t), (r, -t + b), (r, t - b), (r - b, t), (0, t)], m, n, axis)


def bar(p, q, r, m="Steel", n=12, bev=0):
    p, q = V(p), V(q)
    d = q - p
    cyl((p + q) / 2, r, d.length, m, d, n, bev)


def ring(p, r, minor, m="Steel", axis=Y, n=40, s=6):
    lathe(
        p, [(r + minor * cos(i * 2 * pi / s), minor * sin(i * 2 * pi / s)) for i in range(s + 1)], m, n, axis
    )


def pipe(points, r, m="Steel", n=12):
    pts = list(map(V, points))
    for i, p in enumerate(pts):
        tangent = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if i == 0:
            u = tangent.cross(Y if abs(tangent.y) < 0.8 else X).normalized()
        u = (u - tangent.dot(u) * tangent).normalized()
        w = u.cross(tangent)
        o = len(verts)
        for j in range(n + 1):
            angle = j * 2 * pi / n
            norm = u * cos(angle) + w * sin(angle)
            vert(p + norm * r, norm, (r * angle, (pts[0] - p).length))
            if i * j:
                k = o + j - n - 2
                face(m, k, k + n + 1, k + n + 2, k + 1)


def screw(p, normal=Y, r=0.007):
    p = V(p)
    cyl(p, r, 0.0024, "Steel", normal, 10, 0.0004)
    cyl(p + normal * 0.0014, r * 0.48, 0.0006, "Black", normal, 6, 0)


def contours(rows, material, ends=True, bands=None):
    """Sweep closed profiles, keeping UVs in metres and normals continuous across the seam."""
    count = len(rows[0])
    start = len(verts)
    length = 0.0
    for i, row in enumerate(rows):
        prev = rows[max(i - 1, 0)]
        nxt = rows[min(i + 1, len(rows) - 1)]
        length += (row[0] - prev[0]).length
        across = 0.0
        for j in range(count + 1):
            k = j % count
            p = row[k]
            if j:
                across += (p - row[k - 1]).length
            along = (p - prev[k]).normalized() + (nxt[k] - p).normalized()
            side = (p - row[k - 1]).normalized() + (row[(k + 1) % count] - p).normalized()
            vert(p, along.cross(side).normalized(), (length, across))
            if i and j:
                a = start + (i - 1) * (count + 1) + j - 1
                mat = material if isinstance(material, str) else material[i - 1]
                if bands:
                    mat = bands.get(j - 1, mat)
                face(mat, a, a + count + 1, a + count + 2, a + 1)
    if ends:
        for index, row in [(0, rows[0]), (-1, rows[-1][::-1])]:
            base = len(verts)
            centre = sum(row, V()) / count
            normal = geometry.normal(row)
            u = (row[0] - centre).normalized()
            v = normal.cross(u)
            for p in row:
                vert(p, normal, (u.dot(p - centre), v.dot(p - centre)))
            mat = material if isinstance(material, str) else material[index]
            # Concave shell and textile hems need constrained end caps.
            for a, b, c in geometry.tessellate_polygon([row]):
                face(mat, base + a, base + b, base + c)


def rim(p, u, v, w, h, radius, segments=5):
    """Closed rectangular profile, with straight tangents between radius corners."""
    points = []
    for corner, (a, b) in enumerate([(1, 1), (-1, 1), (-1, -1), (1, -1)]):
        centre = p + u * (a * (w / 2 - radius)) + v * (b * (h / 2 - radius))
        for i in range(segments + 1):
            t = pi / 2 * (corner + i / segments)
            points.append(centre + (u * cos(t) + v * sin(t)) * radius)
    return points


def pull_panel(p, normal, width, height, thickness=0.029, offset=0.0):
    """Form a real recessed finger cup in the door skin, then span it with a rolled pull."""
    u = Y.cross(normal)
    half = thickness / 2
    centre = p + u * offset
    lip = centre + normal * half
    pocket = [
        (0.100, 0.052, 0.017, -0.022, "Black"),
        (0.106, 0.058, 0.020, -0.022, "Black"),
        (0.112, 0.064, 0.023, -0.019, "Rubber"),
        (0.114, 0.066, 0.024, -0.015, "Rubber"),
        (0.114, 0.066, 0.024, 0.001, "Rubber"),
        (0.118, 0.070, 0.026, 0.003, "Steel"),
        (0.129, 0.081, 0.0315, 0.003, "DarkSteel"),
        (0.133, 0.085, 0.0335, 0.001, "DarkSteel"),
        (0.133, 0.085, 0.0335, 0.000, "Black"),
        (0.142, 0.094, 0.035, 0.000, "Bone"),
    ]
    rows = [rim(lip + normal * dz, u, Y, w, h, r) for w, h, r, dz, _ in pocket]
    # Each edge is rolled into the back. Leave flat tangencies under the hinge leaves.
    for inset, z in [(0.013, half), (0.006, half), (0.002, half - 0.002), (0, half - 0.006),
                     (0, -half + 0.004), (0.002, -half + 0.001), (0.005, -half)]:
        rows.append(rim(p + normal * z, u, Y, width - 2 * inset, height - 2 * inset, 0.021 - inset))
    contours(rows, [m for *_, m in pocket[1:]] + ["Bone"] * (len(rows) - len(pocket)))
    # Pull clear of the cup floor with rolled edges. Ends land inside the metal escutcheon.
    grip = lip + Y * 0.012
    contours([rim(grip + u * x + normal * z, Y, -normal, h, d, 0.003, 3)
              for x, z, h, d in [(-0.059, 0, 0.019, 0.008), (-0.051, 0.004, 0.020, 0.010),
                                  (-0.034, 0.007, 0.016, 0.010), (0.034, 0.007, 0.016, 0.010),
                                  (0.051, 0.004, 0.020, 0.010), (0.059, 0, 0.019, 0.008)]], "Steel")


def cubby(x, y, z, h, w, sign=1, mat="Bone", handle=True):
    if handle:
        pull_panel(V((x, y, z)), X * sign, w, h)
    else:
        box((x, y, z), (0.029, h, w), mat, 0.011, 2)
    for sy in [-1, 1]:
        for sz in [-1, 1]:
            screw((x + 0.015 * sign, y + (h / 2 - 0.024) * sy, z + (w / 2 - 0.026) * sz), X * sign, 0.005)


def light(x, y, z, rad=0.084):
    cyl((x, y + 0.018, z), rad * 1.39, 0.042, "Trim", Y, 40, 0.005)
    cyl((x, y - 0.002, z), rad * 1.13, 0.012, "DarkSteel", Y, 40)
    cyl((x, y - 0.009, z), rad, 0.007, "Lamp", Y, 40)
    ring((x, y - 0.013, z), rad, 0.004, "Steel")
    # Recessed diffuser and retaining screws sit clear of their mounting flange.
    for k in range(6):
        a = k * pi / 3
        screw((x + cos(a) * rad * 1.23, y - 0.004, z + sin(a) * rad * 1.23), -Y, 0.004)


def vent(p, w, h, sign):
    x, y, z = p
    box((x, y, z), (0.018, h, w), "DarkSteel", 0.007, 2)
    box((x + sign * 0.009, y, z), (0.003, h - 0.02, w - 0.02), "Black", 0.001)
    k = int((h - 0.02) / 0.014)
    for i in range(k):
        box(
            (x + sign * 0.013, y + (i - (k - 1) / 2) * 0.014, z),
            (0.013, 0.005, w - 0.03),
            "Trim",
            0.002,
            1,
            rz(-15 * sign),
        )


alphabet = {}


def glyph(ch):
    # Triangulate Blender's built-in glyphs once. The player needs no font files.
    if ch in alphabet:
        return alphabet[ch]
    font = bpy.data.curves.new("Glyph", "FONT")
    font.body = ch
    font.size = 1
    font.align_x = "CENTER"
    font.align_y = "CENTER"
    font.resolution_u = 3
    ob = bpy.data.objects.new("Glyph", font)
    bpy.context.collection.objects.link(ob)
    mesh = ob.to_mesh()
    pts = [(v.co.x, v.co.y) for v in mesh.vertices]
    indices = [list(f.vertices) for f in mesh.polygons]
    ob.to_mesh_clear()
    bpy.data.objects.remove(ob, do_unlink=True)
    bpy.data.curves.remove(font)
    alphabet[ch] = (pts, indices)
    return pts, indices


def label(p, word, u, v, size, mat="Ivory"):
    p = V(p)
    n = -u.cross(v)
    glyphs = []
    width = 0
    for ch in word:
        pts, idx = glyph(ch) if ch != " " else ([], [])
        half = max([abs(a) for a, b in pts], default=0.107)
        glyphs.append((width + half, pts, idx))
        width += 2 * half + 0.11
    for offset, pts, indices in glyphs:
        o = len(verts)
        for a, b in pts:
            vert(p + u * size * (a + offset - (width - 0.11) * 0.5) + v * (size * b), n, (a * size, b * size))
        for seq in indices:
            face(mat, *[o + i for i in seq[::-1]])


def rounded_top(p, w, d, h, r, m):
    p = V(p)
    outline = []
    for i in range(4):
        a = (w * 0.5 - r) * [1, -1, -1, 1][i]
        b = (d * 0.5 - r) * [1, 1, -1, -1][i]
        for k in range(7):
            t = pi * 0.5 * (i + k / 6.0)
            outline.append(V((a + r * cos(t), 0, b + r * sin(t))))
    for i, pt in enumerate(outline):
        pt1 = outline[(i + 1) % len(outline)]
        side = Y.cross(pt1 - pt).normalized()
        o = len(verts)
        for xy, yy in [(pt, -h * 0.5), (pt, h * 0.5), (pt1, h * 0.5), (pt1, -h * 0.5)]:
            xyz = p + xy + Y * yy
            vert(xyz, side, (xyz.x + xyz.z, xyz.y))
        face(m, o, o + 1, o + 2, o + 3)
        for s in [-1, 1]:
            o = len(verts)
            for q in [V((0, 0, 0)), pt, pt1]:
                pos = p + Y * s * h * 0.5 + q
                vert(pos, Y * s, (pos.z, pos.x))
            if s > 0:
                face(m, o, o + 2, o + 1)
            else:
                face(m, o, o + 1, o + 2)


def counter_layer(xa, xb, za, zb, y0, y1, m):
    # Tessellate rectangular worktop around the circular sink cutout
    x0 = -1.168
    z0 = -1.231
    rad = 0.251
    angles = [i * pi / 24 for i in range(48)]
    angles += [math.atan2(z - z0, x - x0) % (2 * pi) for x in [xa, xb] for z in [za, zb]]
    angles.sort()
    for i, t in enumerate(angles):
        t2 = angles[(i + 1) % len(angles)]
        path = []
        for ang in [t, t2]:
            vx = cos(ang)
            vz = sin(ang)
            edge = min(
                ((xa if vx < 0 else xb) - x0) / vx if vx else 1000,
                ((za if vz < 0 else zb) - z0) / vz if vz else 1000,
            )
            path.append((V((x0 + vx * rad, y1, z0 + vz * rad)), V((x0 + vx * edge, y1, z0 + vz * edge))))
        (a, b), (d, c) = path
        o = len(verts)
        for p in [a, d, c, b]:
            vert(p, Y, (p.z, p.x))
        face(m, o, o + 1, o + 2, o + 3)
        o = len(verts)
        normal = Y.cross(c - b).normalized()
        for p in [b, c, c - Y * (y1 - y0), b - Y * (y1 - y0)]:
            vert(p, normal, (p.z + p.x, p.y))
        face(m, o, o + 1, o + 2, o + 3)


def recess(x, y, z, h, w, depth, sign, frame="Bone"):
    """Open carcass with a lined back and a continuous shadow reveal."""
    inner = x - sign * (depth / 2 + 0.016)
    box((x - sign * (depth + 0.016), y, z), (0.013, h, w), "DarkSteel", 0.004)
    for s in (-1, 1):
        box((inner, y + s * (h / 2 - 0.008), z), (depth, 0.016, w), frame, 0.005)
        box((inner, y, z + s * (w / 2 - 0.008)), (depth, h - 0.032, 0.016), frame, 0.005)


def hinges(door, frame, edge, normal, outside, axis, span, thickness=0.029):
    """Two captive pins. Export the moving leaf with its origin on their common axis."""
    face = thickness / 2
    origin = edge + normal * (face + 0.009)
    hinge_origins[door] = (origin.x, origin.z, origin.y)

    def leaf(center, depth, width, length, material, bevel=0.001):
        size = normal * depth + outside * width + axis * length
        box(center, tuple(abs(v) for v in size), material, bevel, 1)

    # The fixed extrusion returns behind the door and joins the cabinet side.
    group(frame)
    leaf(edge - normal * 0.033, 0.016, 0.029, span - 0.004, "DarkSteel", 0.002)
    leaf(edge + outside * 0.011 - normal * 0.011, 0.052, 0.019, span - 0.006, "Trim", 0.002)
    for side in (-1, 1):
        p = origin + side * axis * (span * 0.5 - min(0.083, span * 0.208))
        group(frame)
        cyl(p, 0.0035, 0.083, "Steel", axis, 14)
        for end in (-1, 1):
            q = p + axis * (0.0295 * end)
            cyl(q, 0.009, 0.021, "DarkSteel", axis, 20)
            cyl(q + axis * (0.011 * end), 0.007, 0.002, "Steel", axis, 16)
            leaf(q + outside * 0.011 - normal * 0.008, 0.019, 0.017, 0.017, "DarkSteel", 0.0015)
            screw(q + outside * 0.014 + normal * 0.0015, normal, 0.004)

        group(door)
        # Through-bolted backplate on the reverse of the moving panel.
        rear = edge + axis * (side * (span * 0.5 - min(0.083, span * 0.208))) - normal * (face + 0.001)
        leaf(rear - outside * 0.031, 0.0025, 0.031, 0.054, "Trim")
        for end in (-1, 1):
            screw(rear - outside * 0.024 + axis * (end * 0.010) - normal * 0.0015, -normal, 0.005)
        # Hollow rotating knuckle between the fixed bearings. The pin is
        # 7 mm across, and the bore has 0.4 mm of diametral clearance.
        lathe(
            p,
            [
                (0.0037, -0.018),
                (0.008, -0.018),
                (0.009, -0.017),
                (0.009, 0.017),
                (0.008, 0.018),
                (0.0037, 0.018),
                (0.0037, -0.018),
            ],
            "Steel",
            20,
            axis,
        )
        leaf(p - outside * 0.019 - normal * 0.007, 0.005, 0.027, 0.034, "DarkSteel", 0.0018)
        leaf(p - outside * 0.007 - normal * 0.003, 0.007, 0.005, 0.033, "Steel", 0.001)
        for end in (-1, 1):
            screw(p - outside * 0.024 - normal * 0.004 + axis * (end * 0.010), normal, 0.005)
    group(frame)


def drawer(name, x, y, z, h, w, sign, depth):
    """An empty runner-mounted tray, with fixed channels inside each bay."""
    recess(x, y, z, h, w, depth + 0.017, sign)
    floor = y - h * 0.5 + 0.037
    cx = x - sign * (depth * 0.5 + 0.016)
    lip = min(0.37, h * 0.51)
    # The channels stay captive at full extension. Their mating runners
    # travel with the tray and sit 0.5 mm inboard of each channel.
    for side in (-1, 1):
        box((cx, floor + 0.034, z + side * (w / 2 - 0.019)), (depth, 0.041, 0.007), "DarkSteel", 0.002)
    group(name)
    # The towel rail doubles as the pull on the tall galley drawer.
    cubby(x, y, z, h, w, sign, handle=name != "GalleyRack")
    box((cx + sign * 0.002, floor - 0.007, z), (depth + 0.004, 0.014, w - 0.054), "Trim", 0.005)
    box((cx, floor + 0.001, z), (depth - 0.038, 0.003, w - 0.087), "DarkSteel", 0.001)
    for side in (-1, 1):
        wall = z + (w / 2 - 0.034) * side
        box((cx + sign * 0.002, floor + lip * 0.5, wall), (depth + 0.004, 0.014 + lip, 0.012), "Steel", 0.004)
        box((cx, floor + 0.034, z + side * (w / 2 - 0.026)), (depth - 0.012, 0.024, 0.006), "Steel", 0.001)
        for i in (-1, 1):
            screw((cx + i * depth * 0.399, floor + 0.034, wall - 0.006 * side), -Z * side, 0.005)
    box((x - sign * (depth + 0.009), floor + lip * 0.5, z), (0.014, lip, w - 0.06), "Steel", 0.004)


def pantry(name, x, y, z, h, w, sign):
    recess(x, y, z, h, w, 0.435, sign)
    group(name)
    cubby(x, y, z, h, w, sign)
    hinges(name, "Stowage", V((x, y + h / 2, z)), X * sign, Y, Z, w)


def deck():
    group("Deck")
    for i in range(10):
        z = -4.08 + 0.84 * i
        box((0, 0.006, z), (3.29, 0.012, 0.834), "Rubber", 0.005)
        box((0, 0.013, z), (1.04, 0.008, 0.81), "DarkSteel", 0.003)
        box((0, 0.016, z), (1.023, 0.009, 0.797), "Black", 0.004)
        box((0, 0.019, z), (1.006, 0.01, 0.782), "Rubber", 0.004)
        for sx in [-1, 1]:
            for sz in [-1, 1]:
                screw((sx * 0.47, 0.024, z + sz * 0.362), Y, 0.009)
            box((sx * 0.56, 0.014, z), (0.017, 0.01, 0.832), "Trim", 0.003)
        box((0, 0.024, z - 0.366), (0.092, 0.004, 0.04), "Trim", 0.002)
        cyl((0, 0.027, z - 0.366), 0.011, 0.003, "Black")
        box((0, 0.029, z - 0.366), (0.016, 0.003, 0.003), "Steel", 0)
        # overhead
        box((0, 2.33, z), (2.32, 0.045, 0.83), "Bone", 0.018, 2)
        box((0, 2.303, z), (1.80, 0.018, 0.69), "Trim", 0.006)
        box((0, 2.294, z), (1.78, 0.025, 0.67), "Bone", 0.011, 2)
        for sx in [-1, 1]:
            for sz in [-1, 1]:
                screw((sx * 0.86, 2.28, z + sz * 0.302), -Y, 0.006)
            if i % 2 == 1:
                for j in range(14):
                    box((sx * 0.75, 2.28, z + (j - 6.5) * 0.013), (0.19, 0.006, 0.006), "DarkSteel", 0.002)
    for z in [-3.3, -1.2, 0.86, 2.94]:
        light(0, 2.28, z, 0.102)
    for z in [-4.36, -2.24, 1.76, 3.52]:
        # One bent extrusion from sill to sill. A recessed web wraps both haunches.
        centre, radius, spring = 1.155, 0.345, 1.913
        path = [(V((-1.50, 0.010, z)), -X)]
        for side in [-1, 1]:
            for step in range(17):
                t = pi / 2 * (step / 16 if side < 0 else 1 - step / 16)
                radial = side * X * cos(t) + Y * sin(t)
                path.append((V((side * centre, spring, z)) + radius * radial, radial))
        path.append((V((1.50, 0.010, z)), X))
        contours([rim(p, axis, -Z, 0.095, 0.129, 0.021, 5) for p, axis in path], "Bone")
        for side in (-1, 1):
            contours([rim(p + side * Z * 0.064, axis, -Z, 0.034, 0.004, 0.0015, 2)
                      for p, axis in path], "Trim")
            for y in [0.23, 1.67]:
                screw((side * 1.452, y, z), -X * side, 0.009)


def chart_table():
    group("WindowDesk")
    # tabletop
    for i, mat in enumerate(["Leather", "Wood", "Leather", "Wood", "Leather", "Wood"]):
        rounded_top((1.236, 0.733 + i * 0.006, -1.71), 0.768, 0.863, 0.006, 0.069, mat)
    rounded_top((1.236, 0.763, -1.71), 0.775, 0.870, 0.014, 0.071, "Wood")
    for x in [0.897, 1.528]:
        for z in [-2.091, -1.329]:
            screw((x, 0.77, z), Y, 0.012)
    for z in [-2.079, -1.341]:
        box((1.58, 0.551, z), (0.057, 0.389, 0.073), "Trim", 0.02)
        bar((1.577, 0.414, z), (0.963, 0.729, z), 0.025, "DarkSteel")
        bar((1.578, 0.414, z), (1.32, 0.545, z), 0.029, "Steel")
        for x, y in [(1.578, 0.414), (0.963, 0.729)]:
            cyl((x, y, z), 0.038, 0.084, "Steel", Z)
    box((1.603, 0.389, -1.71), (0.094, 0.674, 0.874), "Trim", 0.026, 2)
    for z in [-2.044, -1.376]:
        box((1.51, 0.747, z), (0.187, 0.038, 0.047), "DarkSteel", 0.016, 2)
        cyl((1.481, 0.712, z), 0.024, 0.066, "Steel", Z)
        screw((1.481, 0.712, z - 0.034), -Z, 0.007)
    cubby(1.547, 0.389, -1.71, 0.572, 0.80, -1, "Bone", False)
    cyl((1.1, 0.771, -1.452), 0.098, 0.006, "Steel", Y, 52)
    cyl((1.1, 0.775, -1.452), 0.083, 0.006, "Black", Y, 52)
    ring((1.1, 0.778, -1.452), 0.084, 0.003, "Steel")
    # Captive chart stool bolted through the deck alongside the centre tread.
    base = V((0.651, 0, -1.70))
    lathe(base, [(0, 0.012), (0.157, 0.012), (0.16, 0.016), (0.16, 0.029),
                 (0.155, 0.034), (0.111, 0.034), (0.095, 0.039), (0.079, 0.051),
                 (0.062, 0.077), (0.061, 0.143), (0.057, 0.148), (0, 0.148)], "DarkSteel", 48)
    for i in range(6):
        a = pi * i / 3
        screw(base + V((cos(a) * 0.133, 0.034, sin(a) * 0.133)), Y, 0.009)
    lathe(base, [(0, 0.148), (0.055, 0.148), (0.055, 0.156), (0.044, 0.158),
                 (0.044, 0.304), (0, 0.304)], "Steel", 40)
    lathe(base, [(0, 0.259), (0.058, 0.259), (0.061, 0.266), (0.061, 0.346),
                 (0.073, 0.366), (0.109, 0.382), (0.122, 0.396), (0, 0.396)], "DarkSteel", 40)
    contours([rim(base + Y * y, X, Z, w, d, r, 8)
              for y, w, d, r in [(0.387, 0.24, 0.25, 0.11), (0.402, 0.324, 0.367, 0.119),
                                 (0.420, 0.377, 0.416, 0.116), (0.430, 0.384, 0.422, 0.116),
                                 (0.437, 0.382, 0.420, 0.115), (0.443, 0.393, 0.433, 0.120),
                                 (0.466, 0.405, 0.446, 0.128), (0.501, 0.395, 0.439, 0.139),
                                 (0.515, 0.366, 0.414, 0.142), (0.522, 0.329, 0.375, 0.151),
                                 (0.525, 0.268, 0.294, 0.131)]],
             ["DarkSteel", "DarkSteel", "Trim", "Rubber"] + ["Navy"] * 6)
    seam = rim(base + Y * 0.49, X, Z, 0.402, 0.445, 0.135, 9)
    pipe(seam + [seam[0]], 0.0022, "Black", 8)


def loose_items():
    group("Stow")
    rng = random.Random(141)
    cup = (1.1, 0.778, -1.452)
    lathe(
        cup,
        [
            (0, 0),
            (0.052, 0),
            (0.057, 0.004),
            (0.058, 0.012),
            (0.059, 0.109),
            (0.056, 0.112),
            (0.054, 0.109),
            (0.053, 0.01),
            (0, 0.01),
        ],
        "Ivory",
        52,
    )
    ring((1.1, 0.889, -1.452), 0.058, 0.0038, "Black", Y, 52, 8)
    cyl((1.1, 0.882, -1.452), 0.054, 0.004, "Coffee", Y, 48)
    pipe(
        [
            V((1.10, 0.834 + 0.037 * cos(t * pi / 28), -1.452))
            + V((-0.764, 0, 0.646)) * (0.053 + 0.045 * sin(t * pi / 28))
            for t in range(29)
        ],
        0.0068,
        "Ivory",
        14,
    )
    for i in range(16):
        a = rng.random() * pi
        cyl(
            (1.1 + 0.048 * cos(a), 0.884, -1.452 + 0.048 * sin(a)),
            rng.uniform(0.0006, 0.0021),
            0.0006,
            "Wood",
            Y,
            7,
            0,
        )
    # notebook and pencil
    p = V((1.17, 0.771, -1.87))
    rot = ry(-12)
    for height, dy, mat in [(0.002, 0.004, "Leather"), (0.014, 0.02, "Ivory"), (0.026, 0.004, "Leather")]:
        box(p + V((0, height, 0)), (0.293, dy, 0.218), mat, 0.002, 2, rot)
    for i in range(4):
        box(p + V((0, 0.006 + i * 0.004, 0)), (0.294, 0.0006, 0.22), "Trim", 0, 1, rot)
    box(p + rot @ V((0, 0.014, 0.108)), (0.293, 0.029, 0.013), "Leather", 0.006, 2, rot)
    box(p + rot @ V((0, 0.015, -0.073)), (0.299, 0.032, 0.005), "DarkSteel", 0.002, 1, rot)
    dir = V((0.93, 0, -0.34)).normalized()
    p = V((1.076, 0.777, -1.648))
    bar(p - dir * 0.073, p + dir * 0.073, 0.006, "Navy", 6)
    bar(p + dir * 0.066, p + dir * 0.078, 0.0063, "Steel")
    bar(p + dir * 0.078, p + dir * 0.086, 0.006, "Orange")
    lathe(p, [(0.001, -0.095), (0.006, -0.073)], "Wood", 8, dir)
    bar(p - dir * 0.098, p - dir * 0.094, 0.001, "Black")
    label(
        p=V((1.17, 0.801, -1.87)) + rot @ V((0, 0, 0.031)),
        word="FIELD NOTES",
        u=rot @ (-Z),
        v=rot @ X,
        size=0.014,
        mat="Wood",
    )


def linen(centre, width, depth, loft, cover=False):
    """A curved woven surface. The turned hem shares the edge of the resting underside."""
    rows, strips = [], []
    steps = 84 if cover else 38
    for i in range(steps + 1):
        u = i / steps
        end = min(1, min(u, 1 - u) * 11)
        fullness = 0.10 + 0.90 * math.sqrt(1 - (1 - end) ** 2)
        half = width * 0.5 - 0.046 * (1 - fullness)
        edge = loft * 0.05
        base = centre + Z * (depth * (u - 0.5))
        row = []
        for j in range(49):
            t = j / 24 - 1
            # Width of the sewn channels stays constant through the folds.
            wave = 0.055 * sin(29 * t + 2.3 * sin(12 * u)) + 0.045 * sin(41 * u - 11 * t)
            if cover:
                crown = 0.85 - 0.12 * cos(10 * pi * t) - 0.17 * abs(t) ** 6
            else:
                crown = (1 - 0.60 * t**4) * (0.51 + 0.43 * sin(pi * u))
                wave *= 0.12 + 1.5 * abs(t)**4 + 0.7 * (1 - end)
            y = edge + (loft - edge) * (crown + wave) * fullness
            row.append(base + X * (half * t) + Y * y)
        row.extend([base + X * (half + 0.003) + Y * edge, base + X * half,
                    base - X * half, base - X * (half + 0.003) + Y * edge])
        rows.append(row)
        if i:
            border = i in [steps - 9, steps - 8, steps - 6, steps - 5]
            strips.append("Ivory" if not cover or border else "Wool")
    contours(rows, strips)
    for j in (49, 52):
        pipe([row[j] for row in rows], 0.0022, "Leather" if cover else "Trim", 8)


def draped_towel(centre, width, drop, radius):
    """Both faces of a single cloth curving over the rail and falling into soft folds."""
    layers = []
    path = [(-1, -drop * u) for u in (0.69, 0.50, 0.32, 0.15, 0.05)]
    path.extend([(cos(t), radius * sin(t)) for t in (i * pi / 16 for i in range(16, -1, -1))])
    path.extend([(1, -drop * u) for u in (0.05, 0.15, 0.32, 0.50, 0.69, 0.85, 0.95, 1)])
    for i in range(53):
        u = i / 52
        row = []
        for layer in [0.0018, -0.0018]:
            for x, y in (path if layer > 0 else reversed(path)):
                t = max(0, -y / drop)
                drift = sin(32 * u + t * 1.3) + 0.35 * sin(58 * u - 2 * t)
                dx = x * (radius + layer + 0.012 * t) + drift * (0.001 + 0.014 * t)
                dy = y + (layer * y / radius if y > 0 else 0) + 0.006 * t * sin(17 * u - 0.7)
                row.append(centre + V((dx, dy, width * (u - 0.5))))
        layers.append(row)
    contours(layers, ["Wool" if i in [3, 4, 46, 47] else "Ivory" for i in range(52)])


def berth():
    group("Berth")
    box((1.177, 0.439, -0.082), (0.933, 0.033, 2.204), "Bone", 0.014, 3)
    box((1.18, 0.062, -0.082), (0.887, 0.102, 2.159), "DarkSteel", 0.026)
    for z in [-0.433, 0.271]:
        box((0.751, 0.272, z), (0.049, 0.306, 0.021), "DarkSteel", 0.003)
    for y in [0.118, 0.421]:
        box((0.766, y, -0.081), (0.08, 0.015, 2.115), "DarkSteel", 0.003)
    for i in range(3):
        group("Berth")
        drawer(f"BunkDrawer{i}", 0.707, 0.272, -0.785 + i * 0.704, 0.297, 0.691, -1, 0.561)
    group("Berth")
    for z in [-0.937, 0.798]:
        box((0.724, 0.079, z), (0.028, 0.058, 0.139), "Black", 0.013)
        box((0.708, 0.079, z), (0.017, 0.035, 0.111), "Lamp", 0.007)
    # One upholstered mattress, bound seam and a single quilt pulled up to the pillow.
    mattress = V((1.159, 0.455, -0.082))
    contours([rim(mattress + y * Y, X, Z, 0.924 - d, 2.141 - d, 0.085 - d * 0.5, 8)
              for y, d in [(0, 0.072), (0.006, 0.033), (0.018, 0.011), (0.040, 0.002),
                           (0.108, 0), (0.128, 0.007), (0.138, 0.019), (0.145, 0.045),
                           (0.147, 0.063)]], "Navy")
    seam = rim(mattress + Y * 0.111, X, Z, 0.923, 2.14, 0.085, 8)
    pipe(seam + [seam[0]], 0.0026, "Black", 8)
    linen(V((1.159, 0.602, -0.354)), 0.855, 1.581, 0.042, True)
    linen(V((1.159, 0.602, 0.708)), 0.711, 0.482, 0.159)
    # The bunk air return sits against the pressure lining. The blades extend
    # into the side walls of a single recessed casting.
    duct = V((1.650, 1.626, 0.607))
    contours([rim(duct - X * depth, Z, Y, width, height, radius, 7)
              for depth, width, height, radius in [
                  (0.003, 0.184, 0.090, 0.012), (0.003, 0.192, 0.098, 0.016),
                  (0.006, 0.196, 0.102, 0.018), (0.020, 0.196, 0.102, 0.018),
                  (0.023, 0.200, 0.106, 0.020), (0.024, 0.204, 0.110, 0.022),
                  (0.024, 0.220, 0.126, 0.030), (0.022, 0.228, 0.134, 0.034),
                  (0.018, 0.232, 0.138, 0.036), (0, 0.232, 0.138, 0.036)]],
             ["Black", "Black", "DarkSteel", "DarkSteel", "Steel", "Trim", "Trim", "Trim", "Trim"])
    for i in range(-3, 4):
        box(duct - X * 0.013 + Y * (i * 0.013), (0.014, 0.003, 0.197), "DarkSteel", 0.0013, 2, rz(28))
    for side in (-1, 1):
        screw(duct - X * 0.024 + Z * (0.106 * side), -X, 0.005)
    # A hanging return under the locker carries the lamp clear of the
    # observation glass. The air intake remains on the solid jamb.
    bracket = V((1.606, 1.871, 0.218))
    contours([rim(bracket + Y*y, X, Z, w, d, .008, 6)
              for y,w,d in [(-.162,.047,.091),(-.157,.047,.122),(-.144,.047,.152),
                            (-.128,.047,.16),(-.016,.047,.16),(-.004,.051,.168)]], "Trim")
    # Swan neck with two compression collars on a flange seated against the bracket.
    root = V((1.629, 1.787, 0.218))
    lathe(root, [(0, -0.021), (0.069, -0.021), (0.073, 0.005), (0.073, 0.043), (0.069, 0.049),
                 (0.045, 0.049), (0.042, 0.053), (0.034, 0.061), (0.032, 0.077),
                 (0.030, 0.079), (0, 0.079)], "DarkSteel", 48, -X)
    for i in range(4):
        a = (i + 0.5) * pi / 2
        screw(root - X * 0.049 + (Y * cos(a) + Z * sin(a)) * 0.057, -X, 0.005)
    lathe(root, [(0.018, 0.079), (0.027, 0.079), (0.027, 0.084), (0.024, 0.088),
                 (0.022, 0.105), (0.018, 0.107)], "Steel", 36, -X)
    pipe([root - X * 0.078, root - X * 0.248] +
         [V((1.367 - 0.056 * sin(t), 1.731 + 0.056 * cos(t), 0.218))
          for t in [i * pi / 32 for i in range(17)]] + [V((1.311, 1.708, 0.218))], 0.018, "DarkSteel", 24)
    lamp = V((1.311, 1.584, 0.218))
    lathe(lamp, [(0.018, 0.122), (0.029, 0.122), (0.027, 0.141), (0.025, 0.144),
                 (0.020, 0.150), (0.018, 0.150)], "Steel", 36)
    # Rolled lip, double-walled spun shade and flush diffuser retaining ring.
    profile = [(0.126, 0.002), (0.126, 0.011), (0.122, 0.030), (0.113, 0.051),
               (0.099, 0.073), (0.082, 0.092), (0.065, 0.104), (0.045, 0.113),
               (0.036, 0.118), (0.033, 0.125), (0.030, 0.130)]
    circle = [X * cos(i * pi / 32) + Z * sin(i * pi / 32) for i in range(64)]
    shell = profile + [(r - 0.005, h) for r, h in reversed(profile)] + [profile[0]]
    contours([[lamp + Y * h + direction * r for direction in circle] for r, h in shell],
             "DarkSteel", ends=False)
    ring(lamp + Y * 0.002, 0.123, 0.003, "Steel", Y, 56, 8)
    ring(lamp + Y * 0.109, 0.055, 0.002, "Trim", Y, 48, 8)


def reading_bulb():
    group("ReadingBulb")
    cyl((1.311, 1.586, 0.218), 0.121, 0.007, "Lamp", Y, 56)
    lathe(
        (1.311, 1.588, 0.218),
        [(0.041 * cos(a * pi / 24), -0.027 * sin(a * pi / 24)) for a in range(12, -1, -1)],
        "Lamp",
        26,
    )


def galley():
    group("Galley")
    # Worktop and kickboards
    box((-1.262, 0.076, -0.590), (0.672, 0.132, 3.138), "DarkSteel", 0.031, 3)
    box((-1.566, 0.48, -0.590), (0.086, 0.766, 3.188), "DarkSteel", 0.031, 2)
    box((-0.92, 0.855, -0.590), (0.112, 0.033, 3.188), "Bone", 0.012, 2)
    for i in range(7):
        counter_layer(
            -1.645,
            -0.832,
            -2.204,
            1.023,
            0.872 + i * 0.004,
            0.876 + i * 0.004,
            "Leather" if i % 2 == 0 else "Wood",
        )
    counter_layer(-1.647, -0.827, -2.208, 1.028, 0.899, 0.909, "Wood")
    box((-1.591, 0.992, -0.632), (0.098, 0.183, 3.118), "Wood", 0.022, 2)
    # Recessed cross rails close the gaps between the drawer carcasses.
    for i in range(4):
        box((-0.914, 0.486, -1.54 + i * 0.622), (0.039, 0.694, 0.021), "DarkSteel", 0.004)
    for y in [0.338, 0.654]:
        box((-0.914, y, -0.296), (0.039, 0.020, 2.478), "DarkSteel", 0.004)
    # The towel rail is attached to the tall aft pull-out. The sink bay
    # has a fixed splash panel where a top drawer would hit the bowl.
    for iz in range(5):
        z = -1.851 + iz * 0.622
        if iz == 0:
            drawer("GalleyRack", -0.874, 0.486, z, 0.703, 0.605, 1, 0.49)
            continue
        for row, (y, h) in enumerate([(0.234, 0.198), (0.494, 0.303), (0.749, 0.172)]):
            group("Galley")
            if row == 2 and iz == 1:
                cubby(-0.874, y, z, h, 0.605, 1, "Bone", False)
                continue
            drawer(f"GalleyDrawer{iz}{row}", -0.874, y, z, h, 0.605, 1, 0.49)
    group("Galley")
    for z in [-1.918, -0.315, 0.767]:
        box((-0.917, 0.068, z), (0.023, 0.069, 0.179), "Rubber", 0.011)
        box((-0.902, 0.068, z), (0.012, 0.044, 0.145), "Lamp", 0.005)
    # sink, plug and spout
    p = V((-1.168, 0.908, -1.231))
    lathe(
        p,
        [
            (0.269, 0),
            (0.275, 0.003),
            (0.271, 0.009),
            (0.242, 0.012),
            (0.224, 0.004),
            (0.219, -0.107),
            (0.206, -0.128),
            (0.184, -0.137),
            (0.061, -0.143),
            (0, -0.143),
        ],
        "Steel",
        56,
    )
    ring(p + Y * 0.008, 0.229, 0.004, "Steel", Y, 56)
    cyl(p - Y * 0.142, 0.049, 0.005, "DarkSteel", Y, 30)
    for j in range(7):
        a = j * 2 * pi / 7
        cyl(p + V((0.032 * cos(a), -0.138, 0.032 * sin(a))), 0.005, 0.002, "Black", Y, 9, 0)
    p = V((-1.45, 0.909, -1.17))
    lathe(
        p,
        [(0.048, 0), (0.048, 0.016), (0.033, 0.027), (0.032, 0.128), (0.026, 0.143), (0, 0.143)],
        "Steel",
        32,
    )
    pipe(
        [p + Y * 0.14, p + Y * 0.228]
        + [p + V((0.056 * (1 - cos(t)), 0.232 + 0.056 * sin(t), 0)) for t in [i * pi / 16 for i in range(9)]]
        + [p + V((0.209, 0.288, 0))]
        + [
            p + V((0.209 + 0.036 * sin(t), 0.252 + 0.036 * cos(t), 0))
            for t in [i * pi / 16 for i in range(1, 9)]
        ],
        0.016,
        "Steel",
        16,
    )
    cyl(p + V((0.245, 0.241, 0)), 0.021, 0.034, "Steel")
    bar(p + V((0, 0.094, 0)), p + V((0, 0.105, 0.092)), 0.013, "Steel")
    bar(p + V((0, 0.105, 0.092)), p + V((0.061, 0.196, 0.092)), 0.01, "Steel")
    group("GalleyRack")
    # The rail returns to real deck fittings. The towel travels with the pull-out.
    for z in (-2.110, -1.614):
        cyl((-0.852, 0.793, z), 0.025, 0.015, "DarkSteel", X, 32)
        cyl((-0.843, 0.793, z), 0.019, 0.010, "Steel", X, 24)
    path = [V((-0.848, 0.793, -2.110))]
    for side, pivot in [(-1, -2.080), (1, -1.644)]:
        for turn in range(13):
            t = pi / 2 * (turn / 12 if side < 0 else 1 - turn / 12)
            path.append(V((-0.805 + 0.030 * sin(t), 0.793, pivot + side * 0.030 * cos(t))))
    pipe(path + [V((-0.848, 0.793, -1.614))], 0.012, "Steel", 16)
    draped_towel(V((-0.775, 0.793, -1.862)), 0.309, 0.407, 0.015)
    group("Galley")
    # induction cooktop
    box((-1.207, 0.918, 0.175), (0.595, 0.016, 1.109), "Steel", 0.007, 3)
    box((-1.207, 0.928, 0.175), (0.583, 0.01, 1.094), "Black", 0.004, 2)
    for z in [-0.063, 0.429]:
        for radius in [0.131, 0.193]:
            ring((-1.232, 0.933, z), radius, 0.0019, "Trim", Y, 48, 4)
        for i in range(7):
            box(
                (-0.973, 0.935, z + 0.023 * (i - 3)),
                (0.014, 0.002, 0.014),
                "Steel" if i == 0 else "DarkSteel",
                0,
            )


def overhead_storage():
    group("Stowage")

    # Galley and starboard carcasses land on continuous wall cleats.
    for side, z, y, length in [(-1, -0.694, 1.842, 3.006), (1, 0.424, 2.019, 1.201),
                              (1, -1.2825, 2.181, 1.643)]:
        box((side * 1.61, y, z), (0.08, 0.095, length), "Trim", 0.007)
    # Continuous cabinet liners at the deckhead and door reveals.
    box((-1.392, 2.145, -0.694), (0.464, 0.245, 3.002), "Trim", 0.026, 3)
    box((-1.153, 2.145, -0.694), (0.021, 0.205, 2.946), "Bone", 0.009, 2)
    box((-1.309, 2.003, -0.694), (0.337, 0.034, 3.00), "DarkSteel", 0.006)
    box((1.376, 2.240, 0.426), (0.457, 0.172, 1.217), "Trim", 0.013, 2)
    box((1.139, 2.244, 0.426), (0.026, 0.117, 1.181), "Bone", 0.01, 2)
    for x, cy, cz, step, count, h in [
        (-1.162, 1.842, -1.834, 0.76, 4, 0.302),
        (1.17, 2.015, 0.018, 0.408, 3, 0.277),
        (1.17, 2.181, -1.702, 0.839, 2, 0.136),
    ]:
        if x > 0 and h > 0.2:
            box((1.379, 1.871, cz + step), (0.481, 0.01, 1.208), "Trim", 0.004)
        for i in range(count - 1):
            box((x, cy, cz + step * (i + 0.5)), (0.039, h, 0.03), "DarkSteel", 0.003)
    for i in range(4):
        z = -1.834 + i * 0.76
        pantry(f"FoodLocker{i}", -1.124, 1.842, z, 0.302, 0.735, 1)
    for i in range(3):
        z = 0.018 + i * 0.408
        pantry(f"LinenLocker{i}", 1.132, 2.015, z, 0.277, 0.387, -1)
    for i in range(2):
        z = -1.702 + i * 0.839
        pantry(f"ChartLocker{i}", 1.132, 2.181, z, 0.136, 0.817, -1)
    for z in [-1.54, 0.25, 0.74]:
        light(-1.28, 1.65, z, 0.063)
    # Steam extraction over the two active hobs, with a return into the overhead chase.
    duct = V((-1.625, 1.489, 0.182))
    contours([rim(duct + X * x, -Z, -Y, w, h, 0.043, 6)
              for x, w, h in [(-0.025, 1.027, 0.400), (0.028, 1.027, 0.400), (0.055, 1.020, 0.393),
                              (0.084, 1.00, 0.376), (0.094, 0.986, 0.360)]], "Bone")
    vent((-1.522, 1.482, 0.182), 0.893, 0.247, 1)
    for side in (-1, 1):
        for y in (1.368, 1.599):
            screw((-1.531, y, 0.182 + side * 0.466), X, 0.006)


def wet_room():
    group("Head")
    # Three telescoping panels stack inside the fixed thermostat pocket.
    box((-1.128, 1.148, -2.284), (1.044, 2.287, 0.082), "Bone", 0.039, 3)
    box((-0.609, 1.103, -2.611), (0.079, 2.172, 0.582), "Bone", 0.028, 3)
    box((-0.612, 1.105, -4.227), (0.105, 2.166, 0.404), "Bone", 0.029, 3)
    for z in (-4.055, -2.88):
        box((-0.61, 1.054, z), (0.104, 2.086, 0.042), "Trim", 0.012, 2)
    for i in range(3):
        group(f"WetPanel{i}")
        x = -0.689 - i * 0.056
        z = -3.842 + i * 0.377
        # Separate edge extrusions cap the skin. Running the skin through
        # both profiles put two coplanar faces on every full-height seam.
        box((x, 1.091, z), (0.029, 1.962, 0.379), "Bone", 0.003, 2)
        for side in [-1, 1]:
            box((x, 1.091, z + side * 0.194), (0.033, 1.961, 0.011), "DarkSteel", 0.003, 2)
        # Reserve a continuous stile for the pull instead of embedding its
        # backplate in the two raised panes and the ribs on their surface.
        stile = 0.096 if i == 0 else 0
        centre = z + stile / 2
        for side in [-1, 1]:
            face = x + side * 0.014
            box((face, 1.526, centre), (0.005, 0.645, 0.329 - stile), "Trim", 0.002, 2)
            box((face + side * 0.002, 1.526, centre), (0.005, 0.625, 0.31 - stile), "DarkSteel", 0.002, 2)
            box((face + side * 0.004, 1.526, centre), (0.004, 0.606, 0.293 - stile), "Bone", 0.0016, 2)
            for stripe in range(18):
                box((face + side * 0.0065, 1.256 + 0.031 * stripe, centre),
                    (0.002, 0.003, 0.286 - stile), "Ivory", 0)
            for h in [0.224, 1.901]:
                for edge in [-1, 1]:
                    screw((face + side * 0.001, h, z + edge * 0.154), X * side, 0.005)
            box((face, 0.766, centre), (0.003, 0.684, 0.322 - stile), "Trim", 0.001)
            box((face + side * 0.001, 0.766, centre), (0.004, 0.671, 0.311 - stile), "Bone", 0.001)
            for h in [0.316, 0.341, 0.366]:
                box((face + side * 0.002, h, centre), (0.005, 0.007, 0.26 - stile), "DarkSteel", 0.002)
            if i == 0:
                # Flush vertical grip with a padded insert and two keyed end stops.
                p = V((x + side * 0.017, 1.101, z - 0.127))
                box(p, (0.007, 0.382, 0.074), "Steel", 0.003, 2)
                box(p + X * side * 0.003, (0.008, 0.368, 0.061), "Black", 0.003, 2)
                bar(p + X * side * 0.009 - Y * 0.135, p + X * side * 0.009 + Y * 0.135, 0.0055, "Rubber", 12)
                for s in [-1, 1]:
                    box(p + X * side * 0.008 + Y * s * 0.135, (0.012, 0.025, 0.036), "Steel", 0.005, 2)
                    screw(p + Y * s * 0.165 + X * side * 0.008, X * side, 0.0045)
                box((x + side * 0.019, 0.858, z - 0.147), (0.009, 0.011, 0.088), "Orange", 0.004)
    group("Head")
    box((-0.737, 0.095, -3.359), (0.168, 0.027, 1.462), "Steel", 0.009)
    box((-0.737, 2.111, -3.359), (0.168, 0.071, 1.462), "Trim", 0.011)
    box((-0.601, 2.179, -3.349), (0.128, 0.196, 2.18), "Bone", 0.049, 3)
    box((-0.616, 0.044, -3.356), (0.13, 0.052, 2.18), "Steel", 0.015)
    box((-1.116, 0.061, -3.368), (0.919, 0.045, 2.12), "Bone", 0.019, 2)
    cyl((-1.08, 2.279, -3.34), 0.116, 0.04, "Bone", Y, 36, 0.01)
    light(-1.08, 2.24, -3.34, 0.078)
    label((-0.548, 1.528, -2.665), "WET ROOM", Z, Y, 0.039, "DarkSteel")
    box((-0.558, 1.533, -2.665), (0.018, 0.092, 0.319), "Bone", 0.008, 2)
    # The bright witness stripe lines up across the jamb only when fully closed.
    box((-0.576, 0.858, -4.074), (0.05, 0.084, 0.096), "DarkSteel", 0.019, 3)
    box((-0.549, 0.858, -4.066), (0.008, 0.011, 0.062), "Orange", 0.002)
    box((-0.603, 0.858, -4.029), (0.109, 0.036, 0.019), "DarkSteel", 0.007, 2)
    box((-0.603, 0.858, -4.021), (0.108, 0.011, 0.008), "Orange", 0.003)
    for yy in [0.835, 0.881]:
        screw((-0.549, yy, -4.095), X, 0.005)
    for y in [0.174, 2.025]:
        box((-0.607, y, -3.455), (0.074, 0.022, 1.132), "DarkSteel", 0.007)
    for z in [-4.032, -2.9]:
        box((-0.611, 1.10, z), (0.075, 1.861, 0.011), "Rubber", 0.005)
    for yy in [0.346, 1.776]:
        box((-0.543, yy, -4.154), (0.036, 0.111, 0.096), "Steel", 0.014, 3)
        box((-0.525, yy, -4.154), (0.007, 0.059, 0.052), "DarkSteel", 0.003)
        screw((-0.52, yy, -4.154), X, 0.011)
    # Return flanges close the side of the pocket, leaving the grip exposed from both sides.
    box((-0.849, 1.092, -2.653), (0.036, 1.979, 0.622), "Trim", 0.015, 2)
    box((-0.849, 1.092, -2.953), (0.042, 1.983, 0.021), "Rubber", 0.009, 2)
    box((-0.715, 1.093, -2.339), (0.276, 1.969, 0.027), "Trim", 0.012)
    shower()
    shower_tray()
    marine_toilet()


def shower():
    """Twin service lines feed the thermostatic valve and overhead rain head."""
    group("Head")
    mixer = V((-1.553, 1.173, -2.719))

    # Removable ceiling liner, vent grille and stern maintenance panel.
    box((-1.168, 2.296, -3.31), (0.915, 0.036, 1.969), "Bone", 0.017, 3)
    box((-1.16, 1.156, -4.322), (0.914, 2.18, 0.033), "Trim", 0.014, 2)
    box((-1.150, 1.602, -4.296), (0.77, 1.224, 0.029), "Bone", 0.013, 2)
    for side in [-1, 1]:
        for h in [1.027, 2.179]:
            screw((-1.15 + side * 0.346, h, -4.28), Z, 0.008)
    box((-1.148, 1.924, -4.272), (0.40, 0.235, 0.02), "Steel", 0.009, 3)
    box((-1.148, 1.924, -4.261), (0.378, 0.211, 0.009), "Black", 0.004)
    for j in range(10):
        box((-1.148, 1.835 + 0.0195 * j, -4.254), (0.365, 0.010, 0.016), "Trim", 0.003, 2, rx(19))
    # The riser and its drop-ear elbows bolt through a continuous wall liner.
    box((-1.635, 1.130, -3.31), (0.033, 2.145, 1.954), "Bone", 0.014, 3)
    box((-1.613, 1.075, -2.719), (0.029, 1.985, 0.532), "Trim", 0.012, 2)
    box((-1.597, 1.079, -2.719), (0.015, 1.961, 0.51), "Ivory", 0.007)
    for side in [-1, 1]:
        for y in [0.154, 1.975]:
            screw((-1.588, y, -2.719 + side * 0.228), X, 0.0075)
    for offset, colour in [(-0.116, "Orange"), (0.116, "Navy")]:
        z = mixer.z + offset
        p = V((-1.56, 0.083, z))
        cyl(p + Y * 0.006, 0.046, 0.02, "Steel", Y, 28)
        cyl(p + Y * 0.036, 0.033, 0.049, "DarkSteel", Y, 24, 0.005)
        bar(p + Y * 0.036, p + Y * 1.024, 0.014, "Steel", 20)
        for height in [0.078, 0.918, 0.974]:
            cyl(p + Y * height, 0.022, 0.035, "Steel", Y, 8, 0.002)
            cyl(p + Y * (height + 0.019), 0.019, 0.007, colour, Y, 18)
        for height in [0.318, 0.727]:
            q = p + Y * height
            box(q - X * 0.033, (0.064, 0.047, 0.072), "DarkSteel", 0.013, 2)
            cyl(q, 0.021, 0.022, "Trim", Y, 16)
            screw(q - X * 0.007 + Z * 0.029, X, 0.004)

    box(mixer - X * 0.024, (0.095, 0.265, 0.478), "Steel", 0.038, 4)
    box(mixer + X * 0.023, (0.016, 0.253, 0.461), "Rubber", 0.007, 3)
    box(mixer + X * 0.031, (0.008, 0.240, 0.447), "Bone", 0.004, 3)
    for dx in [-1, 1]:
        for dy in [-1, 1]:
            screw(mixer + V((0.036, dy * 0.097, dx * 0.198)), X, 0.006)
    # Detents mirror WetRoom.Tick. Only the temperature selector has a
    # centre position. Keep all legends outside the moving hand grip.
    for offset, name, legend in [(-0.116, "ShowerHeat", "TEMP"), (0.116, "ShowerValve", "FLOW")]:
        c = mixer + Z * offset
        is_temp = name == "ShowerHeat"
        label(c + V((0.036, -0.089, 0)), legend, Z, Y, 0.024, "Black")
        stops = [(-70, "64"), (0, "91"), (70, "102")] if is_temp else [(-70, "OFF"), (70, "ON")]
        if is_temp:
            label(c + V((0.036, -0.089, 0.057)), "°F", Z, Y, 0.019, "Black")
        for angle, word in stops:
            direction = rx(angle) @ Y
            label(c + X * 0.036 + direction * 0.090, word, Z, Y, 0.020, "Black")
            box(c + X * 0.036 + direction * 0.063, (0.003, 0.013, 0.005),
                "Black", 0.0014, 2, rx(angle))
        for side in (-1, 1):
            colour = ("Navy" if side < 0 else "Orange") if is_temp else "Black"
            start = 5 if is_temp else 0
            arc = [c + X * 0.035 + (rx(side * (start + j * (64 - start) / 20)) @ Y) * 0.064
                   for j in range(21)]
            pipe(arc, 0.0022 if is_temp else 0.0013, colour, 8)
        # Static spindle, rotary seal and a knurled sleeve. The tapered
        # paddle gives a clear direction even when the index is in shadow.
        cyl(c + X * 0.039, 0.052, 0.010, "Rubber", X, 48, 0.002)
        cyl(c + X * 0.045, 0.039, 0.009, "Steel", X, 40)
        group(name)
        cyl(c + X * 0.052, 0.042, 0.009, "Black", X, 40)
        cyl(c + X * 0.063, 0.046, 0.021, "Steel", X, 48, 0.003)
        for j in range(32):
            angle = j * pi / 16
            tooth = c + X * 0.063 + (Y * cos(angle) + Z * sin(angle)) * 0.045
            bar(tooth - X * 0.007, tooth + X * 0.007, 0.0018, "DarkSteel", 6)
        cyl(c + X * 0.074, 0.042, 0.007, "Rubber", X, 48, 0.001)
        lathe(c, [(0.041, 0.076), (0.041, 0.079), (0.040, 0.081),
                  (0.037, 0.082), (0, 0.082)], "Trim", 48, X)
        pointer = rx(0 if is_temp else -70)
        paddle = [rim(c + pointer @ (Y * y + X * x), pointer @ Z, X, w, d, 0.003)
                  for y, x, w, d in [(-0.033, 0.084, 0.018, 0.009), (-0.027, 0.087, 0.023, 0.016),
                                     (0.020, 0.088, 0.022, 0.017), (0.036, 0.087, 0.016, 0.016),
                                     (0.042, 0.086, 0.009, 0.012)]]
        contours([row[::-1] for row in paddle], "Rubber")
        box(c + X * 0.096 + (pointer @ Y) * 0.024, (0.003, 0.024, 0.005),
            "Orange", 0.0014, 2, pointer)
        group("Head")

    # Separate upper union, twin saddles and a housed swivel support the arm.
    y0 = 1.290
    x, z = -1.554, -2.719
    cyl((x, y0 + 0.019, z), 0.038, 0.055, "Steel", Y, 12, 0.004)
    cyl((x, y0 + 0.053, z), 0.028, 0.023, "DarkSteel", Y)
    bar((x, y0 + 0.048, z), (x, 1.955, z), 0.0175, "Steel", 22)
    for height in [1.478, 1.858]:
        p = V((x, height, z))
        cyl(p - X * 0.034, 0.046, 0.009, "DarkSteel", X, 32)
        bar(p - X * 0.039, p, 0.019, "Steel", 14)
        cyl(p, 0.027, 0.055, "Steel", Y, 24, 0.005)
        for d in [-1, 1]:
            screw(p - X * 0.028 + Z * 0.034 * d, X, 0.005)
    outlet = V((-1.165, 2.01, -3.076))
    start = V((x, 1.951, z))
    across = V((outlet.x - x, 0, outlet.z - z)).normalized()
    arc = [
        start + across * 0.099 * (1 - cos(a)) + Y * 0.099 * sin(a) for a in [i * pi / 20 for i in range(11)]
    ]
    arc += [
        outlet + Y * 0.04 - across * 0.061,
        outlet + Y * 0.036 - across * 0.028,
        outlet + Y * 0.016 - across * 0.008,
        outlet,
    ]
    pipe(arc, 0.0175, "Steel", 20)
    cyl(start, 0.023, 0.032, "DarkSteel")
    cyl(outlet + Y * 0.009, 0.035, 0.045, "DarkSteel", Y, 24, 0.008)
    lathe(
        outlet,
        [
            (0, 0.01),
            (0.028, 0.01),
            (0.044, 0),
            (0.110, -0.017),
            (0.116, -0.023),
            (0.116, -0.037),
            (0.111, -0.042),
            (0, -0.042),
        ],
        "Steel",
        56,
    )
    ring(outlet - Y * 0.034, 0.115, 0.002, "Rubber", Y, 56)
    cyl(outlet - Y * 0.043, 0.106, 0.006, "Rubber", Y, 48)
    # WetRoom.cs places one independently phased stream beneath each nozzle.
    for r, count in [(0.029, 6), (0.059, 12), (0.090, 18)]:
        for j in range(count):
            a = j * 2 * pi / count
            p = outlet + V((r * cos(a), -0.048, r * sin(a)))
            cyl(p, 0.0043, 0.006, "Trim", Y, 10)
            cyl(p - Y * 0.003, 0.0022, 0.001, "Black", Y, 8, 0)
    screw(outlet - Y * 0.047, -Y, 0.01)


def shower_tray():
    group("Head")
    tray = V((-1.165, 0.0835, -3.076))
    box(tray + Y * 0.002, (0.702, 0.017, 0.907), "Steel", 0.008, 3)
    box(tray + Y * 0.010, (0.664, 0.012, 0.878), "Rubber", 0.005, 2)
    # Soft tread on either side of a removable stainless drain grate.
    for row in range(20):
        z = -0.406 + row * 0.04275
        for s in [-1, 1]:
            box(tray + V((0.193 * s, 0.018, z)), (0.257, 0.009, 0.024), "DarkSteel", 0.004, 2)
    box(tray + Y * 0.017, (0.102, 0.007, 0.821), "Steel", 0.003)
    for j in range(24):
        box(tray + V((0, 0.021, -0.369 + j * 0.032)), (0.076, 0.002, 0.014), "Black", 0.0008)
    for s in [-1, 1]:
        screw(tray + V((0, 0.021, s * 0.393)), Y, 0.006)
    box((-1.594, 0.126, -3.349), (0.068, 0.088, 1.958), "Trim", 0.024, 3)
    bath_linen()


def bath_linen():
    """A continuous folded bath sheet on a bent tube with gasketed wall sockets."""
    origin = V((-1.538, 1.651, -3.407))
    path = []
    for side in (-1, 1):
        mount = origin + side * Z * 0.245
        cyl(mount - X * 0.079, 0.039, 0.006, "Rubber", X, 32)
        lathe(mount, [(0.038, -0.076), (0.038, -0.071), (0.036, -0.069),
                      (0.023, -0.069), (0.020, -0.066), (0.018, -0.054),
                      (0.016, -0.052), (0.012, -0.052)], "Steel", 32, X)
        ring(mount - X * 0.056, 0.0185, 0.0011, "DarkSteel", X, 32)
        for dy in (-0.029, 0.029):
            screw(mount + dy * Y - X * 0.069, X, 0.004)
        elbow = [mount - X * 0.061]
        for step in range(13):
            a = step * pi / 24
            elbow.append(mount - 0.032 * (X * (1 - sin(a)) + side * Z * (1 - cos(a))))
        path.extend(elbow if side < 0 else reversed(elbow))
    pipe(path, 0.012, "Steel", 20)

    # Sample along the warp, over the bar and down to the longer front hem.
    # Offset both surfaces radially through the bend to keep the loft intact.
    fall = [0, 0.025, 0.064, 0.107, 0.162, 0.224, 0.282, 0.335, 0.367]
    back = fall + [0.388, 0.396]
    front = fall + [0.412, 0.447, 0.464, 0.468, 0.478, 0.480, 0.486, 0.497, 0.522, 0.527, 0.534]
    path = [(-1, 0, d) for d in reversed(back)]
    path += [(-cos(i * pi / 16), sin(i * pi / 16), 0) for i in range(1, 16)]
    path += [(1, 0, d) for d in front]
    rows = []
    for j in range(57):
        u = j / 56
        row = []
        for face in (1, -1):
            for sign, rise, d in (path if face == 1 else reversed(path)):
                t = d / 0.534
                curl = 2 * u - 1
                # Broad slack at one corner and a diagonal tension crease
                # beneath the opposite selvage. Gravity straightens the centre.
                pleat = (0.014 * sin(12 * u - 1.2 * t) + 0.006 * sin(23 * u + 2 * t)
                         - 0.017 * math.exp(-((u - 0.29 + 0.12 * t) / 0.067)**2)
                         + 0.018 * curl**6 + 0.0025 * sin(40 * u + 4 * t) * curl**2)
                hem = d >= (0.527 if sign > 0 else 0.388)
                loft = 0.0026 + (0.0011 if hem else 0) + 0.0007 * curl**16
                if 0.464 <= d <= 0.497:
                    loft -= 0.0008
                r = 0.01468 + 0.0007 * curl**16 + face * loft
                x = sign * (r + 0.007 * t) + pleat * (1 - math.exp(-6 * t))
                y = rise * r - d + t * (0.013 * curl + 0.007 * sin(8 * u + 0.8) + 0.017 * curl**8)
                z = 0.194 * curl * (1 - 0.065 * t) + 0.008 * t * sin(4 * u + 2 * t)
                row.append(origin + V((x, y, z)))
        rows.append(row)
    # Follow the hem on both sides, sharing vertices at each colour change.
    bands = {}
    for i, (_, _, d) in enumerate(path):
        if d in (0.464, 0.478, 0.486):
            bands[i] = bands[2 * len(path) - 2 - i] = "Wool"
    contours(rows, "Navy", bands=bands)


def marine_toilet():
    group("Head")
    origin = V((-1.248, 0.0835, -3.894))

    def ceramic(profile, material):
        # Compress the circular section across the shoulders. Correct both
        # position and normal for the elongated seat and bowl.
        start = len(verts)
        lathe(origin, profile, material, 64)
        for i in range(start, len(verts)):
            x, z, y = verts[i]
            verts[i] = (origin.x + (x - origin.x) * 0.853, z, y)
            a, b, c = norms[i]
            norms[i] = tuple(V((a / 0.853, b, c)).normalized())

    # Vacuum unit, wall fixings and seat supports.
    box((-1.248, 0.532, -4.268), (0.493, 0.886, 0.152), "Bone", 0.047, 4)
    box((-1.248, 0.654, -4.199), (0.451, 0.568, 0.029), "Trim", 0.013, 2)
    box((-1.248, 0.653, -4.181), (0.431, 0.547, 0.023), "Ivory", 0.011, 2)
    for side in [-1, 1]:
        for height in [0.424, 0.886]:
            screw((-1.248 + side * 0.191, height, -4.169), Z, 0.007)
    for y in [0.195, 0.302]:
        cyl((-1.248, y, -4.136), 0.065, 0.22, "Steel", Z, 32, 0.011)
        cyl((-1.248, y, -4.136), 0.071, 0.06, "Rubber", Z, 32, 0.009)
    ceramic([(0, 0), (0.175, 0), (0.185, 0.011), (0.185, 0.036), (0.171, 0.047), (0, 0.047)], "Steel")
    ceramic(
        [
            (0, 0.042),
            (0.166, 0.042),
            (0.166, 0.053),
            (0.147, 0.075),
            (0.140, 0.148),
            (0.158, 0.194),
            (0.200, 0.245),
            (0.217, 0.305),
            (0.218, 0.338),
            (0.216, 0.354),
            (0.209, 0.361),
            (0.168, 0.361),
            (0.160, 0.354),
            (0.159, 0.325),
            (0.142, 0.302),
            (0.100, 0.244),
            (0.065, 0.217),
            (0.054, 0.209),
            (0, 0.209),
        ],
        "Ivory",
    )
    ceramic([(0.053, 0.209), (0.060, 0.214), (0.059, 0.223), (0.048, 0.229), (0, 0.229)], "DarkSteel")
    ceramic([(0.056, 0.220), (0.048, 0.225), (0.048, 0.231), (0, 0.231)], "Black")
    ceramic([(0.216, 0.323), (0.220, 0.324), (0.220, 0.332), (0.216, 0.333)], "Trim")
    ceramic([(0.158, 0.342), (0.148, 0.341), (0.148, 0.348), (0.160, 0.351)], "Steel")
    ceramic(
        [
            (0.175, 0.359),
            (0.205, 0.359),
            (0.211, 0.365),
            (0.211, 0.371),
            (0.200, 0.376),
            (0.164, 0.376),
            (0.155, 0.372),
            (0.155, 0.363),
            (0.175, 0.359),
        ],
        "Rubber",
    )
    ceramic(
        [
            (0.166, 0.374),
            (0.202, 0.374),
            (0.211, 0.380),
            (0.213, 0.390),
            (0.209, 0.397),
            (0.199, 0.402),
            (0.154, 0.402),
            (0.147, 0.398),
            (0.143, 0.390),
            (0.144, 0.382),
            (0.152, 0.375),
            (0.166, 0.374),
        ],
        "Bone",
    )
    for side in [-1, 1]:
        for dz in [-0.087, 0.087]:
            p = origin + V((side * 0.153, 0.008, dz))
            cyl(p, 0.021, 0.012, "DarkSteel", Y, 18)
            screw(p + Y * 0.007, Y, 0.009)

    # Hinge axis and bumper stops. ToiletLid travels through 94 degrees.
    axis = V((-1.248, 0.505, -4.120))
    for side in [-1, 1]:
        p = axis + X * 0.094 * side
        box(p - Y * 0.061, (0.054, 0.116, 0.038), "Steel", 0.014, 2)
        cyl(p, 0.019, 0.067, "Steel", X, 20, 0.004)
        screw(p + X * side * 0.034, X * side, 0.011)
    cyl(axis, 0.007, 0.226, "Steel", X, 18)
    group("ToiletLid")
    ceramic(
        [
            (0, 0.407),
            (0.195, 0.407),
            (0.205, 0.410),
            (0.211, 0.416),
            (0.211, 0.427),
            (0.204, 0.434),
            (0.176, 0.439),
            (0.108, 0.442),
            (0, 0.443),
        ],
        "Ivory",
    )
    ceramic([(0.202, 0.412), (0.211, 0.413), (0.212, 0.416), (0.210, 0.420)], "DarkSteel")
    lathe(
        axis,
        [
            (0.010, -0.057),
            (0.015, -0.057),
            (0.016, -0.052),
            (0.016, 0.052),
            (0.015, 0.057),
            (0.010, 0.057),
            (0.010, -0.057),
        ],
        "Rubber",
        32,
        X,
    )
    box(axis + Z * 0.041, (0.076, 0.019, 0.062), "Bone", 0.009, 3)
    box(origin + V((0, 0.423, 0.206)), (0.089, 0.017, 0.032), "Steel", 0.007, 3)
    box(origin + V((0, 0.424, 0.220)), (0.072, 0.009, 0.009), "Rubber", 0.004)
    group("Head")
    # Accessible wall pushbutton. A protected lead connects to the vacuum unit.
    p = V((-1.557, 0.92, -3.885))
    box(p - X * 0.030, (0.077, 0.214, 0.21), "Steel", 0.026, 3)
    box(p + X * 0.008, (0.011, 0.19, 0.19), "DarkSteel", 0.005, 2)
    for s in [-1, 1]:
        for t in [-1, 1]:
            screw(p + V((0.014, s * 0.073, t * 0.073)), X, 0.005)
    label(p + V((0.014, 0.063, 0)), "FLUSH", Z, Y, 0.018)
    lathe(
        p,
        [(0.042, 0.013), (0.055, 0.013), (0.056, 0.018), (0.056, 0.029), (0.042, 0.029), (0.042, 0.013)],
        "Black",
        40,
        X,
    )
    ring(p + X * 0.029, 0.052, 0.006, "Steel", X, 40)
    group("FlushButton")
    cyl(p + X * 0.035, 0.040, 0.024, "Orange", X, 36, 0.006)
    ring(p + X * 0.047, 0.030, 0.0015, "Ivory", X, 32)
    for j in [-1, 0, 1]:
        box(p + V((0.047, j * 0.009, 0)), (0.002, 0.003, 0.03), "Ivory", 0.001)
    group("Head")
    pipe(
        [
            p - Y * 0.108,
            p - Y * 0.244,
            p + V((0, -0.266, -0.014)),
            p + V((0, -0.274, -0.034)),
            p + V((0, -0.274, -0.295)),
            p + V((0.02, -0.274, -0.325)),
            p + V((0.083, -0.274, -0.330)),
        ],
        0.012,
        "DarkSteel",
    )
    cyl(p - Y * 0.119, 0.019, 0.033, "Steel", Y, 12)
    for z in [-3.997, -4.102]:
        box((-1.581, 0.647, z), (0.079, 0.042, 0.018), "Steel", 0.007, 2)
        screw((-1.541, 0.647, z), X, 0.006)


def aft_lockers():
    group("AftLockers")
    for y in [0.534, 1.747]:
        box((1.144, y, -4.274), (0.668, 0.029, 0.075), "DarkSteel", 0.003)
    for x in [0.810, 1.478]:
        box((x, 1.121, -4.274), (0.025, 2.097, 0.075), "DarkSteel", 0.003)
    x = 1.144
    for j, (y, h) in enumerate([(0.297, 0.447), (1.143, 1.194), (1.962, 0.415)]):
        group("AftLockers")
        low = y - h / 2
        box((x, y, -4.466), (0.659, h, 0.019), "DarkSteel", 0.006)
        for side in (-1, 1):
            box((x + 0.321 * side, y, -4.347), (0.021, h, 0.228), "Trim", 0.006)
            box((x, y + side * (h / 2 - 0.012), -4.347), (0.625, 0.024, 0.228), "Trim", 0.006)
        if j == 1:
            for k in (1, 2):
                shelf = low + 0.016 + k * 0.37
                box((x, shelf, -4.344), (0.623, 0.022, 0.218), "Bone", 0.004)
                box((x, shelf, -4.235), (0.619, 0.014, 0.007), "DarkSteel", 0.002)
        door = f"SternLocker2{j}"
        group(door)
        pull_panel(V((x, y, -4.21)), Z, 0.644, h, 0.042, -0.208)
        for sx in [-1, 1]:
            for sy in [-1, 1]:
                screw((x + sx * 0.282, y + sy * (h / 2 - 0.037), -4.189), Z)
        if j == 1:
            for k in range(5):
                box((x, 1.507 + k * 0.024, -4.185), (0.374, 0.012, 0.011), "DarkSteel", 0.004)
            box((x, 1.317, -4.183), (0.294, 0.062, 0.016), "DarkSteel", 0.005)
            label((x, 1.317, -4.174), "EVA", -X, Y, 0.031, "Bone")
        hinges(door, "AftLockers", V((x + 0.322, y, -4.21)), Z, X, Y, h, 0.042)


def engineering():
    """Short machinery bay between the aft pressure wall and the thrust spar."""
    group("Engineering")
    # A continuous sill and a turned lining connect the cabin to the service
    # floor. Outer lip masks the square cut in the pressure wall at Z -4.50.
    frame = V((0,1.035,-4.50))
    profiles = [(.009,1.075,2.13,.137),(.021,1.066,2.12,.133),
                (.024,1.002,2.066,.102),(.019,.968,2.04,.092),
                (.007,.942,2.032,.088),(-.013,.934,2.028,.086),
                (-.074,.934,2.028,.086),(-.093,.947,2.032,.088),
                (-.104,.988,2.046,.103),(-.104,1.059,2.106,.130),
                (-.095,1.074,2.116,.137),(.009,1.075,2.13,.137)]
    contours([rim(frame + Z*z,-X,Y,w,h,r,12) for z,w,h,r in profiles],
             ["Trim","DarkSteel","Steel","Trim","Black","DarkSteel","Black","Trim",
              "DarkSteel","Steel","Trim"],False)
    for s in (-1,1):
        for y in (.24,.84,1.32,1.85):
            screw((s*.514,y,-4.477),Z,.006)
    box((0,2.154,-4.479),(.608,.081,.041),"DarkSteel",.013,3)
    label((0,2.154,-4.457),"ENGINEERING",-X,Y,.044)

    # Continuous pressure liner with two formed shoulders round the spar.
    box((0,-.022,-5.33),(2.568,.058,1.50),"DarkSteel",.015,2)
    box((0,2.068,-5.333),(2.566,.06,1.511),"Bone",.016,2)
    box((0,1.02,-6.062),(2.572,2.106,.064),"Trim",.021,3)
    box((0,2.026,-5.29),(.586,.029,.604),"Trim",.014,3)
    light(0,2.00,-5.29,.13)
    for side in (-1,1):
        for z in (-4.82,-5.786):
            box((side*.31,2.034,z),(.517,.033,.276),"Trim",.015,2)
            box((side*.31,2.017,z),(.492,.018,.248),"Bone",.008,2)
        box((side*1.264,1.018,-5.302),(.048,2.096,1.451),"DarkSteel",.012,2)
        # Slotted deck covers on both sides of the central tread.
        for z in (-4.938,-5.645):
            box((side*.744,.014,z),(.458,.016,.695),"DarkSteel",.007)
            box((side*.744,.022,z),(.391,.012,.651),"Black",.005)
            for j in range(15):
                box((side*.744,.029,z+(j-7)*.042),(.382,.009,.020),"Trim",.003)
            box((side*.532,.025,z),(.015,.007,.502),"Orange",.003)
    for z in (-4.95,-5.665):
        box((0,.014,z),(1.003,.016,.707),"Trim",.006)
        box((0,.021,z),(.959,.013,.679),"Rubber",.005)
        for s in (-1,1):
            for y in (-.292,.292):
                screw((s*.424,.028,z+y),Y,.009)
    # Bridge both deck sections under the inner edge of the portal.
    box((0,.004,-4.546),(.936,.026,.108),"DarkSteel",.004)
    # The contactor's main armoured feeder is retained on a removable
    # duct. It rises into the bottom of the cabinet from the bilge.
    for side in (-1,1):
        box((side*.355,.416,-6.005),(.148,.797,.066),"DarkSteel",.025,3)
        for k in (-1,1):
            x = side*.355+.031*k
            bar((x,.032,-5.958),(x,.841,-5.958),.024,"Rubber",24)
            for y in (.060,.787):
                cyl((x,y,-5.958),.03,.070,"Steel",Y,28)
                ring((x,y,-5.958),.03,.002,"DarkSteel",Y,24)
        for y in (.217,.601):
            box((side*.355,y,-5.961),(.166,.041,.074),"Trim",.009,2)
            for k in (-1,1):
                screw((side*.355+.069*k,y,-5.924),Z,.005)
    # A raised collar ties the control pedestal to the aft pressure liner.
    centre = V((0,1.14,-6.03))
    contours([rim(centre+Z*d,-X,Y,w,h,r,9) for d,w,h,r in [
        (-.004,1.272,.691,.099),(.006,1.285,.705,.104),(.020,1.285,.705,.104),
        (.029,1.251,.673,.088),(.051,1.211,.637,.077),(.069,1.204,.630,.073),
        (.078,1.187,.610,.067),(.079,1.162,.589,.061)]],
        ["DarkSteel","DarkSteel","Trim","Bone","Bone","Bone","Trim"])
    # Service display. Keep the clear area in register with the runtime
    # readout plane at Z -5.924. The hard retainer sits outside that area.
    screen = V((-.158,1.14,-5.951))
    contours([rim(screen+Z*d,-X,Y,w,h,r,8) for d,w,h,r in [
        (-.001,.658,.413,.046),(.011,.656,.411,.045),(.029,.644,.399,.041),
        (.034,.627,.381,.035),(.035,.596,.348,.024),(.031,.581,.330,.018),
        (.025,.578,.327,.016)]],
        ["DarkSteel","Rubber","DarkSteel","DarkSteel","Black","Rubber"])
    box(screen+Z*.025,(.578,.326,.002),"Black",.0008)
    for side in (-1,1):
        for y in (-.174,.174):
            screw(screen+X*(.303*side)+Y*y+Z*.033,Z,.004)
        for y in (-.238,.238):
            screw(centre+X*(side*.538)+Y*y+Z*.079,Z,.009)
    label(screen+Y*.247+Z*.001,"PROPULSION BUS",-X,Y,.028,"Black")

    # Double-break disconnect. The moving knuckle has an actual bore, with
    # cheeks outside the sweep and fixed stops marked on the escutcheon.
    pivot = V((.365,1.14,-5.89))
    box(pivot-Z*.050,(.289,.424,.022),"DarkSteel",.011,3)
    box(pivot-Z*.037,(.256,.282,.006),"Black",.003,2)
    for sign,mark in ((1,"RUN"),(-1,"ISOLATE")):
        label(pivot+Y*(sign*.177)-Z*.038,mark,-X,Y,.029)
        p = pivot + X*(sign*.111)
        contours([rim(p+X*d,Y,-Z,.116,.112,.032,8) for d in (-.012,.012)], "Trim")
        cyl(p+X*(sign*.014),.036,.009,"DarkSteel",X,32)
        screw(p+X*(sign*.019),X*sign,.011)
        for y in (-.191,.191):
            screw(p+Y*y-Z*.039,Z,.005)
    cyl(pivot,.012,.242,"Steel",X,32)
    group("DriveIsolator")
    hinge_origins["DriveIsolator"] = (pivot.x,pivot.z,pivot.y)
    lathe(pivot,[(.013,-.096),(.023,-.096),(.025,-.093),(.025,.093),
                 (.023,.096),(.013,.096),(.013,-.096)],"Steel",40,X)
    for s in (-1,1):
        p = pivot + X*(s*.075)
        contours([rim(p + Z*d,-X,Y,w,h,.006,5) for d,w,h in [
            (.019,.031,.029),(.026,.031,.033),(.044,.023,.031),
            (.120,.022,.029),(.144,.029,.041),(.162,.029,.041),(.169,.027,.023)]],"DarkSteel")
        screw(p+Z*.15+X*(s*.015),X*s,.009)
    lathe(pivot+Z*.15,[(0,-.065),(.021,-.065),(.024,-.060),(.024,.060),
                       (.021,.065),(0,.065)],"Orange",36,X)
    for j in range(-4,5):
        ring(pivot+Z*.15+X*(j*.012),.0238,.0007,"Wool",X,32)
    group("Engineering")

    # Each side has two service couplings. A sheathed supply rises out of
    # the contactor, turns around the corner and feeds each motor. The
    # return pipes terminate in the separate channel under the grating.
    for side in (-1,1):
        n = -side*X
        u = -side*Z
        for j,z in enumerate((-5.645,-4.945)):
            port = V((side*1.24,1.075,z))
            contours([rim(port+n*a,u,Y,w,h,r,7) for a,w,h,r in [
                (-.004,.672,1.94,.112),(.012,.681,1.953,.115),(.046,.681,1.953,.115),
                (.057,.653,1.924,.109),(.059,.621,1.894,.088),(.059,.602,1.874,.079),
                (.067,.595,1.864,.074),(.075,.574,1.842,.068)]],
                ["Black","DarkSteel","Trim","Bone","Rubber","Bone","Bone"])
            for step in (-.216,.216):
                for height in (-.807,-.337,.334,.82):
                    screw(port+n*.075+Z*step+Y*height,n,.008)
            # Eight-bolt annular feedthrough, with a captive heat sink,
            # insulating ceramic and strain relief under the coupling.
            lathe(port,[(0,.073),(.262,.073),(.267,.082),(.267,.100),
                        (.259,.109),(.243,.109),(.238,.115),(.238,.125),
                        (.23,.131),(0,.131)],"DarkSteel",64,n)
            for k in range(8):
                radial=u*cos(k*pi/4)+Y*sin(k*pi/4)
                screw(port+radial*.214+n*.131,n,.012)
            lathe(port,[(0,.128),(.183,.128),(.191,.14),(.191,.164),(.17,.173),
                        (.153,.173),(.149,.168),(.146,.168),(.143,.176),(.135,.18),
                        (.135,.196),(.124,.208),(0,.208)],"Steel",60,n)
            ring(port+n*.16,.188,.008,"Orange",n,64)
            cyl(port+n*.207,.117,.016,"Black",n,48)
            for k in range(-4,5):
                length=2*math.sqrt(.102**2-(k*.021)**2)
                box(port+n*.217+Y*(k*.021),(.015,.011,length),"DarkSteel",.004,2)
            title = ("PORT" if side<0 else "STBD") + ("   INNER" if j==0 else "   OUTER")
            box(port+n*.08-Y*.326,(.018,.066,.309),"DarkSteel",.008,2)
            label(port+n*.09-Y*.326,title,u,Y,.028)
            # A quarter-turn tube bend keeps the cable boots normal to the
            # casting. Exit the pressure cell through the deck gland below.
            for sign in (-1,1):
                p=port+Z*(sign*.154)
                q=V((side*1.028,.021,p.z))
                hose=[p+n*.06-Y*.45,p+n*.11-Y*.45]
                for k in range(13):
                    a=k*pi/24
                    hose.append(p+n*(.116+.096*sin(a))-Y*(.546-.096*cos(a)))
                pipe(hose+[q],.034,"Rubber",20)
                for point,axis in [(p+n*.076-Y*.45,n),(q,Y)]:
                    lathe(point,[(0,-.012),(.069,-.012),(.069,.01),(.065,.014),(.052,.014),
                                 (.046,.028),(.046,.069),(.039,.073),(0,.073)],"Steel",28,axis)
                    ring(point+axis*.046,.046,.003,"Navy",axis)
            start=V((side*(.336+.138*j),1.427,-5.994))
            height=1.795-.151*j
            lateral=1.006
            points=[start]
            radius=.067
            for k in range(13):
                a=k*pi/24
                points.append(V((start.x+side*radius*(1-cos(a)),height-radius*(1-sin(a)),start.z)))
            for k in range(13):
                a=k*pi/24
                points.append(V((side*(lateral-radius*(1-sin(a))),height,start.z+radius*(1-cos(a)))))
            for k in range(13):
                a=k*pi/24
                points.append(V((side*(lateral+radius*(1-cos(a))),height,z-radius*(1-sin(a)))))
            end=V((side*1.165,height,z))
            pipe(points+[end],.029,"Orange",24)
            for p,axis in [(start+Y*.044,Y),(end,n)]:
                lathe(p,[(0,-.013),(.053,-.013),(.053,.007),(.05,.011),(.041,.011),
                         (.041,.044),(.035,.053),(.035,.062),(0,.062)],"DarkSteel",36,axis)
                ring(p+axis*.034,.041,.003,"Steel",axis)
            # Retain both long runs clear of head and shoulder space.
            hangers=[(V((side*.728,height,-5.994)),X,-Z)]
            if j:
                hangers.append((V((side*lateral,height,-5.365)),Z,-n))
            for p,axis,wall in hangers:
                lathe(p,[(.029,-.021),(.035,-.021),(.038,-.017),
                         (.038,.017),(.035,.021),(.029,.021),(.029,-.021)],"DarkSteel",32,axis)
                ring(p,.038,.003,"Steel",axis,24)
                reach=.16 if axis==Z else .036
                if axis==Z:
                    bar(p+wall*.032,p+wall*reach,.022,"Trim",24)
                screw(p-wall*.041,-wall,.006)
            # Boot enters a separate terminal on the liner above each motor.
            box((side*1.18,height,z),(.044,.156,.204),"Trim",.021,3)
            for k in (-1,1):
                screw((side*1.158,height,z+k*.082),n,.007)


def bridge_carrier(pivot):
    # The sightline runs just above the lip. One continuous casting bridges
    # the cabinets, with rolled shoulders and a padded brow over the glass.
    section = [
        (1.218, 1.378), (1.117, 1.344), (1.022, 1.314), (0.980, 1.285),
        (0.954, 1.253), (0.943, 1.234), (0.943, 1.218), (0.940, 1.206),
        (0.934, 1.199), (0.923, 1.194), (0.914, 1.194), (0.902, 1.198),
        (0.895, 1.209), (0.840, 1.353), (0.807, 1.481), (0.781, 1.555),
        (0.759, 1.597), (0.735, 1.619), (0.718, 1.625), (0.704, 1.627),
        (0.704, 1.707), (0.721, 1.751), (0.920, 1.751), (1.047, 1.720),
        (1.082, 1.688), (1.134, 1.609), (1.178, 1.519), (1.209, 1.442),
        (1.218, 1.403),
    ]
    lip = [
        (1.239, 1.433), (1.239, 1.328), (1.238, 1.315), (1.237, 1.310),
        (1.235, 1.306), (1.232, 1.306), (1.230, 1.310), (1.229, 1.322),
        (1.229, 1.365), (1.213, 1.389), (1.195, 1.421), (1.184, 1.478),
        (1.183, 1.505), (1.186, 1.505), (1.207, 1.492), (1.229, 1.464),
    ]

    def point(angle, height, radius):
        weight = min(1, max(0, (abs(angle) - 25) / 23))
        c = weight**2 * (3 - 2 * weight)
        # Turn the end of each brow down into the two side cabinets. Keep
        # the housing clear of the locker above as its door swings inward.
        end = min(1, max(0, (abs(angle) - 44) / 9))
        fall = 1 - 0.97 * (1 - cos(end * pi / 2))
        h = 0.735 + (height - 0.735) * (1 - c * 0.43) * fall
        p = pivot + ry(angle) @ V((0, h, radius))
        p.z += c * (radius - 1.27) * 0.57
        return p

    angles = list(range(-53, 54))
    for profile, mat in [(section, "DarkSteel"), (lip, "Rubber")]:
        contours([[point(a, h, r) for h, r in profile] for a in angles], mat)
    for height, radius, size, material in [
        (1.233, 1.306, 0.0015, "Leather"), (0.913, 1.194, 0.002, "Steel")
    ]:
        pipe([point(a, height, radius) for a in range(-52, 53)], size, material, 8)

    # Flush, removable demister grilles, carried just outside the MFD bays.
    for side in [-1, 1]:
        angle = side * 29
        turn = ry(angle) @ rz(-side * 11) @ rx(18)
        u, v, n = turn @ X, turn @ Y, turn @ -Z
        pos = point(angle, 1.104, 1.340)
        contours([rim(pos + n * z, -u, v, w, h, r)
                  for z, w, h, r in [
                      (0.009, 0.111, 0.111, 0.019), (0.018, 0.111, 0.111, 0.019),
                      (0.020, 0.118, 0.118, 0.022), (0.019, 0.132, 0.132, 0.028),
                      (0.014, 0.140, 0.140, 0.030), (-0.038, 0.140, 0.140, 0.030),
                  ]], ["Black", "Steel", "DarkSteel", "DarkSteel", "Rubber"])
        for i in range(-3, 4):
            p = pos + v * (0.014 * i) + n * 0.014
            width = 0.112 - max(0, abs(i) - 2) * 0.002
            box(p, (width, 0.003, 0.009), "DarkSteel", 0.001, 2, turn @ rx(-24))
        for dx, dy in itertools.product((-1, 1), repeat=2):
            screw(pos + n * 0.020 + u * 0.052 * dx + v * 0.056 * dy, n, 0.0032)


def flight_display(pivot, column):
    """The three front faces and switch rails share the Avionics mount axes."""
    turn = ry(column * 16.5)
    u = turn @ X
    face = turn @ rx(18)
    n, v = face @ -Z, face @ Y
    pos = pivot + turn @ V((0, 1.114, 1.307))

    # Form the glass, inner seal, bevelled retainer and return lip from a
    # single profile. The lit surface sits 1.2 mm above the glass floor.
    def casting(p, up, normal, profile):
        contours([rim(p + normal * d, -u, up, w, h, r, 6) for d, w, h, r, _ in profile],
                 [material for *_, material in profile[1:]])

    casting(pos, v, n, [
        (-0.0012, 0.327, 0.200, 0.005, "Black"),
        (-0.0012, 0.332, 0.205, 0.007, "Black"),
        (0.0002, 0.334, 0.207, 0.008, "Rubber"),
        (0.0017, 0.335, 0.208, 0.008, "Rubber"),
        (0.0026, 0.337, 0.210, 0.009, "Steel"),
        (0.0030, 0.340, 0.213, 0.011, "DarkSteel"),
        (0.0030, 0.355, 0.229, 0.016, "DarkSteel"),
        (0.0024, 0.358, 0.232, 0.017, "DarkSteel"),
        (0.0000, 0.361, 0.235, 0.018, "DarkSteel"),
        (-0.005, 0.361, 0.235, 0.018, "Rubber"),
        (-0.007, 0.363, 0.237, 0.019, "Black"),
        (-0.057, 0.363, 0.237, 0.019, "Rubber"),
    ])
    for sx in (-1, 1):
        for sy in (-1, 1):
            screw(pos + n * 0.003 + u * sx * 0.172 + v * sy * 0.108, n, 0.0038)

    # A shared silicone boot carries six concave, individually edged caps.
    rail = turn @ rx(40)
    n, v = rail @ -Z, rail @ Y
    base = pivot + turn @ V((0, 0.976, 1.242))
    casting(base, v, n, [
        (-0.010, 0.249, 0.030, 0.006, "Black"),
        (-0.010, 0.257, 0.036, 0.009, "Black"),
        (-0.008, 0.262, 0.039, 0.011, "Rubber"),
        (-0.005, 0.264, 0.041, 0.012, "Rubber"),
        (-0.004, 0.267, 0.044, 0.013, "Rubber"),
        (-0.004, 0.292, 0.051, 0.015, "DarkSteel"),
        (-0.006, 0.299, 0.056, 0.016, "DarkSteel"),
        (-0.009, 0.301, 0.058, 0.017, "DarkSteel"),
        (-0.057, 0.301, 0.058, 0.017, "Rubber"),
    ])
    for side in (-1, 1):
        screw(base + u * side * 0.139 + n * -0.004, n, 0.004)
    for key in range(6):
        centre = base + u * (key - 2.5) * (0.064 * 0.66)
        casting(centre, v, n, [
            (-0.0016, 0.031, 0.021, 0.0015, "DarkSteel"),
            (-0.0016, 0.035, 0.024, 0.0025, "DarkSteel"),
            (-0.0009, 0.037, 0.026, 0.0035, "DarkSteel"),
            (-0.0011, 0.038, 0.027, 0.0040, "DarkSteel"),
            (-0.0025, 0.039, 0.028, 0.0045, "DarkSteel"),
            (-0.0090, 0.040, 0.029, 0.0050, "Black"),
            (-0.0110, 0.040, 0.029, 0.0050, "Black"),
        ])


def bridge_lining():
    # The two open bays share a shallow acoustic lining. Grab rails span
    # the structural studs, above a separate non-slip walking surface.
    for side in (-1,1):
        n = -side*X
        u = -side*Z
        p = V((side*1.65,1.171,2.642))
        contours([rim(p+n*d,u,Y,w,h,r,9) for d,w,h,r in [
            (-.003,1.610,1.991,.129),(.014,1.614,1.989,.13),
            (.032,1.585,1.960,.126),(.042,1.548,1.936,.12),
            (.044,1.518,1.901,.11),(.044,1.504,1.887,.105),
            (.04,1.476,1.853,.1)]],
            ["Trim","Bone","Bone","Bone","DarkSteel","Trim"])
        for j in range(3):
            centre=p+Z*((j-1)*.483)
            contours([rim(centre+n*d,u,Y,w,h,r,7) for d,w,h,r in [
                (.039,.473,1.826,.081),(.052,.473,1.826,.081),
                (.069,.453,1.779,.069),(.074,.425,1.743,.061)]],
                ["DarkSteel","Bone","Bone"])
            for y in (-.846,.846):
                screw(centre+n*.074+Y*y,n,.008)
        for j in (-1,1):
            mount=V((side*1.576,1.031,2.389+j*.306))
            lathe(mount,[(0,-.005),(.069,-.005),(.069,.01),(.057,.016),(.036,.02),
                         (.034,.036),(.029,.043),(0,.043)],"DarkSteel",40,n)
            for k in (-1,1):
                screw(mount+Y*(k*.051)+n*.017,n,.006)
        line=V((side*1.576,1.031,2.389))
        path=[line-Z*.306+n*.037]
        for end in (-1,1):
            for k in range(13):
                t=(k if end<0 else 12-k)*pi/24
                path.append(line+Z*(end*(.241+.065*cos(t)))+n*(.058+.065*sin(t)))
        pipe(path+[line+Z*.306+n*.037],.019,"Steel",24)
        lathe(line+n*.123,[(.018,-.213),(.021,-.213),(.023,-.21),
                           (.023,.21),(.021,.213),(.018,.213)],"Wool",28,Z)
        for z in (1.944,2.537):
            tread=V((side*.957,.015,z))
            box(tread,(.731,.006,.578),"DarkSteel",.003)
            box(tread+Y*.004,(.715,.006,.562),"Rubber",.003)
            for x in (-.314,.314):
                for dz in (-.233,.233):
                    screw(tread+V((x,.007,dz)),Y,.008)


def instruments():
    group("FlightDeck")
    pivot = V((0, 0, 2.05))
    # An insulated lower bulkhead closes the void below the carrier.
    box((0, 0.398, 3.714), (1.806, 0.765, 0.343), "DarkSteel", 0.053, 4)
    bridge_carrier(pivot)
    for column in (-1, 0, 1):
        flight_display(pivot, column)
    bridge_lining()
    # A pressed knee at each end carries the brow, leaving both sides
    # of the chair open all the way to the instruments.
    for side in (-1,1):
        normal = X * -side
        contours([rim(V((side*cx,y,z)),X,Z,w,d,r,8)
                  for y,cx,z,w,d,r in [
                      (.012,1.160,3.261,.709,.783,.087),(.026,1.160,3.261,.709,.783,.087),
                      (.044,1.160,3.261,.690,.766,.083),(.079,1.160,3.261,.636,.713,.078),
                      (.118,1.160,3.261,.612,.693,.077),(.535,1.156,3.235,.619,.719,.083),
                      (.604,1.140,3.219,.655,.763,.097),(.664,1.125,3.216,.694,.847,.112),
                      (.712,1.103,3.215,.756,.896,.103),(.738,1.103,3.215,.759,.900,.103)]],
                 ["DarkSteel","Trim","Bone","Bone","Bone","Bone","Bone","Bone","DarkSteel"])
        # The kick rail houses a pair of downward-facing tread lights.
        p = V((1.539*side,0,2.321))
        contours([rim(p + Y*y, X,Z,w,d,r,6) for y,w,d,r in [
            (.012,.293,1.057,.048),(.032,.303,1.079,.05),(.146,.303,1.079,.05),
            (.173,.271,1.069,.046),(.206,.182,1.016,.037),(.213,.157,.983,.034)]],
            ["DarkSteel","DarkSteel","Trim","Bone","Bone"])
        for z in (2.12,2.60):
            pos = V((side*1.388,.089,z))
            contours([rim(pos + normal*a, side*Z,Y,w,h,.016,6)
                      for a,w,h in [(-.002,.217,.076),(.004,.211,.073),(.011,.198,.060),
                                    (.011,.178,.042),(.007,.168,.033)]],
                     ["Trim","Black","DarkSteel","DarkSteel"])
            box(pos + normal*.007,(.003,.029,.165),"Lamp",.0013)
            for d in (-.118,.118):
                screw(pos + Z*d,normal,.005)
    # The footrest flares out under the pilot's boots, with the rear
    # corners tucked inside the armrests to leave both aisles clear.
    contours([rim(V((0,.121,z)), -X,Y,w,h,r,7) for z,w,h,r in [
        (2.638,.689,.127,.032),(2.640,.728,.15,.037),(2.652,.752,.17,.04),
        (2.668,.768,.174,.042),(2.683,.802,.174,.042),(2.71,.925,.174,.042),
        (2.775,1.184,.174,.042),(2.81,1.244,.174,.042),(2.848,1.251,.174,.042),
        (3.694,1.251,.174,.042),(3.70,1.238,.164,.04)]],"DarkSteel")
    for j in range(8):
        box((0, 0.217, 2.71 + j * 0.059), (0.877, 0.02, 0.019), "Black", 0.008, 2)


def keepsake():
    """A little ceramic EVA pilot on a sprung base. BobbleHelmet pivots at the neck."""
    base = V((0.349, 1.256, 3.397))
    neck = base + Y * 0.062

    def dome(point, r, h, m):
        profile = [(r * cos(i * pi / 16), h * sin(i * pi / 16)) for i in range(-7, 8)]
        start = len(verts)
        lathe(point, [(0, -h), *profile, (0, h)], m, 28)
        # Analytic normals avoid horizontal seams on the painted globes.
        for i in range(start, len(verts)):
            x, z, y = verts[i]
            delta = V((x, y, z)) - point
            normal = V((delta.x / (r * r), delta.z / (r * r), delta.y / (h * h))).normalized()
            norms[i] = tuple(normal)

    def turn_to_pilot():
        turn = ry(10)
        for i, (x, z, y) in enumerate(verts):
            point = base + turn @ (V((x, y, z)) - base)
            n = turn @ V((norms[i][0], norms[i][2], norms[i][1]))
            verts[i] = (point.x, point.z, point.y)
            norms[i] = (n.x, n.z, n.y)

    group("BobbleSuit")
    cyl(base - Y * 0.007, 0.031, 0.020, "Rubber", Y, 32)
    cyl(base + Y * 0.003, 0.030, 0.004, "Steel", Y, 32)
    cyl(base + Y * 0.005, 0.026, 0.003, "Leather", Y, 32)
    # Ribbed boots, backpack and belt.
    for s in [-1, 1]:
        boot = base + X * s * 0.010 + Y * 0.012 - Z * 0.004
        box(boot, (0.017, 0.014, 0.026), "Ivory", 0.005, 3)
        box(boot - Y * 0.004, (0.018, 0.005, 0.027), "DarkSteel", 0.002)
        cyl(boot + Y * 0.01 + Z * 0.004, 0.008, 0.013, "Bone")
        ring(boot + Y * 0.008 + Z * 0.004, 0.0075, 0.0015, "Orange", Y, 16)
    box(base + Y * 0.039 + Z * 0.013, (0.031, 0.035, 0.016), "Steel", 0.005, 2)
    box(base + Y * 0.037, (0.038, 0.035, 0.026), "Ivory", 0.012, 4)
    box(base + Y * 0.03, (0.0385, 0.006, 0.027), "DarkSteel", 0.003, 2)
    box(base + Y * 0.040 - Z * 0.014, (0.023, 0.015, 0.006), "Navy", 0.002, 2)
    for i, m in enumerate(["Orange", "Steel", "Ivory"]):
        cyl(base + Y * 0.04 - Z * 0.017 + X * (i - 1) * 0.006, 0.0018, 0.002, m, Z, 10)
    for s in [-1, 1]:
        shoulder = base + X * 0.017 * s + Y * 0.045
        elbow = base + X * 0.026 * s + Y * 0.033
        wrist = base + X * 0.026 * s + Y * 0.026 - Z * 0.008
        if s == -1:
            elbow = base - X * 0.032 + Y * 0.041 - Z * 0.003
            wrist = base - X * 0.039 + Y * 0.053 - Z * 0.006
        dome(shoulder, 0.008, 0.008, "Ivory")
        bar(shoulder, elbow, 0.007, "Ivory")
        bar(shoulder.lerp(elbow, 0.35), shoulder.lerp(elbow, 0.56), 0.0073, "Orange")
        dome(elbow, 0.007, 0.007, "Bone")
        bar(elbow, wrist, 0.006, "Ivory")
        bar(elbow.lerp(wrist, 0.69), wrist, 0.0062, "DarkSteel")
        hand = wrist + (wrist - elbow).normalized() * 0.004
        dome(hand, 0.0055, 0.0065, "Ivory")
        dome(hand + X * 0.004 - Z * 0.003, 0.0026, 0.0036, "Ivory")
    ring(base + Y * 0.054, 0.011, 0.0025, "Steel", Y, 22)
    pipe(
        [base + V((0.005 * cos(0.4 * i), 0.055 + i * 0.00019, 0.005 * sin(0.4 * i))) for i in range(42)],
        0.0011,
        "DarkSteel",
        6,
    )
    turn_to_pilot()
    group("BobbleHelmet")
    helmet = neck + Y * 0.024
    cyl(neck + Y * 0.002, 0.013, 0.005, "Rubber")
    dome(helmet, 0.028, 0.024, "Ivory")
    # Dark, amber-edged visor with two enamel highlights and side receivers.
    ring(helmet - Z * 0.019, 0.019, 0.002, "Orange", Z, 32)
    dome(helmet - Z * 0.011, 0.023, 0.020, "DarkSteel")
    dome(helmet - Z * 0.013, 0.022, 0.0188, "Coffee")
    dome(helmet + V((-0.009, 0.008, -0.031)), 0.0021, 0.003, "Bone")
    dome(helmet + V((-0.004, 0.010, -0.031)), 0.0011, 0.0011, "Ivory")
    for side in [-1, 1]:
        p = helmet + X * 0.027 * side
        cyl(p, 0.010, 0.005, "Steel", X, 20)
        cyl(p + X * 0.003 * side, 0.007, 0.002, "Ivory", X, 20)
        cyl(p + X * 0.004 * side, 0.004, 0.001, "Orange", X, 20)
    turn_to_pilot()


def pilot_seat():
    group("PilotSeat")
    # Circular shock-isolating pedestal on the centre deck plate.
    origin = V((0, 0, 2.246))
    lathe(origin, [(0, 0.024), (0.311, 0.024), (0.315, 0.028), (0.315, 0.047), (0.311, 0.051),
                   (0.253, 0.051), (0.244, 0.055), (0.234, 0.062), (0.222, 0.080), (0.220, 0.094),
                   (0.216, 0.098), (0, 0.098)], "DarkSteel", 64)
    for i in range(10):
        a = i * pi / 5
        screw(origin + V((0.28 * cos(a), 0.051, 0.28 * sin(a))), Y, 0.013)
    folds = [(0.169, 0.098)]
    for i in range(5):
        folds.extend([(0.186, 0.103 + i * 0.027), (0.196, 0.107 + i * 0.027),
                      (0.196, 0.113 + i * 0.027), (0.169, 0.125 + i * 0.027)])
    lathe(origin, folds, "Rubber", 48)
    lathe(origin, [(0, 0.233), (0.196, 0.233), (0.198, 0.236), (0.198, 0.247), (0.192, 0.251),
                   (0.145, 0.251), (0.145, 0.294), (0.169, 0.301), (0.172, 0.316), (0, 0.316)], "Steel", 48)
    contours([rim(origin + y * Y, X, Z, w, d, r, 8)
              for y, w, d, r in [(0.308, 0.411, 0.421, 0.125), (0.324, 0.496, 0.495, 0.128),
                                 (0.353, 0.579, 0.608, 0.111), (0.393, 0.642, 0.662, 0.092),
                                 (0.412, 0.654, 0.675, 0.089), (0.423, 0.643, 0.662, 0.085)]],
             ["DarkSteel", "DarkSteel", "DarkSteel", "Trim", "Black"])
    # Curved single-piece seat pan with rolled wings under the hips. Keep the
    # pilot's knees clear above the forward edge where the liner rolls down.
    cushion = []
    for z, w, top in [(2.047, 0.201, 0.466), (2.070, 0.264, 0.500), (2.102, 0.297, 0.521),
                      (2.177, 0.306, 0.523), (2.359, 0.303, 0.523), (2.48, 0.296, 0.522),
                      (2.51, 0.288, 0.512), (2.544, 0.263, 0.49), (2.561, 0.221, 0.455)]:
        row = []
        for j in range(33):
            u = j / 16 - 1
            raised = math.exp(-((abs(u) - 0.866) / 0.122) ** 2)
            row.append(V((u * w, top + raised * 0.03 - 0.006 * abs(u)**6, z)))
        for side in (1, -1):
            edge = [(w + 0.01, 0.445), (w - 0.001, 0.426), (w - 0.018, 0.422)]
            row.extend([V((side * x, y, z)) for x, y in (edge if side > 0 else reversed(edge))])
        cushion.append(row)
    contours(cushion, "Navy")
    for j in [4, 28]:
        pipe([row[j] for row in cushion], 0.002, "Black", 8)

    # The two load ribs, shoulder supports and head restraint are part of the
    # same moulding. A recessed channel follows the spine between them.
    stations = [
        (0.385, 0.180, 1.983, 0.059), (0.397, 0.247, 1.949, 0.082),
        (0.438, 0.289, 1.924, 0.126), (0.492, 0.303, 1.911, 0.146),
        (0.574, 0.301, 1.902, 0.157), (0.663, 0.280, 1.893, 0.150),
        (0.752, 0.258, 1.882, 0.133), (0.814, 0.254, 1.876, 0.134),
        (0.877, 0.267, 1.869, 0.141), (0.957, 0.297, 1.86, 0.154),
        (1.014, 0.309, 1.851, 0.153), (1.057, 0.303, 1.846, 0.151),
        (1.111, 0.267, 1.841, 0.144), (1.168, 0.199, 1.838, 0.140),
        (1.209, 0.180, 1.834, 0.129), (1.254, 0.193, 1.831, 0.136),
        (1.313, 0.207, 1.827, 0.139), (1.378, 0.203, 1.825, 0.137),
        (1.412, 0.185, 1.828, 0.126), (1.436, 0.149, 1.846, 0.093),
        (1.445, 0.088, 1.869, 0.049), (1.448, 0.038, 1.888, 0.014)]
    profile = [(0, 0.18), (0.22, 0.18), (0.36, 0.148), (0.417, 0.116),
               (0.48, 0.051), (0.52, 0.018), (0.585, 0), (0.646, 0.013),
               (0.704, 0.054), (0.808, 0.153), (0.91, 0.337), (0.957, 0.510),
               (0.985, 0.704), (1, 0.867), (0.985, 1.007), (0.947, 1.08),
               (0.878, 1.084), (0.815, 0.995), (0.742, 0.851), (0.652, 0.761),
               (0.510, 0.735), (0.25, 0.751), (0, 0.771)]
    shell = []
    for y, width, back, depth in stations:
        path = [V((x * width, y, back + depth * z)) for x, z in profile]
        shell.append(path + [V((-p.x, p.y, p.z)) for p in path[-2:0:-1]])
    contours(shell, "DarkSteel")
    for side in (-1, 1):
        # The seam is inserted in the crest, out of contact with the suit.
        pipe([row[side * 6] for row in shell[2:-2]], 0.0035, "Trim", 10)
        for row in (4, 10, 16):
            screw(shell[row][side * 6], -Z, 0.008)
    for subset in (stations[3:14], stations[14:-2]):
        padding = []
        for i, (y, width, back, depth) in enumerate(subset):
            # Join each pad to its seat before turning the edges over the support wings.
            outer = min(i, len(subset) - 1 - i)
            shape = [0.54, 0.90, 1][min(outer, 2)]
            w = width * 0.763 * shape
            z = back + depth * 0.68
            d = min(0.097, 2.209 - y * 0.12 - z) * shape
            padding.append(rim(V((0, y, z + d / 2)), X, Z, 2 * w, d, 0.43 * d))
        contours(padding, "Navy")

    for side in [-1, 1]:
        # A swept aluminium cantilever rises directly from each recline bearing.
        pivot = V((side * 0.287, 0.466, 2.042))
        shaft = X * side
        lathe(pivot, [(0, 0), (0.069, 0), (0.081, 0.014), (0.081, 0.065), (0.078, 0.070),
                      (0.061, 0.070), (0.056, 0.066), (0.055, 0.064), (0, 0.064)], "Steel", 48, shaft)
        cyl(pivot + shaft * 0.066, 0.055, 0.004, "Black", shaft, 40)
        lathe(pivot, [(0, 0.068), (0.042, 0.068), (0.039, 0.070), (0.027, 0.073),
                      (0, 0.074)], "DarkSteel", 36, shaft)
        for i in range(6):
            a = i * pi / 3
            screw(pivot + shaft * 0.070 + (Y * sin(a) + Z * cos(a)) * 0.069, shaft, 0.0055)
        contours([rim(V((side * 0.333, y, z)), X, Z, w, d, 0.016)
                  for y, z, w, d in [(0.471, 2.042, 0.053, 0.114), (0.546, 2.048, 0.055, 0.12),
                                     (0.595, 2.079, 0.047, 0.113), (0.627, 2.111, 0.043, 0.134),
                                     (0.644, 2.161, 0.048, 0.218), (0.658, 2.209, 0.070, 0.348),
                                     (0.68, 2.252, 0.097, 0.435), (0.698, 2.259, 0.106, 0.449)]], "DarkSteel")
        contours([rim(V((side * 0.333, y, 2.259)), X, Z, w, d, 0.45 * w)
                  for y, w, d in [(0.698, 0.106, 0.449), (0.703, 0.108, 0.452), (0.718, 0.108, 0.454),
                                  (0.734, 0.108, 0.442), (0.743, 0.085, 0.420), (0.746, 0.049, 0.391)]],
                 ["Black", "Rubber", "Navy", "Navy", "Navy"])


def export(path):
    mats = create_materials()
    for name, (verts, norms, faces, idx, mnames, uvs) in scene.items():
        mesh = bpy.data.meshes.new(name)
        origin = hinge_origins.get(name)
        if origin:
            verts = [(x - origin[0], z - origin[1], y - origin[2]) for x, z, y in verts]
        mesh.from_pydata(verts, [], faces)
        for key in mnames:
            mesh.materials.append(mats[key])
        mesh.polygons.foreach_set("material_index", idx)
        uv = mesh.uv_layers.new(name="UVMap")
        uv.data.foreach_set("uv", [c for loop in mesh.loops for c in uvs[loop.vertex_index]])
        mesh.polygons.foreach_set("use_smooth", [True] * len(faces))
        mesh.normals_split_custom_set_from_vertices(norms)
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        if origin:
            obj.location = origin
        bpy.context.collection.objects.link(obj)
        print(name, len(verts), "verts", sum(len(f) - 2 for f in faces), "tris", len(mnames), "materials")

    result = bpy.ops.export_scene.fbx(
        filepath=str(path),
        object_types={"MESH"},
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        bake_anim=False,
        add_leaf_bones=False,
        mesh_smooth_type="OFF",
        use_mesh_modifiers=False,
    )
    if "FINISHED" not in result:
        raise RuntimeError(f"Failed to export cabin to {path}")


def main():
    parser = argparse.ArgumentParser(description="Build the Heliopause cabin mesh")
    parser.add_argument("output", type=Path, help="Destination .fbx file")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else [])
    path = args.output.resolve()
    if path.suffix.lower() != ".fbx" or not path.parent.is_dir():
        parser.error("Expected an .fbx path in an existing directory")
    if not bpy.app.background:
        raise RuntimeError("Run this generator in background mode with blender -b")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    deck()
    chart_table()
    loose_items()
    berth()
    reading_bulb()
    galley()
    overhead_storage()
    wet_room()
    aft_lockers()
    engineering()
    instruments()
    pilot_seat()
    keepsake()

    export(path)


if __name__ == "__main__":
    main()
