#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        // Use the same 131 km box and Appraise as SurveyHome. Keep the
        // random sequence identical across revisions, independent of ore.
        internal static void OreLandings()
        {
            OceanWorld.World=0;
            foreach(int revision in new[]{2,4})
            {
                ReliefMap.Use(revision);
                int seen=0,ready=0;
                var beds=new List<Pool>();
                var finder=new Pools();
                var store=new PoolStore();
                var unique=new HashSet<(int,int)>();
                for(int i=0;i<4000000;i++)
                {
                    uint h=OceanWorld.SiteSeed(0,73531,i);
                    int x=Axis(h),z=Axis(h>>16);
                    if(!Appraise(x,z,out var site,out _) || !unique.Add((x,z))) continue;
                    seen++;
                    if(seen>200 && !Strata.IronNear(x,z)) continue;
                    var a=Strata.AroundLanding(x,z);
                    if(revision==2 && Drilling.Starter(site).Seep) a.Oil=0;
                    if(a.Ready) ready++;
                    if(revision==4 && a.Ready)
                    {
                        finder.Scan(new Place(0,x,z,0),ShipType.Swift.OreRange,store,beds);
                        if(!beds.Exists(b=>b.Seep && Pools.Vent(b.East+4,b.North+4).Key==b.Key))
                            throw new InvalidOperationException("No visible seep on the pulse");
                    }
                    if(seen<=200 || a.Ready)
                        Debug.Log(FormattableString.Invariant($"PILOT ore {revision} {seen} {x} {z} {a.Iron:F1} {a.Copper:F1} {a.Quartz:F1} {a.Graphite:F1} {a.Oil:F1} {a.Ready}"));
                    if(seen>=200 && (revision==2 || ready>=200)) break;
                }
                if(seen<200 || revision==4 && ready<200) throw new InvalidOperationException("Incomplete landing survey");
                Debug.Log($"PILOT surveyed {revision} {seen} ready {ready}");
            }
        }
    }
}
#endif
