// Old and new CrewContacts side by side, without Unity. compare.py puts the
// two classes into the namespaces Before and After and counts inside them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using UnityEngine;

namespace Heliopause
{
    public struct CrewFrame
    {
        public int World,Warp;
        public double Latitude,Longitude,Altitude,Epoch;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public bool InTransfer,Landed,Lost,Orbit;
        internal readonly double At(double now) => !InTransfer && (Landed || Velocity==Vector3.zero) ? now : Epoch;
    }
    public sealed class CrewPilot
    {
        public int Peer,Aboard;
        public ShipType Hull=ShipType.Swift;
        public CrewFrame Frame;
    }
    public sealed class ShipType
    {
        internal KestrelHull.Form Form;
        internal float Reach;
        public static readonly ShipType Swift=new() { Reach=5.4f },Kestrel=new() { Reach=14.75f,Form=KestrelHull.Cutter },Turnstone=new();
    }
    static class Fleet { internal static ShipType Active => ShipType.Kestrel; }
    struct TurnstonePlan
    {
        internal static float Raised(CrewSession crew,CrewPilot pilot) => 0;
        internal struct Mast
        {
            internal const int Sections=10;
            internal Mast(float raised) {}
            internal void Place(Bounds[] source,Span<Bounds> target) {}
        }
    }
    static class BinarySystem { internal static double Time; }
    public static class OceanWorld
    {
        public const int WorldCount=5;
        public const double LocalRange=18000,ContactHeight=1000;
        internal struct Body { internal double Contact; }
        internal static Body Shape(int world) => new() { Contact=1000 };
        static readonly double[] radii={2e6,1.5e6,2.6e6,1.1e6,4e5};
        public static double Radius => radii[0];
        public static double RadiusOf(int world) => radii[world];
    }
    public readonly struct Place
    {
        public const double Floor=-1000,Ceiling=1e12;
        public readonly int World;
        public readonly double Latitude,Longitude,Level;
        Place(in CrewFrame f) { World=f.World; Latitude=f.Latitude; Longitude=f.Longitude; Level=f.Altitude; }
        internal static Place Of(in CrewFrame f) => new(f);
    }
    public sealed class CrewSession
    {
        internal bool IsHost=true;
        internal CrewPilot[] Pilots;
    }
    sealed class Expedition {}
    abstract class CrewReplica
    {
        protected readonly CrewSession crew;
        internal readonly List<(int,int,Vector3,Vector3,float)> Hits=new();
        protected CrewReplica(CrewSession crew,Expedition game) => this.crew=crew;
        internal virtual void Tick(float dt,bool publish) {}
        internal virtual void Left(int peer) {}
        protected void Deliver(CrewPilot pilot,CrewPilot other,Vector3 point,Vector3 normal,float speed) =>
            Hits.Add((pilot.Peer,other.Peer,point,normal,speed));
    }
    static class Count
    {
        internal static long Looked,Stepped,Swept,Boxes,Axes,Parked;
        internal static void Visit(CrewPilot a,CrewPilot b)
        {
            Looked++;
            if(a.Frame.Landed && b.Frame.Landed) Parked++;
        }
        internal static long[] Take()
        {
            var all=new[]{Looked,Stepped,Swept,Boxes,Axes,Parked};
            Looked=Stepped=Swept=Boxes=Axes=Parked=0;
            return all;
        }
    }

    static class Crowd
    {
        const double Dt=1/15d;
        static readonly double R=OceanWorld.RadiusOf(0);

        // The sunflower of Swarm.cs, one ship on each berth however many there are.
        static (double x,double z) Berth(int i,int per) { double a=i*2.39996323,r=10+Math.Sqrt(i%per)*5; return (r*Math.Cos(a),r*Math.Sin(a)); }

