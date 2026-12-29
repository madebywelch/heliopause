"""Blender -b -P Tools/Blender/fauna/thatchcurl.py -- path/to/thatchcurl.fbx

Source hp-yvtqg. Give --mat instead of the FBX to lay only the thatch anew.
Follow either with far.py -- Thatchcurl=96.
"""
import gzip
import struct
import sys
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build
import far
import tripo
from anatomy import HORN, QUILL, SKIN, loose, one, strip

LENGTH = .12


def lie(a, v):
    """Where the mat lies. a runs over the back in equal steps, v along it.
    Past an edge a fibre goes on and droops, but stays off the ground."""
    table = np.linspace(0, 1, 200)
    arc = np.concatenate([[0], np.cumsum(np.hypot(.365*np.diff(table), .292*np.diff(table**4)))])
    over, past = np.maximum(np.abs(a)-1, 0), np.maximum(np.abs(v)-1, 0)
    u = np.sign(a)*np.interp(np.abs(a), arc/arc[-1], table)
    c = np.clip(v, -1, 1)
    x = u*(.365+.016*np.sin(5.3*v+1)+.009*np.sin(13*v+4*u)) + np.sign(a)*.10*over
    y = .367-.292*u**4-.052*c**4 + .013*np.sin(6*x+7*v)*(1-u**4) - .45*over - .09*past - .35*past**2
    return np.stack((x, np.maximum(y, .036), .65*v), -1)


def facing(a, v):
    e = .004
    n = np.cross(lie(a, v+e)-lie(a, v-e), lie(a+e, v)-lie(a-e, v))
    return n/np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-9)


def joints_of(z):
    # The leading edge folds down separately from the portion on the shell.
    fold = np.clip((z-.22)/.18, 0, 1)
    return one(len(z), (MAT, 1-fold), (MAT+1, fold))


def felt(level, rng):
    """The rotting layer that holds the mat together, dark and damp below.
    Far away it stands in for the fibres, so its upper face gets paler."""
    width, length = [(36, 24), (18, 12), (10, 7), (6, 4)][level]
    a, v = np.meshgrid(np.linspace(-1, 1, width+1), np.linspace(-1, 1, length+1))
    v = v*.93 + rng.uniform(-.10, .05, width+1)*v**5
    a = a*(.95 + rng.uniform(-.07, .04, (length+1, 1))*a**4)
    p, n = lie(a, v).reshape(-1, 3), facing(a, v).reshape(-1, 3)
    i = np.arange(a.size).reshape(a.shape)[:-1, :-1].ravel()
    j = i + width+1
    faces = np.vstack((np.column_stack((i,j,i+1)), np.column_stack((i+1,j,j+1))))
    bones, weights = joints_of(p[:, 2])
    tone = np.clip((.66, .56, .42, .34)[level] + rng.uniform(-.12, .12, len(p)), 0, 1)
    return [loose(p, n, faces, bones, weights, HORN, .1, tone),
            loose(p-.012*n, -n, faces[:, ::-1], bones, weights, HORN, .16, .93)]


