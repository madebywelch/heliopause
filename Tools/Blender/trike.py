"""Build Sounder's cargo trike. Run blender -b -t 2 -P Tools/Blender/trike.py.
Append -- /tmp/trike.png for a CPU studio render of the exported parts.
"""
import gzip
import io
from math import cos, pi, sin, radians
from pathlib import Path
from struct import pack
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

DEST = Path(__file__).resolve().parents[2] / "Assets/Heliopause/Models/Resources/Trike.bytes"
# Dimensions in mm, using the same right, up, forward axes as the simulation.
# First six finishes are FreightCase.Palette. Only lamps have a powered state.
rubber, alloy, shell, orange, steel, dark, lamp, brake = range(8)
colors = (0x23282b, 0x59646a, 0xe4dac6, 0xea7831, 0xbac3c5, 0x101b20, 0xfeffff, 0xfe4329)
right, up, forward = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
sides = (-1, 1)
verts, faces, slots = [], [], []


def sweep(mat, rings, closed=False):
    """Join equal sections into one solid, including returns under wheel arches."""
    n = len(rings[0])
    first = len(verts)
    start = len(faces)
    for ring in rings:
        assert len(ring) == n
        verts.extend((x * .001, z * .001, y * .001) for x, y, z in ring)
    for j in range(0 if closed else 1, len(rings)):
        a = first + (j - 1) % len(rings) * n
        b = first + j * n
        for i in range(n):
            k = (i + 1) % n
            faces.append((a + i, a + k, b + k, b + i))
    if not closed:
        faces.append(tuple(range(first, first + n)))
        faces.append(tuple(range(len(verts) - n, len(verts))))
    slots.extend([mat] * (len(faces) - start))


def profile(center, u, v, width, height, r, steps=3):
    x, y = width * .5 - r, height * .5 - r
    assert x > 0 and y > 0 and r > 0
    return [center + u * (x * a + r * cos(t)) + v * (y * b + r * sin(t))
            for i, (a, b) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1)))
            for j in range(steps + 1) for t in [(i + j / steps) * pi / 2]]


def panel(mat, center, size, r, bevel, u=right, v=up, steps=3):
    w, h, d = size
    center = Vector(center)
    sweep(mat, [profile(center + u.cross(v) * z, u, v, w - 2 * b, h - 2 * b, r - b, steps)
                for z, b in ((-d / 2, bevel), (-d / 2 + bevel, 0),
                             (d / 2 - bevel, 0), (d / 2, bevel))])


def shell_loft(mat, sections):
    sweep(mat, [profile(Vector((0, y, z)), right, up, w, h, r, 6) for z, y, w, h, r in sections])


def spin(mat, origin, axis, sections, count=24, closed=False):
    u = forward if abs(axis.z) < .9 else right
    v = axis.cross(u).normalized()
    u = v.cross(axis)
    directions = [u * cos(i * 2 * pi / count) + v * sin(i * 2 * pi / count) for i in range(count)]
    sweep(mat, [[Vector(origin) + axis * distance + normal * r for normal in directions]
                for distance, r in sections], closed)


def rod(mat, a, b, radius, bevel=1.5, count=16):
    delta = Vector(b) - Vector(a)
    d = delta.length
    assert d > 2 * bevel and radius > bevel
    spin(mat, a, delta.normalized(), [(0, radius - bevel), (bevel, radius),
                                     (d - bevel, radius), (d, radius - bevel)], count)


def hose(mat, path, radius, count=10):
    pts = list(map(Vector, path))
    rings = []
    u = forward if abs((pts[1] - pts[0]).normalized().z) < .9 else right
    for j, p in enumerate(pts):
        axis = (pts[min(j + 1, len(pts) - 1)] - pts[max(0, j - 1)]).normalized()
        v = axis.cross(u).normalized()
        u = v.cross(axis)
        rings.append([p + radius * (u * cos(i * 2 * pi / count) + v * sin(i * 2 * pi / count))
                      for i in range(count)])
    sweep(mat, rings)


