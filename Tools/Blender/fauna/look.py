"""Studio renders of a packed creature, read back from the game files.

blender -b -P Tools/Blender/fauna/look.py -- Reedhart OUT side,head [--level 1] [--wire] [--bend neck0=30 jaw=12]
"""
import gzip
import math
import struct
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

FOLDER = Path(__file__).resolve().parents[3] / 'Assets/Heliopause/Models'


def frame(skeleton, points):
    """Eye, target and field of view for each shot, measured from the animal."""
    at = {label: pivot for label, _, pivot in skeleton}
    lo, hi = points.min(0), points.max(0)
    mid, size = (lo + hi) / 2, max(hi[2] - lo[2], 1.45 * (hi[1] - lo[1]))
    eye, foot, hock, nose = at['eyeR'], at['frontHoofR'], at['rearCannonR'], at['muzzle']
    long = np.linalg.norm(nose - at['head']) + .12
    face = (at['head'] + nose) / 2
    return {
        'side': (mid + (2.05 * size, .06, 0), mid, 32), 'left': (mid + (-2.05 * size, .06, 0), mid, 32),
        'front': (mid + (.85 * size, .16 * size, 1.75 * size), mid + (0, 0, .05 * size), 38),
        'rear': (mid + (.75 * size, .18 * size, -1.15 * size), mid, 38), 'top': (mid + (.02, 2.1 * size, -.1), mid, 32),
        'head': (face + np.array((1.7, .30, 1.25)) * long, face, 30), 'face': (face + np.array((.35, .10, 2.3)) * long, face, 27),
        'profile': (face + np.array((2.3, 0, .1)) * long, face, 28),
        'eye': (eye + (.36, .05, .20), eye, 16), 'foot': (foot + (.62, .30, .72), foot, 20), 'hock': (hock + (.85, .08, -.5), hock - (0, .12, 0), 34),
        'shoulder': (at['frontUpperR'] + (1.5, .2, .55), at['frontUpperR'], 34),
        'mouth': (nose + np.array((.75, -.45, .95)) * long, nose - (0, .02, .02), 26), 'under': (mid + (.62 * size, -.35 * size, .75 * size), mid, 40)}


def load(name):
    data = gzip.decompress((FOLDER / f'Resources/{name}.bytes').read_bytes())
    at = 0

    def take(fmt):
        nonlocal at
        out = struct.unpack_from('<' + fmt, data, at)
        at += struct.calcsize('<' + fmt)
        return out
    _, bones, levels = take('III')
    skeleton = []
    for _ in range(bones):
        n, = take('B')
        label = data[at:at + n].decode()
        at += n
        parent, x, y, z, *_ = take('h7f')
        skeleton.append((label, parent, np.array((x, y, z))))
    out = []
    for _ in range(levels):
        n, indices = take('II')
        rows = np.frombuffer(data, '<f4', n * 20, at).reshape(n, 20)
        at += n * 80
        bone = np.frombuffer(data, np.uint8, n * 4, at).reshape(n, 4)
        at += n * 4
        faces = np.frombuffer(data, '<u4', indices, at).reshape(-1, 3)
        at += indices * 4
        out.append((rows, bone, faces))
    return skeleton, out


def bend(skeleton, rows, bone, turns):
    """Pitch in degrees about x, carried down the chain, as the game does it."""
    spin, place = [], []
    for label, parent, pivot in skeleton:
        a = math.radians(turns.get(label, 0))
        r = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
        if parent < 0:
            spin.append(r)
            place.append(pivot)
        else:
            spin.append(spin[parent] @ r)
            place.append(place[parent] + spin[parent] @ (pivot - skeleton[parent][2]))
    p, n = np.zeros((len(rows), 3)), np.zeros((len(rows), 3))
    for i in range(4):
        k = bone[:, i]
        r = np.array(spin)[k]
        w = rows[:, 12 + i, None]
        p += w * (np.einsum('nij,nj->ni', r, rows[:, :3] - np.array([s[2] for s in skeleton])[k]) + np.array(place)[k])
        n += w * np.einsum('nij,nj->ni', r, rows[:, 3:6])
    return p, n


