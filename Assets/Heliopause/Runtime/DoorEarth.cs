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
            internal Shape bank;        // The loose earth on the sill, made once
            internal Vector3 foot;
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
            internal float spilled, cover;
            internal bool fallen, banked;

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

        struct Clod { internal Vector3 p, v, spin; internal Quaternion q; internal float size; internal bool lies; }

        const int Most=48;
        readonly List<Mouth> mouths=new();
        readonly Clod[] clods=new Clod[Most];
        readonly Matrix4x4[] places=new Matrix4x4[Most];
        int count;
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
                Spill(game,mouth,dt);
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
            m.cover=shape.cover;
            if(shape.bank!=null) { m.banked=true; Heap(m,shape.bank); }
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
            if(shape.cover>.12f && !m.banked) shape.bank=Bank(m);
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

        static bool Ajar(Expedition game,Mouth m) => m.way.z!=0 ? game.ObservedRamp?.Aperture>.12f : game.HatchAperture>.12f;

        void Spill(Expedition game,Mouth m,float dt)
        {
            if(m.way==Vector3.zero) return;
            bool open=Ajar(game,m);
            if(!open)
            {
                // The leaf pushes it out again as it shuts.
                if(m.spilled>0) { m.spilled=0; if(m.heap) m.heap.SetActive(false); }
                if(m.fallen) { m.fallen=false; Sweep(m); }
                return;
            }
            if(m.cover<=.12f || !m.root || !m.root.activeSelf) return;
            if(!m.fallen)
            {
                m.fallen=true;
                game.sounds.Scrape(.8f);
                var side=new Vector3(Mathf.Abs(m.way.z),0,Mathf.Abs(m.way.x));
                float half=Vector3.Dot(m.frame.extents,side), top=Mathf.Min(m.cover,m.frame.size.y*.9f);
                int some=half>1 ? 26 : 13;
                for(int i=0;i<some && count<Most;i++)
                {
                    float U() => UnityEngine.Random.value;
                    var p=m.frame.center+side*((2*U()-1)*half*.86f)-m.way*.05f;
                    p.y=m.frame.min.y+.15f+U()*Mathf.Max(.1f,top-.15f);
                    float u=U();
                    clods[count++]=new Clod { p=p, v=-m.way*(.25f+1.1f*U())+side*(.5f*(U()-.5f)), q=UnityEngine.Random.rotationUniform,
                        spin=6*UnityEngine.Random.insideUnitSphere, size=.035f+.15f*u*u*u };
                }
            }
            if(m.spilled>=1) return;
            if(m.spilled==0) m.heap.SetActive(true);
            m.spilled=Mathf.MoveTowards(m.spilled,1,dt/.9f);
            float s=1-(1-m.spilled)*(1-m.spilled);
            m.heap.transform.localScale=new Vector3(m.way.x!=0 ? s : 1,s,m.way.z!=0 ? s : 1);
        }

        // Clods inside this door go with the heap.
        void Sweep(Mouth m)
        {
            for(int i=count-1;i>=0;i--)
                if(new Vector3(clods[i].p.x-m.frame.center.x,0,clods[i].p.z-m.frame.center.z).sqrMagnitude<9) clods[i]=clods[--count];
        }

        // A small bank of loose earth from the wall in over the sill.
        static Shape Bank(Mouth m)
        {
            const int along=26, across=17, back=5;
            var side=new Vector3(Mathf.Abs(m.way.z),0,Mathf.Abs(m.way.x));
            float half=Vector3.Dot(m.frame.extents,side), high=half>1 ? .34f : .22f, run=half>1 ? .95f : .58f;
            float deep=Vector3.Dot(m.frame.extents,new Vector3(Mathf.Abs(m.way.x),0,Mathf.Abs(m.way.z)));
            var bank=new Shape();
            var (points,normals,depths,indices)=(bank.points,bank.normals,bank.depths,bank.indices);
            float Top(float u,float v)
            {
                var p=new float3(u*3.1f,v*2.7f,half);
                float edge=1-.55f*v*v+.22f*noise.snoise(p);
                // Steeper on the side of the door, where the wall may have been dug away.
                float off=u<0 ? -2.6f*u : u/Mathf.Max(.2f,edge);
                return high*Mathf.Pow(Mathf.Clamp01(1-off*off),1.6f)*(.85f+.22f*noise.snoise(p*1.9f+7)+.07f*noise.snoise(p*6))-.012f;
            }
            for(int j=0;j<=across;j++) for(int i=0;i<=along;i++)
            {
                float u=(j-back)/(float)(across-back), v=2*i/(float)along-1;
                points.Add(side*(v*half*.99f)-m.way*(u*run)+Vector3.up*Top(u,v));
                var slope=(-m.way*((Top(u+.02f,v)-Top(u-.02f,v))/(.04f*run))+side*((Top(u,v+.02f)-Top(u,v-.02f))/(.04f*half)));
                normals.Add((Vector3.up-slope).normalized);
                depths.Add(new Vector2(1,0));
                if(i==along || j==across) continue;
                int a=j*(along+1)+i, b=a+1, c=a+along+1, d=c+1;
                if(Vector3.Cross(side,-m.way).y<0) (b,c)=(c,b);
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(b); indices.Add(d); indices.Add(c);
            }
            // A ramp hinges below the deck that the earth comes to lie on.
            var foot=m.frame.center-m.way*(deep+.35f);
            float deck=m.rooms!=null && m.rooms.Floor(foot.x,foot.z,out float floor) ? Mathf.Max(floor,m.frame.min.y) : m.frame.min.y;
            bank.foot=new Vector3(m.frame.center.x,deck+.01f,m.frame.center.z)+m.way*(deep+Clear+.02f);
            return bank;
        }

        void Heap(Mouth m,Shape bank)
        {
            m.pile=new Mesh { name="Loose earth on the sill" };
            m.pile.SetVertices(bank.points);
            m.pile.SetNormals(bank.normals);
            m.pile.SetUVs(0,bank.depths);
            m.pile.SetTriangles(bank.indices,0);
            m.heap=new GameObject("Loose earth on the sill");
            m.heap.SetActive(false);
            m.heap.transform.localPosition=bank.foot;
            m.heap.AddComponent<MeshFilter>().sharedMesh=m.pile;
            var draw=m.heap.AddComponent<MeshRenderer>();
            draw.sharedMaterial=wall;
            draw.shadowCastingMode=ShadowCastingMode.Off;
        }

        // Pieces that broke off the wall fall to the deck and stay there.
        void Fall(Expedition game,float dt)
        {
            if(count==0) return;
            var down=game.steps.Overturned ? Quaternion.Inverse(game.Rotation)*Vector3.down : Vector3.down;
            for(int i=0;i<count;i++)
            {
                ref var c=ref clods[i];
                if(!c.lies)
                {
                    c.v+=down*(9.81f*dt);
                    float reach=.3f*c.size, pace=Vector3.Dot(c.v,down)*dt;
                    if(Physics.Raycast(c.p-down*.12f,down,out var hit,.12f+reach+Mathf.Max(0,pace),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                        hit.collider is not CharacterController)
                    {
                        c.p=hit.point-down*reach;
                        // One short roll, and it lies.
                        var along=c.v-down*Vector3.Dot(c.v,down);
                        c.v=along*.72f;
                        c.spin*=.6f;
                        c.lies=along.sqrMagnitude<.01f;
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
        }
    }
}