def wheel(half):
    # High sidewalls, chevrons with a soft shoulder, spun bead seats and a sealed hub motor.
    c = Vector((0, 0, 0))
    outer = [(half - 18, 179), (half, 201), (half, 235), (half - 6, 258),
             (half - 21, 273), (half - 36, 278)]
    spin(rubber, c, right, outer + [(-x, r) for x, r in reversed(outer)], 64, True)
    for i in range(36):
        for s in sides:
            ribs = []
            for x, radius, advance in ((3, 290, -8), (half - 34, 289, 10),
                                        (half - 14, 282, 19), (half + 2, 260, 23)):
                t = (i + (.5 if s < 0 else 0)) * pi / 18 + advance / 280
                radial = up * cos(t) + forward * sin(t)
                tangent = right.cross(radial)
                ribs.append(profile(c + s * x * right + (radius - 10) * radial, tangent, radial, 31, 20, 4, 1))
            sweep(rubber, ribs)
    lip = half - 14
    spin(alloy, c, right, [(-lip, 187), (lip, 187), (lip, 157), (lip - 5, 150),
                           (5 - lip, 150), (-lip, 157)], 48, True)
    rod(dark, c - right * (lip - 5), c + right * (lip - 5), 112, 7, 40)
    for s in sides:
        a = s * right
        spin(steel, c, a, [(lip - 1, 178), (lip + 3, 176), (lip + 3, 168), (lip - 1, 166)], 48, True)
        spin(dark, c, a, [(half - 1, 213), (half + 2, 214), (half + 2, 218),
                          (half - 1, 219)], 64, True)
        rod(alloy, c + a * (lip - 6), c + a * (lip + 2), 85, 3, 36)
        rod(dark, c + a * lip, c + a * (lip + 7), 52, 3, 32)
        rod(steel, c + a * (lip + 6), c + a * (lip + 13), 35, 2, 8)
        for i in range(8):
            t = i * pi / 4
            radial = up * cos(t) + forward * sin(t)
            tangent = right.cross(radial)
            sweep(alloy, [profile(c + a * dx + radial * r + tangent * offset, tangent, right, w, 24, 6, 2)
                          for r, offset, w, dx in ((95, 0, 44, 0), (125, 12, 31, lip * .35),
                                                   (158, 22, 42, lip * .53))])
            p = c + a * (lip + 1) + radial * 69
            rod(steel, p, p + a * 7, 7, 1, 6)


def arch(center, width, start, end):
    def cross(t, r, w, h, shift=0):
        v = up * cos(t) + forward * sin(t)
        return profile(Vector(center) + r * v + shift * right, right, v, w, h, 4, 2)
    ts = [radians(start + (end - start) * i / 32) for i in range(33)]
    sweep(shell, [cross(t, 311, width, 16) for t in ts])
    for s in sides:
        sweep(dark, [cross(t, 304, 19, 24, s * (width / 2 - 8)) for t in ts])


def steering():
    arch((0, 290, 795), 200, -67, 45)
    # The instrument lens shares TrikeDash's steering-head coordinates.
    face = Vector((0, 1026, 662))
    vertical = up * cos(radians(42)) + forward * sin(radians(42))
    depth = right.cross(vertical)
    panel(alloy, face + depth * 25, (239, 135, 36), 19, 7, right, vertical)
    panel(rubber, face + depth * 9, (231, 127, 14), 15, 4, right, vertical)
    panel(dark, face + depth * 4, (221, 117, 8), 11, 3, right, vertical)
    for s in sides:
        x = 128 * s
        rod(alloy, (s * 62, 956, 795), (s * 62, 1001, 685), 16, 3)
        rod(steel, (s * 62, 950, 795), (s * 62, 971, 795), 21, 3)
        rod(alloy, (s * 83.2, 290, 795), (s * 158, 290, 795), 47, 4, 24)
        rod(steel, (s * 156, 290, 795), (s * 166, 290, 795), 26, 2, 8)
        rod(alloy, (x, 287, 795), (x, 571, 795), 31, 5)
        rod(steel, (x, 550, 795), (x, 850, 795), 23)
        rod(orange, (x, 541, 795), (x, 563, 795), 34)
        rod(dark, (x, 490, 795), (x, 531, 795), 33)
        for z in (641, 949):
            rod(alloy, (x, 507, 795), (s * 91, 551, z), 10)
        rod(dark, (x, 758, 795), (x, 942, 795), 31)
    for y in (764, 938):
        panel(alloy, (0, y, 795), (324, 98, 39), 33, 6, right, forward)
    panel(dark, (0, 896, 924), (317, 161, 128), 60, 17)
    panel(shell, (0, 907, 951), (340, 151, 126), 57, 19)
    panel(dark, (0, 906, 1010), (302, 105, 33), 45, 9)
    for s in sides:
        panel(lamp, (67 * s, 907, 1026), (116, 42, 17), 18, 6)
        panel(alloy, (s * 129, 852, 844), (102, 38, 39), 13, 5, forward, up)
        for z in (807, 877):
            rod(steel, (s * 145, 852, z), (s * 155, 852, z), 11, 1, 6)
        for y in (771, 932):
            rod(steel, (s * 116, y, 795), (s * 169, y, 795), 10, 2, 8)
        for y in (596, 620, 644, 668, 692, 716, 740):
            rod(rubber, (s * 128, y, 795), (s * 128, y + 15, 795), 27, 5)
        hose(alloy, [(s * 62, 943, 795), (s * 62, 1000, 795), (s * 90, 1040, 789),
                     (s * 159, 1080, 670), (s * 204, 1080, 584), (s * 242, 1080, 564),
                     (s * 374, 1080, 564)], 14, 16)
        rod(rubber, (s * 248, 1080, 564), (s * 377, 1080, 564), 22, 4)
        for x in range(261, 370, 13):
            rod(dark, (s * x, 1080, 564), (s * (x + 5), 1080, 564), 23, 1)
        rod(orange, (s * 235, 1080, 564), (s * 251, 1080, 564), 29)
        rod(steel, (s * 374, 1080, 564), (s * 389, 1080, 564), 22)
        hose(steel, [(s * 218, 1080, 574), (s * 247, 1063, 628),
                     (s * 269, 1063, 636), (s * 362, 1063, 613)], 7)
        hose(dark, [(s * 222, 1080, 578), (s * 237, 1073, 717), (s * 207, 1044, 833),
                    (s * 145, 975, 868), (s * 128, 927, 805)], 6)


