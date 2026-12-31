using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The ground outside is a skin seen from above, and from below it is not there at
    // all. So wherever a ship that lies in it can be opened, the earth gets a body of its
    // own: everything under the surface and outside the ship, with a closed wall in the
    // plane of the door. It stands there before the door opens, reaches out past the plates
    // to where the drawn ground begins, and gives way to every tool like that ground.
    sealed class DoorEarth : IDisposable
    {
        // The wall stands this far outside the leaf, so that no bulge of it comes through.
        const float Clear=.045f, Frame=.32f, Patch=.25f, Seam=.04f;
        const string Solid="Ocean island"; // What every sole, hand and tool knows as ground

        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Depths : IJob
        {
            [ReadOnly] internal GroundField field;
            internal double3 origin;
            internal float3 right, up, ahead;
            internal int3 size;
            internal NativeArray<float> gap;
            public void Execute()
            {
                int n=0;
                for(int k=0;k<size.z;k++) for(int j=0;j<size.y;j++) for(int i=0;i<size.x;i++)
                {
                    var p=origin+(double3)(right*i+up*j+ahead*k);
                    gap[n++]=field.Distance(p.x,(float)p.y,p.z);
                }
            }
        }

        struct Bake : IJob
        {
            internal EntityId mesh;
            public void Execute() => Physics.BakeMesh(mesh,false,Cooking);
        }
        const MeshColliderCookingOptions Cooking=MeshColliderCookingOptions.CookForFasterSimulation|MeshColliderCookingOptions.UseFastMidphase;

        sealed class Shape
        {
            internal readonly List<Vector3> points=new(), normals=new();
            internal readonly List<Vector2> depths=new();
            internal readonly List<int> indices=new();
            internal float cover;       // The deepest that the opening lies in the ground, in metres
            internal List<Vector3> sources;
        }

        // One opening. The earth keeps out of the hollow and is built within the region.
        sealed class Mouth
        {
            internal Bounds hollow, region, frame;
            internal Vector3 way;       // Out of the ship, or zero for a room that is open all round
            internal float rim;         // Where the plates end, along that way
            internal HullWalls rooms;
            internal float step;
            internal GameObject root, heap;
            internal MeshCollider solid;
            internal Mesh shown, next, pile;
            internal List<Vector3> sources;
            internal float spilled, settle;
            internal bool fallen;
            internal Vector3 down, position;

            internal int stage;         // 0 idle, 1 sampling, 2 asking the volume, 3 shaping, 4 baking
            internal int3 size;
            internal double3 origin;
            internal Quaternion pose;
            internal float[] level, gap;
            internal double west, south;
            internal int wide, sampled;
            internal GroundLedger.Plot plot;
            internal NativeArray<float> answer;
            internal JobHandle handle;
            internal Task<Shape> work;
        }

        struct Clod { internal Mouth mouth; internal Vector3 p, v, spin; internal Quaternion q; internal float size; internal bool lies; }

        const int Most=48;
        readonly List<Mouth> mouths=new();
        readonly Clod[] clods=new Clod[Most];
        readonly Matrix4x4[] places=new Matrix4x4[Most];
        int count;
        Transform structure;
        RaycastHit[] hits=new RaycastHit[16];
        ParticleSystem dust;
        Material powder;
        ShipType ship;
        SternGate gate;
        Material wall, crumbs;
        Mesh lump;
        bool listening, buried;
        float until, due;
        int dug;
        Vector3 slipped;
        // Largest main thread cost of a frame in milliseconds, for the checks.
        internal static double Peak;
        readonly System.Diagnostics.Stopwatch clock=new();

        void Touched(int world,double x,double z,float radius) => until=Time.time+4;

        void Find(Expedition game)
        {
            Drop();
            ship=game.ObservedHull;
            gate=game.ObservedRamp;
            var model=game.Crew?.Visiting==true ? game.Crew.Deck : game.Model;
            structure=model.transform.Find(KestrelWalk.StructureName) ?? model.transform.parent.Find(KestrelWalk.StructureName);
            var door=game.steps.HatchBounds;
            Add(door,Vector3.right*ship.Entry.Out,door.center.x*ship.Entry.Out+door.extents.x,ship.Side.Sill.x*ship.Entry.Out);
            if(gate!=null)
            {
                var portal=gate.Portal;
                Add(new Bounds(gate.Sill+Vector3.up*(.5f*portal.y),new Vector3(2*portal.x,portal.y,.12f)),Vector3.back,-gate.Sill.z+.03f,0);
            }
            if(ship.Walls!=null)
                foreach(var yard in ship.Walls.Yards)
                {
                    var room=yard;
                    // Its bulkheads belong to other rooms, and those have doors of their own.
                    room.Expand(new Vector3(2.2f,2.2f,.4f));
                    mouths.Add(new Mouth { hollow=yard, region=room, frame=yard, step=.13f, rooms=ship.Walls });
                }

            void Add(Bounds frame,Vector3 way,float face,float sill)
            {
                // Through a recess or a sill, to a little beyond the plates.
                float reach=Mathf.Max(.3f,sill-face);
                for(;reach<4 && HullForm.Current.Inside(frame.center+way*reach,-.05f);reach+=.1f) {}
                float rim=face+reach;
                reach+=.9f;
                var side=new Vector3(Mathf.Abs(way.z),0,Mathf.Abs(way.x));
                var mouth=new Mouth { way=way, frame=frame, rim=rim, rooms=ship.Walls, step=side.x>0 ? .11f : .075f };
                var low=frame.min-side*Frame-Vector3.up*Frame;
                var high=frame.max+side*Frame+Vector3.up*Frame;
                Vector3 At(float along,Vector3 rest) => rest-way*Vector3.Dot(rest,way)+way*along;
                mouth.region=new Bounds(At(face,frame.center),Vector3.zero);
                mouth.region.Encapsulate(At(face-.15f,low));
                mouth.region.Encapsulate(At(face+reach,high));
                // Nothing of the hollow ends within the region but its outer face.
                mouth.hollow=new Bounds(At(face+Clear,low-2*Vector3.one),Vector3.zero);
                mouth.hollow.Encapsulate(At(face-4,high+2*Vector3.one));
                mouth.hollow.Encapsulate(At(face+Clear,high+2*Vector3.one));
                mouths.Add(mouth);
            }
        }

        internal void Tick(Expedition game,float dt)
        {
            var flight=game.Local;
            bool wanted=Kestrel.Active && !game.InOrbit && (flight.Embedded || flight.InGround && !flight.Digging);
            if(!wanted) { if(buried) { Drop(); buried=false; } return; }
            clock.Restart();
            if(!buried || ship!=game.ObservedHull || gate!=game.ObservedRamp)
            {
                Ready();
                Find(game);
                buried=true;
                slipped=flight.Position;
                dug=0;
                until=Time.time+6;
            }
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            if(GroundLedger.Stirred(ref dug,east,north,HullForm.Current.reach+4)) until=Time.time+4;
            if(flight.Opening) until=Time.time+1; else slipped=flight.Position;
            var slip=Quaternion.Inverse(game.Rotation)*Vector3.ClampMagnitude(flight.Position-slipped,60);
            wall.SetVector("_Slip",slip);
            var tint=CrashPlume.Tint(OceanWorld.World,east,north,0);
            wall.SetVector("_Tint",tint);
            crumbs.SetVector("_Tint",1.5f*tint);

            // One after the other, so that no frame pays for two.
            var busy=mouths.Find(m=>m.stage!=0);
            if(busy!=null) Work(game,busy,east,north);
            else if(Time.time<until && Time.time>=due)
            {
                due=Time.time+.25f;
                foreach(var mouth in mouths) Begin(game,mouth,east,north);
            }
            // The ground has let go of her, and nothing solid may ride along.
            bool holds=!(flight.Opening && flight.Given>=1);
            foreach(var mouth in mouths)
            {
                if(mouth.solid && mouth.solid.enabled!=holds) mouth.solid.enabled=holds;
                Spill(game,mouth,dt,holds);
            }
            Fall(game,dt);
            Peak=Math.Max(Peak,clock.Elapsed.TotalMilliseconds);
        }

        void Ready()
        {
            if(!listening) { listening=true; ImpactField.Changed+=Touched; }
            if(wall) return;
            var shader=Resources.Load<Shader>("PackedSoil");
            wall=new Material(shader) { name="Earth in the doors" };
            wall.SetFloat("_Pressed",2);
            crumbs=new Material(shader) { name="Earth on the deck", enableInstancing=true };
            List<Vector3> points=new(), normals=new();
            var indices=new List<int>();
            Rubble.Lump(points,normals,indices,Vector3.zero,Quaternion.identity,new Vector3(.5f,.36f,.44f),0,7);
            lump=new Mesh { name="Clod on the deck" };
            lump.SetVertices(points);
            lump.SetNormals(normals);
            lump.SetTriangles(indices,0);
        }

        // ------------------------------------------------------------- shape

        static void Begin(Expedition game,Mouth m,double east,double north)
        {
            m.pose=game.Rotation;
            var low=m.region.min;
            m.size=(int3)math.ceil((float3)m.region.size/m.step)+1;
            var from=m.pose*low;
            m.origin=new double3(east+from.x,game.Local.Position.y+(double)from.y,north+from.z);
            Vector2 least=Vector2.positiveInfinity, most=Vector2.negativeInfinity;
            var span=m.step*(Vector3)(float3)(m.size-1);
            for(int i=0;i<8;i++)
            {
                var p=m.pose*new Vector3((i&1)*span.x,(i>>1&1)*span.y,(i>>2)*span.z);
                least=Vector2.Min(least,new(p.x,p.z));
                most=Vector2.Max(most,new(p.x,p.z));
            }
            m.west=m.origin.x+least.x;
            m.south=m.origin.z+least.y;
            m.wide=(int)((most.x-least.x)/Patch)+2;
            int deep=(int)((most.y-least.y)/Patch)+2;
            m.level=new float[m.wide*deep];
            m.gap=null;
            m.sampled=0;
            m.stage=1;
        }

        void Work(Expedition game,Mouth m,double east,double north)
        {
            if(m.stage==1)
            {
                if(m.sampled==0 && Asks(m,east,north)) return;
                // The surface as it is drawn, a share of it in each frame.
                int end=Mathf.Min(m.level.Length,m.sampled+100);
                for(;m.sampled<end;m.sampled++)
                {
                    double x=m.west+m.sampled%m.wide*(double)Patch, z=m.south+m.sampled/m.wide*(double)Patch;
                    if(OceanWorld.TryFloor(x,z,out m.level[m.sampled])) continue;
                    // The tile is still to come. Look again when it may be there.
                    m.stage=0;
                    due=Time.time+.3f;
                    until=Mathf.Max(until,due+1);
                    return;
                }
                if(m.sampled==m.level.Length) Form(m);
                return;
            }
            if(m.stage==2)
            {
                if(!m.handle.IsCompleted) return;
                Answered(m);
                Form(m);
                return;
            }
            if(m.stage==3)
            {
                if(!m.work.IsCompleted) return;
                var work=m.work;
                m.work=null;
                m.stage=0;
                Publish(m,work.Result);
                return;
            }
            if(m.stage!=4 || !m.handle.IsCompleted) return;
            m.handle.Complete();
            m.solid.sharedMesh=m.next;
            m.root.GetComponent<MeshFilter>().sharedMesh=m.next;
            (m.shown,m.next)=(m.next,m.shown);
            m.root.SetActive(true);
            m.stage=0;
        }

        // Where somebody has dug, only the volume knows the caves and overhangs. It also
        // knows the surface, and no slower than it answers for a single place.
        static bool Asks(Mouth m,double east,double north)
        {
            var middle=m.pose*m.region.center;
            double px=east+middle.x, pz=Math.IEEERemainder(north+middle.z,2*Math.PI*OceanWorld.Radius);
            if(!GroundLedger.TryField(px,pz,out _)) return false;
            const int side=GroundLedger.Chunk;
            m.plot=GroundLedger.At(OceanWorld.World,GroundLedger.Current,(int)Math.Floor(px/side),(int)Math.Floor(pz/side));
            m.plot.readers++;
            m.answer=new NativeArray<float>(m.size.x*m.size.y*m.size.z,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            var origin=m.origin;
            origin.z+=pz-(north+middle.z);
            m.handle=new Depths { field=m.plot.field, origin=origin, size=m.size, gap=m.answer,
                right=m.pose*Vector3.right*m.step, up=m.pose*Vector3.up*m.step, ahead=m.pose*Vector3.forward*m.step }.Schedule();
            m.stage=2;
            return true;
        }

        static void Answered(Mouth m)
        {
            m.handle.Complete();
            m.plot.readers--;
            m.plot=null;
            m.gap=m.answer.ToArray();
            m.answer.Dispose();
        }

        static void Form(Mouth m)
        {
            m.stage=3;
            // The task may ask no Unity object, so it gets all it needs as numbers.
            m.work=Task.Run(()=>Build(m));
        }

        void Publish(Mouth m,Shape shape)
        {
            m.sources=shape.sources;
            if(shape.indices.Count==0) { if(m.root) m.root.SetActive(false); return; }
            if(!m.root)
            {
                m.root=new GameObject("Earth in the doors");
                m.root.SetActive(false);
                m.root.AddComponent<MeshFilter>();
                var draw=m.root.AddComponent<MeshRenderer>();
                draw.sharedMaterial=wall;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                var body=new GameObject(Solid) { layer=Sightlines.Landscape };
                body.transform.SetParent(m.root.transform,false);
                m.solid=body.AddComponent<MeshCollider>();
                m.solid.cookingOptions=Cooking;
            }
            var mesh=m.next ? m.next : m.next=new Mesh { name="Earth in the doors", indexFormat=IndexFormat.UInt32 };
            mesh.Clear();
            mesh.SetVertices(shape.points);
            mesh.SetNormals(shape.normals);
            mesh.SetUVs(0,shape.depths);
            mesh.SetTriangles(shape.indices,0);
            m.handle=new Bake { mesh=mesh.GetEntityId() }.Schedule();
            m.stage=4;
        }

        static float Level(Mouth m,double x,double z)
        {
            float u=(float)((x-m.west)/Patch), v=(float)((z-m.south)/Patch);
            int deep=m.level.Length/m.wide, i=Mathf.Clamp((int)u,0,m.wide-2), j=Mathf.Clamp((int)v,0,deep-2);
            u=Mathf.Clamp01(u-i);
            v=Mathf.Clamp01(v-j);
            int k=j*m.wide+i;
            return Mathf.Lerp(Mathf.Lerp(m.level[k],m.level[k+1],u),Mathf.Lerp(m.level[k+m.wide],m.level[k+m.wide+1],u),v);
        }

        // Metres outside of a box, negative within.
        static float Beyond(in Bounds box,Vector3 p)
        {
            var d=p-box.center;
            d=new Vector3(Mathf.Abs(d.x),Mathf.Abs(d.y),Mathf.Abs(d.z))-box.extents;
            return Vector3.Max(d,Vector3.zero).magnitude+Mathf.Min(0,Mathf.Max(d.x,Mathf.Max(d.y,d.z)));
        }

        // Surface nets over the lattice: one corner in every cell that the surface crosses.
        static Shape Build(Mouth m)
        {
            var shape=new Shape();
            int nx=m.size.x, ny=m.size.y, nz=m.size.z, count=nx*ny*nz;
            var field=new float[count];
            var deep=new float[count];
            var low=m.region.min;
            Vector3 right=m.pose*Vector3.right*m.step, up=m.pose*Vector3.up*m.step, ahead=m.pose*Vector3.forward*m.step;
            for(int k=0,n=0;k<nz;k++) for(int j=0;j<ny;j++) for(int i=0;i<nx;i++,n++)
            {
                var way=right*i+up*j+ahead*k;
                deep[n]=m.gap!=null ? -m.gap[n] : Level(m,m.origin.x+way.x,m.origin.z+way.z)-(float)(m.origin.y+way.y);
            }
            // A recess fills through its outer end, so no more lies in it than stands
            // before that. Whoever digs there has the whole way open.
            if(m.way!=Vector3.zero)
            {
                bool x=m.way.x!=0, far=m.way.x+m.way.z>0;
                float edge=(m.rim*(far ? 1 : -1)-(x ? low.x : low.z))/m.step;
                int wide=x ? nx : nz, end=Mathf.Clamp(far ? Mathf.CeilToInt(edge) : Mathf.FloorToInt(edge),0,wide-1), next=far ? -1 : 1;
                for(int j=0;j<ny;j++) for(int s=0;s<(x ? nz : nx);s++)
                {
                    int N(int along) => x ? (s*ny+j)*nx+along : (along*ny+j)*nx+s;
                    float most=deep[N(end)];
                    for(int a=end+next;a>=0 && a<wide;a+=next) deep[N(a)]=Mathf.Min(deep[N(a)],most);
                }
            }
            bool any=false;
            for(int k=0,n=0;k<nz;k++) for(int j=0;j<ny;j++) for(int i=0;i<nx;i++,n++)
            {
                var p=low+new Vector3(i,j,k)*m.step;
                float under=deep[n];
                if(under>shape.cover && m.way!=Vector3.zero && m.frame.SqrDistance(p)<.2f*.2f) shape.cover=under;
                // Behind a door or a wall lies another room, and no earth is in any of them.
                float clear=Beyond(m.hollow,p);
                if(clear>-.1f && m.rooms!=null) clear=Mathf.Min(clear,(p-m.rooms.Inside(p)).magnitude-.1f);
                if(clear<.3f) clear+=.030f*noise.snoise((float3)p*1.7f)+.016f*noise.snoise((float3)p*4.9f)+.007f*noise.snoise((float3)p*11);
                float solid=Mathf.Min(.85f*under-Seam,clear);
                field[n]=solid;
                any|=solid>0;
            }
            if(!any) return shape;
            // Only emit from covered parts of the opening, including after digging.
            if(shape.cover>.12f)
            {
                shape.sources=new();
                var side=Vector3.Cross(m.way,Vector3.up);
                var half=m.frame.extents;
                float width=Mathf.Abs(Vector3.Dot(half,side));
                for(int i=-4;i<=4;i++) for(int j=-6;j<=6;j++)
                {
                    var p=m.frame.center+side*(i*.21f*width)+Vector3.up*(j*.145f*half.y);
                    var cell=(int3)math.round((float3)((p+m.way*(Mathf.Abs(Vector3.Dot(half,m.way))+Clear)-low)/m.step));
                    if(deep[(cell.z*ny+cell.y)*nx+cell.x]>.05f) shape.sources.Add(p);
                }
            }
            var corner=new int[count];
            float At(int i,int j,int k) => field[(k*ny+j)*nx+i];
            for(int k=0;k<nz-1;k++) for(int j=0;j<ny-1;j++) for(int i=0;i<nx-1;i++)
            {
                int n=(k*ny+j)*nx+i;
                corner[n]=-1;
                int inside=0;
                for(int c=0;c<8;c++) if(At(i+(c&1),j+(c>>1&1),k+(c>>2))>0) inside++;
                if(inside is 0 or 8) continue;
                var sum=Vector3.zero;
                int cuts=0;
                for(int c=0;c<8;c++)
                for(int axis=1;axis<8;axis<<=1)
                {
                    if((c&axis)!=0) continue;
                    int d=c|axis;
                    var a=new Vector3(c&1,c>>1&1,c>>2);
                    var b=new Vector3(d&1,d>>1&1,d>>2);
                    float fa=At(i+(c&1),j+(c>>1&1),k+(c>>2)), fb=At(i+(d&1),j+(d>>1&1),k+(d>>2));
                    if(fa>0==fb>0) continue;
                    sum+=Vector3.Lerp(a,b,fa/(fa-fb));
                    cuts++;
                }
                sum/=cuts;
                var slope=new Vector3(
                    At(i+1,j,k)+At(i+1,j+1,k)+At(i+1,j,k+1)+At(i+1,j+1,k+1)-At(i,j,k)-At(i,j+1,k)-At(i,j,k+1)-At(i,j+1,k+1),
                    At(i,j+1,k)+At(i+1,j+1,k)+At(i,j+1,k+1)+At(i+1,j+1,k+1)-At(i,j,k)-At(i+1,j,k)-At(i,j,k+1)-At(i+1,j,k+1),
                    At(i,j,k+1)+At(i+1,j,k+1)+At(i,j+1,k+1)+At(i+1,j+1,k+1)-At(i,j,k)-At(i+1,j,k)-At(i,j+1,k)-At(i+1,j+1,k));
                corner[n]=shape.points.Count;
                shape.points.Add(low+(new Vector3(i,j,k)+sum)*m.step);
                shape.normals.Add((-slope).normalized);
                shape.depths.Add(new Vector2(deep[n],0));
            }
            void Face(int a,int b,int c,int d,bool turned)
            {
                if(a<0 || b<0 || c<0 || d<0) return;
                var list=shape.indices;
                if(turned) (b,d)=(d,b);
                list.Add(a); list.Add(b); list.Add(c);
                list.Add(a); list.Add(c); list.Add(d);
            }
            int C(int i,int j,int k) => corner[(k*ny+j)*nx+i];
            for(int k=0;k<nz-1;k++) for(int j=0;j<ny-1;j++) for(int i=0;i<nx-1;i++)
            {
                bool here=At(i,j,k)>0;
                if(j>0 && k>0 && here!=At(i+1,j,k)>0) Face(C(i,j-1,k-1),C(i,j,k-1),C(i,j,k),C(i,j-1,k),!here);
                if(i>0 && k>0 && here!=At(i,j+1,k)>0) Face(C(i-1,j,k-1),C(i-1,j,k),C(i,j,k),C(i,j,k-1),!here);
                if(i>0 && j>0 && here!=At(i,j,k+1)>0) Face(C(i-1,j-1,k),C(i,j-1,k),C(i,j,k),C(i-1,j,k),!here);
            }
            return shape;
        }

        // ------------------------------------------------- what comes in over the sill

        static bool Ajar(Expedition game,Mouth m)
        {
            // The burst spans the whole frame. Wait for the leaf to clear it,
            // then leave the loose earth in place until the door nearly shuts.
            float aperture=m.way.z!=0 ? game.ObservedRamp?.Aperture ?? 0 : game.HatchAperture;
            return m.fallen ? aperture>.12f : aperture>=1;
        }

        void Spill(Expedition game,Mouth m,float dt,bool holds)
        {
            if(m.way==Vector3.zero) return;
            var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
            bool moved=Vector3.Dot(m.down,down)<.9994f || (game.Local.Position-m.position).sqrMagnitude>.09f;
            if(moved)
            {
                m.down=down;
                m.position=game.Local.Position;
                m.sources=null;
                m.settle=Time.time+.25f;
                until=Mathf.Max(until,Time.time+1);
            }
            if(!holds || !Ajar(game,m) || moved)
            {
                if(m.fallen)
                {
                    m.fallen=false;
                    m.spilled=0;
                    if(m.heap) m.heap.SetActive(false);
                    for(int i=count-1;i>=0;i--)
                        if(clods[i].mouth==m) clods[i]=clods[--count];
                }
                return;
            }
            if(!m.fallen)
            {
                if(Time.time<m.settle || m.sources==null || m.sources.Count==0 || !m.root || !m.root.activeSelf) return;
                m.fallen=true;
                m.down=down;
                m.position=game.Local.Position;
                float facing=-Vector3.Dot(m.way,down);
                var side=Vector3.Cross(m.way,Vector3.up);
                bool wide=Mathf.Abs(Vector3.Dot(m.frame.extents,side))>1;
                var random=new Unity.Mathematics.Random(wide ? 493u : 257u);
                Vector3 Source() => m.sources[random.NextInt(m.sources.Count)]-m.way*.18f;
                Dust(Source,down,m.way);
                if(facing<-.55f) return;
                game.sounds.Scrape(.8f);
                int some=Mathf.RoundToInt((wide ? 26 : 13)*(1+.65f*facing));
                for(int i=0;i<some && count<Most;i++)
                {
                    float u=random.NextFloat();
                    clods[count++]=new Clod { mouth=m, p=Source(), v=-m.way*random.NextFloat(.45f,1.35f)+side*random.NextFloat(-.25f,.25f),
                        q=random.NextQuaternionRotation(), spin=(Vector3)random.NextFloat3Direction()*6, size=.035f+.15f*u*u*u };
                }
                float high=(wide ? .34f : .24f)*(1+.52f*facing);
                if(!Bank(m,high)) return;
                m.heap.SetActive(true);
            }
            if(!m.heap || !m.heap.activeSelf || m.spilled>=1) return;
            m.spilled=Mathf.MoveTowards(m.spilled,1,dt/.9f);
            m.heap.transform.localScale=Vector3.one*(1-(1-m.spilled)*(1-m.spilled));
        }

        // The pilot and a visitor have different bodies and may carry different
        // things. Only the fixed pressure structure decides where their bank lies.
        bool Support(Vector3 from,Vector3 down,out RaycastHit floor)
        {
            float far=ship.Reach*2;
            int n=DrawnFaces.Obstacles(new Ray(from,down),far,Physics.DefaultRaycastLayers,ref hits);
            floor=default;
            for(int i=0;i<n;i++)
            {
                var hit=hits[i];
                if(hit.distance>=far || !hit.collider.transform.IsChildOf(structure)) continue;
                floor=hit;
                far=hit.distance;
            }
            return floor.collider;
        }

        bool Bank(Mouth m,float high)
        {
            const float repose=.67f; // tan(34 degrees), loose dry soil
            var down=m.down;
            var from=m.frame.center-m.way*(Mathf.Abs(Vector3.Dot(m.frame.extents,m.way))+.46f);
            if(!structure || !Support(from,down,out var floor)) return false;
            // On a steep face follow the grain downhill to the next wall or
            // ledge. Stop at an inside corner where both faces hold the soil.
            for(int step=0;step<48;step++)
            {
                var slide=Vector3.ProjectOnPlane(down,floor.normal);
                if(slide.magnitude<=-repose*Vector3.Dot(down,floor.normal)) break;
                var next=floor.point+floor.normal*.04f;
                if(Support(next,slide.normalized,out var wallHit) && wallHit.distance<.14f) break;
                if(!Support(next+slide.normalized*.14f,down,out var lower)) return false;
                if(Vector3.Dot(lower.point-floor.point,down)<.01f) break;
                floor=lower;
            }

            // A cone measured in the horizontal plane. Continue its flanks
            // through the lining so the low edge meets a sloping deck too.
            const int rings=14, sides=36;
            var up=-down;
            var x=Vector3.Cross(up,Mathf.Abs(up.y)<.9f ? Vector3.up : Vector3.forward).normalized;
            var z=Vector3.Cross(up,x);
            var bank=new Shape();
            bank.points.Add(up*high);
            bank.depths.Add(Vector2.right);
            for(int j=1;j<=rings;j++) for(int i=0;i<sides;i++)
            {
                float angle=i*(2*Mathf.PI/sides);
                var radial=x*Mathf.Cos(angle)+z*Mathf.Sin(angle);
                float gradient=Vector3.Dot(radial,floor.normal)/Mathf.Max(.3f,Vector3.Dot(up,floor.normal));
                // The roof lining can step down between adjacent panels.
                float radius=(high+.21f)/Mathf.Max(.29f,repose-gradient)*j/rings;
                var offset=radial*radius;
                float grit=.022f*noise.snoise((float3)offset*7)+.009f*noise.snoise((float3)offset*22);
                bank.points.Add(offset+up*(high-repose*radius+grit));
                bank.depths.Add(Vector2.right);
                int a=1+(j-1)*sides+i,b=1+(j-1)*sides+(i+1)%sides;
                bank.indices.Add(j==1 ? 0 : a-sides); bank.indices.Add(a); bank.indices.Add(b);
                if(j==1) continue;
                bank.indices.Add(a-sides); bank.indices.Add(b); bank.indices.Add(b-sides);
            }
            if(!m.heap)
            {
                m.pile=new Mesh { name="Loose earth" };
                m.heap=new GameObject("Loose earth");
                m.heap.AddComponent<MeshFilter>().sharedMesh=m.pile;
                var draw=m.heap.AddComponent<MeshRenderer>();
                draw.sharedMaterial=wall;
                draw.shadowCastingMode=ShadowCastingMode.Off;
            }
            m.heap.transform.localPosition=floor.point;
            m.pile.SetVertices(bank.points);
            m.pile.SetUVs(0,bank.depths);
            m.pile.SetTriangles(bank.indices,0);
            m.pile.RecalculateNormals();
            return true;
        }

        void Dust(Func<Vector3> source,Vector3 down,Vector3 way)
        {
            if(!dust)
            {
                var go=new GameObject("Door dust") { layer=LayerMask.NameToLayer("TransparentFX") };
                dust=go.AddComponent<ParticleSystem>();
                dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var emission=dust.emission;
                emission.enabled=false;
                var main=dust.main;
                main.playOnAwake=false;
                main.startSpeed=0;
                var fade=dust.colorOverLifetime;
                fade.enabled=true;
                var gradient=new Gradient();
                gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                    new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(0,1)});
                fade.color=gradient;
                powder=new Material(Resources.Load<Shader>("JetDust"));
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial=powder;
            }
            var tint=wall.GetVector("_Tint")*2;
            tint.w=.85f;
            powder.SetVector("_Powder",tint);
            dust.Play();
            for(int i=0;i<12;i++)
                dust.Emit(new ParticleSystem.EmitParams { position=source(), velocity=down*(.15f+i*.025f)-way*.32f,
                    startSize=.32f+.025f*i,startLifetime=.55f+.035f*i,startColor=new Color(i/12f,.2f,0,.22f) },1);
        }

        // Pieces that broke off the wall fall to the deck and stay there.
        void Fall(Expedition game,float dt)
        {
            if(count==0) return;
            var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
            for(int i=0;i<count;i++)
            {
                ref var c=ref clods[i];
                if(!c.lies)
                {
                    c.v+=down*(Orbit.GravityAt(0)*dt);
                    float reach=.3f*c.size, pace=Vector3.Dot(c.v,down)*dt;
                    if(DrawnFaces.Contact(game,new Ray(c.p-down*.12f,down),.12f+reach+Mathf.Max(0,pace),out var hit) &&
                        hit.collider is not CharacterController)
                    {
                        c.p=hit.point-down*reach;
                        // One short roll, and it lies.
                        var along=Vector3.ProjectOnPlane(c.v,hit.normal);
                        c.v=along*.72f;
                        c.spin*=.6f;
                        c.lies=along.sqrMagnitude<.01f && Vector3.Dot(hit.normal,-down)>.83f;
                        c.p+=along*(.5f*dt);
                    }
                    else c.p+=c.v*dt;
                    c.q=Quaternion.Euler(c.spin*(57*dt))*c.q;
                    // Whatever finds no deck is out of the ship and of sight.
                    if((c.p-game.steps.HatchBounds.center).sqrMagnitude>60*60) { clods[i--]=clods[--count]; continue; }
                }
                places[i]=Matrix4x4.TRS(c.p,c.q.normalized,c.size*new Vector3(1.15f,.85f,1));
            }
            if(count==0 || !SystemInfo.supportsInstancing) return;
            Graphics.RenderMeshInstanced(new RenderParams(crumbs) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true,
                worldBounds=new Bounds(Vector3.zero,Vector3.one*80) },lump,0,places,count);
        }

        void Drop()
        {
            foreach(var m in mouths)
            {
                if(m.stage==2) Answered(m);
                if(m.stage==4) m.handle.Complete();
                if(m.root) Object.Destroy(m.root);
                if(m.heap) Object.Destroy(m.heap);
                if(m.shown) Object.Destroy(m.shown);
                if(m.next) Object.Destroy(m.next);
                if(m.pile) Object.Destroy(m.pile);
            }
            if(dust) dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            mouths.Clear();
            count=0;
            ship=null;
            gate=null;
        }

        public void Dispose()
        {
            if(listening) ImpactField.Changed-=Touched;
            Drop();
            if(!wall) return;
            Object.Destroy(wall);
            Object.Destroy(crumbs);
            Object.Destroy(lump);
            if(dust) Object.Destroy(dust.gameObject);
            if(powder) Object.Destroy(powder);
        }
    }
}
