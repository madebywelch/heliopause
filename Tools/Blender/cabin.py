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
    "Phosphor": "A5F5AE",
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


def cubby(x, y, z, h, w, sign=1, mat="Bone", handle=True):
    box((x, y, z), (0.029, h, w), mat, 0.011, 2)
    if handle:
        x += 0.016 * sign
        box((x, y, z), (0.01, 0.083, 0.052), "DarkSteel", 0.005)
        box((x + 0.005 * sign, y, z), (0.005, 0.068, 0.043), "Black", 0.002)
        box((x + 0.009 * sign, y + 0.012, z), (0.014, 0.035, 0.036), "Steel", 0.004)
        screw((x + 0.017 * sign, y + 0.013, z), X * sign, 0.008)
    for s1 in [-1, 1]:
        for s2 in [-1, 1]:
            screw(
                (
                    x + (0.015 if not handle else -0.001) * sign,
                    y + (h / 2 - 0.024) * s1,
                    z + (w / 2 - 0.026) * s2,
                ),
                X * sign,
                0.005,
            )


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


def scale_marks(p, r, axis, u, v, count):
    """Engraved graticule. Avionics places the live readout and pointer inside it."""
    ring(p, r, 0.0015, "Phosphor", axis, count, 5)
    for i in range(count):
        a = 2 * pi * i / count
        direction = u * cos(a) + v * sin(a)
        inner = 0.87 if i % 5 == 0 else 0.94
        bar(p + direction * r * 0.99, p + direction * r * inner, 0.0012, "Phosphor", 5)


# Separate named parts retain the common hull origin. Joinery.cs moves the
# panels and payloads as rigid groups, using their finished bounding boxes.
def recess(x, y, z, h, w, depth, sign, frame="Bone"):
    """Open-front carcass behind a 29 mm door. The rear wall is recessed."""
    inner = x - sign * (depth / 2 + 0.016)
    box((x - sign * (depth + 0.016), y, z), (0.013, h, w), "DarkSteel", 0.004)
    for s in (-1, 1):
        box((inner, y + s * (h / 2 - 0.008), z), (depth, 0.016, w), frame, 0.005)
        box((inner, y, z + s * (w / 2 - 0.008)), (depth, h - 0.032, 0.016), frame, 0.005)


def drawer(name, x, y, z, h, w, sign, depth, kind):
    recess(x, y, z, h, w, depth + 0.017, sign)
    group(name)
    cubby(x, y, z, h, w, sign)
    floor = y - h * 0.5 + 0.037
    cx = x - sign * (depth * 0.5 + 0.016)
    box((cx, floor - 0.007, z), (depth, 0.014, w - 0.054), "Trim", 0.005)
    lip = min(0.129, h * 0.51)
    for side in (-1, 1):
        box(
            (cx, floor + lip * 0.5, z + (w * 0.5 - 0.034) * side), (depth, 0.014 + lip, 0.012), "Steel", 0.004
        )
    box((x - sign * (depth + 0.009), floor + lip * 0.5, z), (0.014, lip, w - 0.06), "Steel", 0.004)
    if kind == 0:
        # Dry goods tins with nested lids
        radius = min(0.059, (w - 0.10) / 8, (depth - 0.035) / 6)
        for i in range(3):
            for j in range(4):
                position = V(
                    (x - sign * (0.032 + radius * (1 + 2.1 * i)), floor, z + (j - 1.5) * radius * 2.13)
                )
                height = min(h * 0.54, 0.143)
                cyl(
                    position + Y * height * 0.5,
                    radius,
                    height,
                    ["Navy", "Wool", "Ivory", "DarkSteel"][j],
                    Y,
                    14,
                )
                cyl(position + Y * (height + 0.003), radius, 0.006, "Steel", Y, 14)
                bar(
                    position + Y * (height + 0.008) - X * 0.011,
                    position + Y * (height + 0.008) + X * 0.011,
                    0.003,
                    "DarkSteel",
                    6,
                )
    elif kind == 1:
        # A first aid case with a white cross, and a second strapped pouch.
        for side, color in [(-1, "Orange"), (1, "Navy")]:
            pos = V((cx, floor, z + side * w * 0.207))
            box(pos + Y * 0.049, (depth * 0.72, 0.098, w * 0.32), color, 0.033, 2)
            if side < 0:
                for dx, dz in [(0.089, 0.025), (0.025, 0.089)]:
                    box(pos + Y * 0.099, (dx, 0.002, dz), "Ivory", 0)
            else:
                for delta in [-0.086, 0.086]:
                    box(pos + V((delta, 0.05, 0)), (0.021, 0.104, w * 0.33), "Black", 0.006)
    elif kind == 2:
        # Galley cutlery dividers, utensils and serving bowls.
        for i in range(3):
            sz = z - 0.195 + i * 0.067
            box((cx, floor + 0.025, sz - 0.031), (depth - 0.02, 0.05, 0.01), "Wood", 0.003)
            for j in range(3):
                p = V((cx + 0.069, floor + 0.011 + j * 0.009, sz))
                bar(p - X * 0.123, p + X * 0.114, 0.006, "Steel", 8)
                cyl(p - X * 0.118, 0.025, 0.004, "Steel", Y, 14)
        for i in range(3):
            pos = V((cx, floor + 0.017 * i, z + 0.103))
            lathe(
                pos,
                [(0, 0), (0.061, 0), (0.103, 0.046), (0.097, 0.048), (0.059, 0.007), (0, 0.007)],
                "Ivory",
                24,
            )
    elif kind == 3:
        # Field batteries
        for i in range(4):
            p = V((cx, floor, z + (i - 1.5) * (w - 0.08) * 0.237))
            box(p + Y * 0.050, (depth * 0.686, 0.10, w * 0.176), "DarkSteel", 0.022, 2)
            box(p + Y * 0.102, (depth * 0.612, 0.009, w * 0.132), "Orange" if i == 0 else "Trim", 0.003)
            for s in [-1, 1]:
                cyl(p + V((s * depth * 0.211, 0.111, 0)), 0.016, 0.013, "Steel", Y, 12)
    else:
        for i in range(3):
            p = V((cx, floor + 0.04 + 0.067 * i, z))
            box(p, (depth * 0.847, 0.08, w * 0.694), ["Navy", "Ivory", "Wool"][i], 0.037, 3)
            for side in [-1, 1]:
                box(p + Z * side * w * 0.225, (depth * 0.852, 0.082, 0.021), "Trim", 0.007)


