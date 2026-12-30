"""blender -b -P Tools/Blender/fauna/stitchcase_adult.py [-- --look OUT]

The adult Stitchcase, a metre long here and 2.6 cm in the game (FaunaBuildStitchcaseAdult.cs).
It keeps the blue hood, the cream plumes, now feelers, and the orange claws of the larva
(stitchcase.py). Its fore wings carry the straw and the copper joints of the reed it climbs.
Follow with far.py -- StitchcaseAdult=90.
"""
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build
from anatomy import GLOBE, HORN, loose, one, strip
from build import Parts, coords, make, select
from pocketbill import ball, outward, ramp
from sculpt import Sculpt, Volume, capsule, ellipsoid, loft, path, spline
from tripo import Skeleton, heal

NAME = 'StitchcaseAdult'
BODY = .62  # The body has this much of the texture's height, the wings the rest
EYE, GLOBE_SIZE = (.082, .243, .345), .037
# Hip, knee, ankle and claws on the right.
LEGS = {'front': ((.075, .165, .155), (.215, .275, .255), (.285, .035, .375), (.315, .010, .475)),
        'middle': ((.090, .160, .060), (.290, .300, .070), (.420, .035, .060), (.500, .010, .010)),
        'rear': ((.085, .165, -.040), (.260, .305, -.140), (.375, .035, -.320), (.420, .010, -.430))}
FEELER = np.array(((.040, .285, .385), (.115, .390, .560), (.235, .430, .800), (.390, .400, 1.080)))
WINGS = {'fore': ((.085, .325, .120), 1.16), 'hind': ((.085, .298, -.010), .86)}

JOINTS = [('root', None, (0, .235, .05), None), ('head', 'root', (0, .235, .235), None),
          ('tail0', 'root', (0, .235, -.09), None), ('tail1', 'tail0', (0, .21, -.35), None)]
for side, sign in (('L', -1), ('R', 1)):
    for k in range(3):
        JOINTS.append((f'feeler{k}{side}', f'feeler{k-1}{side}' if k else 'head', tuple(FEELER[k]*(sign, 1, 1)), None))
for wing, (hinge, reach) in WINGS.items():
    for side, sign in (('L', -1), ('R', 1)):
        for k in range(3):
            JOINTS.append((f'{wing}{k}{side}', f'{wing}{k-1}{side}' if k else 'root',
                           (sign*(hinge[0]+k*.33*reach), hinge[1], hinge[2]), None))
for limb, points in LEGS.items():
    for side, sign in (('L', -1), ('R', 1)):
        parent = 'root'
        for part, at in zip(('Upper', 'Fore', 'Hoof'), points):
            JOINTS.append((limb+part+side, parent, (sign*at[0], *at[1:]), None))
            parent = JOINTS[-1][0]
JOINTS.append(('reed', None, (0, 0, 0), None))  # Its rows hold the stem, see FaunaRig.shader
NAMES = [j[0] for j in JOINTS]


def sculpt():
    s = Sculpt()
    s.add('trunk', ellipsoid((0, .240, .070), (.128, .118, .170)))
    s.add('trunk', ellipsoid((0, .285, .050), (.085, .085, .125)), .03)
    s.add('trunk', ellipsoid((0, .235, .215), (.080, .078, .060)), .03)
    s.add('tail', loft([(-.64, .165, .012, .012, .012, 2), (-.58, .175, .038, .036, .036, 2), (-.45, .195, .072, .066, .070, 2),
                        (-.30, .213, .098, .088, .096, 2), (-.16, .228, .108, .092, .104, 2), (-.04, .235, .090, .080, .090, 2)]), .03)
    s.add('head', ellipsoid((0, .235, .325), (.088, .084, .082)), .02)
    s.add('head', ellipsoid((0, .285, .300), (.050, .045, .085)), .03)
    s.add('head', capsule((0, .195, .365), (0, .160, .392), .040, .026), .02)
    s.add('head', path([(.018, .160, .395), (.034, .130, .418), (.036, .105, .414)], [.010, .009, .006]), .008)
    for limb, (hip, knee, ankle, claws) in LEGS.items():
        s.add(limb, capsule((hip[0]*.75, hip[1]+.012, hip[2]), hip, .040, .032), .02)
        s.add(limb, capsule(hip, knee, .028, .018, .006), .012)
        s.add(limb, capsule(knee, ankle, .018, .012), .006)
        s.add(limb, capsule(ankle, claws, .0125, .0085), .005)
    return s


