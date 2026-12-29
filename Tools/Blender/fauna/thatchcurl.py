"""Blender -b -P Tools/Blender/fauna/thatchcurl.py -- path/to/thatchcurl.fbx

Source hp-yvtqg. Follow with far.py -- Thatchcurl=96.
"""
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import HORN, loose, one

LENGTH = .12


def thatch(level):
    # A torn mat, darker underneath. Longitudinal ridges follow the fibres.
    # The leading edge folds down separately from the portion on the shell.
    rng = np.random.default_rng(49)
    width = (48, 24, 12, 6)[level]
    length = (14, 10, 7, 4)[level]
    u, v = np.meshgrid(np.linspace(-1, 1, width+1), np.linspace(-1, 1, length+1))
    grain = rng.uniform(0, 1, width+1)
    z = v*.65 + rng.uniform(-.045, .045, width+1)*v**4
    x = u*(.365+.012*np.sin(19*z+u))
    y = .367-.292*u**4-.052*v**4+.019*grain+.008*np.sin(32*x+18*z)
    p = np.stack((x, y, z), axis=2)
    n = np.cross(np.gradient(p, axis=0), np.gradient(p, axis=1))
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    i = np.arange(u.size).reshape(u.shape)[:-1, :-1].ravel()
    j = i + width+1
    faces = np.vstack((np.column_stack((i,j,i+1)), np.column_stack((i+1,j,j+1))))
    fold = np.clip((z.ravel()-.22)/.18, 0, 1)
    bones, weights = one(u.size, (MAT, 1-fold), (MAT+1, fold))
    tone = (.18+.57*grain+.1*np.sin(z*43)).ravel()
    p, n = p.reshape(-1, 3), n.reshape(-1, 3)
    return [loose(p, n, faces, bones, weights, HORN, .55, tone, z.ravel()*11+8),
            loose(p, -n, faces[:, ::-1], bones, weights, HORN, .18, tone+.22)]


# The FBX has five distinct pairs of soles. Coordinates on the right half
# of the animal are measured at 3 cm above the floor in the metre bake.
FEET = [(.148,.265), (.22,.172), (.29,.027), (.226,-.205), (.142,-.312)]
MAT = 1 + 2*len(FEET) + 2


def bind(ob, arm):
    joints = [('root', None, (0, .016, 0), None)]
    vertices = ob.data.vertices
    p = np.empty(len(vertices)*3, np.float32)
    vertices.foreach_get('co', p)
    z, x, y = p.reshape(-1, 3).T.copy()
    x *= -1
    skin = np.zeros((len(x), MAT+2), np.float32)

    def limb(name, pivot, amount):
        skin[:, len(joints)] = amount
        joints.append((name, 'root', np.array(pivot)*LENGTH, None))

    for i, (side, along) in enumerate(FEET):
        for sign, suffix in [(-1,'L'), (1,'R')]:
            d = np.hypot(x-sign*side, z-along)
            weight = np.clip((.063-d)/.024, 0, 1)*np.clip((.084-y)/.041, 0, 1)
            floor = y[weight>.8].min()
            y -= floor*weight
            limb('leg'+str(i)+suffix, (sign*side, .079, along), weight)
    for sign, suffix in [(-1,'L'), (1,'R')]:
        weight = np.clip((z-.323)/.072, 0, 1)*np.clip((.15-y)/.05, 0, 1)
        limb('comb'+suffix, (sign*.068, .096, .337), weight*(sign*x>0))
    skin[:, 0] = 1-skin.sum(1)
    assert skin.min() >= 0
    joints += [('thatch', 'root', (0, .043, 0), None),
               ('rim', 'thatch', (0, .043, .036), None)]
    vertices.foreach_set('co', np.column_stack((x,z,y)).ravel())
    ob.data.update()
    for name, values in [('Code', .72-.22*skin[:, 0]), ('Solid', skin[:, 0])]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.copy())
    return joints, skin


if __name__ == '__main__':
    tripo.pack('Thatchcurl', bind, scale=LENGTH, extras=thatch)
