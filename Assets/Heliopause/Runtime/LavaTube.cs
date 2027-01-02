using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using static Unity.Mathematics.math;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A drained flow of basalt: a mouth in the slope, a bend, a hall whose roof
    // has fallen in. It is part of the ground and stands in no save. The place
    // alone decides it, so host and guest never have to tell each other.
    struct LavaTube
    {
        internal struct Ring { internal float3 at; internal float half, tall; }
        internal struct Slab { internal float3 at, half; internal quaternion turn; }

        internal bool active;
        internal double x, z;           // Mouth, on the terrain lattice
        internal float floor, length;   // Height of the sill, metres walked to the far wall
        internal float3 hole;           // Middle of the fallen roof, at the height of the vault
        internal float shaft, heap;     // Its radius, and that of the rubble below
        internal float4 pool;           // Water centre from the sill, and extent including the bank
        internal float3 low, high;      // Of everything, from the sill
        internal FixedList512Bytes<Ring> rings;
        internal FixedList512Bytes<Slab> slabs;

        // The faces are rough by no more than this.
        internal const float Rough=.55f;

        internal readonly float3 Local(double east,float y,double north) => float3((float)(east-x),y-floor,(float)(north-z));

        // The passage as the lava left it, negative in its air, and the floor below.
        readonly float Vault(float3 p,out float bed)
        {
            float best=1e3f;
            // Follow the grade outside the lip. Only the sill changes, so
            // the arch and the benches still bound the hollow on both sides.
            float basin=0, bottom=0;
            if(pool.w>0)
            {
                float r=distance(p.xz,pool.xz)/pool.w;
                basin=1-smoothstep(.96f,1.28f,r);
                bottom=pool.y-.36f+.57f*smoothstep(.38f,.97f,r);
            }
            bed=0;
            for(int i=0;i+1<rings.Length;i++)
            {
                var a=rings[i];
                var b=rings[i+1];
                float2 way=b.at.xz-a.at.xz;
                float t=saturate(dot(p.xz-a.at.xz,way)/lengthsq(way)), ease=t*t*(3-2*t);
                float half=lerp(a.half,b.half,ease), tall=lerp(a.tall,b.tall,ease);
                float side=length(p.xz-a.at.xz-way*t), up=p.y-lerp(a.at.y,b.at.y,t);
                // Straight to a third of its height, an arch above. The last of
                // the flow has left a low bench along each wall.
                float crown=.66f*tall;
                float wall=(length(float2(side/half,max(0,up-tall+crown)/crown))-1)*min(half,crown);
                float sill=.34f*smoothstep(.6f,1,side/half);
                if(basin>0) sill=lerp(sill,bottom-(p.y-up),basin);
                float d=max(wall,(sill-up)*.9f);
                if(d>=best) continue;
                best=d;
                bed=p.y-up+sill;
            }
            return best;
        }

        // The hole widens downwards, where slab after slab has come off.
        readonly float Shaft(float3 p) => max(length((p.xz-hole.xz)*float2(1,.86f))-shaft-1.1f*smoothstep(1.5f,-1.2f,p.y-hole.y),hole.y-2.4f-p.y);

        internal readonly float Smooth(float3 p)
        {
            float far=length(max(0,max(low-p,p-high)));
            return far>0?far+Rough:min(Vault(p,out _),Shaft(p));
        }

        // Negative where the tube has taken the rock away.
        internal readonly float Cut(double east,float y,double north)
        {
            var p=Local(east,y,north);
            float far=length(max(0,max(low-p,p-high)));
            if(far>0) return far+.1f;
            float vault=Vault(p,out float bed), d=min(vault,Shaft(p));
            if(d>1.5f) return d-Rough;
            // Boots want a calmer floor than walls.
            float rough=lerp(.16f,1,smoothstep(.1f,.9f,p.y-bed));
            // Lava cools into swells and low ledges along its flow. Joints as in
            // broken rock would stand in the walls like ribs.
            d+=rough*(GroundField.Clods(east/2.9,y/2.3f,north/2.9,.5f)+GroundField.Clods(east/1.1,y/.9f,north/1.1,.2f)
                +GroundField.Clods(east/2.4,y/.37f,north/2.4,.16f)+GroundField.Facets(east,y,north,.03f));
            float2 q=p.xz-hole.xz;
            if(d<0 && lengthsq(q)<49 && p.y<hole.y) d=max(d,-Rubble(p));
            return d;
        }

        // What fell lies under the hole, big slabs on a heap of small ones.
        readonly float Rubble(float3 p)
        {
            float2 q=p.xz-slabs[0].at.xz;
            float bed=slabs[0].at.y, wide=heap;
            float best=(p.y-bed-1.25f*(1-smoothstep(0,wide,length(q))))*.7f+.06f*GroundField.Facets(x+p.x*2,p.y*2,z+p.z*2,1);
            best=max(best,length(q)-wide);
            for(int i=1;i<slabs.Length;i++)
            {
                var slab=slabs[i];
                var r=abs(rotate(slab.turn,p-slab.at))-slab.half;
                best=min(best,length(max(0,r))+min(0,cmax(r)));
            }
            return best;
        }
    }

    // Sample the actual contour, including later digs. A fixed grid in the
    // tube keeps the same drops when the ground changes resolution.
    [BurstCompile]
    struct LavaDetail : IJob
    {
        internal LavaTube tube;
        internal float3 origin;
        [ReadOnly] internal NativeList<GroundVertex> rock;
        [ReadOnly] internal NativeList<int> faces;
        internal NativeList<GroundVertex> vertices;
        internal NativeList<int> indices;

        static float Area(float2 a,float2 b) => a.x*b.y-a.y*b.x;

        public void Execute()
        {
            for(int f=0;f<faces.Length;f+=3)
            {
                var a=rock[faces[f]];
                var b=rock[faces[f+1]];
                var c=rock[faces[f+2]];
                if(a.ground.x<.15f || a.ground.w>0) continue;
                float3 p=a.position+origin, u=b.position-a.position, v=c.position-a.position;
                float area=Area(u.xz,v.xz);
                if(abs(area)<1e-6f || area*area<.20f*lengthsq(cross(u,v))) continue;
                bool drip=area>0;
                if(!drip && length(p.xz-tube.slabs[0].at.xz)>tube.heap+2) continue;
                float step=drip?.32f:.22f;
                int2 low=(int2)floor((p.xz+min(0,min(u.xz,v.xz)))/step);
                int2 high=(int2)floor((p.xz+max(0,max(u.xz,v.xz)))/step);
                for(int x=low.x;x<=high.x;x++)
                for(int z=low.y;z<=high.y;z++)
                {
                    var rand=new Unity.Mathematics.Random(hash(int2(x,z))|1u);
                    float2 q=(float2(x,z)+rand.NextFloat2(.08f,.92f))*step-p.xz;
                    float s=Area(q,v.xz)/area, t=Area(u.xz,q)/area;
                    if(s<0 || t<0 || s+t>1) continue;
                    float3 at=p+s*u+t*v;
                    if(drip)
                    {
                        if(at.y<1.9f || abs(tube.Smooth(at))>LavaTube.Rough || rand.NextFloat()>.44f) continue;
                    }
                    else
                    {
                        float radius=length(at.xz-tube.slabs[0].at.xz);
                        if(radius>tube.heap+1 || abs(at.y-tube.slabs[0].at.y-.8f)>1.25f) continue;
                        if(rand.NextFloat()>lerp(.66f,.08f,smoothstep(tube.heap-.6f,tube.heap+1,radius))) continue;
                    }
                    var sample=a;
                    sample.ground=a.ground*(1-s-t)+b.ground*s+c.ground*t;
                    Form(sample,at-origin,drip,rand);
                }
            }
        }

        // A broad welded root drawing down to a narrow tip, or an uneven
        // fracture plane above a buried skirt. CutFacet shades each face.
        void Form(GroundVertex sample,float3 at,bool drip,Unity.Mathematics.Random rand)
        {
            int start=vertices.Length;
            float size=rand.NextFloat();
            float radius=drip?.035f+.065f*size:.045f+.19f*size*size;
            float height=drip?-.055f-.29f*size*size:radius*rand.NextFloat(.38f,.94f);
            float angle=rand.NextFloat(0,2*PI);
            float2 lean=rand.NextFloat2(-.42f,.42f)*radius;
            float2 slope=rand.NextFloat2(-.38f,.38f);
            for(int i=0;i<5;i++)
            {
                sincos(angle+(i+rand.NextFloat(-.22f,.22f))*2*PI/5,out float sn,out float cs);
                float2 side=float2(cs,sn)*rand.NextFloat(.65f,1.25f);
                sample.normal=normalize(float3(side.x,drip?-.4f:.6f,side.y));
                sample.position=at+radius*float3(side.x,drip?.55f:-.65f,side.y);
                vertices.Add(sample);
                float2 rim=lean+side*radius*(drip?.27f:rand.NextFloat(.45f,.95f));
                sample.position=at+float3(rim.x,height*(drip?.72f:.78f+dot(side,slope)),rim.y);
                vertices.Add(sample);
                int j=start+2*i, k=start+2*((i+1)%5);
                Face(j,k,j+1,drip);
                Face(j+1,k,k+1,drip);
                Face(j+1,k+1,start+10,drip);
            }
            sample.normal=float3(0,sign(height),0);
            sample.position=at+float3(lean.x,height,lean.y);
            vertices.Add(sample);
        }

        void Face(int a,int b,int c,bool down)
        {
            indices.Add(a);
            indices.Add(down?b:c);
            indices.Add(down?c:b);
        }
    }

    // A square of the terrain that the tube comes near from below.
    struct LavaSquare { internal int x, z; internal float gap, low, high; }

    // The best slope of one square of land, by the lattice that the ground
    // stands on. Every number that is kept is rounded, and the first of two
    // equals wins, so that no last bit of a sine can choose another hill.
    [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
    struct LavaSeek : IJob
    {
        internal const int Side=640, Row=Side/Spacing+1;
        internal const float Reach=52;      // From the mouth to the last square that can open
        // No tube leaves its square, nor does the land around it that is asked about.
        const int Margin=22, Ways=16, Before=8;
        // A hull that stands this near on level ground could cover the tube.
        const int Berth=11;

        [ReadOnly] internal NativeArray<Relief.Terrain> ground;
        internal double x, z;
        internal uint seed;
        internal bool pools;
        internal NativeArray<LavaTube> tube;
        internal NativeList<LavaSquare> squares;

        static float Fixed(float v) => round(v*256)/256;
        float Node(int i,int k) => ground[k*Row+i].height;

        // The same triangles as the terrain.
        float Land(float2 p)
        {
            p/=Spacing;
            int i=clamp((int)floor(p.x),0,Row-2), k=clamp((int)floor(p.y),0,Row-2);
            float u=p.x-i, v=p.y-k;
            float b=Node(i+1,k), c=Node(i,k+1);
            if(u+v<=1) { float a=Node(i,k); return a+u*(b-a)+v*(c-a); }
            float d=Node(i+1,k+1);
            return d+(u-1)*(d-c)+(v-1)*(d-b);
        }

        // Dry and as level as LandingSite.Survey wants it, so the first landing
        // and the homes that begin there keep away without being asked.
        void Berths(NativeArray<int> sum)
        {
            for(int k=1;k<Row;k++)
            for(int i=1;i<Row;i++)
            {
                bool level=i>1 && k>2 && i<Row-1 && k<Row-2 && Node(i,k)>2;
                if(level)
                {
                    float h=Node(i,k), dx=(Node(i+1,k)-Node(i-1,k))/(2*Spacing), dz=(Node(i,k+1)-Node(i,k-1))/(2*Spacing);
                    level=dx*dx+dz*dz<=.0016f;
                    for(int b=-2;b<=2 && level;b++)
                    for(int a=-1;a<=1;a++) level&=abs(Node(i+a,k+b)-h-(dx*a+dz*b)*Spacing)<=.13f;
                }
                sum[k*Row+i]=(level?1:0)+sum[(k-1)*Row+i]+sum[k*Row+i-1]-sum[(k-1)*Row+i-1];
            }
        }

        static bool Free(NativeArray<int> sum,float2 p)
        {
            int2 at=(int2)round(p/Spacing), a=max(1,at-Berth)-1, b=min(Row-1,at+Berth);
            return sum[b.y*Row+b.x]-sum[a.y*Row+b.x]-sum[b.y*Row+a.x]+sum[a.y*Row+a.x]==0;
        }

        public void Execute()
        {
            var random=new Unity.Mathematics.Random(seed|1);
            var shape=new LavaTube();
            // Sizes along the way, each step another length and another width.
            float half=random.NextFloat(1.9f,2.6f), tall=random.NextFloat(2.7f,3.4f);
            float hall=round(random.NextFloat(17,23)*2)/2, room=random.NextFloat(4.3f,5.6f), roof=random.NextFloat(5,6.3f);
            float bend=radians(random.NextFloat(30,58))*(random.NextBool()?1:-1), turn=random.NextFloat(5,8), rise=random.NextFloat(.05f,.1f);
            var way=new NativeList<float3>(16,Allocator.Temp);      // Metres along, half width, height
            for(float t=-4;t<hall-2;t+=round(random.NextFloat(2,4.4f)*2)/2)
                way.Add(float3(t,half*random.NextFloat(.82f,1.24f),tall*random.NextFloat(.88f,1.2f)));
            float middle=hall+round(random.NextFloat(5,6.5f)*2)/2, end=middle+round(random.NextFloat(5.5f,8)*2)/2;
            way.Add(float3(hall,room*.72f,lerp(tall,roof,.6f)));
            way.Add(float3(middle,room,roof));
            way.Add(float3(middle+3.5f,room*random.NextFloat(.8f,.98f),roof*random.NextFloat(.78f,.92f)));
            way.Add(float3(end,room*.5f,tall*random.NextFloat(.7f,.9f)));
            shape.shaft=Fixed(random.NextFloat(2.5f,3.2f));
            // A pilot gets past it on either side.
            shape.heap=Fixed(min(shape.shaft+.7f,room-1.5f));

            int steps=(int)((end+Before)*2)+1;
            var path=new NativeArray<float2>(Ways*steps,Allocator.Temp);
            for(int w=0;w<Ways;w++)
            {
                float2 at=0;
                for(int n=0;n<steps;n++)
                {
                    float t=n*.5f-Before, bearing=w*PI/8+bend*smoothstep(turn,turn+8,t);
                    if(n==2*Before) at=0;
                    path[w*steps+n]=at;
                    at+=.5f*float2(sin(bearing),cos(bearing));
                }
                // What lies before the mouth runs straight out from it.
                for(int n=0;n<2*Before;n++) path[w*steps+n]=(n*.5f-Before)*float2(sin(w*PI/8),cos(w*PI/8));
            }
            var size=new NativeArray<float2>(steps,Allocator.Temp);
            for(int n=0,r=0;n<steps;n++)
            {
                float t=n*.5f-Before;
                while(r<way.Length-2 && t>way[r+1].x) r++;
                size[n]=lerp(way[r].yz,way[r+1].yz,smoothstep(way[r].x,way[r+1].x,t));
            }

            var level=new NativeArray<int>(Row*Row,Allocator.Temp);
            Berths(level);
            int best=int.MinValue, bestWay=0;
            float2 mouth=0;
            for(int k=Margin;k<Row-Margin;k++)
            for(int i=Margin;i<Row-Margin;i++)
            {
                float h=Node(i,k);
                if(h<4) continue;
                float2 p=float2(i,k)*Spacing;
                if(!Free(level,p)) continue;
                for(int w=0;w<Ways;w++)
                {
                    float2 ahead=float2(sin(w*PI/8),cos(w*PI/8)), aside=float2(ahead.y,-ahead.x);
                    float sill=h-.15f, lip=Land(p+6*ahead)-sill-tall;
                    if(lip<-.9f) continue;
                    // The bank has to face whoever comes, not run past him.
                    float aslant=abs(Land(p+5*ahead-5*aside)-Land(p+5*ahead+5*aside));
                    if(aslant>2.2f) continue;
                    float front=Land(p-8*ahead);
                    if(front<h-4 || front>h+.6f) continue;
                    // Rock over the whole of it, but a hole that one can look out of.
                    float2 At(float t) => p+path[w*steps+(int)((t+Before)*2)];
                    float over=Land(At(middle))-sill-rise*middle-roof;
                    if(over<1.4f || over>5.5f || !Free(level,At(middle))) continue;
                    float least=1e3f;
                    for(float t=9;t<=end && least>=.9f;t+=1.5f)
                    {
                        int n=(int)((t+Before)*2);
                        float2 c=At(t), along=normalize(At(min(end,t+.5f))-At(t-.5f)), off=float2(along.y,-along.x)*size[n].x*.7f;
                        least=min(least,min(Land(c),min(Land(c+off),Land(c-off)))-sill-rise*t-size[n].y);
                    }
                    if(least<.9f) continue;
                    int score=(int)round(64*(2*min(lip,2.5f)-aslant+min(least,3)-max(0,over-2.2f)));
                    if(score<=best) continue;
                    (best,bestWay,mouth)=(score,w,p);
                }
            }
            if(best==int.MinValue) return;

            shape.active=true;
            shape.x=x+mouth.x;
            shape.z=z+mouth.y;
            shape.floor=Fixed(Land(mouth)-.15f);
            shape.length=end+Fixed(room*.5f);
            shape.low=1e3f;
            shape.high=-1e3f;
            for(int r=0;r<way.Length;r++)
            {
                float t=way[r].x;
                float2 c=path[bestWay*steps+(int)((t+Before)*2)];
                var ring=new LavaTube.Ring { at=float3(Fixed(c.x),Fixed(rise*max(0,t)),Fixed(c.y)), half=Fixed(way[r].y), tall=Fixed(way[r].z) };
                shape.rings.Add(ring);
                shape.low=min(shape.low,ring.at-float3(ring.half,0,ring.half));
                shape.high=max(shape.high,ring.at+float3(ring.half,ring.tall,ring.half));
            }
            float2 centre=path[bestWay*steps+(int)((middle+Before)*2)], drift=random.NextFloat2(-.7f,.7f);
            shape.hole=float3(Fixed(centre.x+drift.x),Fixed(rise*middle+roof),Fixed(centre.y+drift.y));
            float bed=Fixed(rise*middle);
            float2 fall=shape.hole.xz;
            if(pools)
            {
                // Leave the benches dry. The largest pieces came down on
                // the far side, where the floor rises behind the water.
                float2 along=normalize(centre-shape.rings[way.Length-4].at.xz);
                float2 basin=centre-along*1.25f;
                shape.pool=float4(Fixed(basin.x),bed-.125f,Fixed(basin.y),Fixed(shape.heap-.25f));
                fall=round((centre+along*1.48f+drift*.5f)*256)/256;
                shape.heap=Fixed(shape.heap*.66f);
            }
            shape.slabs.Add(new LavaTube.Slab { at=float3(fall.x,bed,fall.y) });
            for(int n=0;n<9;n++)
            {
                float turned=n*2.4f+random.NextFloat(.8f), out_=(shape.heap-.6f)*sqrt((n+.4f)/9);
                var bulk=float3(random.NextFloat(.4f,.95f),random.NextFloat(.16f,.38f),random.NextFloat(.35f,.75f));
                var lean=mul(Unity.Mathematics.quaternion.RotateY(random.NextFloat(6.28f)),Unity.Mathematics.quaternion.RotateX(random.NextFloat(-.6f,.6f)));
                shape.slabs.Add(new LavaTube.Slab { half=round(bulk*256)/256, turn=quaternion(round(lean.value*4096)/4096),
                    at=float3(Fixed(fall.x+out_*sin(turned)),Fixed(bed+1.1f*(1-out_/shape.heap)+.18f),Fixed(fall.y+out_*cos(turned))) });
            }
            shape.low-=float3(1,.6f,1);
            shape.high+=float3(1,.8f,1);
            // The hole is open to the sky, however the slope rises across it.
            for(int a=0;a<9;a++)
                shape.high.y=max(shape.high.y,Land(mouth+shape.hole.xz+float2(a%3-1,a/3-1)*(shape.shaft+1))-shape.floor+2);
            tube[0]=shape;
            Surface(shape,mouth);
        }

        // Where the tube comes near the turf. The ledger opens those squares.
        void Surface(in LavaTube shape,float2 mouth)
        {
            int2 a=(int2)floor((mouth+shape.low.xz)/Spacing)-3, b=(int2)floor((mouth+shape.high.xz)/Spacing)+3;
            for(int k=a.y;k<=b.y;k++)
            for(int i=a.x;i<=b.x;i++)
            {
                var square=new LavaSquare { x=(int)(x/Spacing)+i, z=(int)(z/Spacing)+k, gap=1e3f, low=1e5f, high=-1e5f };
                for(int n=0;n<25;n++)
                {
                    float2 p=float2(i*Spacing+n%5,k*Spacing+n/5);
                    float h=Land(p);
                    square.low=min(square.low,h);
                    square.high=max(square.high,h);
                    square.gap=min(square.gap,shape.Smooth(float3(p.x-mouth.x,h-shape.floor,p.y-mouth.y))-LavaTube.Rough);
                }
                // A crater can lower the land by as much and lay the tube bare.
                if(square.gap<12) squares.Add(square);
            }
        }
    }

    // Which squares of Vesper have a tube. Asked ahead of a pilot on worker
    // threads. Whoever needs the answer at once waits for it, since a dig must
    // never meet other ground on one machine than on the next.
    [NoAutoStaticsCleanup]
    static class LavaTubes
    {
        internal sealed class Cave
        {
            internal LavaTube tube;
            internal LavaSquare[] squares;
        }

        sealed class Hunt
        {
            internal (int x,int z) key;
            internal NativeArray<double2> points;
            internal LavaSeek job;
            internal JobHandle handle;
        }

        static readonly Dictionary<(int x,int z),Cave> known=new();
        static Hunt hunt;
#if UNITY_EDITOR
        internal static bool PreviewPools;
#else
        const bool PreviewPools=false;
#endif

        // The first two lands of Vesper stay as they were flown.
        internal static bool Grow(int world) => world==0 && ReliefMap.Revision>=2 && Highland(world);

        static int Cell(double v) => (int)Math.Floor(v/LavaSeek.Side);

        // Metres of north begin again at the date line, and no lattice fits both sides.
        static bool Whole((int x,int z) key) => Math.Max(Math.Abs(key.z*(double)LavaSeek.Side),Math.Abs((key.z+1.0)*LavaSeek.Side))<
            Math.PI*RadiusOf(0)-LavaSeek.Side;

        static Hunt Begin((int x,int z) key)
        {
            const int row=LavaSeek.Row;
            double x=key.x*(double)LavaSeek.Side, z=key.z*(double)LavaSeek.Side;
            var points=new NativeArray<double2>(row*row,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            var ground=new NativeArray<Relief.Terrain>(row*row,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            var lattice=new Lattice { points=points, x=x, z=z+ReliefMap.Turn*ReliefMap.Radius }.Schedule();
            // Never recut a hall in an existing flight.
            var job=new LavaSeek { pools=ReliefMap.Revision>4 || PreviewPools, ground=ground, x=x, z=z, seed=hash(int3(key.x,key.z,(int)Seed(0))),
                tube=new NativeArray<LavaTube>(1,Allocator.Persistent), squares=new NativeList<LavaSquare>(256,Allocator.Persistent) };
            return new Hunt { key=key, points=points, job=job, handle=job.Schedule(ReliefMap.Schedule(points,ground,lattice)) };
        }

        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Lattice : IJob
        {
            [WriteOnly] internal NativeArray<double2> points;
            internal double x, z;       // North as the baked map counts it, since no worker may ask the catalogue
            public void Execute()
            {
                for(int n=0;n<points.Length;n++) points[n]=double2(x+n%LavaSeek.Row*Spacing,z+n/LavaSeek.Row*Spacing);
            }
        }

        static Cave Finish(Hunt done)
        {
            done.handle.Complete();
            var tube=done.job.tube[0];
            var cave=tube.active?new Cave { tube=tube, squares=done.job.squares.AsArray().ToArray() }:null;
            Free(done);
            known[done.key]=cave;
            return cave;
        }

        static void Free(Hunt done)
        {
            done.points.Dispose();
            done.job.ground.Dispose();
            done.job.tube.Dispose();
            done.job.squares.Dispose();
        }

        // Before another land is laid out, and before its map goes.
        internal static void Forget()
        {
            if(hunt!=null)
            {
                hunt.handle.Complete();
                Free(hunt);
                hunt=null;
            }
            known.Clear();
        }

        // The tube of the square that holds a place, or null.
        internal static Cave Of(int world,double east,double north) => Grow(world) ? Of((Cell(east),Cell(north))) : null;

        static Cave Of((int x,int z) key)
        {
            if(known.TryGetValue(key,out var cave)) return cave;
            if(!Whole(key)) return null;
            if(hunt==null || hunt.key!=key) return Finish(Begin(key));
            var own=hunt;
            hunt=null;
            return Finish(own);
        }

        // The tube that a block of ground has to know about.
        internal static LavaTube Around(int world,double east,double north,float reach)
        {
            if(Of(world,east,north) is not {} cave) return default;
            var p=cave.tube.Local(east,0,north).xz;
            return all(p>cave.tube.low.xz-reach) && all(p<cave.tube.high.xz+reach) ? cave.tube : default;
        }

        // Looks at one more square within range in each call, the nearest first,
        // and hands over the tubes that are known there.
        internal static void Ahead(int world,double east,float height,double north,float range,List<Cave> found)
        {
            found.Clear();
            if(!Grow(world)) return;
            if(hunt!=null && hunt.handle.IsCompleted)
            {
                var done=hunt;
                hunt=null;
                Finish(done);
            }
            // Only a loaded flight or a leap comes down here without having looked ahead.
            var own=(Cell(east),Cell(north));
            if(!known.ContainsKey(own) && height-IntactHeight(east,north)<80) Of(own);
            (int x,int z) next=default;
            double least=double.MaxValue;
            for(int i=Cell(east-range);i<=Cell(east+range);i++)
            for(int k=Cell(north-range);k<=Cell(north+range);k++)
            {
                if(known.TryGetValue((i,k),out var cave)) { if(cave!=null) found.Add(cave); continue; }
                double dx=(i+.5)*LavaSeek.Side-east, dz=(k+.5)*LavaSeek.Side-north, far=dx*dx+dz*dz;
                if(far<least && Whole((i,k))) (least,next)=(far,(i,k));
            }
            if(hunt!=null || least==double.MaxValue) return;
            hunt=Begin(next);
            JobHandle.ScheduleBatchedJobs();
        }
    }

    public static partial class GroundLedger
    {
        // What is drawn here, also where nobody has dug.
        internal static World Drawn => OceanWorld.World==LifeLake.Home ? RimeWorld :
            LavaTubes.Grow(OceanWorld.World) ? Make(OceanWorld.World) : Current;

        // Whether any square has gone over to the volume, by a tool or by nature.
        internal static bool Pierced => Current is { open: { Count: >0 } };

        static readonly List<LavaTubes.Cave> ahead=new();

        // Hands the tubes around a pilot to the volume, once each and the nearest
        // first. No stroke, no record. The mesh stands long before he can see
        // into the mouth.
        internal static void Tubes(World world,double east,float height,double north)
        {
            // High up there is no mouth to see, and at that speed no time to look.
            if(height-IntactHeight(east,north)>1500) return;
            LavaTubes.Ahead(OceanWorld.World,east,height,north,520,ahead);
            LavaTubes.Cave next=null;
            float least=float.MaxValue;
            foreach(var cave in ahead)
            {
                if(world.tubes.Contains(cave)) continue;
                var p=cave.tube.Local(east,height,north);
                float far=length(max(0,max(cave.tube.low-p,p-cave.tube.high)));
                if(far<least) (least,next)=(far,cave);
            }
            // Far off there is time. Whoever arrives beside one, from a save or
            // out of the sky, must not stand before an uncut slope.
            if(next==null || !Warm(world,next,least>300?1:least>120?3:1000)) return;
            world.tubes.Add(next);
            Vent(OceanWorld.World,world,next);
        }

        // A saved position or a guest's impact can arrive before the observer.
        // Only these queries wait for the search. Ordinary terrain samples must
        // never start a search for every distant square they cross.
        internal static bool PrepareTube(int planet,double east,double north,float reach)
        {
            if(!LavaTubes.Grow(planet)) return false;
            north=Math.IEEERemainder(north,2*Math.PI*RadiusOf(planet));
            bool opened=false;
            const int side=LavaSeek.Side;
            for(int i=Cell(east-reach,side);i<=Cell(east+reach,side);i++)
            for(int k=Cell(north-reach,side);k<=Cell(north+reach,side);k++)
            {
                if(LavaTubes.Of(planet,(i+.5)*side,(k+.5)*side) is not {} cave) continue;
                var tube=cave.tube;
                var p=tube.Local(east,0,north).xz;
                if(any(p<tube.low.xz-reach-Spacing) || any(p>tube.high.xz+reach+Spacing)) continue;
                var world=Make(planet);
                if(world.tubes.Contains(cave)) continue;
                world.tubes.Add(cave);
                Vent(planet,world,cave);
                opened=true;
            }
            return opened;
        }

        // Every corner of the lattice costs something the first time, and the tube
        // needs a thousand at once. Look at them over many frames before.
        static bool Warm(World world,LavaTubes.Cave cave,int milliseconds)
        {
            const float around=16+Chunk;
            var tube=cave.tube;
            int left=Cell(tube.x+tube.low.x-around,Spacing), back=Cell(tube.z+tube.low.z-around,Spacing);
            int wide=Cell(tube.x+tube.high.x+around,Spacing)-left+2, deep=Cell(tube.z+tube.high.z+around,Spacing)-back+2;
            if(world.next!=cave) (world.next,world.seen)=(cave,0);
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency*milliseconds/1000;
            while(world.seen<wide*deep && System.Diagnostics.Stopwatch.GetTimestamp()<until)
            {
                Node(OceanWorld.World,world,left+world.seen%wide,back+world.seen/wide);
                world.seen++;
            }
            return world.seen>=wide*deep;
        }

        // Opens the squares above a tube, by the land as hulls have left it.
        static void Vent(int planet,World world,LavaTubes.Cave cave)
        {
            var tube=cave.tube;
            double x0=tube.x+tube.low.x, x1=tube.x+tube.high.x, z0=tube.z+tube.low.z, z1=tube.z+tube.high.z;
            for(int i=Cell(x0-Sight,Chunk);i<=Cell(x1+Sight,Chunk);i++)
            for(int k=Cell(z0-Sight,Chunk);k<=Cell(z1+Sight,Chunk);k++) world.index.Add((i,k));
            const float rim=LavaTube.Rough;
            for(int n=0;n+1<tube.rings.Length;n++)
            {
                var (a,b)=(tube.rings[n],tube.rings[n+1]);
                float wide=max(a.half,b.half)+rim;
                var low=min(a.at,b.at)-float3(wide,rim,wide);
                var high=max(a.at+float3(0,a.tall,0),b.at+float3(0,b.tall,0))+float3(wide,rim,wide);
                Wake(world,null,tube.x+low.x,tube.floor+low.y,tube.z+low.z,tube.x+high.x,tube.floor+high.y,tube.z+high.z);
            }
            world.changes++;
            foreach(var square in cave.squares)
            {
                double x=square.x*(double)Spacing, z=square.z*(double)Spacing;
                var (sunk,raised)=Moves(planet,world,square.x*Spacing,square.z*Spacing,Spacing+1,Spacing+1);
                if(square.gap+sunk>Lid) continue;
                world.open.Add((square.x,square.z));
                // Down to the vault, or the wall of the shaft would lack a storey.
                float low=square.gap<0?min(square.low+sunk,tube.floor+tube.low.y):square.low+sunk;
                Wake(world,null,x,low,z,x+Spacing,square.high+raised,z+Spacing);
                Doubt(world,Cell(x,Chunk),Cell(z,Chunk),x0,x1,z0,z1);
            }
            // As when a hull has moved the land: tiles, plants and stones look again.
            world.news.Add((.5*(x0+x1),.5*(z0+z1),(float)(.5*Math.Max(x1-x0,z1-z0)),true,false));
        }
    }
}
