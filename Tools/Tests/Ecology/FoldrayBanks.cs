using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static Heliopause.FoldrayFlight;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        RaySurvey RayRoutes(double e,double n,double now)
        {
            var survey=new RaySurvey();
            using var search=SurveyRays(e,n,now,survey);
            while(search.MoveNext()) {}
            return survey;
        }

        internal void FoldrayBank(int bank,double e,double n,double now,bool paid=false)
        {
            float h=IntactHeight(e,n);
            var day=WorldClimate.DayAt(0,e/Radius,n/Radius,h,now);
            double dawn=now+day.Sunrise;
            Debug.Log($"LOOK bank {bank} terrain={ReliefMap.Revision} lip {e:R} {n:R} h={h} seed={Seed(0)} now={now:R} dawn={dawn:R} day={day.Length:R} rock={OverlapsRock(e,n,.2f)}");
            var host=new Knotbloom.Patch();
            var survey=RayRoutes(e,n,now);
            var routes=survey.routes;
            int disc=survey.disc,clear=survey.clear,wick=survey.wick;
            if(Spare(56,5)!=39 || Spare(57,5)!=40 || Spare(0,0)!=0)
                throw new InvalidOperationException($"Check Foldray food supply at {clear} reachable roots");
            int spare=Spare(clear,wick);
            void Report(string stage) => Debug.Log($"LOOK screen {bank} {stage} e={e:R} n={n:R} now={now:R} disc={disc} clear={clear} wick={wick} spare={spare} routes={routes.Count}");
            if(spare<40) { Report("roots"); return; }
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
            uint[] pollen=new uint[4];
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
                    // WickFlight.Clear owns the descending sun from .32 down.
                    bool dusk=paid && weather.Sun(s)<=.32f && weather.Sun(s+1)<weather.Sun(s);
                    if(dusk || temp<10 || temp>28 || Squall.NearGroundWind(air.Wind,.075f,true).magnitude>2)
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
                        if(!FoldrayFamily.Safe(e,n,r,launch)) continue;
                        if(paid)
                        {
                            double landing=launch+r.d;
                            Flowers(r.x,r.z,landing,host);
                            int index=0;
                            while(index<host.Flowers.Count && host.Flowers[index].site!=r.site) index++;
                            if(!host.Sip(index,landing,ref pollen[trips%4])) continue;
                        }
                        airborne[cycle]+=2*r.d; // Seconds at 1 m/s.
                        uses[i]++;
                        trips++;
                        next=s+90;
                        double returned=paid?launch+2*r.d:start+s;
                        if(cycle==0) last=returned;
                        else if(first<0) first=returned;
                        break;
                    }
                }
                deliveries[cycle]=trips;
            }
            double gap=first>=0 && last>=0?first-last:2*day.Length;
            int pearls=0;
            while(pearls<=FoldrayNest.Hollows && HomePearls.Balance(pearls,gap)<0) pearls++;

            if(paid)
            {
                if(!new HomePearls(7).BroodPaused(250620) || new HomePearls(8).BroodPaused(250620))
                    throw new InvalidOperationException("Seven pearls must fall short and eight cover the 722 gap");
                if(pearls>0 && pearls<=FoldrayNest.Hollows)
                {
                    var full=new HomePearls(pearls);
                    var shortDay=new HomePearls(pearls-1);
                    if(full.BroodPaused(gap) || !shortDay.BroodPaused(gap))
                        throw new InvalidOperationException("Foldray brood ignored the measured overnight reserve");
                    Debug.Log($"LOOK overnight {bank} gap={gap:F2} reserve={pearls} remainderJ={HomePearls.Balance(pearls,gap):F2} shortDay={shortDay.Count} paused={shortDay.BroodPaused(gap)} balanceJ={HomePearls.Balance(shortDay.Count,gap):F2}");
                }
            }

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
