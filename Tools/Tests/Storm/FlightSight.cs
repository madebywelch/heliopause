using System;
using System.Linq;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static class FlightSight
    {
        public static void Measure()
        {
            World=0;
            ReliefMap.Use(ReliefMap.Current);
            var sites=new (int x,int z)[]{(-20640,-64364),(7460,46996),(-35940,-44488)};
            var marks=LandingSite.Showings(null).ToArray();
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
                var (x,z)=sites[i];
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
                Debug.Log($"SIGHT home{i} ground={spot.Height} wind={wind/8640:F5} sun={sun/8640:F5}");
                foreach(var mark in marks.Skip(3*i).Take(3))
                for(int t=0;t<1200;t+=2)
                {
                    double fraction=Math.Min(1,t/240d);
                    double east=x+(mark.latitude*Radius-x)*fraction;
                    double north=z+(mark.longitude*Radius-z)*fraction;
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
