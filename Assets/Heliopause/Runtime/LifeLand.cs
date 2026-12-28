using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The only place that reads the ground on behalf of the animals. A map that
    // another part of the game improves is taken up here, in one line, and every
    // herd follows it. Craters and weather are left out: both change in play,
    // and a herd must be where the seed says for everyone who arrives.
    internal static class LifeLand
    {
        // Slopes are read over the two terrain cells under a body.
        const float Reach=OceanWorld.Spacing;

        public static double Radius(int world) => OceanWorld.RadiusOf(world);

        static float Canopy(in Habitat h,double east,double north) => LifeNiche.Founding ? h.Crowding(0) : h.Abundance(0);
        static float Trail(double east,double north) => 999;
        static float Sand(in Habitat h) => h.Sand;

        // The ground at one point. Relief, Stream and Steep need the country
        // around it: LifeAtlas.Ground fills them where a survey exists.
        public static bool Sample(double east,double north,out LifeGround g)
        {
            g=default;
            if(!double.IsFinite(east) || !double.IsFinite(north)) return false;
            float height=IntactHeight(east,north);
            float x=(IntactHeight(east+Reach,north)-IntactHeight(east-Reach,north))/(2*Reach);
            float z=(IntactHeight(east,north+Reach)-IntactHeight(east,north-Reach))/(2*Reach);
            float grade=Mathf.Sqrt(x*x+z*z);
            var h=Habitat.Sample(east,north,height,new Vector3(-x,1,-z)/Mathf.Sqrt(1+grade*grade));
            g.Height=height;
            g.Life=h.Elevation;
            g.Water=height+OpenOcean.Draft-Waterline(east,north);
            g.Slope=Mathf.Atan(grade)*Mathf.Rad2Deg;
            g.Bedrock=h.Bedrock;
            g.Soil=h.Soil;
            g.Cracks=h.Cracks;
            g.Moisture=h.Moisture;
            g.Grass=LifeNiche.Founding ? h.Fertile : h.Grass;
            g.Fed=LifeNiche.Founding ? 1 : h.Turf;
            g.Canopy=Canopy(in h,east,north);
            g.Fringe=h.Fringe;
            g.Temperature=h.Zone.Temperature;
            if(World==2)
            {
                g.Mean=h.Zone.Celsius;
                g.Lichen=h.Abundance(2);
                g.Cushion=h.Abundance(1);
            }
            g.Frost=h.Zone.Frost;
            g.Heat=h.Zone.Heat;
            g.Wind=h.Wind;
            g.Sand=Sand(in h);
            g.Trail=Trail(east,north);
            g.Stream=g.Steep=999;
            return true;
        }

        // Slope alone, for searching out a crag.
        internal static float Slope(double east,double north)
        {
            float x=IntactHeight(east+Reach,north)-IntactHeight(east-Reach,north);
            float z=IntactHeight(east,north+Reach)-IntactHeight(east,north-Reach);
            return Mathf.Atan(Mathf.Sqrt(x*x+z*z)/(2*Reach))*Mathf.Rad2Deg;
        }

        // North runs round the world. Give a place the turn nearest to an eye.
        internal static double Nearest(double north,double eye)
        {
            double round=2*Math.PI*Radius(World);
            return north+round*Math.Round((eye-north)/round);
        }
    }
}
