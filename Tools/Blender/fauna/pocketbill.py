"""Blender -b -P Tools/Blender/fauna/pocketbill.py -- Tripo.fbx

Source hp-weqpt. A metre from bill to tail here, .17 m in the game (FaunaBuildPocketbill.cs).
Follow with far.py -- Pocketbill=150.
"""
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import GLOBE, HORN, loose, one, strip

# Right side, measured on the source. The knee hides inside the round thigh.
HIP, KNEE, ANKLE, TOES = (.130, .330, -.170), (.150, .235, -.020), (.148, .125, -.100), (.155, .030, -.030)
NUT, EYE = (0, .322, .420), (.419, .329)
JOINTS = [('root', None, (0, .33, -.13), None), ('head', 'root', (0, .37, .13), None),
          ('jaw', 'head', (0, .366, .350), None), ('nut', 'jaw', NUT, None), ('tail', 'root', (0, .26, -.33), None),
          ('plumeL', 'head', (-.045, .476, .246), None), ('plumeR', 'head', (.045, .476, .246), None)]
BODY = len(JOINTS)
for suffix, sign in [('L', -1), ('R', 1)]:
    parent = 'root'
    for part, (x, y, z) in [('Upper', HIP), ('Fore', KNEE), ('Cannon', ANKLE), ('Hoof', TOES)]:
        JOINTS.append(('rear'+part+suffix, parent, (sign*x, y, z), None))
        parent = JOINTS[-1][0]
NAMES = [j[0] for j in JOINTS]
eyes = []


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def plumes(ob, y, z):
    """Follow two plumes on each side from their tips, which rise above the back, to the brow.
    They are the only thin parts up here: a line into the skin soon comes out on the other side."""
    mesh = ob.data
    edge = np.empty(len(mesh.edges)*2, np.int32)
    mesh.edges.foreach_get('vertices', edge)
    a, b = edge.reshape(-1, 2).T
    upper = (z > .02) & (z < .262) & (y > .455)
    tips = (y > .55) & (z > .05)
    thin = tips.copy()
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [f.vertices for f in mesh.polygons])
    for i in np.flatnonzero(upper):
        v = mesh.vertices[i]
        far = tree.ray_cast(v.co-v.normal*.0008, -v.normal, .04)[3]
        thin[i] |= far is not None

    def grow(some, within):
        out = some.copy()
        out[a] |= some[b]
        out[b] |= some[a]
        return some | out & within
    # Close gaps of two vertices, then keep what hangs together with a tip.
    may = grow(grow(thin, upper), upper)
    found = tips
    count = 0
    while found.sum() > count:
        count = found.sum()
        found = grow(found, may)
    print('plume vertices', count, 'z', z[found].min().round(3), z[found].max().round(3))
    return found*ramp(z, .262, .232)


