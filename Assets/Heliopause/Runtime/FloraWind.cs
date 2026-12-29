using UnityEngine;

namespace Heliopause
{
    // Filter in the surface frame so a hull turn cannot swing the forest.
    // The weather clock also keeps shadow and colour submissions in phase.
    sealed class FloraWind
    {
        Vector3 trunk, bough, leaf, trunkRate, boughRate, leafRate;
        float last, water;
        int world = -1;

        // Slow surface wind towards the east and north.
        internal Vector2 Flow => new(trunk.x, trunk.z);

        public void Apply(Squall air, Quaternion inverse) =>
            Apply(air.Seconds, air.SurfaceWind, air.Drift, air.Rain, inverse);

        internal void Apply(float seconds, Vector3 wind, Vector3 drift, float rain, Quaternion inverse)
        {
            float dt = seconds - last;
            if (world != OceanWorld.World || dt < 0 || dt > 2)
            {
                world = OceanWorld.World;
                trunk = bough = leaf = wind;
                trunkRate = boughRate = leafRate = Vector3.zero;
                water = rain;
            }
            else if (dt > 0)
            {
                trunk = Vector3.SmoothDamp(trunk, wind, ref trunkRate, .72f, Mathf.Infinity, dt);
                bough = Vector3.SmoothDamp(bough, wind, ref boughRate, .43f, Mathf.Infinity, dt);
                leaf = Vector3.SmoothDamp(leaf, wind, ref leafRate, .22f, Mathf.Infinity, dt);
                // Drops accumulate faster than a wet canopy dries.
                float target = Mathf.Sqrt(Mathf.Clamp01(rain));
                water = Mathf.Lerp(water,target,1-Mathf.Exp(-dt/(water<target ? 1.3f : 12f)));
            }
            last = seconds;
            Shader.SetGlobalVector("_FloraWind", inverse * leaf);
            Shader.SetGlobalVector("_BoughWind", inverse * bough);
            Shader.SetGlobalVector("_TrunkWind", inverse * trunk);
            Shader.SetGlobalVector("_FloraDrift", new Vector4(
                drift.x % 2048, drift.z % 2048, water, rain));
        }
    }
}
