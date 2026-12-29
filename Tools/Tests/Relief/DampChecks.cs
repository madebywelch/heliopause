#if UNITY_EDITOR
using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static class DampChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("PASS "+message);
        }

        public static void Run()
        {
            int original=World;
            try
            {
                World=OchreStorms.World;
                Check(!new WorldClimate.Dew(.2f,-5,-1,0,0).GroundFog,"Dry frost night stays clear");
                Check(!new WorldClimate.Dew(.99f,-5,1,0,0).GroundFog &&
                    !new WorldClimate.Dew(.99f,-5,-1,1,0).GroundFog &&
                    !new WorldClimate.Dew(.99f,-5,-1,0,5).GroundFog,"Sun, cloud and wind prevent radiation fog");
                Check(new WorldClimate.Dew(.99f,-5,-1,0,1).FreezingFog,"Clear calm freezing night at water");
                Check(Mathf.Abs(new WorldClimate.Dew(.755f,0,-1,0,0).DewPoint+3.82f)<.01f,"Brine dew point");
                Survey();
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }

        // Reproduce hp-h7zad, including its eight probes on the map grid.
        static void Survey()
        {
            var random=new System.Random(151023);
            int sites=0;
            bool shore=false,wet=false,dry=false;
            for(int i=0;i<100000;i++)
            {
                double x=Math.Asin(2*random.NextDouble()-1)*Radius;
                double z=(2*random.NextDouble()-1)*Math.PI*Radius;
                if(!TryLand(x,z,out float deck,out var up)) continue;
                if(!shore && !TryLand(x+4,z,out _,out _))
                {
                    var coast=new WorldClimate.OchreAir(x,z);
                    Check(coast.Damp(Vector3.zero)>.98f,"Damp within four metres of open water");
                    shore=true;
                }
                var pan=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,up);
                if(pan.BiomeName!="Salt pan") continue;
                if(!wet && pan.Moisture>=.5f)
                {
                    float rh=new WorldClimate.OchreAir(x,z).Damp(Vector3.zero);
                    if(rh<.8f) { Check(rh>=.755f,"Damp on a wet inland pan"); wet=true; }
                }
                if(!dry && TryLand(x+5000,z,out deck,out up) &&
                    Habitat.Sample(x+5000,z,deck+LandingGear.Feet[0].y,up).Sand>.5f)
                {
                    float rh=new WorldClimate.OchreAir(x+5000,z).Damp(Vector3.zero);
                    if(rh<.3f) { Debug.Log($"RELIEF sand {x+5000:R} {z:R} RH {rh}"); dry=true; }
                }
                for(int j=0;j<8;j++)
                {
                    double e=x+8*Math.Cos(j*Math.PI/4),n=z+8*Math.Sin(j*Math.PI/4);
                    if(!TryLand(e,n,out deck,out up)) continue;
                    var h=Habitat.Sample(e,n,deck+LandingGear.Feet[0].y,up);
                    if(h.Sand>.5f || h.Bedrock<=.55f || h.Wind>=.49f || h.Zone.Celsius<14 || h.Zone.Celsius>22) continue;
                    sites++;
                    Nights(e,n,h.Ground,pan.Moisture);
                }
            }
            Check(shore && wet && dry,"Shore, wet pan and dry sand 5 km from a pan");
            Check(sites==5,$"Surveyed {sites} rocks");
        }

        static void Nights(double east,double north,float ground,float moisture)
        {
            var site=new WorldClimate.OchreAir(east,north);
            double start=WorldClimate.DayAt(World,east/Radius,north/Radius,ground,0).Sunrise;
            double length=SolarSystem.DayOf(World);
            int fog=0,ice=0;
            for(int d=0;d<100;d++)
            {
                bool mist=false,frozen=false;
                for(int s=0;s<96;s++)
                {
                    double t=start+(d+s/96.0)*length;
                    var dew=site.At(t,t);
                    mist|=dew.GroundFog;
                    frozen|=dew.FreezingFog;
                }
                if(mist) fog++;
                if(frozen) ice++;
            }
            Debug.Log($"RELIEF {east:R} {north:R} pan={moisture} RH={site.Damp(Vector3.zero)} fog={fog} freezing={ice}/100");
        }
    }
}
#endif