def deck():
    # A steel cradle around the battery, with a separate seat pan and saddle.
    shell_loft(dark, [(-851, 492, 298, 195, 46), (-782, 486, 378, 256, 72),
                      (-371, 446, 324, 318, 62), (-134, 396, 298, 362, 53),
                      (238, 399, 253, 364, 51), (348, 437, 233, 296, 54),
                      (420, 590, 201, 163, 66), (422, 621, 148, 73, 29)])
    shell_loft(shell, [(-547, 616, 221, 99, 32), (-466, 620, 354, 167, 58),
                       (-296, 627, 359, 173, 68), (-106, 590, 330, 145, 52),
                       (113, 567, 309, 143, 59), (278, 615, 384, 221, 73),
                       (409, 691, 346, 230, 79), (501, 779, 286, 159, 56),
                       (562, 824, 193, 86, 36), (592, 836, 133, 65, 21)])
    shell_loft(alloy, [(460, 776, 136, 101, 33), (564, 831, 144, 97, 29),
                       (638, 841, 124, 94, 26), (795, 841, 74, 81, 22)])
    rod(dark, (0, 783.7, 795), (0, 918.3, 795), 56, 7, 32)
    for y in (798, 897):
        rod(steel, (0, y, 795), (0, y + 11, 795), 58, 2, 32)
    shell_loft(alloy, [(-420, 708, 235, 49, 19), (-379, 713, 338, 89, 38),
                       (-127, 687, 339, 114, 37), (159, 673, 269, 124, 41),
                       (286, 728, 236, 69, 27)])
    shell_loft(rubber, [(-420, 775, 222, 71, 29), (-403, 781, 307, 117, 53),
                        (-357, 778, 362, 140, 62), (-308, 771, 376, 137, 59),
                        (-188, 752, 368, 114, 53), (-47, 742, 326, 118, 49),
                        (92, 740, 272, 129, 53), (187, 757, 228, 105, 47),
                        (250, 761, 187, 79, 33), (268, 756, 156, 44, 20)])
    for s in sides:
        hose(alloy, [(s * 158, 471, -325), (s * 155, 326, -210), (s * 147, 253, -125),
                     (s * 143, 241, -64), (s * 139, 241, 203), (s * 121, 282, 277),
                     (s * 112, 378, 331), (s * 109, 529, 356)], 22, 16)
        panel(alloy, (s * 143, 422, 41), (423, 197, 39), 54, 12, forward, up)
        panel(dark, (s * 164, 420, 46), (362, 149, 12), 36, 4, forward, up)
        for z in range(-86, 206, 25):
            panel(alloy, (s * 173, 420, z), (14, 123, 16), 6, 3, forward, up, 2)
        for z in (-127, 208):
            for y in (360, 484):
                rod(steel, (s * 154, y, z), (s * 170, y, z), 10, 2, 6)
        for z in (-69, 195):
            rod(steel, (s * 123, 255, z), (s * 243, 255, z), 18, 3)
        panel(alloy, (s * 261, 272, 65), (159, 403, 29), 53, 9, right, forward)
        panel(rubber, (s * 261, 290, 65), (134, 381, 14), 47, 4, right, forward)
        for z in range(-70, 219, 35):
            panel(dark, (s * 261, 296, z), (124, 17, 11), 7, 3, right, forward, 2)
        hose(orange, [(s * 152, 546, 122), (s * 178, 578, 215), (s * 193, 628, 283),
                      (s * 172, 699, 405), (s * 127, 781, 514)], 11)
        for x, y, z in ((153, 550, 137), (191, 659, 344), (136, 765, 491)):
            rod(alloy, (s * (x - 25), y, z), (s * (x + 8), y, z), 17, 3, 12)
            rod(steel, (s * (x + 7), y, z), (s * (x + 13), y, z), 8, 1, 6)


