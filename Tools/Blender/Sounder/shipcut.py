"""Clip the donor's deck, machinery and hull once, offline, in ship coordinates."""
import gzip
import struct
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

BULKHEAD = -9.30
BEAM = 2.47
# The shoulders swallow the wing. Aft of here they round away from the hold,
# and a wing that went on would jut out beside the engine seat.
STUB = -11.80
# Kestrel hangs its engines beside a narrow stern. Sounder moves the pair out
# and up, into the middle of the shoulder. KestrelDrives.Seat holds the same
# offset for the exhaust, and the ship check compares the two.
ENGINES = 'Twin fixed thrust'
SEAT = (1.20,.20)
# Kestrel's hull plates end shortly before Sounder's own skin rises through the
# laminate below them. Each region is taken out where a*|x|+b*z > c for all of
# its planes: freight roof, wheelhouse and pods, then freight keel, bow and pods.
PLATING = {
    'Kestrel/Upper aeroshell':(((0,-1,7.50),),((0,1,2.95),),((0,-1,5.45),(1,0,2.90))),
    'Kestrel/Lower monocoque':(((0,-1,8.80),),((.1,1,9.28),),((2,1,14.55),),((0,-1,6.55),(1,0,3.45)))
}
PLATES = ('Hull plating','Hull plating / ceramic','Ablation plating','Plating joints','Ablation joints')
LAMINATE = ('Lower shell','Topsides','Crown fairing','Lift well / aperture')
# White service plates belong to Kestrel's livery.
REPAINT = {('Hull plating / ceramic','K / ceramic hatches'):'K / opaline titanium'}
SOCKETS = ('Marker bed','Optical well','Marker bed • seal','Optical well • seal')


def sockets(path,vertices,faces):
    # Kestrel batches lamp sockets across the hull. Remove complete sockets
    # only at the four stations moved onto each side of the freight skin.
    z = vertices[:,2]
    moved = z < -5 if path=='Kestrel/Upper aeroshell' else (z < -9)|(z > 11)
    if not moved.any():
        return None
    mask = moved[faces]
    if np.any(mask.any(axis=1)!=mask.all(axis=1)):
        raise ValueError("Lamp trim spans multiple mounting stations")
    return vertices,faces[~mask[:,0]]


def half(poly,axis,value,sign):
    result = []
    if not poly:
        return result
    a = poly[-1]
    for b in poly:
        da,db = (a[axis]-value)*sign,(b[axis]-value)*sign
        if da*db < 0:
            p = a+(b-a)*(da/(da-db))
            p[axis] = value
            p[3:6] /= max(1e-8,np.linalg.norm(p[3:6]))
            result.append(p)
        if db>=0:
            result.append(b)
        a = b
    return result


def fan(patch):
    points = []
    for b,c in zip(patch[1:],patch[2:]):
        a = patch[0]
        if np.linalg.norm(np.cross(b[:3]-a[:3],c[:3]-a[:3]))>1e-10:
            points.extend((a[:6],b[:6],c[:6]))
    return points


def rejoin(vertices,untouched,points):
    if not points:
        return vertices,untouched
    indices = np.arange(len(vertices),len(vertices)+len(points),dtype='<i4').reshape(-1,3)
    return np.vstack((vertices,points)),np.vstack((untouched,indices))


def crop(vertices,faces,plane=BULKHEAD,left=-BEAM,right=BEAM):
    # Remove everything aft of the plane between two beams. Split only
    # boundary triangles so the surviving wing stubs still meet the drive
    # cradles exactly. Preserve the rest of each indexed mesh.
    if not len(faces):
        return vertices,faces
    tri = vertices[faces,:3]
    lo,hi = tri.min(axis=1),tri.max(axis=1)
    crossing = (lo[:,2]<plane)&(lo[:,0]<right)&(hi[:,0]>left)
    if not np.any(crossing):
        return vertices,faces
    inside = (hi[:,2]<=plane)&(hi[:,0]<=right)&(lo[:,0]>=left)
    untouched = faces[~crossing]
    points = []
    for abc in faces[crossing & ~inside]:
        polygon = list(vertices[abc])
        aft = half(polygon,2,plane,-1)
        for patch in (half(polygon,2,plane,1),half(aft,0,right,1),half(aft,0,left,-1)):
            points.extend(fan(patch))
    return rejoin(vertices,untouched,points)


