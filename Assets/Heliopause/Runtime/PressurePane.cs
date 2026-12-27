using System.Collections.Generic;
using UnityEngine;
using Pane = Heliopause.HullDamage.Pane;

namespace Heliopause
{
    // WindowFront is one imported renderer with three separately framed panes.
    // Trace the authored triangles in ship metres. No physics mesh is cooked.
    sealed class PressurePane
    {
        const int Marks=3;
        readonly MeshFilter pane;
        readonly bool wrap;
        readonly List<Vector3> uprights=new();
        readonly Mesh pristine;
        readonly Renderer renderer;
        readonly Vector3[] positions, normals;
        readonly Face[] faces;
        readonly Bounds bounds;
        // A box round every 64 faces. One blow can look through the glass often.
        const int Block=64;
        readonly Bounds[] blocks;
        readonly List<(Vector3 a,Vector3 b)> trim=new();
        readonly Vector4[] faults=new Vector4[4*Marks];
        readonly Vector3[] centers=new Vector3[4*Marks];
        readonly MaterialPropertyBlock properties=new();
        readonly List<Vector3> points=new(), directions=new(), coordinates=new();
        readonly List<int> indices=new();
        Mesh broken;

        readonly struct Face
        {
            public readonly int i,j,k;
            public readonly Vector3 a,b,c,outward;
            public readonly Pane zone;
            public readonly int start;

            public Face(int i,int j,int k,Vector3[] world,bool side,bool wrap)
            {
                this.i=i; this.j=j; this.k=k;
                a=world[i]; b=world[j]; c=world[k];
                var p=(a+b+c)/3;
                // hull.py puts the uprights on row 3 of each swept cheek.
                // Triangle centres either side have |x|+.22z <=2.51 or >=2.61.
                zone=side?Pane.Observation:Mathf.Abs(p.x)+.22f*p.z<2.56f?Pane.Windscreen:
                    p.x<0?Pane.Port:Pane.Starboard;
                start=Start(zone);
                if(wrap)
                {
                    int section=Section(p);
                    zone=Zone(p,section);
                    start=section*2;
                }
                var normal=Vector3.Cross(b-a,c-a).normalized;
                var outside=side?Vector3.right:new Vector3(p.x,1,1);
                if(wrap) outside=new Vector3(p.x,0,Mathf.Max(0,p.z-9));
                outward=Vector3.Dot(normal,outside)<0?-normal:normal;
            }

            public bool Intersects(Vector3 origin,Vector3 direction,ref float distance)
            {
                if(Vector3.Dot(direction,outward)>-.18f) return false;
                var ab=b-a;
                var ac=c-a;
                var h=Vector3.Cross(direction,ac);
                float det=Vector3.Dot(ab,h);
                if(Mathf.Abs(det)<1e-8f) return false;
                var offset=origin-a;
                float u=Vector3.Dot(offset,h)/det;
                if(u<-.0001f || u>1.0001f) return false;
                var q=Vector3.Cross(offset,ab);
                float v=Vector3.Dot(direction,q)/det;
                if(v<-.0001f || u+v>1.0001f) return false;
                float t=Vector3.Dot(ac,q)/det;
                if(t<0 || t>distance) return false;
                distance=t;
                return true;
            }
        }

        // Each Kestrel wrap is a single surface. Keep two impact marks for
        // each of its six bays. The uprights sweep aft as they rise.
        static int Section(Vector3 p)
        {
            float t=Mathf.Clamp01((p.y-.17f)/1.82f);
            float nose=t*(.76f+.092f*t);
            return p.z>12.32f-.05f*t-.87f*nose ? 0 :
                p.z>10.06f-.14f*t-.36f*nose ? 1 :
                p.z>7.30f-.205f*t ? 2 :
                p.z>4.56f-.19f*t ? 3 :
                p.z>2.81f-.155f*t-.37f*4*t*(1-t) ? 4 : 5;
        }
        static Pane Zone(Vector3 p,int section) => section==0?Pane.Windscreen:
            section>=4?Pane.Observation:p.x<0?Pane.Port:Pane.Starboard;

        public PressurePane(Transform hull,bool side):this(hull.Find(side?"WindowSide":"WindowFront").GetComponent<MeshFilter>(),side,null) {}

