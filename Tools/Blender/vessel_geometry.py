"""Reusable geometry in Blender metres, +Y forward and +Z up.

The Unity importer supplies one shared root correction. Preserve zero translation in
every mesh for the shared deck, hatch, gear and walking animation coordinates.
"""

import argparse
import sys
from collections import defaultdict
from math import cos, pi, sin, tau
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector as V


def begin(model):
    parser = argparse.ArgumentParser(description=f"Build the Heliopause {model} mesh")
    parser.add_argument("output", type=Path, help="Destination .fbx file")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else [])
    path = args.output.resolve()
    if path.suffix.lower() != ".fbx" or not path.parent.is_dir():
        parser.error("Expected an .fbx path in an existing directory")
    if not bpy.app.background:
        raise RuntimeError("Run this generator in background mode with blender -b")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    groups.clear()
    materials.clear()
    return path


def select(name):
    global group
    group = name


materials = {}


def hull_materials():
    swatches = {
        "Ivory": "c9c6b9",
        "Bone": "aaa599",
        "Orange": "bb592f",
        "Dark": "30343a",
        "Alloy": "65676a",
        "Iron": "46484d",
        "Black": "16191d",
        "Steel": "a6a9aa",
        "Trim": "dfd9c8",
        "Light": "ffdb9b",
        "Glass": "64707c",
    }
    for key, color in swatches.items():
        mat = bpy.data.materials.new(name="Hull" + key)
        mat.diffuse_color = tuple((int(color[i : i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)) + (1.0,)
        mat.roughness = 0.48
        mat.metallic = 0.7 if key in ("Alloy", "Steel", "Iron") else 0.12
        materials[key] = mat


X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
groups = defaultdict(list)
group = "Hull"


def add(mat, points, faces, bevel=0, smooth=False):
    groups[group].append((mat, [tuple(p) for p in points], faces, bevel, smooth))


def loft(mat, loops, cap=True, bevel=0, smooth=False):
    n = len(loops[0])
    q = len(loops)
    verts = [v for loop in loops for v in loop]
    faces = []
    if cap:
        faces = [tuple(reversed(range(n))), tuple(range(n * (q - 1), n * q))]
    for i in range(q - 1 if cap else q):
        a = i * n
        b = ((i + 1) % q) * n
        for j in range(n):
            k = (j + 1) % n
            faces.append((a + j, a + k, b + k, b + j))
    add(mat, verts, faces, bevel, smooth)


def box(mat, pos, dims, bevel=0.003, basis=None):
    p = V(pos)
    x, y, z = [u * d * 0.5 for u, d in zip(basis or (X, Y, Z), dims)]
    loft(
        mat,
        [[p + c * z + a * x + b * y for a, b in ((1, 1), (-1, 1), (-1, -1), (1, -1))] for c in [-1, 1]],
        bevel=min(bevel, min(dims) * 0.45),
    )


def block(mat, x1, x2, y1, y2, z1, z2, b=0.006):
    box(mat, ((x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2), (abs(x2 - x1), abs(y2 - y1), abs(z2 - z1)), b)


def axis(a, b):
    d = (V(b) - V(a)).normalized()
    n = (X if abs(d.x) < 0.75 else Y).cross(d).normalized()
    return n, d.cross(n), d


def cyl(mat, a, b, r, s=16, rb=None, bev=0.001):
    x, y, _z = axis(a, b)
    loop = [x * cos(t * tau / s) + y * sin(t * tau / s) for t in range(s)]
    loft(
        mat,
        [[V(a) + r * v for v in loop], [V(b) + (rb or r) * v for v in loop]],
        bevel=min(bev, 0.27 * r, 0.27 * (V(b) - V(a)).length),
        smooth=s > 8,
    )


def rail(mat, a, b, r):
    cyl(mat, a, b, r)


def strut(mat, a, b, w, h=None, bev=0.008):
    basis = axis(a, b)
    box(mat, (V(a) + V(b)) * 0.5, (w, h or w, (V(a) - V(b)).length), bev, basis)


def rr(w, h, r, n=8):
    r = max(0.0002, min(r, w * 0.499, h * 0.499))
    return [
        (a * (w / 2 - r) + r * cos(t), b * (h / 2 - r) + r * sin(t))
        for i, (a, b) in enumerate([(1, 1), (-1, 1), (-1, -1), (1, -1)])
        for j in range(n + 1)
        for t in [(i + j / n) * pi / 2]
    ]


def rim(mat, center, w, h, r, path, basis=(Y, Z, X), solid=False, bevel=0, n=8):
    u, v, d = basis
    loft(
        mat,
        [[V(center) + x * u + y * v + z * d for x, y in rr(w + 2 * a, h + 2 * a, r + a, n)] for z, a in path],
        solid,
        bevel,
    )


def plate(mat, center, w, h, r, a, b, basis=(Y, Z, X), bev=0.002):
    rim(mat, center, w, h, r, [(a, 0), (b, 0)], basis, True, bev)


def screw(p, axis=X, rad=0.012):
    p = V(p)
    cyl("Black", p, p + axis * 0.002, rad * 1.26, 12, bev=0)
    cyl("Steel", p + axis * 0.001, p + axis * 0.004, rad, 12, bev=0)
    if rad > 0.0065:
        cyl("Dark", p + axis * 0.003, p + axis * 0.0045, rad * 0.52, 6, bev=0)


def stencil(text, pt, u, v, sz, colour):
    font = bpy.data.curves.new("Stencil", "FONT")
    font.body = text
    font.size = sz
    font.align_x = "CENTER"
    font.align_y = "CENTER"
    font.resolution_u = 4
    obj = bpy.data.objects.new("Stencil", font)
    bpy.context.collection.objects.link(obj)
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    add(
        colour,
        [V(pt) + u * w.co.x + v * w.co.y for w in mesh.vertices],
        [tuple(f.vertices) for f in mesh.polygons],
    )
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh)


def finish(name, items, segments):
    # Only solids have inferable outward normals. Keep the supplied winding on open skin and decals.
    bm = bmesh.new()
    weights = bm.edges.layers.float.new("bevel_weight_edge")
    sw = list(dict.fromkeys(i[0] for i in items))
    closed = []
    for mat, points, faces, bev, smooth in items:
        vs = [bm.verts.new(v) for v in points]
        solid_faces = []
        for idx in faces:
            f = bm.faces.new([vs[j] for j in idx])
            f.material_index = sw.index(mat)
            f.smooth = smooth
            solid_faces.append(f)
        if all(e.is_manifold for v in vs for e in v.link_edges):
            closed.extend(solid_faces)
        for v in vs:
            for edge in v.link_edges:
                edge[weights] = bev / 0.06
    bmesh.ops.recalc_face_normals(bm, faces=closed)
    bm.normal_update()
    for e in bm.edges:
        if e.calc_face_angle(0) < 0.39:
            e[weights] = 0
            if e.calc_face_angle(0) > 0.005:
                for f in e.link_faces:
                    f.smooth = True
        if e[weights] < 0.0001 and e.calc_face_angle(0) > 0.48:
            e.smooth = False
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for mat in sw:
        me.materials.append(materials[mat])
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    if not name.startswith("Window"):
        bevel = ob.modifiers.new("Machined radii", "BEVEL")
        bevel.limit_method = "WEIGHT"
        bevel.width = 0.06
        bevel.segments = segments
        bevel.use_clamp_overlap = False
        bevel.harden_normals = False
        bevel.profile = 0.50
        bpy.ops.object.modifier_apply(modifier=bevel.name)
    mesh = ob.data
    mesh.update()
    # Project along the dominant face axis, one UV repeat per metre.
    uv = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        poly.use_smooth = True
        normal = poly.normal
        a, b = max(((1, 2), (0, 2), (0, 1)), key=lambda pair: abs(normal[3 - pair[0] - pair[1]]))
        for j in poly.loop_indices:
            co = mesh.vertices[mesh.loops[j].vertex_index].co
            uv.data[j].uv = (co[a], co[b])
    if not name.startswith("Window"):
        w = ob.modifiers.new("Weighted thirds", "WEIGHTED_NORMAL")
        w.keep_sharp = True
        w.weight = 60
        bpy.ops.object.modifier_apply(modifier=w.name)
    print(
        name,
        "vertices",
        len(ob.data.vertices),
        "tris",
        sum(len(p.vertices) - 2 for p in ob.data.polygons),
        "bounds",
        list(ob.dimensions),
    )


def export(path, segments=3):
    for name, items in groups.items():
        finish(name, items, segments)
    result = bpy.ops.export_scene.fbx(
        filepath=str(path),
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        bake_anim=False,
        object_types={"MESH"},
        add_leaf_bones=False,
        mesh_smooth_type="OFF",
        use_mesh_modifiers=True,
    )
    if "FINISHED" not in result:
        raise RuntimeError(f"Failed to export {path}")
