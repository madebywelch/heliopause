using RootSite=System.ValueTuple<int,int,int>;
using Change=Heliopause.CrewPlants.Change;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal static class KeepnutPair
    {
        internal static System.Func<int,IEnumerable<RootSite>,IEnumerable<RootSite>,KeepnutCrop> Plan=PocketbillFood.Plan;
        internal static bool Arrived=true;
    }

    public sealed partial class FloraField
    {
        // Store only the current harvest. Seed and lattice address reconstruct
        // the original lineage even when a patch has been compacted or unloaded.
        internal const int MaxTakes=4096;
        internal Dictionary<(int,int,int),Change> takes => history.takes;
        int harvestYear;

        internal static uint NutPoint((int x,int z,int site) root,out double east,out double north)
        {
            uint lineage=RootOffset(0,1,root.x,root.z,root.site,ShrubRows,ShrubSide/(float)ShrubRows,
                out _,out float u,out float v);
            east=root.x*(double)ShrubSide+u;
            north=root.z*(double)ShrubSide+v;
            return lineage;
        }

        // A fern starts at half height. A woody seedling starts below the knee.
        // Early height depends only on age so the host can check a distant lift.
        static float ShrubScale(in FloraEcology life) =>
            SmoothStep(.13f+1.5f*life.Age,life.Scale,InverseLerp(.06f,.16f,life.Age));

        static bool Liftable(in FloraEcology life,float size) =>
            life.Stage is FloraStage.Sprout or FloraStage.Juvenile &&
            ShrubScale(life)*size*Keepnut.Height(Keepnut.Grown)<=Keepnut.Height(0);

        bool Liftable(Change plug,double clock) =>
            Liftable(FloraEcology.At(in lines[plug.line],plug.Lineage,0,0,0,clock),plug.size);

        bool WildLift(ref Change plug)
        {
            var root=(plug.x,plug.z,plug.site-Change.ShrubTag);
            int year=NutYear,age=NutAge(root,year);
            if(age<0 || age>=2) return false;
            var plant=Nuts(plug.x,plug.z,year).plants[root];
            var initial=FloraEcology.At(in lines[plant.line],plant.lineageSite,1,plant.water,plant.humus);
            plant.ecology=new FloraEcology(initial,age);
            if(!Liftable(plant.ecology,plant.adultScale)) return false;
            Injure(ref plant,new Patch{x=plug.x,z=plug.z},ShrubSide,1,LifeClock.Now);
            if(plant.harm.Dead) return false;

            // Translate the annual age into the donor's cycling clock once.
            // Start just past the wrap so rounding cannot produce an old stem.
            plug.bitten=(1d+plant.ecology.Age-initial.Age+1e-12)*initial.LifetimeSeconds;
            plug.line=plant.line;
            plug.size=plant.adultScale;
            return true;
        }

        // One feeding area is one fern patch. Only the clock and root addresses
        // survive streaming. Rebuild the same cohorts on Continue and late join.
        sealed class NutStand
        {
            internal readonly Dictionary<RootSite,int> born=new();
            internal readonly List<RootSite> gaps=new();
            internal readonly Dictionary<RootSite,Specimen> plants=new();
            internal KeepnutCrop crop;
            internal int year;

            internal int Age(RootSite root) => born.TryGetValue(root,out int first)?year-first:-1;

            internal void Replay(int through)
            {
                var mature=new List<RootSite>();
                var plan=KeepnutPair.Plan;
                // Only the last crop escapes Replay. Earlier years finish
                // sprouting before the planner reuses their storage.
                bool pocketbills=plan==PocketbillFood.Plan;
                PocketbillFood.Planner planner=null;
                for(year=FirstYear;year<=through;year++)
                {
                    if(gaps.Count==0 || born.Count==0 || plan==null) year=through;
                    mature.Clear();
                    foreach(var root in born.Keys)
                        if(Age(root)>=2) mature.Add(root);
                    mature.Sort();
                    if(year<through && mature.Count==0) continue;
                    if(pocketbills)
                    {
                        if(!PocketbillFood.CanFeed(mature.Count,year))
                        {
                            if(year<through) continue;
                            crop=new KeepnutCrop();
                            break;
                        }
                        planner??=new PocketbillFood.Planner();
                        crop=planner.Plan(year,mature,gaps);
                    }
                    else crop=plan?.Invoke(year,mature,gaps) ?? new KeepnutCrop();
                    if(year==through) break;
                    // Only a failed fern establishment can leave a gap. Remove
                    // it at the first successful Greenup, even for later years.
                    foreach(var root in crop.Sprouts(year+1d,gaps.Contains))
                        if(gaps.Remove(root)) born.Add(root,year+1);
                }
            }
        }

        static int FirstYear => (int)System.Math.Floor(LifeClock.Year(0,0));
        static int NutYear => (int)System.Math.Floor(LifeClock.Year(0,LifeClock.Now));
        readonly Dictionary<(int,int),NutStand> nutStands=new();

        readonly List<(int,int)> disturbedStands=new();

        // Fauna and remote harvests can cache stands outside the visible ring.
        // Apply the shrub patch bounds to those addresses too.
        void DisturbNuts(double east,double north,Vector2 reach)
        {
            if(nutStands.Count==0) return;
            if(!float.IsFinite(reach.x) || !float.IsFinite(reach.y))
            {
                nutStands.Clear();
                return;
            }
            const float half=ShrubSide*.5f;
            double circumference=2*System.Math.PI*OceanWorld.Radius;
            disturbedStands.Clear();
            foreach(var (x,z) in nutStands.Keys)
            {
                if(System.Math.Abs(east-(x+.5)*ShrubSide)>half+reach.x) continue;
                double dz=System.Math.IEEERemainder(north-(z+.5)*ShrubSide,circumference);
                if(System.Math.Abs(dz)<=half+reach.y) disturbedStands.Add((x,z));
            }
            foreach(var key in disturbedStands) nutStands.Remove(key);
        }

        // Keep census scratch state separate from the visible ring.
        Patch nutProbe;
        NutStand Nuts(int x,int z,int year)
        {
            if(nutStands.TryGetValue((x,z),out var stand) && stand.year==year) return stand;
            var layer=layers[1];
            // Bound distant queries without making the next growth tick
            // replay the harvest history of shrubs still in the ring.
            if(nutStands.Count>=2*layer.patches.Length)
            {
                disturbedStands.Clear();
                foreach(var (i,j) in nutStands.Keys)
                {
                    var patch=layer.At(i,j);
                    if(patch.x!=i || patch.z!=j) disturbedStands.Add((i,j));
                }
                foreach(var key in disturbedStands) nutStands.Remove(key);
            }
            stand=new NutStand();
            nutProbe??=new Patch{layer=layer,first=layer.patches.Length*ShrubRows*ShrubRows};
            Grow(nutProbe,x,z,1,layer,census:stand);
            stand.Replay(year);
            nutStands[(x,z)]=stand;
            return stand;
        }

        internal KeepnutCrop NutCrop(int x,int z,int year) =>
            KeepnutPair.Arrived && world==0 && year>=FirstYear ? Nuts(x,z,year).crop : null;

        // True when NutCrop answers without a census.
        internal bool NutCropCached(int x,int z,int year) =>
            !KeepnutPair.Arrived || world!=0 || year<FirstYear ||
            nutStands.TryGetValue((x,z),out var stand) && stand.year==year;

        internal int NutAge(RootSite root,int year) =>
            KeepnutPair.Arrived && world==0 && year>=FirstYear ? Nuts(root.Item1,root.Item2,year).Age(root) : -1;

        static bool NutGround(double east,double north,out float y,out Vector3 normal)
        {
            // TryLand uses the same triangle split outside the terrain ring.
            bool land=OceanWorld.TryLand(east,north,out float deck,out normal);
            y=deck+LandingGear.Feet[0].y;
            return land && y>=-.03f && normal.y>.73f;
        }

        internal float CropLeft(int x,int z,int site,int year)
        {
            int half=Keepnut.Half(seed,year);
            int left=harvestYear==year && takes.ContainsKey((x,z,site))?half:2*half;
            return (left-(NutCrop(x,z,year)?.TakenBy((x,z,site),LifeClock.Now)??0))/200f;
        }

        internal bool RememberTake(Change take)
        {
            if(takes.Count>0 && take.time<harvestYear) return false;
            if(take.time!=harvestYear)
            {
                takes.Clear();
                harvestYear=(int)take.time;
            }
            return takes.Count<MaxTakes && takes.TryAdd(take.Donor,take);
        }

        static bool Bearing(in Specimen plant) => plant.shrub!=0 && !plant.harm.Dead && !plant.buried &&
            plant.ecology.Stage==FloraStage.Mature;

        bool Available(Change request,double year) => request.time==System.Math.Floor(year) &&
            LifeClock.SeasonOf(year,out _)==LifeSeason.Thinning &&
            (harvestYear!=request.time || takes.Count<MaxTakes && !takes.ContainsKey(request.Donor));

        internal bool Pick(Change request,out int count)
        {
            count=0;
            if(!KeepnutPair.Arrived || !Foraging || world!=0 || request.seed!=seed || request.kind!=Change.Nuts ||
                !Available(request,LifeClock.Year(0,LifeClock.Now))) return false;
            var patch=layers[1].At(request.x,request.z);
            bool loaded=patch.x==request.x && patch.z==request.z;
            if(loaded)
            {
                int i=0;
                while(i<patch.count && patch.plants[i].site!=request.site) i++;
                if(i==patch.count || !Bearing(patch.plants[i])) return false;
            }
            else
            {
                Specimen plant;
                if(shrubBeds.TryGetValue((request.x,request.z,request.site+Change.ShrubTag),out var donor))
                {
                    var plug=sedges[donor];
                    NutPoint(request.Donor,out double e,out double n);
                    if(!plug.Rooted(LifeClock.Now) || !NutGround(e,n,out float y,out var normal)) return false;
                    plant=PlugPlant(plug,request.site,(float)(e-request.x*(double)ShrubSide),
                        (float)(n-request.z*(double)ShrubSide),e,n,y,normal);
                    plant.ecology=FloraEcology.At(in lines[plant.line],plant.lineageSite,1,plant.water,plant.humus,
                        plug.ShrubClock(LifeClock.Now));
                    if(!Bearing(plant)) return false;
                }
                else
                {
                    var stand=Nuts(request.x,request.z,(int)request.time);
                    if(stand.Age(request.Donor)<2) return false;
                    plant=stand.plants[request.Donor];
                    plant.ecology=FloraEcology.At(in lines[plant.line],plant.lineageSite,1,plant.water,plant.humus);
                }
                Injure(ref plant,new Patch{x=request.x,z=request.z},ShrubSide,1,LifeClock.Now);
                if(plant.harm.Dead) return false;
            }
            if(!RememberTake(request)) return false;
            count=Keepnut.Half(seed,harvestYear);
            if(loaded) patch.nextGrowth=0;
            return true;
        }

        internal bool AimNuts(double e,double n,out Change request,out string hint)
        {
            request=default;
            hint=null;
            if(!KeepnutPair.Arrived || !Foraging || world!=0 || InHand(out _)) return false;
            double year=LifeClock.Year(0,LifeClock.Now);
            int x=(int)System.Math.Floor(e/ShrubSide),z=(int)System.Math.Floor(n/ShrubSide);
            double best=1;
            for(int j=z-1;j<=z+1;j++)
            for(int i=x-1;i<=x+1;i++)
            {
                var patch=layers[1].At(i,j);
                if(patch.x!=i || patch.z!=j) continue;
                for(int k=0;k<patch.count;k++)
                {
                    ref var plant=ref patch.plants[k];
                    if(!Bearing(plant)) continue;
                    double dx=e-i*(double)ShrubSide-plant.root.x,dz=n-j*(double)ShrubSide-plant.root.z;
                    if(dx*dx+dz*dz>=best) continue;
                    var move=new Change {kind=Change.Nuts,seed=seed,x=i,z=j,site=plant.site,time=System.Math.Floor(year)};
                    if(!Available(move,year)) continue;
                    best=dx*dx+dz*dz;
                    request=move;
                }
            }
            if(request.kind!=Change.Nuts) return false;
            hint=$"E   Gather {Keepnut.Half(seed,(int)year)} Keepnuts     Half stays for Pocketbills";
            return true;
        }

        internal void BagNuts(int count)
        {
            int received=game.Pack.Store.Put(Inventory.Tool.Keepnut,count,-1,Inventory.BeltSize);
            game.CrewNotice(received==count?$"Gathered {count} Keepnuts":$"Pack full. Gathered {received} of {count} Keepnuts");
        }
    }

    // Rebuild one feeding area's history from the same mature roots on each
    // peer. Fauna supplies presence at the scheduled instant and final cache
    // destinations. No camera time, mutable random stream or tick ledger.
    internal sealed class KeepnutCrop
    {
        internal readonly struct Trip
        {
            internal readonly RootSite source;
            internal readonly uint seed,lineage;
            internal readonly int year,ordinal;
            internal readonly double when;

            internal Trip(RootSite source,int year,int ordinal,double when)
            {
                this.source=source;
                this.year=year;
                this.ordinal=ordinal;
                this.when=when;
                seed=OceanWorld.Seed(0);
                lineage=FloraField.NutPoint(source,out _,out _);
            }
        }

        internal readonly struct Cache
        {
            internal readonly Trip trip;
            internal readonly RootSite final;
            internal readonly double recovered;

            internal Cache(Trip trip,RootSite final)
            {
                this.trip=trip;
                this.final=final;
                // A design rate, not a species measurement. Seven in eight
                // return during Hard. Only the final intact burial matters.
                float draw=OceanWorld.Hash(unchecked(trip.seed^trip.lineage^
                    (uint)trip.year*0x9e3779b9u^(uint)trip.ordinal*0x85ebca6bu));
                recovered=draw>=.875f?double.PositiveInfinity:
                    LifeClock.At(0,trip.year+LifeClock.Opening(LifeSeason.Hard)+draw/(.875*6));
            }
        }

        internal readonly List<Trip> eaten=new();
        internal readonly List<Cache> buried=new();
        readonly Dictionary<RootSite,List<double>> debits=new();
        internal int Taken(RootSite site) => debits.TryGetValue(site,out var times)?times.Count:0;
        internal int TakenBy(RootSite site,double now)
        {
            if(!debits.TryGetValue(site,out var times)) return 0;
            int at=times.BinarySearch(now);
            return at<0?~at:at+1;
        }

        // Three trips to eat before the fourth can bury. In a poor year
        // a shrub's last two nuts can join the next shrub's first two.
        internal KeepnutCrop(int year,IEnumerable<RootSite> mature,System.Func<Trip,bool> present,
            System.Func<Trip,RootSite?> destination,System.Func<RootSite,bool> vacant)
        {
            if(OceanWorld.World!=0) return;
            Fill(year,new List<RootSite>(new SortedSet<RootSite>(mature)),present,destination,vacant,new HashSet<RootSite>());
        }

        internal KeepnutCrop() {}

        internal void Reset()
        {
            eaten.Clear();
            buried.Clear();
            foreach(var times in debits.Values) times.Clear();
        }

        internal void Fill(int year,List<RootSite> roots,System.Func<Trip,bool> present,
            System.Func<Trip,RootSite?> destination,System.Func<RootSite,bool> vacant,HashSet<RootSite> claimed)
        {
            int half=Keepnut.Half(OceanWorld.Seed(0),year),total=half*roots.Count;
            int slot=0,food=0;
            double opening=LifeClock.At(0,year+LifeClock.Opening(LifeSeason.Thinning));
            foreach(var root in roots)
            for(int ordinal=0;ordinal<half;ordinal++)
            {
                double when=opening+LifeClock.SeasonSeconds*(slot++ + .5)/total;
                var trip=new Trip(root,year,ordinal,when);
                if(!present(trip)) continue;
                if(food<3)
                {
                    eaten.Add(trip);
                    food++;
                }
                else
                {
                    food=0;
                    if(destination(trip) is not RootSite site || roots.BinarySearch(site)>=0 ||
                        !vacant(site) || !claimed.Add(site)) continue;
                    buried.Add(new Cache(trip,site));
                }
                if(!debits.TryGetValue(root,out var times)) debits[root]=times=new();
                times.Add(when);
            }
        }

        // A pure set for patch reconstruction, never append a second plant
        // when the same Greenup is visited twice.
        internal IEnumerable<RootSite> Sprouts(double year,System.Func<RootSite,bool> stillFree)
        {
            if(LifeClock.SeasonOf(year,out _)!=LifeSeason.Greenup) yield break;
            foreach(var cache in buried)
                if(double.IsPositiveInfinity(cache.recovered) && System.Math.Floor(year)==cache.trip.year+1 &&
                    stillFree(cache.final)) yield return cache.final;
        }
    }

    // Keepnut, the nut shrub at the sunny edge of Vesper's Tidewillow woods. Many
    // stems from one foot, broad leaves along the shoots and at their tips, nuts in
    // pairs, as in common hazel (Corylus avellana). Each age has a skeleton of its own, and
    // all three resolutions hang on the same one, so no tip moves between them.
    // The leaves and nuts of a season come from Life and are posed by Keepnut in
    // Flora.shader.
    internal static class Keepnut
    {
        // Poor mast is shared by the whole wood. Budget one year in four.
        internal static int Half(uint seed,int year) =>
            OceanWorld.Hash(seed^unchecked((uint)year*0x9e3779b9u))<.25f?50:100;

        internal const int Forms=3, Ages=3, Grown=2;
        // Same as Burial of Rainfern in FloraField, whose places it takes.
        internal const float Soil=.068f;
        // What Keepnut and Margin in Flora.shader read from the texture coordinate.
        const int LeafPart=6, NutPart=7;
        // Species in the joint. Below the fern, so a boot does not press it flat.
        const float Kind=.75f;
        const float Wood=-.5f;

        static readonly Color Bark=new(.35f,.29f,.24f,0), Shoot=new(.37f,.36f,.24f,0),
            Deep=new(.20f,.33f,.13f), Light=new(.37f,.53f,.20f), Husk=new(.47f,.59f,.25f),
            Old=new(.56f,.44f,.15f);

        // Fringe is the sheltered outer band of Habitat's canopy. Leave
        // three of four fern sites there to keep the thicket mixed.
        internal static bool Site(int world,float soil,float mean,float fringe,uint site) =>
            world==0 && Edge(soil,mean,fringe) && (site&3)==0;

        internal static bool Edge(float soil,float mean,float fringe) => soil>.45f && mean>4 && fringe>.25f;

        // Year is the fraction of LifeClock's year, crop the share of the pairs that
        // nobody has taken. Nuts swell from Birth on and split as Thinning begins.
        // Leaves turn at its end and are gone early in Hard. The second number runs
        // from 0, in bud, over 1, in leaf, to 2, bare again. An empty vector means a
        // plant in a gallery, so the first number never is quite zero.
        internal static Vector4 Life(float year,float crop,float harm)
        {
            float swell=.6f*Ramp(.20f,.56f,year)+.4f*Ramp(.61f,.69f,year);
            float leaves=InverseLerp(0,.13f,year)+InverseLerp(.76f,.92f,year);
            return new Vector4(Max(.001f,swell),harm,leaves,crop*(1-Ramp(.80f,.87f,year)));
        }

        static float Ramp(float from,float to,float x) => SmoothStep(0,1,InverseLerp(from,to,x));
        static Vector3 Ray(float a) => new(Cos(a),0,Sin(a));

        // 1926 triangles, 135 and 18 when grown.
        internal static Mesh Build(int form,int age,int lod) => new Body(form,age,lod).Finish();

        // Height above the soil in metres.
        internal static float Height(int age) => age switch { 0=>.5f, 1=>1.35f, _=>2.6f };

        readonly struct Limb
        {
            internal readonly Vector3 foot,knee,top;
            internal readonly float radius,phase,parent,fork;
            internal readonly bool nuts;

            // Fork is where a twig leaves its shoot, zero for a shoot itself.
            internal Limb(Vector3 foot,Vector3 knee,Vector3 top,float radius,float phase,float parent,bool nuts,float fork=0) =>
                (this.foot,this.knee,this.top,this.radius,this.phase,this.parent,this.nuts,this.fork)=(foot,knee,top,radius,phase,parent,nuts,fork);

            internal bool Main => parent<0;
            internal Vector3 At(float t) => (1-t)*(1-t)*foot+2*t*(1-t)*knee+t*t*top;
            internal Vector3 Way(float t) => ((1-t)*(knee-foot)+t*(top-knee)).normalized;
            // Squared weights of stem and shoot, see Bend in Flora.shader.
            internal Vector3 Joint(float t) => Main ? new(t*t,0,phase) : new(parent*parent,Lerp(fork*fork,1,t*t),phase);
            // Where a shoot leaves the stem, on the straight pieces that are drawn.
            internal Vector3 Join(float t,int steps)
            {
                float j=Min(Floor(t*steps),steps-1);
                return Vector3.Lerp(At(j/steps),At((j+1)/steps),t*steps-j);
            }
        }

        const int Steps=3;

        static List<Limb> Skeleton(int form,int age)
        {
            var random=new System.Random(733+form+17*age);
            float Draw(float a,float b) => a+(b-a)*(float)random.NextDouble();
            float height=Height(age);
            int stems=age switch { 0=>3, 1=>6, _=>9 }, shoots=age switch { 0=>1, 1=>3, _=>4 };
            var limbs=new List<Limb>();
            float girth=age switch { 0=>.007f, 1=>.016f, _=>.034f };
            for(int i=0;i<stems;i++)
            {
                // The oldest stand steep in the middle, the younger lean out between them.
                float rank=i/(stems-1f), a=form*1.3f+i*2.4f+Draw(-.25f,.25f);
                var o=Ray(a);
                float reach=height*(.12f+.56f*Sqrt(rank))*Draw(.85f,1.12f), tall=height*(1-.42f*rank*rank)*Draw(.88f,1);
                var foot=o*(height*(.012f+.035f*rank))+Vector3.up*(Soil-.05f);
                var top=o*reach+Ray(a+1.6f)*(height*Draw(-.06f,.06f))+Vector3.up*(Soil+tall);
                var knee=o*(reach*Draw(.26f,.52f))+Ray(a+1.6f)*(height*Draw(-.10f,.10f))+Vector3.up*(Soil+tall*.52f);
                float phase=Repeat(.618f*i+.13f*form,1);
                var stem=new Limb(foot,knee,top,girth*Lerp(1,.72f,rank)*Draw(.9f,1.1f),phase,-1,age>0 && i%3!=1);
                limbs.Add(stem);
                for(int k=0;k<shoots;k++)
                {
                    float t=shoots==1 ? .55f : Lerp(.36f,.88f,(k+Draw(-.18f,.18f))/(shoots-1f));
                    // Turn about the stem, never back into the middle of the shrub.
                    var way=stem.Way(t);
                    float round=(k%2==0 ? 1 : -1)*Draw(.55f,1.35f);
                    var side=Vector3.ProjectOnPlane(Ray(a+round),way).normalized;
                    var root=stem.Join(t,Steps);
                    float length=height*Lerp(.30f,.15f,t)*Draw(.85f,1.25f);
                    var tip=root+(way*.62f+side*.78f)*length+Vector3.up*(length*.12f);
                    limbs.Add(new Limb(root,root+(way*.25f+side*.50f)*length,tip,stem.radius*Lerp(.52f,.30f,t),phase,t,
                        age>0 && (k+i)%3==0));
                }
            }
            return limbs;
        }

        sealed class Body
        {
            readonly List<Vector3> points=new(), normals=new();
            readonly List<Color> colors=new();
            readonly List<Vector4> blades=new(), joints=new(), tissue=new(), crowns=new();
            readonly List<int> faces=new();
            readonly float height;
            readonly string name;
            int buds,leaves;

            int Point(Vector3 p,Vector3 n,Color c,float x,float y,float flex,Vector3 joint,Vector3 margin,float spare,float blade)
            {
                // Light falls in from above and the side, the middle stays dim.
                var q=new Vector3(p.x/(.62f*height),(p.y-Soil-.55f*height)/(.55f*height),p.z/(.62f*height));
                float shelter=.62f*Clamp01(1.05f-q.magnitude)+.22f*Clamp01(-.4f-q.y);
                var outward=new Vector3(q.x,Max(.05f,q.y+.35f),q.z).normalized;
                points.Add(p); normals.Add(n); colors.Add(c);
                blades.Add(new Vector4(x,y,flex,160));
                joints.Add(new Vector4(joint.x,joint.y,joint.z,Kind));
                tissue.Add(new Vector4(margin.x,margin.y,margin.z,spare));
                crowns.Add(new Vector4(Min(.75f,shelter),outward.x,outward.z,blade));
                return points.Count-1;
            }

            void Face(int a,int b,int c)
            {
                bool turned=Vector3.Dot(Vector3.Cross(points[b]-points[a],points[c]-points[a]),normals[a]+normals[b]+normals[c])<0;
                faces.Add(a); faces.Add(turned ? c : b); faces.Add(turned ? b : c);
            }

            internal Body(int form,int age,int lod)
            {
                name=$"Keepnut {form}.{age}.{lod}";
                height=Height(age);
                var random=new System.Random(977+form+31*age);
                // Twigs draw apart, so every resolution turns its leaves alike.
                var twigs=new System.Random(1409+form+31*age);
                foreach(var limb in Skeleton(form,age))
                {
                    float turn=6.283f*(float)random.NextDouble(), size=Lerp(.72f,1,age/2f)*Lerp(.88f,1.14f,(float)random.NextDouble());
                    if(lod==0)
                    {
                        Tube(limb,limb.Main ? 4 : 3,limb.Main ? Steps : 1);
                        Tuft(limb,turn,size,7);
                        Along(limb,turn+1,size,limb.Main ? 8 : 5,buds%3==0);
                        if(!limb.Main && age>0)
                        {
                            var twig=Twig(limb,twigs);
                            Tube(twig,3,1);
                            Tuft(twig,turn+2,size,4);
                        }
                        if(limb.nuts) Pair(limb,turn);
                    }
                    // Stay under even the four-frond Rainfern's 200 and 20
                    // triangles. Beyond 50 m merge adjacent tips on six stems.
                    else if(lod==1 || limb.Main && (age!=Grown || buds%3!=1))
                    {
                        Splinter(limb);
                        Tassel(limb,turn,lod==1 ? size : size*2.4f);
                    }
                    buds++;
                }
            }

            void Tube(Limb limb,int sides,int steps)
            {
                var u=Vector3.Cross(limb.Way(0),Vector3.right+.2f*Vector3.forward).normalized;
                int start=points.Count;
                for(int j=0;j<=steps;j++)
                {
                    float t=j/(float)steps;
                    var way=limb.Way(t);
                    var v=Vector3.Cross(way,u).normalized;
                    u=Vector3.Cross(v,way);
                    // A shoot or twig ends in a point, which saves half its triangles.
                    float r=limb.radius*(!limb.Main && j==steps ? 0 : Lerp(1,.32f,t))*(limb.Main && j==0 ? 1.45f : 1);
                    var tint=(limb.Main ? Color.Lerp(Bark,Shoot,.7f*t*t) : Color.Lerp(Bark,Shoot,.35f+.65f*t))*(limb.Main && j==0 ? .72f : 1);
                    tint.a=0;
                    for(int i=0;i<sides;i++)
                    {
                        float a=i*2*PI/sides;
                        var d=u*Cos(a)+v*Sin(a);
                        Point(limb.At(t)+d*r,d,tint,a,t,0,limb.Joint(t),d*r,0,Wood);
                    }
                }
                for(int j=0;j<steps;j++)
                for(int i=0;i<sides;i++)
                {
                    int a=start+j*sides+i, b=start+j*sides+(i+1)%sides;
                    Face(a,b,a+sides);
                    if(limb.Main) Face(b,b+sides,a+sides);
                }
            }

            // One long triangle for a stem seen from afar.
            void Splinter(Limb limb)
            {
                var way=limb.top-limb.foot;
                var side=Vector3.Cross(way,limb.Main ? new Vector3(way.x,0,way.z) : Vector3.up).normalized;
                // Halfway between facing out and facing along the shrub. Flat to the outside,
                // the stems at both sides would be edge-on and only appear close up.
                if(limb.Main) side=(side+Vector3.Cross(way,side).normalized).normalized;
                side*=limb.radius*(limb.Main ? 2.2f : 1.25f);
                // Its light is that of a round stem, brightest on the outer side.
                var n=(limb.top-new Vector3(limb.foot.x,limb.top.y,limb.foot.z)).normalized;
                int a=Point(limb.foot-side,n,Bark,0,0,0,limb.Joint(0),-side,0,Wood);
                Point(limb.foot+side,n,Bark,1,0,0,limb.Joint(0),side,0,Wood);
                Point(limb.top,n,Shoot,.5f,1,0,limb.Joint(1),Vector3.zero,0,Wood);
                Face(a,a+1,a+2);
            }

            static Limb Twig(Limb shoot,System.Random random)
            {
                float t=Lerp(.4f,.6f,(float)random.NextDouble());
                var way=shoot.Way(t);
                var side=Vector3.ProjectOnPlane(Ray(6.283f*(float)random.NextDouble()),way).normalized;
                var root=shoot.Join(t,1);
                float length=(shoot.top-shoot.foot).magnitude*Lerp(.5f,.75f,(float)random.NextDouble());
                var tip=root+(way*.55f+side*.80f)*length+Vector3.up*(length*.15f);
                return new Limb(root,root+(way*.30f+side*.45f)*length,tip,shoot.radius*.6f,shoot.phase,shoot.parent,false,t);
            }

            // Leaves in a rosette: the young stand up in the middle, the old hang over.
            void Tuft(Limb limb,float turn,float size,int count)
            {
                var axis=(limb.Way(1)+Vector3.up*.55f).normalized;
                var u=Vector3.Cross(axis,Vector3.right+.1f*Vector3.forward).normalized;
                var v=Vector3.Cross(axis,u);
                for(int i=0;i<count;i++)
                {
                    float q=(i+.5f)/count, a=turn+i*2.39996f;
                    var level=u*Cos(a)+v*Sin(a);
                    float rise=Lerp(.86f,-.20f,q);
                    Leaf(limb.top-axis*(.055f*size*q),(level*Sqrt(1-rise*rise)+axis*rise).normalized,
                        Vector3.Cross(axis,level).normalized,axis,.20f*size*Lerp(.74f,1.10f,q),Lerp(.08f,.30f,q),
                        limb.Joint(1),Rank(),Color.Lerp(Deep,Light,.15f+.35f*(1-q)),Color.Lerp(Deep,Light,.55f+.45f*(1-q)));
                }
            }

            // Single leaves up the limb. The lowest may be an old one that has yellowed and hangs.
            void Along(Limb limb,float turn,float size,int count,bool old)
            {
                for(int i=0;i<count;i++)
                {
                    float t=Lerp(limb.Main ? .42f : .25f,.9f,(i+.5f)/count), a=turn+i*2.39996f;
                    var along=limb.Way(t);
                    var u=Vector3.Cross(along,Vector3.right+.2f*Vector3.forward).normalized;
                    var level=u*Cos(a)+Vector3.Cross(along,u)*Sin(a);
                    var way=(level*.85f+along*.45f+Vector3.up*.15f).normalized;
                    bool yellow=old && i==0;
                    // The first in the order of names, so the old leaf is also the first to fall.
                    float blade=yellow ? 1.06f : Rank();
                    Leaf(limb.Join(t,limb.Main ? Steps : 1),way,Vector3.Cross(way,Vector3.up).normalized,Vector3.up,
                        .21f*size*Lerp(1.1f,.9f,t),yellow ? .55f : .25f,limb.Joint(t),blade,
                        yellow ? Old*.8f : Color.Lerp(Deep,Light,.1f+.3f*t),yellow ? Old : Color.Lerp(Deep,Light,.4f+.4f*t));
                }
            }

            // The fraction names the leaf. It orders unfolding, turning and falling.
            float Rank() => 1.06f+.88f*Repeat(.618034f*leaves++,1);

            // A kite of two triangles, bent where it is broadest, and Margin in
            // Flora.shader cuts the leaf out of it.
            void Leaf(Vector3 root,Vector3 way,Vector3 across,Vector3 sky,float length,float droop,Vector3 joint,float blade,Color low,Color high)
            {
                const float corner=1.5f, foot=2*LeafPart+.01f;
                float wide=corner*length*.35f;
                var mid=root+way*(length*.55f);
                var tip=root+way*length-Vector3.up*(length*droop);
                low.a=high.a=1;
                var up=Vector3.Cross(mid-root,across).normalized;
                if(Vector3.Dot(up,sky+way*.01f)<0) up=-up;
                var over=Vector3.Cross(tip-mid,across).normalized;
                if(Vector3.Dot(over,up)<0) over=-over;
                var middle=((up+over)*.5f).normalized;
                int b=Point(root,up,low,0,foot,0,joint,Vector3.zero,0,blade);
                for(int k=-1;k<=1;k+=2)
                    Point(mid+across*(k*wide),(middle-across*(k*.6f)).normalized,Color.Lerp(low,high,.6f),
                        k*corner,foot+.49f,.005f,joint,across*(k*wide),0,blade);
                Point(tip,over,high,0,foot+.98f,.018f,joint,Vector3.zero,0,blade);
                Face(b,b+1,b+2);
                Face(b+1,b+3,b+2);
            }

            // Two broad wedges for all leaves of a limb, one at the tip and one below it.
            void Tassel(Limb limb,float turn,float size)
            {
                size*=1.9f;
                for(int i=0;i<2;i++)
                {
                    float t=i==0 ? 1 : .7f;
                    var at=limb.At(t);
                    var joint=limb.Joint(t);
                    var level=Ray(turn+i*PI);
                    var across=Vector3.Cross(Vector3.up,level)*(.13f*size);
                    // One stands like the young leaves, the other hangs like the old.
                    var root=at-level*(.03f*size)+Vector3.up*(i==0 ? -.03f*size : .03f*size);
                    var end=at+level*(.17f*size)+Vector3.up*(i==0 ? .13f*size : -.12f*size);
                    var n=(Vector3.up*(i==0 ? .8f : 1)+level*(i==0 ? -.6f : .7f)).normalized;
                    float blade=1.06f+.88f*Repeat(.618034f*(2*buds+i),1);
                    var tint=Color.Lerp(Deep,Light,.50f); tint.a=1;
                    // KeepBough in Flora.shader cuts a sprig of leaves out of the wedge.
                    int b=Point(root,n,tint,5,2*LeafPart+.01f,0,joint,Vector3.zero,0,blade);
                    for(int k=-1;k<=1;k+=2)
                        Point(end+across*k,n,tint,5+k,2*LeafPart+.99f,.018f,joint,across*k,0,blade);
                    Face(b,b+1,b+2);
                }
            }

            // Each nut is a square that the shader turns to the eye and cuts out, husk,
            // split and all. The corners lie in the margin, the radius in the spare slot.
            void Pair(Limb limb,float turn)
            {
                float radius=.027f, blade=1.06f+.88f*Repeat(.618034f*buds,1);
                for(int i=0;i<2;i++)
                {
                    var o=Ray(turn+.4f+i*PI);
                    var at=limb.top+o*(radius*1.06f)-Vector3.up*(radius*(1.75f+.35f*i));
                    int first=points.Count;
                    for(int c=0;c<4;c++)
                    {
                        float x=(c&1)==0 ? -1 : 1, y=c<2 ? 0 : 1;
                        Point(at,Vector3.up,Husk,x,2*NutPart+.01f+.98f*y,.012f,limb.Joint(1),Vector3.zero,radius,blade);
                    }
                    faces.AddRange(new[]{first,first+2,first+3,first,first+3,first+1});
                }
            }

            internal Mesh Finish()
            {
                var mesh=new Mesh{name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
                mesh.SetUVs(0,blades); mesh.SetUVs(1,joints); mesh.SetUVs(2,tissue); mesh.SetUVs(3,crowns);
                mesh.SetTriangles(faces,0);
                // Include the largest deflection under wind and jet wash.
                var bounds=mesh.bounds;
                bounds.Expand(.8f);
                mesh.bounds=bounds;
                return mesh;
            }
        }
    }
}
