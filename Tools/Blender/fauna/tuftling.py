"""Blender -b -P Tools/Blender/fauna/tuftling.py -- Tripo.fbx

Source hp-vmrwx. A metre from bill to rump here, .18 m in the game (FaunaBuildTuftling.cs).
The source carved its wool as thick solid locks. Only its bill and feet are kept. They stand
in a plain ball of the same outline, and the wool is ribbons that FaunaRig.shader combs.
Follow with far.py -- Tuftling=150.
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import tripo
from anatomy import GLOBE, QUILL, loose, one, strip
from pocketbill import ball, outward, ramp

# It has no neck. The front of the ball turns about the middle of the ball, so the
# outline stays round. TuftlingMotion knows the joints by this order.
FOOT, EYE = (.165, .075, .03), (.095, .614)
JOINTS = [('root', None, (0, .42, -.03), None), ('head', 'root', (0, .50, .02), None),
          ('jaw', 'head', (0, .575, .385), None), ('crest', 'head', (0, .74, .12), None),
          ('rearHoofL', 'root', (-FOOT[0], *FOOT[1:]), None), ('rearHoofR', 'root', FOOT, None)]
NAMES = [j[0] for j in JOINTS]
eyes = []


CENTRE = np.array((0, .42, -.03))
BILL = np.array((0, .578, .412))
# Radius of the source over direction, its locks and crest left out: a low envelope.
BALL = (.3789, .0189, 0, .0262, .0081, .0244, .0246, .0236, -.0244, -.0283, .0046, .0129, .0262, .0336, -.0311)
UNDER = .024  # Room for the wool
WOOL, LID = (.45, .43, .40), (.10, .088, .082)


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def radius(d):
    a, b, c = abs(d[..., 0]), d[..., 1], d[..., 2]
    terms = (np.ones_like(a), b, c, a*a, b*b, b*c, b**3, b*b*c, a*a*b, a*a*c, c**3, b**4, b*b*c*c, c**4, a*a*b*b)
    r = sum(k*t for k, t in zip(BALL, terms)) - UNDER
    # The face comes forward to the eyes and to the root of the bill.
    for at, wide in ((BILL, .19), ((EYE[0], EYE[1], .366), .13)):
        way = np.array(at) - CENTRE
        far = np.linalg.norm(way)
        way = way/far
        own = sum(k*t for k, t in zip(BALL, (1, way[1], way[2], way[0]**2, way[1]**2, way[1]*way[2], way[1]**3, way[1]**2*way[2],
                                              way[0]**2*way[1], way[0]**2*way[2], way[2]**3, way[1]**4, (way[1]*way[2])**2, way[2]**4,
                                              (way[0]*way[1])**2))) - UNDER
        near = np.exp(-((a-way[0])**2 + (b-way[1])**2 + (c-way[2])**2)/wide**2)
        r = np.maximum(r, r*(1-near) + (own + (far-own))*near)
    return r


def onto(p, height=0):
    """The point of the ball under p, raised by height."""
    d = unit(p - CENTRE)
    return CENTRE + d*(radius(d) + height)[..., None]


def facing(p):
    d = unit(p - CENTRE)
    u = unit(np.cross(d, np.where(abs(d[..., 1:2]) < .9, (0, 1., 0), (1., 0, 0))))
    v = np.cross(d, u)
    step = .01
    rise = lambda w: onto(CENTRE + d + step*w) - onto(CENTRE + d - step*w)
    n = np.cross(rise(u), rise(v))
    return unit(n*np.sign((n*d).sum(-1, keepdims=True)))


def weights(p):
    x, y, z = p.T
    across = abs(x)
    head = ramp(z+.5*(y-.58), -.08, .24)*ramp(y, .24, .46)
    gape = .572+.18*(z-.41)
    beak = ramp(z, .395, .425)*ramp(across, .085, .07)*ramp(y, .500, .522)*ramp(y, .67, .65)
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
    return skin, beak


def greyer():
    """The source came out browner than the grey wool in the picture Robert chose.
    Two corners of it become the plain colours of the ball and of the skin around the eyes."""
    image, = [i for i in bpy.data.images if 'basecolor' in i.name]
    pixels = np.empty(len(image.pixels), np.float32)
    image.pixels.foreach_get(pixels)
    rgb = pixels.reshape(-1, 4)[:, :3]
    grey = rgb.mean(1, keepdims=True)
    # Bill and tongue keep theirs.
    wool = ramp(grey, .20, .34)*ramp(rgb[:, :1]-rgb[:, 1:2], .16, .10)
    rgb += wool*(np.clip((.5+(grey-.55)*1.12+(rgb-grey)*.6)*(.985, 1, 1.03), 0, .92)-rgb)
    w, h = image.size
    square = pixels.reshape(h, w, 4)
    square[:32, :32, :3], square[:32, -32:, :3] = WOOL, LID
    image.pixels.foreach_set(pixels)
    image.update()


def bind(ob, arm):
    greyer()
    mesh = ob.data
    n = len(mesh.vertices)
    back, x, y = np.array([v.co[:] for v in mesh.vertices]).T
    z, across = -back, abs(x)
    source = np.column_stack((x, y, z))
    for sign in (-1, 1):
        at = np.array([[sign*EYE[0], EYE[1], .366]])
        eyes.append((sign, onto(at)[0], unit(facing(at)[0] + (0, 0, .35))))
        print('eye', sign, eyes[-1][1].round(3), eyes[-1][2].round(2))

    bill = (z > .400) & (np.hypot(x/.062, (y-.578)/.070) < 1)
    foot = (y < .15) & (np.hypot((across-.168)/.155, (z-.075)/.165) < 1.12) & (y < .105 - .25*(z-.05))
    foot &= (across > .035) | (z > .02) & (y < .075)
    # Cut open, they would tear in the remesh. So the carved wool stays closed but sinks into the ball.
    wool = ~(bill | foot)
    source[wool] = onto(source[wool], -.03)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=7, radius=1)
    globe = bpy.context.object
    d = unit(np.array([v.co[:] for v in globe.data.vertices]))[:, [0, 2, 1]]
    ball = CENTRE + d*radius(d)[:, None]
    p = np.concatenate((source, ball))
    lid = np.min([np.linalg.norm(ball - e[1], axis=1) for e in eyes], 0) < .036
    # pack() turns Blender's axes into the game's: right, forward, up.
    globe.data.vertices.foreach_set('co', ball[:, [0, 2, 1]].astype('f').ravel())
    corner = np.empty(len(globe.data.loops), np.int32)
    globe.data.loops.foreach_get('vertex_index', corner)
    lid = np.repeat(lid[corner].reshape(-1, 3).any(1), 3)[:, None]
    globe.data.uv_layers[0].name = mesh.uv_layers[0].name
    globe.data.uv_layers[0].uv.foreach_set('vector', np.where(lid, (1-.0075, .0075), (.0075, .0075)).astype('f').ravel())
    ob.parent = None
    ob.matrix_world.identity()
    mesh.vertices.foreach_set('co', source[:, [0, 2, 1]].astype('f').ravel())
    bpy.ops.object.select_all(action='DESELECT')
    globe.select_set(True)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.join()
    mesh = ob.data
    mesh.update()
    print('kept', (~wool).sum(), 'of', n, 'source vertices, sockets', lid.sum()//3)
    skin, beak = weights(p)
    for name, values in [('Code', 1-.5*beak), ('Solid', np.ones(len(p)))]:
        mesh.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', values.astype('f'))
    return JOINTS, skin


def ribbons(line, up, half, pale, length, skin, both=False, seed=0):
    """Flat hanks along line (hank, step, xyz), two vertices a step, facing up."""
    n, steps = line.shape[:2]
    t = np.linspace(0, 1, steps)
    side = unit(np.cross(unit(np.gradient(line, axis=1)), up))
    r = (half[:, None]*(.65+.6*t)*np.clip(1-t**2.6, 0, 1)**.7 + 1e-4)[..., None]
    p = np.stack((line-side*r, line+side*r), 2)
    # Shaded mostly like the ball it lies on, so that it reads as one soft mass.
    face = unit(np.stack((up-.45*side, up+.45*side), 2))
    row = np.arange(steps-1)[:, None]*2
    f = np.concatenate((row+(0, 1, 2), row+(1, 3, 2)))
    a, b, c = (p.reshape(n, -1, 3)[:, f[0, i]] for i in range(3))
    if ((np.cross(b-a, c-a)*up[:, 0]).sum(1) < 0).mean() > .5:
        f = f[:, ::-1]
    if both:
        f = np.concatenate((f, f[:, ::-1]))
    m = 2*steps
    faces = (f[None]+m*np.arange(n)[:, None, None]).reshape(-1, 3)
    each = lambda v: np.repeat(v, m, 0)
    p = p.reshape(-1, 3)
    order = np.argsort(-skin, 1)[:, :4]
    top = np.take_along_axis(skin, order, 1)
    top /= top.sum(1, keepdims=True)
    if len(skin) == n:
        order, top = each(order), each(top)
    own = np.random.default_rng(seed).uniform(size=n)
    part = loose(p, face.reshape(-1, 3), faces, order, top, QUILL, np.tile(np.repeat(t, 2), n), each(own), each(length), each(up[:, 0]))
    part['uv'][:, 0] = each(pale)
    part['uv'][:, 1] = np.tile((-1, 1), n*steps)
    return part


def held(p):
    """Wool follows the ball and the head, never the feet or the jaw."""
    skin, _ = weights(p*(1, 0, 1) + np.maximum(p, .14)*(0, 1, 0))
    skin[:, 1] += skin[:, 2]
    skin[:, 2] = 0
    return skin


def clear(line):
    """Hanks that leave the eyes, the bill and the feet in sight."""
    x, y, z = np.moveaxis(line, -1, 0)
    bad = (y < .075) | (y < .135) & (z > .02) | (z > .405) & (abs(x) < .058) & (y > .505) & (y < .650)
    for _, at, out in eyes:
        off = line-at
        ahead = off @ out
        bad |= (np.linalg.norm(off-ahead[..., None]*out, axis=-1) < .037) & (ahead > -.05)
    return ~bad.any(1)


def fleece(level, count, steps, half, stray=False):
    """Hanks that lie on the ball and curl up towards their ends. Strays stand off the outline."""
    rng = np.random.default_rng(61+stray)
    # Three times as dense on the face, where it is short.
    i = np.arange(3*count)+.5
    high, turn = 1-i/(1.5*count), np.pi*(1+5**.5)*i
    d = np.column_stack((np.cos(turn)*np.sqrt(1-high**2), high, np.sin(turn)*np.sqrt(1-high**2)))
    roots = onto(CENTRE+unit(d+rng.normal(0, .5/count**.5, (3*count, 3))))
    far = np.linalg.norm(roots-BILL, axis=1)
    some = rng.uniform(size=3*count) < .33+.67*ramp(far, .36, .2)
    roots, far = roots[some], far[some]
    count = len(roots)
    n = facing(roots)
    face = ramp(far, .42, .16)[:, None]
    flow = face*unit(roots-BILL) + (1-face)*np.array((0, -.75, -.6))
    along = unit(flow-n*(flow*n).sum(1, keepdims=True))
    beside = np.cross(n, along)
    curly = ramp(far, .14, .34)
    size = np.interp(far, (.06, .2, .45), (.055, .10, .185))*rng.uniform(.55, 1.4, count)*(.6 if stray else 1)
    hand = rng.choice((-1, 1), count)
    t = np.linspace(0, 1, steps+1)
    angle = (rng.normal(0, .55, count)-hand*.8*curly)[:, None] + (hand*curly*rng.uniform(1.8, 6.2, count)*(1, .8, .5, .3)[level])[:, None]*t**1.5
    way = np.cos(angle)[..., None]*along[:, None]+np.sin(angle)[..., None]*beside[:, None]
    walk = np.concatenate((np.zeros((count, 1, 3)), np.cumsum((way[:, 1:]+way[:, :-1])/2, 1)), 1)*(size/steps)[:, None, None]
    lift = rng.uniform(.10, .42, count)*size
    if stray:
        height = -.006+(size*rng.uniform(.35, .75, count))[:, None]*t**1.3
    else:
        height = -.008+lift[:, None]*np.sin(2.5*t)+rng.uniform(0, .012, count)[:, None]*t
    line = onto(roots[:, None]+walk, height)
    ok = clear(line)
    # A darker stripe runs back from the eye, and the belly is darker than the back.
    x, y, z = roots.T
    stripe = np.exp(-((y-.605-.10*(.33-z))/.028)**2)*ramp(z, .02, .12)*ramp(abs(x), .10, .14)
    pale = np.clip(rng.uniform(.25, .8, count)+.25*ramp(y, .3, .75)-.9*stripe, 0, 1)
    wide = half*rng.uniform(.75, 1.25, count)*np.interp(far, (.08, .35), (.6, 1))
    up = np.repeat(facing(roots)[:, None], steps+1, 1) if stray else facing(line)
    return ribbons(line[ok], up[ok], wide[ok], pale[ok], size[ok], held(roots[ok]), stray, 7+stray)


# Tufts of the crest: root across and ahead, length, how far they splay, how steeply they rise.
CREST = [(.040, .270, .15, .10, 1.6), (.080, .245, .14, .30, 1.3),
         (.028, .200, .33, .06, .34), (.075, .185, .36, .22, .30), (.118, .150, .33, .42, .20),
         (.020, .110, .32, .08, .36), (.070, .085, .34, .24, .32), (.125, .050, .28, .48, .18),
         (.035, -.010, .27, .12, .30), (.090, -.040, .26, .36, .24)]


def crest(level, each, steps, half):
    rng = np.random.default_rng(29)
    tufts = np.array([(side*x, z+.012*side, size*(1+.05*side), side*splay, rise) for x, z, size, splay, rise in CREST for side in (-1, 1)])
    wander = rng.normal(0, 1, (len(tufts), 4))
    x, z, size, splay, rise = np.repeat(tufts, each, 0).T
    wander = np.repeat(wander, each, 0)
    n = len(x)
    front = rise > 1
    # Hanks of a tuft start apart and close up to one wispy tip.
    middle = onto(np.column_stack((x, np.full(n, .80), z)))
    root = onto(middle+rng.normal(0, .024, (n, 3)), -.01)
    size = size*rng.uniform(.6, 1.12, n)*(1+.10*wander[:, 0])
    t = np.linspace(0, 1, steps+1)[None, :, None]
    go = unit(np.column_stack((splay+.10*wander[:, 1], rise, np.where(front, -.45, -1))) + rng.normal(0, .045, (n, 3)))
    flick = np.where(front, -.25, .26)+.07*wander[:, 2]
    line = middle[:, None]+(root-middle)[:, None]*(1-.7*t)+size[:, None, None]*(
        go[:, None]*t + np.array((0, 1, 0))*flick[:, None, None]*t**2.6
        + np.array((0, 0, 1))*np.where(front, -.6, .16)[:, None, None]*t**2.4
        + np.array((1, 0, 0))*(.13*wander[:, 3]+rng.normal(0, .05, n))[:, None, None]*np.sin(4*t))
    # The sweep never dives back into the head.
    d = line-CENTRE
    line = CENTRE+unit(d)*np.maximum(np.linalg.norm(d, axis=-1), radius(unit(d))+.026*np.sin(1.6*t[..., 0])-.01)[..., None]
    up = np.broadcast_to(unit(facing(root)+(0, .4, 0))[:, None], line.shape)
    skin = held(np.repeat(line.reshape(-1, 3), 2, 0))
    return ribbons(line, up, half*rng.uniform(.6, 1.3, n), rng.uniform(.75, 1, n), size, skin, True, 11)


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
        parts.append(loose(surface-out*(size-.017)+size*d, d, faces, *one(len(d), (NAMES.index('head'), 1)), GLOBE, i/.8, j/.8))
    parts.append(fleece(level, *((1900, 7, .0105), (620, 5, .020), (260, 3, .042), (52, 2, .085))[level]))
    if level < 2:
        parts.append(fleece(level, *((420, 5, .0055), (130, 4, .010))[level], stray=True))
    parts.append(crest(level, *((11, 6, .0100), (4, 5, .016), (2, 3, .024), (1, 2, .036))[level]))
    print('level', level, 'wool', [len(p['faces']) for p in parts])
    return parts


if __name__ == '__main__':
    tripo.pack('Tuftling', bind, extras, voxel=.005, faces=4600, ratios=(1, .25, .09, .04))
