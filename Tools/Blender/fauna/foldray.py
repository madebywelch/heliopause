"""Blender -b -P Tools/Blender/fauna/foldray.py -- Foldray.fbx

Source hp-ym9q7. The fins span .95 m here and 5 cm in the game (FaunaBuildFoldray.cs).
Follow with far.py -- Foldray=90.
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import GLOBE, HORN, loose, one, strip

SOLE = .20          # The disc lies this high over the soles
EYE = .032
HIPS, FEET = [(.19, .11, .13), (.15, .115, .23)], [(.17, .035, .20), (.11, .025, .27)]
JOINTS = [('root', None, (0, .20, .03), None), ('head', 'root', (0, .20, .24), None), ('throat', 'root', (0, .115, .265), None),
          ('tail0', 'root', (0, .21, -.16), None), ('tail1', 'tail0', (0, .21, -.33), None)]
FINS = len(JOINTS)
for side, sign in [('L', -1), ('R', 1)]:
    for k in range(3):
        JOINTS.append((f'fin{k}{side}', f'fin{k-1}{side}' if k else 'root', (sign*(.13+.115*k), .205, 0), None))
LEGS = len(JOINTS)
# The source stands askew, so its two legs do not mirror each other.
for side, sign, hip, foot in [('L', -1, HIPS[1], FEET[1]), ('R', 1, HIPS[0], FEET[0])]:
    JOINTS.append((f'leg{side}', 'root', (sign*hip[0], *hip[1:]), None))
    JOINTS.append((f'foot{side}', f'leg{side}', (sign*foot[0], *foot[1:]), None))
LIDS = len(JOINTS)
eyes = []


def ramp(x, start, end):
    t = np.clip((x-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def straighten(p):
    """The source flies askew: tail to one side, rolled, the fork twisted, a belly like a pear.
    Returns x right, y up, z ahead, and how much each point belongs to either leg."""
    ahead, left, up = p.T
    spine = np.interp(ahead, (-.5, -.45, -.4, -.35, -.3, -.25, -.2, -.15, -.1, 0, .15),
                      (-.29, -.265, -.245, -.217, -.174, -.132, -.09, -.06, -.03, 0, .032))
    level = np.interp(ahead, (-.5, -.4, -.3, -.2, -.1, 0, .5), (.565, .525, .455, .385, .355, .345, .216))
    x, y = -(left-spine), up-level-.13*left*ramp(ahead, -.3, -.12)
    turn = np.radians(42)*ramp(ahead, -.30, -.42)
    x, y = x*np.cos(turn)-y*np.sin(turn), x*np.sin(turn)+y*np.cos(turn)

    def leg(foot, hip, reach):
        a, b = np.array(foot), np.array(hip)
        t = np.clip((p-a)@(b-a)/((b-a)@(b-a)), 0, 1)
        far = np.linalg.norm(p-a-t[:, None]*(b-a), axis=1)
        return ramp(far, reach, reach-.018)*ramp(t, 1.0, .7)*ramp(up, .155, .125)
    legs = np.column_stack((leg((.27, .105, .03), (.23, .125, .14), .064), leg((.20, -.155, .05), (.14, -.19, .15), .080)))
    crop = ramp(np.sqrt(x**2+(ahead-.27)**2+(.8*(y+.13))**2), .150, .095)*(1-legs.max(1))
    # Half the belly goes, the throat stays full, and the feet keep their shape.
    deep = np.maximum(0, -y-.02)
    slim = -.02-deep*(.50+.23*crop)
    thigh = np.array((-.10, -.129))
    for i in range(2):
        foot = thigh[i]+(y+(.17, .16)[i])*.85
        slim = slim+legs[:, i]*(foot-slim)
    y = np.where(deep > 0, slim, y)
    return np.column_stack((x, y+SOLE, ahead)), legs, crop


def paint(ob, crop, legs):
    """A white throat, a pale belly and a darker back, as in the picture Robert chose."""
    image, = [i for i in bpy.data.images if 'basecolor' in i.name]
    w, h = image.size
    pixels = np.empty(w*h*4, np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(h, w, 4)[:, :, :3]
    mesh = ob.data
    mesh.calc_loop_triangles()
    loops = np.array([t.loops[:] for t in mesh.loop_triangles])
    corner = np.array([t.vertices[:] for t in mesh.loop_triangles])
    uv = np.empty(len(mesh.loops)*2, np.float32)
    mesh.uv_layers[0].uv.foreach_get('vector', uv)
    uv = uv.reshape(-1, 2)[loops]
    value = np.column_stack((crop, legs.max(1)))[corner]
    mask = np.zeros((h, w, 2), np.float32)
    hit = np.zeros((h, w), bool)
    n = 14
    for i in range(n+1):
        for j in range(n+1-i):
            b = np.array((i, j, n-i-j), np.float32)/n
            at = np.einsum('i,nik->nk', b, uv)
            c, r = np.clip((at*(w, h)).astype(int), 0, (w-1, h-1)).T
            mask[r, c] = np.einsum('i,nik->nk', b, value)
            hit[r, c] = True
    for _ in range(6):  # Close pinholes and the margin of each chart
        for axis in (0, 1):
            for step in (-1, 1):
                m, k = np.roll(mask, step, axis), np.roll(hit, step, axis) & ~hit
                mask[k] = m[k]
                hit |= k
    grey = rgb.mean(2)
    dark = ramp(grey, .42, .20)[..., None]
    pale = ramp(rgb[..., 0]-rgb[..., 2], .10, .22)[..., None]*ramp(grey, .42, .55)[..., None]
    throat, foot = mask[..., :1], mask[..., 1:]
    rgb *= 1-.22*dark
    rgb *= 1+pale*(1-foot)*((1.02, 1.12, 1.25)-np.ones(3))
    white = rgb/np.maximum(rgb.mean(2, keepdims=True), .05)
    want = np.clip(.25+.75*grey/.70, 0, 1)[..., None]*(.95, .92, .88)*white**.25
    rgb += throat*ramp(grey, .3, .5)[..., None]*(np.clip(want, 0, 1)-rgb)
    np.clip(rgb, 0, 1, out=rgb)
    image.pixels.foreach_set(pixels)
    image.update()


def bind(ob, arm):
    vertices = ob.data.vertices
    normal = np.array([v.normal[:] for v in vertices])
    p, legs, crop = straighten(np.array([v.co[:] for v in vertices]))
    paint(ob, crop, legs)
    x, y, z = p.T
    across = abs(x)
    leg = legs.max(1)
    skin = np.zeros((len(p), len(JOINTS)+2))
    tail = ramp(z, -.12, -.22)*np.where(z > -.2, ramp(across, .15, .08), 1)
    head = ramp(z, .22, .34)*(1-crop)*(1-leg)
    fin = np.column_stack([ramp(across, a, a+.13) for a in (.07, .185, .30)])*((1-tail)*(1-head)*(1-leg)*(1-crop))[:, None]
    fork = ramp(z, -.29, -.38)
    skin[:, 1], skin[:, 2] = head, crop
    skin[:, 3], skin[:, 4] = tail*(1-fork), tail*fork
    for i, side in enumerate((x < 0, x >= 0)):
        skin[:, FINS+3*i] = (fin[:, 0]-fin[:, 1])*side
        skin[:, FINS+3*i+1] = (fin[:, 1]-fin[:, 2])*side
        skin[:, FINS+3*i+2] = fin[:, 2]*side
        toes = ramp(y, FEET[1-i][1]+.035, FEET[1-i][1]+.005)
        skin[:, LEGS+2*i], skin[:, LEGS+2*i+1] = legs[:, i]*(1-toes), legs[:, i]*toes
    skin[:, 0] = 1-skin.sum(1)
    print('least trunk', skin[:, 0].min().round(3), 'soles', [y[legs[:, i] > .9].min().round(3) for i in (0, 1)],
          'belly', y[leg < .1].min().round(3), 'throat', y[crop > .9].min().round(3), 'low', p.min(0).round(3), 'high', p.max(0).round(3))
    for i in (0, 1):
        q = p[legs[:, i] > .95]
        print('leg', 'LR'[i], q.min(0).round(3), q.max(0).round(3))
    skin = np.maximum(skin, 0)
    skin /= skin.sum(1, keepdims=True)

    # The painted eyes are flat in the light. Set a wet globe and a lid over each.
    for sign in (-1, 1):
        near = np.linalg.norm(p-(sign*.108, .215, .375), axis=1) < .030
        out = np.array((sign*.70, .46, .55))/np.linalg.norm((.70, .46, .55))
        surface = p[near][np.argmax(p[near]@out)]
        eyes.append((sign, surface-out*EYE*.72, out))
        print('eye', sign, surface.round(3), out.round(2))
        JOINTS.append(('lid'+('L' if sign < 0 else 'R'), 'head', tuple(eyes[-1][1]), None))

    # Fur on the back, bare below, claws of horn.
    back = ramp(normal[:, 2], -.05, .25)*(1-leg)
    code = .75+.22*back-.22*leg*ramp(y, .045, .02)
    solid = 1-ramp(across, .20, .32)
    vertices.foreach_set('co', np.column_stack((x, z, y)).astype('f').ravel())
    ob.data.update()
    for name, values in [('Code', code), ('Solid', solid)]:
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return JOINTS, skin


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
        parts.append(loose(centre+EYE*d, d, faces, *one(len(d), (1, 1)), GLOBE, i/.9, j/.9))
        if level < 3:
            parts.append(loose(centre+EYE*1.05*d, d, faces, *one(len(d), (LIDS+k, 1)), HORN, .5, 1))
    return parts


if __name__ == '__main__':
    tripo.pack('Foldray', bind, extras, voxel=.004)
