using System;
using UnityEngine;

namespace Heliopause
{
    // How far into the cold plants go. It depends on the temperature of the place
    // alone: half on its mean over the years, which is what the ground keeps below
    // the first hand's breadth, and half on the coldest hour of its day, which is
    // what kills soft leaves. Trees give up first, then ferns and broad leaves,
    // then turf and sedge. Beyond that the ground stays frozen and bare. Match
    // PlantHold in Geology.hlsl.
    internal static class PlantLine
    {
        // Degrees where the last one stands and where the cold takes none.
        const float TreesEnd=2, TreesFull=8, FernsEnd=0, FernsFull=5.5f, TurfEnd=-5, TurfFull=1;

        // How far the end of the night lies below the mean where the sun climbs to
        // the zenith.
        static readonly float[] night=new float[OceanWorld.WorldCount];
        internal static float Night(int world)
        {
            if(night[world]<=0 && OceanWorld.HasAir(world))
                night[world]=WorldClimate.Mean(world)-WorldClimate.Range(world).night;
            return night[world];
        }

        // The axis of the way round the sun and half that depth, for the shaders.
        internal static Vector4 Shade(int world) => new((float)BinarySystem.Pole.x,(float)BinarySystem.Pole.y,
            (float)BinarySystem.Pole.z,.5f*Night(world));

        // Point is that of OceanWorld.PointOn.
        internal static float Warmth(int world,in ThermalZone zone,Vector3 point)
        {
            float radius=(float)OceanWorld.RadiusOf(world);
            var axis=BinarySystem.Pole;
            float low=(point.x*(float)axis.x+(point.y+radius)*(float)axis.y+point.z*(float)axis.z)/radius;
            return zone.Celsius-.5f*Night(world)*Mathf.Sqrt(Mathf.Max(0,1-low*low));
        }

        // Share of a kind that the cold leaves standing. Fungi go as far as turf does.
        internal static float Hold(int kind,float warmth) => kind switch
        {
            0 => Rise(TreesEnd,TreesFull,warmth),
            1 or 2 => Rise(FernsEnd,FernsFull,warmth),
            _ => Rise(TurfEnd,TurfFull,warmth)
        };

        // Rooting follows mean climate. A long Lumen night closes the plants in place.
        internal static float Mantle(float mean) => Rise(-7,-3,mean)*(1-Rise(15,18,mean));

        static float Rise(float from,float to,float x)
        {
            float t=Mathf.InverseLerp(from,to,x);
            return t*t*(3-2*t);
        }
    }
}
