"""Blender -b -P Tools/Blender/fauna/thimbleback.py -- path/to/thimbleback.fbx

hp-01a3v. Bind the unrigged Tripo mesh at metre scale. Follow with far.py -- Thimbleback=96.
"""
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import horn

# Hip, knee and ankle from horizontal sections. The middle feet stand wide
# to support the dome when the opposite front and back feet lift.
LEGS = [
    ('front', (.115, .150, .240), (.151, .090, .208), (.132, .035, .255)),
    ('middle', (.155, .145, .015), (.208, .092, -.035), (.206, .033, -.014)),
    ('rear', (.095, .142, -.243), (.135, .077, -.292), (.119, .032, -.277)),
]
GRIP = (0, .192, .475)


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def bind(ob, arm):
    joints = [('root', None, (0, .2, 0), None),
              ('head', 'root', (0, .205, .235), None),
              ('jaw', 'head', (0, .195, .365), None),
              ('sedge', 'head', GRIP, None)]
    z, side, y = np.array([v.co[:] for v in ob.data.vertices]).T
    x = -side
    skin = np.zeros((len(x), len(joints)+18))
    for row, hip, knee, ankle in LEGS:
        for suffix, sign in [('L', -1), ('R', 1)]:
            parent = 'root'
            index = len(joints)
            for part, (a, b, c) in [('Upper', hip), ('Fore', knee), ('Hoof', ankle)]:
                name = row + part + suffix
                joints.append((name, parent, (sign*a, b, c), None))
                parent = name
            # Fade into the flank above the sole, clear of the low belly.
            edge = ramp(sign*x, knee[0]-.085, knee[0]-.024)
            limb = ramp(abs(z-ankle[2]), .115, .068)*ramp(sign*x, .02, .06)
            limb *= ramp(y, .094+.062*edge, .067+.025*edge)
            y -= y[limb > .9].min()*limb
            upper = ramp(y, knee[1]-.025, knee[1]+.033)
            foot = ramp(y, ankle[1]+.018, ankle[1]-.009)
            skin[:, index:index+3] = limb[:, None]*np.column_stack((upper, 1-upper-foot, foot))
    trunk = 1-skin.sum(1)
    head = trunk*ramp(z, .185, .325)
    jaw = head*ramp(z, .36, .44)*ramp(y, .198, .18)
    skin[:, 0], skin[:, 1], skin[:, 2] = trunk-head, head-jaw, jaw
    ob.data.vertices.foreach_set('co', np.column_stack((x, z, y)).astype('f').ravel())
    ob.data.update()
    for name, data in [('Code', .75-.25*ramp(y, .24, .34)*ramp(z, .14, 0)), ('Solid', trunk)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', data.astype('f'))
    return joints, skin


def sedge(level):
    # One flattened, tapering blade held between the lips.
    return [horn([GRIP, (.012, .182, .56), (.052, .132, .67), (.065, .048, .79),
                  (.043, .025, .88)], [.008, .009, .008, .005, .0005], 3, level,
                 squash=2.8, sides=8, fine=3)]


if __name__ == '__main__':
    tripo.pack('Thimbleback', bind, sedge)
