#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Tools/Tests/Relief/run.py --reach. For every listed landing: the nearest wet seep, graphite, copper
    // and quartz, and whether Swift can set down and work there. No scene, save or flight.
    // Berth is the straight way from the middle of Swift to the find, walk the way on foot.
    internal sealed class LandingReach
    {
        // The socket is under 2.4 m from the middle of the hull, so this keeps any heading inside the cable.
        const float Cable=HomeCable.Length-2.5f, Hose=7.5f, Hull=6.5f, Arm=3;
        // A grid as wide as the search and the hull beside it.
        readonly int Half, Side;
        readonly float Search;

        readonly IslandStream.StartRocks rocks=new();
        readonly List<FloraField.StandingTrunk> trees=new();
        readonly FloraHistory history=new();
        double east,north;
        readonly float[] ground;
        readonly bool[] foot;
        readonly List<(float d,int x,int z)> Berths;

        // The wide one says how far off Swift stands where she finds no room close by.
        LandingReach(float search)
        {
            Search=search;
            Half=(int)search+10;
            Side=2*Half+1;
            ground=new float[Side*Side];
            foot=new bool[Side*Side];
            Berths=Around();
        }

        // Nearest first, so the first that serves is the answer.
        List<(float,int,int)> Around()
        {
            var all=new List<(float d,int x,int z)>();
            for(int z=-(int)Search;z<=Search;z+=2)
            for(int x=-(int)Search;x<=Search;x+=2)
            {
                float d=Sqrt(x*x+z*z);
                if(d>=Hull+1.5f && d<=Search) all.Add((d,x,z));
            }
            all.Sort((a,b)=>a.d.CompareTo(b.d));
            return all;
        }

        struct Result
        {
            internal bool Ok;
            internal float Berth,Tilt,Walk,Lead;
            internal string Why;
        }

        int Cell(int x,int z) => (z+Half)*Side+x+Half;
        bool In(int x,int z) => Abs(x)<=Half && Abs(z)<=Half;
        float Y(float x,float z) => OceanWorld.IntactHeight(0,east+x,north+z,0);

        bool Free(float x,float z,float r)
        {
            if(rocks.At(east+x,north+z,r)) return false;
            foreach(var t in trees)
                if(Pow((float)(t.East-east)-x,2)+Pow((float)(t.North-north)-z,2)<=Pow(t.Radius+r,2)) return false;
            return true;
        }

        void Load(double e,double n)
        {
            (east,north)=(e,n);
            rocks.Reset(e,n,Half+24);
            FloraField.SolidTrunks(0,e,n,Half+8,history,(_,x,z,r)=>rocks.At(x,z,r),trees);
            trees.RemoveAll(t=>LandingSite.Clear(t.East,t.North,t.Radius));
            for(int z=-Half;z<=Half;z++)
            for(int x=-Half;x<=Half;x++)
            {
                float y=Y(x,z);
                ground[Cell(x,z)]=y;
                foot[Cell(x,z)]=y>OceanWorld.Waterline(e+x,n+z)+.05f && Free(x,z,.34f);
            }
        }

        // The plane under the whole hull, and how far the ground leaves it.
        bool Pad(int x,int z,float most,float rough,out float tilt)
        {
            tilt=90;
            const int r=5;
            float sum=0,sx=0,sz=0,square=0;
            int n=0;
            for(int j=-r;j<=r;j++)
            for(int i=-r;i<=r;i++)
            {
                if(i*i+j*j>r*r) continue;
                if(!In(x+i,z+j) || ground[Cell(x+i,z+j)]<1 ||
                    ground[Cell(x+i,z+j)]<=OceanWorld.Waterline(east+x+i,north+z+j)) return false;
                float y=ground[Cell(x+i,z+j)];
                sum+=y; sx+=i*y; sz+=j*y; square+=i*i; n++;
            }
            float mean=sum/n, dx=sx/square, dz=sz/square;
            tilt=Atan(Sqrt(dx*dx+dz*dz))*Rad2Deg;
            if(tilt>most) return false;
            for(int j=-r;j<=r;j++)
            for(int i=-r;i<=r;i++)
                if(i*i+j*j<=r*r && Abs(ground[Cell(x+i,z+j)]-mean-dx*i-dz*j)>rough) return false;
            return Free(x,z,Hull);
        }

        // Metres on foot from the find to every cell, by steps that boots can take.
        float[] Walks()
        {
            var far=new float[Side*Side];
            Array.Fill(far,float.PositiveInfinity);
            var open=new Queue<(int x,int z)>();
            for(int z=-(int)Arm;z<=Arm;z++)
            for(int x=-(int)Arm;x<=Arm;x++)
                if(x*x+z*z<=Arm*Arm && foot[Cell(x,z)]) { far[Cell(x,z)]=Sqrt(x*x+z*z); open.Enqueue((x,z)); }
            while(open.Count>0)
            {
                var (x,z)=open.Dequeue();
                for(int k=0;k<4;k++)
                {
                    int i=x+(k==0?1:k==1?-1:0), j=z+(k==2?1:k==3?-1:0);
                    if(!In(i,j) || !foot[Cell(i,j)] || far[Cell(i,j)]<=far[Cell(x,z)]+1 ||
                        Abs(ground[Cell(i,j)]-ground[Cell(x,z)])>Tan(45*Deg2Rad)) continue;
                    far[Cell(i,j)]=far[Cell(x,z)]+1;
                    open.Enqueue((i,j));
                }
            }
            return far;
        }

        // Level dry spots for pump and pillow with the hose on the vent.
        List<Vector2Int> Pumps()
        {
            var spots=new List<Vector2Int>();
            for(int z=-7;z<=7;z++)
            for(int x=-7;x<=7;x++)
                if(x*x+z*z>=9 && x*x+z*z<=Hose*Hose && foot[Cell(x,z)] && Free(x,z,1.2f) &&
                    OceanWorld.TryLand(east+x,north+z,out _,out var up) && up.y>=.96f) spots.Add(new(x,z));
            return spots;
        }

        // A dry cell within arm's reach cannot rescue a submerged quest mark.
        static bool Dry(double e,double n)
        {
            var mark=OceanWorld.RiverTriangle(e,n);
            return mark.x>mark.y;
        }

        Result Visit(double e,double n,bool seep)
        {
            if(!Dry(e,n)) return new Result { Why="under water", Berth=-1, Tilt=-1, Walk=-1, Lead=-1 };
            Load(e,n);
            var result=new Result { Berth=-1, Tilt=-1, Walk=-1, Lead=-1 };
            var far=Walks();
            if(!Array.Exists(far,d=>d<float.PositiveInfinity)) { result.Why="find blocked"; return result; }
            var pumps=seep?Pumps():null;
            if(pumps?.Count==0) { result.Why="no level spot for the pump"; return result; }
            bool pad=false,near=false;
            // Level ground first, then what Swift still stands on with a lean.
            foreach(var (most,rough) in new[]{(4f,.15f),(8f,.3f)})
            {
                foreach(var (d,x,z) in Berths)
                {
                    if(!Pad(x,z,most,rough,out float tilt)) continue;
                    pad=true;
                    float lead=-1;
                    if(seep)
                    {
                        lead=float.PositiveInfinity;
                        foreach(var p in pumps)
                        {
                            float away=(new Vector2(x,z)-p).magnitude;
                            if(away<Hull) continue;
                            lead=Min(lead,new Vector2(away,ground[Cell(x,z)]-ground[Cell(p.x,p.y)]).magnitude);
                        }
                        if(lead>Cable) continue;
                    }
                    near=true;
                    // Boots come down beside the hull, on whichever side the door faces.
                    float walk=float.PositiveInfinity;
                    for(int k=0;k<16;k++)
                    {
                        int i=x+RoundToInt(5*Cos(k*PI/8)), j=z+RoundToInt(5*Sin(k*PI/8));
                        if(In(i,j)) walk=Min(walk,far[Cell(i,j)]);
                    }
                    if(walk>2*Search) continue;
                    return new Result { Ok=true, Berth=d, Tilt=tilt, Walk=walk, Lead=lead };
                }
            }
            result.Why=!pad?"no berth":!near?"berth beyond the cable":"no way on foot";
            return result;
        }

        // The quest counts a player as at the ore within 60 m, and leads him back to the helm beyond that.
        static LandingReach close,wide;
        static Result Reach(double e,double n,bool seep)
        {
            var r=(close??=new LandingReach(36)).Visit(e,n,seep);
            return r.Ok?r:(wide??=new LandingReach(55)).Visit(e,n,seep);
        }

        static readonly string[] Names={"seep","copper","quartz","graphite"};
        static List<(float d,double e,double n)> Finds(LandingSite ship,string name)
        {
            float reach=ShipType.Swift.OreRange;
            var finds=new List<(float d,double e,double n)>();
            void Add(double e,double n)
            {
                float d=(float)Math.Sqrt((e-ship.East)*(e-ship.East)+(n-ship.North)*(n-ship.North));
                if(d<=reach) finds.Add((d,e,n));
            }
            if(name=="seep")
            {
                var beds=new List<Pool>();
                new Pools().Scan(new Place(0,ship.East,ship.North,0),reach,new PoolStore(),beds);
                foreach(var b in beds) if(b.Seep && Pools.Vent(b.East+4,b.North+4).Key==b.Key) Add(b.East+4,b.North+4);
            }
            else
            {
                var ore=name=="copper"?Matter.Copper:name=="graphite"?Matter.Graphite:Matter.Quartz;
                var veins=new List<Lode>();
                PulseVeins.Search(0,ship.East,ship.North,reach,veins);
                foreach(var body in veins) if(body.ore==ore && PulseVeins.Outcrop(0,body,out double x,out double z)) Add(x,z);
            }
            finds.Sort((a,b)=>a.d.CompareTo(b.d));
            return finds;
        }

        // The first mark must be dry even if another find offers a better berth.
        internal static bool Serves(LandingSite ship,out string fault)
        {
            foreach(var name in Names)
            {
                var finds=Finds(ship,name);
                fault=name+" missing from scan";
                if(finds.Count==0) return false;
                fault=name+" under water";
                if(!Dry(finds[0].e,finds[0].n)) return false;
                fault=name+" out of reach";
                if(!finds.Exists(f=>Reach(f.e,f.n,name=="seep").Ok)) return false;
            }
            fault=null;
            return true;
        }

        static string Row(string name,int rank,float away,double e,double n,in Result r) => FormattableString.Invariant(
            $"{name},{rank},{away:F0},{e:F0},{n:F0},{r.Ok},{r.Berth:F1},{r.Tilt:F1},{r.Walk:F0},{r.Lead:F1},{r.Why}");

        public static void Run()
        {
            try
            {
                OceanWorld.World=0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(LandingSite.PreviewTerrain);
                CragRule.Trial=(0,0,200000);
                using var csv=File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT")??".","reach.csv"));
                csv.WriteLine("seed,east,north,find,rank,metres,findEast,findNorth,ok,berthM,tiltDeg,walkM,cableM,why");
                LandingReach far=null;
                int count=LandingSite.Clearings.Length, good=0;
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(uint seed=1;seed<=count;seed++)
                {
                    var ship=LandingSite.Find(seed);
                    LandingSite.CheckStart(seed,ship);
                    bool all=true;
                    foreach(var name in Names)
                    {
                        var finds=Finds(ship,name);
                        bool done=false;
                        // The nearest is where the scan leads. The next ones only count when it fails.
                        for(int i=0;i<finds.Count && i<6 && !done;i++)
                        {
                            var (d,e,n)=finds[i];
                            var r=Reach(e,n,name=="seep");
                            csv.WriteLine($"{seed},{ship.East},{ship.North},{Row(name,i+1,d,e,n,r)}");
                            done=r.Ok;
                        }
                        // Rank 101 and on: the same finds with Swift up to 120 m away.
                        for(int i=0;name!="seep" && !done && i<finds.Count && i<6;i++)
                        {
                            far??=new LandingReach(120);
                            var (d,e,n)=finds[i];
                            csv.WriteLine($"{seed},{ship.East},{ship.North},{Row(name,i+101,d,e,n,far.Visit(e,n,false))}");
                        }
                        if(finds.Count==0) csv.WriteLine($"{seed},{ship.East},{ship.North},{name},0,,,,False,,,,,none within the scan");
                        if(!done) { all=false; Debug.Log($"RELIEF landing {seed} cannot do {name}, {finds.Count} in the scan"); }
                    }
                    csv.Flush();
                    if(all) good++;
                    if(seed%12==0) Debug.Log($"RELIEF reach {good}/{seed} in {watch.Elapsed.TotalSeconds:F0}s");
                }
                
                Debug.Log($"RELIEF all four can be done at {good} of {count}");
                if(count==0 || good<count) throw new Exception($"Only {good} of {count} landings serve");
                Debug.Log("PASS completed");
            }
            finally { CragRule.Trial=null; GroundLedger.Release(); ReliefMap.Use(0); }
        }
    }
}
#endif
