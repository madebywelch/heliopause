using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class WorldClimate
    {
        // Survey once on Ochre, then read many hours without probing terrain again.
        // East and north are map metres, as for Habitat.Sample.
        public sealed class OchreAir
        {
            const int Directions=8;
            const int Home=OchreStorms.World;
            readonly double latitude,longitude;
            readonly float ground;
            internal float Floor => ground;
            readonly Vector3 point;
            readonly Vector2[] water=new Vector2[Directions],brine=new Vector2[Directions];
            readonly float local;

            // Life that must stand where the seed says samples undug ground and natural weather.
            readonly bool intact;

            public OchreAir(double east,double north,bool intact=false)
            {
                this.intact=intact;
                if(World!=Home) throw new InvalidOperationException("Survey Ochre air on Ochre");
                latitude=east/Radius;
                longitude=north/Radius;
                point=Point(latitude,longitude);
                local=Source(east,north,out ground);
                if(local==1) return;
                // Eight bearings, logarithmic spacing from the bank to the dry plain.
                // Longitude metres contract towards the poles.
                double scale=Math.Max(.001,Math.Cos(latitude));
                for(int i=0;i<Directions;i++)
                {
                    double angle=i*2*Math.PI/Directions;
                    var direction=new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle));
                    for(int d=4;d<=2048;d*=2)
                    {
                        var offset=direction*d;
                        float source=Source(east+offset.x,north+offset.y/scale,out _);
                        if(source==1) { water[i]=offset; break; }
                        if(source>0 && brine[i]==default) brine[i]=offset;
                    }
                }
            }

            // Lakes and sea share the still waterline. Habitat moisture is a
            // proxy for exposed brine. Dry crust contributes no vapour.
            float Source(double east,double north,out float height)
            {
                height=0;
                Vector3 up;
                if(intact)
                {
                    height=LifeTown.Floor(east,north,out up);
                    if(height<-OpenOcean.Draft) return 1;
                }
                else
                {
                    if(!TryLand(east,north,out float deck,out up)) return 1;
                    height=deck+LandingGear.Feet[0].y;
                }
                var h=Habitat.Sample(east,north,height,up);
                return h.Region.Marsh>.5f && h.Rock<=.55f && h.Sand<=.5f && h.Moisture>=.5f ? Brine : 0;
            }

            // Greenspan (1977), table 2: saturated NaCl at 20 C, 75.47% RH.
            const float Brine=.755f, Desert=.20f;

            // Model assumptions: excess humidity falls by e in 500 m.
            // A source upwind reaches up to a third farther.
            static float Reach(Vector2 offset,Vector2 drift)
            {
                if(offset==default) return 0;
                return Mathf.Exp(-(offset.magnitude+Vector2.Dot(offset,drift))/500);
            }

            internal float Damp(Vector3 wind)
            {
                var drift=Vector2.ClampMagnitude(new Vector2(wind.x,wind.z)/10,1)*.25f;
                float rh=Mathf.Max(Desert,local);
                for(int i=0;i<Directions && rh<1;i++)
                {
                    rh=Mathf.Max(rh,Mathf.Lerp(Desert,1,Reach(water[i],drift)));
                    rh=Mathf.Max(rh,Mathf.Lerp(Desert,Brine,Reach(brine[i],drift)));
                }
                return rh;
            }

            // Solar epoch and Squall seconds can start at different times.
            public Dew At(double epoch,double weatherSeconds)
            {
                var day=DayAt(Way(Home,epoch),Home,latitude,longitude,ground);
                var air=new Squall.FrontReading(Home,point,(float)weatherSeconds,ground,natural: intact);
                return new Dew(Damp(air.SurfaceWind),day.At(0),day.Sun(),air.Coverage,air.SurfaceWind.magnitude);
            }
        }

        public readonly struct Dew
        {
            public readonly float Damp,Air,Ground,DewPoint;
            public readonly bool GroundFog;
            internal readonly float FogDensity;
            public bool FreezingFog => GroundFog && Air<0;

            internal Dew(float damp,float air,float sun,float cover,float speed)
            {
                Damp=damp;
                Air=air;
                // Magnus over liquid water (NPL Guide to the Measurement of Humidity).
                // Extrapolated outside -45..60 C. Fog here means liquid droplets.
                float g=Mathf.Log(damp)+17.62f*air/(243.12f+air);
                DewPoint=243.12f*g/(17.62f-g);
                // The open-air curve has no separate skin temperature. Allow up
                // to 4 C of radiative cooling on clear still nights (Met Office
                // ground frost guidance), fading at dusk and in moving air.
                float cooling=4*Mathf.Clamp01(-sun*10)*(1-cover)*Mathf.Clamp01(1-speed/6);
                Ground=air-cooling;
                GroundFog=sun<0 && cover<.25f && speed<3 && Ground<DewPoint;
                FogDensity=GroundFog ? Mathf.Clamp01((DewPoint-Ground)/1.2f)*
                    Mathf.Clamp01((.25f-cover)*16)*Mathf.Clamp01((3-speed)/1.5f) : 0;
            }
        }
    }
}