def segment(p, a, b):
    a, b = np.array(a), np.array(b)
    t = np.clip((p-a)@(b-a)/((b-a)@(b-a)), 0, 1)
    return t, np.linalg.norm(p-a-t[:, None]*(b-a), axis=1)


def rings(z):
    """Where the abdomen is notched between two of its segments."""
    return np.exp(-(((z+.115) % .072-.036)/.009)**2)*ramp(z, -.10, -.14)


def body():
    s = sculpt()
    grid = lambda cell: (np.arange(0, .56, cell), np.arange(-.02, .42, cell), np.arange(-.68, .50, cell))
    noise = build.noise_field()

    def surface(cell):
        v = Volume(s, grid(cell))
        p, quads = v.surface()
        p, quads = build.largest(v.metres(p), quads)
        return v, v.settle(p, 1), quads
    volume, p, quads = surface(.0045)
    n = volume.normal(p)
    part = Parts(s, p)
    tail, head, legs = part('tail'), part('head'), part(*LEGS)
    x, y, z = p.T
    grain = noise(p, 22)
    rise = -.0075*rings(z)*tail+.0016*noise(p, 60)*(1-legs)
    # Two seams run down the hood and the back of the thorax.
    seam = np.exp(-((abs(x)-.040)/.005)**2)*ramp(y, .27, .30)*(1-tail)*(1-legs)
    high = make('Body', p+n*(rise-.004*seam)[:, None], quads)

    teal, deep = np.array((.022, .185, .205)), np.array((.010, .050, .075))
    olive, dark = np.array((.300, .315, .150)), np.array((.105, .100, .045))
    cream, orange = np.array((.68, .60, .42)), np.array((.52, .165, .030))
    mix = lambda a, b, t: a+(b-a)*np.clip(t, 0, 1)[:, None]
    hood = mix(teal[None], deep, ramp(y, .245, .175)+.35*grain)
    hood = mix(hood, np.array((.05, .33, .33)), .6*ramp(y, .30, .35))
    stripe = np.exp(-((y-.262-.10*(.33-z)*(z < .33))/.014)**2)*ramp(abs(x), .035, .06)*ramp(z, -.04, .03)
    hood = mix(hood, cream, .9*stripe)
    colour = mix(hood, mix(mix(olive[None], cream, .45*ramp(y, .20, .13)), dark, .75*rings(z)+.35*ramp(y, .27, .32)+.3*grain), tail)
    foot = ramp(y, .060, .020)
    joint = np.max([np.exp(-(np.linalg.norm(np.column_stack((abs(x), y, z))-k, axis=1)/.026)**2) for a in LEGS.values() for k in a[1:3]], 0)
    colour = mix(colour, mix(mix(olive*(1.15+.2*grain)[:, None], dark, .55*joint), orange, foot), legs)
    colour = mix(colour, cream*.8, head*ramp(y, .165, .135))
    code = .75+.25*part('trunk')*ramp(y, .24, .30)*(1-stripe)
    attributes(high, np.clip(colour, .004, 1), code, 1.)

    coarse, p, quads = surface(.0075)
    low = make('Low', p, quads)
    low = build.level(low, 9000/(2*len(quads)))
    p = coords(low.data)
    part = Parts(s, p)
    x, y, z = p.T
    skin = np.zeros((len(p), len(JOINTS)))
    take = lambda name, amount: skin.__setitem__((slice(None), NAMES.index(name)), skin[:, NAMES.index(name)]+amount)
    legs = part(*LEGS)
    back = ramp(z, -.05, -.13)
    tip = ramp(z, -.29, -.41)
    face = ramp(z, .215, .265)
    trunk = 1-legs
    take('head', trunk*face)
    take('tail0', trunk*back*(1-tip))
    take('tail1', trunk*back*tip)
    take('root', trunk*(1-face)*(1-back))
    for side, sign in (('L', -1), ('R', 1)):
        here = x*sign > 0
        for limb, points in LEGS.items():
            runs = [segment(p*(sign, 1, 1), a, b) for a, b in zip(points, points[1:])]
            d = np.array([r[1] for r in runs])
            share = np.exp(-(d-d.min(0))/.006)
            share /= share.sum(0)
            own = part(limb)*here
            held = own*share[0]*ramp(runs[0][0], .18, .0)
            take('root', held)
            for k, name in enumerate(('Upper', 'Fore', 'Hoof')):
                take(limb+name+side, own*share[k]-(held if k == 0 else 0))
    skin = np.maximum(skin, 0)
    skin /= skin.sum(1, keepdims=True)
    select(low)
    # A femur lies over the flank and faces the same way, so each limb gets charts of its own.
    limbs = np.array([part(k) for k in LEGS])
    whose = np.where(limbs.max(0) > .5, limbs.argmax(0)+1, 0)
    whose = np.array([max(whose[k] for k in f.vertices) for f in low.data.polygons])
    bpy.context.tool_settings.mesh_select_mode = (False, False, True)
    for k in range(len(LEGS)+1):
        low.data.polygons.foreach_set('select', whose == k)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.uv.smart_project(angle_limit=1.0, island_margin=.004)
        bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=.004)
    bpy.ops.object.mode_set(mode='OBJECT')
    uv = np.empty(len(low.data.loops)*2, np.float32)
    layer = low.data.uv_layers[0].uv
    layer.foreach_get('vector', uv)
    uv[1::2] *= BODY
    layer.foreach_set('vector', uv)
    low.data.uv_layers[0].name = 'UVMap'
    order = np.argsort(-skin, 1)[:, :4]
    build.attach(low, order, np.take_along_axis(skin, order, 1))
    return high, low


