using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // One mesh per level of detail for a thing of many rigid parts. The nearest
    // level is made of the very triangles of the original. The others are
    // worked out from it on a spare core, so a changed model needs no new asset.
    internal sealed class ThrongFigure : IDisposable
    {
        internal sealed class Level
        {
            internal Mesh Mesh;
            internal int Triangles;
            internal float Slack; // how far its surface strays, in metres
        }

        struct Part { internal Mesh Source; internal Matrix4x4 Place; internal byte Bone; internal byte[] Paints; internal bool Glass; internal int Pane; internal bool Clear(int slot) => Glass || slot==Pane; }
        sealed class Raw { internal Vector3[] points,normals,marks;  internal int[][] corners; }
        struct Pack
        {
            internal List<Vector3> points,normals;
            internal List<Color32> tags;
            internal Dictionary<int,Vector2> face;
            internal List<int> body,glass;
            internal float slack;
        }

        internal readonly string Name;
        internal readonly Level[] Levels;
        internal bool Ready { get; private set; }
        // The source meshes have been read and may go.
        internal bool Settled => waiting==0;
        internal double Seconds { get; private set; }
        internal string Laps { get; private set; }
        readonly List<Part> parts=new();
        readonly Raw[] raw;
        readonly Plan plan;
        int waiting, next;
        Task<Pack[]> work;
        Task sorting;
        Shape body, glass, reduced;
        Pack whole;
        Shape.Reduction cloth, dome;
        readonly Stopwatch clock=new();

        // What to keep at each level. Negative means sleeves with that many
        // sides round each limb, for figures whose bones are limbs.
        internal sealed class Plan
        {
            internal int FaceBone=-1;
            internal bool SeparateSuit;
            internal (int bone,int slot) Pane=(-1,-1); // one clear layer of a part that is otherwise cloth
            internal bool Whole;          // level 0 keeps every triangle
            internal float Cell;          // cluster first, in metres, for very large models
            internal int[] Targets;
            internal (int bone,Vector3 low,Vector3 high,int rings)[] Limbs;
        }

        internal ThrongFigure(string name,Plan plan,List<(Mesh mesh,Matrix4x4 place,byte bone,byte[] paints,bool glass)> source)
        {
            Name=name;
            this.plan=plan;
            Levels=new Level[plan.Targets.Length+(plan.Whole?1:0)];
            raw=new Raw[source.Count];
            foreach(var (mesh,place,bone,paints,glass) in source)
            {
                int slot=parts.Count;
                parts.Add(new Part{Source=mesh,Place=place,Bone=bone,Paints=paints,Glass=glass,Pane=bone==plan.Pane.bone?plan.Pane.slot:-1});
                raw[slot]=new Raw{corners=new int[mesh.subMeshCount][]};
                Read(mesh,raw[slot],glass || bone==plan.FaceBone);
            }
        }

        // The ship and the suit keep no copy in main memory. Ask the graphics
        // card for theirs, without making it wait.
        void Read(Mesh mesh,Raw to,bool marked)
        {
            int count=mesh.vertexCount;
            void Fetch(VertexAttribute what,Action<Vector3[]> store)
            {
                // A player build packs normals and texture coordinates.
                var format=mesh.GetVertexAttributeFormat(what);
                int size=mesh.GetVertexAttributeDimension(what), wide=Wide(format);
                int stream=mesh.GetVertexAttributeStream(what), stride=mesh.GetVertexBufferStride(stream), offset=mesh.GetVertexAttributeOffset(what);
                var buffer=mesh.GetVertexBuffer(stream);
                waiting++;
                AsyncGPUReadback.Request(buffer,r=>{
                    var bytes=r.GetData<byte>();
                    var values=new Vector3[count];
                    for(int i=0;i<count;i++)
                    for(int k=0;k<size && k<3;k++) values[i][k]=Number(bytes,i*stride+offset+k*wide,format);
                    store(values);
                    buffer.Dispose();
                    waiting--;
                });
            }
            Fetch(VertexAttribute.Position,v=>to.points=v);
            Fetch(VertexAttribute.Normal,v=>to.normals=v);
            // The dome marks its polished edge here. The head keeps its texture coordinates.
            if(marked) Fetch(VertexAttribute.TexCoord0,v=>to.marks=v);
            var ranges=new SubMeshDescriptor[mesh.subMeshCount];
            for(int i=0;i<ranges.Length;i++) ranges[i]=mesh.GetSubMesh(i);
            bool small=mesh.indexFormat==IndexFormat.UInt16;
            var indices=mesh.GetIndexBuffer();
            waiting++;
            AsyncGPUReadback.Request(indices,r=>{
                var bytes=r.GetData<byte>();
                for(int k=0;k<ranges.Length;k++)
                {
                    var list=to.corners[k]=new int[ranges[k].indexCount];
                    for(int i=0;i<list.Length;i++)
                    {
                        int at=ranges[k].indexStart+i;
                        list[i]=ranges[k].baseVertex+(small?bytes.ReinterpretLoad<ushort>(at*2):bytes.ReinterpretLoad<int>(at*4));
                    }
                }
                indices.Dispose();
                waiting--;
            });
        }

        static int Wide(VertexAttributeFormat format) => format switch
        {
            VertexAttributeFormat.Float32=>4,
            VertexAttributeFormat.Float16 or VertexAttributeFormat.SNorm16 or VertexAttributeFormat.UNorm16=>2,
            VertexAttributeFormat.SNorm8 or VertexAttributeFormat.UNorm8=>1,
            _=>throw new InvalidOperationException($"Cannot read vertices stored as {format}")
        };

        static float Number(NativeArray<byte> from,int at,VertexAttributeFormat format) => format switch
        {
            VertexAttributeFormat.Float32=>from.ReinterpretLoad<float>(at),
            VertexAttributeFormat.Float16=>Mathf.HalfToFloat(from.ReinterpretLoad<ushort>(at)),
            VertexAttributeFormat.SNorm16=>Mathf.Max(-1,from.ReinterpretLoad<short>(at)/32767f),
            VertexAttributeFormat.UNorm16=>from.ReinterpretLoad<ushort>(at)/65535f,
            VertexAttributeFormat.SNorm8=>Mathf.Max(-1,(sbyte)from[at]/127f),
            _=>from[at]/255f
        };

        // Call once a frame until it returns true. One mesh goes to the card a
        // frame, so nothing stalls.
        internal bool Tick()
        {
            if(Ready || waiting>0) return Ready;
            if(work==null)
            {
                sorting??=Task.Run(Sort);
                if(!sorting.IsCompleted) return false;
                if(sorting.IsFaulted) throw sorting.Exception;
                if(cloth==null)
                {
                    var targets=Array.FindAll(plan.Targets,t=>t>0);
                    cloth=new(reduced,targets);
                    dome=new(glass,Array.ConvertAll(targets,t=>t/16));
                }
                if(!cloth.Done || !dome.Done) return false;
                cloth.Finish();
                dome.Finish();
                Lap("reduced");
                work=Task.Run(Build);
            }
            if(!work.IsCompleted) return false;
            if(work.IsFaulted) throw work.Exception;
            var pack=work.Result[next];
            var mesh=new Mesh{name=$"{Name} {next}",indexFormat=IndexFormat.UInt32,hideFlags=HideFlags.HideAndDontSave};
            // Only the two nearest levels of people use the other half of the tag.
            var format=pack.face==null?VertexAttributeFormat.UNorm8:VertexAttributeFormat.Float16;
            mesh.SetVertexBufferParams(pack.points.Count,new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,format,4,1));
            mesh.SetVertices(pack.points);
            mesh.SetNormals(pack.normals);
            if(pack.face==null)
            {
                using var uv=new NativeArray<Color32>(pack.tags.ToArray(),Allocator.Temp);
                mesh.SetVertexBufferData(uv,0,0,uv.Length,1);
            }
            else
            {
                var uv=new NativeArray<Unity.Mathematics.half4>(pack.tags.Count,Allocator.Temp);
                for(int i=0;i<uv.Length;i++)
                {
                    var tag=pack.tags[i];
                    pack.face.TryGetValue(i,out var xy);
                    uv[i]=new Unity.Mathematics.half4(new Unity.Mathematics.float4(tag.r/255f,tag.g/255f,xy.x,xy.y));
                }
                mesh.SetVertexBufferData(uv,0,0,uv.Length,1);
                uv.Dispose();
            }
            mesh.subMeshCount=pack.glass.Count>0?2:1;
            mesh.SetTriangles(pack.body,0,false);
            if(pack.glass.Count>0) mesh.SetTriangles(pack.glass,1,false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            Levels[next]=new Level{Mesh=mesh,Triangles=(pack.body.Count+pack.glass.Count)/3,Slack=pack.slack};
            if(plan.SeparateSuit && next==1) UploadSuit();
            if(++next<Levels.Length) return false;
            Release();
            work=null;
            Array.Clear(raw,0,raw.Length);
            return Ready=true;
        }

        void Lap(string what) => Laps+=FormattableString.Invariant($"{what} {clock.Elapsed.TotalSeconds:F2} ");

        void Release()
        {
            cloth?.Dispose();
            dome?.Dispose();
            cloth=dome=null;
            body=glass=reduced=null;
            whole=default;
        }

        // Join the parts, and set aside the nearest level as it stands.
        void Sort()
        {
            clock.Start();
            body=new Shape();
            glass=new Shape();
            whole=new Pack{points=new(),normals=new(),tags=new(),body=new(),glass=new()};
            for(int k=0;k<raw.Length;k++)
            {
                var part=parts[k];
                var from=raw[k];
                for(int i=0;i<from.points.Length;i++) from.points[i]=part.Place.MultiplyPoint3x4(from.points[i]);
                for(int s=0;s<from.corners.Length;s++)
                    (part.Clear(s)?glass:body).Add(from.points,from.corners[s],part.Bone,part.Paints[Math.Min(s,part.Paints.Length-1)]);
                if(!plan.Whole) continue;
                // Keep the authored normals. A corner shared by two finishes splits.
                for(int s=0;s<from.corners.Length;s++)
                {
                    var place=new Dictionary<int,int>();
                    byte paint=part.Paints[Math.Min(s,part.Paints.Length-1)];
                    var list=part.Clear(s)?whole.glass:whole.body;
                    foreach(int v in from.corners[s])
                    {
                        if(!place.TryGetValue(v,out int at))
                        {
                            place[v]=at=whole.points.Count;
                            if(part.Bone==plan.FaceBone) (whole.face??=new())[at]=from.marks[v];
                            whole.points.Add(from.points[v]);
                            whole.normals.Add(part.Place.MultiplyVector(from.normals[v]).normalized);
                            whole.tags.Add(new Color32(part.Bone,part.Glass?(byte)Mathf.RoundToInt(from.marks[v].x):paint,0,0));
                        }
                        list.Add(at);
                    }
                }
            }
            reduced=plan.Cell>0?body.Cluster(plan.Cell):body;
            Lap("sorted");
        }

        Pack[] Build()
        {
            var made=new List<Pack>();
            if(plan.Whole) made.Add(whole);
            float slack=plan.Cell>0?plan.Cell*.5f:0;
            int taken=0;
            foreach(int target in plan.Targets)
            {
                Shape shape;
                if(target<0)
                {
                    shape=new Shape();
                    var all=new Shape();
                    all.Points.AddRange(body.Points);
                    all.Faces.AddRange(body.Faces);
                    foreach(var f in glass.Faces)
                        all.Faces.Add(new Shape.Face{A=f.A+body.Points.Count,B=f.B+body.Points.Count,C=f.C+body.Points.Count,Bone=(byte)(f.Bone+128),Paint=f.Paint});
                    all.Points.AddRange(glass.Points);
                    foreach(var (bone,low,high,rings) in plan.Limbs)
                        shape.Sleeve(all,bone,low,high,Mathf.Max(1,rings*-target/8),bone==0?-target+2:-target);
                    for(int i=0;i<shape.Faces.Count;i++)
                        if(shape.Faces[i].Bone>=128) { var f=shape.Faces[i]; f.Bone-=128; shape.Faces[i]=f; }
                    slack=.02f;
                }
                else
                {
                    float moved;
                    (shape,moved)=cloth.Take(taken++);
                    slack=Mathf.Max(slack,moved);
                }
                bool near=plan.Whole && made.Count==1;
                // Reduction welds the UV seams and closes the eyes. Keep the
                // authored low-detail head intact through the first reduction.
                if(near && whole.face!=null) shape.Faces.RemoveAll(f=>f.Bone==plan.FaceBone);
                var (p,n,t,c)=shape.Shade(target<0?-.2f:.55f);
                var pack=new Pack{points=p,normals=n,tags=t,body=c,glass=new(),slack=slack};
                if(near && whole.face!=null)
                {
                    pack.face=new();
                    var map=new Dictionary<int,int>();
                    foreach(int v in whole.body)
                    {
                        if(whole.tags[v].r!=plan.FaceBone) continue;
                        if(!map.TryGetValue(v,out int at))
                        {
                            map[v]=at=p.Count;
                            pack.face[at]=whole.face[v];
                            p.Add(whole.points[v]);
                            n.Add(whole.normals[v]);
                            t.Add(whole.tags[v]);
                        }
                        c.Add(at);
                    }
                }
                if(plan.SeparateSuit && near) Separate(pack);
                if(glass.Faces.Count>0 && near)
                {
                    // One step from the eye the dome still needs its own shader.
                    foreach(int v in whole.glass) { pack.glass.Add(p.Count); p.Add(whole.points[v]); n.Add(whole.normals[v]); t.Add(whole.tags[v]); }
                }
                else if(glass.Faces.Count>0 && target>0)
                {
                    var (dp,dn,dt,dc)=dome.Take(taken-1).Item1.Shade(-.2f);
                    foreach(int v in dc) c.Add(v+p.Count);
                    p.AddRange(dp); n.AddRange(dn); t.AddRange(dt);
                }
                made.Add(pack);
            }
            Lap("shaded");
            Seconds=clock.Elapsed.TotalSeconds;
            return made.ToArray();
        }

        // Give the articulated rig the same first reduction as the crowd.
        // Undo the rest transform and restore material slots so the ordinary
        // renderers still carry the wearer's finishes, lights and crew marks.
        sealed class Cut
        {
            internal Part Part;
            internal Matrix4x4 Back;
            internal readonly List<Vector3> Points=new(), Normals=new();
            internal List<int>[] Slots;
        }
        Cut[] cuts;
        readonly Dictionary<Mesh,Mesh> suit=new();
        internal Mesh Reduced(Mesh source) => suit.TryGetValue(source,out var mesh)?mesh:null;

        void Separate(Pack pack)
        {
            cuts=new Cut[SuitPose.Bones];
            foreach(var part in parts)
            {
                // The dome, collar and face keep their own shaders and motion.
                if(part.Bone is SuitPose.Helmet or SuitPose.Face) continue;
                var slots=new List<int>[part.Paints.Length];
                for(int i=0;i<slots.Length;i++) slots[i]=new();
                cuts[part.Bone]=new Cut{Part=part,Back=part.Place.inverse,Slots=slots};
            }
            var local=new int[pack.points.Count];
            for(int i=0;i<local.Length;i++)
            {
                var cut=cuts[pack.tags[i].r];
                if(cut==null) continue;
                local[i]=cut.Points.Count;
                cut.Points.Add(cut.Back.MultiplyPoint3x4(pack.points[i]));
                cut.Normals.Add(cut.Back.MultiplyVector(pack.normals[i]).normalized);
            }
            foreach(int i in pack.body)
            {
                var tag=pack.tags[i];
                var cut=cuts[tag.r];
                if(cut!=null) cut.Slots[Array.IndexOf(cut.Part.Paints,tag.g)].Add(local[i]);
            }
        }

        void UploadSuit()
        {
            foreach(var cut in cuts)
            {
                if(cut==null || cut.Points.Count==0) continue;
                var source=cut.Part.Source;
                var mesh=new Mesh{name=source.name+" distant",hideFlags=HideFlags.HideAndDontSave};
                suit[source]=mesh;
                mesh.SetVertices(cut.Points);
                mesh.SetNormals(cut.Normals);
                mesh.subMeshCount=cut.Slots.Length;
                for(int i=0;i<cut.Slots.Length;i++) mesh.SetTriangles(cut.Slots[i],i,false);
                mesh.bounds=source.bounds;
                mesh.UploadMeshData(true);
            }
            cuts=null;
        }

        public void Dispose()
        {
            Release();
            foreach(var mesh in suit.Values) Object.Destroy(mesh);
            foreach(var level in Levels) if(level?.Mesh) Object.Destroy(level.Mesh);
        }
    }
}
