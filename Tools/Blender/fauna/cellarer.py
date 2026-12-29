"""Blender -b -P Tools/Blender/fauna/cellarer.py -- cellarer.fbx
Source hp-r5nue. Follow with far.py -- Cellarer=150.
"""
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def bind(ob, arm):
    vertices = ob.data.vertices
    along, side, height = np.array([v.co[:] for v in vertices]).T
    side = -side
    # Front is +X in the FBX. Keep the disc 7 cm wide as the hips widen to 15.
    x = side*np.interp(along, [.18, .35], [.57, .41])
    y, z = height*.367, along*.38
    joints = [('root', None, (0, .066, 0), None),
              ('spine', 'root', (0, .066, 0), None),
              ('head', 'spine', (0, .073, .114), None),
              ('jaw', 'head', (0, .062, .153), None),
              ('tail', 'root', (0, .062, -.11), None)]
    # Each row has a clear gap to the next below the belly. Fade into
    # the shoulder above it, keeping the soles and blades together.
    limbs = []
    for row, mask, hip, knee, ankle in [
        ('front', along>.19, (.048,.061,.101), (.062,.034,.104), (.063,.009,.127)),
        ('middle', (along<=.19)&(along>-.09), (.069,.051,.028), (.095,.029,.008), (.094,.007,.014)),
        ('rear', along<=-.09, (.068,.054,-.057), (.102,.029,-.08), (.105,.007,-.09))
    ]:
        arm_row = row == 'front'
        inside = .055 if arm_row else .095
        limb = mask*np.maximum(ramp(height,.09,.063),
                               ramp(abs(side),inside,inside+.035)*ramp(height,.19,.089))
        for sign, suffix in [(-1,'L'), (1,'R')]:
            weight = limb*(side*sign>0)
            y -= weight*y[weight>.99].min()
            # Spread the walking legs beyond the belly without stretching toes.
            if arm_row:
                x += weight*(sign*.063+(side-sign*.122)*.32-x)
            else:
                x += weight*sign*.029
            upper = ramp(y,knee[1]-.012,knee[1]+.012)
            foot = ramp(y,.022,.008)
            parent = 'root' if row=='rear' else 'spine'
            for part, p, amount in [('Upper',hip,upper), ('Fore',knee,(1-upper)*(1-foot)),
                                    ('Hoof',ankle,(1-upper)*foot)]:
                name = row+part+suffix
                joints.append((name, parent, (sign*p[0],p[1],p[2]), None))
                limbs.append(weight*amount)
                parent = name

    trunk = 1-sum(limbs)
    chest = ramp(along,-.15,.14)
    head = ramp(along,.235,.353)
    jaw = ramp(height,.177,.157)*ramp(along,.382,.457)
    tail = ramp(along,-.205,-.365)
    body = [1-chest-tail, chest-head, head-jaw, jaw, tail]
    skin = np.column_stack([trunk*w for w in body]+limbs)
    assert np.allclose(skin.sum(1), 1) and skin.min()>-1e-6
    vertices.foreach_set('co', (3*np.column_stack((x,z,y))).astype('f').ravel())
    ob.data.update()
    for name, values in [('Code', .5+.5*ramp(height,.16,.23)), ('Solid', trunk)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return joints, skin


if __name__ == '__main__':
    tripo.pack('Cellarer', bind, scale=1/3)
