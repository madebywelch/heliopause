#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static (bool view,bool herd) Surroundings(LandingSite site)
        {
            Outlook((int)site.East,(int)site.North,OceanWorld.Height(site.East,site.North),out bool good);
            found.Clear();
            return (good,Company(site)>=Enough);
        }

        internal static bool Surveyed(int east,int north,out LandingSite site) => Appraise(east,north,out site,out _);
    }

    public static class ReliefChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        public static void Run()
        {
            try
            {
                World=0;
                Check(!Highland(0),"Existing flights default to their original terrain");
                var original=CrewGround.Survey();
                var start=LandingSite.Find(1);
                var oldKey=GroundKey(0);
                var hash=SiteSeed(0,4,7);
                var oldHeight=IntactHeight(0,15824,18600,0);
                ReliefMap.Use(1);
                Check(!start.Valid && GroundKey(0)!=oldKey && SiteSeed(0,4,7)==hash,
                    "Changing terrain expires the berth and physical caches without changing site identity");
                Check(Highland(0),"A fresh exploration starts on the new Vesper");
                var raised=CrewGround.Survey();
                var key=GroundKey(0);
                var landing=LandingSite.Find(1);
                int east=(int)landing.East,north=(int)landing.North;
                var floor=ReliefMap.ValleyFloor(east/32,north/32,32);
                float under=Ground(east,north);
                float firstNode=ReliefMap.Nodes[0].height;
                ReliefMap.Use(2);
                Check(Highland(0) && GroundKey(0)!=key && !landing.Valid && SiteSeed(0,4,7)==hash,
                    "Revision 2 expires revision 1 landing and ground keys");
                Check(ReliefMap.Nodes[0].height!=firstNode && CrewGround.Compare(raised,CrewGround.Survey(),out _,out _)==0,
                    "Revision 2 loads a different bake and crew survey");
                var actual=ReliefMap.Sample(east/32*32,north/32*32,160);
                Check(ReliefMap.ValleyFloor(east/32,north/32,32).Equals(new Vector3(actual.floor,actual.flow,actual.cut)),
                    "The former landing uses the current valley floor");
                Check(Ground(east,north)!=under,"The former landing uses the current ground");
                Profile();
                Landings();
                CheckSurvey();
                var second=CrewGround.Survey();
                float shelf=IntactHeight(0,-49972,37708,0);
                float bay=IntactHeight(0,-49512,37608,0);
                ReliefMap.Use(3);
                Check(IntactHeight(0,-49972,37708,0)==shelf && IntactHeight(0,-49512,37608,0)<0,
                    "Revision 3 keeps the landing and opens the inlet");
                CheckSurvey();
                ReliefMap.Use(4);
                Profile();
                ReliefMap.Use(2);
                Check(IntactHeight(0,-49512,37608,0)==bay && second.AsSpan().SequenceEqual(CrewGround.Survey().AsSpan()),
                    "Revision 2 ground returns bit for bit after the inlet");
                ReliefMap.Use(1);
                Check(landing.Valid && Ground(east,north)==under && ReliefMap.ValleyFloor(east/32,north/32,32).Equals(floor) &&
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(raised.AsSpan()).SequenceEqual(
                        System.Runtime.InteropServices.MemoryMarshal.AsBytes(CrewGround.Survey().AsSpan())),
                    "Revision 1 ground returns bit for bit");
                Check(CrewGround.Compare(raised,original,out _,out _)==0,"Crew rejects a Vesper terrain mismatch");
                for(int i=CrewGround.Samples;i<raised.Length;i++)
                    if(raised[i]!=original[i]) throw new InvalidOperationException($"Changed non-Vesper crew sample {i}");
                Check(CrewGround.Compare(raised,CrewGround.Survey(),out int changed,out _)==-1 && changed==0,
                    "All crew ground samples repeat exactly and other worlds retain every height");
                SetPreviewSeed(0,DefaultSeed(0)^1u);
                Check(!Highland(0),"Alternate seed surveys retain their own ground");
                SetPreviewSeed(0,null);
                Check(Highland(0) && FloraField.TreeRows==7,"The new Vesper preserves the existing tree ID lattice");
                Profile();
                Landings();
                foreach(var seed in new uint[]{1,7,53,194,1307,271828})
                {
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    var at=LandingSite.Find(seed);
                    Debug.Log($"RELIEF seed {seed} landed {at.East},{at.North} deck {at.Deck:F4} in {watch.ElapsedMilliseconds} ms");
                    var next=LandingSite.Find(seed);
                    Check(at.Valid && at.East==next.East && at.North==next.North && at.Deck==next.Deck &&
                        at.Normal.y>.94f && TryGround(at.East,at.North,out float y) &&
                        Math.Abs(y-at.Deck-LandingGear.Feet[0].y)<.13f,$"Launch {seed} finds the same level, dry clearing twice");
                }
                Grove();
                CheckRecords(oldHeight);
                CheckSurvey();
                var host=LandingSite.ForCrew(1u,0);
                var berths=LandingSite.Berths;
                for(int i=0;i<berths.Length;i++)
                {
                    var guest=LandingSite.ForCrew(berths,i);
                    if(!guest.Valid || guest.East!=berths[i].x || guest.North!=berths[i].y ||
                        (i==0 && guest.Deck!=host.Deck)) throw new InvalidOperationException($"Mismatched berth {i}");
                }
                Check(berths.Length==LandingSite.FirstBerths,"Host and guests agree on all four physical landings");
                Check(LandingSite.Extend() && LandingSite.Berths.Length>berths.Length,"Additional crew can find a safe berth");
                double x=host.East,z=host.North;
                Check(FreightRoute.Nearest(0,ref x,ref z),"Crew landing has reachable cargo space");
                var own=Fleet.Chosen;
                try
                {
                    foreach(var ship in ShipType.All)
                    {
                        Fleet.Select(ship);
                        var first=LandingSite.Find(1);
                        Check(first.Valid && first.Normal.y>.94f,$"{ship.Name} can depart on level ground");
                        for(int i=0;i<berths.Length;i++)
                        {
                            var at=LandingSite.ForCrew(berths,i);
                            if(!at.Valid || at.East!=berths[i].x || at.North!=berths[i].y)
                                throw new InvalidOperationException($"{ship.Name} cannot use berth {i}");
                        }
                        Debug.Log($"PASS {ship.Name} fits each crew berth");
                    }
                }
                finally { Fleet.Select(own); }
                ReliefMap.Use(0);
                Check(!ReliefMap.Nodes.IsCreated && System.Runtime.InteropServices.MemoryMarshal.AsBytes(original.AsSpan()).SequenceEqual(
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(CrewGround.Survey().AsSpan())),
                    "Original terrain releases the bake and restores every sampled height bit for bit");
                var restored=LandingSite.Find(1);
                Check(restored.East==start.East && restored.North==start.North && restored.Deck==start.Deck,
                    "Original landing and deck height return unchanged");
                Debug.Log("PASS completed");
            }
            catch(Exception e)
            {
                Debug.LogError("FAIL "+e);
                throw;
            }
            finally { GroundLedger.Release(); ReliefMap.Use(0); }
        }

        static void CheckRecords(float original)
        {
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            string samples=Environment.GetEnvironmentVariable("HELIOPAUSE_OLD_SAVES");
            foreach(var (fixture,ship) in new[]{("Sounder",ShipType.Dray),("Kestrel",ShipType.Kestrel)})
            {
                var dir=Directory.CreateDirectory(Path.Combine(root,ship.Name)).FullName;
                File.Copy(Path.Combine(samples,fixture+".sav"),Path.Combine(dir,"Journey.sav"));
                var store=new JourneyStore(dir);
                var state=store.Latest;
                Check(state?.Terrain==0 && state.Hull==ship && Highland(0),$"{ship.Name} predates revisions and opens without changing the active ground");
                state.Version=13;
                state.Port=new Mooring { East=15824, North=18600, Pose=Quaternion.identity, Deck=original-LandingGear.Feet[0].y };
                state.SurfacePins=new() { new SurfacePinRecord { World=0, Name="Graphite",
                    Latitude=(15824-233)/Radius, Longitude=(18600+163)/Radius, Kind=(int)PlaceKind.Ore, Followed=true } };
                Check(store.Write(state),$"{ship.Name} schema 13 flight saved on the old ore route");
                for(int read=0; read<2; read++)
                {
                    store=new JourneyStore(dir);
                    state=store.Latest;
                    Check(state is { Terrain:0, Version:JourneyRecord.Schema } && state.Port.East==15824 && state.Port.North==18600 &&
                        state.SurfacePins is { Count:1 } && Math.Abs(state.SurfacePins[0].Latitude*Radius-15591)<.001 &&
                        state.SurfacePins[0].Followed && store.Write(state),$"{ship.Name} keeps the old mooring and ore pin after rewrite {read+1}");
                }
            }
            using(new ReliefMap.OriginalSurvey(true))
            {
                Check(!Highland(0) && IntactHeight(0,15824,18600,0)==original,"Old save migrations sample original terrain");
            }
            Check(Highland(0) && IntactHeight(0,15824,18600,0)<0,"The same old mooring is submerged on new terrain");
        }

        static void CheckSurvey()
        {
            var vessel=Fleet.Chosen;
            try
            {
                Fleet.Select(ShipType.Swift);
                var start=LandingSite.Find(LandingSite.First);
                Check(start.Valid && start.Finds.Length==3,"The first Swift lands beside a surveyed route");
                void Dig(Matter kind,double east,double north)
                {
                    float y=IntactHeight(0,east,north,0);
                    GroundLedger.Warm(east,north);
                    float volume=0;
                    for(int i=0;i<4;i++)
                    {
                        var cut=GroundJudge.Now(0,new GroundChange(GroundKind.Dig,east,y-.35-i*.64,north,default,.78f,0));
                        if(cut.best==kind) volume+=cut.ore;
                    }
                    Check(y>0 && volume>.05f,$"{kind} at the survey site yields {volume:F3} cubic metres");
                }
                var routes=ReliefMap.Revision>=2
                    ? new[]{(-49972,37708,14,24),(-49608,26348,20,42)}
                    : new[]{(-20640,-64364,0,30),(7460,46996,-18,36),(-35940,-44488,24,18)};
                foreach(var (east,north,xIron,zIron) in routes)
                {
                    Check(LandingSite.Surveyed(east,north,out var site) && site.Finds.Length==3,
                        $"Swift can reach the surveyed ore from {east},{north}");
                    Dig(Matter.Iron,east+xIron,north+zIron);
                    foreach(var (name,x,z) in site.Finds) Dig(Enum.Parse<Matter>(name),east+x,north+z);
                }
            }
            finally { GroundLedger.Reset(); Fleet.Select(vessel); }
        }

        // Sample actual soil and actual slopes around a dry launch on the
        // production planting lattice. Dry room is needed for the ramp too.
        static void Grove()
        {
            var site=LandingSite.Find(1);
            int trees=0,edge=0,dry=0;
            for(int i=-40;i<40;i++)
            for(int j=-40;j<40;j++)
            {
                double x=site.East+i*Spacing,n=site.North+j*Spacing;
                if(!TryLand(x,n,out float deck,out var normal)) continue;
                dry++;
                float y=deck+LandingGear.Feet[0].y;
                var bed=Habitat.Sample(x,n,y,normal);
                float growth=bed.Abundance(0);
                if(!float.IsFinite(growth) || growth<0 || growth>1 || bed.Ground!=y)
                    throw new InvalidOperationException($"Invalid habitat at {x},{n}");
                if(bed.Suitable(0) && growth>.5f) trees++;
                if(bed.Fringe>.05f && bed.Suitable(1)) edge++;
            }
            Check(trees>0 && edge>0,$"Vesper seed 1 has {trees} strong tree sites and {edge} shrub edges on {dry} dry lattice points");
            Check(!Habitat.Sample(site.East,site.North,-3,Vector3.up).Suitable(0),
                "Standing water excludes tree roots");
            Check(!Habitat.Sample(site.East,site.North,8,Vector3.right).Suitable(0),
                "Cliffs exclude tree roots");
        }

        static void Landings()
        {
            // Fibonacci sphere, equal area from pole to pole. Woods use the same
            // suitability and abundance thresholds as Grove, on actual slopes.
            const int count=16384;
            int land=0,woods=0,shallow=0,deep=0;
            for(int i=0;i<count;i++)
            {
                double x=Radius*Math.Asin((2.0*i+1)/count-1);
                double z=Radius*Math.IEEERemainder(i*2.399963229728653,2*Math.PI);
                float y=IntactHeight(x,z);
                float depth=Waterline(x,z)-OpenOcean.Draft-y;
                if(depth>0)
                {
                    if(depth<=.8f) shallow++;
                    if(depth>=100) deep++;
                    continue;
                }
                land++;
                if(!TryLand(x,z,out float deck,out var normal)) continue;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                if(bed.Suitable(0) && bed.Abundance(0)>.5f) woods++;
            }
            int views=0,herds=0,all=0;
            var ores=new[]{Matter.Iron,Matter.Copper,Matter.Quartz,Matter.Graphite};
            var hits=new int[ores.Length];
            var bodies=new System.Collections.Generic.List<Lode>();
            for(uint seed=1;seed<=20;seed++)
            {
                var launch=System.Diagnostics.Stopwatch.StartNew();
                var site=LandingSite.Find(seed);
                launch.Stop();
                double x=site.East,z=site.North;
                var oil=Drilling.Starter(site);
                if(!site.Valid || site.Normal.y<.94f || !TryGround(x,z,out float y) || y<=0 ||
                    !oil.Valid || !TryGround(oil.East+4,oil.North+4,out float vent) || vent<=0)
                    throw new InvalidOperationException($"Unsafe start or seep at seed {seed}");
                var (view,herd)=LandingSite.Surroundings(site);
                if(view) views++;
                if(herd) herds++;
                PulseVeins.Search(0,x,z,4200,bodies);
                var distances=new double[ores.Length];
                Array.Fill(distances,double.PositiveInfinity);
                foreach(var body in bodies)
                {
                    int k=Array.IndexOf(ores,body.ore);
                    if(k<0 || !PulseVeins.Outcrop(0,body,out double e,out double n) || IntactHeight(e,n)<=0) continue;
                    double dx=e-x,dz=n-z;
                    distances[k]=Math.Min(distances[k],Math.Sqrt(dx*dx+dz*dz));
                }
                for(int k=0;k<ores.Length;k++) if(distances[k]<=4200) hits[k]++;
                if(Array.TrueForAll(distances,d=>d<=4200)) all++;
                Debug.Log($"RELIEF v{ReliefMap.Revision} seed {seed} {x},{z} ground {y:F2} slope {Vector3.Angle(site.Normal,Vector3.up):F2} vent {vent:F2} view {view} herd {herd} iron {distances[0]:F0} copper {distances[1]:F0} quartz {distances[2]:F0} graphite {distances[3]:F0} m launch {launch.Elapsed.TotalMilliseconds:F1} ms");
            }
            if(ReliefMap.Revision==2)
                Check(all>=18 && views==20 && herds>=19,$"Vesper starts with four dry ores within 4200 m: {all}/20, views {views}/20, herds {herds}/20");
            Debug.Log($"RELIEF v{ReliefMap.Revision} land {land}/{count} woods {woods}/{land} shelf <=0.8m {shallow} sea >=100m {deep} view {views}/20 herd {herds}/20 iron {hits[0]}/20 copper {hits[1]}/20 quartz {hits[2]}/20 graphite {hits[3]}/20 all {all}/20");
        }

        static void Profile()
        {
            var corner=ReliefMap.Sample(-32,-32,160);
            Check(ReliefMap.ValleyFloor(-1,-1,32).Equals(new Vector3(corner.floor,corner.flow,corner.cut)),
                "A negative cell cannot alias an empty cache slot");
            const int samples=16384;
            using var points=new NativeArray<double2>(samples,Allocator.TempJob);
            using var terrain=new NativeArray<Relief.Terrain>(samples,Allocator.TempJob);
            var locations=points;
            for(int i=0;i<samples;i++) locations[i]=new double2((i%128-64)*1024,(i/128-64)*1024);
            ReliefMap.Sample(points,terrain,0);
            int wet=0,hills=0,coast=0;
            float top=0;
            for(int i=0;i<samples;i++)
            {
                float y=terrain[i].height;
                if(!float.IsFinite(y) || y>Summit) throw new InvalidOperationException($"Invalid height {y} at {i}");
                top=Math.Max(top,y);
                if(y<0) wet++;
                else if(y<27) coast++;
                else if(y>320) hills++;
            }
            Check(wet>0 && coast>0 && hills>0,$"Vesper survey, {wet} wet, {coast} coast, {hills} hills, top {top:F1} m");
            var reads=new float[512];
            for(int i=0;i<reads.Length;i++) reads[i]=IntactHeight((i%32-16)*1024,(i/32-8)*1024);
            float gap=0;
            var workers=new float[4];
            Parallel.For(0,4,w=>
            {
                for(int j=0;j<reads.Length;j++)
                {
                    int i=(j+123*w)%reads.Length;
                    float y=IntactHeight((i%32-16)*1024,(i/32-8)*1024);
                    workers[w]=Math.Max(workers[w],Math.Abs(y-reads[i]));
                }
            });
            foreach(float worst in workers) gap=Math.Max(gap,worst);
            Check(gap==0,$"Four terrain workers agree with the flight sampler, maximum error {gap:F6} m");
            for(int i=0;i<reads.Length;i++)
            {
                int k=(i/32+56)*128+(i%32+48);
                gap=Math.Max(gap,Math.Abs(terrain[k].height-reads[i]));
            }
            Check(gap==0,$"Tile and scalar heights agree, maximum error {gap:F6} m");
        }
    }
}
#endif
