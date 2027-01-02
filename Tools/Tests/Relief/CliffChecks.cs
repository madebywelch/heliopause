#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        internal static float SurveyTriangle(float[] h,int side,int i,float u,float v) =>
            Triangle(h,i,side,u,v);
    }

    public sealed partial class FaunaField
    {
        internal bool Grazer(double x,double z) => Support(x,z,out _,out _);
    }

    // Tools/Tests/Relief/run.py --cliffs. A fresh draw unless VESPER_DRAW replays a report.
    public static class CliffChecks
    {
        static void Starts(System.Random random,TextWriter log)
        {
            var room=new FirstRoom();
            var slots=new List<int>();
            for(int i=0;i<LandingSite.Clearings.Length;i++) slots.Add(i);
            if(slots.Count==0) throw new InvalidOperationException("No preview starts");
            log.WriteLine("slot,x,z,listed,viewScore,iron,copper,quartz,graphite,oil,scan,poweredWalk");
            log.WriteLine("mark,slot,name,rank,distance,x,z,ok,berth,tilt,walk,cable,why");
            for(int draw=0;draw<12 && slots.Count>0;draw++)
            {
                int index=random.Next(slots.Count), slot=slots[index];
                slots.RemoveAt(index);
                var listed=LandingSite.Clearings[slot];
                var ship=LandingSite.Find((uint)(slot+1));
                bool same=ship.East==listed.x && ship.North==listed.z;
                var view=LandingBake.Rate(ship,new Dictionary<(int,int),List<Crag>>(),
                    reason=>log.WriteLine($"review,{slot+1},{reason}"));
                var ore=Strata.AroundLanding(ship.East,ship.North);
                bool walk=ore.Iron<=150 && room.PoweredStart(ship);
                log.WriteLine(FormattableString.Invariant($"{slot+1},{ship.East},{ship.North},{same},{view.score:F1},{ore.Iron:F1},{ore.Copper:F1},{ore.Quartz:F1},{ore.Graphite:F1},{ore.Oil:F1},{ore.Ready},{walk}"));
                if(view.row!=null) log.WriteLine($"ramp,{slot+1},{view.row}");
                foreach(string mark in LandingReach.FirstMarks(ship)) log.WriteLine($"mark,{slot+1},{mark}");
                log.Flush();
            }
        }

        // Search the landing region independently of the clearings. Follow a
        // steep rise uphill from a lower shelf to a higher one on the same line.
        const int Side=33;
        static void Profiles(System.Random random,TextWriter log)
        {
            var heights=new float[Side*Side];
            var animals=new FaunaField();
            int found=0;
            log.WriteLine("part,x,z,mesh,landDelta,digDelta,degrees,boots,swift,grazer,ledgehorn,cutVolume,drop,refusal");
            for(int draw=0;draw<512 && found<8;draw++)
            {
                int x=random.Next(-32752,32752)*Spacing,z=random.Next(-32752,32752)*Spacing;
                if(IntactHeight(x,z)<40) continue;
                int west=x-Side/2*Spacing,south=z-Side/2*Spacing;
                OceanWorld.Survey(0,heights,Side,west,south);
                float Rise(int i,int step) => heights[i+step]-heights[i];
                int face=0,dir=0;
                float steep=Spacing*Mathf.Tan(50*Mathf.Deg2Rad);
                for(int j=9;j<Side-9;j++)
                for(int i=9;i<Side-9;i++)
                foreach(int step in new[]{1,-1,Side,-Side})
                {
                    int k=j*Side+i;
                    float dy=Rise(k,step);
                    if(dy<=steep || heights[k-8*step]<1 || heights[k+8*step]-heights[k-8*step]<12 ||
                        Math.Abs(Rise(k-8*step,step))>Spacing*.6f || Math.Abs(Rise(k+8*step,step))>Spacing*.6f) continue;
                    steep=dy; face=k; dir=step;
                }
                if(dir==0) continue;
                bool Floor(double e,double n,out float y)
                {
                    float u=(float)((e-west)/Spacing),v=(float)((n-south)/Spacing);
                    int i=Mathf.FloorToInt(u),j=Mathf.FloorToInt(v);
                    y=0;
                    if(i<0 || j<0 || i>=Side-1 || j>=Side-1) return false;
                    y=IslandStream.SurveyTriangle(heights,Side,j*Side+i,u-i,v-j);
                    return true;
                }
                FloorProbe=Floor;
                foreach(int offset in new[]{-8,0,8})
                {
                    int k=face+offset*dir;
                    int e=west+k%Side*Spacing,n=south+k/Side*Spacing;
                    bool pad=LandingSite.Fits(e,n,out _);
                    // One point inside each half of the quad adjoining the rise.
                    foreach(int inset in new[]{1,3})
                    {
                        double a=e+(dir==-1?-Spacing:0)+inset,b=n+(dir==-Side?-Spacing:0)+inset;
                        Floor(a,b,out float mesh);
                        bool land=TryLand(a,b,out float deck,out var up);
                        float angle=Vector3.Angle(up,Vector3.up);
                        float ground=GroundLedger.Land(0,a,b);
                        bool grazer=animals.Grazer(a,b),ledge=FaunaField.Ledge(a,b,out _,out _);
                        var cut=GroundJudge.Now(0,new GroundChange(GroundKind.Dig,a,mesh,b,default,.8f,0));
                        float drop=ground-GroundLedger.Top(a,b,ground);
                        string part=offset<0?"toe":offset>0?"top":"face";
                        log.WriteLine(FormattableString.Invariant($"{part},{a},{b},{mesh:F3},{(land?deck+LandingGear.Feet[0].y-mesh:float.NaN):F4},{ground-mesh:F4},{angle:F1},{land && angle<=50},{pad},{grazer},{ledge},{cut.Volume:F3},{drop:F3},{cut.refusal}"));
                        GroundLog.Reset();
                        GroundLedger.Release();
                    }
                }
                FloorProbe=null;
                log.Flush();
                found++;
            }
            Debug.Log($"RELIEF sampled {found} cliff profiles");
            if(found==0) throw new InvalidOperationException("No dry cliff profiles sampled");
        }

        public static void Run()
        {
            int seed=int.TryParse(Environment.GetEnvironmentVariable("VESPER_DRAW"),out int replay)?replay:Guid.NewGuid().GetHashCode();
            var random=new System.Random(seed);
            using var log=File.CreateText(Path.Combine(Environment.GetEnvironmentVariable("OUT")??".","cliffs.csv"));
            log.WriteLine($"draw,{seed}");
            try
            {
                World=0;
                Fleet.Select(ShipType.Swift);
                ReliefMap.Use(LandingSite.PreviewTerrain);
                CragRule.Trial=(0,0,200000);
                Starts(random,log);
                Profiles(random,log);
                Debug.Log("PASS completed");
            }
            finally
            {
                FloorProbe=null;
                CragRule.Trial=null;
                GroundLog.Reset();
                GroundLedger.Release();
                ReliefMap.Use(0);
            }
        }
    }
}
#endif