        public PressurePane(MeshFilter filter,bool side,KestrelModel model,bool deckSpace=false)
        {
            pane=filter;
            wrap=model!=null;
            if(wrap)
            {
                foreach(var part in model.Parts)
                {
                    if(part.Path!="Kestrel/Observation glazing" || !part.Name.StartsWith("Glazing spline",System.StringComparison.Ordinal)) continue;
                    if(Mathf.Sign(part.Bounds.center.x)==Mathf.Sign(filter.sharedMesh.bounds.center.x))
                        uprights.AddRange(part.Mesh.vertices);
                }
            }
            pristine=pane.sharedMesh;
            renderer=pane.GetComponent<Renderer>();
            positions=pristine.vertices;
            normals=pristine.normals;
            var matrix=deckSpace?Matrix4x4.identity:pane.transform.localToWorldMatrix;
            var world=System.Array.ConvertAll(positions,matrix.MultiplyPoint3x4);
            bounds=new Bounds(world[0],Vector3.zero);
            foreach(var p in world) bounds.Encapsulate(p);
            bounds.Expand(.002f);
            var triangles=pristine.triangles;
            faces=new Face[triangles.Length/3];
            // FBX UV seams duplicate vertices. Cancel shared edges by position
            // within each pane, retaining the seals and both metal uprights.
            var edges=new HashSet<(int zone,Vector3 a,Vector3 b)>();
            void Edge(int zone,Vector3 a,Vector3 b)
            {
                if(!edges.Remove((zone,b,a)) && !edges.Remove((zone,a,b))) edges.Add((zone,a,b));
            }
            for(int i=0;i<faces.Length;i++)
            {
                var f=faces[i]=new Face(triangles[3*i],triangles[3*i+1],triangles[3*i+2],world,side,wrap);
                if(!side || f.a.x>bounds.center.x && f.b.x>bounds.center.x && f.c.x>bounds.center.x)
                {
                    Edge(f.start,f.a,f.b);
                    Edge(f.start,f.b,f.c);
                    Edge(f.start,f.c,f.a);
                }
            }
            foreach(var e in edges) trim.Add((e.a,e.b));
            blocks=new Bounds[(faces.Length+Block-1)/Block];
            for(int i=0;i<faces.Length;i++)
            {
                var f=faces[i];
                if(i%Block==0) blocks[i/Block]=new Bounds(f.a,Vector3.zero);
                ref var box=ref blocks[i/Block];
                box.Encapsulate(f.a);
                box.Encapsulate(f.b);
                box.Encapsulate(f.c);
            }
            for(int i=0;i<blocks.Length;i++) blocks[i].Expand(.002f);
        }

        public Pane Trace(Vector3 point,Vector3 inward,float reach,out Vector3 contact)
        {
            contact=point;
            var origin=point-inward*.025f;
            float distance=reach+.025f;
            if(!bounds.IntersectRay(new Ray(origin,inward),out float entry) || entry>distance) return Pane.None;
            Pane zone=Pane.None;
            var ray=new Ray(origin,inward);
            for(int i=0;i<blocks.Length;i++)
            {
                if(!blocks[i].IntersectRay(ray,out float near) || near>distance) continue;
                for(int j=i*Block;j<System.Math.Min(faces.Length,(i+1)*Block);j++)
                    if(faces[j].Intersects(origin,inward,ref distance)) zone=faces[j].zone;
            }
            if(zone==Pane.None) return Pane.None;
            contact=origin+inward*distance;
            if(wrap)
                foreach(var upright in uprights) if((upright-contact).sqrMagnitude<.067f*.067f) return Pane.None;
            float margin=wrap?.085f:zone==Pane.Observation?.043f:.056f;
            foreach(var edge in trim)
            {
                var segment=edge.b-edge.a;
                var offset=contact-edge.a;
                float t=Mathf.Clamp01(Vector3.Dot(offset,segment)/segment.sqrMagnitude);
                if((offset-segment*t).sqrMagnitude<margin*margin) return Pane.None;
            }
            return zone;
        }

        Vector2 Project(Vector3 p,Pane zone) => wrap ?
            new Vector2(zone==Pane.Windscreen?Mathf.Abs(p.x)-.42f*p.z:p.z,p.y) : zone switch
        {
            Pane.Observation => new(p.z,p.y),
            Pane.Windscreen => new(p.x,(p.y-p.z)*.707107f),
            _ => new(p.z,(p.y-Mathf.Abs(p.x))*.707107f)
        };

        // How much of the view through one point the crazing scatters. It is
        // dense beside a blow and gone an arm's length away.
        internal float Haze(Vector3 p)
        {
            float haze=0;
            for(int i=0;i<faults.Length;i++)
                if(faults[i].w>0) haze=Mathf.Max(haze,Mathf.Min(1,faults[i].w)*
                    (1-Mathf.InverseLerp(faults[i].z+.08f,faults[i].z+.75f,(centers[i]-p).magnitude)));
            return haze;
        }

        static int Start(Pane zone) => ((int)zone-1)*Marks;
        public bool Damaged(Pane zone,bool opening)
        {
            if(wrap)
            {
                for(int i=0;i<faults.Length;i++)
                    if(faults[i].w>0 && Zone(centers[i],i/2)==zone && (!opening || faults[i].z>0)) return true;
                return false;
            }
            int start=Start(zone);
            for(int i=start;i<start+(wrap?2:Marks);i++)
                if(opening?faults[i].z>0:faults[i].w>0) return true;
            return false;
        }

