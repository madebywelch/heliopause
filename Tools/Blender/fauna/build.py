"""Build a creature. Run blender -b -P Tools/Blender/fauna/build.py -- reedhart

Sculpts the body, remeshes it, unwraps, bakes, binds, and writes the mesh to
Assets/Heliopause/Models/Resources and its two maps to Models/Fauna. --quick
skips the bake. look.py renders the result. --sketch OUT side,head renders the
painted sculpt itself in under a minute and writes no game files.
"""
import functools
import gzip
import importlib
import math
import struct
import sys
import time
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import sculpt as shapes  # noqa: E402
from sculpt import Volume, smoothstep  # noqa: E402

MODELS = Path(__file__).resolve().parents[3] / 'Assets/Heliopause/Models'
SIZE = 2048
print = functools.partial(print, flush=True)  # noqa: A001 Blender buffers a piped log
MAGIC = 0x314e4146  # FAN1


def noise_field(seed=7):
    """Smooth value noise over a 64 cell lattice, from -1 to 1."""
    lattice = np.random.default_rng(seed).uniform(-1, 1, (64, 64, 64)).astype(np.float32)

    def octave(p):
        i = np.floor(p).astype(int)
        f = p - i
        f = f * f * (3 - 2 * f)
        out = 0
        for c in range(8):
            o = np.array([c >> 2 & 1, c >> 1 & 1, c & 1])
            w = np.prod(np.where(o, f, 1 - f), 1)
            k = (i + o) & 63
            out = out + w * lattice[k[:, 0], k[:, 1], k[:, 2]]
        return out

    def noise(points, cycles):
        p = points * cycles
        return (octave(p) + .5 * octave(p * 2.03 + 11.7) + .25 * octave(p * 4.11 + 5.3)) / 1.3
    return noise


def to_blender(points):
    return points[:, [0, 2, 1]]


def make(name, points, faces, normals=None):
    """Faces come wound for Unity. The axis swap mirrors them back."""
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(to_blender(points).astype(np.float64), [], [tuple(f)[::-1] for f in faces] if isinstance(faces, list) else faces[:, ::-1])
    mesh.shade_smooth()
    if normals is not None:
        mesh.normals_split_custom_set_from_vertices(to_blender(normals))
    ob = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def select(*obs):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in obs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = obs[-1]


def coords(mesh):
    p = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get('co', p)
    return p.reshape(-1, 3)[:, [0, 2, 1]]


def triangles(mesh):
    mesh.calc_loop_triangles()
    n = len(mesh.loop_triangles)
    v, l = np.empty(n * 3, np.int32), np.empty(n * 3, np.int32)
    mesh.loop_triangles.foreach_get('vertices', v)
    mesh.loop_triangles.foreach_get('loops', l)
    return v.reshape(-1, 3), l.reshape(-1, 3)


def edges(mesh):
    e = np.empty(len(mesh.edges) * 2, np.int32)
    mesh.edges.foreach_get('vertices', e)
    return e.reshape(-1, 2)


class Parts:
    """Which additions a point of skin belongs to, and how near it is to the rest."""

    def __init__(self, sculpt, points):
        names = np.array(sorted({p for p, *_ in sculpt.steps if p}))
        d = np.array([sculpt.at(points, (n,)) for n in names])
        self.name = names[d.argmin(0)]
        share = np.exp(-(d - d.min(0)) / .009)
        self.share = dict(zip(names, share / share.sum(0)))

    def __call__(self, *names):
        """Soft membership, so that paint does not stop at a seam."""
        return sum(self.share[n] for n in names)


def spread(values, edge, times):
    """Average over neighbours."""
    n = len(values)
    count = np.maximum(np.bincount(edge.ravel(), minlength=n), 1)
    a, b = np.concatenate([edge[:, 0], edge[:, 1]]), np.concatenate([edge[:, 1], edge[:, 0]])
    flat = values.reshape(n, -1)
    for _ in range(times):
        flat = np.column_stack([np.bincount(a, c[b], n) / count for c in flat.T]).astype(np.float32)
    return flat.reshape(values.shape)