def lip(a,b,skin):
    """Close the side of a cut plate, from its edge down into the laminate."""
    foot = []
    for p in (b,a):
        p = Vector(p[:3])
        q = skin.find_nearest(p)[0]
        foot.append(np.array(q+(q-p).normalized()*.003))
    # The return of a plate already stands on the laminate.
    if np.linalg.norm(foot[0]-foot[1])<.001:
        return []
    ring = [a[:3],b[:3],*foot]
    n = np.cross(ring[2]-ring[0],ring[3]-ring[1])
    n /= np.linalg.norm(n)
    return fan([np.concatenate((p,n)) for p in ring])


def plates(vertices,faces,regions,skin):
    """Take the regions out of the plates and close every edge that this leaves."""
    for region in regions:
        side = np.column_stack([a*abs(vertices[:,0])+b*vertices[:,2]-c for a,b,c in region])
        rows = np.hstack((vertices,side))
        hit = (side[faces].max(axis=1)>0).all(axis=1)
        planes = range(6,6+len(region))
        points = []
        for abc in faces[hit]:
            inner = list(rows[abc])
            for k in planes:
                points.extend(fan(half(inner,k,0,-1)))
                inner = half(inner,k,0,1)
            for a,b in zip(inner,inner[1:]+inner[:1]):
                if any(a[k]==b[k]==0 for k in planes):
                    points.extend(lip(a,b,skin))
        vertices,faces = rejoin(vertices,faces[~hit],points)
    return vertices,faces


def engines(vertices,faces):
    moved = vertices.copy()
    moved[:,0] += np.copysign(SEAT[0],vertices[:,0])
    moved[:,1] += SEAT[1]
    return moved,faces


def donor(source,materials,batches,pivots,adapt):
    removed,plating,laminate = [],[],[]
    with gzip.open(source,'rb') as stream:
        def size():
            return struct.unpack('<i',stream.read(4))[0]
        def tag():
            return stream.read(size()).decode()
        if stream.read(4)!=b'KST1':
            raise ValueError(f"Expected a KST1 asset at {source}")
        finishes = {tag():struct.unpack('<14f',stream.read(56)) for _ in range(size())}
        for _ in range(size()):
            key = path,name,parent,finish = tag(),tag(),tag(),tag()
            pivot = struct.unpack('<3f',stream.read(12))
            n,m = size(),size()
            vertices = np.frombuffer(stream.read(n*24),dtype='<f4').reshape(-1,6).copy()
            faces = np.frombuffer(stream.read(m*4),dtype='<i4').reshape(-1,3)
            changed = adapt(key,vertices,faces) if path.startswith('Kestrel/Engineering/') else None
            if name in SOCKETS:
                changed = sockets(path,vertices,faces)
            if name.endswith(ENGINES):
                changed = engines(vertices,faces)
            if name in PLATES:
                plating.append((key,pivot,vertices,faces))
                continue
            if path in PLATING and name.startswith(LAMINATE):
                laminate.append((vertices[:,:3],faces))
            if changed is None:
                if vertices[:,2].min()>=BULKHEAD:
                    continue
                out,kept = crop(vertices,faces)
                if path in ('Kestrel/Upper aeroshell','Kestrel/Lower monocoque'):
                    out,kept = crop(out,kept,STUB,-np.inf,np.inf)
                if kept is faces:
                    continue
            else:
                out,kept = changed
            if not len(kept):
                removed.append((path,name,finish))
                continue
            materials.setdefault(finish,finishes[finish])
            batches[key] = [out[kept.ravel()].astype('<f4')]
            pivots[key] = pivot
    if {key[1] for key,*_ in plating}!=set(PLATES):
        raise ValueError(f"Expected every part of {PLATES} in {source}")
    first = np.cumsum([0]+[len(v) for v,_ in laminate])
    skin = BVHTree.FromPolygons(np.concatenate([v for v,_ in laminate]).tolist(),
                                np.concatenate([f+k for (_,f),k in zip(laminate,first)]).tolist())
    for (path,name,parent,finish),pivot,vertices,faces in plating:
        out,kept = plates(vertices,faces,PLATING[path],skin)
        paint = REPAINT.get((name,finish),finish)
        if paint!=finish:
            removed.append((path,name,finish))
        materials.setdefault(paint,finishes[paint])
        batches[path,name,parent,paint] = [out[kept.ravel()].astype('<f4')]
        pivots[path,name,parent,paint] = pivot
    return removed


def omissions(stream,removed):
    """Describe deleted donor parts, including the old solid transom."""
    if not removed:
        raise ValueError("Sounder requires the Kestrel transom to be removed")
    stream.write(b'SND1')
    stream.write(struct.pack('<i',len(removed)))
    for key in sorted(removed):
        for tag in key:
            data=tag.encode()
            stream.write(struct.pack('<i',len(data)))
            stream.write(data)
