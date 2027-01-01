using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Heliopause.OceanWorld;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // A main body with the country of small showings around it, as miners use
    // the word. Its centre lies on the planet sphere, so no pole or date line
    // cuts it.
    sealed class Camp
    {
        internal Matter ore;
        internal double x, z;
        internal double3 centre;
        internal float reach;
        internal uint seed;
        internal Lode[] mains;
    }

    // What lies under every square metre of every world. A pure function of
    // seed and place, so nothing is stored until somebody has taken it out.
    // Every draw comes from integer hashes, the same on every machine.
    [AutoStaticsCleanup]
    public static partial class Strata
    {
        const double CampSide=8192;
        const int Cell=128, Widest=270;
        static double Around(int world) => 2*Math.PI*RadiusOf(world);
        // Whole cells fit around the planet. A vein can cross the date line.
        static int Girdle(int world) => (int)(Around(world)/Cell+.5);
        static double Pitch(int world) => Around(world)/Girdle(world);

        [NoAutoStaticsCleanup] static readonly Dictionary<(int world,ulong seed,int x,int z),Lode?> found=new();
        [NoAutoStaticsCleanup] static readonly Dictionary<(int world,ulong seed,int3 cell),Camp[]> camps=new();
        // Tiles are built on other threads and ask for the same ground. The lock is
        // held for one cell at a time, so that nobody waits long.
        [NoAutoStaticsCleanup] static readonly object gate=new();
        [NoAutoStaticsCleanup] static Camp[] close=Array.Empty<Camp>();
        [NoAutoStaticsCleanup] static readonly List<Lode> aimed=new();
        [NoAutoStaticsCleanup] static (int world,ulong seed,int3 cell) gathered=(-1,0,default);

        internal static float Draw(ref uint state)
        {
            state^=state<<13;
            state^=state>>17;
            state^=state<<5;
            return (state>>8)*(1f/16777216);
        }

        internal static uint Hash(uint a,uint b)
        {
            unchecked
            {
                uint h=a+b*2654435769u;
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                h^=h>>16;
                return h==0?1:h;
            }
        }

        static double3 OnSphere(int world,double east,double north)
        {
            double size=RadiusOf(world), r=size*Math.Cos(east/size);
            return new(size*Math.Sin(east/size),r*Math.Cos(north/size),r*Math.Sin(north/size));
        }

        // How good a body is, from its own hash and from nothing else. This is
        // the half of the field that a server can later key with a secret. The
        // rest only says what anybody on the spot can see.
        static float Assay(Matter ore,uint seed)
        {
            uint state=Hash(seed,0x5a17c9e3u);
            float draw=Draw(ref state), run=Draw(ref state);
            if(ore==Matter.Diamond) return draw<.25f?.4f+.8f*run:0;
            return .35f+.95f*draw*draw;
        }

        static float Between(float2 range,ref uint state) => lerp(range.x,range.y,Draw(ref state));

        // The lowest or the highest ground within the outline of a body.
        static float Level(int world,in Lode lode,bool high)
        {
            float level=IntactHeight(world,lode.x,lode.z,0);
            for(int i=0;i<16;i++)
            {
                var way=float2(cos(i*.785398f),sin(i*.785398f))*lode.half*(i<8?.62f:1.12f);
                float y=IntactHeight(world,lode.x+way.x,lode.z+way.y,0);
                level=high?max(level,y):min(level,y);
            }
            return level;
        }

        // A body that was meant to stay below can still come out in a gully.
        // Then the land shows it like any other.
        static bool Bared(int world,in Lode lode)
        {
            lode.Axes(out var along,out var dip);
            var crown=lode.Crown();
            // Only the upper edge of a long bed can come near the land.
            bool wide=lode.reach>200;
            int n=wide?max(10,(int)(lode.reach/120)):3;
            for(int i=-n;i<=n;i++)
            for(int j=0;j<(wide?1:lode.form==Form.Sheet?3:2);j++)
            {
                float u=.92f*i/n;
                var p=along*(u*lode.reach);
                if(lode.form==Form.Sheet)
                {
                    p+=dip*(lode.down*(j==0?-.96f*sqrt(1-u*u):j==1?-.4f:.2f));
                    p-=lode.normal*lode.Across(p,out _);
                    p.y+=lode.half;
                }
                else p=(p+dip*(lode.down*(j==0?0:.5f*u)))*.9f+crown*sqrt(1-u*u);
                if(lode.y+p.y>IntactHeight(world,lode.x+p.x,lode.z+p.z,0)-3) return true;
            }
            return false;
        }

        // The sand sea lies over the rock. Nothing stands out of a dune.
        public static bool Sanded(int world,double x,double z) => SandAt(world,x,z).share>.3f;

        // Set one body in the ground. The body comes first and the land cuts
        // it: most of it stays below, and what stands out is its tip.
        static Lode Set(int world,double x,double z,Matter ore,bool main,bool exposed,uint seed)
        {
            ref readonly var row=ref Ore.Of(ore);
            uint state=Hash(seed,(uint)ore);
            var lode=new Lode { x=x, z=z, ore=ore, form=main?row.Main:row.Small, wave=row.Wave, rise=row.Rise,
                seed=Draw(ref state), show=1, rich=Assay(ore,seed) };
            // Resistant ribs of schist stand above the softer host rock.
            if(ore==Matter.Graphite && Regional(world)) lode.rise=1.1f;
            lode.half=Between(main?row.MainHalf:row.Half,ref state);
            lode.reach=Between(main?row.MainReach:row.Length,ref state);
            lode.down=main?Between(row.MainDown,ref state):lode.reach*(.9f+1.1f*Draw(ref state));
            // A small body must not reach farther than Near looks for it.
            if(!main) lode.down=min(lode.down,125);
            float strike=2*PI*Draw(ref state), dip=radians(Between(row.Dip,ref state)), sunk=Draw(ref state);
            exposed&=!Sanded(world,x,z);
            lode.y=IntactHeight(world,x,z,0);
            lode.normal=float3(sin(dip)*cos(strike),cos(dip),sin(dip)*sin(strike));
            if(lode.form==Form.Sheet)
            {
                lode.Axes(out _,out var fall);
                // Follow the dip from the outcrop to the middle of the sheet.
                var run=fall*(exposed?lode.down*(.30f+.35f*sunk):lode.down);
                lode.x+=run.x;
                lode.y+=run.y-(exposed?0:main?20+130*sunk:4+36*sunk);
                lode.z+=run.z;
            }
            else if(lode.form==Form.Pod)
            {
                // Stocks under a volcano stand upright. Sea floor lenses have
                // been folded, and lumps of metal lie as they fell.
                bool stock=ore is Matter.Copper or Matter.Tin;
                if(stock) { lode.normal=float3(0,1,0); lode.down=lode.reach; }
                if(ore==Matter.Meteorite) { lode.half=lode.reach*.8f; lode.down=lode.reach; }
                // Hot water bleached the roof of a stock as far as 150 m.
                lode.wave=stock?150:ore==Matter.Meteorite?1:main?6:2.5f;
                var crown=lode.Crown();
                float cover=main?10+290*sunk:4+20*sunk;
                // The uneven rim can take a fifth off the top. Leave enough above it.
                lode.x-=crown.x;
                lode.y-=ore==Matter.Meteorite?(exposed?lode.half*.45f*sunk:lode.half*1.4f+3.5f):crown.y*(exposed?.45f+.32f*sunk:1)+(exposed?0:cover);
                lode.z-=crown.z;
                if(stock && !exposed && cover<150) return lode;
            }
            else if(lode.form==Form.Pipe)
            {
                lode.reach=lode.half*1.3f;
                lode.wave=2+.05f*lode.half;
                lode.y=exposed?Level(world,lode,true)+1:Level(world,lode,false)-(main?15+60*sunk:4+16*sunk);
            }
            else lode.down=lode.half*2;
            if(!exposed && (ore==Matter.Meteorite || !Bared(world,lode))) lode.show=0;
            return lode;
        }

        internal static Lode[] Mains(int world,Camp camp)
        {
            lock(gate) return camp.mains??=Lay(world,camp);
        }

        static Lode[] Lay(int world,Camp camp)
        {
            ref readonly var row=ref Ore.Of(camp.ore);
            uint state=Hash(camp.seed,77);
            bool exposed=Draw(ref state)<row.Seen;
            if(row.MainHalf.y<=0 || row.Main==Form.Blanket && (!exposed || SandAt(world,camp.x,camp.z).share>0)) return Array.Empty<Lode>();
            var body=Set(world,camp.x,camp.z,camp.ore,true,exposed,camp.seed);
            if(camp.ore!=Matter.Chromite) return new[]{body};
            // Crystals settled in layer after layer on the floor of one magma
            // chamber. The metal of the platinum group lies well above them.
            var layers=new List<Lode> { body };
            bool noble=Draw(ref state)<.80f*Ore.Recipe(world,Matter.Platinum);
            int bands=1+(int)(3*Draw(ref state));
            float above=0;
            for(int i=1;i<=bands;i++)
            {
                bool metal=i==bands;
                if(metal && !noble) break;
                above+=metal?55+90*Draw(ref state):6+34*Draw(ref state);
                var next=body;
                if(metal)
                {
                    next.ore=Matter.Platinum;
                    next.half=Between(Ore.Of(Matter.Platinum).MainHalf,ref state);
                    next.rise=Ore.Of(Matter.Platinum).Rise;
                    next.rich=Assay(Matter.Platinum,Hash(camp.seed,9));
                }
                else next.half*=.5f+.7f*Draw(ref state);
                next.x+=above*body.normal.x;
                next.y+=above*body.normal.y;
                next.z+=above*body.normal.z;
                if(!exposed) next.show=Bared(world,next)?1:0;
                layers.Add(next);
            }
            return layers.ToArray();
        }

        // One candidate for each ore in each cube of an 8 km lattice. The ground
        // cuts the cubes, which leaves one for every 67 square kilometres.
        internal static Camp[] In(int world,int3 cell)
        {
            var key=(world,GroundKey(world),cell);
            lock(gate) if(camps.TryGetValue(key,out var list)) return list;
            var made=new List<Camp>();
            uint id=Hash(unchecked((uint)cell.x*1597334677u+(uint)cell.y*3812015801u+(uint)cell.z*2798796415u),Seed(world));
            foreach(ref readonly var row in Ore.Table.AsSpan())
            {
                if(row.Chance<=0) continue;
                uint seed=Hash(id,(uint)row.Matter), state=seed;
                if(Draw(ref state)>=row.Chance*Ore.Recipe(world,row.Matter)) continue;
                var p=((double3)cell+double3(Draw(ref state),Draw(ref state),Draw(ref state)))*CampSide;
                double r=length(p), size=RadiusOf(world);
                if(Math.Abs(r-size)>CampSide*.5) continue;
                double x=Math.Round(100*size*Math.Asin(p.x/r))*.01, z=Math.Round(100*size*Math.Atan2(p.z,p.y))*.01;
                var cause=Causes(world,x,z);
                if(cause.Height<1 || Draw(ref state)>=Ore.Drive(row.Matter,cause)) continue;
                made.Add(new Camp { ore=row.Matter, x=x, z=z, centre=OnSphere(world,x,z), reach=row.Reach, seed=seed });
            }
            lock(gate)
            {
                // Another thread may have been here first. Its camps already have bodies.
                if(camps.TryGetValue(key,out var list)) return list;
                if(camps.Count>32768) camps.Clear();
                camps.Add(key,list=made.ToArray());
                return list;
            }
        }

        // Every camp whose country can include this place.
        internal static Camp[] Camps(int world,double x,double z)
        {
            var cell=(int3)floor(OnSphere(world,x,z)/CampSide);
            var key=(world,GroundKey(world),cell);
            lock(gate) if(gathered.Equals(key)) return close;
            var around=new List<Camp>();
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            for(int k=-1;k<=1;k++)
            {
                var c=cell+int3(i,j,k);
                double r=length(((double3)c+.5)*CampSide);
                if(Math.Abs(r-RadiusOf(world))<CampSide*1.37) around.AddRange(In(world,c));
            }
            var all=around.ToArray();
            lock(gate) (gathered,close)=(key,all);
            return all;
        }

        // Metals part with distance from the heat. Copper stays by the stock,
        // zinc and lead travel farther, and silver and gold go to the rim.
        static Matter Zone(int world,Matter ore,float r,float draw)
        {
            if(ore!=Matter.Copper || r<.45f) return ore;
            var zone=r<.75f?Matter.Zinc:draw<.6f?Matter.Silver:Matter.Gold;
            return Ore.Recipe(world,zone)>0?zone:Matter.Copper;
        }

        internal static bool Regional(int world) => world==0 && ReliefMap.Revision>=4 && Highland(world);

        // Small beds between the great camps. Iron bands and carbon-rich
        // schists follow the folded basement. Rifting and volcanic heat
        // favour copper stringers. Silica fills fractures in either rock.
        // Rates per square kilometre of exposed country, before erosion.
        static Matter Stringer(in Cause land,float pick)
        {
            float basement=max(land.Shield,land.Fold);
            float heat=max(land.Rift,land.Volcanic);
            if((pick-=10*basement)<0) return Matter.Iron;
            // Contact metamorphism can also cook carbonaceous basin
            // sediments along a hot rift, away from the fold belt.
            float schist=max(land.Fold,land.Basin*land.Rift);
            if((pick-=3*schist)<0) return Matter.Graphite;
            if((pick-=3*heat)<0) return Matter.Copper;
            if(pick<2*max(basement,heat)) return Matter.Quartz;
            return Matter.Air;
        }

        // At most one small body in each 128 m square. Those that reach the
        // surface get as many buried ones beside them, and reefs twice as many.
        static Lode? Find(int world,int i,int j)
        {
            int girdle=Girdle(world);
            j=(int)(((long)j%girdle+girdle)%girdle);
            if(j>girdle/2) j-=girdle;
            var key=(world,GroundKey(world),i,j);
            lock(gate) if(found.TryGetValue(key,out var known)) return known;
            Lode? lode=null;
            uint seed=Hash(SiteSeed(world,i,j),0x51ed270bu), state=seed;
            double pitch=Pitch(world), x=(i+.15+.7*Draw(ref state))*Cell, z=(j+.15+.7*Draw(ref state))*pitch;
            float area=(float)(Cell*pitch/1e6);
            float pick=Draw(ref state), draw=Draw(ref state), show=Draw(ref state);
            var ore=Matter.Air;
            float sum=0;
            var p=OnSphere(world,x,z);
            foreach(var camp in Camps(world,x,z))
            {
                float r=(float)length(p-camp.centre)/camp.reach;
                if(r>=1) continue;
                // Showings crowd toward the main body, so a trail of them leads in.
                sum+=2*Ore.Of(camp.ore).Showings*area*2*(1-r*r);
                if(pick>=sum) continue;
                ore=Zone(world,camp.ore,r,draw);
                break;
            }
            bool shown=show<.5f;
            if(ore==Matter.Air && pick<sum+.35f)
            {
                float reefs=3*2*area, stray=2*.7f*area;
                float reef=reefs*Ore.Recipe(world,Matter.Quartz);
                if(pick<sum+reef)
                {
                    if(draw<Ore.Drive(Matter.Quartz,Causes(world,x,z))) ore=Matter.Quartz;
                    shown=show<1f/3;
                }
                else if(pick<sum+reef+stray) ore=Ore.Common(world,draw);
                if(Ore.Recipe(world,ore)<=0) ore=Matter.Air;
            }
            if(ore==Matter.Air && Regional(world))
            {
                float rate=Draw(ref state)/area;
                if(rate<18 && IntactHeight(world,x,z,0)>1 && !Sanded(world,x,z))
                {
                    ore=Stringer(Causes(world,x,z),rate);
                    shown=true;
                }
            }
            // Weathered ground lies at the surface or nowhere.
            if(ore!=Matter.Air && Ore.Of(ore).Small==Form.Blanket && (!shown || SandAt(world,x,z).share>0)) ore=Matter.Air;
            if(ore!=Matter.Air && IntactHeight(world,x,z,0)>.6f) lode=Set(world,x,z,ore,false,shown,seed);
            lock(gate)
            {
                if(found.Count>32768) found.Clear();
                found[key]=lode;
            }
            return lode;
        }

        // Two surveyed windows into carbon-rich beds metamorphosed in Vesper's
        // fold belt. Use the normal small-sheet recipe and assay. Publish both
        // together so terrain workers see the same rock as the pulse and tool.
        static volatile Lode[] bay;
        // Missing in earlier saves, where the same sheets shed only flakes.
        internal static volatile bool StandingSchist;
        internal static bool BaySchist
        {
            get => bay!=null;
            set
            {
                static Lode Schist(int x,int z) => Set(0,x,z,Matter.Graphite,false,true,SiteSeed(0,x,z));
                bay=value && ReliefMap.Revision is 2 or 3
                    ? new[]{Schist(-49972+112,37708+592),Schist(-49608-120,26348+680)}
                    : null;
            }
        }

        // Sort runs synchronously, but terrain workers can sort alongside the scanner.
        [ThreadStatic] static (double x,double z) sortOrigin;
        [NoAutoStaticsCleanup] static readonly Comparison<Lode> byDistance=CompareDistance;

        static int CompareDistance(Lode a,Lode b)
        {
            var (x,z)=sortOrigin;
            double ax=a.x-x, az=a.z-z, bx=b.x-x, bz=b.z-z;
            return (ax*ax+az*az).CompareTo(bx*bx+bz*bz);
        }

        public static void Near(int world,double x,double z,float range,List<Lode> results)
        {
            Gather(world,x,z,range,results);
            if(results.Count<2) return;
            sortOrigin=(x,z);
            results.Sort(byDistance);
        }

        // A plant needs the strongest outcrop, independent of distance order.
        internal static void Gather(int world,double x,double z,float range,List<Lode> results)
        {
            results.Clear();
            double around=Around(world);
            // Apply to the copy, since cached bodies can outlive a journey.
            bool ribs=world==0 && StandingSchist && ReliefMap.Revision is 2 or 3;
            void Offer(Lode lode)
            {
                if(ribs && lode.ore==Matter.Graphite) lode.rise=1.1f;
                lode.z+=around*Math.Round((z-lode.z)/around);
                double dx=lode.x-x, dz=lode.z-z, reach=range+lode.Girth;
                if(dx*dx+dz*dz<reach*reach) results.Add(lode);
            }
            if(world==0 && bay is {} beds)
                foreach(var bed in beds) Offer(bed);
            int n=(int)Math.Ceiling((range+Widest)/Cell);
            int i=(int)Math.Floor(x/Cell), j=(int)Math.Floor(z/Pitch(world));
            for(int a=i-n;a<=i+n;a++)
            for(int b=j-n;b<=j+n;b++)
                if(Find(world,a,b) is Lode lode) Offer(lode);
            foreach(var camp in Camps(world,x,z))
                foreach(var body in Mains(world,camp)) Offer(body);
        }

        internal static float2 Layers(int world,double east,double north)
        {
            // Mining samples the triangle underfoot, including the depth of
            // soil over the rock. The continuous height alone can miss a vein.
            float2 Node(double x,double z)
            {
                float H(int i,int j) => IntactHeight(world,x+i*Spacing,z+j*Spacing,0);
                float h=H(0,0);
                var normal=new UnityEngine.Vector3(H(-1,0)-H(1,0),2*Spacing,H(0,-1)-H(0,1)).normalized;
                return new float2(h,Strata.Soil(world,x,z,h,normal));
            }
            double x=Math.Floor(east/Spacing)*Spacing, z=Math.Floor(north/Spacing)*Spacing;
            float u=(float)((east-x)/Spacing), v=(float)((north-z)/Spacing);
            var b=Node(x+Spacing,z);
            var c=Node(x,z+Spacing);
            float2 ground;
            if(u+v<=1)
            {
                var a=Node(x,z);
                ground=a+u*(b-a)+v*(c-a);
            }
            else
            {
                var d=Node(x+Spacing,z+Spacing);
                ground=d+(u-1)*(d-c)+(v-1)*(d-b);
            }
            return ground;
        }

        // Depth of the loose layer at one lattice corner. Hollows collect it
        // and steep or scoured ground has lost it. A dune is sand all the way.
        internal static float Soil(int world,double east,double north,float height,Vector3 normal)
        {
            const float dune=12;
            float capacity=Substrate(world,east,north,height,normal).x;
            float patch=Noise(PointOn(world,east/RadiusOf(world),north/RadiusOf(world))*.037f+(Vector3)Domain(world)*.0013f);
            return lerp(.12f+(.25f+1.15f*capacity*capacity)*(.45f+1.1f*patch),dune,SandAt(world,east,north).loose);
        }

        // Running water and surf leave heavy grains on the bedrock where they
        // slow down: along the shore, and on the floor of any valley, however
        // high it lies. The ground around tells, so this needs no river map.
        internal static float Placer(int world,double x,double z,float height)
        {
            float low=height, mean=0;
            const int around=12;
            for(int i=0;i<around;i++)
            {
                sincos(i*2*PI/around,out float s,out float k);
                float reach=(i&1)==0?130:380, h=IntactHeight(world,x+reach*k,z+reach*s,30);
                low=min(low,h);
                mean+=h/around;
            }
            float valley=smoothstep(4,14,mean-height)*(1-smoothstep(3,12,height-low));
            float carried=max(valley,1-smoothstep(5,16,height));
            if(carried<=0) return 0;
            float trap=Noise(PointOn(world,x/RadiusOf(world),z/RadiusOf(world))*.021f+(Vector3)Domain(world)*.0021f);
            return saturate((trap-.52f)*4)*carried;
        }

        // Surf throws the heavy black grains to the storm line and leaves them.
        // One streak for each few kilometres of shore. Mirrors Lodes.hlsl.
        internal static float Sand(int world,double x,double z,float height)
        {
            if(height>4.6f || height<.1f) return 0;
            var domain=Domain(world);
            var q=PointOn(world,x/RadiusOf(world),z/RadiusOf(world))*domain.w+(Vector3)domain;
            float streak=smoothstep(.57f,.64f,Noise(q*.00042f+new Vector3(7,31,3)));
            return Ore.Recipe(world,Matter.Titanium)*streak*smoothstep(.1f,.5f,height)*(1-smoothstep(1.9f,4.2f,height));
        }

        // Poisoned, stony ground over a body that reaches the surface. Plants
        // thin out along it, which is what a prospector looks for first.
        public static float Outcrop(double x,double z,float height,List<Lode> lodes,bool clearRim=false)
        {
            float mark=0;
            foreach(var lode in lodes)
            {
                if(lode.show<=0) continue;
                var p=float3((float)(x-lode.x),height-.4f-lode.y,(float)(z-lode.z));
                float girth=lode.Girth;
                if(abs(p.x)>girth || abs(p.z)>girth) continue;
                float share, gap=float.PositiveInfinity;
                if(lode.form==Form.Blanket) share=lode.Cover(p.xz);
                else if(lode.form==Form.Sheet)
                {
                    float across=lode.Across(p,out float thickness);
                    if(thickness<.02f) continue;
                    gap=abs(across)-thickness;
                    share=1-smoothstep(thickness+.3f,min(thickness*3+1.5f,thickness+9),abs(across));
                }
                else
                {
                    // Few roots go deeper than a few metres.
                    gap=lode.Gap(p);
                    share=max(1-smoothstep(0,min(lode.wave,12),gap),.55f*(1-smoothstep(0,lode.wave,gap)));
                }
                // Wild undergrowth needs soil even where the mineral is mild.
                // Follow the folded edge of the rock. The root lottery thins
                // and shortens plants through the broken ground beside it.
                if(clearRim && gap<4)
                {
                    if(gap<=1.5f) return 1;
                    mark=max(mark,1-smoothstep(1.5f,4,gap));
                }
                mark=max(mark,share*Ore.Of(lode.ore).Bare);
            }
            return mark;
        }

        // What a hand lens would say about this spot of bare ground, or of the wall
        // of a hole. Rock means the bleached and rusted roof over a stock. It has no
        // ore to assay, and a bank of loose spoil says nothing about what is below.
        // On a dug wall the soil hides a vein, as it does for whoever digs there.
        public static Matter Identify(int world,double x,double z,float height,out float grade)
        {
            Near(world,x,z,2,aimed);
            return Identify(world,x,z,height,aimed,out grade);
        }

        [NoAutoStaticsCleanup] static readonly List<Lode> none=new();

        // The ore that one held cut from this face lays bare, and the way to it.
        // It follows the sight line, as the cut does, or goes straight down when
        // that is shorter. A way of zero is a face that pays at once. The soil
        // cutter leaves ore standing, so soil above it has to go first.
        // Air or spoil on the way ends the search: that ore is gone, or behind a pit.
        internal static Matter Ahead(int world,double3 face,float3 inward,float3 sight,List<Lode> bodies,out float grade,out float3 way)
        {
            grade=0;
            way=default;
            var ore=Matter.Air;
            if(bodies.Count==0) return ore;
            // Far off, whole land is drawn coarser than it lies. Start from its true height.
            float land=GroundLedger.FaceField(world,face.x,face.z).At(face.x,face.z).height;
            if(abs(land-(float)face.y)<.4f && !GroundLedger.Disturbed(world,face.x,face.z)) face.y=land;
            // The depth at which GroundTool.Seam tests a face.
            var start=face+(double3)(inward*.055f);
            float best=GroundTool.Stretch;
            for(int i=0;i<2;i++)
            for(float s=0;s<best;s+=.05f)
            {
                var line=i==0?sight:float3(0,-1,0);
                if(!Held(start+(double3)(line*s),out var found,out float rich)) continue;
                bool solid=true;
                for(float t=s;solid && t>=0;t-=.1f) solid=Solid(start+(double3)(line*t));
                if(solid && Solid(start)) (ore,grade,best,way)=(found,rich,s,line*s);
                break;
            }
            return ore;

            bool Held(double3 p,out Matter found,out float rich)
            {
                var column=GroundLedger.FaceField(world,p.x,p.z).At(p.x,p.z);
                float y=(float)p.y;
                foreach(var body in bodies)
                {
                    var q=float3((float)(p.x-body.x),y-body.y,(float)(p.z-body.z));
                    if(y>column.head && body.form!=Form.Blanket || !body.Holds(q,column.height-y)) continue;
                    (found,rich)=(body.ore,body.Grade(q,column.height-y));
                    return true;
                }
                (found,rich)=(Matter.Air,0);
                return false;
            }

            bool Solid(double3 p)
            {
                var field=GroundLedger.FaceField(world,p.x,p.z);
                var sample=field.Evaluate(p.x,(float)p.y,p.z,field.At(p.x,p.z));
                return !sample.spoil && sample.distance<=.035f;
            }
        }

        // Ore in reach of a cut wins. Beside a narrow seam the lens can also
        // report the nearest verified pulse strike. Never widen the cutter's
        // contact test or report intact ore through a pit or a spoil heap.
        internal static Matter Lens(int world,double3 face,float3 inward,float3 sight,bool rock,out float grade,out float3 way,out float? nearby)
        {
            nearby=null;
            way=default;
            grade=0;
            double x=face.x, z=face.z;
            float height=(float)face.y;
            Near(world,x,z,GroundTool.Stretch,aimed);
            var ore=Matter.Air;
            if(!rock)
            {
                ore=Ahead(world,face,inward,sight,aimed,out grade,out way);
                if(ore!=Matter.Air) return ore;
                // Identify names a vein by its stain, also through soil. Without
                // ore in reach only black sand and a bleached roof are left.
                ore=Identify(world,x,z,height,aimed,out grade);
                if(ore>=Matter.Quartz) ore=Identify(world,x,z,height,none,out grade);
            }
            if(ore!=Matter.Air || !Regional(world) || GroundLedger.Disturbed(x,z)) return ore;
            double best=4.0001; // Two metres squared, allowing for local mesh coordinates.
            foreach(var body in aimed)
            {
                if(body.ore is not (Matter.Iron or Matter.Graphite or Matter.Quartz or Matter.Copper) ||
                    !PulseVeins.Outcrop(world,body,out double east,out double north)) continue;
                double dx=east-x,dz=north-z,d=dx*dx+dz*dz;
                if(d>best || GroundLedger.Disturbed(east,north)) continue;
                float y=IntactHeight(world,east,north,0)-.1f;
                grade=body.Grade(float3((float)(east-body.x),y-body.y,(float)(north-body.z)),.1f);
                ore=body.ore;
                nearby=(float)Math.Sqrt(d);
                best=d;
            }
            return ore;
        }

        // The cutter already surveyed the bodies around its contact point.
        internal static Matter Identify(int world,double x,double z,float height,List<Lode> nearby,out float grade)
        {
            var ore=Matter.Air;
            bool bleached=false;
            grade=0;
            float deep=.1f-(world==World?ImpactField.Sample(x,z):0), roof=float.MaxValue;
            // The wall of a pit or a tunnel lies far below the land above it.
            if(world==World && GroundLedger.TryField(x,z,out var field))
            {
                var column=field.At(x,z);
                if(field.Evaluate(x,height-.1f,z,column).spoil) return ore;
                float under=column.height-height+.1f;
                if(under>.4f) (deep,roof)=(max(deep,under),column.head);
            }
            if(deep<-.15f || Sanded(world,x,z)) return ore;
            deep=max(.1f,deep);
            foreach(var lode in nearby)
            {
                var p=float3((float)(x-lode.x),height-.1f-lode.y,(float)(z-lode.z));
                if(height-.1f>roof && lode.form!=Form.Blanket) continue;
                if(!lode.Holds(p,deep))
                {
                    bleached|=lode.form==Form.Pod && lode.show>0 && lode.Gap(p)<.55f*lode.wave;
                    continue;
                }
                if(Ore.Of(lode.ore).Bare<Ore.Of(ore).Bare && ore!=Matter.Air) continue;
                ore=lode.ore;
                grade=lode.Grade(p,deep);
            }
            if(ore!=Matter.Air) return ore;
            float sand=Sand(world,x,z,height+deep-.1f);
            if(sand>.45f && deep<1+2*sand) { grade=Lode.SandGrade(sand,height); return Matter.Titanium; }
            return bleached?Matter.Rock:Matter.Air;
        }
    }
}
