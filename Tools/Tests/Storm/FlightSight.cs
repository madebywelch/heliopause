using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Compile beside JourneyStart.cs, as for the relief checks. Keep each
    // departure with its own ore marks when the set of first landings changes.
    public readonly partial struct LandingSite
    {
        internal static (int x,int z,(string name,int east,int north)[] marks)[] SightRoutes() =>
            Starts.Select(site=>(site.East,site.North,site.Marks)).ToArray();
    }

    public static class FlightSight
    {
        // A route for the heap-flight picture: through two or three heaps in 36 seconds,
        // over high ground with more of it ahead, dry, with the sun well up.
        public static void Route()
        {
            World=0;
            ReliefMap.Use(ReliefMap.Current);
            HeapRoute();
        }

        internal static float[] HeapRoute()
        {
            var air=new Squall();
            // The relief map loads on the first question, which only this thread may ask.
            IntactHeight(0,0); air.FrontOn(0,0,0); SolarSystem.Surface(0,0,0,0,0);
            var found=new System.Collections.Concurrent.ConcurrentBag<(float score,int index,float[] route,string line)>();
            Parallel.For(0,6000,n=>
            {
                float Dice(int k)=>SiteSeed(0,n,500+k)/4294967296f;
                double x=(Dice(0)-.5)*240000, z=(Dice(1)-.5)*240000;
                float way=2*Mathf.PI*Dice(2), clock=Mathf.Floor(Dice(3)*86000), height=1500+300*Mathf.Floor(Dice(4)*2);
                if(IntactHeight(x,z)<100) return;
                float sun=SolarSystem.Surface(0,x/Radius,z/Radius,height,0).Direction.y;
                if(sun<.25f || sun>.75f) return;
                float ahead=0;
                for(int k=1;k<=12;k++)
                for(int side=-1;side<=1;side++)
                    ahead+=Mathf.Max(0,IntactHeight(x+2000*k*Math.Sin(way+.25*side),z+2000*k*Math.Cos(way+.25*side)))/36;
                if(ahead<350) return;
                int stays=0,inside=0; bool within=false;
                for(int t=0;t<=72;t++)
                {
                    double e=x+75*t*Math.Sin(way),m=z+75*t*Math.Cos(way)/Math.Cos(x/Radius);
                    float altitude=height+45*Mathf.Sin(.5f*t*.21f);
                    if(IntactHeight(e,m)>altitude-250) return;
                    var a=air.FrontOn(0,e/Radius,m/Radius,clock+.5f*t,altitude);
                    if(a.Rain>.01f) return;
                    bool now=a.Heap>.5f;
                    if(now && (t<8 || t>66)) return;
                    if(now) inside++;
                    if(now && !within) stays++;
                    within=now;
                }
                if(stays<2 || inside<16 || inside>36) return;
                found.Add((ahead+150*stays,n,new[]{(float)x,(float)z,way*Mathf.Rad2Deg,height,clock},FormattableString.Invariant($"{x:F0},{z:F0},{way*Mathf.Rad2Deg:F1},{height:F0},{clock:F0} stays {stays} inside {inside*.5f} s land ahead {ahead:F0} m sun {sun:F2}")));
            });
            var routes=found.OrderByDescending(f=>f.score).ThenBy(f=>f.index).Take(8).ToArray();
            if(routes.Length==0) throw new InvalidOperationException($"No clear heap flight on Vesper {ReliefMap.Revision}");
            foreach(var candidate in routes) Debug.Log("SIGHT route "+candidate.line);
            return routes[0].route;
        }

        // Straight and level at a usual 120 m/s over the uplands around the homes,
        // from 24 hours of the day: how long each stay in cloud lasts, how much of
        // the flight it takes, and how far one sees between them. What lies in a
        // storm or its rain is counted by itself.
        public static void Heaps()
        {
            World=0;
            ReliefMap.Use(ReliefMap.Current);
            var air=new Squall();
            const float speed=120, step=.5f;
            const int count=1500;
            var sites=LandingSite.SightRoutes();
            Parallel.ForEach(new[]{500,1000,1300,1500,2000,2500,3000,5000,6500},height=>
            {
                var fair=new System.Collections.Generic.List<float>();
                var foul=new System.Collections.Generic.List<float>();
                int heavy=0,light=0,all=0,blind=0,poor=0,stormy=0,under=0,heaped=0;
                for(int i=0;i<sites.Length;i++)
                for(int j=0;j<24;j++)
                {
                    float from=SiteSeed(0,j+1,97)%86400, way=2*Mathf.PI*(j*.618f+(float)i/sites.Length);
                    float run=0; bool wet=false;
                    for(int t=0;t<count;t++)
                    {
                        double east=sites[i].x+speed*step*t*Math.Sin(way), north=sites[i].z+speed*step*t*Math.Cos(way);
                        var a=air.FrontOn(0,east/Radius,north/Radius,from+step*t,height);
                        all++;
                        if(a.Rain>=.34f) heavy++;
                        if(a.Rain>.05f) light++;
                        if(a.Storm>.55f) under++;
                        if(a.Heap>.5f) heaped++;
                        bool storm=a.Rain>.03f;
                        if(storm) stormy++;
                        if(!storm && a.Visibility<2000) blind++;
                        if(!storm && a.Visibility<10000 && a.Visibility>=2000) poor++;
                        if(a.Visibility<2000) { run+=step; wet|=storm; }
                        if(run>0 && (a.Visibility>=2000 || t==count-1)) { (wet ? foul : fair).Add(run); run=0; wet=false; }
                    }
                }
                fair.Sort(); foul.Sort();
                string Part(System.Collections.Generic.List<float> list,float share)=>list.Count>0 ? list[(int)((list.Count-1)*share)].ToString("F1") : "-";
                Debug.Log(FormattableString.Invariant($"HEAPS {height} m: fair stays {fair.Count}, median {Part(fair,.5f)} s, nine of ten under {Part(fair,.9f)} s, longest {Part(fair,1)} s | storm stays {foul.Count}, median {Part(foul,.5f)} s | of the time in heaps {100d*heaped/all:F1}%, below 2 km {100d*blind/all:F1}%, 2 to 10 km {100d*poor/all:F1}%, rain {100d*stormy/all:F1}%, heavy {100d*heavy/all:F2}%, above .05 {100d*light/all:F2}%, damp air {100d*under/all:F1}%"));
            });
        }

        public static void Measure()
        {
            World=0;
            ReliefMap.Use(ReliefMap.Current);
            var sites=LandingSite.SightRoutes();
            var heights=new[]{200,500,1000,2000,3000,5000};
            var blind=new int[heights.Length];
            var poor=new int[heights.Length];
            var air=new Squall();
            // Same global control grid as storm150, plus the flight heights.
            for(int world=1;world<WorldCount;world++)
            {
                uint hash=2166136261u;
                void Add(float f) => hash=unchecked((hash^(uint)BitConverter.SingleToInt32Bits(f))*16777619u);
                for(int i=0;i<4096;i++)
                {
                    var a=air.FrontOn(world,(i%64-32)*.039,(i/64-32)*.098,(i*421)%86400,heights[i%heights.Length]);
                    Add(a.Rain); Add(a.Storm); Add(a.Visibility); Add(a.Coverage);
                    Add(a.CloudBase); Add(a.CloudTop); Add(a.Downburst); Add(a.Severity);
                    Add(a.Wind.x); Add(a.Wind.y); Add(a.Wind.z);
                }
                Debug.Log($"SIGHT {Name(world)} {hash:X8}");
            }
            int n=0;
            float peak=0,high=0;
            for(int i=0;i<sites.Length;i++)
            {
                var (x,z,marks)=sites[i];
                var spot=new HomeSpot(0,x,z,Mathf.Max(0,IntactHeight(x,z)));
                // Cross the peak shower of the day at frame cadence.
                float strongest=0;
                int when=0;
                double wind=0,sun=0;
                bool stopped=false;
                for(int t=0;t<86400;t+=10)
                {
                    float rain=air.Front(spot.Latitude,spot.Longitude,t,800+spot.Height).Rain;
                    if(rain>strongest) { strongest=rain; when=t; }
                    var sky=new HomeSky(spot,BinarySystem.Time+t,t);
                    wind+=HomeSources.Wind(sky,false,ref stopped,out _);
                    sun+=HomeSources.Sun(sky,0,out _);
                }
                float rainStep=0,coverStep=0,baseStep=0;
                Squall.FrontReading Frame(int frame) =>
                    air.Front(spot.Latitude,spot.Longitude,when+frame/60f,800+spot.Height);
                var prev=Frame(-18000);
                for(int frame=-17999;frame<=18000;frame++)
                {
                    var a=Frame(frame);
                    rainStep=Math.Max(rainStep,Math.Abs(a.Rain-prev.Rain));
                    coverStep=Math.Max(coverStep,Math.Abs(a.Coverage-prev.Coverage));
                    baseStep=Math.Max(baseStep,Math.Abs(a.CloudBase-prev.CloudBase));
                    prev=a;
                }
                Debug.Log($"SIGHT peak={strongest} at {when} max steps rain={rainStep} cover={coverStep} base={baseStep}");
                Debug.Log($"SIGHT home{i} at {x},{z} ground={spot.Height} wind={wind/8640:F5} sun={sun/8640:F5}");
                foreach(var mark in marks)
                for(int t=0;t<1200;t+=2)
                {
                    double fraction=Math.Min(1,t/240d);
                    double east=x+mark.east*fraction;
                    double north=z+mark.north*fraction;
                    float ground=Mathf.Max(0,IntactHeight(east,north));
                    high=Math.Max(ground,high);
                    for(int j=0;j<24;j++)
                    {
                        float from=SiteSeed(0,j+1,97)%86400;
                        n++;
                        for(int k=0;k<heights.Length;k++)
                        {
                            var a=air.FrontOn(0,east/Radius,north/Radius,from+t,ground+heights[k]);
                            if(a.Visibility<2000) blind[k]++;
                            if(a.Visibility<10000) poor[k]++;
                            peak=Math.Max(peak,a.Rain);
                        }
                    }
                }
            }
            Debug.Log($"SIGHT n={n} highest={high} peak={peak}");
            for(int k=0;k<heights.Length;k++)
                Debug.Log($"SIGHT {heights[k]} {100d*blind[k]/n:F2} {100d*poor[k]/n:F2}");
        }
    }
}
