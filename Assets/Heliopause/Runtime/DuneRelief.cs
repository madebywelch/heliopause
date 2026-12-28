using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Three nested maps of the sand sea around the observer: slope, sand cover,
    // sunlight and open sky. The terrain shaders read them instead of evaluating
    // the dunes at each pixel, and the sun can be followed over the horizon of a
    // ridge that the shadow cascades never see. A map that has to follow the
    // observer is repainted into a spare layer over several frames, then swapped.
    sealed class DuneRelief : IDisposable
    {
        const int Size = 1024, Levels = 3, Strips = 4, Stages = Strips + 3;
        static readonly float[] Texel = { .5f, 3, 12 };
        static readonly int Maps = Shader.PropertyToID("_DuneMaps"), Slopes = Shader.PropertyToID("_DuneSlopes"),
            Light = Shader.PropertyToID("_DuneLight"), Heights = Shader.PropertyToID("_DuneHeights"),
            Window = Shader.PropertyToID("_DuneWindow"), Beam = Shader.PropertyToID("_DuneBeam"),
            Width = Shader.PropertyToID("_DuneProbe"), Keen = Shader.PropertyToID("_DuneKeen"),
            Dust = Shader.PropertyToID("_DuneDust");

        readonly Material painter;
        // Pressed once from the baked sand and shared by every scene, because it
        // takes a third of a second.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Texture2DArray sand;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Texture2D ripples, slides;
        readonly CommandBuffer commands;
        readonly MaterialPropertyBlock block = new();
        readonly double[] east = new double[Levels], north = new double[Levels];
        readonly bool[] drawn = new bool[Levels];
        readonly int[] layer = { 0, 1, 2 };
        readonly Vector4[] frames = new Vector4[Levels], ahead = new Vector4[Levels];
        readonly Shadows shadows = new();
        RenderTexture heights, slopes, light;
        Vector3 beam;
        uint seed;
        int shaded; // Bits of the levels whose light is current
        int moving = -1, stage, spare = Levels;
        double nextEast, nextNorth;

        public bool Active { get; private set; }

        public DuneRelief()
        {
            var shader = Resources.Load<Shader>("DuneRelief");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("DuneRelief is missing or unsupported. Dunes keep their form without fine shading.");
                return;
            }
            painter = new Material(shader);
            commands = new CommandBuffer { name = "Dune relief" };
            var fields = new[] { SandTile.Ridges, SandTile.Barchans };
            if (!sand)
            {
                sand = new Texture2DArray(fields[0].Size, fields[0].Size, 2, GraphicsFormat.R16_UNorm,
                    TextureCreationFlags.MipChain, fields[0].Steps.Length)
                    { name = "Blown sand", hideFlags = HideFlags.HideAndDontSave };
                for (int i = 0; i < fields.Length; i++)
                for (int k = 0; k < fields[i].Steps.Length; k++) sand.SetPixelData(fields[i].Steps[k], k, i);
                sand.Apply(false, true);
            }
            if (!ripples) ripples = Grain(SandTile.Ripples, 1, "Sand ripples");
            if (!slides) slides = Grain(SandTile.Avalanches, .5f, "Sand avalanches");
            Shader.SetGlobalTexture("_DuneSand", sand);
            Shader.SetGlobalTexture("_SandRipples", ripples);
            Shader.SetGlobalTexture("_SandSlides", slides);
            Shader.SetGlobalVector("_DuneShape", new Vector4(fields[0].Top, fields[1].Top, fields[0].Mean, fields[1].Mean));
        }

        // Slope downwind and across in red and green, height in blue.
        static Texture2D Grain(SandTile tile, float gain, string name)
        {
            var field = tile.Steps[0];
            int n = tile.Size, mask = n - 1;
            float scale = gain * tile.Top / 65535 / (2 * tile.Cell);
            var pixels = new Color32[n * n];
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float Slope(int a, int b) => Mathf.Clamp01(.5f + (field[a] - field[b]) * scale);
                pixels[j * n + i] = new Color(Slope(j * n + ((i + 1) & mask), j * n + ((i - 1) & mask)),
                    Slope(((j + 1) & mask) * n + i, ((j - 1) & mask) * n + i), field[j * n + i] / 65535f);
            }
            var map = new Texture2D(n, n, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.MipChain)
                { name = name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            map.SetPixels32(pixels);
            map.Apply(true, true);
            return map;
        }

        static RenderTexture Map(string name, int size, GraphicsFormat format, bool mips)
        {
            var map = new RenderTexture(new RenderTextureDescriptor(size, size, format, GraphicsFormat.None)
            {
                dimension = TextureDimension.Tex2DArray, volumeDepth = Levels + 1, useMipMap = mips, autoGenerateMips = false
            }) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear };
            if (mips) map.anisoLevel = 8;
            map.Create();
            return map;
        }

        // Look a short way ahead, so the maps exist before the sand is in sight.
        static float Share(double east, double north)
        {
            if (World != Ochre) return 0;
            float sum = 0;
            for (int k = 0; k < 9; k++) sum += DuneShare(east + 6000 * (k % 3 - 1), north + 6000 * (k / 3 - 1));
            return sum / 9;
        }

        public void Update(double shipEast, double shipNorth, float altitude, Vector3 observer, Vector3 sun)
        {
            if (!painter) return;
            double x = shipEast + observer.x, z = shipNorth + observer.z;
            Shader.SetGlobalInteger("_DuneSeed", unchecked((int)Seed(Ochre)));
            var trade = Trade(Ochre);
            Shader.SetGlobalVector("_DuneWind", new Vector4(trade.x, trade.y));
            double column = Math.Floor(shipEast / DuneSpan), row = Math.Floor(shipNorth / DuneSpan);
            Shader.SetGlobalVector("_DuneOrigin", new Vector4((float)column, DuneRow(row),
                (float)(shipEast / DuneSpan - column), (float)(shipNorth / DuneSpan - row)));
            float share = altitude < 5600 ? Share(x, z) : 0;
            Shader.SetGlobalFloat(Dust, Mathf.SmoothStep(0, 1, 2 * share) * Mathf.InverseLerp(5600, 2800, altitude));
            bool near = share > 0;
            if (near != Active || seed != Seed(Ochre)) Array.Clear(drawn, 0, Levels);
            seed = Seed(Ochre);
            Active = near;
            shadows.Reach(near);
            if (!Active)
            {
                Release();
                Array.Clear(frames, 0, Levels);
                Shader.SetGlobalVectorArray(Maps, frames);
                return;
            }
            heights ??= Map("Dune heights", Size, GraphicsFormat.R32G32_SFloat, false);
            slopes ??= Map("Dune slopes", Size, GraphicsFormat.R16G16B16A16_SFloat, true);
            light ??= Map("Dune light", Size / 2, GraphicsFormat.R8G8_UNorm, false);

            commands.Clear();
            // Shadows creep with the sun: a tenth of a degree is under a texel.
            bool first = !drawn[Levels - 1];
            if (first) moving = -1;
            if (Vector3.Angle(sun, beam) > .1f)
            {
                beam = sun;
                shaded = 0;
            }
            for (int k = Levels - 1; k >= 0; k--)
            {
                float span = Size * Texel[k];
                // From high up a texel of the finest map is far below a pixel.
                if (k == 0 && altitude + observer.y > span * .7f)
                {
                    drawn[k] = false;
                    frames[k] = Vector4.zero;
                    if (moving == 0) moving = -1;
                    continue;
                }
                double step = span / 16;
                if (first || moving < 0 && (!drawn[k] || Math.Abs(x - east[k]) > step || Math.Abs(Wrap(z - north[k])) > step))
                {
                    moving = k;
                    stage = 0;
                    nextEast = Math.Round(x / step) * step;
                    nextNorth = Math.Round(z / step) * step;
                    // The first view waits for all of its ground.
                    while (first && moving >= 0) Advance(shipEast, shipNorth);
                }
                if (drawn[k]) frames[k] = Frame(k, east[k], north[k], layer[k], shipEast, shipNorth);
            }
            if (moving >= 0) Advance(shipEast, shipNorth);
            else
                for (int k = 0; k < Levels; k++)
                {
                    if (!drawn[k] || (shaded & (1 << k)) != 0) continue;
                    Array.Copy(frames, ahead, Levels);
                    Paint(light, k, 2, 0, 1);
                    shaded |= 1 << k;
                    break;
                }
            commands.SetGlobalVectorArray(Maps, frames);
            Shader.SetGlobalVectorArray(Maps, frames);
            Graphics.ExecuteCommandBuffer(commands);
            Shader.SetGlobalTexture(Slopes, slopes);
            Shader.SetGlobalTexture(Light, light);
            Shader.SetGlobalTexture(Heights, heights);
        }

        // One slice of work on the map that is moving: its heights in strips,
        // their slopes, then the light in two halves. Every ray reads the coarser
        // maps too.
        void Advance(double shipEast, double shipNorth)
        {
            int k = moving;
            Array.Copy(frames, ahead, Levels);
            ahead[k] = Frame(k, nextEast, nextNorth, spare, shipEast, shipNorth);
            if (stage < Strips) Paint(heights, k, 0, stage / (float)Strips, 1f / Strips);
            else if (stage == Strips)
            {
                Paint(slopes, k, 1, 0, 1);
                commands.GenerateMips(slopes);
            }
            else Paint(light, k, 2, .5f * (stage - Strips - 1), .5f);
            if (++stage < Stages) return;
            (layer[k], spare) = (spare, layer[k]);
            east[k] = nextEast;
            north[k] = nextNorth;
            drawn[k] = true;
            shaded |= 1 << k;
            frames[k] = ahead[k];
            moving = -1;
        }

        static double Wrap(double z) => Math.IEEERemainder(z, 2 * Math.PI * Radius);

        // Centre in ship-centred tangent metres, one over the span, layer.
        static Vector4 Frame(int k, double east, double north, int layer, double shipEast, double shipNorth) =>
            new((float)(east - shipEast), (float)Wrap(north - shipNorth), 1 / (Size * Texel[k]), layer);

        void Paint(RenderTexture map, int level, int pass, float from, float part)
        {
            commands.SetRenderTarget(new RenderTargetIdentifier(map, 0, CubemapFace.Unknown, (int)ahead[level].w));
            commands.EnableScissorRect(new Rect(0, from * map.height, map.width, part * map.height));
            commands.SetGlobalVectorArray(Maps, ahead);
            block.SetVector(Window, new Vector4(ahead[level].x, ahead[level].y, Texel[level], level));
            block.SetFloat(Width, Texel[level]);
            // Only the map underfoot can hold a brink as sharp as the bake.
            block.SetFloat(Keen, level == 0 ? 1.4f : 0);
            block.SetVector(Beam, beam);
            if (pass > 0) block.SetTexture(Heights, heights);
            commands.DrawProcedural(Matrix4x4.identity, painter, pass, MeshTopology.Triangles, 3, 1, block);
            commands.DisableScissorRect();
        }

        // Stones and the ship stand on open sand with nothing else to seat them,
        // so their shadows have to carry much farther than in broken country.
        sealed class Shadows
        {
            UniversalRenderPipelineAsset pipeline;
            float distance;
            Vector3 split;

            public void Reach(bool far)
            {
                if (far == (pipeline != null)) return;
                if (far)
                {
                    pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                    if (!pipeline) return;
                    (distance, split) = (pipeline.shadowDistance, pipeline.cascade4Split);
                    pipeline.shadowDistance = 220;
                    pipeline.cascade4Split = new Vector3(.035f, .12f, .36f);
                    return;
                }
                if (pipeline)
                {
                    pipeline.shadowDistance = distance;
                    pipeline.cascade4Split = split;
                }
                pipeline = null;
            }
        }

        void Release()
        {
            foreach (var map in new[] { heights, slopes, light })
            {
                if (!map) continue;
                map.Release();
                UnityEngine.Object.Destroy(map);
            }
            heights = slopes = light = null;
        }

        public void Dispose()
        {
            Release();
            shadows.Reach(false);
            Shader.SetGlobalVectorArray(Maps, new Vector4[Levels]);
            Shader.SetGlobalFloat(Dust, 0);
            commands?.Release();
            if (painter) UnityEngine.Object.Destroy(painter);
        }
    }
}
