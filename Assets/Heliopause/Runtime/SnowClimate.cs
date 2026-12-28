using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What falls and what lies at one place, worked out from the seed, the place
    // and the clock. Every player finds the same snow and nothing is sent for it.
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
            float cover=.16f*front.Coverage;
            for(int i=0;i<6;i++)
            {
                float along=400+750*i, across=i==0 ? 0 : (i%2==0 ? 1 : -1)*(350+180*i);
                cover+=.14f*new Squall.FrontReading(world,Point((east+from.x*along-from.y*across)/Radius,
                    (north+from.y*along+from.x*across)/Radius),seconds,0).Coverage;
            }
            return .2f*cover+.8f*Rise(-.1f,1.05f,front.Storm);
        }

        internal static float Rise(float from,float to,float x)
        {
            float t=Mathf.Clamp01((x-from)/(to-from));
            return t*t*(3-2*t);
        }

        // Match Habitat, whose zones paint the ground, and Visor, which breathes
        // this air. Climbing cools it by a degree in 150 m.
        internal static float Temperature(int world,double east,double north,float ground,float altitude)
        {
            double radius=RadiusOf(world);
            var p=PointOn(world,east/radius,north/radius);
            var domain=Domain(world);
            var zone=new ThermalZone(world,p.x/(float)radius,Noise(RotateBand(p*domain.w+(Vector3)domain)*.00063f),ground);
            return Mathf.Lerp(-35,45,zone.Temperature)-.0065f*Mathf.Max(0,altitude-Mathf.Max(0,ground));
        }

        internal SnowReading(int world,double east,double north,float ground,float altitude,float seconds,in Squall.FrontReading front)
        {
            Celsius=Temperature(world,east,north,ground,altitude);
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

    // The fresh snow of the last hour at one place. The hour is cut at fixed
    // moments of the shared clock, so it does not matter who arrived when.
    internal sealed class SnowCover
    {
        internal const int Slots=40;
        internal const float Span=90;     // seconds
        internal const float Gain=.005f;  // depth a second in the heaviest fall
        internal const float Deep=1.6f;
        // Smooth plating lets most flakes slide or blow on. A ship needs five
        // minutes of heavy snow to turn white, not two.
        internal const float Hold=.4f;
        readonly float[] fell=new float[Slots];
        long latest=long.MinValue;
        int known, world=-1;
        double east, north;

        // One is a closed cover over level ground. It is given as cold ground
        // keeps it. The shaders melt it where a slope or a valley is warmer.
        internal float Depth { get; private set; }

        internal static float Fell(int world,double east,double north,long slot)
        {
            var point=Point(east/Radius,north/Radius);
            float seconds=slot*Span;
            var front=new Squall.FrontReading(world,point,seconds,0);
            var air=new SnowReading(world,east,north,0,0,seconds,front);
            // Showers in mild air feed the snow on the hills around. Thin cloud
            // there drops nothing that arrives.
            return Mathf.Clamp01(front.Rain+air.Flurry*(1-front.Rain)*(1-SnowReading.Rise(2,9,air.Celsius)));
        }

        // Wind packs it and the sun takes it within the hour.
        static float Weight(double age) => (float)Math.Min(1,age/Span)*Mathf.Exp((float)(-age/3000));

        // A few moments a frame. Returns true once the whole hour is known.
        internal bool Tick(int planet,double x,double z,double seconds,int work)
        {
            // Everyone within this square works out the very same numbers.
            const double Cell=50;
            x=Math.Round(x/Cell)*Cell;
            z=Math.Round(z/Cell)*Cell;
            // A fast ship finishes one square before it takes up the next.
            if(known is >0 and <Slots && planet==world && Math.Abs(x-east)+Math.Abs(z-north)<2000) (x,z)=(east,north);
            long now=(long)Math.Floor(seconds/Span);
            bool whole=known==Slots && planet==world && x==east && z==north && now>=latest && now-latest<Slots;
            if(!whole && (now!=latest || planet!=world || x!=east || z!=north)) known=0;
            // The hour is a ring that moves with the clock. Only new moments are read.
            if(whole) for(long s=latest+1;s<=now;s++) fell[Ring(s)]=Fell(planet,x,z,s);
            (world,east,north,latest)=(planet,x,z,now);
            for(;known<Slots && work>0;known++,work--) fell[Ring(now-known)]=Fell(planet,x,z,now-known);
            if(known<Slots) return false;
            double sum=0;
            for(int i=0;i<Slots;i++) sum+=fell[Ring(now-i)]*Weight(seconds-(now-i)*(double)Span);
            Depth=Mathf.Min(Deep,(float)(sum*Gain*Span));
            return true;
        }

        static int Ring(long slot) => (int)((slot%Slots+Slots)%Slots);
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