def attributes(ob, colour, code, solid):
    n = len(ob.data.vertices)
    full = np.column_stack([colour, np.ones(n)]).astype(np.float32)
    ob.data.color_attributes.new('Paint', 'FLOAT_COLOR', 'POINT').data.foreach_set('color', full.ravel())
    for name, value in (('Code', code), ('Solid', solid)):
        ob.data.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', np.broadcast_to(value, n).astype(np.float32).copy())


def blade(wing, u, v):
    """A point of the right wing: u from the hinge to the tip, v from the front edge to the back."""
    (hx, hy, hz), reach = WINGS[wing]
    if wing == 'fore':
        front = .035+.045*np.sin(np.pi*u)-.13*u**3
        chord = (.085+.36*np.sin(np.pi*np.minimum(1, .16+.62*u))**1.3)*np.sqrt(np.clip(1-u**7, 0, 1))
        front = front-.10*(1-np.sqrt(np.clip(1-u**7, 0, 1)))
    else:
        front = .03+.03*np.sin(np.pi*u)-.10*u**2.5
        chord = (.10+.42*np.sin(np.pi*np.minimum(1, .10+.66*u))**1.1)*np.sqrt(np.clip(1-u**5, 0, 1))
        front = front-.12*(1-np.sqrt(np.clip(1-u**5, 0, 1)))
    sag = .022*np.sin(np.pi*v)*np.sin(np.pi*np.minimum(1, u+.1))
    return np.stack((hx+reach*u, hy+sag, hz+front-chord*v), -1), chord


def veins(wing, u, v, chord):
    """How much of a vein runs through here. They fan out from the hinge and fork."""
    out = np.exp(-(v*chord/.010)**2)*1.3
    fork = ramp(u, .42, .70)
    count = 6 if wing == 'fore' else 7
    for k in range(1, count):
        at = k/count
        for way in (-1, 1):
            middle = at+way*fork*.24/count+.012*np.sin(5*u+2*k)
            out = np.maximum(out, np.exp(-((v-middle)*chord/.0055)**2)*(1-.35*u))
    cell = np.floor(v*count+.0001)
    for k, at in enumerate((.30, .46, .62, .78)):
        row = at+.045*np.sin(2.4*cell+1.7*k)
        out = np.maximum(out, .8*np.exp(-((u-row)*WINGS[wing][1]/.005)**2)*((cell+k) % 2 < 1))
    return out*ramp(u, 1.0, .985)


