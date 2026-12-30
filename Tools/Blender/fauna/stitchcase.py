"""blender -b -P Tools/Blender/fauna/stitchcase.py -- Stitchcase.fbx case.fbx

Sources hp-vwlqx. The larva is a metre long here, .03 m in the game (FaunaBuildStitchcase.cs),
and its case 1.85 m. Follow with far.py -- Stitchcase=90.
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import GLOBE, HORN, loose, one, strip
from pocketbill import ball, outward, ramp

CASE, MOUTH = 1.85, -.13  # Its length, and where it opens
APART = 4  # Metres between the two while they are remeshed and baked
EYE = (.105, .195, .347)
PLANK = (.150, .034, .017)  # Half the length, height and depth of a cut strip
# StitchcaseMotion reads the joints in this order. The rest pose of a leg is that of the source.
JOINTS = [('root', None, (0, .19, -.02), None), ('head', 'root', (0, .20, .10), None),
          ('jawL', 'head', (-.062, .128, .368), None), ('jawR', 'head', (.062, .128, .368), None),
          ('plumeL', 'head', (-.105, .255, .310), None), ('plumeR', 'head', (.105, .255, .310), None),
          ('tail0', 'root', (0, .235, -.11), None), ('tail1', 'tail0', (0, .235, -.31), None),
          ('case', None, (0, 0, MOUTH-CASE), None), ('strip', None, (0, 0, 0), None), ('silk', None, (0, 0, 0), None)]
LEGS = {'front': ('Front', (.130, .140, .140), (.240, .108, .300), (.280, .052, .410), (.3209, 0, .519)),
        'middle': ('Middle', (.150, .130, .025), (.320, .145, .050), (.400, .054, .128), (.5056, 0, .2064)),
        'rear': ('Rear', (.150, .140, -.108), (.320, .190, -.240), (.410, .103, -.202), (.5121, .0445, -.1448))}
SOURCE = {'Head': 'head', 'Thorax': 'root', 'Abdomen': 'tail0', 'Tip': 'tail1'}
for limb, (title, *points) in LEGS.items():
    for suffix, sign in [('L', -1), ('R', 1)]:
        parent = 'root'
        for part, bone, (x, y, z) in zip(('Upper', 'Fore', 'Hoof'), ('Upper', 'Lower', 'Foot'), points):
            JOINTS.append((limb+part+suffix, parent, (sign*x, y, z), None))
            parent = JOINTS[-1][0]
            SOURCE[f'{title}{bone}.{suffix}'] = parent
NAMES = [j[0] for j in JOINTS]
eyes = []


def colours(mesh):
    """What the painting shows at each vertex."""
    image, = [i for i in bpy.data.images if i.name == 'atlas_basecolor']
    w, h = image.size
    pixels = np.empty(w*h*4, np.float32)
    image.pixels.foreach_get(pixels)
    corner, uv = np.empty(len(mesh.loops), np.int32), np.empty(len(mesh.loops)*2, np.float32)
    mesh.loops.foreach_get('vertex_index', corner)
    mesh.uv_layers[0].uv.foreach_get('vector', uv)
    at = np.zeros((len(mesh.vertices), 2))
    at[corner] = uv.reshape(-1, 2)
    return pixels.reshape(h, w, 4)[np.clip((at[:, 1]*h).astype(int), 0, h-1), np.clip((at[:, 0]*w).astype(int), 0, w-1), :3]


def patch(mesh, some):
    """The largest piece of skin among these vertices, without specks of the same colour elsewhere."""
    edge = np.empty(len(mesh.edges)*2, np.int32)
    mesh.edges.foreach_get('vertices', edge)
    a, b = edge.reshape(-1, 2).T
    keep = some[a] & some[b]
    a, b = a[keep], b[keep]
    label = np.arange(len(some))
    while True:
        new = label.copy()
        np.minimum.at(new, a, label[b])
        np.minimum.at(new, b, label[a])
        new = new[new]
        if np.array_equal(new, label):
            break
        label = new
    return some & (label == np.bincount(label[some]).argmax())


def bind(ob, _):
    mesh = ob.data
    count = len(mesh.vertices)
    source = np.empty(count, np.int32)
    mesh.attributes['Source'].data.foreach_get('value', source)
    case = source == 1
    z, left, y = np.array([v.co[:] for v in mesh.vertices]).T
    x = -left
    skin = np.zeros((count, len(JOINTS)))
    index = {g.index: NAMES.index(SOURCE[g.name]) for g in ob.vertex_groups if g.name in SOURCE}
    for v in mesh.vertices:
        for g in v.groups:
            if g.group in index:
                skin[v.index, index[g.group]] += g.weight
    skin[case] = 0
    skin[case, NAMES.index('case')] = 1
    print('loose', (skin.sum(1) < .5).sum())
    skin /= skin.sum(1, keepdims=True)

    tint = colours(mesh)
    r, g, b = tint.T
    head = NAMES.index('head')
    def take(name, amount):
        amount = amount*(skin[:, head] > .4)
        skin[:] *= (1-amount)[:, None]
        skin[:, NAMES.index(name)] += amount
    cream = ~case & (tint.min(1) > .28) & (r-b < .35) & (z > .07) & (y > .22) & (abs(x) > .03)
    orange = ~case & (r > .3) & (b < .5*r) & (z > .34) & (y < .15) & (abs(x) < .1)
    for suffix, side in [('L', x < 0), ('R', x >= 0)]:
        plume = patch(mesh, cream & side)
        jaw = patch(mesh, orange & side & (abs(x) > .012))
        print('plume', plume.sum(), z[plume].min().round(3), z[plume].max().round(3), 'jaw', jaw.sum(), z[jaw].min().round(3), y[jaw].max().round(3))
        take('plume'+suffix, plume*ramp(z, .33, .27))
        take('jaw'+suffix, jaw*ramp(z, .362, .385))
    assert np.allclose(skin.sum(1), 1)

    # The source carries its abdomen high and wide. Lay it down so that it fills the case.
    trunk = ~case*(1-skin[:, [i for i, n in enumerate(NAMES) if n.startswith(('front', 'middle', 'rear'))]].sum(1))
    middle = np.interp(z, (-.50, -.45, -.40, -.35, -.30, -.25, -.15, -.05), (.537, .485, .390, .340, .300, .280, .255, .235))
    slim = 1-.24*ramp(z, -.02, -.28)
    y = y+trunk*ramp(z, .0, -.05)*(.235+(y-middle)*slim-y)
    x = x+trunk*x*(slim-1)

    # One wet globe lies over each painted eye.
    p = np.column_stack((x, y, z))
    normals = np.array([v.normal[:] for v in mesh.vertices])
    for sign in (-1, 1):
        near = ~case & (np.hypot(y-EYE[1], z-EYE[2]) < .012) & (x*sign > .05)
        n = normals[near].mean(0)
        out = np.array((-n[1], n[2], n[0]))/np.linalg.norm(n)
        surface = p[near].mean(0)
        eyes.append((sign, surface, out))
        print('eye', sign, surface.round(3), out.round(2))

    x[case], y[case], z[case] = x[case]*CASE, y[case]*CASE-.02, (z[case]-.46)*CASE+MOUTH-APART
    # Bare skin, with a hard shell on the head, claws and case.
    hard = case*1. + ~case*np.clip(skin[:, head]*ramp(b-r, .02, .08)+ramp(r-b, .28, .4)*(r > 1.6*b), 0, 1)
    code = .75-.25*np.clip(hard, 0, 1)
    mesh.vertices.foreach_set('co', np.column_stack((x, z, y)).astype('f').ravel())
    mesh.update()
    for name, values in [('Code', code), ('Solid', np.ones(count))]:
        mesh.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return JOINTS, skin


def place(mesh):
    mesh['p'][mesh['p'][:, 2] < -APART/2, 2] += APART


def box(half, rows=7):
    """A strip of reed: slightly cupped, with torn ends."""
    long = np.linspace(-1, 1, rows)
    ring = np.array([(1, .5), (1, -.5), (.5, -1), (-.5, -1), (-1, -.5), (-1, .5), (-.5, 1), (.5, 1)])
    p, n, along = [], [], []
    for i, t in enumerate(long):
        for a, b in ring:
            p.append((half[0]*t*(1+.05*a*(abs(t) == 1)), half[1]*a, half[2]*(b-.45*(1-a*a))))
            n.append((.2*t, a/half[1], b/half[2]))
            along.append(.5+.5*t)
    p, n = np.array(p), np.array(n)
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    faces = strip(rows, len(ring))
    a, b, c = p[faces[0]]
    if np.cross(b-a, c-a) @ n[faces[0, 0]] < 0:
        faces = faces[:, ::-1]
    caps = [(k*len(ring), k*len(ring)+j, k*len(ring)+j+1) for k in (0, rows-1) for j in range(1, len(ring)-1)]
    for a, b, c in caps:
        good = np.cross(p[b]-p[a], p[c]-p[a])[0]*p[a][0] > 0
        faces = np.concatenate([faces, [(a, b, c) if good else (a, c, b)]])
    return p, n, faces, np.array(along)


def extras(level):
    parts = []
    if level == 3:
        return parts
    size = .0245
    rows, sides = ((8, 18), (5, 10), (3, 6))[level]
    for sign, surface, out in eyes:
        front, i, j, _ = ball(rows, sides, 1.25)
        along = np.array((0, 0, 1.))-out*out[2]
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)*-sign
        rise *= np.sign(rise[1])
        d = front[:, None]*out+i[:, None]*along+j[:, None]*rise
        parts.append(loose(surface-out*(size-.003)+size*d, d, outward(strip(rows, sides), d),
                           *one(len(d), (NAMES.index('head'), 1)), GLOBE, i/.8, j/.8))
    p, n, faces, along = box(PLANK, (9, 5, 2)[level])
    parts.append(loose(p, n, faces, *one(len(p), (NAMES.index('strip'), 1)), HORN, .5, .72+.2*(n[:, 1] < -.5)))
    if level < 2:
        # A metre of silk along z. The game stretches it from mouth to stitch.
        t = np.linspace(0, 2*np.pi, 5, endpoint=False)
        d = np.concatenate([np.column_stack((np.cos(t), np.sin(t), 0*t))]*2)
        p = d*.0042
        p[5:, 2] = 1
        parts.append(loose(p, d, outward(strip(2, 5), d), *one(10, (NAMES.index('silk'), 1)), HORN, 1, 0))
    return parts


if __name__ == '__main__':
    tripo.pack('Stitchcase', bind, extras, voxel=.007, apart=('plumeL', 'plumeR'), faces=9000, place=place)
