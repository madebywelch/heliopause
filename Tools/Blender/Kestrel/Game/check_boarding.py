"""Check the exported Kestrel mechanism, including contact with surrounding furniture.

Run after export.py, from the game repository root:
blender -b --factory-startup -t 2 --python-exit-code 1 -P Tools/Blender/Kestrel/Game/check_boarding.py

This checks the shipped triangles at sampled joint poses. It does not test the
Unity character controller or terrain, which require a running game.
"""
from collections import defaultdict
import gzip
from math import atan2, radians
from pathlib import Path
import struct

from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import numpy as np


model=Path(__file__).resolve().parents[4]/'Assets/Heliopause/Models/Resources/Kestrel.bytes'
parts=defaultdict(list)
pivots={}
stairs=('Inner flight','Outer flight','Inner aft rail','Inner fore rail','Outer aft rail','Outer fore rail')
doors=('Aft leaf','Fore leaf')
shutter=[f'Wind shutter {end} {i}' for end in ('Aft','Fore') for i in range(2)]


def load():
    with gzip.open(model,'rb') as f:
        def number():
            return struct.unpack('<i',f.read(4))[0]

        def text():
            return f.read(number()).decode()

        if f.read(4)!=b'KST1':
            raise ValueError('Unexpected Kestrel mesh format')
        for _ in range(number()):
            text()
            f.read(56)
        for _ in range(number()):
            path,name,group,material=(text() for _ in range(4))
            pivot=struct.unpack('<3f',f.read(12))
            nv,ni=number(),number()
            vertices=np.frombuffer(f.read(nv*24),'<f').reshape(-1,6)[:,:3]
            faces=np.frombuffer(f.read(ni*4),'<i').reshape(-1,3)
            if group in stairs or group in doors or group in shutter:
                pivots[group]=Vector(pivot)
            else:
                # Keep only fixed triangles in the complete swept volume.
                triangles=vertices[faces]
                mask=np.all((triangles.max(axis=1)>[2.60,-3,-6.98])&
                            (triangles.min(axis=1)<[8,3,-2.26]),axis=1)
                if not mask.any():
                    continue
                use,order=np.unique(faces[mask],return_inverse=True)
                vertices,faces=vertices[use],order.reshape(-1,3)
                group='Fixed'
            label=name.removeprefix('Entry  /  ').split('.')[0]
            parts[group].append((label,vertices,faces))
    missing=set(stairs+doors+tuple(shutter))-pivots.keys()
    if missing:
        raise ValueError(f'Export missing {sorted(missing)}')


def solid(name,pose):
    vertices,faces,labels=[],[],[]
    matrix=np.array(pose)
    for label,v,i in parts[name]:
        faces.extend((i+len(vertices)).tolist())
        vertices.extend((v@matrix[:3,:3].T+matrix[:3,3]).tolist())
        labels.extend([label]*len(i))
    return BVHTree.FromPolygons(vertices,faces,all_triangles=True),labels


def turn(name,radians_,axis='Z'):
    p=Matrix.Translation(pivots[name])
    return p@Matrix.Rotation(radians_,4,axis)@p.inverted()


# Keep synchronized with BoardingSteps.PoseKestrel. Test each part of the
# deployment separately so neither the short rail swing nor shutter is skipped.
def ramp(t,pitch):
    def phase(a,b):
        u=max(0,min(1,(t-a)/(b-a)))
        return u*u*(3-2*u)

    raised=90-58*phase(0,.30)
    angle=raised+(pitch-raised)*phase(.60,.89)
    inner=turn(stairs[0],radians(angle)+atan2(.1875,.289))
    outer=inner@turn(stairs[1],radians(-180*(1-phase(.26,.62))))
    grip=radians(90 if pitch==-44 else 90*(1-phase(.75,1)))
    result=[solid(stairs[0],inner),solid(stairs[1],outer)]
    for i,g in enumerate(stairs[2:]):
        swing=turn(g,-grip if i%2 else grip,Vector((.289,-.1875,0)))
        result.append(solid(g,(inner if i<2 else outer)@swing))
    return result


def wind(t):
    return [solid(g,Matrix.Translation((0,0,(-1 if i<2 else 1)*t*(.991 if i%2==0 else .526))))
            for i,g in enumerate(shutter)]


# Only mating surfaces at the pin, rail sockets, shutter runners and seals.
mates={frozenset(pair) for pair in (
    ('Axle','Fold lug'),('Fold bearing','Fold lug'),('Rail boots','Rail collars'),
    ('Rail boots','Grab rails'),('Runner','Crown rail'),('Runner','Keel rail'),('Sill seal','Stile'),
    ('Sill seal','Bottom sweep'),('Sill seal','Pressure web'),('Sill seal','Pressure edge'),
    ('Compression seal','Pressure edge'))}


def verify(stage,moving,fixed):
    for j,(tree,labels) in enumerate(moving):
        for other,names in fixed+moving[:j]:
            for a,b in tree.overlap(other):
                if frozenset((labels[a],names[b])) not in mates:
                    raise ValueError(f'{stage}: {labels[a]} intersects {names[b]}')


load()
shell=[solid('Fixed',Matrix.Identity(4))]
stowed=ramp(0,-33)
opened=wind(1)
for step in range(81):
    t=step/80
    verify(f'Wind cover {step}/80',wind(t),shell+stowed)
    for pitch in (-44,-41,-33.26,-9):
        verify(f'Stairs {pitch} degrees {step}/80',ramp(t,pitch),shell+opened)
    # The pressure skin and leading stile are a single rigid door.
    travel=Matrix.Translation((0,0,-1.653*t))
    for group in doors:
        verify(f'Hatch {step}/80',[solid(group,travel)],shell)
print('Boarding PASS, 324 stair poses, 81 weather cover positions, 81 door positions')
