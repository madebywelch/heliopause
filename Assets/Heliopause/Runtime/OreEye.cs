using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The glass ball under the nose of the van. It looks to both sides and tells ore by
    // the light that comes off it, so it only knows what shows at the surface. How far
    // that is depends on how high it hangs.
    sealed class OreEye
    {
        internal readonly struct Find
        {
            internal readonly Matter Ore;
            // Metres to the east and north when it was seen, and how wide the body is.
            internal readonly double East,North;
            internal readonly float Wide;
            internal Find(in Lode lode) => (Ore,East,North,Wide)=(lode.ore,lode.x,lode.z,lode.Girth);
        }

        internal const float Most=10000;
        // Small outcrops are told from the rock beside them only up to here.
        const float Fine=1200;
        const float Refresh=60;

        // Over the ground it sees fourteen times as far as it is high, and a little around a parked ship.
        internal static float Reach(Expedition game) => game.InOrbit || game.Altitude>12000 || !game.Power.Live ? 0 :
            Mathf.Clamp(350+14*Mathf.Max(0,game.Local.Clearance),350,Most);

        internal readonly List<Find> Finds=new();
        readonly List<Lode> near=new();
        (int world,ulong seed,double x,double z,float reach) taken=(-1,0,0,0,0);

        internal void Look(double east,double north,float reach)
        {
            // It is worth another look after some way, or once it sees a quarter further.
            if(taken.world==World && taken.seed==GroundKey(World) && Math.Abs(east-taken.x)<Refresh+.02f*reach && Math.Abs(north-taken.z)<Refresh+.02f*reach &&
                reach<=taken.reach*1.25f && reach>=taken.reach*.6f) return;
            taken=(World,GroundKey(World),east,north,reach);
            Finds.Clear();
            if(reach<=0) return;
            foreach(var camp in Strata.Camps(World,east,north))
                foreach(var lode in Strata.Mains(World,camp))
                    if(lode.show>0 && Away(lode.x,lode.z,lode.Girth,east,north)<reach*1.3f) Finds.Add(new(lode));
            Strata.Near(World,east,north,Mathf.Min(reach,Fine),near);
            foreach(var lode in near)
                if(lode.show>0 && lode.reach<=140 && lode.ore!=Matter.Quartz) Finds.Add(new(lode));
        }

        static double Around(double metres)
        {
            double turn=2*Math.PI*Radius;
            return metres-turn*Math.Round(metres/turn);
        }
        static double Away(double x,double z,float girth,double east,double north) => Math.Sqrt((x-east)*(x-east)+Around(z-north)*Around(z-north))-girth;
        internal static Vector2 From(in Find find,double east,double north) => new((float)(find.East-east),(float)Around(find.North-north));

        // On a dark screen. The stones themselves are mostly brown.
        internal static Color Tint(Matter ore) => ore switch
        {
            Matter.Copper=>new(.10f,.85f,.52f), Matter.Iron=>new(.95f,.22f,.12f), Matter.Gold=>new(1,.78f,.12f), Matter.Aluminium=>new(.98f,.52f,.30f),
            Matter.Graphite=>new(.52f,.56f,.62f), Matter.Zinc=>new(.80f,.62f,.20f), Matter.Nickel=>new(.55f,.85f,.18f), Matter.Tin=>new(.72f,.74f,.80f),
            Matter.Lithium=>new(.86f,.48f,.86f), Matter.Silver=>new(.86f,.90f,.98f), Matter.Uranium=>new(.85f,.95f,.10f), Matter.Chromite=>new(.40f,.42f,.90f),
            Matter.Opal=>new(.45f,.90f,.95f), Matter.Meteorite=>new(.70f,.52f,.42f), Matter.RareEarth=>new(1,.40f,.62f), Matter.Diamond=>new(.60f,.80f,1),
            Matter.Platinum=>new(.80f,.80f,.72f), Matter.Titanium=>new(.35f,.40f,.55f), _=>new(.85f,.85f,.80f)
        };
    }
}
