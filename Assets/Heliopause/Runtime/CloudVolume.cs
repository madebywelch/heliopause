using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Heliopause
{
    // One seamless volume per session. Precompute cellular distances once
    // instead of searching 27 neighbours per ray step in the atmosphere.
    [AutoStaticsCleanup]
    static partial class CloudVolume
    {
        const int Size = 48, Cells = 8;
        static readonly int Volume = Shader.PropertyToID("_WeatherVolume");
        static Texture3D volume;

        static int Cell(int x, int y, int z) => (x & 7) + Cells * ((y & 7) + Cells * (z & 7));

        public static void Bind()
        {
            if (volume) return;
            var rng = new System.Random(26743);
            float Unit() => (float)rng.NextDouble();
            var seeds = new Vector3[Cells * Cells * Cells];
            for (int i = 0; i < seeds.Length; ++i)
                seeds[i] = new Vector3(Unit(), Unit(), Unit());
            var voxels = new Color32[Size * Size * Size];
            int k = 0;
            for (int z = 0; z < Size; ++z)
            for (int y = 0; y < Size; ++y)
            for (int x = 0; x < Size; ++x)
            {
                const int width = Size / Cells;
                float px = (x % width + .5f) / width;
                float py = (y % width + .5f) / width;
                float pz = (z % width + .5f) / width;
                float first = 10, second = 10;
                for (int c = -1; c <= 1; ++c)
                for (int b = -1; b <= 1; ++b)
                for (int a = -1; a <= 1; ++a)
                {
                    var s = seeds[Cell(x / width + a, y / width + b, z / width + c)];
                    float dx = a + s.x - px, dy = b + s.y - py, dz = c + s.z - pz;
                    float d = dx*dx + dy*dy + dz*dz;
                    if (d < first) { second = first; first = d; }
                    else if (d < second) second = d;
                }
                float core = MathF.Sqrt(first);
                voxels[k++] = new Color(Unit(), 1 - .88f * core, MathF.Sqrt(second) - core, Unit());
            }
            volume = new Texture3D(Size, Size, Size, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.MipChain)
            {
                name = "Storm cells", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            volume.SetPixels32(voxels);
            volume.Apply(true, true);
            Shader.SetGlobalTexture(Volume, volume);
        }

        public static void Release()
        {
            if (!volume) return;
            Shader.SetGlobalTexture(Volume, null);
            if (Application.isPlaying) UnityEngine.Object.Destroy(volume);
            else UnityEngine.Object.DestroyImmediate(volume);
            volume = null;
        }
    }
}
