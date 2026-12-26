using System;
using UnityEngine;

namespace Heliopause
{
    // A directional spectrum in the planet frame. The renderer, hull and spray
    // all evaluate the same local projection, including near longitude wrap.
    public sealed class SeaState
    {
        const int Bands = 10;
        // Limit the largest wave to less than the water column. Deep water
        // retains the entire spectrum and its original pitch and roll.
        const float BreakingDepth = 7.5f;
        double eastM, northM;
        readonly Vector3[] bearings = new Vector3[Bands];
        readonly float[] phases = new float[Bands];
        readonly Vector4[] waves = new Vector4[Bands];
        int world = -1;
        uint seed;
        Vector4 offset;
        public float Mean { get; private set; }
        internal Vector3 SurfaceWind { get; private set; }

        void Generate(int body)
        {
            world = body;
            seed = OceanWorld.Seed(body);
            var random = new System.Random(unchecked((int)seed));
            float Unit() => (float)random.NextDouble();
            float angle = Unit() * 2 * Mathf.PI;
            for (int i = 0; i < Bands; i++)
            {
                // Spread the shorter trains through the wind sea. Long swells
                // cross at oblique angles instead of travelling in parallel.
                float a = angle + (i % 2 == 0 ? 1 : -1) * (.78f + .23f*i) * (.48f + Unit());
                bearings[i] = new Vector3(Mathf.Cos(a),Unit()-.5f,Mathf.Sin(a)).normalized;
                phases[i] = Unit() * 2 * Mathf.PI;
            }
        }

        public void Sample(double east, double north, Squall air, double seconds)
        {
            if (world != OceanWorld.World || seed != OceanWorld.Seed(world)) Generate(OceanWorld.World);
            eastM = east;
            northM = north;
            double lat = east/OceanWorld.Radius, lon = north/OceanWorld.Radius;
            double c = Math.Cos(lat), s = Math.Sin(lat), u = Math.Cos(lon), v = Math.Sin(lon);
            double x = OceanWorld.Radius*s, y = OceanWorld.Radius*(c*u-1), z = OceanWorld.Radius*c*v;
            Mean = OceanWorld.Waterline(east,north);
            offset = new Vector4((float)(east % 100),(float)(north % 100),
                (float)(east % 4000),(float)(north % 4000));
            // A crew member who just arrived from orbit has no history of
            // local gusts. Resolve the sea at the sampled column and time,
            // independent of the observer's altitude, drift or flight path.
            SurfaceWind = air.SurfaceWind;
            float storm = air.Storm;
            if (air.SharedSea)
            {
                var surface = Squall.Sample(new Vector3((float)x,(float)y,(float)z),(float)seconds,out _);
                SurfaceWind = surface.Wind;
                storm = surface.Storm;
            }
            float wind = Mathf.Clamp01((air.SharedSea ? SurfaceWind : air.Wind).magnitude / 18);
            float swell = OceanWorld.Swell(world,storm);
            float gravity = Orbit.GravityAt(0), k = .178f, amplitude = 1.02f*swell;
            for (int i = 0; i < Bands; i++)
            {
                var d = bearings[i];
                float kx = (float)(k*(d.x*c-s*(d.y*u+d.z*v)));
                float kz = (float)(k*(d.z*u-d.y*v));
                double omega = Math.Sqrt(gravity*k);
                double phase = phases[i] + k*(x*d.x+y*d.y+z*d.z) - omega*seconds;
                if (!air.SharedSea) phase -= (kx*air.Drift.x + kz*air.Drift.z) * (i < 3 ? .017 : .055);
                float strength = i < 3 ? 1 : .48f + .64f*wind;
                waves[i] = new Vector4(kx,kz,(float)Math.IEEERemainder(phase,2*Math.PI),amplitude*strength);
                amplitude *= .63f;
                k *= 1.414214f;
            }
        }

        // Hull, spray and rendering sample the same collision triangles.
        public float Surface(Vector3 point) => Surface(point, out _);

        public float Surface(Vector3 point, out float depth)
        {
            double east = eastM+point.x, north = northM+point.z;
            if (!OceanWorld.TryFloor(east,north,out float ground))
                ground = OceanWorld.ChartHeight(east,north);
            depth = Mean - OpenOcean.Draft - ground;
            if (depth <= 0) return Mean;
            float exposure = depth < BreakingDepth ? Mathf.Sin(depth*(Mathf.PI*.5f/BreakingDepth)) : 1;
            float height = 0;
            foreach (var w in waves)
            {
                float s = Mathf.Sin(point.x*w.x + point.z*w.y + w.z);
                height += w.w * (s + .24f*(s*s-.5f));
            }
            return Mean + height*exposure;
        }

        public void Upload()
        {
            Shader.SetGlobalVectorArray("_Swell",waves);
            Shader.SetGlobalVector("_SurfDomain",new Vector4(OpenOcean.Draft,Mathf.PI*.5f/BreakingDepth,OceanWorld.Spacing,BreakingDepth));
            Shader.SetGlobalVector("_WaveOffset",offset);
        }
    }
}