def high(species, sculpt, noise, fine):
    volume = Volume(sculpt, species.axes(fine))
    volume.skin(.013, species.slack)
    points, quads = volume.surface()
    points = volume.settle(volume.metres(points), 1)
    normals = volume.normal(points)
    part = Parts(sculpt, points)
    rise = species.relief(points, part, noise)
    for course, lift, width in species.veins():
        course = np.array(course, np.float32)
        t = np.linspace(0, len(course) - 1, 60)
        line = np.column_stack([np.interp(t, np.arange(len(course)), course[:, i]) for i in range(3)])
        # Wander a little, then lie on the skin.
        line += .006 * np.column_stack([noise(line + 9 * i, 14) for i in range(3)])
        for _ in range(12):
            line = volume.settle(line, 1)
        q = np.column_stack([np.abs(points[:, 0]), points[:, 1:]])
        near = np.nonzero(np.all((q > line.min(0) - .02) & (q < line.max(0) + .02), 1))[0]
        d = np.sqrt(((q[near][:, None] - line[None]) ** 2).sum(2)).min(1)
        rise[near] += lift * np.exp(-(d / width) ** 2)
    points = points + normals * rise[:, None]
    ob = make('Sculpt', points, quads)
    edge = edges(ob.data)
    n = np.empty(len(points) * 3, np.float32)
    ob.data.vertex_normals.foreach_get('vector', n)
    n = n.reshape(-1, 3)[:, [0, 2, 1]]
    # Hollows collect dirt and lose their hair.
    hollow = ((spread(points, edge, 6) - points) * n).sum(1)
    cavity = smoothstep(.00008, .0010, hollow)
    colour, code = species.paint(points, n, part, noise, cavity)
    data = ob.data.color_attributes.new('Paint', 'FLOAT_COLOR', 'POINT')
    data.data.foreach_set('color', np.column_stack([colour, code]).astype(np.float32).ravel())
    code_data = ob.data.attributes.new('Code', 'FLOAT', 'POINT')
    code_data.data.foreach_set('value', code.astype(np.float32))
    # Light passes through ears. Legs and lids are as thin but hold bone.
    solid = ob.data.attributes.new('Solid', 'FLOAT', 'POINT')
    dense = species.solid(points, part, noise) if hasattr(species, 'solid') else 1 - part(*species.THIN)
    solid.data.foreach_set('value', dense.astype(np.float32))
    print('high', len(points))
    return ob, volume


def largest(points, faces, count=1):
    """The outer skin alone, or that of each of several bodies. Pockets sealed inside the skull only confuse the remesher."""
    label = np.arange(len(points))
    width = faces.shape[1]
    pairs = np.concatenate([faces[:, [i, (i + 1) % width]] for i in range(width)])
    while True:
        new = label.copy()
        np.minimum.at(new, pairs[:, 0], label[pairs[:, 1]])
        np.minimum.at(new, pairs[:, 1], label[pairs[:, 0]])
        new = new[new]
        if np.array_equal(new, label):
            break
        label = new
    keep = np.isin(label, np.argsort(-np.bincount(label), kind='stable')[:count])
    return points[keep], (np.cumsum(keep) - 1)[faces[keep[faces[:, 0]]]]


