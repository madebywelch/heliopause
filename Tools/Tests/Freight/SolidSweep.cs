using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Compares what is drawn with what stops a suit. A crouched pilot spreads
    // through every place that can be reached on foot or by jumping. Wherever
    // the solid shapes let that pilot stand, the drawn surfaces may not reach
    // into the body, and wherever they stop the pilot, something must be drawn.
    // It reads only the scene, so a new hull needs nothing but its own models.
    sealed class SolidSweep : IDisposable
    {
        // How far a drawn plate may reach into a suit 57 cm wide, and how far off
        // the drawing a solid shape may stop it, in metres.
        internal const float Deepest=.23f, Widest=.45f;
        internal const float Radius=.285f, Standing=1.76f, Crouched=1.2f, Lift=.25f;
        internal const float Cell=.1f;
        const int Walls=Physics.DefaultRaycastLayers;
        static readonly float[] reaches={.06f,.09f,.12f,.15f,.18f,.21f,.24f,.27f};
        static readonly float[] gaps={.05f,.1f,.15f,.2f,.25f,.3f,.4f,.6f,1};

        internal struct Fault
        {
            internal bool Unseen, Peers;
            internal float Depth, Height;
            internal int Count;
            internal Bounds Area;
            internal Vector3 Worst;
            internal string Drawn, Solid;
            public override string ToString() => $"{(Unseen?"bumps into nothing":Peers?"looks into":"enters")} {Depth:F2} m, {Count} poses, " +
                $"x {Area.min.x:F1}..{Area.max.x:F1} y {Area.min.y:F1}..{Area.max.y:F1} z {Area.min.z:F1}..{Area.max.z:F1}, " +
                $"worst {Worst:F2}, drawn '{Drawn}', solid '{Solid}'";
        }

        readonly List<Collider> muted=new();
        readonly List<Mesh> copies=new();
        // The layer that every query of the game skips. The copies collide with
        // nothing either, so a pilot can also walk while they stand there.
        const int Unseen=2;
        readonly Transform skin=new GameObject("Drawn surfaces").transform;
        readonly Collider[] touching=new Collider[64];
        readonly Transform subject;
        const string Floor="Sweep ground";
        BoxCollider bed;
        internal int Triangles {get;private set;}
        internal int Reached {get;private set;}
        // Places among them where the pilot sees the back of a plate.
        internal int Peeks {get;private set;}

        internal SolidSweep(Transform subject,Transform except=null)
        {
            this.subject=subject;
            foreach(var part in subject.GetComponentsInChildren<MeshRenderer>())
                if(!(except && part.transform.IsChildOf(except)) && part.enabled && !part.forceRenderingOff && part.shadowCastingMode!=ShadowCastingMode.ShadowsOnly &&
                    part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh) Draw(part,filter.sharedMesh);
            Physics.SyncTransforms();
        }

        // Leave only the subject and a level floor to stand on.
        void Isolate(float ground)
        {
            foreach(var shape in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
                if(shape.enabled && !shape.transform.IsChildOf(subject) && !shape.transform.IsChildOf(skin))
                {
                    shape.enabled=false;
                    muted.Add(shape);
                }
            bed=new GameObject(Floor).AddComponent<BoxCollider>();
            bed.transform.position=new(0,ground-.5f,0);
            bed.size=new(120,1,120);
            Physics.SyncTransforms();
        }

        void Release()
        {
            Object.DestroyImmediate(bed.gameObject);
            foreach(var shape in muted) if(shape) shape.enabled=true;
            muted.Clear();
            Physics.SyncTransforms();
        }

        // Rain, exhaust, text and light pools are drawn but nobody expects to touch them.
        static bool Tangible(Material paint) => paint && (paint.renderQueue<(int)RenderQueue.Transparent ||
            paint.name.Contains("laminate") || paint.name.Contains("privacy"));

        void Draw(MeshRenderer part,Mesh mesh)
        {
            // What only the mirror sees is not there for anybody else.
            if(part.gameObject.layer==WetMirror.Silvered) return;
            var paints=part.sharedMaterials;
            var keep=new List<int>();
            for(int i=0;i<mesh.subMeshCount;i++)
                if(i<paints.Length && Tangible(paints[i]) && mesh.GetTopology(i)==MeshTopology.Triangles) keep.Add(i);
            if(keep.Count==0) return;
            var points=Points(mesh);
            var faces=Faces(mesh,keep);
            if(faces.Length==0) return;
            Triangles+=faces.Length/3;
            var copy=new Mesh{name=part.name,indexFormat=IndexFormat.UInt32,vertices=points,triangles=faces};
            copies.Add(copy);
            var shape=new GameObject(part.name){layer=Unseen}.transform;
            shape.SetParent(skin,false);
            shape.SetPositionAndRotation(part.transform.position,part.transform.rotation);
            shape.localScale=part.transform.lossyScale;
            var surface=shape.gameObject.AddComponent<MeshCollider>();
            surface.excludeLayers=~0;
            surface.sharedMesh=copy;
        }

        // Pressings hand their data to the graphics card and keep no copy.
        static Vector3[] Points(Mesh mesh)
        {
            if(mesh.isReadable) return mesh.vertices;
            if(mesh.GetVertexAttributeFormat(VertexAttribute.Position)!=VertexAttributeFormat.Float32)
                throw new InvalidOperationException("Cannot read the corners of "+mesh.name);
            int stride=mesh.GetVertexBufferStride(mesh.GetVertexAttributeStream(VertexAttribute.Position))/4;
            int start=mesh.GetVertexAttributeOffset(VertexAttribute.Position)/4;
            using var buffer=mesh.GetVertexBuffer(mesh.GetVertexAttributeStream(VertexAttribute.Position));
            var raw=new float[mesh.vertexCount*stride];
            buffer.GetData(raw);
            var points=new Vector3[mesh.vertexCount];
            for(int i=0;i<points.Length;i++) points[i]=new(raw[i*stride+start],raw[i*stride+start+1],raw[i*stride+start+2]);
            return points;
        }

        static int[] Faces(Mesh mesh,List<int> keep)
        {
            if(mesh.isReadable) return keep.SelectMany(i=>mesh.GetTriangles(i)).ToArray();
            using var buffer=mesh.GetIndexBuffer();
            var all=new int[buffer.count];
            if(mesh.indexFormat==IndexFormat.UInt32) buffer.GetData(all);
            else
            {
                var words=new ushort[buffer.count];
                buffer.GetData(words);
                for(int i=0;i<all.Length;i++) all[i]=words[i];
            }
            return keep.SelectMany(i=>
            {
                var part=mesh.GetSubMesh(i);
                return all.Skip(part.indexStart).Take(part.indexCount).Select(v=>v+part.baseVertex);
            }).ToArray();
        }

        static bool Blocked(Vector3 feet,Vector3 up,float height,float radius) =>
            Physics.CheckCapsule(feet+up*Radius,feet+up*(height-Radius),radius,Walls,QueryTriggerInteraction.Ignore);

        int Touching(Vector3 feet,Vector3 up,float height,float radius) =>
            Copies(Physics.OverlapCapsuleNonAlloc(feet+up*Radius,feet+up*(height-Radius),radius,touching,1<<Unseen,QueryTriggerInteraction.Ignore));

        // Rain shares the layer.
        int Copies(int count)
        {
            int kept=0;
            for(int i=0;i<count;i++) if(touching[i].transform.parent==skin) touching[kept++]=touching[i];
            return kept;
        }

        // How far the drawn surfaces reach into a suit that stands here.
        internal float Reach(Vector3 feet,Vector3 up,float height)
        {
            float worst=0;
            foreach(float d in reaches)
            {
                if(Touching(feet,up,height,Radius-d)==0) break;
                worst=d;
            }
            return worst;
        }

        // The eyes look out 11 cm ahead of the middle of the suit. Whoever turns
        // round here must not look at the back of a plate.
        internal bool Peers(Vector3 feet,Vector3 up,float height)
        {
            var eyes=feet+up*(height-.14f);
            bool Near(Vector3 at,float radius) =>
                Copies(Physics.OverlapSphereNonAlloc(at,radius,touching,1<<Unseen,QueryTriggerInteraction.Ignore))>0;
            if(!Near(eyes,.16f)) return false;
            for(int i=0;i<8;i++) if(Near(eyes+Quaternion.AngleAxis(i*45,up)*(Vector3.forward*.11f),.045f)) return true;
            return false;
        }

        // From where the solid shape stops the suit to the nearest drawn surface.
        // The floor is always near the boots, so look at a wall higher up.
        float Gap(Vector3 feet,Vector3 up,Vector3 contact,bool wall)
        {
            float low=.35f-Vector3.Dot(contact-feet,up);
            if(wall && low>0 && Physics.CheckSphere(contact+up*low,.04f,Walls,QueryTriggerInteraction.Ignore)) contact+=up*low;
            float slack=0;
            foreach(float g in gaps)
            {
                if(Copies(Physics.OverlapSphereNonAlloc(contact,g,touching,1<<Unseen,QueryTriggerInteraction.Ignore))>0) return slack;
                slack=g;
            }
            return slack;
        }

        // Boots grip the slopes that GravityMotor walks, and slide off the rest.
        static bool Stands(Vector3 feet,Vector3 up) => Physics.CapsuleCast(feet+up*Radius,feet+up*(Crouched-Radius),Radius,-up,
            out var hit,Cell*1.5f,Walls,QueryTriggerInteraction.Ignore) && Vector3.Dot(hit.normal,up)>=.7f;

        // The same question for a box, such as a vehicle or a carried case.
        internal string Inside(Vector3 center,Vector3 half,Quaternion pose) => string.Join(", ",
            touching.Take(Copies(Physics.OverlapBoxNonAlloc(center,half,touching,pose,1<<Unseen,QueryTriggerInteraction.Ignore))).Select(c=>c.name).Distinct().Take(3));

        internal string Name(Vector3 feet,Vector3 up,float height,float radius) =>
            string.Join(", ",touching.Take(Touching(feet,up,height,radius)).Select(c=>c.name).Distinct().Take(3));

        // The cells of an area that a crouched suit can get to, on foot or by jumping.
        internal struct Reachable
        {
            internal Vector3 Origin;
            internal Vector3Int Size;
            // 0 is unknown and 1 is solid. Above that is the height left to climb.
            internal byte[] State;
            internal Vector3 At(Vector3Int c) => Origin+(Vector3)c*Cell;
            internal int Index(Vector3Int c) => (c.y*Size.z+c.z)*Size.x+c.x;
            internal Vector3Int Place(int i) => new(i%Size.x,i/(Size.x*Size.z),i/Size.x%Size.z);
            internal bool Within(Vector3Int c) => c.x>=0 && c.y>=0 && c.z>=0 && c.x<Size.x && c.y<Size.y && c.z<Size.z;
        }

        internal static Reachable Flood(Bounds area,Vector3 up,Vector3[] seeds,Func<Vector3,float> jump)
        {
            Vector3Int size=new((int)(area.size.x/Cell)+1,(int)(area.size.y/Cell)+1,(int)(area.size.z/Cell)+1);
            var map=new Reachable{Origin=area.min,Size=size,State=new byte[size.x*size.y*size.z]};
            var state=map.State;
            bool Solid(Vector3Int c)
            {
                ref byte s=ref state[map.Index(c)];
                if(s>0) return s==1;
                if(!Blocked(map.At(c),up,Crouched,Radius)) return false;
                s=1;
                return true;
            }
            var open=new Queue<Vector3Int>();
            void Visit(Vector3Int c,int climb)
            {
                if(!map.Within(c) || Solid(c)) return;
                if(c.y>0 && Solid(c+Vector3Int.down))
                {
                    int leap=Mathf.RoundToInt(jump(map.At(c))/Cell);
                    if(climb<leap && Stands(map.At(c),up)) climb=leap;
                }
                ref byte s=ref state[map.Index(c)];
                if(s>=climb+2) return;
                s=(byte)(climb+2);
                open.Enqueue(c);
            }
            foreach(var seed in seeds) Visit(Vector3Int.RoundToInt((seed-area.min)/Cell),Mathf.RoundToInt(jump(seed)/Cell));
            var sides=new[]{Vector3Int.right,Vector3Int.left,Vector3Int.forward,Vector3Int.back};
            while(open.Count>0)
            {
                var c=open.Dequeue();
                int climb=state[map.Index(c)]-2;
                foreach(var s in sides) Visit(c+s,climb);
                Visit(c+Vector3Int.down,climb);
                if(climb>0) Visit(c+Vector3Int.up,climb-1);
            }
            return map;
        }

        // Every place where the drawing and the solid shapes part too far. Jump
        // says how far a jump lifts the boots from a place.
        internal List<Fault> Run(string name,Bounds area,Quaternion tilt,Func<Vector3,float> jump,params Vector3[] seeds)
        {
            Isolate(area.min.y-.02f);
            var up=tilt*Vector3.up;
            var map=Flood(area,up,seeds,jump);
            var state=map.State;
            var found=new List<Fault>();
            // Reached counts cells. Keep every contact for diagnosis, but count
            // a cell once even if several casts or both heights expose a plate.
            bool peek=false;
            void Note(bool unseen,float depth,Vector3 feet,float height,string solid)
            {
                if(depth<=0) return;
                bool peers=!unseen && Peers(feet,up,height);
                peek|=peers;
                string drawn=Name(feet,up,height,unseen?Radius+depth:Radius-depth);
                found.Add(new Fault{Unseen=unseen,Peers=peers,Depth=depth,Height=height,Count=1,Area=new Bounds(feet,Vector3.zero),Worst=feet,Drawn=drawn,Solid=solid});
            }
            var ways=new Vector3[10];
            for(int i=0;i<8;i++) ways[i]=Quaternion.Euler(0,i*45,0)*Vector3.forward;
            ways[8]=-up;
            ways[9]=up;
            Reached=Peeks=0;
            for(int i=0;i<state.Length;i++)
            {
                if(state[i]<2) continue;
                Reached++;
                peek=false;
                var feet=map.At(map.Place(i));
                foreach(float height in new[]{Crouched,Standing})
                {
                    if(height==Standing && Blocked(feet,up,height,Radius)) break;
                    Note(false,Reach(feet,up,height),feet,height,"");
                    for(int w=0;w<ways.Length;w++)
                    {
                        var along=ways[w];
                        if(!Physics.CapsuleCast(feet+up*Radius,feet+up*(height-Radius),Radius,along,out var hit,
                            w<8 && w%2==1?Cell*1.45f:Cell*1.05f,Walls,QueryTriggerInteraction.Ignore)) continue;
                        var stop=feet+along*Mathf.Max(0,hit.distance-.005f);
                        Note(false,Reach(stop,up,height),stop,height,hit.collider.name);
                        if(hit.collider==bed) continue;
                        // What a boot steps over does not stop anybody.
                        var high=stop+up*Lift;
                        if(w<8 && !Blocked(high,up,height,Radius) && !Blocked(high+along*Cell,up,height,Radius)) continue;
                        Note(true,Gap(stop,up,hit.point,w<8),stop,height,hit.collider.name);
                    }
                }
                if(peek) Peeks++;
            }
            var log=Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
            System.IO.File.WriteAllLines(System.IO.Path.Combine(log,name+".csv"),found.Where(f=>f.Depth>=.1f).Select(f=>
                $"{(f.Unseen?"unseen":f.Peers?"peers":"enters")};{f.Depth:F2};{f.Worst.x:F2};{f.Worst.y:F2};{f.Worst.z:F2};{f.Height:F2};{f.Drawn};{f.Solid}"));
            Release();
            return Gather(found.Where(f=>f.Depth>=(f.Unseen?Widest:Deepest)).ToList());
        }

        // Neighbouring poses with the same trouble are one fault.
        static List<Fault> Gather(List<Fault> found)
        {
            const float near=.3f;
            var cells=new Dictionary<(int,Vector3Int),List<int>>();
            for(int i=0;i<found.Count;i++)
            {
                var key=(found[i].Unseen?2:found[i].Peers?1:0,Vector3Int.FloorToInt(found[i].Worst/near));
                if(!cells.TryGetValue(key,out var list)) cells[key]=list=new();
                list.Add(i);
            }
            var result=new List<Fault>();
            while(cells.Count>0)
            {
                var next=new Queue<(int kind,Vector3Int at)>();
                var members=new List<int>();
                next.Enqueue(cells.Keys.First());
                while(next.Count>0)
                {
                    var key=next.Dequeue();
                    if(!cells.Remove(key,out var list)) continue;
                    members.AddRange(list);
                    for(int x=-1;x<=1;x++)
                    for(int y=-1;y<=1;y++)
                    for(int z=-1;z<=1;z++) next.Enqueue((key.kind,key.at+new Vector3Int(x,y,z)));
                }
                var all=members.Select(i=>found[i]).ToArray();
                var worst=all.OrderByDescending(f=>f.Depth).First();
                worst.Count=all.Length;
                foreach(var f in all) worst.Area.Encapsulate(f.Worst);
                worst.Drawn=Common(all.Select(f=>f.Drawn));
                worst.Solid=Common(all.Select(f=>f.Solid));
                result.Add(worst);
            }
            result.Sort((a,b)=>b.Depth!=a.Depth?b.Depth.CompareTo(a.Depth):b.Count.CompareTo(a.Count));
            return result;
        }

        static string Common(IEnumerable<string> names) => string.Join(" / ",names.Where(n=>n!="").GroupBy(n=>n)
            .OrderByDescending(g=>g.Count()).Take(3).Select(g=>g.Key+" x"+g.Count()));

        public void Dispose()
        {
            Object.DestroyImmediate(skin.gameObject);
            foreach(var mesh in copies) Object.Destroy(mesh);
        }
    }
}
