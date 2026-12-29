"""Blender -b -P Tools/Blender/fauna/dewneck.py -- dewneck.fbx

Source hp-mfjdi. Follow with far.py -- Dewneck=150.
"""
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo


def bind(ob, arm):
    vertices = ob.data.vertices
    depth, side, height = np.array([v.co[:] for v in vertices]).T
    # The reference is upright. Lay it along game +Z for the wet muzzle mask.
    # Fit the oval cross sections while retaining the grooves between rings.
    z = np.interp(height, [0, .96, 1], [-.02, .9, .935])
    # The hanging ribbons overlap the final neck sections in height.
    # Measure only the shaft or their span pinches it shut at the tip.
    samples = np.linspace(.03, .93, 31)
    radius = np.interp(z, [0, .9], [.0275, .013])
    distance = np.abs(side)
    ribbon = np.clip((distance-.024)/.012, 0, 1)*(height > .9)
    shaft = (height < .9) | (distance < .018)
    x, y = side.copy(), depth.copy()
    for axis, ratio in [(x, 1), (y, .8)]:
        widths = [np.ptp(axis[shaft & (np.abs(height-s)<.005)])/2 for s in samples]
        axis *= ratio*radius/np.interp(height, samples, widths)

    # Front and rear relief left two skins on each ribbon. Close the gap
    # within a voxel, keeping a wavy 4 mm edge and a 35 mm broad face.
    x += ribbon*(side*.84-x)
    y += ribbon*(.002*depth/.045-y)
    z += ribbon*(.9+height-np.interp(distance, [.025,.07,.13,.17,.202],
                                    [.964,.952,.954,.949,.917])-z)
    vertices.foreach_set('co', (4*np.column_stack((x,z,y))).astype('f').ravel())
    ob.data.update()
    for name, value in [('Code', .5+.25*ribbon), ('Solid', np.ones_like(z))]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', value.astype('f'))

    joints, weights = [], []
    valve = (1-ribbon)*np.clip((height-.956)/.023, 0, 1)
    for i in range(31):
        joints.append((f'neck{i}', f'neck{i-1}' if i else None, (0, 0, i*.03), None))
        weights.append((1-valve-ribbon)*np.maximum(0, 1-abs(z.clip(0, .9)/.03-i)))
    for sign, label in [(-1, 'left'), (1, 'right')]:
        mask = (side*sign >= 0) if sign > 0 else (side < 0)
        joints.append((label+'Valve', 'neck30', (0, 0, .9), None))
        weights.append(mask*valve)
        for i in range(6):
            joints.append((label+str(i), label+str(i-1) if i else 'neck30', (sign*i*.03, 0, .9), None))
            weights.append(mask*ribbon*np.maximum(0, 1-abs(np.minimum(abs(x)/.03, 5)-i)))
    skin = np.column_stack(weights)
    assert np.allclose(skin.sum(1), 1)
    return joints, skin


if __name__ == '__main__':
    tripo.pack('Dewneck', bind, scale=.25)
