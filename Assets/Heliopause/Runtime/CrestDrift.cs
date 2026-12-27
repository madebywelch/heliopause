using System;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Sand torn off the brinks of nearby dunes in a strong wind. Each sheet hangs
    // from one stretch of crest found on the published contact triangles, and the
    // shader moves the grains along it.
    sealed class CrestDrift : IDisposable
    {
        const int Capacity = 1024, Reach = 32;
        const float Step = 11;
        static readonly int Sheets = Shader.PropertyToID("_CrestSheets"), Frame = Shader.PropertyToID("_CrestFrame"),
            Along = Shader.PropertyToID("_CrestWind");
        readonly Vector4[] sheets = new Vector4[Capacity];
        readonly Material dust;
        readonly GraphicsBuffer buffer;
        readonly MaterialPropertyBlock block = new();
        double east = double.NaN, north;
        float coverage;
        int count;
        bool blowing;
        Vector3 origin;

        public CrestDrift()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var shader = Resources.Load<Shader>("CrestDrift");
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("CrestDrift is missing or unsupported. Dunes will not smoke in the wind.");
                return;
            }
            dust = new Material(shader);
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Capacity, 16);
        }

        // The wind is in east and north metres a second.
        public void Update(double shipEast, double shipNorth, float altitude, Quaternion inverse, Vector3 observer,
            Vector2 wind, float rain, float published)
        {
            blowing = false;
            float strength = Mathf.InverseLerp(9, 19, wind.magnitude) * Mathf.Clamp01(1 - 3 * rain);
            if (!dust || strength <= 0 || altitude > LocalRange) return;
            double x = shipEast + observer.x, z = shipNorth + observer.z;
            double dx = x - east, dz = z - north;
            // Search again after a short walk, or when more ground has arrived.
            if (!(dx * dx + dz * dz < 50 * 50) || published > coverage + 40)
            {
                east = Math.Round(x / Step) * Step;
                north = Math.Round(z / Step) * Step;
                coverage = published;
                Find(wind.normalized);
            }
            if (count == 0) return;
            blowing = true;
            origin = inverse * new Vector3((float)(east - shipEast), -altitude, (float)(north - shipNorth));
            block.SetMatrix(Frame, Matrix4x4.TRS(origin, inverse, Vector3.one));
            block.SetVector(Along, new Vector4(wind.x, wind.y, strength, 0));
        }

        public void Draw()
        {
            if (!blowing) return;
            block.SetBuffer(Sheets, buffer);
            var options = new RenderParams(dust)
            {
                matProps = block, worldBounds = new Bounds(origin, Vector3.one * 900),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            };
            Graphics.RenderPrimitives(options, MeshTopology.Triangles, 6 * 8, count);
        }

        // A brink has gentle ground upwind and a steep fall within two strides.
        void Find(Vector2 way)
        {
            count = 0;
            for (int j = -Reach; j <= Reach; j++)
            for (int i = -Reach; i <= Reach && count < Capacity; i++)
            {
                double px = east + i * Step, pz = north + j * Step;
                // Most of the ground has no edge. Pass over it on two probes.
                if (!TryFloor(px - way.x * 4, pz - way.y * 4, out float before) ||
                    !TryFloor(px + way.x * 8, pz + way.y * 8, out float after) || before - after < 1.5f) continue;
                float best = 1.5f, at = 0, top = 0;
                for (float s = -Step / 2; s < Step / 2; s += 2)
                {
                    double e = px + way.x * s, n = pz + way.y * s;
                    if (!TryFloor(e, n, out float h) || !TryFloor(e + way.x * 5, n + way.y * 5, out float lee)
                        || !TryFloor(e - way.x * 5, n - way.y * 5, out float stoss)) continue;
                    float bend = 2 * h - lee - stoss;
                    if (bend <= best || h - lee < 1.6f || stoss > h + .4f) continue;
                    best = bend;
                    at = s;
                    top = h;
                }
                if (at == 0 && top == 0 || SandAt(World, px + way.x * at, pz + way.y * at).loose < .9f) continue;
                sheets[count++] = new Vector4(i * Step + way.x * at, top, j * Step + way.y * at,
                    Mathf.Repeat(i * .7549f + j * .5698f, 1));
            }
            buffer.SetData(sheets, 0, 0, count);
        }

        public void Dispose()
        {
            buffer?.Release();
            if (dust) UnityEngine.Object.Destroy(dust);
        }
    }
}