        static void Pose(CrewPilot p,int i,string layout,string motion,double t)
        {
            var (x,z)=Berth(layout=="spread" ? i%10 : i,layout=="spread" ? 10 : 1000);
            double lat=0,lon=0;
            if(layout=="spread") { lat=.9*Math.Sin(i/10*1.7); lon=Math.IEEERemainder(i/10*2.4,2*Math.PI); }
            ref var f=ref p.Frame;
            f=new CrewFrame { Warp=1,Landed=true,Rotation=Quaternion.identity,Epoch=t,Altitude=10,
                Latitude=lat+x/R,Longitude=lon+z/R };
            if(motion=="parked" || motion=="mixed" && i%3!=2) return;
            // The low circuit of Swarm.cs, each with an age of its own up to 60 ms.
            f.Epoch=t-=i%7*.01;
            double a=t*Math.PI/9+i,h=1-Math.Cos(a),s=Math.Sin(a);
            f.Landed=h<.003;
            f.Latitude+=10*h/R; f.Longitude+=9*s*h/R; f.Altitude+=14*h;
            f.Velocity=new Vector3((float)(10*s),(float)(14*s),(float)(9*(Math.Cos(a)*h+s*s)))*(Mathf.PI/9);
            f.Rotation=Turn(Vector3.up,-a);
        }
        static Quaternion Turn(Vector3 axis,double a)
        {
            var v=axis.normalized*(float)Math.Sin(a/2);
            return new Quaternion(v.x,v.y,v.z,(float)Math.Cos(a/2));
        }

        static bool Same(CrewReplica a,CrewReplica b)
        {
            return a.Hits.SequenceEqual(b.Hits);
        }

        static void Landing(int groups)
        {
            // Lines perpendicular to the sweep overlap in projection. Put
            // the middle line across the seam and fly through its centre.
            int n=100*groups;
            var crew=new CrewSession { Pilots=Enumerable.Range(0,n+1).Select(i=>new CrewPilot { Peer=i,Aboard=i }).ToArray() };
            var all=crew.Pilots;
            var mover=all[n];
            CrewReplica[] both={new Before.CrewContacts(crew,null),new After.CrewContacts(crew,null)};
            int blows=0;
            crew.Pilots=all[..n];
            for(int t=-2;t<11;t++)
            {
                BinarySystem.Time=100+t*Dt;
                if(t==0) crew.Pilots=all;
                for(int i=0;i<crew.Pilots.Length;i++)
                {
                    double d=i==n ? 0 : (i%100-50)*12;
                    double lat=i==n ? 0 : (i/100-groups/2)*.02;
                    crew.Pilots[i].Frame=new CrewFrame { Warp=1,Landed=true,Rotation=Quaternion.identity,
                        Epoch=BinarySystem.Time,Altitude=10,Latitude=lat+.6*d/R,
                        Longitude=Math.IEEERemainder(Math.PI+.8*d/R,2*Math.PI) };
                }
                // First sight, descent, both landed while held, takeoff and another descent.
                if(t>0 && t!=5 && t!=10)
                {
                    int phase=t%5;
                    mover.Frame.Landed=false;
                    mover.Frame.Altitude+=t==6 ? 4 : 16-4*phase;
                    mover.Frame.Velocity=(t==6 || t==7 ? Vector3.up : Vector3.down)*60;
                }
                for(int k=0;k<2;k++)
                {
                    Count.Take();
                    both[k].Hits.Clear();
                    both[k].Tick((float)Dt,true);
                    var c=Count.Take();
                    if(k==1 && c[5]!=0) throw new Exception("Visited two parked ships");
                    if(t==5 && c[1]!=1) throw new Exception("Expected a held pair on landing");
                    if(t==-1)
                        Console.WriteLine($"{n} parked {(k==0?"old":"new")} visits {c[0]}, parked pairs {c[5]}");
                    if(t==2 || t==5)
                        Console.WriteLine($"{n} parked + {(t==2?"moving":"landed")} {(k==0?"old":"new")} visits {c[0]}, parked pairs {c[5]}, steps {c[1]}");
                }
                if(!Same(both[0],both[1])) throw new Exception($"Landing {n} tick {t}");
                blows+=both[0].Hits.Count/2;
                if(t==5 || t==10)
                {
                    if(blows!=1) throw new Exception($"Expected one blow per descent, got {blows}");
                    blows=0;
                }
            }
            Console.WriteLine($"{n} ordered seam blows 2");
        }

