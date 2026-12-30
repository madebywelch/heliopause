using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal void SurveyFoldray(RunChecks.Planting t)
        {
            // Fix the stone independently of which way the pasture wind points.
            const double e=-79555.184,n=-37089.659;
            if(Math.Abs(t.east-e)>10 || Math.Abs(t.north-n)>10)
                throw new InvalidOperationException($"Pasture moved to {t.east}, {t.north}");
            double now=BinarySystem.Time;
            float h=IntactHeight(e,n);
            var day=WorldClimate.DayAt(0,e/Radius,n/Radius,h,now);
            double dawn=now+day.Sunrise;
            Debug.Log($"LOOK lip {e:R} {n:R} h={h} seed={Seed(0)} now={now:R} dawn={dawn:R} day={day.Length:R} rock={OverlapsRock(e,n,.2f)}");
            var seen=new HashSet<(int,int,int)>();
            var host=new Knotbloom.Patch();
            var trees=new List<(double e,double n)>();
            foreach(var stand in layers[0].patches)
                for(int k=0;k<stand.count;k++)
                {
                    var r=stand.plants[k].root;
                    double x=stand.x*64d+r.x,z=stand.z*64d+r.z;
                    if(Math.Abs(x-e)<22 && Math.Abs(z-n)<22) trees.Add((x,z));
                }
            bool Route(double dx,double dz,double distance)
            {
                int steps=(int)Math.Ceiling(distance*4);
                for(int j=0;j<=steps;j++)
                {
                    double x=e+dx*j/steps,z=n+dz*j/steps;
                    if(OverlapsRock(x,z,.2f) || IntactHeight(x,z)<=0) return false;
                    foreach(var tree in trees)
                        if((tree.e-x)*(tree.e-x)+(tree.n-z)*(tree.n-z)<1) return false;
                }
                return true;
            }
            int disc=0,clear=0,wick=0;
            var pairs=new int[WickFlight.Slots];
            foreach(var p in layers[3].patches)
            {
                if(p.count==0) continue;
                Flowers(p.x,p.z,now,host);
                int count=WickFlight.Pairs(host,pairs);
                var claimed=new HashSet<int>();
                for(int i=0;i<count;i++)
                {
                    claimed.Add(host.Flowers[pairs[i]].site);
                    claimed.Add(host.Flowers[pairs[i]+1].site);
                }
                foreach(var f in host.Flowers)
                {
                    double dx=f.east-e,dz=f.north-n,d=Math.Sqrt(dx*dx+dz*dz);
                    if(d>20 || !seen.Add((p.x,p.z,f.site))) continue;
                    disc++;
                    if(d<.5 || Math.Sqrt(d*d+(f.height-h)*(f.height-h))>20 || !Route(dx,dz,d)) continue;
                    clear++;
                    if(claimed.Contains(f.site)) wick++;
                }
            }
            // Reserve both landing sites of every prospective Wickwing pair
            // even if dusk turns out too windy. Leave a fifth for wild seed.
            static int Spare(int roots,int reserved) => Math.Max(0,roots-reserved-(roots+4)/5);
            if(Spare(56,5)!=39 || Spare(57,5)!=40 || Spare(0,0)!=0 || clear==0)
                throw new InvalidOperationException($"Check Foldray food supply at {clear} reachable roots");
            int spare=Spare(clear,wick);
            Debug.Log($"LOOK roots disc={disc} clear={clear} Wickwing={wick} spare={spare} familiesByFood={spare/40}");

            // hp-7l25i last common opening to next common opening, no weather losses.
            const int gap=442050-191430;
            static double Balance(int pearls,double seconds) => 740*pearls-.022*seconds;
            if(Balance(7,gap)>=0 || Balance(8,gap)<0 || Balance(FoldrayNest.Hollows,day.Length)>=0)
                throw new InvalidOperationException("Revisit Foldray night and missed dawn reserves");
            Debug.Log($"LOOK rest joules after {gap}s seven={Balance(7,gap):F2} eight={Balance(8,gap):F2} full missed day={Balance(FoldrayNest.Hollows,day.Length):F2}");
            var point=Point(e/Radius,n/Radius);
            // Even a trip to the nearest head has to cross this lip twice.
            // Count every calm second, including closed seasons and night.
            for(int cycle=0;cycle<2;cycle++)
            {
                int calm=0;
                var weather=WorldClimate.DayAt(0,e/Radius,n/Radius,h,dawn+cycle*day.Length);
                float low=float.PositiveInfinity,high=0;
                for(int s=0;s<day.Length;s++)
                {
                    float speed=Squall.Sample(point,(float)(dawn+cycle*day.Length+s),out _).Wind.magnitude;
                    if(!float.IsFinite(speed)) throw new InvalidOperationException("Invalid wind");
                    low=Math.Min(low,speed);
                    high=Math.Max(high,speed);
                    if(speed<=2) calm++;
                }
                Debug.Log($"LOOK cycle={cycle} wind={low:R}..{high:R} calm={calm} air={weather.Low}..{weather.High}");
            }
        }
    }
}
