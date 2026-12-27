using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Three maps of the country around the observer, height and slope, that the
    // regional terrain and the ground of the sky shader read. Triangles change size and shape as the ship
    // flies on. If they carried the light as well, every hillside would crawl.
    // The maps wrap around like a tape: a texel stays where it is until the
    // ship has left its spot behind, then takes the ground that lies ahead.
    sealed class GroundRelief : IDisposable
    {
        const int Size = 1024, Step = 32;
        static readonly int[] Texel = { OceanWorld.Spacing, 16, 32 };
        static readonly int Heights = Shader.PropertyToID("_ReliefHeights"), Slopes = Shader.PropertyToID("_ReliefSlopes"),
            Frames = Shader.PropertyToID("_Relief"), Window = Shader.PropertyToID("_ReliefWindow"),
            Level = Shader.PropertyToID("_ReliefLevel");

        readonly Material surveyor;
        readonly CommandBuffer commands = new() { name = "Ground relief" };
        readonly MaterialPropertyBlock block = new();
        readonly Vector4[] frames = new Vector4[Texel.Length];
        readonly long[] west = new long[Texel.Length], south = new long[Texel.Length];
        RenderTexture heights, slopes;
        uint seed;
        int world = -1;

        public GroundRelief()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var shader = Resources.Load<Shader>("GroundRelief");
            if (shader && shader.isSupported) surveyor = new Material(shader);
            else Debug.LogError("GroundRelief is missing or unsupported. The distant ground will be flat.");
        }

        static RenderTexture Map(string name, GraphicsFormat format)
        {
            var map = new RenderTexture(new RenderTextureDescriptor(Size, Size, format, GraphicsFormat.None, 6)
            {
                dimension = TextureDimension.Tex2DArray, volumeDepth = Texel.Length, useMipMap = true, autoGenerateMips = false
            }) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            map.Create();
            return map;
        }

        // Metres from the observer to both the ship and the ground are small, so
        // only the corner of a map needs the full precision of the planet. A whole
        // map takes milliseconds to survey. Ahead of need, do no more than one a frame.
        public void Update(double east, double north, Vector3 observer, bool ahead)
        {
            if (!surveyor) return;
            bool lost = !heights || !heights.IsCreated() || !slopes.IsCreated() ||
                world != OceanWorld.World || seed != OceanWorld.Seed(OceanWorld.World);
            if (lost)
            {
                heights = heights ? heights : Map("Ground heights", GraphicsFormat.R32_SFloat);
                slopes = slopes ? slopes : Map("Ground slopes", GraphicsFormat.R16G16_SFloat);
                (world, seed) = (OceanWorld.World, OceanWorld.Seed(OceanWorld.World));
                Array.Fill(west, long.MinValue / 2);
            }
            commands.Clear();
            bool moved = false;
            for (int k = 0; k < Texel.Length; k++)
            {
                double span = Size * (double)Texel[k];
                long Corner(double metres) => (long)Math.Floor(metres / Texel[k] / Step + .5) * Step - Size / 2;
                long x = Corner(east + observer.x), z = Corner(north + observer.z), dx = x - west[k], dz = z - south[k];
                bool whole = Math.Abs(dx) >= Size || Math.Abs(dz) >= Size;
                if ((dx != 0 || dz != 0) && !(whole && ahead && moved))
                {
                    moved = true;
                    (west[k], south[k]) = (x, z);
                    block.SetVector(Window, new Vector4((float)(x * (double)Texel[k] - east), (float)(z * (double)Texel[k] - north), Wrap(x), Wrap(z)));
                    block.SetVector(Level, new Vector4(Texel[k], k));
                    if (whole) Survey(k, x, z, Size, Size);
                    else
                    {
                        if (dx != 0) Survey(k, dx > 0 ? x + Size - dx : x, z, (int)Math.Abs(dx), Size);
                        if (dz != 0) Survey(k, x, dz > 0 ? z + Size - dz : z, Size, (int)Math.Abs(dz));
                    }
                }
                static float Turn(double t) => (float)(t - Math.Floor(t));
                frames[k] = new Vector4(Turn((east + .5 * Texel[k]) / span), Turn((north + .5 * Texel[k]) / span), (float)(1 / span), Texel[k]);
            }
            if (moved)
            {
                commands.GenerateMips(heights);
                commands.GenerateMips(slopes);
                Graphics.ExecuteCommandBuffer(commands);
            }
            Shader.SetGlobalVectorArray(Frames, frames);
            Shader.SetGlobalTexture(Heights, heights);
            Shader.SetGlobalTexture(Slopes, slopes);
        }

        static int Wrap(long n) => (int)(n & (Size - 1));

        void Survey(int level, long x, long z, int width, int depth)
        {
            Fill(heights, level, 0, x, z, width, depth);
            // A slope needs both neighbours, so the old edge gains its own now.
            Fill(slopes, level, 1, x - 1, z - 1, Math.Min(Size, width + 2), Math.Min(Size, depth + 2));
        }

        // A strip can run off one side of the map and go on at the other.
        void Fill(RenderTexture map, int level, int pass, long x, long z, int width, int depth)
        {
            commands.SetRenderTarget(new RenderTargetIdentifier(map, 0, CubemapFace.Unknown, level));
            if (pass > 0) block.SetTexture(Heights, heights);
            int left = Wrap(x), low = Wrap(z);
            for (int i = left; i < left + width; i = (i / Size + 1) * Size)
            for (int j = low; j < low + depth; j = (j / Size + 1) * Size)
            {
                commands.EnableScissorRect(new Rect(i % Size, j % Size,
                    Math.Min(left + width, (i / Size + 1) * Size) - i, Math.Min(low + depth, (j / Size + 1) * Size) - j));
                commands.DrawProcedural(Matrix4x4.identity, surveyor, pass, MeshTopology.Triangles, 3, 1, block);
            }
            commands.DisableScissorRect();
        }

        public void Dispose()
        {
            foreach (var map in new[] { heights, slopes })
            {
                if (!map) continue;
                map.Release();
                UnityEngine.Object.Destroy(map);
            }
            commands.Release();
            if (surveyor) UnityEngine.Object.Destroy(surveyor);
        }
    }
}
