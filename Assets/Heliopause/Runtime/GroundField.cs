using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    struct GroundOp
    {
        public double x, z;
        public float y, radius, settle;
        public float3 run, low, high;   // Bounds of the bore or the heap
        // A bore that reaches loose ground also moves the bank above it, this
        // far to the side and between these heights. Zero where rock holds.
        public float side, loose, top;
        public GroundKind kind;
        public Matter filter;
        public half4 tint;
        public bool level;
        // Of the terrain tool, and whether the hand is still on it.
        public bool fine, live, sand;
        public GroundForm form;
        public float crest;
        public float3 wall;
        public readonly float Behind(float3 p) => -dot(wall.xy,p.xz)-wall.z;
        public readonly bool Retained => wall.x!=0 || wall.y!=0;

        public readonly bool Trench => fine && sand && form!=GroundForm.Round;
        public readonly float Roof => Trench ? (form==GroundForm.Plane?GroundField.Over:GroundField.Tall*radius) : .95f*radius;

        // The bank by itself, and then everything that the stroke can touch.
        public readonly void Bank(out float3 least,out float3 most)
        {
            least=min(0,run)-side;
            most=max(0,run)+side;
            least.y=loose;
            most.y=top;
        }

        public readonly void Reach(out float3 least,out float3 most)
        {
            (least,most)=(low,high);
            if(side<=0) return;
            Bank(out var under,out var over);
            least=min(least,under);
            most=max(most,over);
        }
    }

    // One corner of the four metre lattice that also carries the terrain.
    struct GroundNode
    {
        public float height, soil, rock;    // Share of bedrock in the turf, as GroundMatter has it
        public float3 normal;
        public float4 cover;
    }

    // Signed distance to the ground, negative inside it. The untouched planet
    // supplies the first value from its own height function. Each change then
    // cuts or adds in order. Both the mesh and every query read this one field.
    // A point reads only the list of its own four metre block, so the cost of
    // an answer does not grow with what was dug elsewhere or long ago.
    struct GroundField
    {
        public const int Spacing=OceanWorld.Spacing, Block=4, Split=8, Cells=Split*Split*Split;
        // Angles of rest. A bank of undisturbed earth holds a little steeper
        // than the same earth once it has been dug and poured.
        public const float Bank=.87f, Heap=.61f;
        // Every block knows all strokes within this distance of its border. An
        // open cell has no wall within the other one.
        public const float Near=.8f, Clear=.4f;
        // Sand that runs after the terrain tool comes from no further than this.
        // On the steep side of a dune it would never end. The bank breaks off
        // steeply in the last part, as an avalanche does at its crown.
        public const float Far=10, Crown=7;

        [ReadOnly] public NativeArray<GroundOp> ops;
        [ReadOnly] public NativeArray<Lode> lodes;
        [ReadOnly] public NativeArray<int> ids;     // Strokes of each block, in order
        [ReadOnly] public NativeArray<int3> blocks; // Where that list starts, its length, and its open cells or -1
        // For each half metre cell of a crowded block: nought, or one more than the
        // place in the list from which strokes still count. Before it is air.
        [ReadOnly] public NativeArray<int> voids;
        [ReadOnly] public NativeArray<GroundNode> nodes;
        // What hulls did to the land, on its own metre lattice. Empty where nothing struck.
        [ReadOnly] public NativeArray<float> scars;
        public int3 origin, size;                   // Of the blocks
        public int x, z, side, scarX, scarZ, scarSide;
        internal RimePit pit;
        internal LavaTube tube;
        public bool rest;                           // Ask for the shape after every bank has come to rest
        public bool bare;                           // Leave out what a hand is still working on

        internal struct Column
        {
            public float height, head, steep;  // Surface, top of the rock, vertical to true distance
            public float moved;                // How far hulls have raised or lowered that surface
            public float2 grade;
        }

        internal struct Sample
        {
            public float rim;                  // Proximity to a dig, excluding natural openings and fill
            public float distance, touch;   // To the ground, and to the nearest cut
            // One plus the operation index that filled empty space here.
            public int fill;
            public readonly bool spoil => fill!=0;
        }

        // The same diagonal as the terrain triangles. A smooth height would
        // leave a sliver between the two meshes along every ridge.
        static float3 Corners(float a,float b,float c,float d,float u,float v) => u+v<=1
            ? float3(a+u*(b-a)+v*(c-a),b-a,c-a)
            : float3(d+(u-1)*(d-c)+(v-1)*(d-b),d-c,d-b);

        void Cell(double east,double north,out int k,out float u,out float v)
        {
            double a=east/Spacing-x, b=north/Spacing-z;
            int i=clamp((int)Math.Floor(a),0,side-2), j=clamp((int)Math.Floor(b),0,side-2);
            u=saturate((float)(a-i));
            v=saturate((float)(b-j));
            k=j*side+i;
        }

        public Column At(double east,double north)
        {
            Cell(east,north,out int k,out float u,out float v);
            var a=nodes[k]; var b=nodes[k+1]; var c=nodes[k+side]; var d=nodes[k+side+1];
            var h=Corners(a.height,b.height,c.height,d.height,u,v);
            h.yz/=Spacing;
            float moved=0;
            if(scars.Length>0)
            {
                double p=east-scarX, q=north-scarZ;
                int i=(int)Math.Floor(p), j=(int)Math.Floor(q);
                if(i>=0 && j>=0 && i<scarSide-1 && j<scarSide-1)
                {
                    int n=j*scarSide+i;
                    var shift=Corners(scars[n],scars[n+1],scars[n+scarSide],scars[n+scarSide+1],(float)(p-i),(float)(q-j));
                    h+=shift;
                    moved=shift.x;
                }
            }
            return new Column { height=h.x, grade=h.yz, steep=rsqrt(1+lengthsq(h.yz)), moved=moved,
                head=h.x-Corners(a.soil,b.soil,c.soil,d.soil,u,v).x };
        }

        public void Paint(double east,double north,out float3 normal,out float4 cover,out float rock)
        {
            Cell(east,north,out int k,out float u,out float v);
            var a=nodes[k]; var b=nodes[k+1]; var c=nodes[k+side];
            float w=1-u-v;
            if(w<0)
            {
                a=nodes[k+side+1];
                (b,c)=(c,b);
                (u,v)=(1-u,1-v);
                w=1-u-v;
            }
            normal=normalize(w*a.normal+u*b.normal+v*c.normal);
            cover=w*a.cover+u*b.cover+v*c.cover;
            rock=w*a.rock+u*b.rock+v*c.rock;
            if(scars.Length==0) return;
            // The central difference that IslandStream.ImpactPatch lights its
            // metre lattice with, or a crater would show the edge of a square.
            double p=east-scarX, q=north-scarZ;
            int i=(int)Math.Floor(p), j=(int)Math.Floor(q);
            if(i<1 || j<1 || i>=scarSide-2 || j>=scarSide-2) return;
            float along=(float)(p-i), aside=(float)(q-j);
            var field=scars;
            int row=scarSide;
            float2 Slope(int n) => .5f*float2(field[n+1]-field[n-1],field[n+row]-field[n-row]);
            int at=j*scarSide+i;
            var near=along+aside<=1?(1-along-aside)*Slope(at)+along*Slope(at+1)+aside*Slope(at+scarSide):
                (along+aside-1)*Slope(at+scarSide+1)+(1-along)*Slope(at+scarSide)+(1-aside)*Slope(at+1);
            normal.xz-=normal.y*near;
            normal=normalize(normal);
        }

        static float Hash(int3 p) => (hash(p)>>8)*(1f/16777216);

        // Straight between random heights, so its slopes are flat facets.
        static float Joint(double at,int set)
        {
            double cell=Math.Floor(at);
            return lerp(Hash(int3((int)cell,set,17)),Hash(int3((int)cell+1,set,17)),(float)(at-cell))-.5f;
        }

        // Rock parts along its bedding and two steep joint sets. Three facets
        // that cross give the broken blocks of a real face without a texture.
        // The spacings divide the 4 km that the shader wraps at.
        internal static float Facets(double east,float y,double north,float size)
        {
            double bed=.125*east+.98*y-.075*north, across=.71*east-.09*y+.69*north, along=-.66*east+.16*y+.73*north;
            return size*(Joint(bed/.625,1)+1.1f*Joint(across/.8,2)+1.1f*Joint(along,3)
                +.45f*Joint(across/.27+.6*bed,4)+.45f*Joint(along/.31-.4*bed,5));
        }

        internal static float Clods(double east,float y,double north,float size)
        {
            // Turned, or the lumps of a long heap line up in rows.
            (east,north)=(.79*east-.61*north+.23*y,.61*east+.79*north);
            double i=Math.Floor(east), j=Math.Floor(y), k=Math.Floor(north);
            var f=float3((float)(east-i),(float)(y-j),(float)(north-k));
            f=f*f*(3-2*f);
            var p=int3((int)i,(int)j,(int)k);
            float Row(int b,int c) => lerp(Hash(p+int3(0,b,c)),Hash(p+int3(1,b,c)),f.x);
            return size*(lerp(lerp(Row(0,0),Row(1,0),f.y),lerp(Row(0,1),Row(1,1),f.y),f.z)-.5f);
        }

        // Roughness belongs to the place, not to the stroke, so one sample is
        // enough for every stroke that comes near it. Most need none.
        internal struct Grain
        {
            bool rock, soil;
            float facets, clods, slide;

            internal float Facets(double x,float y,double z)
            {
                if(!rock) { facets=GroundField.Facets(x,y,z,1); rock=true; }
                return facets;
            }

            internal float Clods(double x,float y,double z,out float slides)
            {
                if(!soil)
                {
                    clods=GroundField.Clods(x/.41,y/.41f,z/.41,1);
                    // Slides leave a ragged edge, a few metres to a bay, and
                    // lumps between.
                    slide=GroundField.Clods(x/1.9,y/3.1f,z/1.9,.34f)+GroundField.Clods(x/.55,y/.55f,z/.55,.15f);
                    soil=true;
                }
                slides=slide;
                return clods;
            }
        }

        internal static float Box(float3 p,in GroundOp op)
        {
            float d=length(max(0,max(op.low-p,p-op.high)));
            if(op.side<=0) return d;
            op.Bank(out var low,out var high);
            return min(d,length(max(0,max(low-p,p-high))));
        }

        // Where a cone of loose ground starts from along a stroke. The span
        // is limited to the part that has actually reached the loose layer.
        static float Foot(float3 p,in GroundOp op,float rise,float sine,float cosine,float from,float to)
        {
            float run=length(op.run.xz);
            if(run<.01f) return rise>0?from:to;
            var axis=op.run.xz/run;
            float along=dot(p.xz,axis), aside=abs(p.x*axis.y-p.z*axis.x);
            float k=rise*cosine/(run*sine);
            float w=abs(k)<.999f?aside*k*rsqrt(1-k*k):k*1e6f;
            return clamp((along-w)/run,from,to);
        }

        // Height of a passage by its half width, the slope of the bank that a plane
        // leaves, and how far up a plane reaches.
        internal const float Tall=2.5f, Lean=.45f, Over=3;
        // How far two strokes of the terrain tool run into each other. No ridge
        // is left between them, and the lip of a hole is round.
        const float Melt=.16f;
        internal const float Swell=.2f;

        // Poured earth runs out into the ground without a step. The rim that this
        // adds is earth too, so GroundJudge bills by the same shape.
        internal static float Pour(float pile,float ground,float3 p,in GroundOp op)
        {
            float near=max(0,Swell-abs(pile-ground))/Swell;
            float next=min(pile,ground)-near*near*Swell*.25f*saturate(1-pile/Swell);
            // Stop the rounded join too, without removing any earlier ground.
            return op.Retained?min(ground,max(next,op.Behind(p))):next;
        }

        // Rise over run of the ends of a ramp or a sloping plane, in 30 steps, and how
        // much the floor of a ramp rises beyond them. The next stroke then always cuts a little deeper than
        // the end of the last one, so nothing is left to trip over.
        const float Steepest=.6f, Fade=.3f;
        internal static float Slope(float crest) => crest*.4f-Steepest;
        internal static float Slanted(float slope) => max(.1f,(clamp(slope,-Steepest,Steepest)+Steepest)*2.5f);

        // The nearest part of a stroke in the plan, and the height above its line.
        static float Beside(float3 p,in GroundOp op,out float up,out float even)
        {
            float flat=lengthsq(op.run.xz), t=flat>1e-4f?saturate(dot(p.xz,op.run.xz)/flat):0;
            up=p.y-t*op.run.y;
            even=flat>1e-4f?rsqrt(1+op.run.y*op.run.y/flat):1;
            return length(p.xz-op.run.xz*t);
        }

        static float Carve(float3 p,in GroundOp op,double east,float y,double north,bool solid,ref Grain grain)
        {
            if(op.form==GroundForm.Round)
            {
                float square=lengthsq(op.run);
                float ball=length(p-op.run*(square>1e-6f?saturate(dot(p,op.run)/square):0))-op.radius;
                if(ball>.5f) return ball;
                return ball+(solid?min(.022f,.05f*op.radius)*grain.Facets(east,y,north):min(.05f,.08f*op.radius)*grain.Clods(east,y,north,out _));
            }
            float aside=Beside(p,op,out float up,out float even), floor=-up*even;
            if(op.form==GroundForm.Ramp)
            {
                float run=length(op.run.xz), slope=Slope(op.crest);
                // Before the hand has moved it has no direction yet.
                if(run<.01f) floor=Steepest*aside-up;
                else
                {
                    float along=dot(p.xz,op.run.xz)/run, over=along-clamp(along,0,run);
                    up-=over*slope;
                    floor=(Fade*abs(over)-up)*even;
                }
            }
            if(op.form==GroundForm.Plane && op.crest>0)
            {
                // The brush lies on the slope as a whole, also at both ends.
                float run=length(op.run.xz);
                if(run>.01f)
                {
                    float along=dot(p.xz,op.run.xz)/run;
                    up-=(along-clamp(along,0,run))*Slope(op.crest);
                    floor=-up*even;
                }
            }
            if(op.form==GroundForm.Plane)
                return max(max((aside-op.radius-max(0,up)*Lean)*.912f,up-Over),floor);
            float spring=(Tall-1)*op.radius;
            float wall=(up>spring?length(float2(aside,up-spring)):aside)-op.radius;
            if(wall<.5f) wall+=solid?.030f*grain.Facets(east,y,north):.07f*grain.Clods(east,y,north,out _);
            return max(wall,floor);
        }

        // Intersect the brush with the ore body or its complement. Clip
        // after softening the lip so a neighbouring stroke cannot melt the
        // other material. Spoil, placer dust and heavy sand stay loose.
        internal static float Boundary(Matter filter,double x,float y,double z,in Column c,bool spoil,NativeArray<Lode> bodies)
        {
            float gap=1e3f;
            if(!spoil) for(int i=0;i<bodies.Length;i++)
            {
                var body=bodies[i];
                if(filter>=Matter.Quartz && body.ore!=filter) continue;
                var p=float3((float)(x-body.x),y-body.y,(float)(z-body.z));
                if(any(abs(p.xz)>body.Girth)) continue;
                float d=body.form==Form.Blanket?max(c.height-y-2*body.half,.5f-body.Cover(p.xz)):
                    max(y-c.head,body.Gap(p));
                gap=min(gap,d);
            }
            return filter>=Matter.Quartz?gap:-gap;
        }

        internal float Limited(float3 p,in GroundOp op,double x,float y,double z,in Column c,bool spoil,ref Grain grain)
        {
            float cut=Cut(p,op,x,y,z,c,spoil,ref grain);
            return op.filter==Matter.Air?cut:max(cut,Boundary(op.filter,x,y,z,c,spoil,lodes));
        }

        internal static float Cut(float3 p,in GroundOp op,double east,float y,double north,in Column c,bool spoil,ref Grain grain)
        {
            if(op.fine)
            {
                bool firm=y<c.head && !spoil;
                float bore=Carve(p,op,east,y,north,firm,ref grain);
                return firm || op.side<=0 ? bore : Run(p,op,bore,east,y,north,c,spoil,Heap,.3f,ref grain);
            }
            float square=lengthsq(op.run);
            float t=square>1e-6f?saturate(dot(p,op.run)/square):0;
            var q=p-op.run*t;
            float ball=length(q)-op.radius;
            bool solid=y<c.head && !spoil;
            float amount=min(solid?.30f:.10f,op.radius*(solid?.24f:.20f)), rough=0;
            if(abs(ball)<1 || !solid)
                rough=amount*(solid?grain.Facets(east,y,north):grain.Clods(east,y,north,out _));
            ball+=rough;
            // A digger levels its floor, so that boots and wheels can use it,
            // and squares off both ends. A round end would sink a step into
            // the slope that the stroke before it has left.
            if(op.level)
            {
                float flat=lengthsq(op.run.xz), along=flat>.3f*square?dot(p.xz,op.run.xz)/flat:t;
                float over=(max(-along,along-1))*sqrt(flat)-.25f*op.radius;
                ball=max(ball,max(along*op.run.y-p.y-op.radius*.62f+.14f*rough,over+.3f*rough));
            }
            return solid ? ball : Run(p,op,ball,east,y,north,c,spoil,spoil || op.sand?Heap:Bank,op.sand?.3f:1,ref grain);
        }

        // The bank above a bore, on its way from a wall to its angle of rest.
        static float Run(float3 p,in GroundOp op,float ball,double east,float y,double north,in Column c,bool spoil,float rest,float ragged,ref Grain grain)
        {
            sincos(lerp(1.48f,rest,op.settle),out float sine,out float cosine);
            // Earth above a bore stays up only while rock carries it.
            float from=0, to=1, roof=c.head-op.y-op.Roof;
            if(!spoil)
            {
                if(abs(op.run.y)<.001f) { if(roof>0) return ball; }
                else if(op.run.y>0) from=roof/op.run.y;
                else to=roof/op.run.y;
                if(from>=1 || to<=0) return ball;
                from=max(from,0);
                to=min(to,1);
            }
            var q=p-op.run*Foot(p,op,op.run.y,sine,cosine,from,to);
            float edge=length(q.xz), reach=op.radius, up=c.head-(y-q.y);
            // A passage opens from the edges of its floor. A cone tangent
            // to a round bore would scoop out the floor itself.
            if(op.Trench) reach=op.radius*sine;
            else if(!spoil && up>-op.radius*cosine)
                reach=sqrt(max(0,op.radius*op.radius-up*up))*sine-up*cosine;
            if(edge*cosine+q.y*sine<0) return ball;
            float face=edge*sine-q.y*cosine-reach;
            // A face of 72 degrees through the bank at the crown.
            if(op.fine) face=max(face,(edge-Crown)*.951f-(q.y-(Crown*sine-reach)/cosine)*.309f);
            grain.Clods(east,y,north,out float slides);
            face+=ragged*slides*min(1,1.2f*op.radius);
            return min(ball,op.Trench?max(-q.y,face):face);
        }

        // The foot of a heap lies on the lowest ground that it covers, which
        // whoever pours it has measured, so its flat underside never shows.
        internal static float Pile(float3 p,in GroundOp op,double east,float y,double north)
        {
            sincos(Heap,out float sine,out float cosine);
            if(op.fine)
            {
                float rough=Clods(east/.5,y/.5f,north/.5,.035f);
                if(op.form==GroundForm.Lump)
                {
                    float square=lengthsq(op.run);
                    return length(p-op.run*(square>1e-6f?saturate(dot(p,op.run)/square):0))-op.radius+rough;
                }
                float aside=Beside(p,op,out float up,out float even);
                float face=op.form==GroundForm.Pad ? max(up*even,max(0,aside-op.crest)*sine+up*cosine+rough*saturate((aside-op.crest)*4)) :
                    (sqrt(aside*aside+op.crest*op.crest)-op.crest)*sine+up*cosine+rough;
                float pile=max(face,-up-op.radius*(sine/cosine)-Bury);
                return op.Retained?max(pile,op.Behind(p)):pile;
            }
            var q=p-op.run*Foot(p,op,-op.run.y,sine,cosine,0,1);
            float slope=sqrt(lengthsq(q.xz)+Blunt*op.radius*op.radius)*sine+q.y*cosine;
            return max(slope+Clods(east/.6,y/.6f,north/.6,.16f)+Clods(east/.23,y/.23f,north/.23,.05f),
                -p.y-op.radius*(sine/cosine)-Bury);
        }

        internal const float Blunt=.03f, Bury=.15f;

        // The list that holds this point and the part of it that counts here.
        bool Find(double east,float y,double north,out int at,out int end,out bool open)
        {
            at=end=0;
            open=false;
            if(blocks.Length==0) return false;
            var block=int3((int)Math.Floor(east/Block),(int)floor(y/Block),(int)Math.Floor(north/Block));
            var b=block-origin;
            if(any(b<0) || any(b>=size)) return false;
            var list=blocks[(b.y*size.z+b.z)*size.x+b.x];
            at=list.x;
            end=at+list.y;
            if(list.z<0) return list.y>0;
            const int fine=Split/Block;
            var cell=clamp(int3((int)((east-block.x*(double)Block)*fine),(int)((y-block.y*Block)*fine),(int)((north-block.z*(double)Block)*fine)),0,Split-1);
            int born=voids[list.z+(cell.y*Split+cell.z)*Split+cell.x];
            open=born>0;
            if(open) at+=born-1;
            return true;
        }

        bool Changed(int3 b)
        {
            if(any(b<0) || any(b>=size)) return false;
            var list=blocks[(b.y*size.z+b.z)*size.x+b.x];
            return list.y>0 || list.z>=0;
        }

        // Whether any stroke can matter within reach of a place.
        internal bool Bare(double east,float y,double north,float reach)
        {
            if(pit.active && y+reach>=pit.low+RimePit.Bed && pit.Cut(east,pit.low+RimePit.Landing,north,pit.low+LifeLake.Hall)<=reach*1.6f) return false;
            if(tube.active && tube.Smooth(tube.Local(east,y,north))<=reach*1.1f+LavaTube.Rough) return false;
            if(blocks.Length==0) return true;
            var low=int3((int)Math.Floor((east-reach)/Block),(int)floor((y-reach)/Block),(int)Math.Floor((north-reach)/Block))-origin;
            var high=int3((int)Math.Floor((east+reach)/Block),(int)floor((y+reach)/Block),(int)Math.Floor((north+reach)/Block))-origin;
            for(int j=low.y;j<=high.y;j++)
            for(int k=low.z;k<=high.z;k++)
            for(int i=low.x;i<=high.x;i++)
                if(Changed(int3(i,j,k))) return false;
            return true;
        }

        // The rounded lip can turn solid ground into air outside the brush.
        internal static bool CanCut(float cut,bool fine) => cut<(fine?Melt:0);

        internal static float AfterCut(float distance,float cut,bool fine)
        {
            float next=max(distance,-cut);
            if(!fine || cut>=Melt) return next;
            float near=max(0,Melt-abs(distance+cut))/Melt;
            return next+near*near*Melt*.25f*saturate(1-cut/Melt);
        }

        // Only the round Soil Hose pass tears up clods. Called on near
        // surface triangles already marked as bordering a cut.
        internal bool HoseLip(double east,float y,double north)
        {
            if(!Find(east,y,north,out int at,out int end,out _)) return false;
            var c=At(east,north);
            var grain=new Grain();
            for(int i=at;i<end;i++)
            {
                var op=ops[ids[i]];
                if(op.kind!=GroundKind.Dig || op.form!=GroundForm.Round || op.filter!=Matter.Soil) continue;
                var p=float3((float)(east-op.x),y-op.y,(float)(north-op.z));
                if(abs(Limited(p,op,east,y,north,c,false,ref grain))<.16f) return true;
            }
            return false;
        }

        public Sample Evaluate(double east,float y,double north,in Column c)
        {
            var s=new Sample { distance=(y-c.height)*c.steep, touch=1e3f };
            if(pit.active)
            {
                s.touch=pit.Cut(east,y,north,c.height);
                s.distance=max(s.distance,-s.touch);
            }
            if(tube.active)
            {
                float cut=tube.Cut(east,y,north);
                s.touch=min(s.touch,cut);
                s.distance=max(s.distance,-cut);
            }
            if(!Find(east,y,north,out int at,out int end,out bool open)) return s;
            if(open) { s.distance=Clear; s.touch=0; }
            var grain=new Grain();
            for(int i=at;i<end;i++)
            {
                var op=ops[ids[i]];
                if(op.live && bare) continue;
                if(rest) op.settle=1;
                var p=float3((float)(east-op.x),y-op.y,(float)(north-op.z));
                float bound=Box(p,op);
                if(op.kind==GroundKind.Fill)
                {
                    float d=bound>.6f?bound:Pile(p,op,east,y,north);
                    s.touch=min(s.touch,d);
                    if(op.fine && d<Swell)
                    {
                        float now=Pour(d,s.distance,p,op);
                        if(now<=0 && s.distance>0) s.fill=ids[i]+1;
                        s.distance=now;
                        continue;
                    }
                    if(d>=s.distance) continue;
                    if(d<=0 && s.distance>0) s.fill=ids[i]+1;
                    s.distance=d;
                    continue;
                }
                float cut=bound>.6f?bound:Cut(p,op,east,y,north,c,s.spoil,ref grain);
                float next=AfterCut(s.distance,cut,op.fine);
                if(op.filter!=Matter.Air && cut<.6f)
                {
                    float edge=Boundary(op.filter,east,y,north,c,s.spoil,lodes);
                    next=max(s.distance,min(next,-edge));
                    cut=max(cut,edge);
                }
                s.touch=min(s.touch,cut);
                s.rim=max(s.rim,1-cut/.32f);
                if(-cut>s.distance && cut<0) s.fill=0;
                s.distance=next;
            }
            return s;
        }

        public float Distance(double east,float y,double north) => Evaluate(east,y,north,At(east,north)).distance;

        // The caller has just found the surface here, so the value is close to
        // zero and one more sample per axis is enough.
        public float3 Gradient(double east,float y,double north,float here,float e) =>
            normalizesafe(float3(Distance(east+e,y,north)-here,Distance(east,y+e,north)-here,Distance(east,y,north+e)-here),float3(0,1,0));

        // The highest solid surface in a column, which is what a landing leg,
        // an animal or a root meets first.
        public float Top(double east,double north)
        {
            var c=At(east,north);
            var b=int3((int)Math.Floor(east/Block),size.y-1,(int)Math.Floor(north/Block))-int3(origin.x,0,origin.z);
            bool mouth=pit.active && pit.Cut(east,c.height,north,c.height)<0;
            float intact=mouth?pit.Bottom(east,north):c.height;
            // Down through the fallen roof or into the mouth, sample by sample.
            bool shaft=tube.active && tube.Cut(east,c.height,north)<.004f;
            if(blocks.Length==0 && !shaft) return intact;
            while(b.y>=0 && !Changed(b)) b.y--;
            if(b.y<0 && !shaft) return intact;
            float y=(b.y<0?c.height:max(c.height,(origin.y+b.y+1)*Block))+.2f, low=b.y<0?c.height:origin.y*Block;
            if(mouth) low=min(low,pit.low+RimePit.Bed-.1f);
            if(shaft) low=min(low,tube.floor+tube.low.y);
            for(int i=0;i<2000 && y>low;i++)
            {
                b.y=(int)floor(y/Block)-origin.y;
                if(!mouth && !shaft && !Changed(b))
                {
                    // Plain air or plain rock. Cross it in one step.
                    float bed=(b.y+origin.y)*Block;
                    if(y<=c.height) return y;
                    if(c.height>=bed) return c.height;
                    y=bed-.001f;
                    continue;
                }
                var s=Evaluate(east,y,north,c);
                float d=min(Near,s.distance);
                // Where nothing was cut, the answer is the turf to the last bit.
                if(d<=.004f) return s.touch>.2f && abs(y-c.height)<.01f?c.height:y-d;
                y-=max(.6f*d,.01f);
            }
            return y;
        }

        // Share of open sky, by the narrowest gap along each ray. Six rays lie
        // almost flat and carry the daylight that a tunnel mouth lets in.
        public float Sky(double east,float y,double north)
        {
            float sum=0, total=0;
            for(int i=0;i<13;i++)
            {
                float3 d=float3(0,1,0);
                if(i>0)
                {
                    sincos(i*PI/3+(i>6?.82f:.3f),out float s,out float k);
                    d=i>6?float3(.985f*k,.17f,.985f*s):float3(.77f*k,.64f,.77f*s);
                }
                float weight=(.12f+d.y)*(i>6?.5f:1);
                total+=weight;
                float t=.18f, open=1;
                for(int step=0;step<14 && t<15 && open>.03f;step++)
                {
                    // Beyond this a block may know nothing of its neighbour.
                    float gap=min(Near,Distance(east+d.x*t,y+d.y*t,north+d.z*t));
                    // Inside a pit made of many bites the distance never exceeds
                    // one bite, so a wide cone would find the open pit narrow.
                    open=min(open,saturate(gap/min(t*.42f,.4f)));
                    t+=max(gap*.9f,.15f+.14f*t);
                }
                sum+=weight*open;
            }
            return sum/total;
        }

        // How close a new stroke comes to the surface of one terrain square.
        float Lid(double east,double north,in GroundOp op)
        {
            float near=1e3f;
            for(int a=0;a<=2;a++)
            for(int b=0;b<=2;b++)
            {
                double px=east+a*2, pz=north+b*2;
                var c=At(px,pz);
                var p=float3((float)(px-op.x),c.height-op.y,(float)(pz-op.z));
                float bound=Box(p,op);
                var grain=new Grain();
                near=min(near,bound>.6f?bound:op.kind==GroundKind.Fill?Pile(p,op,px,c.height,pz):
                    min(Cut(p,op,px,c.height,pz,c,false,ref grain),Cut(p,op,px,c.height,pz,c,true,ref grain)));
            }
            return near;
        }

        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        internal struct Lids : IJob
        {
            [ReadOnly] internal GroundField field;
            internal GroundOp op;
            internal NativeArray<float> near;
            public void Execute()
            {
                int wide=field.side-1;
                for(int n=0;n<near.Length;n++) near[n]=field.Lid((field.x+n%wide)*(double)Spacing,(field.z+n/wide)*(double)Spacing,op);
            }
        }

        // Whether the surface itself has moved here. A heap can start just
        // above the turf that it buries.
        internal bool Moved(double east,double north,out bool still)
        {
            var c=At(east,north);
            float touch=Evaluate(east,c.height,north,c).touch, shift=abs(Top(east,north)-c.height);
            still=touch>.4f && shift<.004f;
            return touch<.12f || shift>.10f;
        }

        // One question from the main thread, answered by the compiled code that
        // the meshes use. The managed version is some thirty times slower.
        [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
        struct Question : IJob
        {
            [ReadOnly] internal GroundField field;
            internal Query kind;
            internal double x, z;
            internal float y;
            internal NativeArray<float> answer;
            public void Execute()
            {
                answer[0]=kind switch
                {
                    Query.Top=>field.Top(x,z),
                    Query.Gap=>field.Distance(x,y,z),
                    _=>field.Sky(x,y,z)
                };
            }
        }

        internal enum Query { Top, Sky, Gap }

        internal float Ask(Query kind,double x,double z,float y=0)
        {
            using var answer=new NativeArray<float>(1,Allocator.TempJob);
            new Question { field=this, kind=kind, x=x, y=y, z=z, answer=answer }.Run();
            return answer[0];
        }

        public void Dispose()
        {
            if(ops.IsCreated) ops.Dispose();
            if(lodes.IsCreated) lodes.Dispose();
            if(ids.IsCreated) ids.Dispose();
            if(blocks.IsCreated) blocks.Dispose();
            if(voids.IsCreated) voids.Dispose();
            if(nodes.IsCreated) nodes.Dispose();
            if(scars.IsCreated) scars.Dispose();
        }
    }
}
