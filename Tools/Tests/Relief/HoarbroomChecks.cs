#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using static Heliopause.OceanWorld;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Sheltered rock beside a salt pan or a shore of Ochre, mean 14 to 22 C,
    // and the nights on which its fog freezes. Rules of hp-h7zad, air of hp-wuog0.
    // HOAR_MODE pan or shore, HOAR_SEED, HOAR_POINTS split the search over machines.
    public static class HoarbroomChecks
    {
        const int Nights=100, Readings=96;

        static string Setting(string name,string other) =>
            Environment.GetEnvironmentVariable(name) is { Length:>0 } value ? value : other;

        public static void Run()
        {
            int original=World;
            try
            {
                World=OchreStorms.World;
                string mode=Setting("HOAR_MODE","pan");
                if(mode!="pan" && mode!="shore") throw new ArgumentException("HOAR_MODE is pan or shore");
                Survey(mode=="shore",int.Parse(Setting("HOAR_SEED","151023")),int.Parse(Setting("HOAR_POINTS","100000")));
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }

        static bool Stand(double e,double n,out Habitat h)
        {
            h=default;
            if(!TryLand(e,n,out float deck,out var up)) return false;
            h=Habitat.Sample(e,n,deck+LandingGear.Feet[0].y,up);
            return true;
        }

        static bool Sheltered(in Habitat h) => h.Sand<=.5f && h.Bedrock>.55f && h.Wind<.49f;
        static bool Mild(in Habitat h) => h.Zone.Celsius>=14 && h.Zone.Celsius<=22;

        static void Survey(bool shore,int seed,int points)
        {
            var clock=Stopwatch.StartNew();
            var random=new System.Random(seed);
            int edges=0,rocks=0;
            var sites=new List<(double e,double n,Habitat h)>();
            for(int i=0;i<points;i++)
            {
                double x=Math.Asin(2*random.NextDouble()-1)*Radius;
                double z=(2*random.NextDouble()-1)*Math.PI*Radius;
                if(!Stand(x,z,out var here)) continue;
                if(!shore && here.BiomeName!="Salt pan") continue;
                // Height moves the mean by little within a kilometre of the bank.
                if(shore && (here.Zone.Celsius<12 || here.Zone.Celsius>24)) continue;
                if(!shore) edges++;
                for(int j=0;j<8;j++)
                {
                    double dx=Math.Cos(j*Math.PI/4),dz=Math.Sin(j*Math.PI/4),reach=8;
                    if(shore)
                    {
                        double land=0,water=1024;
                        if(TryLand(x+water*dx,z+water*dz,out _,out _)) continue;
                        while(water-land>.5)
                        {
                            double middle=(land+water)/2;
                            if(TryLand(x+middle*dx,z+middle*dz,out _,out _)) land=middle;
                            else water=middle;
                        }
                        edges++;
                        reach=land-8;
                    }
                    if(!Stand(x+reach*dx,z+reach*dz,out var h) || !Sheltered(h)) continue;
                    rocks++;
                    if(Mild(h)) sites.Add((x+reach*dx,z+reach*dz,h));
                }
            }
            Debug.Log($"RELIEF {(shore?"shores":"pans")} seed={seed} points={points} edges={edges} sheltered={rocks} mild={sites.Count} after {clock.Elapsed.TotalSeconds:F0} s");
            // Nights are the slow half. Spread a long list evenly.
            const int Most=60;
            int step=Math.Max(1,(sites.Count+Most-1)/Most);
            var found=new List<(int worst,string line,double e,double n,Habitat h)>();
            for(int i=0;i<sites.Count;i+=step)
            {
                var (e,n,h)=sites[i];
                var air=new WorldClimate.OchreAir(e,n);
                // The weather clock may lead the sun by any amount in a save.
                int worst=Nights;
                string line="";
                foreach(double lead in new[] { 0d,1234567d,4321000d })
                {
                    var (ice,gap,hours)=Count(air,e,n,h.Ground,lead);
                    worst=Math.Min(worst,ice);
                    line+=$" | lead {lead:F0}: {ice}/{Nights} nights, longest gap {gap}, {hours:F1} h each";
                }
                line=$"east {e:F3} north {n:F3} ground {h.Ground:F2} clear {h.Clearance:F2} mean {h.Zone.Celsius:F1} wind {h.Wind:F2} rock {h.Bedrock:F2} RH {air.Damp(Vector3.zero):F3}{line}";
                found.Add((worst,line,e,n,h));
            }
            foreach(var f in found.OrderByDescending(f=>f.worst)) Debug.Log("RELIEF "+f.line);
            Debug.Log($"RELIEF tested={found.Count} none={found.Count(f=>f.worst==0)} atLeast10={found.Count(f=>f.worst>=10)} atLeast50={found.Count(f=>f.worst>=50)} all={found.Count(f=>f.worst==Nights)} after {clock.Elapsed.TotalSeconds:F0} s");
            foreach(var f in found.OrderByDescending(f=>f.worst).Take(2)) Days(f.e,f.n,f.h.Ground);
        }

        static (int ice,int gap,double hours) Count(WorldClimate.OchreAir air,double e,double n,float ground,double lead)
        {
            double start=WorldClimate.DayAt(World,e/Radius,n/Radius,ground,0).Sunrise,length=SolarSystem.DayOf(World);
            int ice=0,gap=0,longest=0,readings=0;
            for(int d=0;d<Nights;d++)
            {
                int frozen=0;
                for(int s=0;s<Readings;s++)
                {
                    double t=start+(d+s/(double)Readings)*length;
                    if(air.At(t,t+lead).FreezingFog) frozen++;
                }
                readings+=frozen;
                if(frozen>0) { ice++; gap=0; }
                else longest=Math.Max(longest,++gap);
            }
            return (ice,longest,ice>0 ? readings*length/Readings/3600/ice : 0);
        }

        static void Days(double e,double n,float ground)
        {
            var air=new WorldClimate.OchreAir(e,n);
            double start=WorldClimate.DayAt(World,e/Radius,n/Radius,ground,0).Sunrise,length=SolarSystem.DayOf(World);
            for(int d=0;d<3;d++)
            {
                float low=999,high=-999,first=-1,last=-1;
                int ice=0;
                for(int s=0;s<Readings;s++)
                {
                    double t=start+(d+s/(double)Readings)*length;
                    var dew=air.At(t,t);
                    low=Mathf.Min(low,dew.Air);
                    high=Mathf.Max(high,dew.Air);
                    if(!dew.FreezingFog) continue;
                    ice++;
                    last=(float)(s*length/Readings/3600);
                    if(first<0) first=last;
                }
                Debug.Log($"RELIEF day {d+1} at {e:F3} {n:F3} epoch {start+d*length:F0}: {low:F1} to {high:F1} C, {ice} of {Readings} readings freezing fog, {first:F1} to {last:F1} h after sunrise");
            }
        }
    }
}
#endif
