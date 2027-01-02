"""Blender -b -P Tools/Blender/fauna/foldray.py -- Foldray.fbx

Source hp-go95v, wings reckoned in hp-qwbu3: 88 mm from tip to tip, 880 mm2 without the body.
All numbers below are millimetres of the living animal. The pack is twenty times
its size, and FaunaBuildFoldray.cs brings it back. Follow with far.py -- Foldray=120,
then foldray_tips.py, which paints the amber wing tips.
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import GLOBE, HORN, loose, one, strip

UNIT = .02
SOLE = 4.1          # The middle of the body lies this high over the ground
EYE = .86
HIP, FOOT = (1.3, -.7, 7.7), (3.3, -1.8, 8.7)
CROP = np.array((0, -.3, 8.3))
SHOULDER, REACH = (3.4, -.3, 3.0), (3.4, 13, 23, 33)  # Shoulder, forearm, the hinge, the bending tip
JOINTS = [('root', None, (0, 0, 1)), ('head', 'root', (0, .8, 7.4)), ('throat', 'root', tuple(CROP)),
          ('tail0', 'root', (0, .3, -6)), ('tail1', 'tail0', (0, .1, -9.6))]
WINGS = len(JOINTS)
for side, sign in [('L', -1), ('R', 1)]:
    for k, (x, y) in enumerate(zip(REACH, (SHOULDER[1], -1.0, -1.5, -1.9))):
        JOINTS.append((f'wing{k}{side}', f'wing{k-1}{side}' if k else 'root', (sign*x, y, SHOULDER[2])))
LEGS = len(JOINTS)
for side, sign in [('L', -1), ('R', 1)]:
    JOINTS.append((f'leg{side}', 'root', (sign*HIP[0], *HIP[1:])))
    JOINTS.append((f'foot{side}', f'leg{side}', (sign*FOOT[0], *FOOT[1:])))
CUFFS = len(JOINTS)  # The skin between flank and shoulder: halfway in flight, tucked under a folded wing
for side, sign in [('L', -1), ('R', 1)]:
    JOINTS.append((f'cuff{side}', 'root', (sign*2.6, *SHOULDER[1:])))
LIDS = len(JOINTS)
eyes = []


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def true(p):
    """The source hangs nose down, too broad in the wing and too deep. x right, y up, z ahead."""
    p = np.column_stack((-p[:, 1], .98865*p[:, 0]+.1502*p[:, 2], .1502*p[:, 0]-.98865*p[:, 2]))
    p -= (p.min(0)+p.max(0))/2
    return p*(88/np.ptp(p[:, 0]))*(1, .78, 880/1123.35)


def shape(p):
    """Fills the crop with its 40 mm3 of nectar. Returns the points and how far each belongs to
    either leg, the crop and the head."""
    x, y, z = p.T
    across = abs(x)
    q = np.column_stack((across, y, z))
    a, b = np.array(HIP), np.array(FOOT)
    t = np.clip((q-a)@(b-a)/((b-a)@(b-a)), 0, 1)
    far = np.linalg.norm(q-a-t[:, None]*(b-a), axis=1)
    # The hook curls forward and in, ahead of the edge of the wing.
    hook = ramp(across, 2.3, 2.9)*ramp(across, 5.0, 4.6)*ramp(z, 8.0, 8.35)*ramp(y, .2, -.5)
    leg = np.maximum(hook, ramp(far, 1.0, .72)*ramp(t, .05, .4)*ramp(z, 7.5, 7.9))
    crop = ramp(y, .35, -1.0)*ramp(across, 2.3, 1.0)*ramp(z, 4.4, 7.0)*ramp(z, 12.0, 9.6)*(1-leg)
    way = q-CROP
    long = np.linalg.norm(way, axis=1)
    way /= np.maximum(long, 1e-6)[:, None]
    # From its root in the throat to the skin of a ball that hangs below.
    middle, radius = np.array((0, -.9, -.3)), np.array((1.95, 1.8, 3.0))
    d, m = way/radius, middle/radius
    dd, dm = (d*d).sum(1), d@m
    full = (dm+np.sqrt(np.maximum(dm*dm-dd*(m@m-1), 0)))/dd
    out = CROP+way*(long+crop*np.maximum(0, full-long))[:, None]
    out[:, 0] = np.where(crop > 0, out[:, 0]*np.sign(x), x)
    return np.where(crop[:, None] > 0, out, p), leg, crop, ramp(z, 6.2, 8.6)*(1-leg)*(1-crop)


def weigh(p, leg, crop, head):
    x, y, z = p.T
    across = abs(x)
    skin = np.zeros((len(p), len(JOINTS)+2))
    tail = ramp(z, -4.5, -8)*ramp(across, 4.4, 2.6)
    fork = ramp(z, -8.8, -10.6)
    wing = np.column_stack([ramp(across, *r) for r in ((3.1, 7.2), (9, 17), (21.2, 24.8), (28, 38))])
    wing *= ((1-head*ramp(across, 5, 4))*(1-leg)*(1-crop)*(1-tail))[:, None]
    skin[:, 1], skin[:, 2] = head*ramp(across, 5, 4)*(1-tail), crop
    skin[:, 3], skin[:, 4] = tail*(1-fork), tail*fork
    for i, side in enumerate((x < 0, x >= 0)):
        for k in range(4):
            skin[:, WINGS+4*i+k] = (wing[:, k]-(wing[:, k+1] if k < 3 else 0))*side
        toes = ramp(across, 2.2, 3.0)
        skin[:, LEGS+2*i], skin[:, LEGS+2*i+1] = leg*(1-toes)*side, leg*toes*side
    skin[:, 0] = 1-skin.sum(1)
    skin = np.maximum(skin, 0)
    # What hangs on trunk and shoulder alike goes to the cuff. In flight that is the mean of
    # the two, so the beat bends the skin as it would without.
    for i in range(2):
        shoulder = WINGS+4*i
        both = np.minimum(skin[:, 0], skin[:, shoulder])
        skin[:, 0] -= both
        skin[:, shoulder] -= both
        skin[:, CUFFS+i] = 2*both
    return skin/skin.sum(1, keepdims=True)


def paint(ob, crop):
    """The skin of the crop is pale, as in the picture Robert chose."""
    image, = [i for i in bpy.data.images if 'basecolor' in i.name]
    w, h = image.size
    pixels = np.empty(w*h*4, np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(h, w, 4)[:, :, :3]
    mesh = ob.data
    mesh.calc_loop_triangles()
    loops = np.array([t.loops[:] for t in mesh.loop_triangles])
    value = crop[np.array([t.vertices[:] for t in mesh.loop_triangles])]
    some = value.max(1) > 0
    uv = np.empty(len(mesh.loops)*2, np.float32)
    mesh.uv_layers[0].uv.foreach_get('vector', uv)
    uv, value = uv.reshape(-1, 2)[loops[some]], value[some]
    mask, hit = np.zeros((h, w), np.float32), np.zeros((h, w), bool)
    n = 20
    for i in range(n+1):
        for j in range(n+1-i):
            b = np.array((i, j, n-i-j), np.float32)/n
            c, r = np.clip((np.einsum('i,nik->nk', b, uv)*(w, h)).astype(int), 0, (w-1, h-1)).T
            mask[r, c] = value@b
            hit[r, c] = True
    for _ in range(4):  # Close pinholes and the margin of each chart
        for axis in (0, 1):
            for step in (-1, 1):
                m, k = np.roll(mask, step, axis), np.roll(hit, step, axis) & ~hit
                mask[k] = m[k]
                hit |= k
    grey = rgb.mean(2, keepdims=True)
    rgb += ramp(mask, .15, .75)[..., None]*((.74+.5*(grey-.3))*np.array((1, .93, .84))-rgb)
    np.clip(rgb, 0, 1, out=rgb)
    image.pixels.foreach_set(pixels)
    image.update()


def bind(ob, arm):
    vertices = ob.data.vertices
    p, leg, crop, head = shape(true(np.array([v.co[:] for v in vertices])))
    paint(ob, crop)
    skin = weigh(p, leg, crop, head)
    x, y, z = p.T
    print('low', p.min(0).round(2), 'high', p.max(0).round(2), 'crop', y[crop > .9].min().round(2), 'least trunk', skin[:, 0].min().round(3))

    # The painted eyes are hollows. Set a wet globe and a lid into each.
    for sign in (-1, 1):
        out = np.array((sign*.80, .28, .53))
        out /= np.linalg.norm(out)
        eyes.append((sign, np.array((sign*1.42, 2.25, 9.55))*UNIT+(0, SOLE*UNIT, 0), out))
        JOINTS.append(('lid'+('L' if sign < 0 else 'R'), 'head', None))

    # Velvet on the body, bare wings, claws and beak of horn.
    across = abs(x)
    solid = ramp(across, 11, 4)
    horn = np.maximum(leg, ramp(z, 10.6, 11.8))
    code = (.78+.19*solid*(1-crop))*(1-horn)+.55*horn
    p = p*UNIT+(0, SOLE*UNIT, 0)
    vertices.foreach_set('co', p[:, [0, 2, 1]].astype('f').ravel())
    ob.data.update()
    for name, values in [('Code', code), ('Solid', solid)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return [(name, parent, tuple(eyes[i-LIDS][1]) if i >= LIDS else (at[0]*UNIT, (at[1]+SOLE)*UNIT, at[2]*UNIT), None)
            for i, (name, parent, at) in enumerate(JOINTS)], skin


def extras(level):
    parts = []
    rows, sides = ((8, 18), (5, 10), (3, 6), (3, 5))[level]
    for k, (sign, centre, out) in enumerate(eyes):
        a = np.linspace(.001, 1.45, rows)[:, None]
        t = np.linspace(0, 2*np.pi, sides, endpoint=False)[None]
        front, i, j = (np.cos(a)*np.ones_like(t)).ravel(), (np.sin(a)*np.cos(t)).ravel(), (np.sin(a)*np.sin(t)).ravel()
        along = np.array((0, 0, 1.))-out*out[2]
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)*-sign
        rise *= np.sign(rise[1])
        d = front[:, None]*out+i[:, None]*along+j[:, None]*rise
        faces = strip(rows, sides)
        a, b, c = d[faces[len(faces)//2]]
        if np.dot(np.cross(b-a, c-a), a+b+c) < 0:
            faces = faces[:, ::-1]
        parts.append(loose(centre+EYE*UNIT*d, d, faces, *one(len(d), (1, 1)), GLOBE, i/.9, j/.9))
        if level < 3:
            parts.append(loose(centre+EYE*UNIT*1.05*d, d, faces, *one(len(d), (LIDS+k, 1)), HORN, .5, 1))
    return parts


if __name__ == '__main__':
    tripo.pack('Foldray', bind, extras, voxel=.004, faces=8000, crease=.6)