def fibres(level, rng):
    """Torn leaves, each a flat closed ribbon that the shader combs into strands."""
    count, segments, wide = [(400, 7, 1), (150, 5, 1.6), (54, 3, 2.7), (18, 2, 4.2)][level]
    a0, v0 = rng.uniform(-1, 1, count), rng.uniform(-.98, .98, count)
    way = np.where(rng.uniform(size=count) < .5, 0, np.pi) + rng.normal(0, .34, count)
    stray = rng.uniform(size=count) < .14
    way[stray] = rng.uniform(0, 2*np.pi, stray.sum())
    size = rng.uniform(.26, .62, count)
    # Every leaf breaks off at a place of its own, so no edge is a line.
    room = .65*(1-v0*np.sign(np.cos(way))) + rng.uniform(-.09, .15, count)
    size = np.clip(np.minimum(size, room/np.maximum(np.abs(np.cos(way)), .2)), .13, None)
    t = np.linspace(0, 1, segments+1)[None]
    bend = rng.normal(0, .035, (count, 1))*np.sin(4*t+rng.uniform(0, 6, (count, 1)))
    a = a0[:, None] + (np.sin(way)*size)[:, None]*t/.53 + bend
    v = v0[:, None] + (np.cos(way)*size)[:, None]*t/.65
    n = facing(a, v)
    loft = rng.uniform(.006, .032, (count, 1))
    curl = np.where(rng.uniform(size=count) < .16, rng.uniform(.05, .13, count), rng.uniform(-.006, .022, count))[:, None]
    line = lie(a, v) + n*(loft*np.minimum(1, 4*t) - .006 + curl*t**2.5)[..., None]
    along = np.gradient(line, axis=1)
    side = np.cross(along, n)
    side /= np.maximum(np.linalg.norm(side, axis=-1, keepdims=True), 1e-9)
    roll = rng.normal(0, .28, (count, 1, 1))
    flat = side*np.cos(roll) + n*np.sin(roll)
    up = np.cross(flat, along)
    up /= np.maximum(np.linalg.norm(up, axis=-1, keepdims=True), 1e-9)
    half = np.where(rng.uniform(size=count) < .3, rng.uniform(.005, .010, count), rng.uniform(.015, .028, count))*wide
    r = (half[:, None]*(.62+.6*t)*np.sqrt(np.clip(1-t**4, 0, 1)) + 1e-4)[..., None]
    p = (line[:, :, None] + np.stack((flat*r, up*r*.25, -flat*r), 2)).reshape(-1, 3)
    shade = np.stack((flat*.5, up, -flat*.5), 2)*.55 + n[:, :, None]*.7
    shade = (shade/np.linalg.norm(shade, axis=-1, keepdims=True)).reshape(-1, 3)
    m = 3*(segments+1)
    ring = strip(segments+1, 3)
    corner = p[ring[0]]
    if np.dot(np.cross(corner[1]-corner[0], corner[2]-corner[0]), corner.mean(0)-line[0, :2].mean(0)) < 0:
        ring = ring[:, ::-1]
    faces = (ring[None] + m*np.arange(count)[:, None, None]).reshape(-1, 3)
    each = lambda x: np.repeat(x, m)
    bones, weights = joints_of(p[:, 2])
    out = loose(p, shade, faces, bones, weights, QUILL, np.tile(np.repeat(t.ravel(), 3), count),
                each(rng.uniform(size=count)), each(np.maximum(size*LENGTH, .025)))
    out['uv'][:, 0] = each(rng.beta(1.2, 2, count))
    out['uv'][:, 1] = np.tile((1, 0, -1), count*(segments+1))
    return out


def thatch(level):
    # The two joints of the mat are thatch and rim.
    rng = np.random.default_rng(49)
    return [*felt(level, rng), fibres(level, rng)]


def again():
    """Lay a new mat on the packed body, which stays as it was baked."""
    path = build.MODELS / 'Resources/Thatchcurl.bytes'
    magic, bones, head, levels = far.split(gzip.decompress(path.read_bytes()))
    out = []
    for level, old in enumerate(levels[:far.BUILT]):
        data, bone, faces = far.rows(old)
        used, faces = far.pick(data, faces, SKIN)
        data, m = data[used], dict(b=bone[used], faces=faces)
        for key, start, end in [('p',0,3), ('n',3,6), ('t',6,10), ('uv',10,12), ('w',12,16), ('x',16,20)]:
            m[key] = data[:, start:end]
        for part in thatch(level):
            part['p'] = part['p']*LENGTH
            m['faces'] = np.concatenate([m['faces'], part['faces']+len(m['p'])])
            for key in part:
                if key != 'faces':
                    m[key] = np.concatenate([m[key], part[key].astype(m[key].dtype)])
        out.append(far.pack(m))
        print('level', level, len(m['p']), 'vertices', len(m['faces']), 'triangles')
    path.write_bytes(gzip.compress(struct.pack('<III', magic, bones, len(out)) + head + b''.join(out), 9, mtime=0))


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
    if sys.argv[-1] == '--mat':
        again()
    else:
        tripo.pack('Thatchcurl', bind, scale=LENGTH, extras=thatch)
