"""Clip the donor's deck, machinery and hull once, offline, in ship coordinates."""
import gzip
import struct
import numpy as np

BULKHEAD = -9.30
BEAM = 2.47
# The shoulders swallow the wing. Its trailing edge would come out through
# the engine seat, so it stops short, inboard of the opening.
STUB, ROOT = -12.36, 3.45
# Kestrel hangs its engines beside a narrow stern. Sounder moves the pair out
# and up, into the middle of the shoulder. KestrelDrives.Seat holds the same
# offset for the exhaust, and the ship check compares the two.
ENGINES = 'Twin fixed thrust'
SEAT = (1.20,.20)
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
            p[3:] /= max(1e-8,np.linalg.norm(p[3:]))
            result.append(p)
        if db>=0:
            result.append(b)
        a = b
    return result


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
            for k in range(1,len(patch)-1):
                a,b,c = patch[0],patch[k],patch[k+1]
                if np.linalg.norm(np.cross(b[:3]-a[:3],c[:3]-a[:3]))>1e-10:
                    points.extend((a,b,c))
    if not points:
        return vertices,untouched
    indices = np.arange(len(vertices),len(vertices)+len(points),dtype='<i4').reshape(-1,3)
    return np.vstack((vertices,points)),np.vstack((untouched,indices))


def engines(vertices,faces):
    moved = vertices.copy()
    moved[:,0] += np.copysign(SEAT[0],vertices[:,0])
    moved[:,1] += SEAT[1]
    return moved,faces


def donor(source,materials,batches,pivots,adapt):
    removed = []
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
            if changed is None:
                if vertices[:,2].min()>=BULKHEAD:
                    continue
                out,kept = crop(vertices,faces)
                if path in ('Kestrel/Upper aeroshell','Kestrel/Lower monocoque'):
                    for left,right in ((ROOT,np.inf),(-np.inf,-ROOT)):
                        out,kept = crop(out,kept,STUB,left,right)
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
