"""Blender -b -P Tools/Blender/fauna/longhand.py -- path/to/longhand.fbx

Source hp-49028. Follow with far.py -- Longhand=120.
"""
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo


def bind(ob, arm):
    # Lay the fan flat against the wall. Leave the rounded cap inside the bore.
    vertices = ob.data.vertices
    depth, along, height = np.array([v.co[:] for v in vertices]).T
    z = np.interp(along, [-.5, -.45, .43, .5], [-.09, 0, 2.43, 2.5])
    radius = np.interp(z, [0, 2.43], [.04, .01])
    # Fit the two measured half-widths separately, preserving skin relief.
    samples = np.linspace(-.45, .43, 45)
    x, y = .0409-height, depth.copy()
    for axis in (x, y):
        widths = [np.ptp(axis[np.abs(along-s)<.006])/2 for s in samples]
        axis *= radius/np.interp(along, samples, widths)

    # Deepen the four shallow notches between the pads of the webbed fan.
    angle = np.arctan2(x, np.maximum(z-2.444, .001))
    finger = np.clip(angle/.45, -2, 2)
    fan = np.clip((z-2.45)/.025, 0, 1)
    z -= .012*fan*np.sin(np.pi*finger)**4
    x *= 1+.35*fan
    # Bake at triple size so the 6 mm remesh retains the scalloped edge.
    vertices.foreach_set('co', (3*np.column_stack((x,z,y))).astype('f').ravel())
    ob.data.update()
    for name, value in [('Code', .75), ('Solid', 1)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', np.full(len(z), value, 'f'))

    # Blend neighbouring frames along the shaft and across the web. Each
    # pad can fold without a hard boundary where it joins the next one.
    joints, weights = [], []
    pivots = np.linspace(0, 2.45, 12)
    for i, pivot in enumerate(pivots):
        joints.append((f'arm{i}', f'arm{i-1}' if i else None, (0, 0, pivot), None))
        weights.append((1-fan)*np.maximum(0, 1-abs(z.clip(0, pivots[-1])-pivot)/pivots[1]))
    for i in range(5):
        joints.append((f'pad{i}', 'arm11', (0, 0, 2.45), None))
        weights.append(fan*np.maximum(0, 1-abs(finger+2-i)))
    skin = np.column_stack(weights)
    assert np.allclose(skin.sum(1), 1)
    return joints, skin


if __name__ == '__main__':
    tripo.pack('Longhand', bind, scale=1/3)
