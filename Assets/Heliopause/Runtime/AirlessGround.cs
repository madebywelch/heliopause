using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Swap the material of the streamed ground when the world underfoot
    // loses its air. Both shaders draw the same tiles and approach grid.
    [AutoStaticsCleanup]
    static partial class AirlessGround
    {
        static Shader regolith;
        // What the two materials wear under an atmosphere. The far one blends.
        static Shader near, far;

        internal static void Dress(Material material, bool distant)
        {
            if (!regolith) regolith = Resources.Load<Shader>("AirlessGround");
            ref Shader own = ref distant ? ref far : ref near;
            if (!own && material.shader != regolith) own = material.shader;
            var wanted = HasAir(World) || !regolith ? own : regolith;
            if (!wanted || material.shader == wanted) return;
            int queue = material.renderQueue;
            material.shader = wanted;
            // A new shader resets its queue and the disabled prepass.
            material.renderQueue = queue;
            material.SetShaderPassEnabled("DepthOnly", false);
            if (!distant || wanted != regolith) return;
            material.SetFloat("_RockSource", (float)BlendMode.SrcAlpha);
            material.SetFloat("_RockDest", (float)BlendMode.OneMinusSrcAlpha);
        }
    }

    sealed partial class IslandStream
    {
        sealed partial class Groundwork
        {
            // Young craters throw blocks out to twice their radius. Elsewhere a
            // few stones lie where some forgotten blow dropped them.
            void Boulders(System.Random random)
            {
                float Unit() => (float)random.NextDouble();
                uint seed = Seed(Planet);
                double radius = RadiusOf(Planet);
                float rubble = 0;
                for (int i = 0; i < 9; i++)
                    rubble = Mathf.Max(rubble, Rubble(PointOn(Planet, (x0 + .17 + .33 * (i % 3)) * Side / radius,
                        (z0 + .17 + .33 * (i / 3)) * Side / radius), seed, (float)radius));
                int count = 4 + (int)(5 * Unit() * Unit()) + (int)(74 * rubble), spent = 0;
                for (int i = 0; i < count && spent < 4500; i++)
                {
                    float x = Side * Unit(), z = Side * Unit();
                    float near = Rubble(PointOn(Planet, (x0 * (double)Side + x) / radius, (z0 * (double)Side + z) / radius), seed, (float)radius);
                    if (i > 8 && Unit() > near) continue;
                    // Few large ones among many small, as fragments break.
                    float size = Mathf.Min(.22f / Mathf.Pow(Mathf.Max(.02f, Unit()), .62f), .5f + 3.6f * near);
                    float edge = Mathf.Min(Mathf.Min(x, Side - x), Mathf.Min(z, Side - z));
                    size = Mathf.Min(size, .66f * (Spacing + edge));
                    float height = size * (.75f + .7f * Unit());
                    var before = Reach;
                    Seat(x, z, 0);
                    footprint.Add(new Vector3(x, size * 1.72f, z));
                    fractures.Rock(random, new Vector3(x, Ground(x, z) - height * (.15f + .3f * Unit()), z), size,
                        size * (.62f + .36f * Unit()), height, 2 * Mathf.PI * Unit(), size > .8f ? 10 : 7);
                    spent += fractures.Count - before.Rock;
                    if (Taken(x, z, size * 1.72f)) Recall(before);
                }
            }
        }
    }
}