def low(species, sculpt, volume):
    """Quads follow curvature in the layout space, which magnifies the face."""
    coarse = Volume(sculpt.without(*species.THIN), species.layout())
    coarse.skin(.013, species.slack)
    points, quads = largest(*coarse.surface())
    print('layout', len(points))
    # The remesher refuses edges of no length, which a grid crossing can leave.
    points = points + np.random.default_rng(0).normal(0, .004, points.shape)
    source = make('Layout', points, quads)
    best = None
    # The remesher sometimes pinches a thin limb shut. Keep the seed whose
    # polygons, not just their corners, stay closest to the sculpt, and of that
    # seed the better half.
    for seed in range(1, 13) if species.SEED is None else [species.SEED]:
        ob = source.copy()
        ob.data = source.data.copy()
        bpy.context.scene.collection.objects.link(ob)
        select(ob)
        bpy.ops.object.quadriflow_remesh(mode='FACES', target_faces=species.FACES, seed=seed, use_mesh_symmetry=False,
                                         use_preserve_sharp=False, use_preserve_boundary=False)
        points = coarse.settle(coarse.metres(coords(ob.data)), 4)
        # Even out the polygons without letting them leave the surface.
        for _ in range(2):
            points = coarse.settle(points + .5 * (spread(points, edges(ob.data), 1) - points), 3)
        ob.data.vertices.foreach_set('co', to_blender(points).astype(np.float32).ravel())
        ob.data.update()
        centre = np.empty(len(ob.data.polygons) * 3, np.float32)
        ob.data.polygons.foreach_get('center', centre)
        centre = centre.reshape(-1, 3)[:, [0, 2, 1]]
        gap = np.abs(coarse.at(centre))
        # Lids are the first thing a player sees and are thinner than the rest.
        lids = 60 * np.maximum(gap - .0008, 0) ** 2 * (species.EYE.distance(centre) < 1.5)
        cost = (np.maximum(gap - .003, 0) ** 2 + lids) * 1e6
        worst = np.argsort(-cost)
        for side in (1, -1):
            half = centre[:, 0] * side > 0
            torn, far = float(cost[half].sum()), float(gap[half].max())
            print('seed', seed, 'LR'[side > 0], 'quads', half.sum(), f'torn {torn:.0f}, worst {far * 1000:.1f} mm at',
                  ' '.join('({:.2f} {:.2f} {:.2f})'.format(*centre[k]) for k in worst[half[worst]][:9:3]))
            if best is None or torn < best[0]:
                best = torn, ob, side, seed
    _, ob, side, seed = best
    # Both halves come from the better one.
    select(ob)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.symmetrize(direction='POSITIVE_X' if side > 0 else 'NEGATIVE_X', threshold=.0008)
    bpy.ops.mesh.delete_loose()
    bpy.ops.mesh.select_face_by_sides(number=4, type='GREATER')
    bpy.ops.mesh.quads_convert_to_tris()
    bpy.ops.object.mode_set(mode='OBJECT')
    points = coords(ob.data)
    print('kept seed', seed, 'LR'[side > 0], 'half, right', int((points[:, 0] > .001).sum()), 'left', int((points[:, 0] < -.001).sum()))
    ob.data.vertices.foreach_set('co', to_blender(np.where(np.abs(points[:, :1]) < .001, points, coarse.settle(points, 2))).astype(np.float32).ravel())
    ob.name = species.NAME
    ob.data.shade_smooth()
    thin = [make(part, p, f) for part, p, f in species.sheets(volume)]
    select(*thin, ob)
    bpy.ops.object.join()
    return ob