def rack():
    rod(alloy, (-281.8, 290, -795), (281.8, 290, -795), 54, 7, 24)
    rod(dark, (-155, 290, -795), (155, 290, -795), 103, 14, 32)
    panel(alloy, (0, 621, -764), (529, 460, 98), 81, 19, right, forward)
    panel(steel, (0, 676, -765), (541, 385, 36), 49, 9, right, forward)
    panel(rubber, (0, 704, -765), (482, 285, 24), 33, 6, right, forward)
    for s in sides:
        arch((389 * s, 290, -795), 246, -65, 62)
        # Elastomer skirt keeps the rear tread from flinging grit onto a following rider.
        panel(rubber, (389 * s, 367, -1098), (215, 140, 22), 24, 5)
        panel(alloy, (389 * s, 430, -1098), (208, 37, 39), 13, 4)
        for dx in (-68, 68):
            x = 389 * s + dx
            rod(steel, (x, 430, -1123), (x, 430, -1115), 9, 1, 6)
        for z in (-903, -687):
            panel(alloy, (329 * s, 613, z), (194, 53, 42), 24, 6, right, forward)
            rod(steel, (397 * s, 586, z), (397 * s, 638, z), 11, 2, 8)
        # Clamps stand outside the 460 x 260 mm footprint, feet bear at y=716.
        for z in (-865, -665):
            panel(alloy, (246 * s, 714, z), (25, 80, 61), 10, 4)
            panel(orange, (257 * s, 728, z), (17, 64, 39), 7, 3)
            rod(steel, (259 * s, 720, z), (269 * s, 720, z), 9, 2, 8)
        panel(dark, (129 * s, 626, -988), (206, 61, 45), 26, 9)
        panel(brake, (129 * s, 626, -1010), (166, 23, 13), 10, 4)
        panel(alloy, (157 * s, 435, -765), (267, 242, 36), 66, 16, forward, up)
        panel(alloy, (213 * s, 290, -795), (176, 123, 71), 49, 15, forward, up)
        rod(steel, (215 * s, 289, -795), (215 * s, 558, -795), 20)
        rod(dark, (215 * s, 341, -795), (215 * s, 371, -795), 43, 6)
        hose(orange, [(215 * s + 31 * cos(i * pi / 8), 369 + 1.5 * i, -795 + 31 * sin(i * pi / 8))
                      for i in range(113)], 7, 8)
        rod(dark, (214 * s, 535, -795), (214 * s, 584, -795), 43, 7)


def air():
    for s in sides:
        x = s * 240
        spin(shell, (x, 0, -419), up, [(315, 29), (321, 44), (345, 62), (372, 67),
                                        (608, 67), (635, 62), (658, 45), (671, 20)], 32)
        for y in (387, 568):
            rod(alloy, (s * 139, y + 13, -419), (x, y + 13, -419), 25)
            rod(dark, (x, y, -419), (x, y + 30, -419), 71, 4, 32)
            rod(steel, (x, y + 10, -419), (x, y + 20, -419), 72, 2, 32)
            panel(alloy, (308 * s, y + 15, -419), (58, 38, 16), 11, 3, forward, up)
            for z in (-434, -404):
                rod(steel, (s * 314, y + 15, z), (s * 321, y + 15, z), 7, 1, 6)
        rod(orange, (x, 658, -419), (x, 701, -419), 29, 3, 8)
        rod(alloy, (x, 699, -419), (x, 745, -419), 22, 4)
    hose(steel, [(-240, 724, -419), (-240, 724, -476), (-219, 724, -499),
                 (219, 724, -499), (240, 724, -476), (240, 724, -419)], 10, 14)
    # Vertical swivel above the highest point of the loaded case.
    rod(steel, (240, 729, -419), (240, 1098, -419), 17)
    rod(dark, (240, 749, -419), (240, 1007, -419), 22, 5)
    rod(orange, (240, 1003, -419), (240, 1062, -419), 31, 6, 12)
    rod(alloy, (240, 1055, -419), (240, 1099, -419), 26, 4)
    spin(steel, (240, 0, -419), up, [(1091, 18), (1113, 18), (1117, 15), (1117, 9), (1091, 9)], 24, True)


