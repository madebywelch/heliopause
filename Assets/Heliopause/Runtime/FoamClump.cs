using System;
using System.Collections.Generic;
using System.IO;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using static Unity.Mathematics.math;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // What a clump of foam closes, and what it leaves behind when it has dried.
    internal struct FoamSeal
    {
        internal bool Any;
        internal Vector3 Source;    // Where the blow landed that made the hole
        internal HullDamage.Opening Hole;
        internal Vector3 Inner, Into; // On the lining, and from there into the room
        internal Vector3 Along;     // Of the tear, as long as half of it
        internal float Wide;        // Half the width of the plate
        internal bool Front;        // On furniture. The weld is behind it, out of sight
    }

    // One lump of sealing foam. It is stored and sent as its blobs, and every
    // machine grows the same skin over them.
    internal sealed partial class FoamClump : IDisposable
    {
        internal const float Dry=600, Swell=2, Span=.34f;
        internal const int Most=56;
        // Peers count from zero. These two are the pilot's own ship and the ground.
        internal const int Mine=-1, Planet=-2;

        // Local insertion order survives removals during a crew replay.
        internal long Order;
        internal int Ship=Mine;
        internal FoamTint Tint;
        internal Vector3 At;        // Deck metres, or where Spot is now
        internal Place Spot;
        internal Quaternion Turn=Quaternion.identity;
        internal float Age;
        internal bool Cold;         // It froze in the vacuum
        internal bool Outer;        // It sits on the outside of the hull
        internal bool Stitched;     // The metal under it has been made whole
        internal FoamSeal Seal;
        internal readonly List<float4> Blobs=new();
        readonly List<float> born=new();
        // Smudges are cast finer than lumps.
        internal float Scale=1;
        internal bool Growing => Age<until;
        internal bool Foamy => Blobs.Count>0;
        float until, skinned=-1;
        bool stale=true;

        GameObject body;
        Mesh skin, plate;
        MeshRenderer coat, weld;
        FoamSkin job;
        JobHandle handle;
        bool busy;
        static MaterialPropertyBlock look;
        static readonly int AgeId=Shader.PropertyToID("_Age"), WetId=Shader.PropertyToID("_Wet"), ColdId=Shader.PropertyToID("_Cold"),
            MetalId=Shader.PropertyToID("_Metal"), RoomId=Shader.PropertyToID("_Room"), WobbleId=Shader.PropertyToID("_Wobble"), SeedId=Shader.PropertyToID("_Seed"),
            YieldId=Shader.PropertyToID("_Yield");
        internal float Seed => 7.31f*frac(At.x*3.17f+At.y*5.41f+At.z*1.93f);

        internal static float Hash(Vector3 p) => frac(sin(p.x*127.1f+p.y*311.7f+p.z*74.7f)*43758.547f);

        // Metres from the middle. Delay lets a drip creep down after the rest.
        internal void Add(Vector3 p,float r,float delay=0,float stand=.01f)
        {
            stands.Add(stand);
            on.Add(Unheld);
            Blobs.Add(new float4(p.x,p.y,p.z,r));
            born.Add(Age+delay);
            until=max(until,Age+delay+Swell+.1f);
            stale=true;
        }

        // More foam on the same spot makes the same blob thicker.
        internal bool Thicken(Vector3 p,float r)
        {
            for(int i=Blobs.Count-1;i>=0;i--)
            {
                var b=Blobs[i];
                if(distance(b.xyz,(float3)p)>.62f*b.w || b.w>.052f && Blobs.Count<Most) continue;
                b.w=min(.088f,pow(b.w*b.w*b.w+r*r*r,1/3f));
                Blobs[i]=b;
                born[i]=min(Age,max(born[i],Age-Swell*.8f));
                until=max(until,Age+Swell);
                stale=true;
                return true;
            }
            return false;
        }

        // Swells over its last size and sinks back, like dough.
        static float Rise(float t)
        {
            if(t<=0) return 0;
            t=saturate(t/Swell);
            float e=1-(1-t)*(1-t)*(1-t);
            return lerp(.42f,1,e)+.07f*sin(PI*t)*t;
        }

        internal float Radius(int i) => Blobs[i].w*Rise(Age-born[i]);

        internal void Rest() { for(int i=0;i<born.Count;i++) born[i]=-Swell; until=0; stale=true; }
        internal void Shed() { Blobs.Clear(); born.Clear(); stands.Clear(); on.Clear(); Dents.Clear(); if(coat) coat.enabled=false; if(shell) shell.enabled=false; }

        // Before the first look, and as long as something on it moves.
        internal void Skin(bool wait=false)
        {
            if(busy && (wait || handle.IsCompleted)) Take();
            if(busy || Blobs.Count==0 || !stale && !Growing && skinned>=until) return;
            // Under a boot it has to follow at once.
            if(!wait && !rush && Growing && Age-skinned<.05f && skinned>=0) return;
            if(cooking) { if(!baking.IsCompleted) return; baking.Complete(); cooking=false; uncooked=true; }
            stale=rush=false;
            skinned=Age;
            float3 low=1e9f, high=-1e9f;
            var live=new NativeList<float4>(Blobs.Count,Allocator.Persistent);
            var feet=new NativeList<float>(Blobs.Count,Allocator.Persistent);
            for(int i=0;i<Blobs.Count;i++)
            {
                var b=Blobs[i];
                b.w*=Rise(Age-born[i]);
                if(b.w<=.001f) continue;
                live.Add(b);
                feet.Add(stands[i]);
                low=min(low,b.xyz-b.w-.04f*Scale);
                high=max(high,b.xyz+b.w+.04f*Scale);
            }
            if(live.Length==0) { live.Dispose(); feet.Dispose(); stale=true; return; }
            float step=(Cold?.009f:.008f)*Scale;
            var size=(int3)ceil((high-low)/step)+1;
            var marks=new NativeArray<FoamDent>(Dents.Count,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            for(int i=0;i<marks.Length;i++) marks[i]=Dents[i];
            uncooked=true;
            job=new FoamSkin { blobs=live, dents=marks, stands=feet, up=Up, sunk=Scale<1 || Loose ? 9 : Outer ? .05f : .012f, film=Seal.Any && !Outer ? new float4((float3)Seal.Into,dot((float3)Seal.Into,(float3)(Seal.Inner-At))+.013f) : new float4(0,0,0,-9), low=low, step=step, size=min(size,96), seed=Seed, cold=Cold, scale=Scale,
                positions=new NativeList<float3>(4096,Allocator.Persistent), normals=new NativeList<float3>(4096,Allocator.Persistent),
                indices=new NativeList<int>(24576,Allocator.Persistent) };
            handle=job.Schedule();
            busy=true;
            if(wait) Take();
            else JobHandle.ScheduleBatchedJobs();
        }

        void Take()
        {
            handle.Complete();
            busy=false;
            Body();
            if(!skin)
            {
                skin=new Mesh { name="Foam", indexFormat=IndexFormat.UInt32 };
                skin.MarkDynamic();
                coat.GetComponent<MeshFilter>().sharedMesh=skin;
            }
            skin.Clear();
            skin.SetVertices(job.positions.AsArray());
            skin.SetNormals(job.normals.AsArray());
            skin.SetIndices(job.indices.AsArray(),MeshTopology.Triangles,0);
            skin.RecalculateBounds();
            Free();
        }

        void Free()
        {
            job.blobs.Dispose();
            job.dents.Dispose();
            job.stands.Dispose();
            job.positions.Dispose();
            job.normals.Dispose();
            job.indices.Dispose();
        }

        void Body()
        {
            if(body) return;
            body=new GameObject(Seal.Any?"Foam in a hole":"Foam") { hideFlags=HideFlags.DontSave };
            coat=Child("Skin");
        }

        MeshRenderer Child(string name)
        {
            var go=new GameObject(name) { hideFlags=HideFlags.DontSave };
            go.transform.SetParent(body.transform,false);
            go.AddComponent<MeshFilter>();
            var r=go.AddComponent<MeshRenderer>();
            r.sharedMaterial=FoamYard.Material;
            r.lightProbeUsage=LightProbeUsage.Off;
            return r;
        }

        internal void FollowLeaf(Transform leaf)
        {
            if(body && body.activeSelf) body.transform.SetPositionAndRotation(leaf.TransformPoint(At),leaf.rotation*Lean);
        }

        // Out of sight for as long as the deck under it is.
        internal void Show(bool seen,Vector3 at,Quaternion turn,bool room)
        {
            if(!seen)
            {
                if(body && body.activeSelf) body.SetActive(false);
                return;
            }
            Skin();
            bool bare=Seal.Any && Age>.5f*Dry && (Outer || !Seal.Front);
            if(bare && !weld)
            {
                Body();
                weld=Child("Weld");
                plate=FoamPlate.Build(Seal,Outer,At);
                weld.GetComponent<MeshFilter>().sharedMesh=plate;
            }
            if(!body) return;
            if(!body.activeSelf) body.SetActive(true);
            body.transform.SetPositionAndRotation(at,turn);
            look??=new MaterialPropertyBlock();
            look.SetFloat(RoomId,room?.75f:0); // As the walls of a hold
            look.SetFloat(SeedId,Seed);
            FoamYard.Colour(look,Tint);
            look.SetFloat(WobbleId,0);
            look.SetFloat(YieldId,Solid?0:1);
            look.SetFloat(ColdId,Cold?saturate((Age-.6f)*.6f):0);
            look.SetFloat(AgeId,saturate(Age/Dry));
            look.SetFloat(WetId,saturate(1-Age/45));
            look.SetFloat(MetalId,0);
            coat.enabled=Blobs.Count>0;
            if(coat.enabled) coat.SetPropertyBlock(look);
            if(!weld) return;
            look.SetFloat(MetalId,1);
            look.SetFloat(YieldId,0);
            look.SetFloat(AgeId,0);
            look.SetFloat(ColdId,0);
            weld.SetPropertyBlock(look);
        }

        // Somewhere on the skin, for a flake that comes off it.
        internal bool Crumb(System.Random random,out Vector3 at)
        {
            at=default;
            if(!skin || Blobs.Count==0 || !body) return false;
            var b=Blobs[random.Next(Blobs.Count)];
            var way=new Vector3((float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f).normalized;
            at=body.transform.TransformPoint((Vector3)b.xyz+way*(b.w*.9f));
            return true;
        }

        // The bare skin, for a lump that flies by itself.
        internal Mesh Detach()
        {
            Skin(true);
            var mesh=skin;
            skin=null;
            Dispose();
            return mesh;
        }

        public void Dispose()
        {
            if(busy) { handle.Complete(); busy=false; Free(); }
            Fell();
            if(skin) Object.Destroy(skin);
            if(plate) Object.Destroy(plate);
            if(body) Object.Destroy(body);
        }

        // ------------------------------------------------------------ records

        static void Put(BinaryWriter w,Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 Get(BinaryReader r) => new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static bool Sound(Vector3 v,float most) => v.sqrMagnitude<most*most;

        internal void Write(BinaryWriter w)
        {
            w.Write(Ship);
            w.Write((byte)((Cold?1:0)|(Seal.Any?2:0)|(Seal.Hole.Hatch?4:0)|(int)Seal.Hole.Pane<<3|(Outer?64:0)|(Seal.Front?128:0)));
            w.Write(Age);
            if(Ship==Planet)
            {
                w.Write((byte)Spot.World);
                w.Write(Spot.East); w.Write(Spot.North); w.Write(Spot.Level);
                w.Write(Turn.x); w.Write(Turn.y); w.Write(Turn.z); w.Write(Turn.w);
            }
            else Put(w,At);
            if(Seal.Any)
            {
                Put(w,Seal.Source); Put(w,Seal.Hole.Point); Put(w,Seal.Hole.Normal); Put(w,Seal.Along); Put(w,Seal.Inner); Put(w,Seal.Into);
                w.Write(Seal.Hole.Size); w.Write(Seal.Wide);
            }
            w.Write((byte)Blobs.Count);
            foreach(var b in Blobs)
            {
                for(int i=0;i<3;i++) w.Write((short)clamp(round(b[i]*10000),-32000,32000));
                w.Write((byte)clamp(round(b.w*2000),1,255));
            }
            // Where it was pressed, since build 0088. On a door it may have been turned.
            w.Write((byte)Dents.Count);
            foreach(var d in Dents) d.Write(w);
            for(int i=0;i<3;i++) w.Write((sbyte)round(Up[i]*127));
            for(int i=0;i<4;i++) w.Write((short)round(Lean[i]*32000));
            foreach(float s in stands) w.Write((byte)clamp(round(s*2000),0,255));
        }

        // Null when the bytes make no sense.
        internal static FoamClump Read(BinaryReader r,bool pressed=true)
        {
            var c=new FoamClump { Ship=r.ReadInt32() };
            byte flags=r.ReadByte();
            c.Cold=(flags&1)!=0;
            c.Outer=(flags&64)!=0;
            var pane=(HullDamage.Pane)(flags>>3&7);
            c.Age=r.ReadSingle();
            if(c.Ship<Planet || !(c.Age is >=0 and <1e9f) || pane>HullDamage.Pane.Observation) return null;
            if(c.Ship==Planet)
            {
                int world=r.ReadByte();
                double east=r.ReadDouble(), north=r.ReadDouble(), level=r.ReadDouble();
                if(!Place.Valid(world,east,north) || !(level is >=Place.Floor and <=100000)) return null;
                c.Spot=new Place(world,east,north,level);
                c.Turn=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                if(!(Quaternion.Dot(c.Turn,c.Turn) is >.9f and <1.1f)) return null;
                c.Turn.Normalize();
            }
            else if(!Sound(c.At=Get(r),100)) return null;
            if((flags&2)!=0)
            {
                Vector3 source=Get(r), point=Get(r), normal=Get(r), along=Get(r), inner=Get(r), into=Get(r);
                float size=r.ReadSingle(), wide=r.ReadSingle();
                if(!Sound(source,100) || !Sound(point,100) || !(normal.sqrMagnitude is >.9f and <1.1f) || !Sound(inner,100) || !(into.sqrMagnitude is >.9f and <1.1f) || !Sound(along,1) || !(size is >=0 and <=1) || !(wide is >0 and <1)) return null;
                c.Seal=new FoamSeal { Any=true, Source=source, Along=along, Wide=wide, Inner=inner, Into=into, Front=(flags&128)!=0,
                    Hole=HullDamage.Hole(point,normal,pane,(flags&4)!=0,size,source) };
            }
            int count=r.ReadByte();
            if(count>Most+8) return null;
            for(int i=0;i<count;i++) c.Add(new Vector3(r.ReadInt16(),r.ReadInt16(),r.ReadInt16())*.0001f,r.ReadByte()*.0005f);
            c.Rest();
            if(pressed)
            {
                int marks=r.ReadByte();
                if(marks>MostDents) return null;
                for(int i=0;i<marks;i++) { if(!FoamDent.Read(r,out var d)) return null; c.Dents.Add(d); }
                var up=new Vector3(r.ReadSByte(),r.ReadSByte(),r.ReadSByte());
                if(up.sqrMagnitude<10000) return null;
                c.Up=up.normalized;
                var lean=new Quaternion(r.ReadInt16(),r.ReadInt16(),r.ReadInt16(),r.ReadInt16());
                if(Quaternion.Dot(lean,lean)<1e8f) return null;
                c.Lean=lean.normalized;
                for(int i=0;i<count;i++) c.stands[i]=r.ReadByte()*.0005f;
            }
            if(c.Age>=Dry) c.Shed();
            return c;
        }
    }

    // The skin over all blobs of a clump. They run into one another, and the
    // surface is lumpy and blistered before the shader adds the froth.
    [BurstCompile(FloatPrecision.Standard,FloatMode.Fast)]
    struct FoamSkin : IJob
    {
        [ReadOnly] internal NativeList<float4> blobs;
        [ReadOnly] internal NativeArray<FoamDent> dents;
        [ReadOnly] internal NativeList<float> stands;
        internal float3 up;
        internal float sunk; // How far it may reach below its surface
        internal float4 film; // Under this plane it stays, whatever presses on it
        internal float3 low;
        internal int3 size;
        internal float step, seed, scale;
        internal bool cold;
        internal NativeList<float3> positions, normals;
        internal NativeList<int> indices;

        public void Execute()
        {
            int n=size.x*size.y*size.z, sx=size.x, sxy=size.x*size.y;
            var field=new NativeArray<float>(n,Allocator.Temp);
            float k=92/scale, reach=.045f*scale;
            for(int b=0;b<blobs.Length;b++)
            {
                var blob=blobs[b];
                var from=max(0,(int3)floor((blob.xyz-blob.w-reach-low)/step));
                var to=min(size-1,(int3)ceil((blob.xyz+blob.w+reach-low)/step));
                // No two are round in the same way.
                float3 squash=1+.17f*sin(blob.yzx*173+seed+b);
                for(int z=from.z;z<=to.z;z++)
                for(int y=from.y;y<=to.y;y++)
                for(int x=from.x;x<=to.x;x++)
                {
                    var p=low+float3(x,y,z)*step-blob.xyz;
                    float d=length(p*squash)-blob.w;
                    field[x+y*sx+z*sxy]+=exp(-k*d);
                }
            }
            // What stood in it, and how near the rim of that is.
            var gone=new NativeArray<float>(dents.Length>0?n:0,Allocator.Temp);
            // What clings to the surface below: a thin coat under every lump.
            var coat=new NativeArray<float>(gone.Length,Allocator.Temp);
            // Height over that surface. Behind a thin door nothing of it may show.
            var deep=new NativeArray<float>(n,Allocator.Temp);
            for(int i=0;i<n;i++) deep[i]=-9;
            // Along the sole that was here last, for its tread.
            var tread=new NativeArray<float>(gone.Length,Allocator.Temp);
            for(int i=0;i<gone.Length;i++) { gone[i]=coat[i]=1; tread[i]=-9; }
            for(int b=0;b<blobs.Length;b++)
            {
                var blob=blobs[b];
                float3 foot=blob.xyz-up*stands[b];
                float wide=1.12f*blob.w, around=1.7f*blob.w+.03f*scale;
                var from=max(0,(int3)floor((foot-around-low)/step));
                var to=min(size-1,(int3)ceil((foot+around-low)/step));
                for(int z=from.z;z<=to.z;z++)
                for(int y=from.y;y<=to.y;y++)
                for(int x=from.x;x<=to.x;x++)
                {
                    int i=x+y*sx+z*sxy;
                    var q=low+float3(x,y,z)*step-foot;
                    float h=dot(q,up), out_=length(q-up*h);
                    if(out_<around) deep[i]=max(deep[i],h);
                    if(gone.Length==0) continue;
                    // Thinner towards its edge.
                    coat[i]=min(coat[i],max(h+.010f*smoothstep(.5f*wide,wide,out_),out_-wide));
                }
            }
            foreach(var dent in dents)
            {
                var back=conjugate((quaternion)dent.Turn);
                float3 mid=dent.At, half=dent.Half, core=half-dent.Round;
                var axes=new float3x3((quaternion)dent.Turn);
                var box=abs(axes.c0)*half.x+abs(axes.c1)*half.y+abs(axes.c2)*half.z+.05f;
                var from=max(0,(int3)floor((mid-box-low)/step));
                var to=min(size-1,(int3)ceil((mid+box-low)/step));
                for(int z=from.z;z<=to.z;z++)
                for(int y=from.y;y<=to.y;y++)
                for(int x=from.x;x<=to.x;x++)
                {
                    int i=x+y*sx+z*sxy;
                    var b=abs(rotate(back,low+float3(x,y,z)*step-mid))-core;
                    float free=length(max(b,0))+min(cmax(b),0)-dent.Round;
                    if(dent.Sole && free<.004f) tread[i]=rotate(back,low+float3(x,y,z)*step-mid).z;
                    gone[i]=min(gone[i],free);
                }
            }
            for(int z=0;z<size.z;z++)
            for(int y=0;y<size.y;y++)
            for(int x=0;x<size.x;x++)
            {
                int i=x+y*sx+z*sxy;
                float d=field[i]>1e-9f ? -log(field[i])/k : .2f;
                float free=gone.Length>0 ? gone[i] : 1;
                // It has to go somewhere, and swells up round the rim.
                if(free<.05f && d<.05f) d-=.017f*exp(-free*free*1900)*smoothstep(.045f,-.01f,d);
                if(abs(d)<.03f*scale)
                {
                    var p=(low+float3(x,y,z)*step)/scale+seed;
                    d-=scale*(.0085f*noise.snoise(p*17)+.0036f*noise.snoise(p*39));
                    var cell=noise.cellular(p*24);
                    d-=scale*(cold?.012f:.011f)*smoothstep(.62f,.1f,cell.x);
                }
                if(free<.05f)
                {
                    var p=low+float3(x,y,z)*step;
                    float ribs=tread[i]>-1 ? .0035f+.0075f*smoothstep(-.35f,.35f,sin(tread[i]*165)) : .008f+.004f*noise.snoise(p*26);
                    float cut=-max(free,max(film.w-dot(film.xyz,p),ribs-coat[i]));
                    // Pressed foam has soft edges and not those of a knife.
                    float near=max(0,.018f-abs(d-cut))/.018f;
                    d=max(d,cut)+near*near*.0045f;
                }
                if(deep[i]>-8) d=max(d,-deep[i]-sunk);
                field[i]=d;
            }
            var at=new NativeArray<int>(n,Allocator.Temp);
            var corner=new NativeArray<float>(8,Allocator.Temp);
            for(int z=0;z<size.z-1;z++)
            for(int y=0;y<size.y-1;y++)
            for(int x=0;x<size.x-1;x++)
            {
                int i=x+y*sx+z*sxy, inside=0;
                for(int c=0;c<8;c++)
                {
                    float v=corner[c]=field[i+(c&1)+(c>>1&1)*sx+(c>>2)*sxy];
                    if(v<0) inside++;
                }
                at[i]=-1;
                if(inside==0 || inside==8) continue;
                float3 sum=0;
                int crossed=0;
                for(int a=0;a<8;a++)
                for(int axis=0;axis<3;axis++)
                {
                    int e=a|1<<axis;
                    if(e==a || corner[a]<0==corner[e]<0) continue;
                    float t=corner[a]/(corner[a]-corner[e]);
                    var q=float3(a&1,a>>1&1,a>>2);
                    q[axis]+=t;
                    sum+=q;
                    crossed++;
                }
                var f=sum/crossed;
                var g=float3(
                    lerp(lerp(corner[1]-corner[0],corner[3]-corner[2],f.y),lerp(corner[5]-corner[4],corner[7]-corner[6],f.y),f.z),
                    lerp(lerp(corner[2]-corner[0],corner[3]-corner[1],f.x),lerp(corner[6]-corner[4],corner[7]-corner[5],f.x),f.z),
                    lerp(lerp(corner[4]-corner[0],corner[5]-corner[1],f.x),lerp(corner[6]-corner[2],corner[7]-corner[3],f.x),f.y));
                at[i]=positions.Length;
                positions.Add(low+(float3(x,y,z)+f)*step);
                normals.Add(normalizesafe(g,float3(0,1,0)));
            }
            for(int z=1;z<size.z-1;z++)
            for(int y=1;y<size.y-1;y++)
            for(int x=1;x<size.x-1;x++)
            {
                int i=x+y*sx+z*sxy;
                bool here=field[i]<0;
                if(here!=field[i+1]<0) Quad(at[i-sx-sxy],at[i-sxy],at[i],at[i-sx],here);
                if(here!=field[i+sx]<0) Quad(at[i-1-sxy],at[i-1],at[i],at[i-sxy],here);
                if(here!=field[i+sxy]<0) Quad(at[i-1-sx],at[i-sx],at[i],at[i-1],here);
            }
        }

        void Quad(int a,int b,int c,int d,bool way)
        {
            if(a<0 || b<0 || c<0 || d<0) return;
            if(!way) (b,d)=(d,b);
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }
    }

    // A flush plate with a weld round it, in the frame of its clump.
    static class FoamPlate
    {
        internal static Mesh Build(in FoamSeal seal,bool outside,Vector3 origin)
        {
            bool glass=seal.Hole.Pane!=HullDamage.Pane.None;
            var (middle,normal)=outside ? (seal.Hole.Point,glass ? -seal.Into : -seal.Hole.Normal) : (seal.Inner,seal.Into);
            var up=Vector3.ProjectOnPlane(seal.Along,normal);
            up=up.sqrMagnitude>1e-6f ? up.normalized : Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
            var right=Vector3.Cross(up,normal);
            float tall=max(seal.Along.magnitude,seal.Wide), wide=seal.Wide, round=min(.035f,.55f*wide);
            List<Vector3> v=new(), n=new();
            List<Vector2> uv=new();
            List<int> index=new();
            const int steps=6;
            int ring=4*(steps+1);
            // Outline of a rounded plate, and which way is out.
            (Vector3 p,Vector3 o) Rim(int i)
            {
                int c=i/(steps+1)%4;
                float t=(c+i%(steps+1)/(float)steps)*PI*.5f;
                var o=right*cos(t)+up*sin(t);
                var q=right*((c is 0 or 3?1:-1)*(wide-round))+up*((c<2?1:-1)*(tall-round));
                return (q+o*round,o);
            }
            void Ring(float grow,float lift,float mark,Func<Vector3,Vector3> face)
            {
                for(int i=0;i<ring;i++)
                {
                    var (p,o)=Rim(i);
                    v.Add(middle-origin+p+o*grow+normal*lift);
                    n.Add(face(o));
                    uv.Add(new Vector2(mark,0));
                }
            }
            // Down behind the seam, where the wall falls back.
            void Join(int a,int b)
            {
                for(int i=0;i<ring;i++)
                {
                    int j=(i+1)%ring;
                    index.Add(a+i); index.Add(b+i); index.Add(b+j);
                    index.Add(a+i); index.Add(b+j); index.Add(a+j);
                }
            }
            // The middle, out to where the heat has stained it.
            v.Add(middle-origin+normal*.004f); n.Add(normal); uv.Add(Vector2.zero);
            Ring(-.030f*min(1,wide/.06f),.004f,0,_=>normal);
            Ring(-.004f,.004f,.9f,_=>normal);
            for(int i=0;i<ring;i++) { index.Add(0); index.Add(1+i); index.Add(1+(i+1)%ring); }
            Join(1,1+ring);
            int skirt=v.Count;
            Ring(.003f,.002f,.9f,o=>o);
            Ring(.003f,glass?-.002f:-.05f,.9f,o=>o);
            Join(skirt+ring,skirt);
            Join(skirt,skirt+ring);
            // The seam itself: one small half moon after the other.
            float length=0;
            var path=new List<(Vector3 p,Vector3 o,float s)>();
            for(int i=0;i<=ring;i++)
            {
                var (p,o)=Rim(i%ring);
                if(i>0) length+=(p-path[^1].p).magnitude;
                path.Add((p,o,length));
            }
            const float moon=.0052f;
            int count=max(24,(int)(length/moon)), slices=3, around=7;
            int first=v.Count;
            for(int m=0;m<=count*slices;m++)
            {
                float s=min(length,m*length/(count*slices)), phase=frac(m/(float)slices+.001f);
                int k=1;
                while(k<path.Count-1 && path[k].s<s) k++;
                float t=path[k].s>path[k-1].s ? (s-path[k-1].s)/(path[k].s-path[k-1].s) : 0;
                var p=Vector3.Lerp(path[k-1].p,path[k].p,t);
                var o=Vector3.Lerp(path[k-1].o,path[k].o,t).normalized;
                float shake=.0010f*sin(m*1.7f), r=.0068f+.0012f*(1-phase)+.0006f*sin(m*.63f);
                for(int a=0;a<around;a++)
                {
                    float w=PI*a/(around-1);
                    var d=o*cos(w)+normal*(.55f*sin(w));
                    v.Add(middle-origin+p+o*shake+d*r+normal*.001f);
                    n.Add((o*cos(w)+normal*sin(w)).normalized);
                    uv.Add(new Vector2(1,phase));
                }
            }
            for(int m=0;m<count*slices;m++)
            for(int a=0;a<around-1;a++)
            {
                int i=first+m*around+a;
                index.Add(i); index.Add(i+1); index.Add(i+around+1);
                index.Add(i); index.Add(i+around+1); index.Add(i+around);
            }
            var mesh=new Mesh { name="Welded plate", indexFormat=IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(index,0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