def pantry(name, x, y, z, h, w, sign, kind):
    recess(x, y, z, h, w, 0.435, sign)
    base = y - h * 0.5 + 0.018
    if h > 0.255 and sign > 0:
        for j in range(4):
            p = V((x - sign * 0.156, base, z + (j - 1.5) * 0.162))
            radius = 0.061
            height = 0.177 + 0.012 * ((j + kind) % 3)
            cyl(
                p + Y * height * 0.5,
                radius,
                height,
                ["Navy", "Leather", "Ivory", "DarkSteel"][(j + kind) % 4],
                Y,
                20,
                0.006,
            )
            cyl(p + Y * height, radius * 0.89, 0.016, "Steel", Y, 18)
            cyl(p + Y * (height * 0.54), radius + 0.002, 0.047, "Trim", Y, 20)
            label(
                p + Y * (height * 0.54) + X * 0.065,
                ["OATS", "TEA", "SOUP", "SALT"][(j + kind) % 4],
                Z,
                Y,
                0.016,
                "Black",
            )
    else:
        for j in range(3):
            pos = V((x - sign * 0.207, base + h * 0.273, z + (j - 1) * w * 0.291))
            box(pos, (0.31, h * 0.534, w * 0.25), ["Wool", "Navy", "Trim"][(j + kind) % 3], 0.022, 2)
            box(pos - X * sign * 0.009, (0.32, h * 0.541, 0.022), "Rubber", 0.007)
    bar(
        (x - sign * 0.063, base + 0.046, z - w * 0.46),
        (x - sign * 0.063, base + 0.046, z + w * 0.46),
        0.008,
        "Steel",
    )
    group(name)
    cubby(x, y, z, h, w, sign)
    group("Stowage")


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
        box((0, 2.258, z), (2.78, 0.094, 0.13), "Bone", 0.04, 3)
        for sx in [-1, 1]:
            box((sx * 1.279, 2.103, z), (0.17, 0.56, 0.13), "Bone", 0.047, 2, rz(sx * 44))
            box((sx * 1.50, 1.12, z), (0.14, 1.86, 0.13), "Bone", 0.04, 2)
            for yy in [0.23, 1.67]:
                screw((sx * 1.43, yy, z), -X * sx, 0.009)


def chart_table():
    group("WindowDesk")
    # tabletop
    for i, mat in enumerate(["Leather", "Wood", "Leather", "Wood", "Leather", "Wood"]):
        rounded_top((1.236, 0.733 + i * 0.006, -1.225), 0.768, 1.198, 0.006, 0.069, mat)
    rounded_top((1.236, 0.763, -1.225), 0.775, 1.205, 0.014, 0.071, "Wood")
    for x in [0.897, 1.528]:
        for z in [-1.781, -0.679]:
            screw((x, 0.77, z), Y, 0.012)
    for z in [-1.774, -0.675]:
        box((1.58, 0.551, z), (0.057, 0.389, 0.073), "Trim", 0.02)
        bar((1.577, 0.414, z), (0.963, 0.729, z), 0.025, "DarkSteel")
        bar((1.578, 0.414, z), (1.32, 0.545, z), 0.029, "Steel")
        for x, y in [(1.578, 0.414), (0.963, 0.729)]:
            cyl((x, y, z), 0.038, 0.084, "Steel", Z)
    box((1.603, 0.389, -1.224), (0.09, 0.674, 1.217), "Trim", 0.026, 2)
    for z in [-1.739, -0.699]:
        box((1.51, 0.747, z), (0.187, 0.038, 0.047), "DarkSteel", 0.016, 2)
        cyl((1.481, 0.712, z), 0.024, 0.066, "Steel", Z)
        screw((1.481, 0.712, z - 0.034), -Z, 0.007)
    cubby(1.547, 0.389, -1.216, 0.572, 1.13, -1, "Bone", False)
    cyl((1.1, 0.771, -0.88), 0.098, 0.006, "Steel", Y, 52)
    cyl((1.1, 0.775, -0.88), 0.083, 0.006, "Black", Y, 52)
    ring((1.1, 0.778, -0.88), 0.084, 0.003, "Steel")
    # writing stool
    cyl((0.651, 0.044, -1.229), 0.155, 0.043, "DarkSteel")
    cyl((0.651, 0.227, -1.229), 0.044, 0.34, "Steel")
    cyl((0.651, 0.32, -1.229), 0.062, 0.178, "Rubber")
    box((0.651, 0.411, -1.229), (0.38, 0.06, 0.421), "DarkSteel", 0.024, 3)
    box((0.651, 0.484, -1.229), (0.404, 0.091, 0.448), "Navy", 0.042, 4)