ATLAS = {'fore': (.012, BODY+.012, .976, .195), 'hind': (.012, BODY+.215, .976, .155)}


def sheet(rows, columns, faces_up=True):
    f = []
    for i in range(rows-1):
        for j in range(columns-1):
            a, b, c, d = i*columns+j, i*columns+j+1, (i+1)*columns+j, (i+1)*columns+j+1
            f += [(a, b, c), (b, d, c)]
    f = np.array(f)
    return f if faces_up else f[:, ::-1]


def grid(rows, columns):
    u = np.linspace(0, 1, rows)
    u = 1-(1-u)**1.25  # Closer together where the tip is round
    return [k.ravel() for k in np.meshgrid(u, np.linspace(0, 1, columns), indexing='ij')]


def up(p, faces):
    a, b, c = p[faces[0]]
    return faces if np.cross(b-a, c-a)[1] > 0 else faces[:, ::-1]


def wing_high(wing):
    u, v = grid(700, 260)
    p, chord = blade(wing, u, v)
    vein = veins(wing, u, v, chord)
    noise = build.noise_field(11)(p*(.5, 1, 1.6), 9)
    crease = np.cos(2*np.pi*(v*(6 if wing == 'fore' else 7)))*ramp(u, 0, .1)
    p[:, 1] += .0032*vein+.0018*crease*(1-vein)
    mix = lambda a, b, t: a+(b-a)*np.clip(t, 0, 1)[:, None]
    if wing == 'fore':
        colour = mix(np.array((.50, .335, .135))[None], np.array((.66, .52, .29)), .5+noise)
        for at, wide in ((.33, .040), (.64, .055), (.93, .060)):
            band = np.exp(-(((u-at-.05*(v-.5)+.012*noise)/wide)**2))
            colour = mix(colour, np.array((.27, .085, .022)), .85*band)
        colour = mix(colour, np.array((.70, .58, .36)), ramp(v, .10, .02)*.6)
        ink = np.array((.075, .036, .014))
    else:
        colour = mix(np.array((.30, .36, .30))[None], np.array((.14, .26, .27)), .5+.8*noise+.4*(u-.5))
        ink = np.array((.060, .060, .045))
    ob = make(wing, p, up(p, sheet(700, 260)))
    attributes(ob, mix(colour, ink, .88*vein), .75, 0.)
    return ob


def wing_low(wing, rows, columns, sign=1, both=True):
    u, v = grid(rows, columns)
    p, _ = blade(wing, u, v)
    x0, y0, w, h = ATLAS[wing]
    uv = np.column_stack((x0+w*u, y0+h*v))
    k = np.array([NAMES.index(f'{wing}0'+'LR'[sign > 0])+i for i in range(3)])
    skin = np.zeros((len(p), len(JOINTS)))
    # Joints sit at a third and two thirds. Bend over a stretch, not on a line.
    second, third = ramp(u, .20, .46), ramp(u, .53, .80)
    skin[:, k[0]], skin[:, k[1]], skin[:, k[2]] = 1-second, second*(1-third), second*third
    top = up(p, sheet(rows, columns))
    p = p*(sign, 1, 1)
    if sign < 0:
        top = top[:, ::-1]
    if not both:
        return p, top, uv, skin
    under = p-(0, .002, 0)
    faces = np.concatenate((top, top[:, ::-1]+len(p)))
    return np.concatenate((p, under)), faces, np.tile(uv, (2, 1)), np.tile(skin, (2, 1))