        static void Table(string layout,string motion,int n,bool countsOnly=false)
        {
            const int ticks=90;
            var crew=new CrewSession { Pilots=Enumerable.Range(0,n).Select(i=>new CrewPilot { Peer=i,Aboard=i }).ToArray() };
            CrewReplica[] both={new Before.CrewContacts(crew,null),new After.CrewContacts(crew,null)};
            var counts=new long[2][]{new long[5],new long[5]};
            var times=new List<double>[]{new(),new()};
            int hits=0;
            for(int t=-20;t<ticks;t++)
            {
                BinarySystem.Time=100+t*Dt;
                for(int i=0;i<n;i++) Pose(crew.Pilots[i],i,layout,motion,BinarySystem.Time);
                for(int k=0;k<2;k++)
                {
                    Count.Take();
                    both[k].Hits.Clear();
                    long began=Stopwatch.GetTimestamp();
                    both[k].Tick((float)Dt,true);
                    double ms=Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    var c=Count.Take();
                    if(k==1 && c[5]!=0) throw new Exception("Visited two parked ships");
                    if(t<0) continue;
                    times[k].Add(ms);
                    for(int m=0;m<5;m++) counts[k][m]+=c[m];
                }
                if(!Same(both[0],both[1])) throw new Exception($"Other hits in {layout} {motion} {n}");
                if(t>=0) hits+=both[0].Hits.Count/2;
            }
            if(countsOnly)
            {
                Console.WriteLine($"{layout} {motion} {n}, 90 looks, visits {counts[0][0]} -> {counts[1][0]}, ordered blows {hits}");
                return;
            }
            for(int k=0;k<2;k++)
            {
                times[k].Sort();
                Console.WriteLine($"{layout,-7}{motion,-7}{n,4} {(k==0?"old":"new")} "+
                    string.Join(" ",counts[k].Select(c=>$"{(double)c/ticks,10:F0}"))+
                    $" {(double)counts[k][1]/ticks/n,8:F2} {(double)counts[k][3]/ticks/n,9:F1} {times[k][ticks/2],8:F3} {times[k][ticks*95/100],8:F3} {hits,5}");
            }
        }

