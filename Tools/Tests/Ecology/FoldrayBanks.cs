using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using static Heliopause.FoldrayFlight;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal void FoldrayBank(int bank,double e,double n,double now)
        {
            float h=IntactHeight(e,n);
            var day=WorldClimate.DayAt(0,e/Radius,n/Radius,h,now);
            double dawn=now+day.Sunrise;
            Debug.Log($"LOOK bank {bank} lip {e:R} {n:R} h={h} seed={Seed(0)} now={now:R} dawn={dawn:R} day={day.Length:R} rock={OverlapsRock(e,n,.2f)}");
            var seen=new HashSet<(int,int,int)>();
            var host=new Knotbloom.Patch();
            var trees=new List<(double e,double n)>();
            foreach(var stand in layers[0].patches)
                for(int k=0;k<stand.count;k++)
                {
                    var r=stand.plants[k].root;
                    double x=stand.x*64d+r.x,z=stand.z*64d+r.z;
                    if(!Fallen(stand,layers[0],stand.plants[k].site) && Math.Abs(x-e)<22 && Math.Abs(z-n)<22) trees.Add((x,z));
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
            // Generous footprint: credit the entire paving clearance of each
            // standing tuft as dense grass, including the gaps between tillers.
            bool Covered(double x,double z)
            {
                for(int i=(int)Math.Floor((x-2)/GrassSide);i<=Math.Floor((x+2)/GrassSide);i++)
                for(int j=(int)Math.Floor((z-2)/GrassSide);j<=Math.Floor((z+2)/GrassSide);j++)
                {
                    var patch=layers[3].At(i,j);
                    if(patch.x!=i || patch.z!=j) continue;
                    for(int k=0;k<patch.count;k++)
                    {
                        ref readonly var plant=ref patch.plants[k];
                        if(plant.bloom || plant.buried || plant.harm.Dead || plant.scale<=0) continue;
                        double dx=i*GrassSide+plant.root.x-x,dz=j*GrassSide+plant.root.z-z;
                        double reach=.65*plant.scale;
                        if(dx*dx+dz*dz<=reach*reach) return true;
                    }
                }
                return false;
            }
            var routes=new List<(uint key,double dx,double dz,double d,float head)>();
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
                    if(claimed.Contains(f.site)) { wick++; continue; }
                    routes.Add((host.Key,dx,dz,d,WickFlight.Head(f,Vector3.zero).y-Knotbloom.Soil*f.scale));
                }
            }
            // Reserve both landing sites of every prospective Wickwing pair
            // even if dusk turns out too windy. Leave a fifth for wild seed.
            static int Spare(int roots,int reserved) => Math.Max(0,roots-reserved-(roots+4)/5);
            if(Spare(56,5)!=39 || Spare(57,5)!=40 || Spare(0,0)!=0)
                throw new InvalidOperationException($"Check Foldray food supply at {clear} reachable roots");
            int spare=Spare(clear,wick);
            void Report(string stage) => Debug.Log($"LOOK screen {bank} {stage} e={e:R} n={n:R} now={now:R} disc={disc} clear={clear} wick={wick} spare={spare} routes={routes.Count}");
            if(spare<40) { Report("roots"); return; }
            routes.RemoveAll(r=>{
                int steps=(int)Math.Ceiling(r.d*4);
                for(int j=0;j<=steps;j++)
                    if(!Covered(e+r.dx*j/steps,n+r.dz*j/steps)) return true;
                return false;
            });
            if(routes.Count<40) { Report("grass"); return; }

            // Check whether the lip has a downhill outlet over the first metre.
            float drop=0;
            for(int i=0;i<16;i++)
            {
                double a=i*Math.PI/8;
                float previous=h;
                for(int j=1;j<=8;j++)
                {
                    float y=IntactHeight(e+j*.125*Math.Cos(a),n+j*.125*Math.Sin(a));
                    if(y>=previous || y<=0) break;
                    previous=y;
                    if(j==8) drop=Math.Max(drop,h-y);
                }
            }
            if(drop<=0) { Report("drop"); return; }
            // Cheap rejection only. Check every second again on surviving banks.
            for(int cycle=0;cycle<2;cycle++)
            {
                var sky=WorldClimate.DayAt(0,e/Radius,n/Radius,h,dawn+cycle*day.Length);
                for(int s=0;s<day.Length;s+=600)
                {
                    bool lit=sky.Sun(s)>0;
                    float roof=WorldClimate.Felt(sky.At(s),sky.Mean,1,1,lit);
                    if(roof<(lit?6:4) || roof>(lit?24:18)) { Report("temperature"); return; }
                }
            }
            int[] deliveries=new int[2], daylight=new int[2];
            double[] airborne=new double[2];
            bool warm=true,breathable=true;
            double last=-1,first=-1;
            var point=Point(e/Radius,n/Radius);
            for(int cycle=0;cycle<2;cycle++)
            {
                double start=dawn+cycle*day.Length;
                var weather=WorldClimate.DayAt(0,e/Radius,n/Radius,h,start);
                int run=0,trips=0;
                int[] uses=new int[routes.Count];
                int next=0;
                for(int s=0;s<day.Length;s++)
                {
                    var air=Squall.Sample(point,(float)(start+s),out _);
                    float speed=air.Wind.magnitude;
                    if(!float.IsFinite(speed)) throw new InvalidOperationException("Invalid wind");
                    var gas=WorldAtmosphere.Sample(0,h,air.Storm);
                    breathable &= gas.PressureKPa>=80 && gas.PressureKPa<=105 && gas.OxygenKPa>=15 && gas.OxygenKPa<=22;
                    // Best roof case only. The slab has an open mouth.
                    bool lit=weather.Sun(s)>0;
                    float pocket=WorldClimate.Felt(weather.At(s),weather.Mean,1,1,lit);
                    warm &= pocket>=(lit?6:4) && pocket<=(lit?24:18);
                    if(!lit) { run=0; continue; }
                    daylight[cycle]++;
                    float temp=weather.At(s);
                    if(temp<10 || temp>28 || Squall.NearGroundWind(air.Wind,.075f,true).magnitude>2)
                    { run=0; continue; }
                    // Four staggered fliers. Test a full 360 s window at the lip.
                    if(++run<361 || s<next || trips>=SipsPerRoot*spare) continue;
                    double launch=start+s-360;
                    for(int i=0;i<routes.Count;i++)
                    {
                        var r=routes[i];
                        if(uses[i]>=SipsPerRoot || LifeClock.Season(r.key,launch,out _) is not (LifeSeason.Birth or LifeSeason.Plenty)
                            || LifeClock.Season(r.key,start+s,out _) is not (LifeSeason.Birth or LifeSeason.Plenty)) continue;
                        // Ground-following circuit at 1 m/s, then rest at home.
                        int steps=(int)Math.Ceiling(r.d*4);
                        int j=0;
                        for(;j<=2*steps;j++)
                        {
                            double u=1-Math.Abs(j-steps)/(double)steps;
                            var at=Point((e+u*r.dx)/Radius,(n+u*r.dz)/Radius);
                            var gust=Squall.Sample(at,(float)(launch+j*r.d/steps),out _).Wind;
                            if(Squall.NearGroundWind(gust,j==steps?r.head:.075f,true).magnitude>2) break;
                        }
                        if(j<=2*steps) continue;
                        airborne[cycle]+=2*r.d; // Seconds at 1 m/s.
                        uses[i]++;
                        trips++;
                        next=s+90;
                        if(cycle==0) last=start+s;
                        else if(first<0) first=start+s;
                        break;
                    }
                }
                deliveries[cycle]=trips;
            }
            double gap=first>=0 && last>=0?first-last:2*day.Length;
            int pearls=0;
            while(pearls<=FoldrayNest.Hollows && HomePearls.Balance(pearls,gap)<0) pearls++;

            // hp-zlp5c. Scale the 371 mg trial by induced power at fixed area
            // and density. Charge both legs as loaded, handling as nest work.
            double loaded=350+NectarMg+PollenMg;
            double flightWatts=.030*Math.Pow(loaded/371,1.5);
            bool funded=true;
            for(int cycle=0;cycle<2;cycle++)
            {
                int trips=deliveries[cycle],seconds=daylight[cycle];
                double flying=airborne[cycle];
                double intake=16*SugarMg*trips;
                double work=flightWatts*flying+.005*(6*seconds-flying)+.004*seconds;
                // Gross sugar per pearl already includes synthesis losses.
                double margin=intake-work/.8-1600*pearls;
                // Also report the trial ceiling with all 360 s spent in flight.
                double ceilingMargin=margin-(360*trips-flying)*(flightWatts-.005)/.8;
                funded &= margin>=0;
                Debug.Log($"LOOK balance {bank} day={cycle+1} light={seconds} trips={trips} pollenMg={trips*PollenMg} grossJ={intake} flightS={flying:F2} workJ={work:F2} pearls={pearls} marginJ={margin:F2} ceilingMarginJ={ceilingMargin:F2}");
            }
            string result=!warm?"temperature":!breathable?"pressure":
                pearls>FoldrayNest.Hollows?"reserve":!funded?"food":"pass";
            Report($"{result} trips={deliveries[0]}/{deliveries[1]} gap={gap} pearls={pearls} drop={drop}");
        }
    }
}
