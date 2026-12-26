"""Sounder plate lofts. Coordinates in deck metres, +X starboard, +Z forward."""
from bisect import bisect_right
from collections import defaultdict
from functools import lru_cache
from math import cos, pi, sin, tau

import bpy
from mathutils import Vector as V

X, Y, Z = V((1,0,0)), V((0,1,0)), V((0,0,1))
copper = 'K / deep ocean enamel'
graphite = 'K / ablation shield'
ceramic = 'K / ceramic hatches'
rim = 'K / burnished petrol'
enamel = 'K / opaline titanium'
nickel = 'K / bright reveal'
seal = 'K / rubber'
steel = 'K / seam stainless'
gap = 'K / air gap'
slate = 'K / gunmetal'
lamp = 'K / warm locator'


def palette():
    # Keep the skin IDs so curvature, thermal scarring and dents act on the
    # same laminate as the existing pressure vessel.
    for name, low, high, metal, rough, scale in (
        (graphite, '1D2937','253443', .48,.38, 131),
        (copper, 'D38319','E19828', .36,.332, 148),
        (rim, 'A45316','B9611C', .66,.29, 174),
        (enamel, '35465B','405168', .41,.34, 183)
    ):
        tree = bpy.data.materials[name].node_tree
        bs = tree.nodes.get('Principled BSDF')
        bs.inputs['Metallic'].default_value = metal
        bs.inputs['Roughness'].default_value = rough
        tex = tree.nodes.new('ShaderNodeTexNoise')
        tex.inputs['Scale'].default_value = scale
        coord = tree.nodes.new('ShaderNodeTexCoord')
        tree.links.new(coord.outputs['Object'],tex.inputs['Vector'])
        ramp = tree.nodes.new('ShaderNodeValToRGB')
        for stop, value in zip(ramp.color_ramp.elements,(low,high)):
            stop.color = tuple((int(value[k:k+2],16)/255)**2.2 for k in (0,2,4))+(1,)
        tree.links.new(tex.outputs['Fac'],ramp.inputs['Fac'])
        tree.links.new(ramp.outputs['Color'],bs.inputs['Base Color'])


def clamp(t):
    return max(0,min(1,t))


def ease(start,end,t):
    f = clamp((t-start)/(end-start))
    return f*f*(3-2*f)


def line(a,b,n):
    return [a+(b-a)*i/n for i in range(n+1)]


def loft(rows):
    """Cubic station interpolation with monotone tangents, as on the shared rig."""
    keys, *columns = zip(*rows)
    tangents = []
    for c in columns:
        slopes = [(v-u)/(b-a) for a,b,u,v in zip(keys,keys[1:],c,c[1:])]
        tangents.append([slopes[0]]+[0 if a*b<=0 else 2*a*b/(a+b)
                        for a,b in zip(slopes,slopes[1:])]+[slopes[-1]])

    @lru_cache(2048)
    def sample(t):
        k = max(0,min(len(keys)-2,bisect_right(keys,t)-1))
        h = keys[k+1]-keys[k]
        x = clamp((t-keys[k])/h)
        f = x*x*(3-2*x)
        return tuple(c[k]*(1-f)+c[k+1]*f + h*x*(1-x)*((1-x)*d[k]-x*d[k+1])
                     for c,d in zip(columns,tangents))
    return sample


parts = defaultdict(lambda:([],[]))


def sheet(assembly,material,grid,face=None,closed=False):
    """Batch adjacent and repeated details into a single draw per finish."""
    verts, faces = parts[assembly,material]
    offset = len(verts)
    n = len(grid[0])
    for row in grid:
        assert len(row)==n
        verts.extend(row)
    flip = False
    if face is not None:
        k,i = (len(grid)-1)//2,(n-1)//2
        origin = grid[k][i]
        flip = (grid[k][i+1]-origin).cross(grid[k+1][i]-origin).dot(face)<0
    for j in range(len(grid)-1):
        base = offset+j*n
        for i in range(n if closed else n-1):
            u,v = base+i,base+(i+1)%n
            f = (u,v,v+n,u+n)
            faces.append(f[::-1] if flip else f)


def pipe(assembly,material,path,radius,n=8,closed=False):
    # Parallel transport avoids a twist in the elbow of a return line.
    rows = []
    across = None
    for i,p in enumerate(path):
        tangent = (path[(i+1)%len(path) if closed else min(i+1,len(path)-1)]-
                   path[i-1 if closed else max(0,i-1)]).normalized()
        if across is None:
            across = tangent.orthogonal().normalized()
        normal = tangent.cross(across).normalized()
        across = normal.cross(tangent).normalized()
        rows.append([p+radius*(cos(a)*across+sin(a)*normal) for a in line(0,tau,n)[:-1]])
    if closed:
        rows.append(rows[0])
    elif n>6:
        # Round caps sit above fasteners and inside plumbing sockets.
        rows.insert(0,[path[0].lerp(p,.90) for p in rows[0]])
        rows.append([path[-1].lerp(p,.90) for p in rows[-1]])
    sheet(assembly,material,rows,closed=True)
    if not closed:
        verts, faces = parts[assembly,material]
        start = len(verts)-n*len(rows)
        faces.extend([tuple(range(start,start+n))[::-1],tuple(range(len(verts)-n,len(verts)))])


def corner_rect(bounds,radius,n=6):
    left,right,bottom,top = bounds
    return [(u+radius*cos(a),v+radius*sin(a))
            for i,(u,v) in enumerate(((right-radius,top-radius),(left+radius,top-radius),
                                     (left+radius,bottom+radius),(right-radius,bottom+radius)))
            for a in line(i*pi*.5,(i+1)*pi*.5,n)]


def trim(assembly,material,fn,bounds,radius,profiles,face,fill=False):
    # Profiles are (inset, relief), measured from the seating surface.
    rows = [[fn(u,v,h) for u,v in corner_rect((bounds[0]+r,bounds[1]-r,bounds[2]+r,bounds[3]-r),radius-r)]
            for r,h in profiles]
    sheet(assembly,material,rows,face,True)
    if fill:
        verts, faces = parts[assembly,material]
        ring = rows[-1]
        winding = (ring[7]-ring[0]).cross(ring[14]-ring[0]).dot(face)
        f = tuple(range(len(verts)-len(ring),len(verts)))
        faces.append(f if winding>0 else f[::-1])


def bolts(assembly,fn,locations,r=.017):
    for u,v in locations:
        pipe(assembly,nickel,[fn(u,v,-.004),fn(u,v,.006)],r,12)
        pipe(assembly,gap,[fn(u,v,.005),fn(u,v,.007)],r*.47,6)


def lens(index,side):
    # Match the acoustic and electrical fixture on the donor rig. The names
    # in KST1 distinguish the ten original lens positions on each side.
    index += 10 if side<0 else 0
    return f"Refractor.{index:03d}" if index else "Refractor"


def assemble():
    group = bpy.data.collections.new("Sounder")
    bpy.context.scene.collection.children.link(group)
    for (name,material),(vertices,faces) in parts.items():
        plate = bpy.data.meshes.new(name)
        plate.from_pydata([(-z,-x,2.25+y) for x,y,z in vertices],[],faces)
        plate.materials.append(bpy.data.materials[material])
        plate.update()
        if plate.validate(verbose=True):
            raise ValueError(f"Invalid geometry on {name}/{material}")
        plate.polygons.foreach_set("use_smooth",[len(f)==4 for f in faces])
        obj = bpy.data.objects.new(name,plate)
        obj["part"] = name
        group.objects.link(obj)
    bpy.context.view_layer.update()
    return group