        // Report only new openings. A strike elsewhere on an already leaking
        // window must not move the old leak or enlarge an unrelated fracture.
        public bool Fracture(Pane zone,Vector3 location,float force,bool penetrate,out Vector3 breachPoint)
        {
            breachPoint=location;
            var center=Project(location,zone);
            int start=wrap?2*Section(location):Start(zone), slot=-1, faintest=-1;
            for(int i=start;i<start+(wrap?2:Marks);i++)
            {
                if(faults[i].w==0 || (center-(Vector2)faults[i]).sqrMagnitude<.0064f)
                {
                    slot=i;
                    break;
                }
                if(faults[i].z==0 && (faintest<0 || faults[i].w<faults[faintest].w)) faintest=i;
            }
            // The glass shader has a finite mark budget. A saturated set of
            // hairline cracks must never make a new impact impenetrable.
            if(slot<0)
            {
                if(!penetrate || faintest<0) return false;
                slot=faintest;
                faults[slot]=default;
            }
            var old=faults[slot];
            if(old.z>0 || old.w>=1 && !penetrate) return false;
            if(old.w>0) center=old;
            else centers[slot]=location;
            breachPoint=centers[slot];
            float severity=Mathf.Clamp01(old.w+force);
            // Crazing can saturate without punching through the laminate.
            float radius=penetrate?.05f+Mathf.Max(0,severity-.5f)*.27f:0;
            faults[slot]=new(center.x,center.y,radius,severity);
            properties.SetVectorArray("_Faults",faults);
            properties.SetFloat("_FaultCount",wrap?2:Marks);
            renderer.SetPropertyBlock(properties,0);
            if(!broken || radius>old.z) Rebuild();
            return radius>0 && old.z==0;
        }

        // Rebuild from the small original glazing mesh, never from a previously
        // subdivided hole. Each triangle carries its own pane's mark offset.
        void Rebuild()
        {
            if(!broken)
            {
                broken=new Mesh { name="Damaged glazing", indexFormat=UnityEngine.Rendering.IndexFormat.UInt32 };
                broken.MarkDynamic();
            }
            points.Clear(); directions.Clear(); coordinates.Clear(); indices.Clear();
            foreach(var f in faces)
            {
                int start=f.start;
                int Vertex(int index,Vector3 world)
                {
                    var uv=Project(world,f.zone);
                    points.Add(positions[index]);
                    directions.Add(normals[index]);
                    coordinates.Add(new Vector3(uv.x,uv.y,start));
                    return points.Count-1;
                }
                Divide(Vertex(f.i,f.a),Vertex(f.j,f.b),Vertex(f.k,f.c),start,0);
            }
            broken.Clear();
            broken.SetVertices(points);
            broken.SetNormals(directions);
            broken.SetUVs(0,coordinates);
            broken.SetTriangles(indices,0,false);
            broken.bounds=pristine.bounds;
            pane.sharedMesh=broken;
        }

        void Divide(int a,int b,int c,int start,int depth)
        {
            var x=coordinates[a];var y=coordinates[b];var z=coordinates[c];
            var middle=(x+y+z)/3;
            for(int i=start;i<start+(wrap?2:Marks);i++)
            {
                var fault=faults[i];
                if(fault.z<=0) continue;
                var offset=new Vector2(middle.x-fault.x,middle.y-fault.y);
                float ab=(x-y).sqrMagnitude, bc=(y-z).sqrMagnitude, ca=(z-x).sqrMagnitude;
                float longest=Mathf.Max(ab,Mathf.Max(bc,ca));
                float range=fault.z*1.24f+Mathf.Sqrt(longest);
                if(offset.sqrMagnitude>range*range) continue;
                if(longest>.0016f && depth<16)
                {
                    if(bc>ab && bc>=ca) (a,b,c)=(b,c,a);
                    else if(ca>ab) (a,b,c)=(c,a,b);
                    int m=points.Count;
                    points.Add((points[a]+points[b])*.5f);
                    directions.Add((directions[a]+directions[b]).normalized);
                    coordinates.Add((coordinates[a]+coordinates[b])*.5f);
                    Divide(a,m,c,start,depth+1);
                    Divide(m,b,c,start,depth+1);
                    return;
                }
                float edge=.77f+.46f*Mathf.PerlinNoise(12+offset.x*15,8+offset.y*17);
                if(offset.sqrMagnitude<fault.z*fault.z*edge*edge) return;
            }
            indices.Add(a);indices.Add(b);indices.Add(c);
        }

        public void Repair()
        {
            if(!broken) return;
            if(pane) pane.sharedMesh=pristine;
            if(renderer) renderer.SetPropertyBlock(null,0);
            System.Array.Clear(faults,0,faults.Length);
            System.Array.Clear(centers,0,centers.Length);
            Object.Destroy(broken);
            broken=null;
        }
    }
}
