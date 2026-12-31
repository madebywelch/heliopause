using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Where a blow drives the floor, a wall or the ceiling of a room inward. The
    // outer skin never passes the lining. What is left of the blow bends the
    // lining itself, with all that is fixed to it.
    internal readonly struct HullBuckle
    {
        // The deepest a lining goes in before the metal tears instead, how far
        // into the room things still follow it, and what a standing pilot needs.
        internal const float Most=.35f;
        const float Follow=.8f, Stand=1.92f, Belt=.62f;
        readonly Vector3 at,inward;
        readonly float push,radius,seed;
        readonly bool ring;

        HullBuckle(Vector3 at,Vector3 inward,float push,float radius,float seed,bool ring)
        {
            this.at=at; this.inward=inward; this.push=push; this.radius=radius; this.seed=seed; this.ring=ring;
        }

        internal static HullBuckle[] Of(HullWound[] wounds,HullWalls walls)
        {
            var found=new List<HullBuckle>();
            foreach(var w in wounds) if(From(w,walls,out var one)) found.Add(one);
            return found.ToArray();
        }

        static bool From(in HullWound w,HullWalls walls,out HullBuckle one)
        {
            one=default;
            if(w.kind==HullWound.Kind.Frame)
            {
                // A broken frame leaves a ridge right round the room.
                if(!walls.Ridges) return false;
                one=new(w.point,Vector3.zero,.15f,Belt,w.seed,true);
                return true;
            }
            if(w.kind!=HullWound.Kind.Blow) return false;
            var way=walls.Inside(w.point)-w.point;
            float gap=Vector3.Dot(way,w.inward);
            if(gap<=0 || (way-w.inward*gap).magnitude>.5f*w.radius) return false;
            // The metal between skin and lining packs together first.
            float left=w.depth-.6f*gap-.10f;
            if(left<=0) return false;
            float push=Most*(1-Mathf.Exp(-left/.4f));
            var lining=w.point+w.inward*gap;
            // Whoever stands there still fits under the ceiling.
            float room=walls.Headroom(lining);
            // Pierced, the metal gave way before it came in far.
            if(w.torn) push=Mathf.Min(push,.10f);
            push=Mathf.Lerp(push,Mathf.Min(push,Mathf.Max(.05f,room-Stand)),Mathf.Abs(w.inward.y)*1.5f);
            one=new(lining,w.inward,push,Mathf.Clamp(.5f*w.radius,.7f,1.5f),w.seed,false);
            return true;
        }

        static float Smooth(float a,float b,float x)
        {
            x=Mathf.Clamp01((x-a)/(b-a));
            return x*x*(3-2*x);
        }

        internal bool Near(in Bounds b) => ring ? b.min.z<at.z+radius && b.max.z>at.z-radius : b.SqrDistance(at)<radius*radius+Follow*Follow;

        // The longest edge that still folds well here.
        internal float Edge(Vector3 a,Vector3 b)
        {
            if(ring)
            {
                float dz=Mathf.Max(0,Mathf.Max(Mathf.Min(a.z,b.z)-at.z,at.z-Mathf.Max(a.z,b.z)));
                return dz<radius ? .075f+.10f*dz/radius : float.PositiveInfinity;
            }
            var ab=b-a;
            var d=a+ab*Mathf.Clamp01(Vector3.Dot(at-a,ab)/ab.sqrMagnitude)-at;
            float r=d.magnitude/Mathf.Max(radius,Follow);
            return r<1 ? .08f+.10f*r : float.PositiveInfinity;
        }

        Vector3 Shift(Vector3 p,HullWalls walls)
        {
            if(ring)
            {
                float dz=p.z-at.z-.10f*Mathf.Sin(p.x*1.9f+p.y*1.3f+seed), r=Mathf.Abs(dz)/(.8f*radius);
                if(r>=1) return Vector3.zero;
                Vector3 side=walls.Inside(new(Mathf.Sign(p.x)*9,p.y,p.z)), low=walls.Inside(new(p.x,-9,p.z)), high=walls.Inside(new(p.x,9,p.z));
                // From every face towards the middle, less the further off it is.
                float across=1-Smooth(0,.4f,Mathf.Abs(side.x)-Mathf.Abs(p.x)), up=1-Smooth(0,.4f,p.y-low.y), down=1-Smooth(0,.4f,high.y-p.y);
                float crease=(1-Smooth(0,1,r))*(.85f+.15f*HullWound.Fold(p*1.1f,seed));
                return new Vector3(-Mathf.Sign(p.x)*across,up-.6f*down,0)*(push*crease);
            }
            var d=p-at;
            float along=Vector3.Dot(d,inward), flat=(d-inward*along).magnitude/radius;
            if(flat>=1 || along>=Follow || along<=-1.2f) return Vector3.zero;
            float hold=(1-Smooth(0,Follow,along))*Smooth(-1.2f,-.6f,along);
            float amount=push*(1-Smooth(.10f,1,flat))*(1+.20f*HullWound.Fold(d*1.5f,seed)*Mathf.Min(1,3*flat));
            return inward*(amount*hold);
        }

        // Metres that a point on or before the rest lining moves.
        internal static Vector3 Move(Vector3 p,ReadOnlySpan<HullBuckle> all,HullWalls walls)
        {
            var sum=Vector3.zero;
            foreach(var one in all)
            {
                // The same spot hit twice does not come in twice as far.
                var more=one.Shift(p,walls);
                float length=more.magnitude;
                if(length<1e-5f) continue;
                float done=Mathf.Max(0,Vector3.Dot(sum,more/length));
                sum+=more*(Mathf.Max(.15f*length,length-done)/length);
            }
            if(sum==Vector3.zero) return sum;
            // Doors, their frames and the glass hold their shape, so that a leaf
            // still moves and a way out stays open.
            float free=walls.Openings(p);
            foreach(var door in walls.Doors) free=Mathf.Min(free,Mathf.Sqrt(door.SqrDistance(p)));
            sum*=Smooth(.02f,.42f,free);
            return sum.magnitude>Most ? sum.normalized*Most : sum;
        }
    }

    // The rooms of the ship that the pilot is aboard, bent by HullBuckle. Always
    // from the rest shape, on a worker, like the plates outside.
    sealed class HullLinings : IDisposable
    {
        const float Step=.03f, Cell=.28f;
        struct Corner { internal Vector3 p,n; }

        sealed class Sheet
        {
            internal KestrelModel.Part part;
            internal MeshFilter filter;
            internal Bounds rest;
            internal Corner[] corners;
            internal Vector2[] grain;   // one of these two is null
            internal Color32[] batch;
            internal Color32[] used;    // null without a wear map
            internal int[] faces;
            internal VertexAttributeDescriptor[] layout;
            internal Mesh bent;
            internal bool lens,moved;
            internal bool leaf;         // a door or a frame outside: it never bends, but a hole goes through
        }

        sealed class Cut
        {
            internal Sheet sheet;
            internal List<Corner> corners;
            internal List<Vector2> grain;
            internal List<Color32> batch,used;
            internal List<int> faces;
            internal Bounds bounds;
        }

        readonly KestrelModel cabin;
        readonly HullWalls walls;
        readonly List<Sheet> sheets=new();
        HullBuckle[] buckles=Array.Empty<HullBuckle>();
        HullPuncture[] holes=Array.Empty<HullPuncture>();
        HullPuncture.Sleeve batting;
        MeshFilter wool;
        Material padding;
        Task<Cut[]> work;
        Mesh.MeshDataArray source;
        bool sourced,dirty;
        readonly Queue<Cut> ready=new();
        Transform deck;

        // With copies it is a friend's ship seen from outside, and only her side door is cut.
        internal HullLinings(KestrelModel cabin,Dictionary<KestrelModel.Part,MeshRenderer> copies=null)
        {
            this.cabin=cabin;
            walls=cabin.Type.Walls;
            string glass=cabin.Type.Name+" lamp / ";
            if(copies!=null)
            {
                foreach(var (part,copy) in copies)
                    if(cabin.Type.Skin.Leaf(part) && !HullSkin.Clear(part))
                        sheets.Add(new Sheet { part=part,filter=copy.GetComponent<MeshFilter>(),rest=part.Bounds,leaf=true });
                return;
            }
            foreach(var part in cabin.Parts)
                if(!part.Gathered && !cabin.Type.Skin.Fixed(part) && !cabin.Type.Skin.Indoors(part) && !cabin.Type.Skin.Glass(part) && !HullSkin.Clear(part) &&
                    part.Mesh.subMeshCount==1 && !part.Material.StartsWith(glass,StringComparison.Ordinal))
                    sheets.Add(new Sheet { part=part,filter=part.Renderer.GetComponent<MeshFilter>(),rest=part.Bounds,leaf=true });
                else if(cabin.Type.Skin.Indoors(part)) sheets.Add(new Sheet { part=part,filter=part.Renderer.GetComponent<MeshFilter>(),
                    rest=part.Bounds,lens=part.Material.StartsWith(glass,StringComparison.Ordinal) });
        }

        internal bool Working => dirty || work!=null || ready.Count>0;
        internal Vector3 Displacement(Vector3 p) => buckles.Length==0 ? Vector3.zero : HullBuckle.Move(p,buckles,walls);

        internal void Set(HullWound[] wounds,HullPuncture[] through)
        {
            var next=HullBuckle.Of(wounds,walls);
            if(next.Length==0 && buckles.Length==0 && through.Length==0 && holes.Length==0) return;
            buckles=next;
            holes=through;
            dirty=true;
        }

        internal void Pump(bool wait)
        {
            do
            {
                if(work!=null && (wait || work.IsCompleted))
                {
                    var cuts=work.Result;
                    Finish();
                    Pad();
                    foreach(var cut in cuts) ready.Enqueue(cut);
                }
                // A few meshes a frame.
                int spent=0;
                while(ready.Count>0 && (wait || spent<90000))
                {
                    var cut=ready.Dequeue();
                    spent+=cut.corners?.Count??0;
                    Show(cut);
                }
                if(dirty && work==null && ready.Count==0) Launch();
            }
            while(wait && Working);
        }

        void Finish()
        {
            work=null;
            if(sourced) source.Dispose();
            sourced=false;
        }

        // What moves may stand elsewhere when a blow falls. A gasket parts with its door shut.
        // A hole in the leaf goes with it, and through nothing else.
        bool Goes(HullPuncture h,Sheet s) => !h.Shut && !s.lens && h.Near(s.rest) &&
            (h.Leaf ? cabin.Type.Skin.Leaf(s.part) : h.Gasket || !s.leaf || s.part.Parent=="");
        bool Cuts(Sheet s,HullPuncture[] all) => Array.Exists(all,h=>Goes(h,s));

        static bool AnyNear(HullBuckle[] all,in Bounds box)
        {
            foreach(var one in all)
                if(one.Near(box)) return true;
            return false;
        }

        void Launch()
        {
            dirty=false;
            Pave();
            var jobs=sheets.FindAll(s=>s.filter && (s.moved || !s.leaf && AnyNear(buckles,s.rest) || Cuts(s,holes)));
            batting=new();
            if(jobs.Count==0) { Pad(); return; }
            var unread=jobs.FindAll(s=>s.corners==null);
            if(unread.Count>0)
            {
                foreach(var sheet in unread) sheet.layout=sheet.part.Mesh.GetVertexAttributes();
                source=Mesh.AcquireReadOnlyMeshData(unread.ConvertAll(s=>s.part.Mesh));
                sourced=true;
            }
            var data=source;
            var all=buckles;
            var pierced=holes;
            var padded=batting;
            work=Task.Run(()=>
            {
                var share=new ParallelOptions { MaxDegreeOfParallelism=Math.Max(2,Environment.ProcessorCount/3) };
                Parallel.For(0,unread.Count,share,i=>Read(unread[i],data[i]));
                var cuts=new Cut[jobs.Count];
                Parallel.For(0,jobs.Count,share,i=>cuts[i]=Build(jobs[i],all,pierced,padded));
                return cuts;
            });
        }

        static void Read(Sheet sheet,Mesh.MeshData data)
        {
            sheet.corners=data.GetVertexData<Corner>(0).ToArray();
            if(sheet.lens) return;
            if(data.GetVertexAttributeFormat(VertexAttribute.TexCoord0)==VertexAttributeFormat.UNorm8) sheet.batch=data.GetVertexData<Color32>(1).ToArray();
            else sheet.grain=data.GetVertexData<Vector2>(1).ToArray();
            if(data.HasVertexAttribute(VertexAttribute.TexCoord5)) sheet.used=data.GetVertexData<Color32>(2).ToArray();
            using var list=new NativeArray<int>(data.GetSubMesh(0).indexCount,Allocator.Persistent);
            data.GetIndices(list,0);
            sheet.faces=list.ToArray();
        }

        sealed class Panel : HullPuncture.Stock
        {
            internal List<Corner> corners;
            internal List<Vector2> grain;
            internal List<Color32> batch,used;
            internal override Vector3 Place(int i) => corners[i].p;
            internal override Vector3 Normal(int i) => corners[i].n;
            internal override int Add(int a,int b,int c,Vector3 share,Vector3 p,Vector3 n,float torn)
            {
                int near=share.x>=share.y && share.x>=share.z ? a : share.y>=share.z ? b : c;
                corners.Add(new Corner { p=p,n=n });
                grain?.Add(grain[a]*share.x+grain[b]*share.y+grain[c]*share.z);
                batch?.Add(batch[near]);
                used?.Add(used[near]);
                return corners.Count-1;
            }
        }

        // The half of the insulation that hangs behind the lining.
        void Pad()
        {
            if(wool)
            {
                Object.Destroy(wool.sharedMesh);
                Object.Destroy(wool.gameObject);
                wool=null;
            }
            if(batting==null || batting.p.Count==0 || !sheets.Exists(s=>!s.leaf && s.part.Renderer)) return;
            var like=sheets.Find(s=>!s.leaf && s.part.Renderer).part.Renderer;
            var part=new GameObject("Torn insulation") { layer=like.gameObject.layer };
            part.transform.SetParent(cabin.transform,false);
            var mesh=new Mesh { name="Torn insulation" };
            mesh.SetVertices(batting.p);
            mesh.SetNormals(batting.n);
            mesh.SetTriangles(batting.faces,0);
            wool=part.AddComponent<MeshFilter>();
            wool.sharedMesh=mesh;
            var drawn=part.AddComponent<MeshRenderer>();
            drawn.sharedMaterial=padding ? padding : padding=HullPuncture.Batting("Torn insulation");
            drawn.renderingLayerMask=like.renderingLayerMask;
            drawn.shadowCastingMode=ShadowCastingMode.TwoSided;
        }

        Cut Build(Sheet sheet,HullBuckle[] all,HullPuncture[] through,HullPuncture.Sleeve padded)
        {
            var cut=new Cut { sheet=sheet };
            var near=sheet.leaf ? Array.Empty<HullBuckle>() : Array.FindAll(all,b=>b.Near(sheet.rest));
            var open=Array.FindAll(through,h=>Goes(h,sheet));
            if(near.Length==0 && open.Length==0) return cut;
            var corners=new List<Corner>(sheet.corners);
            var grain=sheet.grain==null ? null : new List<Vector2>(sheet.grain);
            var batch=sheet.batch==null ? null : new List<Color32>(sheet.batch);
            var used=sheet.used==null ? null : new List<Color32>(sheet.used);
            var faces=sheet.lens ? null : new List<int>(sheet.faces.Length+1024);
            var middles=new Dictionary<(int,int),int>();
            int hot=0;

            // An edge decides alone, so two triangles always agree on it.
            float Excess(int i,int j)
            {
                Vector3 a=corners[i].p,b=corners[j].p;
                float length=(b-a).magnitude,limit=float.PositiveInfinity;
                if(length<.055f) return 0;
                foreach(var one in near) limit=Mathf.Min(limit,one.Edge(a,b));
                return length-limit;
            }
            int Middle(int a,int b)
            {
                if(a>b) (a,b)=(b,a);
                if(middles.TryGetValue((a,b),out int m)) return m;
                middles.Add((a,b),m=corners.Count);
                corners.Add(new Corner { p=(corners[a].p+corners[b].p)*.5f,n=(corners[a].n+corners[b].n).normalized });
                grain?.Add((grain[a]+grain[b])*.5f);
                batch?.Add(batch[a]);
                used?.Add(Color32.Lerp(used[a],used[b],.5f));
                return m;
            }
            void Refine(int a,int b,int c,int level=0)
            {
                float ab=Excess(a,b),bc=Excess(b,c),ca=Excess(c,a);
                if(!(ab>0 || bc>0 || ca>0) || level>=48 || Vector3.Cross(corners[b].p-corners[a].p,corners[c].p-corners[a].p).sqrMagnitude<1e-11f) { faces.Add(a); faces.Add(b); faces.Add(c); return; }
                if(bc>ab && bc>=ca) (a,b,c)=(b,c,a);
                else if(ca>ab) (a,b,c)=(c,a,b);
                int m=Middle(a,b);
                Refine(a,m,c,level+1);
                Refine(m,b,c,level+1);
            }
            for(int i=0;!sheet.lens && i<sheet.faces.Length;i+=3)
            {
                int a=sheet.faces[i],b=sheet.faces[i+1],c=sheet.faces[i+2];
                var box=new Bounds(corners[a].p,Vector3.zero);
                box.Encapsulate(corners[b].p);
                box.Encapsulate(corners[c].p);
                if(AnyNear(near,box)) { Refine(a,b,c); hot++; }
                else { faces.Add(a); faces.Add(b); faces.Add(c); }
            }
            if(!sheet.lens && hot==0 && open.Length==0) return cut;
            bool moved=false;
            for(int i=0;i<corners.Count;i++)
            {
                var v=corners[i];
                var shift=HullBuckle.Move(v.p,near,walls);
                if(shift==Vector3.zero) continue;
                moved=true;
                var side=Vector3.Cross(v.n,Mathf.Abs(v.n.y)<.8f ? Vector3.up : Vector3.right).normalized;
                var up=Vector3.Cross(v.n,side);
                var turned=Vector3.Cross(side*Step+HullBuckle.Move(v.p+side*Step,near,walls)-shift,up*Step+HullBuckle.Move(v.p+up*Step,near,walls)-shift);
                if(Vector3.Dot(turned,v.n)>0) v.n=turned.normalized;
                v.p+=shift;
                corners[i]=v;
            }
            int whole=corners.Count;
            if(open.Length>0)
            {
                var panel=new Panel { corners=corners,grain=grain,batch=batch,used=used };
                var own=new HullPuncture.Sleeve();
                int before=faces.Count;
                foreach(var hole in open) hole.Cut(panel,faces,true,true,null,own);
                moved|=corners.Count!=whole || faces.Count!=before;
                if(!sheet.leaf) lock(padded) padded.Take(own);
                else if(corners.Count>0)
                {
                    // It hangs in the leaf and goes where the leaf goes.
                    foreach(int i in own.faces) faces.Add(corners.Count+i);
                    for(int i=0;i<own.p.Count;i++)
                    {
                        corners.Add(new Corner { p=own.p[i],n=own.n[i] });
                        grain?.Add(grain[0]);
                        batch?.Add(batch[0]);
                        used?.Add(default);
                    }
                }
            }
            if(!moved) return cut;
            var bounds=new Bounds(corners[0].p,Vector3.zero);
            foreach(var v in corners) bounds.Encapsulate(v.p);
            (cut.corners,cut.grain,cut.batch,cut.used,cut.faces,cut.bounds)=(corners,grain,batch,used,faces,bounds);
            return cut;
        }

        static void Show(Cut cut)
        {
            var sheet=cut.sheet;
            if(!sheet.filter) return;
            sheet.moved=cut.corners!=null;
            // VesselLighting may split a lens into a private mesh between blows.
            // Move its original vertices in place so every switch keeps its faces.
            if(sheet.lens)
            {
                var mesh=sheet.filter.sharedMesh;
                if(sheet.moved)
                {
                    if(mesh==sheet.part.Mesh) mesh=sheet.filter.sharedMesh=sheet.bent=Object.Instantiate(mesh);
                    mesh.SetVertexBufferData(cut.corners,0,0,cut.corners.Count);
                    mesh.bounds=cut.bounds;
                }
                else if(mesh==sheet.bent) sheet.filter.sharedMesh=sheet.part.Mesh;
                else if(mesh!=sheet.part.Mesh)
                {
                    mesh.SetVertexBufferData(sheet.corners,0,0,sheet.corners.Length);
                    mesh.bounds=sheet.rest;
                }
                if(sheet.bent && sheet.filter.sharedMesh!=sheet.bent) { Object.Destroy(sheet.bent); sheet.bent=null; }
                return;
            }
            var prior=sheet.bent;
            sheet.bent=null;
            if(cut.corners==null) sheet.filter.sharedMesh=sheet.part.Mesh;
            else
            {
                const MeshUpdateFlags quiet=MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices;
                var mesh=sheet.bent=new Mesh { name=sheet.part.Mesh.name+" buckled" };
                int count=cut.corners.Count;
                mesh.SetVertexBufferParams(count,sheet.layout);
                mesh.SetVertexBufferData(cut.corners,0,0,count,0,quiet);
                if(cut.grain!=null) mesh.SetVertexBufferData(cut.grain,0,0,count,1,quiet);
                else mesh.SetVertexBufferData(cut.batch,0,0,count,1,quiet);
                if(cut.used!=null) mesh.SetVertexBufferData(cut.used,0,0,count,2,quiet);
                mesh.SetIndexBufferParams(cut.faces.Count,IndexFormat.UInt32);
                mesh.SetIndexBufferData(cut.faces,0,0,cut.faces.Count,quiet);
                mesh.subMeshCount=1;
                mesh.SetSubMesh(0,new SubMeshDescriptor(0,cut.faces.Count) { bounds=cut.bounds,vertexCount=count },quiet);
                mesh.bounds=cut.bounds;
                // RainContact rebuilds its MeshCollider from the damaged lining.
                mesh.UploadMeshData(false);
                sheet.filter.sharedMesh=mesh;
            }
            if(prior) Object.Destroy(prior);
        }

        // What boots and shoulders meet follows the metal, in small tilted plates.
        void Pave()
        {
            if(deck) Object.Destroy(deck.gameObject);
            deck=null;
            if(buckles.Length==0) return;
            deck=new GameObject("Buckled deck").transform;
            deck.SetParent(cabin.transform,false);
            for(float z=walls.Aft-2;z<17;z+=Cell)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    float low=walls.Inside(new(0,-9,z)).y, wall=walls.Inside(new(side*9,low+1,z)).x, most=0;
                    if(Mathf.Abs(wall)<.5f) continue;
                    for(float up=.25f;up<1.8f;up+=.35f) most=Mathf.Max(most,-side*Displacement(new(wall,low+up,z)).x);
                    if(most>.03f) Plate("Buckled wall",new(wall+side*(.10f-most),low+.9f,z),Quaternion.identity,new(.2f,1.8f,Cell+.02f));
                }
                for(float x=-3.9f;x<4;x+=Cell)
                {
                    if(!walls.Floor(x,z,out float y)) continue;
                    Vector3 Top(float dx,float dz) => new Vector3(x+dx,y,z+dz)+Displacement(new(x+dx,y,z+dz));
                    var p=Top(0,0);
                    if(p.y-y<.012f) continue;
                    const float h=.5f*Cell;
                    var ahead=Top(0,h)-Top(0,-h);
                    var normal=Vector3.Cross(ahead,Top(h,0)-Top(-h,0)).normalized;
                    if(normal.y<.5f) continue;
                    Plate("Pressure deck",p-normal*.05f,Quaternion.LookRotation(ahead,normal),new(Cell+.03f,.10f,Cell/Mathf.Max(.7f,normal.y)+.03f));
                }
            }
        }

        void Plate(string name,Vector3 at,Quaternion turn,Vector3 size)
        {
            var part=new GameObject(name).transform;
            part.SetParent(deck,false);
            part.SetLocalPositionAndRotation(at,turn);
            part.gameObject.AddComponent<BoxCollider>().size=size;
        }

        public void Dispose()
        {
            if(work!=null) { work.Wait(); Finish(); }
            ready.Clear();
            if(deck) Object.Destroy(deck.gameObject);
            batting=null;
            Pad();
            if(padding) Object.Destroy(padding);
            foreach(var sheet in sheets)
            {
                if(!sheet.moved) continue;
                if(sheet.filter) Show(new Cut { sheet=sheet });
                else if(sheet.bent) Object.Destroy(sheet.bent);
            }
        }
    }
}