def flat(name, parts):
    """One object from sheets of p, faces, uv and skin."""
    start = np.cumsum([0]+[len(a[0]) for a in parts])
    ob = make(name, np.concatenate([a[0] for a in parts]), np.concatenate([a[1]+s for a, s in zip(parts, start)]))
    uv, skin = np.concatenate([a[2] for a in parts]), np.concatenate([a[3] for a in parts])
    corner = np.empty(len(ob.data.loops), np.int32)
    ob.data.loops.foreach_get('vertex_index', corner)
    ob.data.uv_layers.new(name='UVMap').uv.foreach_set('vector', uv[corner].astype(np.float32).ravel())
    order = np.argsort(-skin, 1)[:, :4]
    build.attach(ob, order, np.take_along_axis(skin, order, 1))
    return ob


def tube(points, radii, weights, level, tone, sides=8, fine=6):
    """A feeler. Weights gives each row its joints."""
    points = np.array(points)
    sides, rows = max(3, sides >> level), max(2, fine >> level)*(len(points)-1)+1
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))])
    t, dense = spline(np.column_stack([along, points, radii]), rows, smooth=True)
    line, r = dense[:, :3], np.maximum(dense[:, 3], .002)
    axis = np.gradient(line, axis=0)
    axis /= np.linalg.norm(axis, axis=1, keepdims=True)
    a = np.cross(axis, (0, 1, 0))
    a /= np.linalg.norm(a, axis=1, keepdims=True)
    b = np.cross(axis, a)
    turn = 2*np.pi*np.arange(sides)/sides
    n = (np.cos(turn)[None, :, None]*a[:, None]+np.sin(turn)[None, :, None]*b[:, None]).reshape(-1, 3)
    p = np.repeat(line, sides, 0)+np.repeat(r, sides)[:, None]*n
    f = strip(rows, sides)
    q = p[f[0]]
    if np.dot(np.cross(q[1]-q[0], q[2]-q[0]), n[f[0]].sum(0)) < 0:
        f = f[:, ::-1]
    share = weights(t/t[-1])
    order = np.argsort(-share, 1)[:, :4]
    amount = np.take_along_axis(share, order, 1)
    along = np.repeat(t/t[-1], sides)
    return loose(p, n, f, np.repeat(order, sides, 0), np.repeat(amount/amount.sum(1, keepdims=True), sides, 0), HORN,
                 .55+.45*along, tone, np.repeat(t*26, sides) if level < 2 else 0)


def extras(level):
    parts = []
    for side, sign in (('L', -1), ('R', 1)):
        def feel(t):
            out = np.zeros((len(t), len(JOINTS)))
            first = NAMES.index('feeler0'+side)
            a, b = ramp(t, .18, .36), ramp(t, .50, .70)
            out[:, first], out[:, first+1], out[:, first+2] = 1-a, a*(1-b), a*b
            return out
        # The plumes of the larva: broad and cream near the brow, then a long thread.
        parts.append(tube(FEELER*(sign, 1, 1), (.0125, .0088, .0055, .0022), feel, min(level, 2), .02))
        out = np.array((sign*.80, .22, .56))
        out /= np.linalg.norm(out)
        rows, sides = ((9, 20), (6, 12), (4, 7), (3, 5))[level]
        front, i, j, _ = ball(rows, sides, 1.9)
        along = np.array((0, 0, 1.))-out*out[2]
        along /= np.linalg.norm(along)
        rise = np.cross(along, out)*-sign
        rise *= np.sign(rise[1])
        d = front[:, None]*out+i[:, None]*along+j[:, None]*rise
        parts.append(loose(np.array(EYE)*(sign, 1, 1)-out*.014+GLOBE_SIZE*d, d, outward(strip(rows, sides), d),
                           *one(len(d), (NAMES.index('head'), 1)), GLOBE, i/.8, j/.8))
        if level > 1:
            continue
        for limb, points in LEGS.items():
            ankle, claws = np.array(points[2]), np.array(points[3])
            way = (claws-ankle)/np.linalg.norm(claws-ankle)
            flank = np.cross(way, (0, 1, 0))
            for k in (-1, 1):
                hook = np.array((claws-.008*way, claws+.020*way+.010*k*flank+(0, .010, 0), claws+.036*way+.015*k*flank+(0, -.010, 0)))
                foot = NAMES.index(limb+'Hoof'+side)
                parts.append(tube(hook*(sign, 1, 1), (.0060, .0045, .0015), lambda t: np.eye(len(JOINTS))[np.full(len(t), foot)], level+1, .85))
    return parts


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    high, low = body()
    highs = [high]+[wing_high(w) for w in WINGS]
    select(*highs[1:], high)
    bpy.ops.object.join()
    target = build.level(low, 1)
    select(flat('Wings', [wing_low(w, 48, 18, both=False) for w in WINGS]), target)
    bpy.ops.object.join()
    build.SIZE = 1024
    maps = heal(build.bake(high, target))
    # Spread for the bake, one wing shades the other, and the rays find no thin sheet. Folded
    # wings lie differently: give them open sky, and light that comes through between the veins.
    for x0, y0, w, h in ATLAS.values():
        area = tuple(slice(int(k*build.SIZE)-6, int((k+size)*build.SIZE)+6) for k, size in ((y0, h), (x0, w)))
        paint = maps['paint'][area][..., :3].mean(-1, keepdims=True)
        maps['sky'][area] = 1
        maps['flesh'][area] = .62-.42*ramp(paint, .08, .22)
    build.save(build.MODELS / f'Fauna/{NAME}Hide.png', np.dstack((build.srgb(maps['paint'][..., :3]), maps['code'][..., 0])))
    build.save(build.MODELS / f'Fauna/{NAME}Form.png', np.dstack((maps['normal'][..., :2], maps['sky'][..., 0], maps['flesh'][..., 0])))
    levels = []
    for level, (ratio, size) in enumerate(((1, (18, 8)), (.34, (10, 5)), (.10, (6, 3)), (.035, (4, 2)))):
        ob = build.level(low, ratio)
        select(flat('Wings', [wing_low(w, *size, sign) for w in WINGS for sign in (-1, 1)]), ob)
        bpy.ops.object.join()
        build.settle_weights(ob)
        levels.append(build.pack_level(ob, None, extras(level)))
    build.write(Skeleton(NAME, JOINTS), levels)


