"""The cargo cut must split even a triangle with every corner outside the bay."""
from pathlib import Path
import numpy as np
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'Blender/Sounder'))
from shipcut import crop,BEAM,BULKHEAD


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
print('PASS forward, aft, outboard, cross-bay donor clipping, area, winding, unit normals')
