using Unity.Collections;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // A range between the player and a low sun puts the ship, the plants and the
    // ground around them in its shade. The ranges themselves keep the full sun
    // and look up their own shade, so a summit still glows over a dark valley.
    [AutoStaticsCleanup]
    static partial class HillShade
    {
        const int Steps = 32, Rest = 6; // samples along the ray, frames between walks
        static readonly int Full = Shader.PropertyToID("_UplandLight");
        static float shown = 1, target = 1;
        static int wait;
        static ulong terrain;

        internal static void Apply(Light sun, double east, double north, float eye, Vector3 toward, float dt)
        {
            var light = sun.color.linear * sun.intensity;
            Shader.SetGlobalVector(Full, new Vector4(light.r, light.g, light.b));
            if (!OceanWorld.Highland(OceanWorld.World)) { shown = 1; terrain = OceanWorld.GroundKey(OceanWorld.World); return; }
            if (--wait <= 0 || terrain != OceanWorld.GroundKey(OceanWorld.World))
            {
                wait = Rest;
                target = eye < 5200 && toward.y > -.02f ? Walk(east, north, eye, toward) : 1;
                if (terrain != OceanWorld.GroundKey(OceanWorld.World)) shown = target;
                terrain = OceanWorld.GroundKey(OceanWorld.World);
            }
            shown = Mathf.MoveTowards(shown, target, dt * .5f);
            sun.intensity *= shown;
        }

        static float Walk(double east, double north, float eye, Vector3 toward)
        {
            using var points = new NativeArray<double2>(Steps, Allocator.TempJob);
            using var ground = new NativeArray<Relief.Terrain>(Steps, Allocator.TempJob);
            var place = points;
            float flat = Mathf.Max(1e-4f, new Vector2(toward.x, toward.z).magnitude), far = 40;
            for (int i = 0; i < Steps; i++, far *= 1.24f)
                place[i] = new double2(east + toward.x / flat * far, north + toward.z / flat * far);
            ReliefMap.Sample(points, ground, 60);
            float blocked = -1;
            far = 40;
            for (int i = 0; i < Steps; i++, far *= 1.24f)
                blocked = Mathf.Max(blocked, (ground[i].height - far * far / (2 * (float)OceanWorld.Radius) - eye) / far - toward.y / flat);
            return Mathf.SmoothStep(1, 0, Mathf.InverseLerp(-.03f, .03f, blocked));
        }
    }
}
