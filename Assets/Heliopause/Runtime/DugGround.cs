using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Meshes and colliders for the ground that somebody has opened. All
    // geometry is built on worker threads. Touching chunks change together.
    // Independent pits and their notices can finish on different frames.
    sealed class DugGround : IDisposable
    {
        const int Chunk=GroundLedger.Chunk;
        const float Range=440;
        // Main thread time that one frame may spend here.
        const double Budget=.7;

        sealed class Piece
        {
            internal int3 key;
            internal int level=-1;
            internal uint coarse;
            internal Mesh mesh, spare, detail;
            internal MeshFilter trim;
            internal MeshFilter shape;
            internal MeshRenderer skin;
            internal MeshCollider solid;
        }

        // Where the surface has moved, for everything that grows or lies on it.
        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Survey : IJob
        {
            [ReadOnly] internal GroundField field;
            internal double x, z;
            internal NativeArray<uint> bits;
            public void Execute()
            {
                for(int b=0;b<32;b++)
                for(int a=0;a<32;a++)
                {
                    if(field.Moved(x+(a+.5)*.25,z+(b+.5)*.25,out bool still)) bits[b]|=1u<<a;
                    if(still) bits[32+b]|=1u<<a;
                }
            }
        }

        sealed class Reading
        {
            internal (int x,int z) column;
            internal int after;
            internal GroundLedger.Plot plot;
            internal Survey job;
            internal JobHandle handle;
        }

        sealed class Work
        {
            internal Piece piece;
            internal int level;
            internal uint coarse;
            internal GroundLedger.Plot plot;
            internal GroundContour job;
            internal LavaDetail detail;
            internal Mesh trim;
            internal JobHandle handle;
            internal bool visible;
            internal byte stage;    // 0 contouring, 1 baking, 2 ready, 3 prepared
        }

        // The cabin of a wreck stays empty, as ImpactPatch keeps it in the tiles.
        // Not compiled, since it asks the hull. It only runs beside a wreck.
        struct Hollow : IJob
        {
            internal NativeList<GroundVertex> vertices;
            internal NativeList<int> indices;
            internal double x, z;
            public void Execute()
            {
                bool[] hidden=new bool[vertices.Length], room=new bool[vertices.Length];
                bool any=false;
                for(int i=0;i<hidden.Length;i++)
                {
                    var p=vertices[i].position;
                    any|=hidden[i]=Wreck.Inside(x+p.x,p.y,z+p.z);
                    room[i]=hidden[i] && Wreck.Room(x+p.x,p.y,z+p.z);
                }
                if(!any) return;
                int kept=0;
                for(int i=0;i<indices.Length;i+=3)
                {
                    if(hidden[indices[i]] && hidden[indices[i+1]] && hidden[indices[i+2]]) continue;
                    if(room[indices[i]] || room[indices[i+1]] || room[indices[i+2]]) continue;
                    for(int k=0;k<3;k++) indices[kept++]=indices[i+k];
                }
                indices.Resize(kept,NativeArrayOptions.UninitializedMemory);
            }
        }

        struct Bake : IJob
        {
            internal EntityId mesh;
            internal MeshColliderCookingOptions options;
            public void Execute() => Physics.BakeMesh(mesh,false,options);
        }

        static readonly VertexAttributeDescriptor[] Layout={
            new(VertexAttribute.Position), new(VertexAttribute.Normal),
            new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
            new(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,4),
            new(VertexAttribute.TexCoord2,VertexAttributeFormat.Float32,4),
            new(VertexAttribute.TexCoord3,VertexAttributeFormat.Float32,2)
        };

        readonly Transform root;
        readonly Material surface;
        readonly Dictionary<int3,Piece> pieces=new();
        readonly List<Work> batch=new();
        readonly List<Reading> readings=new();
        readonly SortedSet<(int priority,float distance,int3 key)> queue=new(
            Comparer<(int priority,float distance,int3 key)>.Create((a,b)=>
                (a.priority,a.distance,a.key.x,a.key.y,a.key.z).CompareTo((b.priority,b.distance,b.key.x,b.key.y,b.key.z))));
        readonly HashSet<(int x,int z)> surveyed=new();
        readonly HashSet<int3> unpinned=new();
        readonly List<int3> neighbours=new();
        readonly Dictionary<int3,(GroundLedger.Plot plot,int open)> pins=new();
        readonly Dictionary<int3,Work> pending=new();
        readonly List<Work> group=new();
        readonly List<(int x,int z)> edges=new();
        HashSet<int3> dirty=new();
        IEnumerator<int> steps;
        int3 batchCentre;
        int notice;

        readonly Plane[] planes=new Plane[6];
        List<(double x,double z,float reach,bool crash,bool step)> news=new();
        readonly HashSet<(int x,int z)> published=new();
        readonly Stopwatch clock=new();
        GroundLedger.World world;
        int planet=-1;
        int3 centre=int.MinValue;
        double grainX=double.NaN, grainZ;
        int grainWorld=-1;
        bool moved;
        (double east,double north) placed=(double.NaN,0);

        // Largest and total main thread cost in milliseconds, for the checks.
        internal static double Peak, Spent;
        internal static int Frames, Swaps, Triangles;
        internal static readonly double[] Phases=new double[5];     // Worst begin, schedule, upload, contact and swap
        internal static double Latency;
        double started;
        internal static bool Idle { get; private set; }=true;
        // The last change is not drawn yet, so another one would only wait.
        internal static bool Busy { get; private set; }
        // Everything that the record holds can be seen and stood on.
        internal static bool Laid => Idle && GroundLedger.Current is not { dirty: { Count: >0 } };

        // A square has gone to the volume or back to the terrain.
        internal event Action<double,double> Turned;

        internal DugGround(Transform root,Material surface)
        {
            this.root=root;
            this.surface=surface;
        }

        internal bool Any => published.Count>0;

        // The terrain drops exactly these squares from its own mesh.
        internal bool Published(int x,int z) => published.Contains((x,z));

        internal static int Level(int3 key,int3 centre)
        {
            int d=math.cmax(math.abs(key-centre));
            return d<=1?0:d<=4?1:d<=9?2:d<=20?3:4;
        }

        internal static uint Coarse(int3 key,int3 centre,int level)
        {
            uint mask=0;
            for(int j=-1;j<=1;j++)
            for(int k=-1;k<=1;k++)
            for(int i=-1;i<=1;i++)
                if(Level(key+new int3(i,j,k),centre)>level) mask|=1u<<(j+1)*9+(k+1)*3+i+1;
            return mask;
        }

        internal void Update(double east,double north,float height,Vector3 observer)
        {
            clock.Restart();
            Grains(east+observer.x,north+observer.z);
            GroundLedger.Tend();
            var current=GroundLedger.Drawn;
            if(world!=current || planet!=OceanWorld.World)
            {
                Clear();
                if(current!=null && planet!=OceanWorld.World) GroundLedger.Arrive(current);
                planet=OceanWorld.World;
                world=current;
            }
            if(world!=null)
            {
                Place(east,north);
                Recentre(east+observer.x,height+observer.y,north+observer.z);
                if(steps==null)
                {
                    double before=clock.Elapsed.TotalMilliseconds;
                    GroundLedger.Tubes(world,east+observer.x,height+observer.y,north+observer.z);
                    Begin(east+observer.x,north+observer.z);
                    Note(0,before);
                }
                if(steps!=null) Advance();
            }
            bool waiting=steps!=null;
            Skylight(east,north,height,observer);
            Busy=waiting;
            Idle=!waiting && (world==null || world.dirty.Count==0 && world.sliding.Count==0) && GroundJudge.Idle;
            double spent=clock.Elapsed.TotalMilliseconds;
            Peak=Math.Max(Peak,spent);
            Spent+=spent;
            Frames++;
        }

        // Same tangent frame as seaUV and local.y in the ground shader.
        static readonly int opening=Shader.PropertyToID("_TubeOpening");
        static readonly int thickness=Shader.PropertyToID("_TubeThickness");
        LavaTubes.Cave litTube;
        MeshRenderer pool;
        Mesh water;
        Material still;

        void PlacePool(LavaTubes.Cave cave,Vector4 hole)
        {
            ref var tube=ref cave.tube;
            if(!pool)
            {
                var surfaceObject=new GameObject("Sky pool");
                surfaceObject.transform.SetParent(root,false);
                water=new Mesh { name="Still water",
                    vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)},
                    triangles=new[]{0,1,2,0,2,3} };
                surfaceObject.AddComponent<MeshFilter>().sharedMesh=water;
                pool=surfaceObject.AddComponent<MeshRenderer>();
                pool.shadowCastingMode=ShadowCastingMode.Off;
                still=new Material(Resources.Load<Shader>("SkyPool"));
                pool.sharedMaterial=still;
            }
            var offset=tube.pool.xyz-tube.hole;
            if(cave!=litTube || !pool.enabled)
                still.SetVector("_Basin",new Vector4(offset.x,offset.y,offset.z,tube.pool.w));
            pool.transform.localPosition=new Vector3(hole.x+offset.x,hole.y+offset.y,hole.z+offset.z);
            pool.transform.localScale=Vector3.one*tube.pool.w;
            pool.enabled=true;
        }
        internal bool InTube { get; private set; }

        void Skylight(double east,double north,float height,Vector3 observer)
        {
            LavaTubes.Cave nearest=null;
            Vector4 hole=default;
            float best=60*60;
            if(world!=null)
                foreach(var cave in world.tubes)
                {
                    ref var t=ref cave.tube;
                    float x=(float)(t.x-east)+t.hole.x, z=(float)Math.IEEERemainder(t.z-north,2*Math.PI*Radius)+t.hole.z;
                    float d=(x-observer.x)*(x-observer.x)+(z-observer.z)*(z-observer.z);
                    if(d>=best) continue;
                    best=d;
                    nearest=cave;
                    hole=new Vector4(x,t.floor+t.hole.y,z,t.shaft);
                }
            if(nearest!=null && nearest!=litTube)
            {
                ref var t=ref nearest.tube;
                Shader.SetGlobalVector("_TubeMouth",new Vector4(-t.hole.x,-t.hole.y,-t.hole.z,t.pool.w));
                Shader.SetGlobalFloat(thickness,Mathf.Max(0,IntactHeight(t.x+t.hole.x,t.z+t.hole.z)-hole.y));
            }
            if(nearest!=null || litTube!=null) Shader.SetGlobalVector(opening,hole);
            if(nearest!=null && nearest.tube.pool.w>0) PlacePool(nearest,hole);
            else if(pool) pool.enabled=false;
            InTube=false;
            if(nearest!=null && height+observer.y<=hole.y)
            {
                ref var t=ref nearest.tube;
                var eye=t.hole+new float3(observer.x-hole.x,height+observer.y-hole.y,observer.z-hole.z);
                InTube=t.Smooth(eye)<=LavaTube.Rough;
            }
            litTube=nearest;
        }

        void Note(int phase,double before) => Phases[phase]=Math.Max(Phases[phase],clock.Elapsed.TotalMilliseconds-before);

        internal void Part(Collider body,bool open)
        {
            foreach(var piece in pieces.Values)
                if(piece.solid && piece.shape.gameObject.activeSelf) Physics.IgnoreCollision(body,piece.solid,open);
        }

        void Place(double east,double north)
        {
            if(placed==(east,north)) return;
            placed=(east,north);
            foreach(var piece in pieces.Values)
                if(piece.shape) piece.shape.transform.localPosition=Offset(piece.key,east,north);
        }

        static Vector3 Offset(int3 key,double east,double north) => new((float)(key.x*(double)Chunk-east),0,
            (float)Math.IEEERemainder(key.z*(double)Chunk-north,2*Math.PI*Radius));

        // Change levels only after a clear step into the next chunk, so that
        // standing on a border does not rebuild both sides again and again.
        void Recentre(double x,float y,double z)
        {
            var middle=(new double3(x,y,z)/Chunk)-(double3)centre-.5;
            if(centre.x!=int.MinValue && math.cmax(math.abs(middle))<.72) return;
            centre=(int3)math.floor(new double3(x,y,z)/Chunk);
            moved=true;
        }

        void Begin(double x,double z)
        {
            if(moved && planet==LifeLake.Home) GroundLedger.Rime(world,x,z);
            if(!moved && world.dirty.Count==0 && world.news.Count==0 && world.sliding.Count==0 && GroundLedger.Retired.Count==0) return;
            started=Time.realtimeSinceStartupAsDouble;
            batchCentre=centre;
            steps=Build(x,z,moved);
            moved=false;
        }

        // Each yield ends one unit of main thread work. Even when upkeep
        // spent the allowance, do one unit. Never spin on a worker.
        void Advance()
        {
            do
            {
                double before=clock.Elapsed.TotalMilliseconds;
                if(!steps.MoveNext())
                {
                    steps.Dispose();
                    steps=null;
                    Note(4,before);
                    break;
                }
                if(steps.Current<0) break;
                Note(steps.Current,before);
            } while(clock.Elapsed.TotalMilliseconds<Budget);
            JobHandle.ScheduleBatchedJobs();
        }

        IEnumerable<int3> Keys(bool travel)
        {
            if(travel)
            {
                int count=world.chunks.Count;
                for(int i=0;i<count;i++) yield return world.chunks[i];
            }
            else foreach(var key in dirty) yield return key;
        }

        // A slide or fill can depend on every earlier stroke. Prioritize
        // the resulting dirty chunks only, after the ordered replay.
        internal static int Priority(int level,bool visible,bool guest,double dx,double dz)
        {
            if(level==0) return 0;
            if(guest)
            {
                double x=Math.Max(0,Math.Abs(dx)-Chunk*.5), z=Math.Max(0,Math.Abs(dz)-Chunk*.5);
                if(x*x+z*z<=50*50) return 1;
            }
            return visible?2:3;
        }

        IEnumerator<int> Build(double x,double z,bool travel)
        {
            for(int i=GroundLedger.Retired.Count-1;i>=0;i--)
            {
                GroundLedger.ReleaseAt(i);
                yield return 0;
            }
            foreach(int phase in GroundLedger.Settle(world)) yield return phase;
            // Detach both lists together. New edits cannot extend this pass.
            (dirty,world.dirty)=(world.dirty,dirty);
            (news,world.news)=(world.news,news);
            int through=world.log.Count;
            var camera=Camera.main;
            var origin=placed;
            if(camera) GeometryUtility.CalculateFrustumPlanes(camera.projectionMatrix*camera.worldToCameraMatrix*root.localToWorldMatrix,planes);
            foreach(var key in Keys(travel))
            {
                bool known=pieces.TryGetValue(key,out var piece);
                double dx=(key.x+.5)*Chunk-x, dz=Math.IEEERemainder((key.z+.5)*Chunk-z,2*Math.PI*Radius);
                if(dx*dx+dz*dz>=Range*Range)
                {
                    if(known) Remove(piece);
                    yield return 0;
                    continue;
                }
                int level=Level(key,batchCentre);
                if(!known || piece.level!=level || piece.coarse!=Coarse(key,batchCentre,level) || dirty.Contains(key))
                {
                    var middle=Offset(key,origin.east,origin.north)+new Vector3(.5f,key.y+.5f,.5f)*Chunk;
                    bool visible=camera && GeometryUtility.TestPlanesAABB(planes,new Bounds(middle,Vector3.one*Chunk));
                    float distance=math.distancesq((float3)key,(float3)batchCentre);
                    unpinned.Add(key);
                    queue.Add((Priority(level,visible,GroundLog.Guest,dx,dz),distance,key));
                }
                yield return 0;
                // Doubt always wakes the column. Travel revisits distant ones.
                var column=(key.x,key.z);
                if(!world.stale.TryGetValue(column,out int after) || !surveyed.Add(column)) continue;
                var plot=GroundLedger.At(planet,world,key.x,key.z);
                plot.readers++;
                var reading=new Reading { column=column, after=after, plot=plot, job=new Survey { field=plot.field,
                    x=key.x*(double)Chunk, z=key.z*(double)Chunk, bits=new NativeArray<uint>(64,Allocator.Persistent) } };
                reading.job.field.rest=true;
                reading.handle=reading.job.Schedule();
                readings.Add(reading);
                yield return 1;
            }
            dirty.Clear();
            surveyed.Clear();
            while(queue.Count>0)
            {
                var next=queue.Min;
                if(unpinned.Remove(next.key))
                {
                    neighbours.Add(next.key);
                    for(int n=0;n<neighbours.Count;n++)
                    {
                        var key=neighbours[n];
                        for(int j=-1;j<=1;j++)
                        for(int k=-1;k<=1;k++)
                        for(int i=-1;i<=1;i++)
                        {
                            var other=key+new int3(i,j,k);
                            if(unpinned.Remove(other)) neighbours.Add(other);
                        }
                        yield return 0;
                    }
                    // Capture touching borders in one update. Later edits
                    // retire the plots and wake the next batch.
                    foreach(var key in neighbours)
                    {
                        var plot=GroundLedger.At(planet,world,key.x,key.z);
                        plot.readers++;
                        pins.Add(key,(plot,OpenMask(world,key)));
                    }
                    neighbours.Clear();
                    yield return 0;
                }
                queue.Remove(next);
                Schedule(next.key);
                yield return 1;
            }
            while(readings.Count>0)
            {
                var reading=readings[^1];
                while(!reading.handle.IsCompleted) yield return -1;
                Finish(reading);
                yield return 2;
            }
            // Submit all bakes before waiting for any of them.
            foreach(var work in batch)
            {
                while(!work.handle.IsCompleted) yield return -1;
                work.handle.Complete();
                work.plot.readers--;
                work.plot=null;
                Upload(work);
                yield return 2;
            }
            if(batch.Count>0) Triangles=0;
            foreach(var work in batch)
            {
                if(work.stage==1)
                {
                    while(!work.handle.IsCompleted) yield return -1;
                    work.handle.Complete();
                }
                Prepare(work,placed.east,placed.north);
                pending.Add(work.piece.key,work);
                yield return 3;
            }
            // Join face, edge and corner neighbours before exposing any of
            // them. A single connected surface is the smallest safe swap.
            foreach(var work in batch)
            {
                if(!pending.Remove(work.piece.key)) { yield return 4; continue; }
                group.Add(work);
                for(int n=0;n<group.Count;n++)
                {
                    var member=group[n];
                    var key=member.piece.key;
                    const int squares=Chunk/Spacing;
                    for(int k=0;k<squares;k++)
                    for(int i=0;i<squares;i++)
                        if(member.job.IsOpen(i+1,k+1))
                            edges.Add((key.x*squares+i,key.z*squares+k));
                    FreeBuffers(member);
                    member.stage=3;
                    for(int j=-1;j<=1;j++)
                    for(int k=-1;k<=1;k++)
                    for(int i=-1;i<=1;i++)
                        if(pending.Remove(key+new int3(i,j,k),out var neighbour)) group.Add(neighbour);
                    yield return 4;
                }
                Swap();
                group.Clear();
                yield return 4;
            }
            if(batch.Count>0)
            {
                batch.Clear();
                Swaps++;
                Latency=Time.realtimeSinceStartupAsDouble-started;
            }
            world.shown=through;
            // Preserve the order and exact footprint of notices. Never merge
            // across a crash, a step, or a different area.
            while(notice<news.Count)
            {
                var item=news[notice++];
                if(item.crash || item.step || notice==1 || news[notice-2]!=item)
                    GroundLedger.Publish(planet,item.x,item.z,item.reach,item.crash,item.step);
                yield return 4;
            }
            news.Clear();
            notice=0;
        }

        void Finish(Reading reading)
        {
            reading.handle.Complete();
            reading.plot.readers--;
            // A stroke that came in meanwhile has asked for another survey.
            if(world.stale.TryGetValue(reading.column,out int after) && after==reading.after)
            {
                world.survey[reading.column]=reading.job.bits.ToArray();
                world.stale.Remove(reading.column);
            }
            reading.job.bits.Dispose();
            readings.RemoveAt(readings.Count-1);
        }

        void Schedule(int3 key)
        {
            if(!pieces.TryGetValue(key,out var piece)) pieces.Add(key,piece=new Piece { key=key });
            int level=Level(key,batchCentre);
            var work=new Work { piece=piece, level=level, coarse=Coarse(key,batchCentre,level) };
            pins.Remove(key,out var pin);
            work.plot=pin.plot;
            work.job=Contour(pin.plot,key,level,work.coarse,pin.open);
            work.handle=work.job.Schedule();
            if(Wreck.Near(key.x*(double)Chunk,key.z*(double)Chunk,Chunk))
                work.handle=new Hollow { vertices=work.job.vertices, indices=work.job.indices,
                    x=key.x*(double)Chunk, z=key.z*(double)Chunk }.Schedule(work.handle);
            var tube=work.job.field.tube;
            bool lava=tube.active && level<=2 && work.job.y<=tube.floor+tube.high.y && work.job.y+Chunk>=tube.floor;
            if(lava || level==0)
            {
                work.detail=new LavaDetail {
                    tube=tube, origin=lava?tube.Local(work.job.x,0,work.job.z):default,
                    rock=work.job.vertices, faces=work.job.indices,
                    vertices=new NativeList<GroundVertex>(Allocator.Persistent), indices=new NativeList<int>(Allocator.Persistent)
                };
                if(lava) work.handle=work.detail.Schedule(work.handle);
                if(level==0)
                    work.handle=new SoilClods {
                        field=work.job.field, key=key,
                        surface=work.job.vertices, faces=work.job.indices,
                        vertices=work.detail.vertices, indices=work.detail.indices
                    }.Schedule(work.handle);
            }
            batch.Add(work);
        }

        internal static GroundContour Contour(GroundLedger.World world,int3 key,int level,uint coarse,out GroundLedger.Plot plot)
        {
            plot=GroundLedger.At(OceanWorld.World,world,key.x,key.z);
            return Contour(plot,key,level,coarse,OpenMask(world,key));
        }

        static int OpenMask(GroundLedger.World world,int3 key)
        {
            int open=0;
            const int squares=Chunk/Spacing;
            for(int k=0;k<4;k++)
            for(int i=0;i<4;i++)
                if(world.open.Contains((key.x*squares+i-1,key.z*squares+k-1))) open|=1<<(k*4+i);
            return open;
        }

        static GroundContour Contour(GroundLedger.Plot plot,int3 key,int level,uint coarse,int open)
        {
            int cells=64>>level;
            return new GroundContour
            {
                field=plot.field, open=open,
                x=key.x*(double)Chunk, y=key.y*Chunk, z=key.z*(double)Chunk, cells=cells, cell=Chunk/(float)cells, coarse=coarse,
                vertices=new NativeList<GroundVertex>(4096,Allocator.Persistent), indices=new NativeList<int>(16384,Allocator.Persistent)
            };
        }

        void Upload(Work work)
        {
            var vertices=work.job.vertices;
            var indices=work.job.indices;
            var piece=work.piece;
            if(indices.Length==0)
            {
                work.stage=2;
                return;
            }
            var mesh=piece.spare?piece.spare:piece.spare=new Mesh { name="Dug ground" };
            Fill(mesh,piece.key,vertices,indices);
            if(work.detail.indices.IsCreated && work.detail.indices.Length>0)
            {
                work.trim=new Mesh { name="Ground detail" };
                Fill(work.trim,piece.key,work.detail.vertices,work.detail.indices);
            }
            work.handle=new Bake { mesh=mesh.GetEntityId(), options=Cooking }.Schedule();
            work.stage=1;
        }

        static void Fill(Mesh mesh,int3 key,NativeList<GroundVertex> vertices,NativeList<int> indices)
        {
            const MeshUpdateFlags quiet=MeshUpdateFlags.DontValidateIndices|MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontNotifyMeshUsers;
            mesh.Clear();
            mesh.SetVertexBufferParams(vertices.Length,Layout);
            mesh.SetVertexBufferData(vertices.AsArray(),0,0,vertices.Length,0,quiet);
            mesh.SetIndexBufferParams(indices.Length,IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices.AsArray(),0,0,indices.Length,quiet);
            mesh.subMeshCount=1;
            var bounds=new Bounds(new Vector3(.5f,key.y+.5f,.5f)*Chunk,Vector3.one*(Chunk+8));
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,indices.Length) { bounds=bounds, vertexCount=vertices.Length },quiet);
            mesh.bounds=bounds;
        }

        const MeshColliderCookingOptions Cooking=MeshColliderCookingOptions.CookForFasterSimulation|
            MeshColliderCookingOptions.UseFastMidphase;

        void Prepare(Work work,double east,double north)
        {
            work.visible=work.job.indices.Length>0;
            if(!work.visible) return;
            var piece=work.piece;
            if(!piece.shape) Create(piece,east,north);
            if(work.trim && !piece.trim)
            {
                var trim=new GameObject("Ground detail");
                trim.transform.SetParent(piece.shape.transform,false);
                piece.trim=trim.AddComponent<MeshFilter>();
                trim.AddComponent<MeshRenderer>().sharedMaterial=surface;
            }
            Triangles+=work.job.indices.Length/3;
            if(work.detail.indices.IsCreated) Triangles+=work.detail.indices.Length/3;
        }

        void Swap()
        {
            foreach(var work in group)
            {
                var piece=work.piece;
                piece.level=work.level;
                piece.coarse=work.coarse;
                bool visible=work.visible;
                if(visible)
                {
                    (piece.mesh,piece.spare)=(piece.spare,piece.mesh);
                    piece.solid.sharedMesh=piece.mesh;
                    piece.shape.sharedMesh=piece.mesh;
                    piece.skin.enabled=true;
                }
                if(piece.shape && piece.shape.gameObject.activeSelf!=visible) piece.shape.gameObject.SetActive(visible);
                if(piece.trim) piece.trim.sharedMesh=work.trim;
                if(piece.detail) Object.Destroy(piece.detail);
                piece.detail=work.trim;
                work.trim=null;
            }
            // Terrain tiles must drop the same squares in this frame.
            foreach(var edge in edges)
                if(published.Add(edge)) Turned?.Invoke((edge.x+.5)*Spacing,(edge.z+.5)*Spacing);
            edges.Clear();
        }

        void Create(Piece piece,double east,double north)
        {
            // The name is how boots, wheels and hulls recognise soil.
            var part=new GameObject("Ocean island");
            part.transform.SetParent(root,false);
            part.transform.localPosition=Offset(piece.key,east,north);
            piece.shape=part.AddComponent<MeshFilter>();
            piece.skin=part.AddComponent<MeshRenderer>();
            piece.skin.sharedMaterial=surface;
            piece.skin.enabled=false;
            piece.solid=part.AddComponent<MeshCollider>();
            piece.solid.cookingOptions=Cooking;
        }

        static void FreeBuffers(Work work)
        {
            Free(work.job);
            if(!work.detail.indices.IsCreated) return;
            work.detail.indices.Dispose();
            work.detail.vertices.Dispose();
        }

        internal static void Free(in GroundContour job)
        {
            job.vertices.Dispose();
            job.indices.Dispose();
        }

        void Remove(Piece piece)
        {
            if(piece.shape) Object.Destroy(piece.shape.gameObject);
            if(piece.mesh) Object.Destroy(piece.mesh);
            if(piece.detail) Object.Destroy(piece.detail);
            if(piece.spare) Object.Destroy(piece.spare);
            pieces.Remove(piece.key);
            const int squares=Chunk/Spacing;
            for(int k=0;k<squares;k++)
            for(int i=0;i<squares;i++)
            {
                int x=piece.key.x*squares+i, z=piece.key.z*squares+k;
                // Without this the terrain keeps its hole after a new flight, a
                // loaded save or the step into another pilot's session.
                if(published.Remove((x,z))) Turned?.Invoke((x+.5)*Spacing,(z+.5)*Spacing);
            }
        }

        void Clear()
        {
            steps?.Dispose();
            steps=null;
            dirty.Clear();
            surveyed.Clear();
            pending.Clear();
            group.Clear();
            edges.Clear();
            foreach(var work in batch)
            {
                if(work.trim) Object.Destroy(work.trim);
                if(work.stage==3) continue;
                work.handle.Complete();
                if(work.plot!=null) work.plot.readers--;
                FreeBuffers(work);
            }
            batch.Clear();
            for(int i=readings.Count-1;i>=0;i--) Finish(readings[i]);
            if(notice<news.Count) world.news.InsertRange(0,news.GetRange(notice,news.Count-notice));
            news.Clear();
            notice=0;
            foreach(var pin in pins.Values) pin.plot.readers--;
            pins.Clear();
            neighbours.Clear();
            unpinned.Clear();
            queue.Clear();
            GroundLedger.Release();
            foreach(var piece in new List<Piece>(pieces.Values)) Remove(piece);
            published.Clear();
            moved=true;
        }

        // Heavy grains on the bedrock, for the walls around the eye. The bodies
        // of ore come from LodeView.
        void Grains(double x,double z)
        {
            if(grainWorld==OceanWorld.World && Math.Abs(x-grainX)<12 && Math.Abs(z-grainZ)<12) return;
            (grainWorld,grainX,grainZ)=(OceanWorld.World,x,z);
            Shader.SetGlobalFloat("_Placer",Strata.Placer(grainWorld,x,z,IntactHeight(x,z)));
        }

        public void Dispose()
        {
            Clear();
            if(pool) Object.Destroy(pool.gameObject);
            if(water) Object.Destroy(water);
            if(still) Object.Destroy(still);
            Shader.SetGlobalVector(opening,Vector4.zero);
            GroundLedger.Unload();
        }
    }
}
