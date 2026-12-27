"""The cargo cut must split even a triangle with every corner outside the bay."""
from pathlib import Path
import numpy as np
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'Blender/Sounder'))
from shipcut import crop,engines,BEAM,BULKHEAD,ROOT,SEAT,STUB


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

# The wing keeps its root beside the hold and loses the tip inside the housing.
wing=np.array([(x,0,z,0,1,0) for x,z in ((2,-13),(6,-13),(6,-11),(2,-11))],dtype=np.float32)
points,indices=crop(wing,np.array([[0,1,2],[0,2,3]],dtype=np.int32),STUB,ROOT,np.inf)
p,q,r=points[indices][:,:,:3].transpose(1,0,2)
assert abs(np.linalg.norm(np.cross(q-p,r-p),axis=1).sum()*.5-(8-(6-ROOT)*(STUB+13)))<1e-5
aft=points[indices][:,:,:3].reshape(-1,3)
assert not ((aft[:,2]<STUB-1e-5)&(aft[:,0]>ROOT+1e-5)).any()

# Both engine pairs go outboard by the same amount.
moved,_=engines(np.array([(-3.66,1.6,-12,0,0,1),(3.66,1.6,-12,0,0,1)],dtype=np.float32),None)
assert np.allclose(moved[:,0],(-3.66-SEAT[0],3.66+SEAT[0])) and np.allclose(moved[:,1],1.6+SEAT[1])
print('PASS forward, aft, outboard, cross-bay donor clipping, area, winding, unit normals, wing root, engine seat')
