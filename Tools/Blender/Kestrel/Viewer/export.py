from pathlib import Path
import bpy as b, numpy as np, struct
from collections import defaultdict,Counter
stage=Path(__file__).resolve().parent
deps=b.context.evaluated_depsgraph_get()
mats={}
batches=defaultdict(list);stats=Counter()
def setup(m):
    name=m.name
    node=m.node_tree.nodes if m.node_tree else ()
    bs=next((n for n in node if n.type=='BSDF_PRINCIPLED'),None)
    c=tuple(m.diffuse_color[:3]);r=.38;met=glow=co=0;tint=c;scale=(0,0,0)
    gl=next((n for n in node if n.type=='BSDF_TRANSPARENT'),None)
    glass=bool(gl)
    if bs:
        p=bs.inputs
        c=tuple(p['Base Color'].default_value[:3])
        met=p['Metallic'].default_value
        glow=p['Emission Strength'].default_value
        r=p['Roughness'].default_value; co=p['Coat Weight'].default_value
        glass|=p['Transmission Weight'].default_value>.08
        tint=c
        if glow>0: c=tuple(p['Emission Color'].default_value[:3])
        if p['Base Color'].is_linked:
            nt=p['Base Color'].links[0].from_node
            if nt.type=='VALTORGB':
                c=tuple(nt.color_ramp.elements[0].color[:3])
                tint=tuple(nt.color_ramp.elements[-1].color[:3])
    if gl:c=tuple(gl.inputs[0].default_value[:3])
    for n in node:
        if n.type=='TEX_NOISE':
            scale=[n.inputs['Scale'].default_value]*3
            if n.inputs['Vector'].is_linked:
                src=n.inputs['Vector'].links[0].from_node
                if src.type=='VECT_MATH':scale=[src.inputs[1].default_value[k] for k in (0,2,1)]
    return (name,tuple(c)+tuple(tint)+(met,r,co,glow)+tuple(scale)+(int(glass),))
def select(c,mask=0):
    if c.name in ['Upper aeroshell','Observation glazing'] or any(q in c.name.lower() for q in ('roof','canopy','headliner')):mask=1
    for ob in c.objects:
        if mask==2 and ob.name.startswith(('Concrete','Expansion joint')): continue
        if (mask!=2 and ob.hide_render) or ob.type not in {'MESH','CURVE','SURFACE','FONT'}:continue
        ev=ob.evaluated_get(deps)
        mesh=ev.to_mesh()
        if not mesh or not len(mesh.polygons):
            ev.to_mesh_clear();continue
        mesh.calc_loop_triangles()
        def arr(src,key,width,typ='f'):
            a=np.empty((len(src),width),dtype=typ)
            src.foreach_get(key,a.ravel())
            return a
        m=np.array(ev.matrix_world,dtype='f')[[0,2,1]]
        corners=arr(mesh.loops,'vertex_index',1,'i').ravel()
        raw=arr(mesh.vertices,'co',3)
        v=(raw@m[:,:3].T)+m[:,3]
        n=arr(mesh.corner_normals,'vector',3)@np.linalg.inv(m[:,:3])
        n/=np.maximum(1e-6,np.linalg.norm(n,axis=1,keepdims=True))
        data=np.column_stack((v[corners],n)).astype('f')
        tri=arr(mesh.loop_triangles,'loops',3,'i')
        if np.linalg.det(m[:,:3])<0:tri=tri[:,::-1]
        matindex=arr(mesh.loop_triangles,'material_index',1,'i').ravel()
        if len(mesh.materials)==0:
            print('NO MATERIAL',ob.name);ev.to_mesh_clear();continue
        for idx in np.unique(matindex):
            mat=mesh.materials[idx]
            if mat is None:continue
            if mat.name not in mats:mats[mat.name]=setup(mat)
            a=tri if len(mesh.materials)==1 else tri[matindex==idx]
            batches[(mask,mat.name)].append(data[a.ravel()])
        stats[c.name]+=len(tri)
        ev.to_mesh_clear()
    for ch in c.children:select(ch,mask)
select(b.data.collections['Kestrel'])
select(b.data.collections['Pilot station 7'],2)
print('SELECT',stats,'TRIANGLES',sum(stats.values()),'BATCHES',len(batches))
with (stage/'ship.bin.tmp').open('wb') as f:
    def number(n): f.write(struct.pack('<i',n))
    number(len(batches))
    for key,parts in sorted(batches.items()):
        group,name=key
        raw=np.ascontiguousarray(np.concatenate(parts,axis=0))
        assert np.isfinite(raw).all()
        v,ix=np.unique(raw.view('V24').ravel(),return_inverse=True)
        v=v.view('f').reshape(-1,6)
        # Reorder for cache locality after removing duplicate face corners.
        _,base=np.unique(ix,return_index=True); order=np.argsort(base)
        ix=np.argsort(order)[ix].astype('i'); v=v[order]
        number(group);tag=name.encode();number(len(tag));f.write(tag)
        prop=mats[name][1]; assert len(prop)==14
        f.write(struct.pack('<14f',*prop));number(len(v));number(len(ix))
        v.tofile(f);ix.tofile(f)
        print(name,group,len(v),len(ix)//3,'Glass' if prop[-1] else '')
    for k in ['Helm','Saloon','Drive service']:
        o=b.data.objects.get(k)
        if o:
            p=o.matrix_world.translation
            d=o.matrix_world.col[2]
            print('VIEW',k,(p.x,p.z,p.y),(-d.x,-d.z,-d.y))
(stage/'ship.bin.tmp').replace(stage/'ship.bin')
