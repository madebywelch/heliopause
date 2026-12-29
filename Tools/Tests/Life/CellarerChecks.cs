#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Unity.Collections;
using static Heliopause.OceanWorld;
using Debug=UnityEngine.Debug;
using Refusal=Heliopause.LifeTown.Refusal;

namespace Heliopause
{
    internal sealed partial class LifeTown
    {
        // A fresh visitor has no cached plots or samples.
        internal static LifeTown Guest(double east,double north)
        {
            int row=(int)Math.Floor(north/(Turn/Rows));
            var plot=new Plot((int)Math.Floor(east/Block),(row%Rows+Rows)%Rows);
            while(!plot.Done) plot.Try();
            return plot.Town;
        }
    }

    // Where the towns of the Cellarer stand. TOWN_POINTS asks what share of the land
    // fits, TOWN_BLOCKS how many towns there are. TOWN_SEED splits both over machines.
    public static class CellarerChecks
    {
        static int Setting(string name,int other) =>
            int.TryParse(Environment.GetEnvironmentVariable(name),out int value) ? value : other;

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
                World=Ochre;
                Refused(Refusal.Rock,-1683167,-324520,"Sandstone at a mild mean");
                Refused(Refusal.Hot,53328,1241878,"Mean of 32 C");
                Refused(Refusal.Cold,-1498167,1220826,"Mean of 20 C");
                Refused(Refusal.Dry,1413047,-3179357,"Open plain of dry sand");
                Refused(Refusal.Dry,1283845,4575914,"Second open plain");
                Refused(Refusal.Crest,-395643,215533,"Dune crest");
                Refused(Refusal.Noon,1041199,-344122,"Noon above 78 C");
                Refused(Refusal.Water,1183679,-1574699,"Sea");
                Doors();
                Place(-633424,1236345,true);
                Place(-1170155,2025325,true);
                Place(536359,-3086461,false);
                if(Setting("TOWN_POINTS",0) is >0 and var points) Points(Setting("TOWN_SEED",5),points);
                if(Setting("TOWN_BLOCKS",0) is >0 and var blocks) Blocks(Setting("TOWN_SEED",5),blocks);
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }

        static void Refused(Refusal why,double east,double north,string what)
        {
            var found=LifeTown.Judge(east,north,out _);
            Check(found==why,$"{what}: {found}");
        }

        static void Doors()
        {
            Check(new LifeTown.Door(4.99f,6).Plug==.30f && new LifeTown.Door(46,46).Plug==.30f,"Frost and sustained heat seal the shaft");
            Check(new LifeTown.Door(46,44).Depth==.02f && new LifeTown.Door(46,44).Plug==0,"Lid first in the glare");
            Check(new LifeTown.Door(5,4).Depth>.30f && new LifeTown.Door(45,46).Depth>.30f,"Open at both limits");
            using var empty=new NativeArray<Lode>(0,Allocator.Temp);
            Check(new LifeTown.Spoil(0,0,2,8,0,0,empty).Ore==Matter.Air,"No ore in barren sand");
            var sand=new LifeTown.Spoil(0,0,2,8,0,1,empty);
            Check(sand.Ore==Matter.Titanium && sand.Depth>=2 && sand.Depth<3 &&
                sand.Grade==Lode.SandGrade(1,2-sand.Depth),"Only heavy beach sand within reach");
            var blanket=new Lode {form=Form.Blanket,half=1.7f,reach=40,ore=Matter.Copper,rich=1,normal=new Unity.Mathematics.float3(0,1,0)};
            using var body=new NativeArray<Lode>(new[]{blanket},Allocator.Temp);
            var chips=new LifeTown.Spoil(0,0,12,8,0,0,body);
            Check(chips.Ore==Matter.Copper && chips.Depth>=2 && chips.Depth<3.4f &&
                chips.Grade==body[0].Grade(new Unity.Mathematics.float3(0,12-chips.Depth,0),chips.Depth),"Blanket crumbs match the ore and grade below");
        }

