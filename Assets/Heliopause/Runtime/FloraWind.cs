using UnityEngine;

namespace Heliopause
{
    // Filter in the surface frame so a hull turn cannot swing the forest.
    // The weather clock also keeps shadow and colour submissions in phase.
    sealed class FloraWind
    {
        Vector3 trunk, bough, leaf, trunkRate, boughRate, leafRate;
        float last;
        int world = -1;

        public void Apply(Squall air, Quaternion inverse)
        {
            float dt = air.Seconds - last;
            Vector3 wind = air.SurfaceWind;
            if (world != OceanWorld.World || dt < 0 || dt > 2)
            {
                world = OceanWorld.World;
                trunk = bough = leaf = wind;
                trunkRate = boughRate = leafRate = Vector3.zero;
            }
            else if (dt > 0)
            {
                trunk = Vector3.SmoothDamp(trunk, wind, ref trunkRate, .72f, Mathf.Infinity, dt);
                bough = Vector3.SmoothDamp(bough, wind, ref boughRate, .43f, Mathf.Infinity, dt);
                leaf = Vector3.SmoothDamp(leaf, wind, ref leafRate, .22f, Mathf.Infinity, dt);
            }
            last = air.Seconds;
            Shader.SetGlobalVector("_FloraWind", inverse * leaf);
            Shader.SetGlobalVector("_BoughWind", inverse * bough);
            Shader.SetGlobalVector("_TrunkWind", inverse * trunk);
            Shader.SetGlobalVector("_FloraDrift", new Vector4(
                air.Drift.x % 2048, air.Drift.z % 2048, 0, air.Rain));
        }
    }
}