def export(stream, name, origin=(0, 0, 0)):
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
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.normal_update()
    for face in bm.faces:
        face.smooth = True
    for edge in bm.edges:
        edge.smooth = edge.calc_face_angle() < radians(53)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    assert not mesh.validate()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    unique = {}
    surfaces = [[] for _ in colors]
    pts = mesh.vertices
    normals = mesh.corner_normals
    for tri in mesh.loop_triangles:
        assert tri.area > 0
        for li in reversed(tri.loops):  # Blender Z up to Unity Y up changes handedness.
            x, z, y = pts[mesh.loops[li].vertex_index].co
            nx, nz, ny = normals[li].vector
            vertex = pack("<6f", x - origin[0], y - origin[1], z - origin[2], nx, ny, nz)
            surfaces[tri.material_index].append(unique.setdefault(vertex, len(unique)))
    assert 0 < len(unique) < 65536
    used = [(i, idx) for i, idx in enumerate(surfaces) if idx]
    stream.write(pack("<II", len(unique), len(used)))
    stream.write(b"".join(unique))
    for i, idx in used:
        stream.write(pack("<II", i, len(idx)))
        stream.write(pack(f"<{len(idx)}H", *idx))
    print(f"{name}: {len(unique)} vertices, {len(mesh.loop_triangles)} triangles")
    verts.clear()
    faces.clear()
    slots.clear()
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


def check_clearance(chassis, fork, front, rear, other):
    def tree(obj, steer=0, roll=0):
        rotate = Matrix.Rotation(radians(roll), 3, "X")
        turn = Matrix.Rotation(radians(steer), 3, "Z")
        pivot = front.location
        points = [pivot + turn @ (rotate @ v.co + obj.location - pivot) for v in obj.data.vertices]
        return BVHTree.FromPolygons(points, [f.vertices[:] for f in obj.data.polygons])

    body = tree(chassis)
    # The receiver pad touches the case. Allow no metal through its footprint.
    for vertex in chassis.data.vertices:
        x, z, y = vertex.co
        assert abs(x) >= .23 or abs(z + .765) >= .13 or y <= .716001, vertex.co
    head = tree(fork)
    for roll in (0, 5, 17, 34):
        assert not head.overlap(tree(front, roll=roll)), ("Axle or guard rubs front tire", roll)
        for motor in (rear, other):
            assert not body.overlap(tree(motor, roll=roll)), ("Rear drive interference", roll)
    for steer in range(-36, 37, 6):
        assert not body.overlap(tree(fork, steer)), ("Steering head binds", steer)
        assert not body.overlap(tree(front, steer)), ("Tire hits chassis", steer)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    stream = io.BytesIO()
    stream.write(b"TRK1")
    deck()
    rack()
    air()
    chassis = export(stream, "Chassis")
    steering()
    fork = export(stream, "Fork", (0, .29, .795))
    wheel(84)
    front = export(stream, "Front wheel")
    front.location = (0, .795, .29)
    wheel(108)
    rear = export(stream, "Drive wheel")
    rear.location = (.389, -.795, .29)
    other = rear.copy()
    bpy.context.collection.objects.link(other)
    other.location.x *= -1
    for part in bpy.context.scene.objects:
        for vertex in part.data.vertices:
            x, z, y = vertex.co + part.location
            assert abs(x) <= .52 and abs(z) <= 1.125 and -.001 <= y <= 1.5, (part.name, x, y, z)
    check_clearance(chassis, fork, front, rear, other)
    data = gzip.compress(stream.getvalue(), mtime=0)
    if not DEST.exists() or DEST.read_bytes() != data:
        DEST.write_bytes(data)
    if "--" in sys.argv:
        preview(sys.argv[sys.argv.index("--") + 1])


if __name__ == "__main__":
    build()