        // Two ships on a straight way past one another, sampled as they come in.
        static void Passes(int passes)
        {
            var random=new System.Random(7);
            double D(double a,double b) => a+(b-a)*random.NextDouble();
            Vector3 Any() { Vector3 v; do v=new((float)D(-1,1),(float)D(-1,1),(float)D(-1,1)); while(v.sqrMagnitude is >1 or <.01f); return v.normalized; }
            var tally=new SortedDictionary<string,(int passes,int hits,int fast,int fastHits)>();
            for(int n=0;n<passes;n++)
            {
                string kind=(n%8) switch { 0 or 1=>"head-on",2=>"orbit",3=>"parked",4=>"seam",5=>"kestrel",6=>"late",_=>"any" };
                var a=new CrewPilot { Peer=1,Aboard=1 }; var b=new CrewPilot { Peer=2,Aboard=2 };
                if(kind=="kestrel") b.Hull=ShipType.Kestrel;
                var crew=new CrewSession { Pilots=n%2==0 ? new[]{a,b} : new[]{b,a} };
                CrewReplica[] both={new Before.CrewContacts(crew,null),new After.CrewContacts(crew,null)};
                // Up to what one look may cover, 150 m in a fifteenth of a second, and beyond.
                double speed=kind=="head-on" ? n%16<8 ? D(1800,2240) : D(20,2600) : Math.Pow(10,D(0,3.3));
                var way=Any(); var side=Vector3.Cross(way,Any()).normalized;
                double miss=D(0,kind=="kestrel" ? 16 : 8),meet=D(.5,1.1);
                var drift=kind=="orbit" ? Any()*3000 : kind=="parked" ? Vector3.zero : Any()*(float)D(0,60);
                int world=random.Next(5); double alt=kind=="orbit" ? D(40000,90000) : D(5,800);
                double lat=kind=="seam" ? D(-1.5,1.5) : D(-.7,.7),lon=kind=="seam" ? Math.PI : D(-3,3),r=OceanWorld.RadiusOf(world)+alt;
                if(n%5==0) world=0;
                r=OceanWorld.RadiusOf(world)+alt;
                var ra=Turn(Any(),D(0,6)); var rb=Turn(Any(),D(0,6));
                double pa=D(0,Dt),pb=D(0,Dt),wait=kind=="late" ? D(0,.24) : D(0,.05);
                int hits=0;
                void Put(CrewPilot p,Quaternion q,Vector3 at,Vector3 v,double epoch,bool landed)
                {
                    double la=lat+at.x/r;
                    bool flat=alt<1000;
                    p.Frame=new CrewFrame { World=world,Warp=1,Epoch=epoch,Rotation=q,Velocity=v,Landed=landed,Orbit=!flat,
                        Latitude=la,Longitude=Math.IEEERemainder(lon+at.z/(r*(flat ? 1 : Math.Cos(la))),2*Math.PI),Altitude=alt+at.y };
                }
                for(int i=0;i<22;i++)
                {
                    double now=100+i*Dt; BinarySystem.Time=now;
                    double ta=kind=="parked" ? now : 100+Math.Floor((now-100-pa)/Dt)*Dt+pa;
                    double tb=100+Math.Floor((now-100-pb-wait)/Dt)*Dt+pb;
                    var vb=drift+way*(float)speed;
                    Put(a,ra,drift*(float)(ta-100-meet),drift,ta,kind=="parked");
                    Put(b,rb,vb*(float)(tb-100-meet)+side*(float)miss,vb,tb,false);
                    foreach(var c in both) { c.Hits.Clear(); c.Tick((float)Dt,true); }
                    if(!Same(both[0],both[1]))
                        throw new Exception($"Pass {n} {kind} at {speed:F0} m/s, look {i}: old {both[0].Hits.Count} new {both[1].Hits.Count}");
                    hits+=both[0].Hits.Count/2;
                }
                var s=tally.GetValueOrDefault(kind);
                bool quick=speed>1500;
                tally[kind]=(s.passes+1,s.hits+(hits>0?1:0),s.fast+(quick?1:0),s.fastHits+(quick && hits>0?1:0));
            }
            foreach(var (kind,s) in tally) Console.WriteLine($"PASSES {kind,-8} {s.passes,5}, struck {s.hits,5}. Above 1500 m/s {s.fast,5}, struck {s.fastHits,5}. Old and new agree on each");
        }

        static void Main(string[] args)
        {
            using var plan=JsonDocument.Parse(System.IO.File.ReadAllText(args[0]));
            Vector3 V(JsonElement e) => new(e.GetProperty("x").GetSingle(),e.GetProperty("y").GetSingle(),e.GetProperty("z").GetSingle());
            var hull=plan.RootElement.GetProperty("sweep").EnumerateArray().Select(s=>new Bounds(V(s.GetProperty("center")),V(s.GetProperty("size")))).ToArray();
            ShipType.Swift.Form=new KestrelHull.Form(hull,Array.Empty<Bounds>(),null,Array.Empty<Vector3>());
            if(args[1]=="swift")
            {
                Landing(1);
                Landing(3);
                Table("square","mixed",100,true);
                Table("spread","mixed",300,true);
                return;
            }
            if(args[1]=="passes") { Passes(int.Parse(args[2])); return; }
            if(args[1]=="square") Console.WriteLine("Mean per look (15 a second): pairs compared, pairs stepped, pairs swept, box tests, box tests on all axes, then per ship stepped and box tests, ms median and p95, blows");
            foreach(string motion in new[]{"parked","flying","mixed"})
                foreach(int n in new[]{25,100,300}) Table(args[1],motion,n);
        }
    }
}
