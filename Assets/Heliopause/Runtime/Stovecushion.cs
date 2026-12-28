using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal static partial class Stovecushion
    {
        // Old crowns take root only in the lee on the peat belt. A gust
        // changes their temperature, never their permanent address.
        internal static float Density(in Habitat bed)
        {
            if(bed.Grass<=.24f || bed.Soil<=.30f || bed.Wind>=.49f || bed.Sand>0 ||
                bed.Up<=.90f || bed.Clearance<=1.4f || bed.Bedrock>.44f) return 0;
            float mean=bed.Zone.Celsius;
            float belt=SnowReading.Rise(-5,-3,mean)*(1-SnowReading.Rise(6,8,mean));
            return .31f*belt*SnowReading.Rise(.24f,.66f,bed.Grass)*(1-SnowReading.Rise(.19f,.49f,bed.Wind));
        }

        // Soil under the skirt must follow the tangent at the root. At a
        // sharp crease one side might otherwise stick out above the floor.
        internal static bool Seated(double east,double north,float y,Vector3 up,float radius)
        {
            if(OverlapsRock(east,north,radius) || Uprooted(east,north)) return false;
            for(int i=0;i<8;i++)
            {
                float dx=radius*Cos(i*PI/4),dz=radius*Sin(i*PI/4);
                if(!TryFloor(east+dx,north+dz,out float ground) ||
                    Abs((ground-y)*up.y+dx*up.x+dz*up.z)>.11f*radius) return false;
            }
            return true;
        }

        // The lee face gets no direct heat. The full 10 to 15 degree
        // gain needs calm air and a sun high above the horizon.
        internal static float Gain(float sun,float visible,float cloud,float wind) =>
            14*visible*SnowReading.Rise(0,.80f,sun)*(1-.90f*cloud)*(1-.84f*SnowReading.Rise(2,11,wind));

        internal readonly struct Day
        {
            internal readonly float Air,Heat,Colour;
            internal readonly int Ripe;
            internal readonly Vector3 Sun;
            internal Day(double east,double north,float height,double seconds,double epoch,double phase)
            {
                double latitude=east/Radius,longitude=north/Radius;
                var day=WorldClimate.DayAt(2,latitude,longitude,height,epoch);
                var sky=SolarSystem.Surface(2,latitude,longitude,height,epoch);
                var air=new Squall.FrontReading(2,PointOn(2,latitude,longitude),(float)seconds,height);
                Air=day.Now;
                Sun=sky.Direction;
                Heat=Gain(Sun.y,sky.Visibility,air.Coverage,air.SurfaceWind.magnitude);
                // Count crossings of the local dawn. The fractional turn is
                // measured, so the mean period never chooses the hour of ripening.
                Ripe=(int)Math.Round(epoch/SolarSystem.DayOf(2)+day.Sunrise/day.Length-phase)&7;
                Colour=day.Sunlit ? 1-SnowReading.Rise(0,30*3600,(float)day.Sunset) : 1;
            }

            // Eight age classes on every plant. After seven nights the oldest
            // colours before sunset, stays frozen overnight and is replaced at dawn.
            internal float Fruit(uint seed) => ((Ripe+(int)(seed&7))&7)+.75f*Colour;
        }
    }
}
