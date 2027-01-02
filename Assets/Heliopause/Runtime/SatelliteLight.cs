using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // The light a planet and its moon exchange, and the light on ground that
    // has no air above it.
    static class SatelliteLight
    {
        static readonly Color Earthlight=new(.62f,.80f,1);

        static Vector3 Tangent(Expedition game,Vector3 v)
        {
            double a=game.Latitude,b=game.SurfaceAngle,s=Math.Sin(b),c=Math.Cos(b);
            double along=v.y*c+v.z*s;
            return new((float)(v.x*Math.Cos(a)-along*Math.Sin(a)),
                (float)(v.x*Math.Sin(a)+along*Math.Cos(a)),(float)(v.z*c-v.y*s));
        }

        // Moonlight here: its direction in the tangent frame and its strength
        // beside the night floor, zero below the horizon or at new moon.
        internal static float Moon(Expedition game,out Vector3 direction)
        {
            direction=Vector3.down;
            const int moon=OceanWorld.PlanetCount;
            if(OceanWorld.World!=OceanWorld.Parent(moon) || game.InOrbit) return 0;
            double t=BinarySystem.Time;
            var up=Orbit.Radial(game.Latitude,game.SurfaceAngle)*(OceanWorld.Radius+game.Local.Position.y);
            var toward=math.normalize(BinarySystem.Separation(OceanWorld.World,moon,t)-up);
            direction=Tangent(game,new((float)toward.x,(float)toward.y,(float)toward.z));
            var sun=math.normalize(SolarSystem.Centre(t)-BinarySystem.Centre(moon,t));
            double phase=Math.Acos(math.clamp(-math.dot(toward,sun),-1,1));
            double lit=(Math.Sin(phase)+(Math.PI-phase)*Math.Cos(phase))/Math.PI;
            return (float)lit*SolarSystem.AtWorld(moon,t).Visibility*AboveHorizon(direction);
        }

        static float AboveHorizon(Vector3 direction) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.02f,.22f,direction.y));

        // After dark the scene's one directional light belongs to the moon.
        internal static void Moonlight(Expedition game,SolarLight star,Light lamp,Quaternion inverse,float cover)
        {
            float night=Mathf.InverseLerp(-.02f,-.10f,star.Direction.y);
            var direction=Vector3.down;
            float sky=night*(1-.9f*cover);
            float strength=night>0 ? Moon(game,out direction)*sky : 0;
            // Eyes can still pick out the bank by sky light when Cinder is
            // in shadow. Only direct moonlight should move the scene light.
            Shader.SetGlobalFloat("_GroundMoon",Mathf.Max(strength,.75f*sky*AboveHorizon(direction)));
            if(strength<=.01f) return;
            // Silver on water and stone, with the same perceived brightness.
            lamp.color=new Color(.80f,.82f,.84f);
            lamp.intensity+=.13f*strength;
            lamp.transform.rotation=inverse*Quaternion.LookRotation(-direction,
                direction.y>.998f?Vector3.forward:Vector3.up);
        }

        // Planet light as an eye sees it that has had time to adapt. The same
        // curve is PlanetShine in Airless.hlsl.
        static float Adapted(float shine) => .90f*Mathf.Sqrt(Mathf.Clamp01(shine/.16f));

        // No sky to fill the shadows. What reaches them comes off the sunlit
        // ground, from the planet overhead and from the stars.
        internal static void Airless(Expedition game,Light lamp,Quaternion inverse,bool reflections)
        {
            Shader.SetGlobalFloat("_GroundMoon",0);
            var star=SolarSystem.Observe(game);
            float shine=FlightScenery.Reflected(OceanWorld.World,BinarySystem.Time,out var axis);
            var overhead=Tangent(game,axis);
            float planet=shine*Mathf.Clamp01(overhead.y+.15f);
            float sun=star.Brightness*star.Visibility;
            // Once the star is down its lamp is free. The planet takes it, so
            // night has a light with a direction and shadows of its own.
            float dark=game.InOrbit ? 0 : Mathf.InverseLerp(-.012f,-.06f,star.Direction.y);
            // From orbit half the view is ground, lit from below the horizon on.
            float ground=.17f*sun*(game.InOrbit ? 2.4f*Mathf.Clamp01(.25f+.75f*star.Direction.y) : Mathf.Clamp01(star.Direction.y));
            Color fill=Earthlight*planet+new Color(1,.95f,.87f)*(.30f*ground);
            FlightScenery.Illuminate(star,0,fill+new Color(.010f,.011f,.013f));
            Shader.SetGlobalVector("_PlanetTint",new Vector4(Earthlight.r,Earthlight.g,Earthlight.b,dark));
            planet=Mathf.Lerp(planet,.16f*Adapted(planet),dark);
            VesselLighting.Ambient(inverse*Vector3.up,
                (Earthlight*planet+new Color(.004f,.004f,.005f)).gamma,
                (Earthlight*(.5f*planet)+new Color(1,.95f,.87f)*(.42f*ground)+new Color(.003f,.003f,.004f)).gamma,
                (new Color(1,.95f,.87f)*ground+Earthlight*(.16f*planet)).gamma,0);
            RenderSettings.fog=true; // Our shaders have no variant without it.
            RenderSettings.fogColor=Color.black;
            RenderSettings.fogDensity=0;
            RenderSettings.reflectionIntensity=reflections?1:.05f;
            lamp.color=new Color32(255,252,245,255);
            lamp.intensity=Mathf.Min(10,1.95f*sun);
            lamp.transform.rotation=inverse*Quaternion.LookRotation(-star.Direction,
                Mathf.Abs(star.Direction.y)>.998f?Vector3.forward:Vector3.up);
            if(dark>0)
            {
                lamp.color=Earthlight;
                lamp.intensity=1.95f*Adapted(shine)*dark*Mathf.Clamp01(overhead.y*12);
                lamp.transform.rotation=inverse*Quaternion.LookRotation(-overhead,overhead.y>.998f?Vector3.forward:Vector3.up);
            }
            Shader.SetGlobalVector("_MarineFog",Vector4.zero);
            Shader.SetGlobalVector("_FrontRain",new Vector4(0,0,0,15));
        }
    }
}