def greener():
    """The source came out greyer than the sketch Robert chose. Lift only what is green."""
    image, = [i for i in bpy.data.images if 'basecolor' in i.name]
    pixels = np.empty(len(image.pixels), np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(-1, 4)[:, :3]
    green = ramp(rgb[:, 1]-rgb[:, 0], -.005, .03)[:, None]
    grey = rgb.mean(1, keepdims=True)
    rgb += green*(np.clip((grey+(rgb-grey)*1.5)*(.92, 1.05, 1.07), 0, 1)-rgb)
    image.pixels.foreach_set(pixels)
    image.update()


def bind(ob, arm):
    greener()
    vertices = ob.data.vertices
    z, left, y = np.array([v.co[:] for v in vertices]).T
    x = -left
    across = abs(x)
    head = ramp(z, .03, .22)
    # The bill begins at the corner of the mouth. Its gape runs between the two halves.
    gape = .366-.45*(z-.350)
    jaw = ramp(z, .338, .366)*ramp(y-gape, .006, -.006)
    tail = ramp(z, -.31, -.405)*ramp(y, .34, .28)
    low = ramp(y, .152, .138)
    leg = ramp(y, .43, .27)*ramp(across, .08, .17)*ramp(z, -.31, -.21)*ramp(z, .12, .03)
    leg = np.maximum(leg, ramp(y, .215, .185)*ramp(across, .075, .115)*ramp(z, -.26, -.22)*ramp(z, .10, .05))
    leg = np.maximum(leg, low)
    head *= 1-low
    leg *= 1-head
    tail *= 1-low
    # They lie over the back, yet all of a plume belongs to the head.
    crest = plumes(ob, y, z)
    head, leg, tail = head*(1-crest), leg*(1-crest), tail*(1-crest)
    trunk = 1-head-leg-tail-crest
    skin = np.zeros((len(x), len(JOINTS)))
    skin[:, 0], skin[:, 4] = trunk, tail
    skin[:, 2] = head*jaw
    for i, side in [(5, x < 0), (6, x >= 0)]:
        skin[:, i] = crest*side
    skin[:, 1] = head-skin[:, 2]
    shin, tarsus, foot = ramp(y, .235, .165), ramp(y, .147, .103), ramp(y, .052, .026)
    parts = np.column_stack((1-shin, shin-tarsus, tarsus-foot, foot))
    for i, side in [(BODY, x < 0), (BODY+4, x >= 0)]:
        y -= side*low*y[side].min()
        skin[:, i:i+4] = (leg*side)[:, None]*parts
    assert np.allclose(skin.sum(1), 1) and skin.min() > -1e-6
    bill = ramp(z, .343, .360)*np.maximum(jaw, ramp(y-gape-.93*(z-.350), .008, -.008))
    code = 1-.25*ramp(y, .175, .155)*leg-.5*bill

    # The painted eyes are flat in the light. Set a wet globe over each.
    p = np.column_stack((x, y, z))
    normals = np.array([v.normal[:] for v in vertices])
    for sign in (-1, 1):
        near = (np.hypot(y-EYE[0], z-EYE[1]) < .008) & (x*sign > 0)
        surface = p[near][np.argmax(x[near]*sign)]
        # Normals are still in the axes of the source.
        n = normals[near].mean(0)
        out = np.array((-n[1], n[2], n[0]))/np.linalg.norm(n)
        eyes.append((sign, surface, out))
        print('eye', sign, surface.round(3), out.round(2))

    vertices.foreach_set('co', np.column_stack((x, z, y)).astype('f').ravel())
    ob.data.update()
    for name, values in [('Code', code), ('Solid', np.ones_like(x))]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return JOINTS, skin


def charcoal(hide):
    # Both jaws bake at .50, the feet at .75. Follow the horn blend in FaunaRig.
    code = hide[..., 3]
    bill = (code > .2) & (code < .68)
    rgb = hide[bill, :3]
    # Keep the warmer pouch and cooler upper ridge visible through the charcoal.
    horn = rgb*.16 + np.array((13, 16, 17))/255 + rgb[:, 2:3]*(0, 0, .14)
    hide[bill, :3] = rgb + ramp(code[bill], .68, .55)[:, None]*(horn-rgb)


def ball(rows, sides, end):
    a = np.linspace(.001, end, rows)[:, None]
    t = np.linspace(0, 2*np.pi, sides, endpoint=False)[None]
    return (np.cos(a)*np.ones_like(t)).ravel(), (np.sin(a)*np.cos(t)).ravel(), (np.sin(a)*np.sin(t)).ravel(), t


def extras(level):
    parts = []
    size = .0195
    rows, sides = ((8, 18), (5, 10), (3, 6), (3, 5))[level]
    for sign, surface, out in eyes:
        front, i, j, _ = ball(rows, sides, 1.25)
        along = np.array((0, 0, 1.))-out*out[2]
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)*-sign
        rise *= np.sign(rise[1])
        d = front[:, None]*out+i[:, None]*along+j[:, None]*rise
        faces = outward(strip(rows, sides), d)
        parts.append(loose(surface-out*(size-.002)+size*d, d, faces, *one(len(d), (NAMES.index('head'), 1)), GLOBE, i/.8, j/.8))
    # One Keepnut with nine lengthwise ribs, pointing out of the pouch.
    rows, sides = ((13, 54), (9, 27), (5, 9), (4, 6))[level]
    front, i, j, t = ball(rows, sides, np.pi-.001)
    around = np.broadcast_to(t, (rows, sides)).ravel()
    deep = np.hypot(i, j)*(level < 2)
    ribs = np.cos(9*around)*deep
    d = np.column_stack((i, j, front))
    p = d*(.034, .034, .050)*(1+.05*ribs)[:, None]
    # The flanks of the ribs face sideways, which is what the light shows.
    n = (d+(.45*np.sin(9*around)*deep)[:, None]*np.column_stack((-np.sin(around), np.cos(around), 0*around)))/(.034, .034, .050)
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    dip = np.radians(24)
    turn = np.array(((1, 0, 0), (0, np.cos(dip), -np.sin(dip)), (0, np.sin(dip), np.cos(dip))))
    faces = outward(strip(rows, sides), d)
    parts.append(loose(p@turn.T+NUT, n@turn.T, faces, *one(len(d), (NAMES.index('nut'), 1)), HORN,
                       .55+.45*front, .42-.42*ribs))
    return parts


def outward(faces, d):
    # As horn() does: the cross product of a face the game draws points out.
    a, b, c = d[faces[len(faces)//2]]
    return faces if np.dot(np.cross(b-a, c-a), a+b+c) > 0 else faces[:, ::-1]


if __name__ == '__main__':
    tripo.pack('Pocketbill', bind, extras, voxel=.004, apart=('plumeL', 'plumeR'), tint=charcoal)
