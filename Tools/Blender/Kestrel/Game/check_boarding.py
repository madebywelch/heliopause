"""Check the exported Kestrel mechanism, including contact with surrounding furniture.

Run after export.py, from the game repository root:
blender -b --factory-startup -t 2 --python-exit-code 1 -P Tools/Blender/Kestrel/Game/check_boarding.py

This checks the shipped triangles at sampled joint poses. It does not test the
Unity character controller or terrain, which require a running game.
"""
from collections import defaultdict
import gzip
from pathlib import Path
import struct

from mathutils import Matrix
from mathutils.bvhtree import BVHTree
import numpy as np


model=Path(__file__).resolve().parents[4]/'Assets/Heliopause/Models/Resources/Kestrel.bytes'
parts=defaultdict(list)
moving_parts=set()
stairs=('Inner flight','Outer flight','Inner aft rail','Inner fore rail','Outer aft rail','Outer fore rail')
doors=('Aft leaf','Fore leaf')
cover=('Side door','Side door beam','Side door carrier','Ladder lid')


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
            f.read(12)
            nv,ni=number(),number()
            vertices=np.frombuffer(f.read(nv*24),'<f').reshape(-1,6)[:,:3]
            faces=np.frombuffer(f.read(ni*4),'<i').reshape(-1,3)
            if group in stairs:
                raise ValueError(f'Obsolete stair part {name}')
            if group in doors or group in cover:
                moving_parts.add(group)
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
    missing=set(doors+cover)-moving_parts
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


def wind(t):
    """The steps of BoardingSteps.OpenShutter in KestrelBoarding.cs."""
    ease=lambda q: (lambda u: u*u*(3-2*u))(max(0,min(1,q)))
    out,run=.15*ease(t/.2),ease((t-.18)/.82)
    sink=ease((t-.25)/.75)
    pose=((out,0,1.27*run),(out,0,.60*run),(out,0,0),(-.035*ease(t/.25)-.150*sink,-.185*sink,0))
    return [solid(g,Matrix.Translation(p)) for g,p in zip(cover,pose)]


# Only what lies on its seal or in its guide.
mates={frozenset(pair) for pair in (
    ('Sill seal','Stile'),('Sill seal','Bottom sweep'),('Sill seal','Pressure web'),('Sill seal','Pressure edge'),
    ('Compression seal','Pressure edge'),('Carrier ram','Carrier housing'),('Lid flange','Door doubler'))}


def verify(stage,moving,fixed):
    for j,(tree,labels) in enumerate(moving):
        for other,names in fixed+moving[:j]:
            for a,b in tree.overlap(other):
                if frozenset((labels[a],names[b])) not in mates:
                    raise ValueError(f'{stage}: {labels[a]} intersects {names[b]}')


load()
shell=[solid('Fixed',Matrix.Identity(4))]
for step in range(81):
    t=step/80
    verify(f'Side door {step}/80',wind(t),shell)
    # The pressure skin and leading stile are a single rigid door.
    travel=Matrix.Translation((0,0,-1.653*t))
    for group in doors:
        verify(f'Hatch {step}/80',[solid(group,travel)],shell)
print('Boarding PASS, no stair parts, 81 side door positions, 81 pressure door positions')
