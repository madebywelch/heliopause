"""Blender -b -P Tools/Blender/fauna/hemling.py -- store.noindex/evidence/hp-sdkjh/hemling.fbx
Follow with far.py -- Hemling=30.
"""
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo

LENGTH = .16


def bind(ob, arm):
    # The feelers project from +X. Bake at metre scale with the soles at zero.
    vertices = ob.data.vertices
    p = np.empty(len(vertices)*3, np.float32)
    vertices.foreach_get('co', p)
    z, x, y = p.reshape(-1, 3).T.copy()
    x *= -(.10/LENGTH)/np.ptp(x)
    y *= (.04/LENGTH)/np.ptp(y)
    vertices.foreach_set('co', np.column_stack((x,z,y)).ravel())
    ob.data.update()

    # Five successive groups on each side of the fringe. Keep the cap rigid
    # as the soft rim draws in. The two feelers extend beyond the front feet.
    rim = np.clip((.085-y)/.023, 0, 1)
    feeler = rim*np.clip((z-.404)/.045, 0, 1)
    joints = [('root', None, (0, 0, 0), None)]
    weights = [1-rim]
    row = np.clip((.36-z)/.18, 0, 4)
    for i in range(5):
        for sign, side in [(-1,'L'), (1,'R')]:
            joints.append(('leg'+str(i)+side, 'root', (0, 0, 0), None))
            weights.append((rim-feeler)*np.maximum(0, 1-abs(row-i))*((x<0)==(sign<0)))
    for sign, side in [(-1,'L'), (1,'R')]:
        joints.append(('feeler'+side, 'root', (sign*.013, .008, .064), None))
        weights.append(feeler*((x<0)==(sign<0)))
    for name, values in [('Code', .50+.24*rim), ('Solid', 1-rim)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.copy())
    return joints, np.column_stack(weights)


if __name__ == '__main__':
    tripo.pack('Hemling', bind, scale=LENGTH, ratios=(.25, .15, .034, .014))
