"""The cargo cut must split even a triangle with every corner outside the bay."""
from pathlib import Path
from mathutils.bvhtree import BVHTree
import numpy as np
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'Blender/Sounder'))
from sounder_bulkhead import adapt
from shipcut import crop,engines,plates,BEAM,BULKHEAD,SEAT,STUB


def cut(points):
    vertices = np.array([(x,0,z,0,1,0) for x,z in points],dtype=np.float32)
    faces=np.array([[0,1,2]],dtype=np.int32)
    new,indices=crop(vertices,faces)
    triangles=new[indices]
    assert np.allclose(np.linalg.norm(triangles[:,:,3:],axis=2),1)
    if len(indices):
        assert np.all((triangles[:,:,0].min(axis=1)>=BEAM-1e-6) |
                      (triangles[:,:,0].max(axis=1)<=-BEAM+1e-6) |
                      (triangles[:,:,2].min(axis=1)>=BULKHEAD-1e-6))
    return triangles


assert len(cut([(-1,-10),(1,-11),(0,-12)]))==0
assert len(cut([(-1,-8),(1,-7),(0,-6)]))==1
assert len(cut([(-4,-11),(-3,-11),(-3,-10)]))==1

# The 32 m² triangle spans the full cut width at both ends of a 1.7 m cut.
clipped=cut([(-4,-11),(4,-11),(0,-3)])
p,q,r=clipped[:,:,:3].transpose(1,0,2)
size=np.cross(q-p,r-p)[:,1]
assert (size<0).all()
assert abs(-size.sum()*.5-(32-2*BEAM*1.7))<1e-5

# The wing ends in the cleft beside the hold, over its whole width.
wing=np.array([(x,0,z,0,1,0) for x,z in ((2,-13),(6,-13),(6,-11),(2,-11))],dtype=np.float32)
points,indices=crop(wing,np.array([[0,1,2],[0,2,3]],dtype=np.int32),STUB,-np.inf,np.inf)
p,q,r=points[indices][:,:,:3].transpose(1,0,2)
assert abs(np.linalg.norm(np.cross(q-p,r-p),axis=1).sum()*.5-4*(-11-STUB))<1e-5
assert points[indices][:,:,2].min()>=STUB-1e-5

# Both engine pairs go outboard by the same amount.
moved,_=engines(np.array([(-3.66,1.6,-12,0,0,1),(3.66,1.6,-12,0,0,1)],dtype=np.float32),None)
assert np.allclose(moved[:,0],(-3.66-SEAT[0],3.66+SEAT[0])) and np.allclose(moved[:,1],1.6+SEAT[1])

# A plate loses the corner that lies in a region. Both cut sides are closed
# down into the laminate and face the region.
laminate=BVHTree.FromPolygons([(-9,0,-9),(9,0,-9),(9,0,9),(-9,0,9)],[(0,1,2,3)])
plate=np.array([(x,.016,z,0,1,0) for x,z in ((2,-4),(4,-4),(4,4),(2,4))],dtype=np.float32)
points,indices=plates(plate,np.array([[0,2,1],[0,3,2]],dtype=np.int32),(((0,1,1),(1,0,3)),),laminate)
p,q,r=points[indices].transpose(1,0,2)
way=np.cross(q[:,:3]-p[:,:3],r[:,:3]-p[:,:3])*.5
size=np.linalg.norm(way,axis=1)
top=p[:,4]>.5
assert abs(size[top].sum()-13)<1e-4 and (way[top,1]>0).all()
assert abs(size[~top].sum()-(1+3)*.019)<1e-4
assert np.allclose(way[~top]/size[~top,None],p[~top,3:],atol=1e-4) and (p[~top][:,[3,5]].max(axis=1)>.99).all()

# The drive panel follows the reactor behind the cut, the cradle goes and the
# cabin stays.
def tile(x,y,z):
    return [(x+a,y+b,z,0,0,1) for a,b in ((0,0),(.1,0),(0,.1))]
points,indices=adapt(('','Kestrel joinery','',''),np.array(tile(0,1,-9.2)+tile(1.5,.5,-8)+tile(0,1,-3),dtype=np.float32),
                     np.arange(9,dtype=np.int32).reshape(-1,3))
assert np.allclose(np.sort(points[indices][:,0,:3],axis=0),np.sort([(1.685,1.04,-11.12),(0,1,-3)],axis=0))
print('PASS forward, aft, outboard, cross-bay donor clipping, area, winding, unit normals, wing end, engine seat, plate ends, drive panel')
