using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Heliopause
{
    // Seamless volumes shared across worlds. Precompute cellular distances once
    // instead of searching 27 neighbours per ray step in the atmosphere.
    [AutoStaticsCleanup]
    static partial class CloudVolume
    {
        const int Size = 48, Cells = 8;
        static readonly int Volume = Shader.PropertyToID("_WeatherVolume");
        static readonly int Clouds = Shader.PropertyToID("_CloudTexture");
        static Texture3D volume, clouds;

        static int Cell(int x, int y, int z) => (x & 7) + Cells * ((y & 7) + Cells * (z & 7));

        // Trilinear interpolation of independent coarse lattices gives the
        // clouds coherent shapes without changing the noise used by the sea.
        static float Smooth(float t) => t * t * (3 - 2 * t);
        static float Mix(float a, float b, float t) => a + t * (b - a);
        static float Band(Color32[] field, int period, int x, int y, int z)
        {
            int i = x / period, j = y / period, k = z / period;
            int cells = Size / period;
            float u = Smooth((x % period + .5f) / period);
            float v = Smooth((y % period + .5f) / period);
            float w = Smooth((z % period + .5f) / period);
            int offset = cells * cells * Size;
            float Row(int b, int c)
            {
                int start = offset + cells * (b % cells + cells * (c % cells));
                return Mix(field[start + i].r, field[start + (i + 1) % cells].r, u);
            }
            return Mix(Mix(Row(j,k), Row(j+1,k), v), Mix(Row(j,k+1), Row(j+1,k+1), v), w) / 255f;
        }

        static Texture3D Upload(int id, string name, Color32[] data)
        {
            var texture = new Texture3D(Size, Size, Size, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.MipChain)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            texture.SetPixels32(data);
            texture.Apply(true, true);
            Shader.SetGlobalTexture(id, texture);
            return texture;
        }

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
            volume = Upload(Volume, "Storm cells", voxels);
            var cloudData = new Color32[voxels.Length];
            k = 0;
            for (int z = 0; z < Size; ++z)
            for (int y = 0; y < Size; ++y)
            for (int x = 0; x < Size; ++x)
            {
                // Smooth broad masses, cellular lobes, fine erosion and a
                // decorrelated warp. All four frequencies divide the tile.
                var cell = voxels[k];
                float mass = .47f * Band(voxels,12,x,y,z) + .32f * Band(voxels,6,x,y,z)
                           + .14f * Band(voxels,3,x,y,z) + .07f * Band(voxels,2,x,y,z);
                float warp = .70f * Band(voxels,8,z,x,y) + .30f * Band(voxels,4,z,x,y);
                cloudData[k++] = new Color(mass,cell.g / 255f,cell.b / 255f,warp);
            }
            clouds = Upload(Clouds, "Cloud banks", cloudData);
        }

        static void Free(int id, ref Texture3D texture)
        {
            if (!texture) return;
            Shader.SetGlobalTexture(id, null);
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
            texture = null;
        }

        public static void Release()
        {
            Free(Volume, ref volume);
            Free(Clouds, ref clouds);
        }
    }
}