def loose_items():
    group("Stow")
    rng = random.Random(141)
    cup = (1.1, 0.778, -0.88)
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
    ring((1.1, 0.889, -0.88), 0.058, 0.0038, "Black", Y, 52, 8)
    cyl((1.1, 0.882, -0.88), 0.054, 0.004, "Coffee", Y, 48)
    pipe(
        [
            V((1.10, 0.834 + 0.037 * cos(t * pi / 28), -0.88))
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
            (1.1 + 0.048 * cos(a), 0.884, -0.88 + 0.048 * sin(a)),
            rng.uniform(0.0006, 0.0021),
            0.0006,
            "Wood",
            Y,
            7,
            0,
        )
    # notebook and pencil
    p = V((1.17, 0.771, -1.433))
    rot = ry(-12)
    for height, dy, mat in [(0.002, 0.004, "Leather"), (0.014, 0.02, "Ivory"), (0.026, 0.004, "Leather")]:
        box(p + V((0, height, 0)), (0.293, dy, 0.218), mat, 0.002, 2, rot)
    for i in range(4):
        box(p + V((0, 0.006 + i * 0.004, 0)), (0.294, 0.0006, 0.22), "Trim", 0, 1, rot)
    box(p + rot @ V((0, 0.014, 0.108)), (0.293, 0.029, 0.013), "Leather", 0.006, 2, rot)
    box(p + rot @ V((0, 0.015, -0.073)), (0.299, 0.032, 0.005), "DarkSteel", 0.002, 1, rot)
    dir = V((0.93, 0, -0.34)).normalized()
    p = V((1.076, 0.777, -1.092))
    bar(p - dir * 0.073, p + dir * 0.073, 0.006, "Navy", 6)
    bar(p + dir * 0.066, p + dir * 0.078, 0.0063, "Steel")
    bar(p + dir * 0.078, p + dir * 0.086, 0.006, "Orange")
    lathe(p, [(0.001, -0.095), (0.006, -0.073)], "Wood", 8, dir)
    bar(p - dir * 0.098, p - dir * 0.094, 0.001, "Black")
    label(
        p=V((1.17, 0.801, -1.433)) + rot @ V((0, 0, 0.031)),
        word="FIELD NOTES",
        u=rot @ (-Z),
        v=rot @ X,
        size=0.014,
        mat="Wood",
    )


def berth():
    group("Berth")
    box((1.177, 0.439, 0.54), (0.933, 0.033, 2.204), "Bone", 0.014, 3)
    box((1.18, 0.076, 0.54), (0.887, 0.074, 2.159), "DarkSteel", 0.026)
    for i in range(3):
        group("Berth")
        drawer(f"BunkDrawer{i}", 0.707, 0.272, -0.163 + i * 0.704, 0.297, 0.691, -1, 0.561, [4, 1, 3][i])
    group("Berth")
    for z in [-0.315, 1.42]:
        box((0.724, 0.079, z), (0.028, 0.058, 0.139), "Black", 0.013)
        box((0.708, 0.079, z), (0.017, 0.035, 0.111), "Lamp", 0.007)
    for i in range(2):
        box((1.159, 0.514 + i * 0.124, 0.54), (0.925, 0.132, 2.141), "Navy", 0.064, 4)
        box((0.697, 0.51 + i * 0.125, 0.54), (0.008, 0.007, 2.003), "Black", 0.003)
    box((1.158, 0.642, 1.324), (0.73, 0.154, 0.461), "Ivory", 0.074, 5)
    for i in range(3):
        r = ry(3.4 * i - 7)
        p = V((1.163 - i * 0.008, 0.743 + i * 0.072, 0.781))
        box(p, (0.683, 0.092, 0.505), "Wool", 0.043, 4, r)
        for a in [-0.202, -0.173, 0.169, 0.198]:
            outline = []
            for jy, jz in [(1, 1), (-1, 1), (-1, -1), (1, -1)]:
                base = 0 if jy == 1 and jz == 1 else pi * 0.5 if jz > 0 else pi if jy < 0 else 1.5 * pi
                for t in range(7):
                    b = base + t * pi / 12
                    outline.append(p + r @ V((a, jy * 0.003 + 0.044 * cos(b), jz * 0.2095 + 0.044 * sin(b))))
            for j, pt in enumerate(outline):
                prev = outline[j - 1]
                o = len(verts)
                vec = r @ X
                normal = (pt - prev).cross(vec).normalized()
                for q in [prev - vec * 0.008, pt - vec * 0.008, pt + vec * 0.008, prev + vec * 0.008]:
                    vert(q, normal, (q.y + q.z, q.x))
                face("Ivory", o, o + 1, o + 2, o + 3)
    # weather wall
    box((1.594, 1.307, 0.607), (0.105, 1.081, 0.294), "Trim", 0.032, 3)
    vent((1.534, 1.626, 0.607), 0.229, 0.129, -1)
    box((1.537, 1.378, 0.607), (0.044, 0.268, 0.264), "Rubber", 0.018, 3)
    box((1.513, 1.378, 0.607), (0.009, 0.247, 0.236), "Black", 0.003)
    group("ScaleMarks")
    scale_marks(V((1.506, 1.378, 0.607)), 0.104, -X, Z, Y, 40)
    group("Berth")
    for yy in [0.915, 1.028, 1.141]:
        cubby(1.525, yy, 0.607, 0.109, 0.241, -1, "DarkSteel", False)
    box((1.595, 1.784, 0.865), (0.111, 0.146, 0.168), "DarkSteel", 0.027, 3)
    bar((1.595, 1.78, 0.844), (1.331, 1.78, 0.844), 0.025, "Steel")
    cyl((1.311, 1.759, 0.84), 0.041, 0.085, "DarkSteel")
    lathe(
        (1.311, 1.584, 0.84),
        [
            (0.126, 0),
            (0.121, 0.062),
            (0.102, 0.099),
            (0.054, 0.135),
            (0.035, 0.139),
            (0.031, 0.132),
            (0.055, 0.126),
            (0.095, 0.092),
            (0.116, 0.059),
            (0.12, 0.001),
            (0.126, 0),
        ],
        "DarkSteel",
        44,
    )
    ring((1.311, 1.584, 0.84), 0.122, 0.004, "Steel")


def reading_bulb():
    group("ReadingBulb")
    cyl((1.311, 1.586, 0.84), 0.119, 0.007, "Lamp", Y, 36)
    lathe(
        (1.311, 1.588, 0.84),
        [(0.041 * cos(a * pi / 24), -0.027 * sin(a * pi / 24)) for a in range(12, -1, -1)],
        "Lamp",
        26,
    )


def galley():
    group("Galley")
    # Worktop and kickboards
    box((-1.262, 0.076, -0.279), (0.672, 0.132, 3.76), "DarkSteel", 0.031, 3)
    box((-1.566, 0.48, -0.279), (0.086, 0.766, 3.81), "DarkSteel", 0.031, 2)
    box((-0.92, 0.855, -0.279), (0.112, 0.033, 3.81), "Bone", 0.012, 2)
    for i in range(7):
        counter_layer(
            -1.645,
            -0.832,
            -2.204,
            1.645,
            0.872 + i * 0.004,
            0.876 + i * 0.004,
            "Leather" if i % 2 == 0 else "Wood",
        )
    counter_layer(-1.647, -0.827, -2.208, 1.65, 0.899, 0.909, "Wood")
    box((-1.591, 0.992, -0.321), (0.098, 0.183, 3.74), "Wood", 0.022, 2)
    # The towel rail is attached to the tall aft pull-out. The sink bay
    # has a fixed splash panel where a top drawer would hit the bowl.
    for iz in range(6):
        z = -1.851 + iz * 0.622
        if iz == 0:
            drawer("GalleyRack", -0.874, 0.486, z, 0.703, 0.605, 1, 0.49, 0)
            continue
        for row, (y, h) in enumerate([(0.234, 0.198), (0.494, 0.303), (0.749, 0.172)]):
            group("Galley")
            if row == 2 and iz == 1:
                cubby(-0.874, y, z, h, 0.605, 1, "Bone", False)
                continue
            drawer(f"GalleyDrawer{iz}{row}", -0.874, y, z, h, 0.605, 1, 0.49, (iz + row) % 4)
    group("Galley")
    for z in [-1.918, -0.315, 1.389]:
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
    # towel rail and rippled textile panel
    pipe(
        [
            (-0.867, 0.812, -2.11),
            (-0.787, 0.812, -2.11),
            (-0.775, 0.812, -2.09),
            (-0.775, 0.812, -1.634),
            (-0.787, 0.812, -1.614),
            (-0.867, 0.812, -1.614),
        ],
        0.012,
        "Steel",
        12,
    )
    for i in range(29):
        z = -2.023 + i * 0.0102
        k = -0.758 + 0.011 * sin(i * 0.72) + 0.003 * sin(i * 1.9)
        h = 0.439 + sin(i * 0.61) * 0.004
        box((k, 0.824 - h * 0.5, z), (0.016, h, 0.014), "Ivory", 0.006)
        for y in [0.452, 0.48]:
            box((k + 0.003, y, z), (0.016, 0.013, 0.014), "Wool", 0.005)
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

    # brushed flasks
    def bottle(p, r, h, m="DarkSteel"):
        lathe(
            p,
            [
                (0, 0),
                (r - 0.004, 0.002),
                (r, 0.012),
                (r, h * 0.76),
                (r * 0.96, h * 0.814),
                (r * 0.762, h * 0.871),
                (r * 0.76, h * 0.881),
                (0, h * 0.881),
            ],
            m,
            30,
        )
        cyl(V(p) + Y * (h * 0.95), r * 0.785, h * 0.143, "Steel", Y, 28, 0.006)
        cyl(V(p) + Y * (h * 0.886), r * 0.76, 0.012, "Rubber", Y, 28, 0.001)
        cyl(V(p) + Y * 0.04, r + 0.001, 0.012, "Trim", Y, 28, 0.001)

    bottle((-1.372, 0.91, 0.916), 0.073, 0.354, "Steel")
    bottle((-1.447, 0.91, 1.244), 0.109, 0.431, "DarkSteel")
    cyl((-1.447, 1.201, 1.244), 0.111, 0.028, "Wool", Y, 32)
    # spice rack
    for y in [1.194, 1.327]:
        pipe(
            [
                (-1.645, y, -1.846),
                (-1.487, y, -1.846),
                (-1.473, y, -1.821),
                (-1.473, y, -0.854),
                (-1.487, y, -0.832),
                (-1.645, y, -0.832),
            ],
            0.011,
            "Steel",
        )
    box((-1.563, 1.193, -1.342), (0.161, 0.018, 1.008), "DarkSteel", 0.008, 2)
    for i in range(6):
        z = -1.745 + i * 0.157
        cyl(
            (-1.565, 1.289, z),
            0.064,
            0.168,
            ["Leather", "DarkSteel", "Trim", "Ivory", "DarkSteel", "Leather"][i],
            Y,
            24,
            0.005,
        )
        cyl((-1.565, 1.371, z), 0.056, 0.017, "Rubber", Y, 24)
        cyl((-1.565, 1.401, z), 0.066, 0.051, "Steel", Y, 24, 0.004)
        box((-1.501, 1.281, z), (0.005, 0.052, 0.058), "Ivory", 0.002)
        for j in range(3):
            box((-1.497, 1.287 - 0.009 * j, z), (0.002, 0.003, 0.034 if j < 2 else 0.02), "Rubber", 0)


def overhead_storage():
    group("Stowage")

    def bag(p, w, h, m):
        x, y, z = p
        box((x, y, z), (0.427, h, w), m, 0.073, 4)
        for i in [-1, 1]:
            t = z + i * w * 0.291
            box((x, y, t), (0.432, h + 0.01, 0.042), "Black", 0.016, 2)
            box((x, y, t), (0.437, h + 0.012, 0.016), "DarkSteel", 0.007, 1)
            xx = x + 0.221 * (-1 if x > 0 else 1)
            box((xx, y, t), (0.012, 0.053, 0.059), "Steel", 0.005, 2)
            box((xx + (-0.006 if x > 0 else 0.006), y, t), (0.006, 0.032, 0.045), "Black", 0.002)
        f = 0.213 * (-1 if x > 0 else 1)
        box((x + f, y - 0.008, z), (0.009, 0.011, w * 0.777), "Black", 0.003)
        box((x + f, y + 0.027, z + 0.036), (0.017, 0.041, 0.087), "Trim", 0.007, 1)
        for j in range(3):
            box((x + f * 1.04, y + 0.038 - 0.01 * j, z + 0.036), (0.003, 0.004, 0.068), "Black", 0)

    for i in range(5):
        z = -1.834 + i * 0.76
        pantry(f"FoodLocker{i}", -1.124, 1.842, z, 0.302, 0.735, 1, i)
        bag((-1.382, 2.143, z), 0.738, 0.217, ["Navy", "DarkSteel", "Wool", "Navy", "DarkSteel"][i])
    for i in range(3):
        z = 0.64 + i * 0.408
        pantry(f"LinenLocker{i}", 1.132, 2.015, z, 0.277, 0.387, -1, i)
    for i in range(3):
        z = -1.702 + i * 0.839
        pantry(f"ChartLocker{i}", 1.132, 2.181, z, 0.136, 0.817, -1, i)
    for z in [-1.54, 0.25, 1.10]:
        light(-1.28, 1.65, z, 0.063)
    # battery pack / provisions
    for z in [-0.322, 0.566, 1.263]:
        box((-1.623, 1.347, z), (0.034, 0.378, 0.426), "Bone", 0.016)
        box((-1.59, 1.334, z), (0.075, 0.268, 0.322), "Rubber", 0.034, 3)
        for k in range(9):
            zz = z - 0.152 + k * 0.038
            pipe(
                [(-1.607, 1.562, zz), (-1.539, 1.397, zz), (-1.538, 1.218, zz), (-1.6, 1.152, zz)],
                0.003,
                "Steel",
                5,
            )
        for y in [1.206, 1.275, 1.344, 1.413]:
            bar((-1.534, y, z - 0.17), (-1.534, y, z + 0.17), 0.003, "Steel", 5)


def wet_room():
    group("Head")
    # Three telescoping panels stack inside the fixed thermostat pocket.
    box((-1.128, 1.148, -2.284), (1.044, 2.287, 0.082), "Bone", 0.039, 3)
    box((-0.609, 1.103, -2.611), (0.079, 2.172, 0.582), "Bone", 0.028, 3)
    box((-0.612, 1.103, -4.227), (0.105, 2.17, 0.404), "Bone", 0.029, 3)
    for z in (-4.055, -2.88):
        box((-0.61, 1.054, z), (0.104, 2.086, 0.042), "Trim", 0.012, 2)
    for i in range(3):
        group(f"WetPanel{i}")
        x = -0.689 - i * 0.056
        z = -3.842 + i * 0.377
        box((x, 1.091, z), (0.029, 1.962, 0.399), "Bone", 0.013, 2)
        for side in [-1, 1]:
            box((x, 1.091, z + side * 0.194), (0.033, 1.961, 0.011), "DarkSteel", 0.004)
        for side in [-1, 1]:
            # Soft seal, brushed aluminium trim and an opaque ribbed privacy pane.
            face = x + side * 0.014
            box((face, 1.526, z), (0.005, 0.645, 0.329), "Trim", 0.002, 2)
            box((face + side * 0.002, 1.526, z), (0.005, 0.625, 0.31), "DarkSteel", 0.002, 2)
            box((face + side * 0.004, 1.526, z), (0.004, 0.606, 0.293), "Bone", 0.0016, 2)
            for stripe in range(18):
                box((face + side * 0.006, 1.256 + 0.031 * stripe, z), (0.001, 0.002, 0.286), "Ivory", 0)
            for h in [0.224, 1.901]:
                for edge in [-1, 1]:
                    screw((face + side * 0.001, h, z + edge * 0.154), X * side, 0.005)
            box((face, 0.766, z), (0.003, 0.684, 0.322), "Trim", 0.001)
            box((face + side * 0.001, 0.766, z), (0.004, 0.671, 0.311), "Bone", 0.001)
            for h in [0.316, 0.341, 0.366]:
                box((face + side * 0.002, h, z), (0.005, 0.007, 0.26), "DarkSteel", 0.002)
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
    box(mixer + X * 0.031, (0.008, 0.240, 0.447), "DarkSteel", 0.004, 3)
    for dx in [-1, 1]:
        for dy in [-1, 1]:
            screw(mixer + V((0.036, dy * 0.097, dx * 0.198)), X, 0.006)
    for offset, name, legend in [(-0.116, "ShowerHeat", "TEMP"), (0.116, "ShowerValve", "FLOW")]:
        c = mixer + Z * offset
        label(c + V((0.036, -0.086, 0)), legend, Z, Y, 0.018)
        cyl(c + X * 0.036, 0.079, 0.008, "Rubber", X, 48)
        ring(c + X * 0.041, 0.076, 0.002, "Steel", X)
        for j in range(-10, 11):
            angle = radians(j * 7)
            direction = Y * cos(angle) + Z * sin(angle)
            mark = c + X * 0.042
            colour = "Ivory" if j % 5 == 0 else "Trim"
            bar(
                mark + direction * (0.058 if j % 5 == 0 else 0.064),
                mark + direction * 0.072,
                0.0014,
                colour,
                7,
            )
        is_temp = name == "ShowerHeat"
        for j, word in [(-1, "C" if is_temp else "OFF"), (1, "H" if is_temp else "ON")]:
            colour = "Orange" if j > 0 else "Ivory"
            label(c + V((0.036, 0.027, j * 0.088)), word, Z, Y, 0.014, colour)
        if is_temp:
            for side, paint in [(-1, "Navy"), (1, "Orange")]:
                pipe(
                    [
                        c + X * 0.044 + (Y * cos(a) + Z * sin(a)) * 0.075
                        for a in [radians((k * 3 + 33) * side) for k in range(13)]
                    ],
                    0.0025,
                    paint,
                    6,
                )
        # The axial spindle stays fixed as the rubber and machined shell turn.
        cyl(c + X * 0.043, 0.038, 0.0105, "Steel", X, 32)
        group(name)
        cyl(c + X * 0.053, 0.042, 0.009, "Black", X, 36)
        cyl(c + X * 0.064, 0.046, 0.021, "Steel", X, 40, 0.004)
        for j in range(32):
            angle = j * pi / 16
            tooth = c + X * 0.066 + (Y * cos(angle) + Z * sin(angle)) * 0.045
            bar(tooth - X * 0.007, tooth + X * 0.008, 0.0018, "DarkSteel", 6)
        cyl(c + X * 0.076, 0.040, 0.008, "Rubber", X, 40)
        ring(c + X * 0.080, 0.031, 0.0015, "Trim", X, 32)
        cyl(c + X * 0.081, 0.028, 0.005, "DarkSteel", X, 32)
        pointer = 0 if is_temp else -70
        box(c + X * 0.085, (0.009, 0.076, 0.016), "Steel", 0.004, 2, rx(pointer))
        box(c + X * 0.089 + (rx(pointer) @ Y) * 0.033, (0.006, 0.011, 0.011), "Orange", 0.002, 2, rx(pointer))
        screw(c + X * 0.091, X, 0.006)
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
    # A captive towel on the fixed rail before the toilet.
    for z in [-3.648, -3.159]:
        p = V((-1.545, 1.651, z))
        cyl(p - X * 0.07, 0.037, 0.015, "DarkSteel", X, 24)
        bar(p - X * 0.071, p, 0.014, "Steel")
        cyl(p, 0.024, 0.042, "Steel", Y, 20, 0.004)
        screw(p + X * 0.024, X, 0.008)
    bar((-1.545, 1.651, -3.159), (-1.545, 1.651, -3.648), 0.014, "Steel")
    for i in range(20):
        x = -1.505 + 0.009 * sin(i * 0.79)
        p = V((x, 1.384, -3.59 + i * 0.019))
        box(p, (0.032, 0.554, 0.026), "Ivory", 0.011, 2)
        box(p + V((0.012, -0.226, 0)), (0.017, 0.016, 0.025), "Wool", 0.006)
        pipe(
            [
                p + V((0, 0.255, 0)),
                p + V((-0.021, 0.296, 0)),
                p + V((-0.058, 0.296, 0)),
                p + V((-0.076, 0.27, 0)),
                p + V((-0.077, 0.034, 0)),
            ],
            0.013,
            "Ivory",
            8,
        )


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
    for i in range(3):
        x = -0.192 + i * 0.668
        for j, (y, h) in enumerate([(0.297, 0.447), (1.143, 1.194), (1.962, 0.415)]):
            group("AftLockers")
            low = y - h / 2
            box((x, y, -4.466), (0.659, h, 0.019), "DarkSteel", 0.006)
            for side in (-1, 1):
                box((x + 0.321 * side, y, -4.347), (0.021, h, 0.228), "Trim", 0.006)
                box((x, y + side * (h / 2 - 0.012), -4.347), (0.625, 0.024, 0.228), "Trim", 0.006)
            for k in range(3 if j == 1 else 1):
                shelf = low + 0.027 + k * 0.37
                if k:
                    box((x, shelf - 0.011, -4.344), (0.623, 0.022, 0.218), "Bone", 0.004)
                color = ["Orange", "Navy", "Leather"][(i + j + k) % 3]
                if (i + j + k) % 3 == 0:
                    for m in range(4):
                        p = V((x + (m - 1.5) * 0.144, shelf, -4.34))
                        lathe(
                            p,
                            [
                                (0, 0),
                                (0.063, 0),
                                (0.065, 0.02),
                                (0.065, 0.237),
                                (0.048, 0.26),
                                (0.021, 0.273),
                                (0.021, 0.282),
                                (0, 0.282),
                            ],
                            "Steel",
                            18,
                        )
                        cyl(p + Y * 0.287, 0.029, 0.027, "Orange", Y, 12)
                        cyl(p + Y * 0.154, 0.067, 0.076, "Navy", Y, 20)
                        label(p + V((0, 0.154, 0.069)), "O2", -X, Y, 0.028, "Ivory")
                elif (i + j + k) % 3 == 1:
                    box((x, shelf + 0.14, -4.342), (0.536, 0.28, 0.179), color, 0.027, 3)
                    for s in (-1, 1):
                        box((x + s * 0.156, shelf + 0.142, -4.342), (0.037, 0.285, 0.187), "Rubber", 0.009)
                        box((x + s * 0.156, shelf + 0.154, -4.246), (0.059, 0.047, 0.016), "Steel", 0.006)
                    label((x, shelf + 0.145, -4.249), "RESCUE", -X, Y, 0.037, "Ivory")
                else:
                    for s in range(3):
                        p = V((x, shelf + s * 0.092 + 0.049, -4.349))
                        box(p, (0.492, 0.098, 0.17), ["Ivory", "Wool", "Navy"][s], 0.045, 3)
                        box(p + X * 0.129, (0.032, 0.10, 0.173), "Trim", 0.014)
                bar((x - 0.31, shelf + 0.064, -4.244), (x + 0.31, shelf + 0.064, -4.244), 0.008, "DarkSteel")
            group(f"SternLocker{i}{j}")
            box((x, y, -4.21), (0.644, h, 0.042), "Bone", 0.02, 3)
            box((x - 0.208, y, -4.183), (0.079, 0.152, 0.021), "DarkSteel", 0.008)
            box((x - 0.208, y, -4.17), (0.061, 0.094, 0.018), "Black", 0.007)
            box((x - 0.208, y + 0.011, -4.155), (0.045, 0.046, 0.024), "Steel", 0.008)
            for sx in [-1, 1]:
                for sy in [-1, 1]:
                    screw((x + sx * 0.282, y + sy * (h / 2 - 0.037), -4.189), Z)
                    if sx == 1:
                        cyl((x + 0.308, y + sy * (h / 2 - 0.084), -4.184), 0.013, 0.09, "DarkSteel", Y, 12)
            if j == 1:
                for k in range(5):
                    box((x, 1.507 + k * 0.024, -4.185), (0.374, 0.012, 0.011), "DarkSteel", 0.004)
                box((x, 1.317, -4.183), (0.294, 0.062, 0.016), "DarkSteel", 0.005)
                label((x, 1.317, -4.174), ["SUPPLY", "FIELD KIT", "EVA"][i], -X, Y, 0.031, "Bone")


def instruments():
    group("FlightDeck")
    # Landing controls and angled banks
    box((0, 0.427, 3.714), (3.119, 0.823, 0.343), "DarkSteel", 0.053, 3)
    # Wrap the padded glare shield and the lower rail around the pilot.
    pivot = V((0, 0, 1.747))
    for h, radius, minor, material in [
        (0.689, 1.425, 0.074, "Rubber"),
        (1.083, 1.592, 0.033, "Rubber"),
        (1.098, 1.562, 0.009, "Trim"),
    ]:
        pipe([pivot + ry(i) @ V((0, h, radius)) for i in range(-56, 57, 2)], minor, material, 12)
    for angle in range(-55, 56, 5):
        box(pivot + ry(angle) @ V((0, 0.703, 1.60)), (0.169, 0.149, 0.441), "DarkSteel", 0.023, 2, ry(angle))
    for sx in [-1, 1]:
        xx = sx * 1.229
        box((xx, 0.076, 2.721), (0.661, 0.094, 1.926), "Bone", 0.025, 2)
        box((xx, 0.676, 2.729), (0.696, 0.121, 1.901), "DarkSteel", 0.052, 3)
        for i, z in enumerate([2.069, 2.74, 3.395]):
            group("FlightDeck")
            if i == 0:
                drawer(
                    "BridgeDrawerL" if sx < 0 else "BridgeDrawerR",
                    sx * 0.897,
                    0.369,
                    z,
                    0.483,
                    0.58,
                    -sx,
                    0.489,
                    1 if sx < 0 else 3,
                )
                group("FlightDeck")
            else:
                box((xx, 0.362, z), (0.661, 0.509, 0.63), "Bone", 0.025, 2)
                cubby(sx * 0.897, 0.369, z, 0.483, 0.58, -sx, "Bone", False)
            box((sx * 0.873, 0.089, z), (0.021, 0.067, 0.178), "DarkSteel", 0.01)
            box((sx * 0.858, 0.089, z), (0.014, 0.039, 0.146), "Lamp", 0.006)
        for i in range(3):
            z = 2.072 + i * 0.524
            box((sx * 1.552, 0.967, z), (0.172, 0.349, 0.529), "Trim", 0.043, 3)
            recess(sx * 1.462, 1.548, z, 0.753, 0.479, 0.116, -sx)
            for j in range(3):
                height = 1.274 + j * 0.237
                box((sx * 1.53, height, z), (0.065, 0.13, 0.349), ["Wool", "Trim", "Navy"][j], 0.022, 2)
                box((sx * 1.53, height - 0.074, z), (0.092, 0.012, 0.44), "Steel", 0.005)
                bar((sx * 1.488, height, z - 0.219), (sx * 1.488, height, z + 0.219), 0.008, "Steel")
            group(("PortLocker" if sx < 0 else "StarboardLocker") + str(i))
            cubby(sx * 1.462, 1.548, z, 0.753, 0.479, -sx, "Bone")
            group("FlightDeck")
            vent((sx * 1.455, 1.011, z), 0.376, 0.201, -sx)
        box((sx * 1.208, 0.758, 2.085), (0.504, 0.067, 0.566), "Rubber", 0.029, 2)
        for z in (1.892, 2.242):
            cyl((sx * 1.102, 0.84, z), 0.032, 0.117, "DarkSteel", Y, 12)
            screw((sx * 1.102, 0.906, z), Y, 0.015)
        bar((sx * 1.102, 0.895, 1.892), (sx * 1.102, 0.895, 2.242), 0.023, "Steel")
        bar((sx * 1.102, 0.895, 1.952), (sx * 1.102, 0.895, 2.182), 0.03, "Rubber")
        box((sx * 1.335, 0.797, 2.078), (0.188, 0.021, 0.48), "Navy", 0.009, 2)
    box((0, 0.121, 3.169), (1.251, 0.174, 1.063), "DarkSteel", 0.034, 3)
    for j in range(8):
        box((0, 0.217, 2.71 + j * 0.059), (0.877, 0.02, 0.019), "Black", 0.008, 2)
    # Five machined stations, including two removable blanking plates.
    # The three glass recesses and six-key rails match Avionics.Initialize.
    normal = rx(21) @ (-Z)
    up = rx(21) @ Y
    for column in range(-2, 3):
        turn = ry(column * 23)
        face = turn @ rx(21)
        n = turn @ normal
        u = turn @ X
        v = turn @ up
        pos = pivot + turn @ V((0, 0.94, 1.55))
        box(pos, (0.586, 0.375, 0.24), "Rubber", 0.031, 3, face)
        box(pos + n * 0.113, (0.556, 0.366, 0.049), "DarkSteel", 0.018, 3, face)
        if abs(column) == 2:
            box(pos + n * 0.142, (0.524, 0.335, 0.027), "Trim", 0.012, 3, face)
            box(pos + n * 0.154, (0.495, 0.306, 0.014), "DarkSteel", 0.006, 3, face)
            for dx in (-0.225, 0.225):
                for dy in (-0.129, 0.129):
                    screw(pos + n * 0.162 + u * dx + v * dy, n, 0.009)
            continue
        # Recess the dark glass 6 mm below the metal guard.
        box(pos + n * 0.153, (0.513, 0.321, 0.026), "Black", 0.009, 3, face)
        for side in (-1, 1):
            box(pos + n * 0.149 + v * side * 0.166, (0.544, 0.024, 0.047), "DarkSteel", 0.008, 3, face)
            box(pos + n * 0.149 + u * side * 0.264, (0.026, 0.322, 0.047), "DarkSteel", 0.008, 3, face)
            for x in (-0.251, 0.251):
                screw(pos + n * 0.173 + u * x + v * 0.166 * side, n, 0.006)
            for y in (-0.109, 0.109):
                screw(pos + n * 0.173 + u * 0.264 * side + v * y, n, 0.005)
        panel = turn @ rx(48)
        outward = panel @ (-Z)
        base = pivot + turn @ V((0, 0.756, 1.299))
        box(base, (0.469, 0.106, 0.117), "DarkSteel", 0.019, 3, panel)
        box(base + outward * 0.055, (0.413, 0.071, 0.032), "Rubber", 0.009, 2, panel)
        for side in (-1, 1):
            screw(base + outward * 0.059 + u * side * 0.219, outward, 0.007)
        for key in range(6):
            center = base + u * (key - 2.5) * 0.064
            box(center + outward * 0.069, (0.063, 0.047, 0.014), "Black", 0.006, 2, panel)
            box(center + outward * 0.081, (0.059, 0.039, 0.018), "DarkSteel", 0.005, 3, panel)


def keepsake():
    """A little ceramic EVA pilot on a sprung base. BobbleHelmet pivots at the neck."""
    base = V((0.168, 1.158, 3.294))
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
    box((0, 0.053, 2.246), (0.717, 0.056, 0.754), "DarkSteel", 0.022, 2)
    for sx in [-1, 1]:
        for sz in [-1, 1]:
            screw((0.303 * sx, 0.083, 2.246 + sz * 0.311), Y, 0.019)
    cyl((0, 0.151, 2.246), 0.242, 0.172, "Rubber", Y, 32, 0.014)
    cyl((0, 0.233, 2.246), 0.138, 0.204, "Steel", Y, 28)
    for i in range(5):
        cyl((0, 0.121 + i * 0.025, 2.246), 0.246, 0.009, "DarkSteel", Y, 28)
    box((0, 0.353, 2.269), (0.633, 0.111, 0.674), "DarkSteel", 0.037, 3)
    box((0, 0.453, 2.274), (0.588, 0.141, 0.596), "Navy", 0.065, 4)
    for sx in [-1, 1]:
        box((0.272 * sx, 0.485, 2.272), (0.113, 0.146, 0.556), "Rubber", 0.051, 4)
        box((0.319 * sx, 0.512, 2.063), (0.058, 0.374, 0.127), "DarkSteel", 0.021, 2)
        box((0.323 * sx, 0.692, 2.228), (0.107, 0.072, 0.477), "Rubber", 0.034, 3)
        box((0.317 * sx, 0.731, 2.222), (0.109, 0.036, 0.454), "Navy", 0.017, 3)
        cyl((0.346 * sx, 0.466, 2.042), 0.087, 0.041, "Steel", X, 24)
        cyl((0.367 * sx, 0.466, 2.042), 0.061, 0.036, "Black", X, 20)
        for i in range(8):
            a = i * pi / 4
            screw((sx * 0.361, 0.466 + 0.074 * sin(a), 2.042 + 0.074 * cos(a)), sx * X, 0.006)
        bar((0.317 * sx, 0.36, 2.04), (0.317 * sx, 0.189, 2.22), 0.028, "Steel")
    box((0, 0.823, 1.974), (0.622, 0.781, 0.147), "Rubber", 0.067, 5, rx(-7))
    box((0, 0.826, 2.057), (0.528, 0.723, 0.115), "Navy", 0.052, 4, rx(-7))
    for sx in [-1, 1]:
        box((0.263 * sx, 0.822, 2.06), (0.119, 0.741, 0.186), "Rubber", 0.057, 4, rx(-7))
        box((sx * 0.192, 0.834, 2.123), (0.057, 0.662, 0.017), "Black", 0.007, 1, rx(-7))
        box((sx * 0.192, 0.69, 2.144), (0.072, 0.083, 0.026), "Steel", 0.009, 2, rx(-7))
        bar((sx * 0.142, 1.159, 1.931), (sx * 0.142, 1.283, 1.92), 0.016, "Steel")
        for y in [0.541, 1.098]:
            screw((sx * 0.201, y, 1.899 - (y - 0.823) * 0.1228), -Z, 0.011)
    box((0, 1.326, 1.923), (0.439, 0.227, 0.173), "Rubber", 0.073, 5, rx(-6))
    box((0, 1.331, 2.004), (0.374, 0.203, 0.075), "Navy", 0.035, 3)
    box((0, 0.806, 1.877), (0.532, 0.638, 0.039), "DarkSteel", 0.017, 2, rx(-7))
    for i in range(5):
        box((0, 0.95 + i * 0.019, 1.879 - (0.146 + i * 0.019) * 0.1228), (0.294, 0.01, 0.014), "Black", 0.004)


def export(path):
    mats = create_materials()
    for name, (verts, norms, faces, idx, mnames, uvs) in scene.items():
        mesh = bpy.data.meshes.new(name)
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
    instruments()
    pilot_seat()
    keepsake()

    export(path)


if __name__ == "__main__":
    main()
