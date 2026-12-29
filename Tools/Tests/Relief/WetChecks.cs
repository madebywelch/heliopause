#if UNITY_EDITOR
using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // How long the top 3 mm hold liquid water after the thaw. A balance of water,
    // not of humidity: supply from below against evaporation, two minutes at a time.
    // Place, solar epoch and weather clock are all it reads, so a guest gets the same.
    public static class WetChecks
    {
        const int Mornings=10,Step=120;
        // 3 mm of soil with .43 of pores (sandy loam, Carsel and Parrish 1988), in kg/m2.
        const float Full=1.3f;

        // Ripple, Rubin and van Hylckama 1972, USGS WSP 2019-A: K=Ks/((S/half)^n+1),
        // Ks in cm a day, half in cm. Two measured soils at the ends of the range of n.
        readonly struct Soil
        {
            public readonly string Name;
            readonly double ks,half,n;
            public Soil(string name,double ks,double half,double n) => (Name,this.ks,this.half,this.n)=(name,ks,half,n);
            // Most that suction can lift through so many cm, in mm a day. Equation 23
            // with the weight of water scaled to the world.
            public double Limit(double cm,double gravity)
            {
                if(cm<=0) return double.PositiveInfinity;
                double low=-14,high=6;
                for(int i=0;i<60;i++)
                {
                    double mid=.5*(low+high),e=Math.Pow(10,mid),a=gravity+e;
                    double depth=half/a*Math.Pow(a/e,1/n)*Math.PI/(n*Math.Sin(Math.PI/n));
                    if(depth>cm) low=mid; else high=mid;
                }
                return Math.Pow(10,low)*ks*10;
            }
        }
        static readonly Soil Clay=new("clay",1.95,24,2),Alluvium=new("alluvium",417,44.7,5);
        // Tyler and others 1997, Owens Lake: 88 to 104 mm a year through a salt crust.
        const double Crust=88/365.25;

        struct Reading { public float T,Rh,Wind,Heat; }

        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        public static void Run()
        {
            int original=World;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            try
            {
                World=OchreStorms.World;
                double g=WorldAtmosphere.Sample(World,0,0).GroundGravity/9.81;
                // Equation 26, the closed form for a small flux, 1.52 for n=4 and pi^2/4 for n=2.
                Check(Math.Abs(Clay.Limit(1000,1)/(19.5*Math.PI*Math.PI/4*24*24/1e6)-1)<.01,"Capillary limit meets the closed form");
                Debug.Log($"RELIEF gravity {g:0.000} limit mm/day at 25 50 100 200 cm clay {Clay.Limit(25,g):0.00} {Clay.Limit(50,g):0.00} {Clay.Limit(100,g):0.00} {Clay.Limit(200,g):0.00} alluvium {Alluvium.Limit(25,g):0.00} {Alluvium.Limit(50,g):0.00} {Alluvium.Limit(100,g):0.00} {Alluvium.Limit(200,g):0.00}");
                Survey("A",1317647.298,-2734484.929,g);
                Survey("B",-1083663.923,-232471.524,g);
                Survey("C",-147082.696,1074716.117,g);
                Check(Survey("sand",-558442.514,-658938.163,g)==0,"Dry sand holds no water after the thaw");
                Debug.Log($"RELIEF survey took {clock.Elapsed.TotalSeconds:0.0} s");
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }

        // Nearest lake or exposed brine, as in OchreAir, and how far below the ground it stands.
        static bool Table(double east,double north,float ground,out float depth,out int distance,out bool lake)
        {
            double scale=Math.Cos(east/Radius);
            for(distance=0;distance<=128;distance++)
                for(int i=0;i<32;i++)
                {
                    double a=i*Math.PI/16,e=east+distance*Math.Cos(a),n=north+distance*Math.Sin(a)/scale;
                    lake=!TryLand(e,n,out float deck,out var up);
                    if(lake) { depth=Mathf.Max(0,ground+OpenOcean.Draft); return true; }
                    float height=deck+LandingGear.Feet[0].y;
                    var h=Habitat.Sample(e,n,height,up);
                    if(h.Region.Marsh<=.5f || h.Rock>.55f || h.Sand>.5f || h.Moisture<.5f) continue;
                    depth=Mathf.Max(0,ground-height);
                    return true;
                }
            (depth,lake)=(float.PositiveInfinity,false);
            return false;
        }

        static double Survey(string name,double east,double north,double g)
        {
            if(!TryLand(east,north,out float deck,out var up)) throw new Exception(name);
            float ground=deck+LandingGear.Feet[0].y;
            var h=Habitat.Sample(east,north,ground,up);
            bool near=Table(east,north,ground,out float depth,out int distance,out bool lake);
            Debug.Log($"RELIEF {name} source={(near ? lake ? "lake" : "brine" : "none")} metres={distance} depth={depth} marsh={h.Region.Marsh:0.000} moisture={h.Moisture:0.000} sand={h.Sand:0.000} clearance={h.Clearance:0.00}");

            var site=new WorldClimate.OchreAir(east,north);
            var point=Point(east/Radius,north/Radius);
            var first=WorldClimate.DayAt(World,east/Radius,north/Radius,ground,0);
            int length=(int)(first.Length/Step),night=length/2;
            var days=new Reading[Mornings][];
            for(int d=0;d<Mornings;d++)
            {
                days[d]=new Reading[length];
                for(int m=0;m<length;m++)
                {
                    double t=first.Sunrise+d*first.Length+(m-night)*(double)Step;
                    var dew=site.At(t,t);
                    float sun=first.Sun(t);
                    days[d][m]=new Reading { T=dew.Ground,Rh=dew.Damp,
                        Wind=new Squall.FrontReading(World,point,(float)t,ground).SurfaceWind.magnitude,
                        // Sunlight the bright dust keeps, over the heat of evaporation, in mm a day.
                        Heat=SolarSystem.ReferenceFlux*WorldClimate.MeanLight(World)*.45f*Mathf.Max(0,sun)/2.45e6f*86400 };
                }
            }
            double best=0;
            foreach(bool dry in new[] {false,true})
            {
                string air=dry ? "dry" : "game";
                double Row(string soil,Func<double> supply,float start=0,float activity=1)
                {
                    double least=1e9,most=0,sum=0; string at="";
                    for(int d=0;d<Mornings;d++)
                    {
                        double hours=Hours(days[d],night,supply(),dry,start,activity,out float heat,out float demand);
                        if(d==0) at=$"first {hours:0.00} ends at {heat:0.0} C, demand there {demand:0.00} mm/day";
                        (least,most,sum)=(Math.Min(least,hours),Math.Max(most,hours),sum+hours);
                    }
                    Debug.Log($"RELIEF {name} air={air} {soil} supply={supply():0.000} mm/day hours min {least:0.00} mean {sum/Mornings:0.00} max {most:0.00} {at}");
                    return least;
                }
                // Frost and dew alone, then a soaked top without supply: the cases without a pan.
                best=Math.Max(best,Row("deposit",() => 0));
                Row("soaked once",() => 0,Full);
                if(near)
                {
                    Row("crust",() => Crust,0,.755f);
                    foreach(var soil in new[] {Clay,Alluvium})
                    {
                        best=Math.Max(best,Row(soil.Name,() => soil.Limit(depth*100,g)));
                        // Deepest table that still gives four hours on every morning.
                        double low=0,high=1000;
                        for(int i=0;i<24;i++)
                        {
                            double mid=.5*(low+high),worst=1e9;
                            foreach(var day in days) worst=Math.Min(worst,Hours(day,night,soil.Limit(mid,g),dry,0,1,out _,out _));
                            if(worst>=4) low=mid; else high=mid;
                        }
                        Debug.Log($"RELIEF {name} air={air} {soil.Name} four hours down to {low:0} cm");
                    }
                }
            }
            return best;
        }

        // Hours from the thaw until the top 3 mm are empty. It starts dry at half a day
        // before sunrise. Frozen ground lifts nothing. Pure water evaporates faster than brine,
        // so the soils count as wet with pure water and only the salt crust with brine.
        static double Hours(Reading[] day,int sunrise,double supply,bool dry,float start,float activity,out float heat,out float demand)
        {
            double water=0;
            int thaw=-1;
            float hold=float.PositiveInfinity;
            (heat,demand)=(0,0);
            for(int m=0;m<day.Length;m++)
            {
                var a=day[m];
                float air=a.Rh*Vapour(a.T);
                // The game keeps the humidity while the ground warms by 80 C, which adds
                // vapour from nowhere. The dry case keeps the vapour of sunrise instead.
                if(m==sunrise) hold=air;
                if(dry && m>=sunrise) air=Mathf.Min(air,hold);
                // Bulk transfer over smooth ground (1 mm) with wind at 10 m, at least 1 m/s
                // for free convection. 1.2 kg/m3 of air at 94 kPa, vapour in kPa.
                demand=1.2f*1.9e-3f*Mathf.Max(1,a.Wind)*.622f/94*(activity*Vapour(a.T)-air)*86400;
                // Ground still warming takes heat as well, so sunlight alone is an upper bound.
                if(m>sunrise) demand=Mathf.Min(demand,a.Heat);
                if(m>=sunrise && thaw<0 && a.T>0) { thaw=m; water=Math.Max(water,start); }
                double lift=a.T>0 ? Math.Min(supply,1e6) : 0;
                water=Math.Min(Full,water+(lift-demand)*Step/86400);
                if(water>0) continue;
                water=0;
                if(thaw>=0) { heat=a.T; return (m-thaw)*Step/3600.0; }
            }
            heat=day[^1].T;
            return thaw<0 ? 0 : (day.Length-thaw)*Step/3600.0;
        }

        // Magnus over water, kPa, as in Dew.
        static float Vapour(float celsius) => .6112f*Mathf.Exp(17.62f*celsius/(243.12f+celsius));
    }
}
#endif
