"""Blender -b -P Tools/Blender/fauna/mender.py -- path/to/mender.fbx

Source: hp-yspz, Tripo hexapod FBX with embedded colour. Follow with far.py -- Mender=72.
"""
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.kdtree import KDTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build

# Tripo labels cross sides. Read each chain from the hip, in foot order.
# Ankle locations in the source mesh replace pivots halfway down the shin.
LEGS = [
    ('front', 'L', 'bone_2', (.313, .303, .039)),
    ('front', 'R', 'bone_5', (.326, -.205, .045)),
    ('middle', 'L', 'bone_11', (.034, .416, .006)),
    ('middle', 'R', 'bone_8', (.031, -.496, .007)),
    ('rear', 'L', 'bone_14', (-.300, .495, .008)),
    ('rear', 'R', 'bone_18', (-.325, -.378, .007)),
]


def metres(x, y, z):
    # The barrel spans -397..119 mm along source X. Narrow its coat to
    # 30 cm while keeping the metre stance and the width of the spades.
    side = np.interp(abs(y), [0, .225, .36, .5], [0, .15, .35, .5])
    return (-np.sign(y) * side, z * .86, (x + .139) * .45 / .516)


def bind(ob, arm):
    joints = [('root', None, (0, .14, 0), None)]
    groups = {g.name: g.index for g in ob.vertex_groups}
    weights = np.zeros((len(ob.data.vertices), len(groups)))
    for v in ob.data.vertices:
        for g in v.groups:
            weights[v.index, g.group] = g.weight
    points = np.array([v.co[:] for v in ob.data.vertices])
    skin = np.zeros((len(points), 1 + 3 * len(LEGS)))
    for i, (row, side, name, ankle) in enumerate(LEGS):
        hip = arm.bones[name]
        knee = hip.children[0]
        toe = knee.children[0]
        upper = weights[:, groups[name]].copy()
        if name == 'bone_8':
            upper += weights[:, groups['bone_17']]
        lower = weights[:, groups[knee.name]] + weights[:, groups[toe.name]]
        limb = upper + lower
        mask = limb > .5
        floor = points[mask, 2].min()
        points[:, 2] -= floor * limb
        # Keep the broad horn blade rigid as the shin swings.
        foot = np.clip((ankle[2] + .012 - points[:, 2]) / .024, 0, 1)
        skin[:, 1+3*i:4+3*i] = np.column_stack((upper, lower*(1-foot), lower*foot))
        parent = 'root'
        for part, pivot in [('Upper', hip.head_local), ('Fore', knee.head_local), ('Hoof', ankle)]:
            joint = row + part + side
            x, y, z = pivot
            joints.append((joint, parent, metres(x, y, z-floor), None))
            parent = joint
    skin[:, 0] = np.clip(1-skin.sum(1), 0, 1)
    for v, p in zip(ob.data.vertices, points):
        x, y, z = metres(*p)
        v.co = x, z, y
    ob.data.update()
    ob.data.attributes.new('Code', 'FLOAT', 'POINT').data.foreach_set('value', (.5+.5*skin[:, 0]).astype('f'))
    ob.data.attributes.new('Solid', 'FLOAT', 'POINT').data.foreach_set('value', skin[:, 0].astype('f'))
    return joints, skin


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(Path(sys.argv[-1]).resolve()), use_custom_normals=False)
    high, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    texture, = [i for i in bpy.data.images if i.packed_file]
    joints, skin = bind(high, high.find_armature().data)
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
    # Loose frost grains otherwise survive every decimation as tetrahedra.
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
    build.save(build.MODELS / 'Fauna/MenderHide.png', np.dstack((build.srgb(maps['paint'][..., :3]), maps['code'][..., 0])))
    build.save(build.MODELS / 'Fauna/MenderForm.png', np.dstack((maps['normal'][..., :2], maps['sky'][..., 0], maps['flesh'][..., 0])))
    levels = []
    for ratio in (1, .25, .085, .038):
        ob = build.level(low, ratio)
        build.settle_weights(ob)
        levels.append(build.pack_level(ob, None, []))
    build.write(Mender(joints), levels)


class Mender:
    NAME = 'Mender'

    def __init__(self, joints):
        self.joints = joints

    def bones(self):
        return self.joints

    def hinges(self):
        return {}


if __name__ == '__main__':
    main()
