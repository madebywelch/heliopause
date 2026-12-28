using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static class Raintripe
    {
        internal const float Year=365.25f*86400;
        internal const float Reach=.32f;

        // Toward the equator of Lumen's orbit, not the map equator.
        // Below the cold rim only scattered crusts on steep sunny rock
        // get enough warmth to open. They stay small even in summer.
        internal static float Range(float mean,Vector3 normal,Vector3 point)
        {
            if(mean>=18 || mean<=-9) return 0;
            float hold=1-SnowReading.Rise(15,18,mean);
            if(mean>=-3) return hold;
            float radius=(float)RadiusOf(2);
            var up=point/radius+Vector3.up;
            var north=new Vector3(0,-up.z,up.y).normalized;
            var east=Vector3.Cross(up,north);
            var axis=WorldClimate.Poles(2);
            var pole=new Vector3(axis.y,axis.z,axis.w);
            var equator=-Mathf.Sign(Vector3.Dot(pole,up))*pole;
            float aspect=Vector3.Dot(equator,normal.x*east+normal.z*north);
            float sun=SnowReading.Rise(-.14f,.24f,aspect);
            float crumbs=.12f*SnowReading.Rise(-9,-7,mean)*SnowReading.Rise(.20f,.50f,aspect)*
                (1-SnowReading.Rise(.73f,.84f,normal.y));
            if(mean< -7) return crumbs;
            return Mathf.Lerp(crumbs,Mathf.Lerp(sun,1,SnowReading.Rise(-5,-3,mean)),SnowReading.Rise(-7,-5,mean));
        }

        // Keep the entire rosette on one published triangle. The neighbouring
        // face may be a different plane, even on an otherwise gentle slope.
        internal static bool Seated(double east,double north)
        {
            double x=east-Spacing*Math.Floor(east/Spacing);
            double z=north-Spacing*Math.Floor(north/Spacing);
            return Math.Min(x,z)>Reach && Math.Max(x,z)<Spacing-Reach && Math.Abs(x+z-Spacing)>Reach*1.414214f;
        }

        // Retain three hours of sun on the rock. Lumen's day lasts over
        // 300 hours, but the moon can cross the sun in half an hour. Sample
        // on that shorter clock and weight the two partial intervals.
        internal static Vector3 Warmth(double latitude,double longitude,float ground,double skyTime,double epoch)
        {
            const double step=1800;
            double mark=Math.Floor(skyTime/step)*step;
            float f=(float)((skyTime-mark)/step);
            var point=PointOn(2,latitude,longitude);
            Vector3 heat=default;
            for(int i=0;i<=6;i++)
            {
                double at=mark-step*i;
                var sun=SolarSystem.Surface(2,latitude,longitude,ground,epoch+(at-skyTime));
                if(sun.Visibility<=0 || sun.Direction.y<=0) continue;
                float cover=Squall.Falls(2,point,(float)at).cover;
                float weight=i==0?f:i==6?1-f:1;
                heat+=sun.Direction*(weight*sun.Visibility*(1-.8f*cover));
            }
            return heat/6;
        }

        // A new visitor must see what a long-time observer sees even while
        // the snow maps are being drawn. Replay the same weather at the
        // stand, on fixed two-minute marks. Keep only the two bracketing
        // values, independent of the order in which patches stream in.
        internal struct Film
        {
            const double Step=120;
            double at, lead;
            float left,right;
            int version;
            bool known;

            static float Read(double x,double z,double seconds,double epochOffset,bool meltOnly)
            {
                var sky=SnowField.Sky.At(2,epochOffset,seconds);
                double radius=RadiusOf(2);
                var cell=new SnowField.Cell(sky,z/radius,x/radius,meltOnly);
                return Hydrated(cell.Since(seconds,Step).Wet);
            }

            internal float Sample(double x,double z,double seconds,double epoch,bool meltOnly)
            {
                double mark=Math.Floor(seconds/Step)*Step;
                double drift=Math.Round(epoch-seconds);
                bool sameSky=known && drift==lead && version==WeatherDebug.Version;
                if(!sameSky || mark!=at)
                {
                    // The six-hour window changes at each mark. Both visitors
                    // must use the very same window for a shared endpoint.
                    // Interpolate only completed intervals, never future rain.
                    left=sameSky && mark==at+Step ? right : Read(x,z,mark-Step,drift,meltOnly);
                    right=Read(x,z,mark,drift,meltOnly);
                    at=mark;
                    lead=drift;
                    version=WeatherDebug.Version;
                    known=true;
                }
                return Mathf.Lerp(left,right,(float)((seconds-at)/Step));
            }
        }

        // SnowField integrates the last six hours of actual precipitation.
        // A shower can fill the lobes in minutes. Water held in the margins
        // is lost over several hours as the surface film dries exponentially.
        // Interpolate the fraction absorbed, which can advance by at most
        // one thirtieth in four seconds even in a sudden downpour.
        internal static float Hydrated(float film) =>
            film>0 ? SnowReading.Rise(-8,-.85f,Mathf.Log(film)) : 0;

        internal static float Open(float hydration,float surface) =>
            surface>0 ? hydration*SnowReading.Rise(0,2,surface) : 0;
    }
}
