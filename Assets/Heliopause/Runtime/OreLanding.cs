using System;
using System.Collections.Generic;

namespace Heliopause
{
    public static partial class Strata
    {
        internal struct LandingOres
        {
            internal float Iron,Copper,Quartz,Graphite,Oil;
            internal Place Rust;
            internal bool Ready => Iron<=150 && Copper<=1500 && Quartz<=1500 && Graphite<=1500 && Oil<=1500;
        }

        // Run after terrain selection. Reject a barren clearing with the
        // small circle first. Only finalists need the full Swift pulse.
        internal static bool IronNear(double east,double north) =>
            AroundLanding(east,north,true).Iron<=150;

        internal static LandingOres AroundLanding(double east,double north,bool ironOnly=false)
        {
            const float missing=float.PositiveInfinity;
            var result=new LandingOres { Iron=missing,Copper=missing,Quartz=missing,Graphite=missing,Oil=missing };
            float reach=ShipType.Swift.OreRange;
            var veins=new List<Lode>();
            PulseVeins.Search(0,east,north,ironOnly?150+Widest:reach,veins);
            float Distance(double x,double z) => (float)Math.Sqrt((x-east)*(x-east)+(z-north)*(z-north));
            foreach(var body in veins)
            {
                if(ironOnly && body.ore!=Matter.Iron) continue;
                if(body.ore is not (Matter.Iron or Matter.Copper or Matter.Quartz or Matter.Graphite)) continue;
                if(!PulseVeins.Outcrop(0,body,out var x,out var z)) continue;
                float d=Distance(x,z);
                if(d>reach) continue;
                switch(body.ore)
                {
                    case Matter.Iron when d<result.Iron:
                        result.Iron=d;
                        result.Rust=new Place(0,x,z,0);
                        break;
                    case Matter.Copper: result.Copper=Math.Min(d,result.Copper); break;
                    case Matter.Quartz: result.Quartz=Math.Min(d,result.Quartz); break;
                    case Matter.Graphite: result.Graphite=Math.Min(d,result.Graphite); break;
                }
            }
            if(!ironOnly && Regional(0))
            {
                var bed=Pools.NearestVent(east,north,reach);
                if(bed.Seep) result.Oil=Distance(bed.East,bed.North);
            }
            return result;
        }
    }
}