def show(out):
    """The pack as the game reads it, wings spread as they are sculpted."""
    import look
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _, levels = look.load(NAME)
    rows, _, faces = levels[0]
    for kind, some in (('Skin', rows[faces[:, 0], 16] == 0), ('Loose', rows[faces[:, 0], 16] != 0)):
        used, order = np.unique(faces[some], return_inverse=True)
        ob = make(kind, rows[used, :3], order.reshape(-1, 3), rows[used, 3:6])
        corner = np.empty(len(ob.data.loops), np.int32)
        ob.data.loops.foreach_get('vertex_index', corner)
        ob.data.uv_layers.new().uv.foreach_set('vector', rows[used][corner, 10:12].ravel())
        if kind == 'Skin':
            ob.data.materials.append(look.material(NAME, False))
        else:
            mat = bpy.data.materials.new('Loose')
            mat.use_nodes = True
            tint = np.where(rows[used, 16:17] == 1, (.012, .009, .007), np.where(rows[used, 18:19] > .5, (.40, .13, .03), (.70, .62, .46)))
            ob.data.color_attributes.new('Paint', 'FLOAT_COLOR', 'POINT').data.foreach_set('color', np.column_stack((tint, np.ones(len(used)))).astype('f').ravel())
            node = mat.node_tree.nodes.new('ShaderNodeVertexColor')
            node.layer_name = 'Paint'
            shade = mat.node_tree.nodes['Principled BSDF']
            shade.inputs['Roughness'].default_value = .2
            mat.node_tree.links.new(node.outputs[0], shade.inputs['Base Color'])
            ob.data.materials.append(mat)
    a = lambda *p: np.array(p, float)
    look.shoot({'over': (a(1.7, 2.6, 1.9), a(0, .15, .05), 40), 'face': (a(.75, .55, 1.35), a(0, .22, .22), 30),
                'side': (a(1.9, .35, .05), a(0, .2, -.05), 32), 'top': (a(.01, 3.4, 0), a(0, .2, 0), 42)}, ['over', 'face', 'side', 'top'], out)


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    main()
    if '--look' in args:
        show(Path(args[args.index('--look')+1]))
