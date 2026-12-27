using System;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Draws the sand around the observer on a one metre grid that follows the
    // relief map. Collision keeps the four metre triangles.
    sealed class DuneSkin : IDisposable
    {
        const int Quads = 192;
        const float Half = Quads / 2f;
        static readonly int Skin = Shader.PropertyToID("_DuneSkin");
        readonly Material material;
        readonly GraphicsBuffer order;

        public bool Shown { get; private set; }

        public DuneSkin(Material rock)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var shader = Resources.Load<Shader>("DuneSkin");
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("DuneSkin is missing or unsupported. Dune crests keep the contact mesh.");
                return;
            }
            material = new Material(shader);
            material.CopyMatchingPropertiesFromMaterial(rock);
            material.SetFloat("_SkinQuads", Quads);
            var indices = new int[6 * Quads * Quads];
            for (int i = 0, k = 0; k < indices.Length; i += (i + 2) % (Quads + 1) == 0 ? 2 : 1)
            {
                indices[k++] = i;
                indices[k++] = i + Quads + 1;
                indices[k++] = i + 1;
                indices[k++] = i + 1;
                indices[k++] = i + Quads + 1;
                indices[k++] = i + Quads + 2;
            }
            order = new GraphicsBuffer(GraphicsBuffer.Target.Index, indices.Length, 4);
            order.SetData(indices);
        }

        // Only where every corner is deep in the sand sea, so that no older ground
        // is left out, and only once the tiles beneath have all arrived.
        public void Update(double shipEast, double shipNorth, float altitude, Vector3 observer, float published)
        {
            Shown = false;
            if (material && published > 2 * Half && altitude + observer.y < 400)
            {
                double x = Math.Round((shipEast + observer.x) / Spacing) * Spacing, z = Math.Round((shipNorth + observer.z) / Spacing) * Spacing;
                Shown = true;
                for (int k = 0; k < 9 && Shown; k++)
                    Shown = DuneShare(x + Half * (k % 3 - 1), z + Half * (k / 3 - 1)) >= 1;
                if (Shown) Shader.SetGlobalVector(Skin, new Vector4((float)(x - shipEast), (float)(z - shipNorth), Half, 1));
            }
            if (!Shown) Shader.SetGlobalVector(Skin, Vector4.zero);
        }

        public void Draw(Transform ground)
        {
            if (!Shown) return;
            Graphics.RenderPrimitivesIndexed(new RenderParams(material)
            {
                worldBounds = new Bounds(ground.position, Vector3.one * 2000),
                shadowCastingMode = ShadowCastingMode.On, receiveShadows = true
            }, MeshTopology.Triangles, order, order.count);
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Skin, Vector4.zero);
            order?.Release();
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
