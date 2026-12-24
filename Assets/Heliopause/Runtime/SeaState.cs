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
        Vector4 coast, offset;
        public float Mean { get; private set; }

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
            coast = world == 0 && y > -100
                ? new Vector4((float)x,(float)z,OceanWorld.ShelfInner,OceanWorld.ShelfOuter)
                : new Vector4(0,0,0,0);
            offset = new Vector4((float)(east % 100),(float)(north % 100),
                (float)(east % 4000),(float)(north % 4000));
            float wind = Mathf.Clamp01(air.Wind.magnitude / 18);
            float swell = world == 0 ? .80f + .25f*air.Storm : .41f + .20f*air.Storm;
            float gravity = Orbit.GravityAt(0), k = .178f, amplitude = 1.02f*swell;
            for (int i = 0; i < Bands; i++)
            {
                var d = bearings[i];
                float kx = (float)(k*(d.x*c-s*(d.y*u+d.z*v)));
                float kz = (float)(k*(d.z*u-d.y*v));
                double omega = Math.Sqrt(gravity*k);
                double phase = phases[i] + k*(x*d.x+y*d.y+z*d.z) - omega*seconds;
                phase -= (kx*air.Drift.x + kz*air.Drift.z) * (i < 3 ? .017 : .055);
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
            float level = 0, exposure = 1;
            if (coast.w > 0)
            {
                float x = point.x+coast.x, z = point.z+coast.y;
                float radius = Mathf.Sqrt(x*x+z*z);
                exposure = Mathf.SmoothStep(.13f,1,Mathf.InverseLerp(21,90,radius));
                level = -OceanWorld.ShelfDepth * Mathf.SmoothStep(1,0,Mathf.InverseLerp(coast.z,coast.w,radius));
            }
            double east = eastM+point.x, north = northM+point.z;
            if (!OceanWorld.TryFloor(east,north,out float ground))
                ground = OceanWorld.ChartHeight(east,north);
            depth = level - OpenOcean.Draft - ground;
            if (depth <= 0) return level;
            if (depth < BreakingDepth) exposure *= Mathf.Sin(depth*(Mathf.PI*.5f/BreakingDepth));
            float height = 0;
            foreach (var w in waves)
            {
                float s = Mathf.Sin(point.x*w.x + point.z*w.y + w.z);
                height += w.w * (s + .24f*(s*s-.5f));
            }
            return level + height*exposure;
        }

        public void Upload()
        {
            Shader.SetGlobalVectorArray("_Swell",waves);
            Shader.SetGlobalVector("_SurfDomain",new Vector4(OpenOcean.Draft,Mathf.PI*.5f/BreakingDepth,OceanWorld.Spacing,BreakingDepth));
            Shader.SetGlobalVector("_Shoal",coast);
            Shader.SetGlobalVector("_WaveScale",new Vector4(21,90,OceanWorld.ShelfDepth,Mean));
            Shader.SetGlobalVector("_WaveOffset",offset);
        }
    }
}
