"""Bake a textured FBX into a fauna pack after species-specific binding."""
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.kdtree import KDTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build


def pack(name, bind, extras=None, *, scale=1, ratios=(1, .25, .085, .038)):
    """Scale baked vertices to game metres. Bind supplies joint pivots in metres."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(Path(sys.argv[-1]).resolve()), use_custom_normals=False)
    high, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    texture, = [i for i in bpy.data.images if i.packed_file]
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
    shell.data.remesh_voxel_size = .006
    shell.data.use_remesh_preserve_attributes = False
    bpy.ops.object.voxel_remesh()
    # Loose fragments otherwise survive every decimation as tetrahedra.
    points, faces = build.largest(build.coords(shell.data), build.triangles(shell.data)[0][:, ::-1])
    shell = build.make('Body', points, faces)
    low = build.level(shell, 6000 / len(faces))
    low.data.shade_smooth()
    build.select(low)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.1, island_margin=.004)
    bpy.ops.object.mode_set(mode='OBJECT')
    w = skin[[tree.find(v.co)[1] for v in low.data.vertices]]
    order = np.argsort(-w, axis=1)[:, :4]
    build.attach(low, order, np.take_along_axis(w, order, axis=1))
    build.SIZE = 1024
    maps = build.bake(high, low, texture)
    build.save(build.MODELS / f'Fauna/{name}Hide.png', np.dstack((build.srgb(maps['paint'][..., :3]), maps['code'][..., 0])))
    build.save(build.MODELS / f'Fauna/{name}Form.png', np.dstack((maps['normal'][..., :2], maps['sky'][..., 0], maps['flesh'][..., 0])))
    levels = []
    for level, ratio in enumerate(ratios):
        ob = build.level(low, ratio)
        build.settle_weights(ob)
        mesh = build.pack_level(ob, None, extras(level) if extras else [])
        mesh["p"] *= scale
        levels.append(mesh)
    build.write(Skeleton(name, joints), levels)


class Skeleton:
    def __init__(self, name, joints):
        self.NAME = name
        self.joints = joints

    def bones(self):
        return self.joints

    def hinges(self):
        return {}