def material(name, wire):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    tree = mat.node_tree
    shade = tree.nodes['Principled BSDF']
    shade.inputs['Roughness'].default_value = .5
    path = FOLDER / f'Fauna/{name}Hide.png'
    kind = tree.nodes.new('ShaderNodeAttribute')
    kind.attribute_name = 'Kind'
    base = tree.nodes.new('ShaderNodeMix')
    base.data_type = 'RGBA'
    base.inputs[6].default_value = (.36, .27, .2, 1)
    base.inputs[7].default_value = (.012, .009, .007, 1)
    tree.links.new(kind.outputs['Fac'], base.inputs[0])
    if path.exists() and not wire:
        hide = tree.nodes.new('ShaderNodeTexImage')
        hide.image = bpy.data.images.load(str(path))
        hide.image.alpha_mode = 'CHANNEL_PACKED'
        tree.links.new(hide.outputs[0], base.inputs[6])
        form = tree.nodes.new('ShaderNodeTexImage')
        form.image = bpy.data.images.load(str(FOLDER / f'Fauna/{name}Form.png'))
        form.image.colorspace_settings.name = 'Non-Color'
        form.image.alpha_mode = 'CHANNEL_PACKED'
        split = tree.nodes.new('ShaderNodeSeparateColor')
        join = tree.nodes.new('ShaderNodeCombineColor')
        join.inputs[2].default_value = 1
        normal = tree.nodes.new('ShaderNodeNormalMap')
        tree.links.new(form.outputs[0], split.inputs[0])
        tree.links.new(split.outputs[0], join.inputs[0])
        tree.links.new(split.outputs[1], join.inputs[1])
        tree.links.new(join.outputs[0], normal.inputs['Color'])
        tree.links.new(normal.outputs[0], shade.inputs['Normal'])
    if wire:
        line = tree.nodes.new('ShaderNodeWireframe')
        line.use_pixel_size = True
        line.inputs[0].default_value = .7
        ink = tree.nodes.new('ShaderNodeMix')
        ink.data_type = 'RGBA'
        ink.inputs[7].default_value = (0, .02, .06, 1)
        tree.links.new(line.outputs[0], ink.inputs[0])
        tree.links.new(base.outputs[2], ink.inputs[6])
        tree.links.new(ink.outputs[2], shade.inputs['Base Color'])
    else:
        tree.links.new(base.outputs[2], shade.inputs['Base Color'])
    return mat


def main():
    args = sys.argv[sys.argv.index('--') + 1:]
    name, out, views = args[0], Path(args[1]), args[2].split(',')
    level = int(args[args.index('--level') + 1]) if '--level' in args else 0
    turns = dict((k, float(v)) for k, v in (a.split('=') for a in args[args.index('--bend') + 1:])) if '--bend' in args else {}
    bpy.ops.wm.read_factory_settings(use_empty=True)
    skeleton, levels = load(name)
    rows, bone, faces = levels[level]
    p, n = bend(skeleton, rows, bone, turns)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(p[:, [0, 2, 1]], [], faces[:, ::-1])
    mesh.shade_smooth()
    mesh.normals_split_custom_set_from_vertices(n[:, [0, 2, 1]])
    corner = np.empty(len(mesh.loops), np.int32)
    mesh.loops.foreach_get('vertex_index', corner)
    mesh.uv_layers.new().uv.foreach_set('vector', rows[corner, 10:12].ravel())
    kind = mesh.attributes.new('Kind', 'FLOAT', 'POINT')
    kind.data.foreach_set('value', (rows[:, 16] == 1).astype(np.float32))
    mesh.materials.append(material(name, '--wire' in args))
    bpy.context.scene.collection.objects.link(bpy.data.objects.new(name, mesh))
    shoot(frame(skeleton, rows[:, :3]), views, out)


def shoot(shots, views, out):
    """A sun, a sky and a floor. Saves one JPEG for each view."""
    scene = bpy.context.scene
    world = bpy.data.worlds.new('Sky')
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (.45, .5, .6, 1)
    world.node_tree.nodes['Background'].inputs[1].default_value = .6
    sun = bpy.data.lights.new('Sun', 'SUN')
    sun.energy, sun.angle = 3.4, .03
    lamp = bpy.data.objects.new('Sun', sun)
    lamp.rotation_euler = (math.radians(48), 0, math.radians(55))
    scene.collection.objects.link(lamp)
    bpy.ops.mesh.primitive_plane_add(size=12)
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = 'METAL'
    prefs.get_devices()
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'GPU'
    scene.cycles.samples = 48
    scene.render.resolution_x, scene.render.resolution_y = 1100, 800
    scene.render.image_settings.file_format = 'JPEG'
    camera = bpy.data.cameras.new('Camera')
    eye = bpy.data.objects.new('Camera', camera)
    scene.collection.objects.link(eye)
    scene.camera = eye
    for view in views:
        a, b, fov = shots[view]
        a, b = Vector((a[0], a[2], a[1])), Vector((b[0], b[2], b[1]))
        eye.location = a
        eye.rotation_euler = (b - a).to_track_quat('-Z', 'Y').to_euler()
        camera.angle = math.radians(fov)
        scene.render.filepath = str(out / f'{view}.jpg')
        bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    main()
