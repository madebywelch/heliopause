using System;
using UnityEngine;

namespace Heliopause
{
    // Why an ore can be in a place. Each field runs from 0 to 1. This is the
    // only thing the ores know about the land, so a generator that computes
    // plates, volcanoes and rivers replaces OceanWorld.Causes and nothing else.
    readonly struct Cause
    {
        public readonly float Volcanic, Rift, Fold, Basin, Salt, Sand, Shield, Wet, Warm, Height;

        internal Cause(Vector3 district,float rain,float temperature,float height)
        {
            static float Ramp(float lo,float hi,float x)
            {
                float t=Math.Clamp((x-lo)/(hi-lo),0,1);
                return t*t*(3-2*t);
            }
            static float Side(float d) => Ramp(.05f,.17f,d);
            Volcanic=Side(-district.x);
            Basin=Side(district.x);
            Rift=Side(-district.y);
            Fold=Side(district.y);
            Salt=Side(-district.z);
            Sand=Side(district.z);
            Shield=1-Ramp(.10f,.18f,Math.Max(Math.Abs(district.x),Math.Max(Math.Abs(district.y),Math.Abs(district.z))));
            Wet=Ramp(.36f,.52f,rain);
            Warm=Ramp(.42f,.58f,temperature);
            Height=height;
        }
    }

    public static partial class OceanWorld
    {
        // The same rain and temperature that choose the plants in Habitat.
        internal static Cause Causes(int world,double east,double north)
        {
            var domain=Domain(world);
            var p=PointOn(world,east/RadiusOf(world),north/RadiusOf(world));
            var q=p*domain.w+(Vector3)domain;
            var r=RotateBand(q);
            float height=IntactHeight(world,east,north,120);
            float rain=.68f*Noise(r*.00145f)+.32f*Noise(q*.0067f);
            var zone=new ThermalZone(world,p.x/(float)RadiusOf(world),Noise(r*.00063f),height);
            return new Cause(District(q,r,RotateBand(r)),rain,zone.Temperature,height);
        }
    }
}