def unwrap(species, sculpt, ob):
    """Projected charts, with more texels where a player looks closely."""
    select(ob)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=.002, area_weight=.3)
    bpy.ops.object.mode_set(mode='OBJECT')
    mesh = ob.data
    centre = np.empty(len(mesh.polygons) * 3, np.float32)
    mesh.polygons.foreach_get('center', centre)
    part = Parts(sculpt, centre.reshape(-1, 3)[:, [0, 2, 1]]).name
    scale = np.array([species.TEXELS[p] for p in part])
    uv = np.empty(len(mesh.loops) * 2, np.float32)
    layer = mesh.uv_layers[0].uv
    layer.foreach_get('vector', uv)
    uv = uv.reshape(-1, 2)
    start = np.empty(len(mesh.polygons), np.int32)
    total = np.empty(len(mesh.polygons), np.int32)
    mesh.polygons.foreach_get('loop_start', start)
    mesh.polygons.foreach_get('loop_total', total)
    face = np.repeat(np.arange(len(start)), total)
    # Loops that share an edge and its coordinates belong to one island.
    vertex = np.empty(len(mesh.loops), np.int32)
    mesh.loops.foreach_get('vertex_index', vertex)
    key = np.unique(np.column_stack([vertex, np.round(uv * 1e5).astype(int)]), axis=0, return_inverse=True)[1].ravel()
    island = np.arange(len(start))
    while True:
        best = np.full(key.max() + 1, len(start))
        np.minimum.at(best, key, island[face])
        new = np.full(len(start), len(start))
        np.minimum.at(new, face, best[key])
        if np.array_equal(new, island):
            break
        island = new
    ids, island = np.unique(island, return_inverse=True)
    mean = np.bincount(island, scale) / np.bincount(island)
    middle = np.column_stack([np.bincount(island[face], uv[:, i]) / np.bincount(island[face]) for i in (0, 1)])
    k = island[face]
    uv = middle[k] + (uv - middle[k]) * mean[k][:, None]
    layer.foreach_set('vector', uv.astype(np.float32).ravel())
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=.0022, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')
    print('islands', len(ids))


def surface_material(high_ob, texture=None):
    mat = bpy.data.materials.new('Bake source')
    mat.use_nodes = True
    tree = mat.node_tree
    tree.nodes.clear()
    out = tree.nodes.new('ShaderNodeOutputMaterial')
    emit = tree.nodes.new('ShaderNodeEmission')
    high_ob.data.materials.clear()
    high_ob.data.materials.append(mat)
    tree.links.new(emit.outputs[0], out.inputs[0])
    if texture is None:
        paint = tree.nodes.new('ShaderNodeVertexColor')
        paint.layer_name = 'Paint'
    else:
        paint = tree.nodes.new('ShaderNodeTexImage')
        paint.image = texture
    code = tree.nodes.new('ShaderNodeAttribute')
    code.attribute_name = 'Code'
    open_sky = tree.nodes.new('ShaderNodeAmbientOcclusion')
    open_sky.samples = 32
    open_sky.inputs['Distance'].default_value = .13
    flesh = tree.nodes.new('ShaderNodeAmbientOcclusion')
    # The game mesh lies within a millimetre of the sculpt and would shade it.
    open_sky.only_local = flesh.only_local = True
    flesh.samples = 32
    flesh.inside = True
    flesh.inputs['Distance'].default_value = .035
    solid = tree.nodes.new('ShaderNodeAttribute')
    solid.attribute_name = 'Solid'
    thick = tree.nodes.new('ShaderNodeMath')
    thick.operation = 'MAXIMUM'
    tree.links.new(flesh.outputs['AO'], thick.inputs[0])
    tree.links.new(solid.outputs['Fac'], thick.inputs[1])
    sources = dict(paint=paint.outputs['Color'], code=code.outputs['Fac'], sky=open_sky.outputs['AO'], flesh=thick.outputs[0])
    return tree, emit, sources


def bake(high_ob, low_ob, texture=None):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = 'METAL'
    prefs.get_devices()
    scene.cycles.device = 'GPU'
    tree, emit, sources = surface_material(high_ob, texture)
    mat = bpy.data.materials.new('Bake target')
    mat.use_nodes = True
    low_ob.data.materials.clear()
    low_ob.data.materials.append(mat)
    node = mat.node_tree.nodes.new('ShaderNodeTexImage')
    mat.node_tree.nodes.active = node
    select(high_ob, low_ob)
    images = {}
    for name, samples in (('normal', 4), ('paint', 4), ('code', 4), ('sky', 24), ('flesh', 24)):
        image = bpy.data.images.new(name, SIZE, SIZE, float_buffer=True, is_data=True)
        node.image = image
        scene.cycles.samples = samples
        if name != 'normal':
            tree.links.new(sources[name], emit.inputs['Color'])
        bpy.ops.object.bake(type='NORMAL' if name == 'normal' else 'EMIT', use_selected_to_active=True, cage_extrusion=.0045,
                            max_ray_distance=.010, margin=12, margin_type='EXTEND', normal_space='TANGENT')
        px = np.empty(SIZE * SIZE * 4, np.float32)
        image.pixels.foreach_get(px)
        images[name] = px.reshape(SIZE, SIZE, 4)
        print('baked', name)
    return images


