using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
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
        static readonly int Skin = Shader.PropertyToID("_DuneSkin"), Cuts = Shader.PropertyToID("_DuneCuts"), Cut = Shader.PropertyToID("_DuneCut");
        readonly Material material;
        readonly GraphicsBuffer order;
        readonly Texture2D cuts;
        readonly Vector2[] moved = new Vector2[(Quads + 1) * (Quads + 1)];
        double east = double.NaN, north;
        Vector2 place; // Middle from the ship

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
            cuts = new Texture2D(Quads + 1, Quads + 1, GraphicsFormat.R32G32_SFloat, TextureCreationFlags.None)
                { name = "Holes in the sand", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            material.SetTexture(Cuts, cuts);
            material.SetFloat(Cut, 0);
        }

        // Added to the second number at every corner of a square that somebody has
        // dug open. DugGround draws those, and the skin leaves them out.
        public const float Open = 1000;

        // Gives this grid the metre lattice of every hole that it covers, which the
        // four-metre bed cannot hold. Each tile fills in its own part. Lay returns
        // false for a tile that is whole.
        public delegate bool Lay(double east, double north, Vector2[] into, int row);

        public void Carve(bool fresh, double shipEast, double shipNorth, Lay lay)
        {
            if (!Shown) { east = double.NaN; return; }
            double x = shipEast + place.x - Half, z = shipNorth + place.y - Half;
            if (!fresh && Math.Abs(x - east) < .5 && Math.Abs(z - north) < .5) return;
            (east, north) = (x, z);
            Array.Clear(moved, 0, moved.Length);
            bool any = lay(Math.Round(x), Math.Round(z), moved, Quads + 1);
            material.SetFloat(Cut, any ? 1 : 0);
            if (!any) return;
            cuts.SetPixelData(moved, 0);
            cuts.Apply(false);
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
                place = new Vector2((float)(x - shipEast), (float)(z - shipNorth));
                if (Shown) Shader.SetGlobalVector(Skin, new Vector4(place.x, place.y, Half, 1));
            }
            if (!Shown) Shader.SetGlobalVector(Skin, Vector4.zero);
        }

        public void Draw(Transform ground)
        {
            if (!Shown) return;
            Graphics.RenderPrimitivesIndexed(new RenderParams(material)
            {
                worldBounds = new Bounds(ground.position, Vector3.one * 2000),
                shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, layer = Sightlines.Landscape
            }, MeshTopology.Triangles, order, order.count);
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Skin, Vector4.zero);
            order?.Release();
            if (cuts) UnityEngine.Object.Destroy(cuts);
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
