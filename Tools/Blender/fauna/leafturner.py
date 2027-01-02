"""Blender -b -P Tools/Blender/fauna/leafturner.py -- Leafturner.fbx

Source hp-4at2t. A metre long here, .02 m in the game (FaunaBuildLeafturner.cs).
Follow with far.py -- Leafturner=90, then python3 Tools/Blender/fauna/leafturner_shell.py.
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import GLOBE, loose, one, strip
from pocketbill import ball, outward, ramp

# LeafturnerMotion reads the joints in this order.
JOINTS = [('root', None, (0, .17, 0), None), ('tail0', 'root', (0, .17, -.13), None), ('tail1', 'tail0', (0, .14, -.30), None),
          ('chest', 'root', (0, .16, .11), None), ('head', 'chest', (0, .155, .265), None),
          ('feelerL', 'head', (-.045, .162, .383), None), ('feelerR', 'head', (.050, .160, .383), None)]
BODY = len(JOINTS)
# Hip and knee, across and ahead, and the claw, from sections of the source. It grew
# fifteen legs on the left and thirteen on the right, and they keep their places.
HIP, KNEE = .142, .070
LEGS = [
    ((-.044, -.348), (-.052, -.452), (-.052, -.468)), ((-.071, -.328), (-.113, -.412), (-.123, -.427)),
    ((-.092, -.299), (-.158, -.362), (-.179, -.373)), ((-.109, -.248), (-.200, -.298), (-.224, -.303)),
    ((-.125, -.184), (-.223, -.234), (-.246, -.238)), ((-.134, -.126), (-.231, -.168), (-.254, -.182)),
    ((-.142, -.082), (-.240, -.089), (-.252, -.119)), ((-.142, -.052), (-.237, -.052), (-.263, -.062)),
    ((-.141, -.020), (-.235, .012), (-.258, .029)), ((-.140, .038), (-.234, .073), (-.251, .070)),
    ((-.130, .100), (-.227, .125), (-.242, .127)), ((-.123, .151), (-.200, .188), (-.212, .190)),
    ((-.107, .200), (-.169, .244), (-.183, .257)), ((-.095, .227), (-.144, .279), (-.156, .304)),
    ((-.070, .254), (-.121, .317), (-.121, .356)),
    ((.109, -.361), (.126, -.416), (.126, -.433)), ((.118, -.327), (.193, -.389), (.196, -.398)),
    ((.128, -.267), (.213, -.311), (.236, -.311)), ((.146, -.201), (.220, -.243), (.246, -.248)),
    ((.135, -.133), (.230, -.163), (.258, -.166)), ((.137, -.067), (.234, -.091), (.265, -.090)),
    ((.138, -.013), (.235, -.029), (.260, -.023)), ((.121, .043), (.235, .035), (.259, .040)),
    ((.121, .095), (.228, .092), (.256, .106)), ((.125, .126), (.203, .166), (.222, .196)),
    ((.103, .185), (.179, .229), (.199, .266)), ((.097, .218), (.152, .275), (.168, .315)),
    ((.074, .244), (.126, .313), (.131, .356))]
for i, (hip, knee, claw) in enumerate(LEGS):
    side = 'L' if claw[0] < 0 else 'R'
    parent = 'chest' if hip[1] > .11 else 'root' if hip[1] > -.13 else 'tail0'
    for part, (x, z), y in [('Upper', hip, HIP), ('Fore', knee, KNEE), ('Hoof', claw, 0)]:
        JOINTS.append((f'leg{i}{part}{side}', parent, (x, y, z), None))
        parent = JOINTS[-1][0]
NAMES = [j[0] for j in JOINTS]
EYES = [(-1, (-.125, .144, .363)), (1, (.142, .143, .349))]
eyes = []


def apart(p, a, b):
    """Distance of each point from a line, and how far along the line it lies."""
    t = np.clip((p-a) @ (b-a)/((b-a) @ (b-a)), 0, 1)
    return np.linalg.norm(p-a-t[:, None]*(b-a), axis=1), t


def wetter():
    """The source came out as white as paper and burns out in the sun. The picture that
    Robert approved shows damp, half clear shell with darker rims."""
    image, = [i for i in bpy.data.images if 'basecolor' in i.name]
    pixels = np.empty(len(image.pixels), np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(-1, 4)[:, :3]
    rgb[:] = .80*rgb**1.35
    image.pixels.foreach_set(pixels)
    image.update()


def bind(ob, _):
    wetter()
    vertices = ob.data.vertices
    x, z, y = np.array([v.co[:] for v in vertices]).T
    p = np.column_stack((x, y, z))
    skin = np.zeros((len(x), len(JOINTS)))

    # Each leg owns what lies along it, up to where it goes under the shell.
    gap, thigh = np.empty((len(LEGS), len(x))), np.empty((len(LEGS), len(x)))
    for i, (hip, knee, claw) in enumerate(LEGS):
        hip, knee, claw = (np.array((q[0], h, q[1])) for q, h in ((hip, HIP), (knee, KNEE), (claw, 0)))
        upper, along = apart(p, hip, knee)
        gap[i], thigh[i] = np.minimum(upper, apart(p, knee, claw)[0]), along
    near = gap.argmin(0)
    row = np.arange(len(x))
    reach = np.where(y < .085, .052, .034)
    leg = ramp(gap[near, row], reach, .8*reach)*np.where(y > KNEE+.01, ramp(thigh[near, row], .25, .62), 1)
    leg *= ramp(y, .135, .112)
    for i in range(len(LEGS)):
        mine = leg*(near == i)
        # The source stands unevenly. Bring every claw to the ground.
        low = mine > .9
        y -= mine*ramp(y, .10, .02)*y[low].min()
        fore, hoof = ramp(y, KNEE+.014, KNEE-.014), ramp(y, .034, .016)
        skin[:, BODY+3*i:BODY+3*i+3] = mine[:, None]*np.column_stack((1-fore, fore-hoof, hoof))
        print('leg', i, low.sum(), 'claw', p[low][p[low][:, 1].argmin()].round(3))

    # Rims of the plates lean back as they rise. A bend falls between two plates.
    trunk = 1-leg
    ahead = z-.64*np.maximum(0, y-.167)
    head = ramp(ahead-.07*ramp(y, .15, .11), .215, .255)
    chest = ramp(ahead, .03, .13)
    tail0, tail1 = ramp(ahead, -.13, -.23), ramp(ahead, -.29, -.38)
    # The feelers rise from the face and hang free above the scoop.
    over = y-np.interp(z, (.375, .39, .405, .42, .50), (.190, .155, .135, .112, .085))
    feeler = (over > 0)*ramp(z, .376, .398)
    for name, amount in [('root', (1-chest)*(1-tail0)), ('tail0', tail0-tail1), ('tail1', tail1), ('chest', chest-head),
                         ('head', head*(1-feeler)), ('feelerL', feeler*(x < 0)), ('feelerR', feeler*(x >= 0))]:
        skin[:, NAMES.index(name)] += trunk*amount
    skin = np.maximum(skin, 0)
    assert np.allclose(skin.sum(1), 1, atol=1e-4), skin.sum(1).min()

    # A wet globe over each painted eye.
    normals = np.array([v.normal[:] for v in vertices])[:, [0, 2, 1]]
    for sign, at in EYES:
        close = np.linalg.norm(p-at, axis=1) < .014
        out = normals[close].mean(0)
        out /= np.linalg.norm(out)
        eyes.append((sign, p[close].mean(0), out))
        print('eye', sign, close.sum(), p[close].mean(0).round(3), out.round(2))

    vertices.foreach_set('co', np.column_stack((x, z, y)).astype('f').ravel())
    ob.data.update()
    # Pearl on the plates and the scoop. Skin that lets light through on legs and feelers.
    soft = np.maximum(leg, trunk*feeler)
    soft = np.maximum(soft, trunk*ramp(y, .105, .092)*ramp(z, .34, .31))
    for name, values in [('Code', .5+.25*soft), ('Solid', 1-leg)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return JOINTS, skin


def extras(level):
    parts = []
    size = .016
    rows, sides = ((8, 18), (5, 10), (3, 6), (3, 5))[level]
    for sign, surface, out in eyes:
        front, i, j, _ = ball(rows, sides, 1.25)
        along = np.array((0, 0, 1.))-out*out[2]
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)*-sign
        rise *= np.sign(rise[1])
        d = front[:, None]*out+i[:, None]*along+j[:, None]*rise
        parts.append(loose(surface-out*(size-.004)+size*d, d, outward(strip(rows, sides), d),
                           *one(len(d), (NAMES.index('head'), 1)), GLOBE, i/.8, j/.8))
    return parts


if __name__ == '__main__':
    tripo.pack('Leafturner', bind, extras, voxel=.005, apart=('feelerL', 'feelerR'), faces=12000, ratios=(1, .27, .09, .035))