def save(path, pixels):
    """8 bit PNG written by hand, because Blender would premultiply alpha."""
    import zlib
    rows = np.clip(pixels[::-1] * 255 + .5, 0, 255).astype(np.uint8)
    raw = b''.join(b'\0' + r.tobytes() for r in rows)
    chunk = lambda tag, data: struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', rows.shape[1], rows.shape[0], 8, 6, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def bind(species, sculpt, ob):
    """Hard claims by the nearest bone of the same part, diffused over the skin."""
    points = coords(ob.data)
    part = Parts(sculpt, points).name
    names = [b[0] for b in species.bones()]
    best = np.full(len(points), np.inf)
    claim = np.zeros(len(points), int)
    side = np.where(points[:, 0] < 0, 'L', 'R')
    for i, (name, _, a, b) in enumerate(species.bones()):
        if b is None:
            continue
        group = species.region(name)
        ok = np.isin(part, group)
        if name[-1] in 'LR':
            ok &= side == name[-1]
        a, b = np.array(a), np.array(b)
        t = np.clip((points - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
        d = np.linalg.norm(points - a - t[:, None] * (b - a), axis=1)
        # A joint is a plane across the limb, not a sphere round its end.
        d += .4 * np.maximum(0, -((points - a) @ (b - a)) / np.linalg.norm(b - a))
        d = np.where(ok, d, np.inf)
        claim = np.where(d < best, i, claim)
        best = np.minimum(best, d)
    assert np.isfinite(best).all(), 'Skin without a bone in ' + str(set(part[~np.isfinite(best)]))
    w = np.zeros((len(points), len(names)), np.float32)
    w[np.arange(len(points)), claim] = 1
    edge = edges(ob.data)
    length = np.linalg.norm(points[edge[:, 0]] - points[edge[:, 1]], axis=1)
    count = np.maximum(np.bincount(edge.ravel(), minlength=len(points)), 1)
    size = (np.bincount(edge[:, 0], length, len(points)) + np.bincount(edge[:, 1], length, len(points))) / count
    times = 90
    share = np.minimum(1, (species.reach(points, part) / np.maximum(size, 1e-4)) ** 2 / times)[:, None].astype(np.float32)
    for _ in range(times):
        w += share * (spread(w, edge, 1) - w)

    def weight(name, amount):
        amount = np.clip(np.asarray(amount, np.float32), 0, 1)
        i = names.index(name)
        w[:] *= (1 - amount)[:, None]
        w[:, i] += amount
    species.special(points, part, weight)
    if hasattr(species, 'drape'):
        w = species.drape(points, names, w)  # Flat skins are shared out by hand
    order = np.argsort(-w, 1)[:, :4]
    top = np.take_along_axis(w, order, 1)
    top /= top.sum(1, keepdims=True)
    return names, order, top, part


def level(ob, ratio):
    copy = ob.copy()
    copy.data = ob.data.copy()
    bpy.context.scene.collection.objects.link(copy)
    if ratio < 1:
        mod = copy.modifiers.new('Reduce', 'DECIMATE')
        mod.ratio = ratio
        mod.use_collapse_triangulate = True
        select(copy)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    return copy


def pack_level(ob, volume, extras):
    """Split skin at UV seams, append the loose parts and return arrays."""
    mesh = ob.data
    points = coords(mesh)
    if volume is None:
        normals = np.array([v.normal[:] for v in mesh.vertices])[:, [0, 2, 1]]
    else:
        normals = volume.normal(points)
        mesh.normals_split_custom_set_from_vertices(to_blender(normals))
    mesh.calc_tangents()
    n = len(mesh.loops)
    vertex = np.empty(n, np.int32)
    mesh.loops.foreach_get('vertex_index', vertex)
    tangent, sign, uv = np.empty(n * 3, np.float32), np.empty(n, np.float32), np.empty(n * 2, np.float32)
    mesh.loops.foreach_get('tangent', tangent)
    mesh.loops.foreach_get('bitangent_sign', sign)
    mesh.uv_layers[0].uv.foreach_get('vector', uv)
    tangent, uv = tangent.reshape(-1, 3)[:, [0, 2, 1]], uv.reshape(-1, 2)
    key = np.column_stack([vertex, np.round(uv * 16384), sign]).astype(np.int64)
    _, first, inverse = np.unique(key, axis=0, return_index=True, return_inverse=True)
    inverse = inverse.ravel()
    t = np.zeros((len(first), 3), np.float64)
    np.add.at(t, inverse, tangent)
    t /= np.maximum(np.linalg.norm(t, axis=1, keepdims=True), 1e-9)
    v = vertex[first]
    group = np.zeros((len(points), 4), np.uint8)
    amount = np.zeros((len(points), 4), np.float32)
    for i in range(4):
        for name, target in ((f'bone{i}', group), (f'weight{i}', amount)):
            data = np.empty(len(points), np.float32)
            mesh.attributes[name].data.foreach_get('value', data)
            target[:, i] = np.round(data) if target is group else data
    out = dict(p=points[v], n=normals[v], t=np.column_stack([t, -sign[first]]), uv=uv[first],
               b=group[v], w=amount[v], x=np.zeros((len(v), 4), np.float32))
    faces = inverse[triangles(mesh)[1]][:, ::-1]
    for extra in extras:
        faces = np.concatenate([faces, extra['faces'] + len(out['p'])])
        for k in out:
            out[k] = np.concatenate([out[k], extra[k].astype(out[k].dtype)])
    out['faces'] = faces
    return out


def attach(ob, order, top):
    """Weights ride through decimation as vertex groups, then settle as attributes."""
    for i in range(order.max() + 1):
        group = ob.vertex_groups.new(name=str(i))
        rows, cols = np.nonzero(order == i)
        for r, c in zip(rows.tolist(), cols.tolist()):
            if top[r, c] > .002:
                group.add([r], float(top[r, c]), 'REPLACE')


def settle_weights(ob):
    mesh = ob.data
    n = len(mesh.vertices)
    order, top = np.zeros((n, 4), np.float32), np.zeros((n, 4), np.float32)
    for v in mesh.vertices:
        g = sorted(((e.weight, e.group) for e in v.groups), reverse=True)[:4]
        total = sum(e[0] for e in g)
        for i, (w, k) in enumerate(g):
            order[v.index, i], top[v.index, i] = k, w / total
    for i in range(4):
        for name, data in ((f'bone{i}', order[:, i]), (f'weight{i}', top[:, i])):
            mesh.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', data.copy())


def write(species, levels):
    """Unity reads this back in Runtime/FaunaRig.cs. Keep the two in step."""
    bones = species.bones()
    names = [b[0] for b in bones]
    out = [struct.pack('<III', MAGIC, len(bones), len(levels))]
    hinges = species.hinges()
    for name, parent, pivot, _ in bones:
        raw = name.encode()
        turn, neutral = hinges.get(name, ((1, 0, 0), 0))
        out.append(struct.pack('<B', len(raw)) + raw
                   + struct.pack('<h7f', names.index(parent) if parent else -1, *pivot, *turn, neutral))
    for m in levels:
        n = len(m['p'])
        out.append(struct.pack('<II', n, m['faces'].size))
        row = np.concatenate([m['p'], m['n'], m['t'], m['uv'], m['w'], m['x']], 1).astype('<f4')
        out += [row.tobytes(), m['b'].astype(np.uint8).tobytes(), m['faces'].astype('<u4').tobytes()]
        print('level', n, 'vertices', len(m['faces']), 'triangles')
    path = MODELS / f'Resources/{species.NAME}.bytes'
    path.write_bytes(gzip.compress(b''.join(out), 9, mtime=0))
    print('wrote', path, path.stat().st_size)


def sketch(species, high_ob, volume, out, views):
    import look
    bones = species.bones()
    names = [b[0] for b in bones]
    mat = bpy.data.materials.new('Sketch')
    mat.use_nodes = True
    shade = mat.node_tree.nodes['Principled BSDF']
    shade.inputs['Roughness'].default_value = .55
    paint = mat.node_tree.nodes.new('ShaderNodeVertexColor')
    paint.layer_name = 'Paint'
    mat.node_tree.links.new(paint.outputs['Color'], shade.inputs['Base Color'])
    high_ob.data.materials.append(mat)
    parts = species.extras(names, 0, volume, lambda at: (np.zeros((len(at), 4), np.uint8), np.zeros((len(at), 4), np.float32)))
    tint = {1: (.012, .009, .007), 2: species.STRAND, 3: (.27, .085, .08), 4: (.42, .34, .22)}
    for kind, colour in tint.items():
        some = [p for p in parts if p['x'][0, 0] == kind]
        if not some:
            continue
        start = np.cumsum([0] + [len(p['p']) for p in some])
        ob = make('Loose', np.concatenate([p['p'] for p in some]), np.concatenate([p['faces'] + s for p, s in zip(some, start)]),
                  np.concatenate([p['n'] for p in some]))
        plain = bpy.data.materials.new('Loose')
        plain.use_nodes = True
        plain.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (*colour, 1)
        plain.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = .12 if kind == 1 else .35 if kind == 4 else .5
        ob.data.materials.append(plain)
    same = getattr(species, 'FRAMING', {})  # Joints that stand in for those the shots are framed by
    at = [(n, 0, np.array(pivot)) for n, _, pivot, _ in bones]
    look.shoot(look.frame(at + [(n, 0, p) for n, other in same.items() for b, _, p in at if b == other], coords(high_ob.data)), views, Path(out))


def main():
    args = sys.argv[sys.argv.index('--') + 1:]
    species = importlib.import_module(args[0])
    quick = '--quick' in args
    shapes.SOFT = getattr(species, 'SOFT', shapes.SOFT)
    start = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    noise = noise_field()
    sculpt = species.sculpt()
    drawn = args.index('--sketch') if '--sketch' in args else 0
    high_ob, volume = high(species, sculpt, noise, 1.2 if drawn else 1.4 if quick else .8)
    if drawn:
        sketch(species, high_ob, volume, args[drawn + 1], args[drawn + 2].split(','))
        print(f'sketched in {time.time() - start:.0f} s')
        return
    low_ob = low(species, sculpt, volume)
    names, order, top, part = bind(species, sculpt, low_ob)
    unwrap(species, sculpt, low_ob)
    attach(low_ob, order, top)
    if not quick:
        low_ob.data.normals_split_custom_set_from_vertices(to_blender(volume.normal(coords(low_ob.data))))
        images = bake(high_ob, low_ob)
        save(MODELS / f'Fauna/{species.NAME}Hide.png', np.concatenate([srgb(images['paint'][..., :3]), images['code'][..., :1]], 2))
        save(MODELS / f'Fauna/{species.NAME}Form.png', np.concatenate([images['normal'][..., :2], images['sky'][..., :1], images['flesh'][..., :1]], 2))
    points = coords(low_ob.data)

    def skin(at):
        near = np.array([((points - q) ** 2).sum(1).argmin() for q in at])
        return order[near].astype(np.uint8), top[near]
    levels = []
    for i, ratio in enumerate((1,) + species.LEVELS):
        ob = level(low_ob, ratio)
        settle_weights(ob)
        levels.append(pack_level(ob, volume, species.extras(names, i, volume, skin)))
    write(species, levels)
    print(f'built in {time.time() - start:.0f} s')


if __name__ == '__main__':
    main()