        static void Place(double east,double north,bool alive)
        {
            var found=new List<LifeTown>();
            int calls=1;
            while(!LifeTown.Around(east,north,100,found)) calls++;
            Check(found.Count==1 && found[0].Alive==alive,$"One {(alive?"living":"dead")} town at {east} {north}, whole in {calls} calls");
            var t=found[0];
            var guest=LifeTown.Guest(t.East,t.North);
            Check(guest.Seed==t.Seed && guest.Alive==t.Alive && guest.Mouths.Length==t.Mouths.Length,"Guest rebuilds the same town");
            var day=WorldClimate.DayAt(Ochre,t.East/Radius,t.North/Radius,t.Height,0);
            for(int hour=0;hour<49;hour++)
            {
                double now=day.Sunrise+hour*3600;
                var m=t.Mouths[0];
                var door=t.At(m,now);
                float ground=WorldClimate.DayAt(Ochre,m.East/Radius,m.North/Radius,m.Height,now).Now;
                var late=guest.At(guest.Mouths[0],now);
                if((door.Depth>.35f)!=(ground is >=5 and <=45) || late.Depth!=door.Depth || late.Plug!=door.Plug)
                    throw new InvalidOperationException($"Door disagrees at {hour} h, {ground} C");
            }
            var spoil=t.Crumbs();
            Check(spoil.Ore==guest.Crumbs().Ore,$"Same doors and spoil {spoil.Ore} at {spoil.Depth} m");
            double sum=t.East+t.North+t.Area;
            foreach(var m in t.Mouths)
            {
                double x=m.East-t.East,z=m.North-t.North,r=Math.Sqrt(x*x+z*z);
                if(r is <23.99 or >28.01) throw new InvalidOperationException("Mouth off the ring");
                sum+=m.East+m.North+m.Height;
            }
            Check(t.Mouths.Length is >=8 and <=10 && t.Area is >=1500 and <=3000 && t.Grows(t.East,t.North) && !t.Grows(t.East+32,t.North),"Ring and bed");
            // Compare this number between machines.
            Debug.Log($"RELIEF town {t.East:F1} {t.North:F1} sum {sum:R}, area {t.Area:F0}, radius {t.Radius:F1}, mouths {t.Mouths.Length}, {Day(t)}");
        }

        // Open ground every four hours from sunrise.
        static string Day(LifeTown t)
        {
            double lat=t.East/Radius,lon=t.North/Radius;
            var day=WorldClimate.DayAt(Ochre,lat,lon,t.Height,0);
            int wet=LifeTown.Wet(t.East,t.North,day,out float damp);
            string line="";
            for(int h=0;h<=48;h+=4) line+=$" {day.At(day.Sunrise+h*3600):F0}";
            return $"mean {WorldClimate.Zone(Ochre,lat,lon,t.Height).Celsius:F1} high {day.High:F1} damp {damp:F2} nights {wet} of 6, day{line}";
        }

        static (double,double) Any(System.Random random) =>
            (Math.Asin(2*random.NextDouble()-1)*Radius,(2*random.NextDouble()-1)*Math.PI*Radius);

        static void Points(int seed,int points)
        {
            var clock=Stopwatch.StartNew();
            var random=new System.Random(seed);
            var count=new int[9];
            // Sand of the right mean with frost or fog, by the heat of its noon.
            var noons=new SortedDictionary<int,int>();
            for(int i=0;i<points;i++)
            {
                var (x,z)=Any(random);
                var why=LifeTown.Judge(x,z,out float h);
                count[(int)why]++;
                if(why is not (Refusal.None or Refusal.Noon)) continue;
                var day=WorldClimate.DayAt(Ochre,x/Radius,z/Radius,h,0);
                if(!LifeTown.Damp(x,z,day)) continue;
                int noon=(int)(day.High/2)*2;
                noons.TryGetValue(noon,out int had);
                noons[noon]=had+1;
            }
            string line="";
            for(int i=0;i<9;i++) line+=$" {(Refusal)i} {count[i]}";
            Debug.Log($"RELIEF seed {seed}, {points} points in {clock.Elapsed.TotalSeconds:F0} s, land {points-count[1]}:{line}");
            line="";
            foreach(var (noon,n) in noons) line+=$" {noon}:{n}";
            Debug.Log("RELIEF wet sand by noon, steps of 2 C:"+line);
        }

        static void Blocks(int seed,int blocks)
        {
            var clock=Stopwatch.StartNew();
            var random=new System.Random(seed);
            int towns=0,living=0;
            for(int i=0;i<blocks;i++)
            {
                var (x,z)=Any(random);
                if(LifeTown.At((int)Math.Floor(x/512),(int)Math.Floor(z/(2*Math.PI*Radius/LifeTown.Rows))) is not {} t) continue;
                towns++;
                if(t.Alive) living++;
                Debug.Log($"RELIEF town {t.East:F1} {t.North:F1} alive {t.Alive}, {Day(t)}");
            }
            Debug.Log($"RELIEF seed {seed}, {towns} towns, {living} living, in {blocks} blocks of the whole world, {clock.Elapsed.TotalSeconds:F0} s");
        }
    }
}
#endif
