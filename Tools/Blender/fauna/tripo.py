"""Bake a textured FBX into a fauna pack after species-specific binding."""
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.kdtree import KDTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build


def join():
    """One body from several files, their base colours side by side in one image.
    The point attribute Source says which file a vertex came from."""
    paths = sys.argv[sys.argv.index('--') + 1:]
    images = []
    for i, path in enumerate(paths):
        old = set(bpy.data.objects), set(bpy.data.images)
        bpy.ops.import_scene.fbx(filepath=str(Path(path).resolve()), use_custom_normals=False)
        ob, = [o for o in set(bpy.data.objects) - old[0] if o.type == 'MESH']
        images += [k for k in set(bpy.data.images) - old[1] if 'basecolor' in k.name]
        ob.data.attributes.new('Source', 'INT', 'POINT').data.foreach_set('value', np.full(len(ob.data.vertices), i, np.int32))
        uv = np.empty(len(ob.data.loops) * 2, np.float32)
        layer = ob.data.uv_layers[0]
        layer.name = 'UVMap'
        layer.uv.foreach_get('vector', uv)
        uv[::2] = (uv[::2] + i) / len(paths)
        layer.uv.foreach_set('vector', uv)
    w, h = images[0].size
    pixels = [np.array(k.pixels[:], np.float32).reshape(h, w, 4) for k in images]
    atlas = bpy.data.images.new('atlas_basecolor', w * len(images), h)
    atlas.pixels.foreach_set(np.concatenate(pixels, 1).ravel())
    atlas.update()
    for k in images:
        bpy.data.images.remove(k)
    build.select(*[o for o in bpy.context.scene.objects if o.type == 'MESH'])
    bpy.ops.object.join()
    return atlas


def pack(name, bind, extras=None, *, scale=1, ratios=(1, .25, .085, .038), voxel=.006, apart=(), faces=6000, place=None, crease=1.1, tint=None):
    """Scale baked vertices to game metres. Bind supplies joint pivots in metres.

    Name several files to pack them as one body. Bind sets them well apart, or the
    remesh would fuse them and one would bake onto the other. Place then moves the
    vertices of a finished level to where they belong.

    Skin of the bones in apart lies over other skin that faces the same way. One
    chart would fold the two onto each other, so it gets charts of its own.
    A smaller crease, in radians, does the same where a ridge hangs over its own bone."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sources = len(sys.argv) - sys.argv.index('--') - 1
    if sources > 1:
        join()
    else:
        bpy.ops.import_scene.fbx(filepath=str(Path(sys.argv[-1]).resolve()), use_custom_normals=False)
    high, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    packed = [i for i in bpy.data.images if i.packed_file or i.name == 'atlas_basecolor']
    texture, = packed if len(packed) == 1 else [i for i in packed if 'basecolor' in i.name]
    joints, skin = bind(high, high.find_armature().data if high.find_armature() else None)
    high.modifiers.clear()
    high.vertex_groups.clear()
    high.data.shade_smooth()
    tree = KDTree(len(skin))
    for v in high.data.vertices:
        tree.insert(v.co, v.index)
    tree.balance()
    shell = build.level(high, 1)
    build.select(shell)
    shell.data.remesh_voxel_size = voxel
    shell.data.use_remesh_preserve_attributes = False
    bpy.ops.object.voxel_remesh()
    # Loose fragments otherwise survive every decimation as tetrahedra.
    points, skins = build.largest(build.coords(shell.data), build.triangles(shell.data)[0][:, ::-1], sources)
    shell = build.make('Body', points, skins)
    low = build.level(shell, faces / len(skins))
    low.data.shade_smooth()
    build.select(low)
    w = skin[[tree.find(v.co)[1] for v in low.data.vertices]]
    over = w[:, [i for i, j in enumerate(joints) if j[0] in apart]].sum(1) > .5
    over = np.array([over[list(f.vertices)].any() for f in low.data.polygons])
    bpy.context.tool_settings.mesh_select_mode = (False, False, True)
    for part in (~over, over) if apart else (~over,):
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='DESELECT')
        bpy.ops.object.mode_set(mode='OBJECT')
        low.data.polygons.foreach_set('select', part)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.uv.smart_project(angle_limit=crease, island_margin=.004)
        bpy.ops.object.mode_set(mode='OBJECT')
    if apart:
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=.004)
        bpy.ops.object.mode_set(mode='OBJECT')
    order = np.argsort(-w, axis=1)[:, :4]
    build.attach(low, order, np.take_along_axis(w, order, axis=1))
    build.SIZE = 1024
    maps = heal(build.bake(high, low, texture))
    hide = np.dstack((build.srgb(maps['paint'][..., :3]), maps['code'][..., 0]))
    if tint:
        tint(hide)
    build.save(build.MODELS / f'Fauna/{name}Hide.png', hide)
    build.save(build.MODELS / f'Fauna/{name}Form.png', np.dstack((maps['normal'][..., :2], maps['sky'][..., 0], maps['flesh'][..., 0])))
    levels = []
    for level, ratio in enumerate(ratios):
        ob = build.level(low, ratio)
        build.settle_weights(ob)
        mesh = build.pack_level(ob, None, extras(level) if extras else [])
        if place:
            place(mesh)
        mesh["p"] *= scale
        levels.append(mesh)
    build.write(Skeleton(name, joints), levels)


def heal(maps):
    """Where the remesh closed a narrow crease no ray finds the source and the texel stays empty.
    Give it the colours of its neighbours and a plain normal."""
    empty = maps['code'][..., 0] < .2
    maps['normal'][empty, :3] = .5, .5, 1
    for _ in range(160):
        for axis, step in ((0, 1), (0, -1), (1, 1), (1, -1)):
            near = empty & ~np.roll(empty, step, axis)
            for name in ('paint', 'code', 'sky', 'flesh'):
                maps[name][near] = np.roll(maps[name], step, axis)[near]
            empty &= ~near
    return maps


class Skeleton:
    def __init__(self, name, joints):
        self.NAME = name
        self.joints = joints

    def bones(self):
        return self.joints

    def hinges(self):
        return {}
