"""Blender -b -P Tools/Blender/fauna/tuftling.py -- Tripo.fbx

Source hp-vmrwx. A metre from bill to rump here, .18 m in the game (FaunaBuildTuftling.cs).
Follow with far.py -- Tuftling=150.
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

# It has no neck. The front of the ball turns about the middle of the ball, so the
# outline stays round. TuftlingMotion knows the joints by this order.
FOOT, EYE = (.165, .075, .03), (.095, .614)
JOINTS = [('root', None, (0, .42, -.03), None), ('head', 'root', (0, .50, .02), None),
          ('jaw', 'head', (0, .575, .385), None), ('crest', 'head', (0, .74, .12), None),
          ('rearHoofL', 'root', (-FOOT[0], *FOOT[1:]), None), ('rearHoofR', 'root', FOOT, None)]
NAMES = [j[0] for j in JOINTS]
eyes = []


def greyer():
    """The source came out browner than the grey wool in the picture Robert chose."""
    image, = [i for i in bpy.data.images if 'basecolor' in i.name]
    pixels = np.empty(len(image.pixels), np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(-1, 4)[:, :3]
    grey = rgb.mean(1, keepdims=True)
    print('source colour', rgb.mean(0).round(3), np.percentile(grey, (5, 50, 95)).round(3))
    # Bill, eyes and tongue keep theirs.
    wool = ramp(grey, .20, .34)*ramp(rgb[:, :1]-rgb[:, 1:2], .16, .10)
    rgb += wool*(np.clip((.5+(grey-.55)*1.12+(rgb-grey)*.6)*(.985, 1, 1.03), 0, .92)-rgb)
    image.pixels.foreach_set(pixels)
    image.update()


def bind(ob, arm):
    greyer()
    vertices = ob.data.vertices
    back, x, y = np.array([v.co[:] for v in vertices]).T
    z = -back
    across = abs(x)
    head = ramp(z+.5*(y-.58), -.08, .24)*ramp(y, .24, .46)
    gape = .572+.18*(z-.41)
    beak = ramp(z, .395, .425)*ramp(across, .085, .07)*ramp(y, .500, .522)
    jaw = beak*ramp(y-gape, .005, -.005)
    crest = ramp(y, .70, .93)*ramp(z, -.30, -.12)
    # The soles and what stands on them. The wool over the ankles stretches with the leg.
    r = np.hypot((across-.168)/.155, (z-.075)/.165)
    foot = np.maximum(ramp(y, .135, .080)*ramp(r, 1.25, 1.05), ramp(y, .030, .015)*ramp(across, .015, .035))
    head, crest = head*(1-foot), crest*(1-foot)
    skin = np.zeros((len(x), len(JOINTS)))
    skin[:, 2] = head*jaw
    skin[:, 3] = head*(1-jaw)*crest
    skin[:, 1] = head*(1-jaw)*(1-crest)
    for i, side in [(4, x < 0), (5, x >= 0)]:
        skin[:, i] = foot*side
    skin[:, 0] = 1-skin.sum(1)
    assert np.allclose(skin.sum(1), 1) and skin.min() > -1e-6
    code = 1-.5*beak

    p = np.column_stack((x, y, z))
    normals = np.array([v.normal[:] for v in vertices])
    for sign in (-1, 1):
        near = (np.hypot(x-sign*EYE[0], y-EYE[1]) < .012) & (z > .25)
        surface = p[near][np.argmax(z[near])]
        n = normals[near].mean(0)
        out = np.array((n[1], n[2], -n[0]))/np.linalg.norm(n)
        eyes.append((sign, surface, out))
        print('eye', sign, surface.round(3), out.round(2))

    # pack() turns Blender's axes into the game's: right, forward, up.
    vertices.foreach_set('co', np.column_stack((x, z, y)).astype('f').ravel())
    ob.data.update()
    for name, values in [('Code', code), ('Solid', np.ones_like(x))]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return JOINTS, skin


def extras(level):
    # The sculpted eyes are flat in the light. A wet globe over each.
    parts = []
    size = .036
    rows, sides = ((8, 18), (5, 10), (3, 6), (3, 5))[level]
    for sign, surface, out in eyes:
        front, i, j, _ = ball(rows, sides, 1.35)
        along = np.array((0, 0, 1.))-out*out[2]
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)
        rise *= np.sign(rise[1])
        d = front[:, None]*out+i[:, None]*along+j[:, None]*rise
        faces = outward(strip(rows, sides), d)
        parts.append(loose(surface-out*(size-.011)+size*d, d, faces, *one(len(d), (NAMES.index('head'), 1)), GLOBE, i/.8, j/.8))
    return parts


if __name__ == '__main__':
    tripo.pack('Tuftling', bind, extras, voxel=.005, faces=9000)
