using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What falls at one place, worked out from the seed, the place and the clock.
    // SnowField knows what lies there. Every player finds the same snow and nothing is sent for it.
    internal readonly struct SnowReading
    {
        internal readonly float Celsius; // Air at this height
        internal readonly float Frozen;  // Share of what falls that is still snow
        internal readonly float Flurry;  // Light snow under cloud too thin for rain
        internal readonly float Fall;    // Flakes in the air, from none to a blizzard

        // The wind carries a flake for kilometres before it lands, so snow falls
        // beside a broken cloud and not only under it. The front tells how much of
        // the wider sky is closed, and the nearest banks make it come and go.
        static float Overhead(in Squall.FrontReading front,int world,double east,double north,float seconds)
        {
            var from=-new Vector2(front.SurfaceWind.x,front.SurfaceWind.z).normalized;
            float cover=.16f*front.SnowCover;
            for(int i=0;i<6;i++)
            {
                float along=400+750*i, across=i==0 ? 0 : (i%2==0 ? 1 : -1)*(350+180*i);
                cover+=.14f*new Squall.FrontReading(world,Point((east+from.x*along-from.y*across)/Radius,
                    (north+from.y*along+from.x*across)/Radius),seconds,0).SnowCover;
            }
            return .2f*cover+.8f*Rise(-.1f,1.05f,front.Storm);
        }

        internal static float Rise(float from,float to,float x)
        {
            float t=Mathf.Clamp01((x-from)/(to-from));
            return t*t*(3-2*t);
        }

        // Seconds is the clock of the weather, epoch that of the sky. Without one it
        // is now.
        internal static float Temperature(int world,double east,double north,float ground,float altitude,double? epoch=null) =>
            WorldClimate.Celsius(world,east/RadiusOf(world),north/RadiusOf(world),ground,altitude,epoch??BinarySystem.Time);

        internal SnowReading(int world,double east,double north,float ground,float altitude,float seconds,in Squall.FrontReading front,double? epoch=null)
        {
            Celsius=Temperature(world,east,north,ground,altitude,epoch);
            Frozen=1-Rise(.3f,2.8f,Celsius);
            float below=1-Rise(front.CloudBase,front.CloudBase+540,altitude);
            Flurry=.17f*Rise(.03f,.18f,Overhead(front,world,east,north,seconds))*below*(1-front.Hazard.Hurricane);
            Fall=Frozen*Mathf.Clamp01(front.Rain+Flurry*(1-front.Rain));
        }

        internal static SnowReading At(int world,double east,double north,float ground,float altitude,float seconds) =>
            new(world,east,north,ground,altitude,seconds,new Squall.FrontReading(world,Point(east/Radius,north/Radius),seconds,altitude));

        internal static string Name(float celsius) => celsius<.8f ? "SNOW" : celsius<2.5f ? "SLEET" : "RAIN";

        // The word for the instruments, at the ground of a forecast.
        internal static string Name(int world,double latitude,double longitude)
        {
            double east=latitude*RadiusOf(world), north=longitude*RadiusOf(world);
            return Name(Temperature(world,east,north,world==World ? Mathf.Max(0,Height(east,north)) : 0,0));
        }
    }

    static class SnowCover
    {
        internal const float Gain=SnowField.Gain, Deep=SnowField.Deep;
        // Smooth plating lets most flakes slide or blow on. A ship needs five
        // minutes of heavy snow to turn white, not two.
        internal const float Hold=.4f;
    }

    // Snow on something that moves. Falling, blowing off and melting are solved
    // together, so a long frame or a fast clock ends at the same depth.
    internal struct SnowLoad
    {
        internal float Depth;

        static float Settle(float depth,float dt,float gain,float loss)
        {
            if(loss<1e-6f) return Mathf.Min(SnowCover.Deep,depth+gain*dt);
            double rest=gain/loss;
            return Mathf.Min(SnowCover.Deep,(float)(rest+(depth-rest)*Math.Exp(-loss*dt)));
        }

        // Wind over the surface in m/s, heat of its own from none to glowing.
        internal void Advance(float dt,float fall,float wind,float celsius,float heat,float grip=1)
        {
            if(!(dt>0) || !float.IsFinite(fall+wind+celsius+heat)) return;
            float blown=.002f*SnowReading.Rise(8,20,wind)+1.4f*SnowReading.Rise(24,70,wind);
            float melt=.004f*Mathf.Max(0,celsius-.5f)+.35f*Mathf.Clamp01(heat);
            Depth=Settle(Depth,dt,SnowCover.Gain*SnowCover.Hold*Mathf.Clamp01(fall)*grip,blown/grip+melt);
            if(Depth<.0005f && fall<=0) Depth=0;
        }
    }
}
