using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Vesper as the camera sees it. Ten nested maps follow the eye, each twice
    // as wide as the last, and a compute shader fills only the strips that come
    // into view. A ring of blocks lifts the ground out of them to the horizon.
    sealed class ReliefView : IDisposable
    {
        const int Levels = 10, Size = 1024, Chunk = 8, Half = Size / 2;
        // Texels filled in one frame. A cold start takes ten frames, coarse maps first.
        const int Budget = Size * Size;
        const int Rings = 9;
        // Keep the 8 to 64 m surveys in geometry half as far again. The
        // inner rim is always half the previous radius in this ring's cells.
        readonly bool beds = ReliefMap.SurfaceRevision == 4;
        int Radius(int level) => beds && level >= 1 && level <= 4 ? 192 : 128;
        // Use larger blocks where both rims divide evenly, to limit draw calls.
        int Block(int level) => beds && level >= 2 && level <= 4 ? 48 : 32;
        internal const float Ceiling = 60000;
        const float Peak = 5200;

        struct Level
        {
            public int x, z;           // centre on the level's own lattice
            public RectInt filled;
            public bool shaded;
            public readonly RectInt Wanted => new(x - Half, z - Half, Size, Size);
        }

        static readonly int Heights = Shader.PropertyToID("_Heights"), Covers = Shader.PropertyToID("_Covers"),
            Shades = Shader.PropertyToID("_Shades"), Ground = Shader.PropertyToID("_Ground"),
            Phase = Shader.PropertyToID("_UplandPhase"), Rect = Shader.PropertyToID("_UplandRect"),
            Datum = Shader.PropertyToID("_UplandGround");
        static readonly ShaderTagId Tag = new("RangeDepth");
        readonly ComputeShader fill;
        readonly int kernel, shade;
        readonly GraphicsBuffer nodes, apron, columns, falls;
        readonly RenderTexture heights, covers, shades, globe;
        readonly Level[] levels = new Level[Levels];
        readonly Vector4[] phase = new Vector4[Levels], rect = new Vector4[Levels];
        readonly int[] windows = new int[4 * Levels];
        readonly Material surface;
        readonly Depth depth = new();
        readonly Transform root;
        readonly MeshRenderer[] blocks;
        readonly (int level, int x, int z)[] seats;
        Vector3 sun = Vector3.up;
        int next;

        internal static ReliefView Create()
        {
            var fill = Resources.Load<ComputeShader>("ReliefFill");
            return fill && SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                ? new ReliefView(fill) : null;
        }

        static RenderTexture Map(string name, int size, int slices, GraphicsFormat format, TextureDimension shape, bool chain = false)
        {
            var map = new RenderTexture(new RenderTextureDescriptor(size, size, format, 0)
            {
                dimension = shape, volumeDepth = slices, enableRandomWrite = true, useMipMap = chain, autoGenerateMips = false
            }) { name = name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat };
            map.Create();
            return map;
        }

        ReliefView(ComputeShader shader)
        {
            fill = shader;
            kernel = fill.FindKernel("Fill");
            shade = fill.FindKernel("Shade");
            fill.SetKeyword(new LocalKeyword(fill, "RELIEF_SPURS"), ReliefMap.Revision is 2 or 3);
            fill.SetKeyword(new LocalKeyword(fill, "RELIEF_BEDS"), ReliefMap.SurfaceRevision == 4);
            if (ReliefMap.SurfaceRevision == 4)
            {
                fill.SetVector("_BedDomain", OceanWorld.Domain(0));
                fill.SetFloat("_BedMean", ReliefMap.Mean);
            }
            fill.SetInt("_Terraces", ReliefMap.Revision == 3 ? 1 : 0);
            fill.SetFloat("ReliefRadius", (float)ReliefMap.Radius);
            fill.SetFloat("ReliefCell", (float)(ReliefMap.Radius * Math.PI / (2 * Relief.N)));
            nodes = new(GraphicsBuffer.Target.Structured, ReliefMap.Nodes.Length, 28);
            nodes.SetData(ReliefMap.Nodes);
            falls = new(GraphicsBuffer.Target.Structured, ReliefMap.Falls.Length, 32);
            falls.SetData(ReliefMap.Falls);
            apron = new(GraphicsBuffer.Target.Structured, ReliefMap.Apron.Length, 4);
            apron.SetData(ReliefMap.Apron);
            columns = new(GraphicsBuffer.Target.Structured, ReliefMap.Columns.Length, 8);
            columns.SetData(ReliefMap.Columns);
            heights = Map("Vesper heights", Size, Levels, GraphicsFormat.R32_SFloat, TextureDimension.Tex2DArray);
            covers = Map("Vesper ground", Size, Levels, GraphicsFormat.R8G8B8A8_UNorm, TextureDimension.Tex2DArray);
            shades = Map("Vesper hill shade", Half, Levels, GraphicsFormat.R8G8_UNorm, TextureDimension.Tex2DArray);
            globe = Map("Vesper globe", Size, 6, GraphicsFormat.R16G16_SFloat, TextureDimension.Cube, true);
            int whole = fill.FindKernel("Globe");
            Bind(whole);
            var sides = Map("Vesper sides", Size, 6, GraphicsFormat.R16G16_SFloat, TextureDimension.Tex2DArray);
            fill.SetTexture(whole, "_Planet", sides);
            fill.SetVector("_Turn", new Vector4((float)Math.Sin(ReliefMap.Turn), (float)Math.Cos(ReliefMap.Turn), Size));
            fill.Dispatch(whole, Size / 8, Size / 8, 6);
            for (int i = 0; i < 6; i++) Graphics.CopyTexture(sides, i, 0, globe, i, 0);
            globe.GenerateMips();
            Object.Destroy(sides);
            Shader.SetGlobalTexture("_UplandHeight", heights);
            Shader.SetGlobalTexture("_UplandCover", covers);
            Shader.SetGlobalTexture("_UplandShade", shades);
            Shader.SetGlobalTexture("_UplandGlobe", globe);

            // Depth goes after the opaque scene, colour after the sky.
            surface = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("Highland"));
            surface.renderQueue = 2501;
            RenderPipelineManager.beginCameraRendering += Begin;
            root = new GameObject("Vesper's ranges").transform;
            (blocks, seats) = Ring();
            root.gameObject.SetActive(false);
        }

        void Bind(int k)
        {
            fill.SetBuffer(k, "_ReliefNodes", nodes);
            if (beds) fill.SetBuffer(k, "_RiverFalls", falls);
            fill.SetBuffer(k, "_ReliefApron", apron);
            fill.SetBuffer(k, "_ReliefColumns", columns);
        }

        // Vertices hold whole steps of their ring. The shader turns them into
        // ground, so the bounds are the only thing that moves on this side.
        static ushort[] Triangles(int width)
        {
            int side = width + 1;
            var indices = new ushort[6 * width * width];
            for (int j = 0, n = 0; j < width; j++)
            for (int i = 0; i < width; i++)
            {
                int a = j * side + i;
                // The collision mesh splits its cells on the same diagonal.
                foreach (int k in new[] { a, a + side, a + 1, a + 1, a + side, a + side + 1 }) indices[n++] = (ushort)k;
            }
            return indices;
        }

        (MeshRenderer[], (int, int, int)[]) Ring()
        {
            var drawn = new System.Collections.Generic.List<MeshRenderer>();
            var places = new System.Collections.Generic.List<(int, int, int)>();
            var regular = Triangles(32);
            var wide = beds ? Triangles(48) : null;
            for (int level = 0; level < Rings; level++)
            {
                int width = Block(level), side = width + 1;
                int rim = Radius(level) / width, hole = Radius(level - 1) / (2 * width);
                var indices = width == 32 ? regular : wide;
                for (int z = -rim; z < rim; z++)
                for (int x = -rim; x < rim; x++)
                {
                    if (level > 0 && x >= -hole && x < hole && z >= -hole && z < hole) continue;
                    var points = new Vector3[side * side];
                    for (int k = 0; k < points.Length; k++) points[k] = new Vector3(x * width + k % side, level, z * width + k / side);
                    var mesh = new Mesh { name = "Ground ring", hideFlags = HideFlags.HideAndDontSave, vertices = points };
                    mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
                    mesh.UploadMeshData(true);
                    var seat = new GameObject("Ground", typeof(MeshFilter), typeof(MeshRenderer));
                    seat.transform.SetParent(root, false);
                    seat.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = seat.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = surface;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    drawn.Add(renderer);
                    places.Add((level, x, z));
                }
            }
            return (drawn.ToArray(), places.ToArray());
        }

        // Observer is where the eye stands from the ship, in metres east, up and north.
        internal void Update(double east, double north, float altitude, Quaternion inverse, Vector3 observer)
        {
            bool here = OceanWorld.Highland(OceanWorld.World);
            Shader.SetGlobalFloat("_RiverTreeOn", OceanWorld.RiverTree(OceanWorld.World) ? 1 : 0);
            if (here) Shader.SetGlobalInteger("_WillowSeed", unchecked((int)OceanWorld.Seed(0)));
            float ground = here ? OceanWorld.Shoulder(east, north) : 0;
            double lat = east / OceanWorld.Radius;
            Shader.SetGlobalVector(Datum, new Vector4(ground, OceanWorld.Highland(0) ? 1 : 0, (float)Math.Sin(lat), (float)Math.Cos(lat)));
            bool raised = here && altitude - ground < Ceiling;
            if (root.gameObject.activeSelf != raised) root.gameObject.SetActive(raised);
            if (!here)
            {
                // Seen from another world, Vesper is a disc from the globe alone.
                if (levels[Levels - 1].filled.width > 0) Forget();
                return;
            }
            Follow(east + observer.x, north + observer.z, altitude - ground);
            Relight();
            for (int i = 0; i < Levels; i++)
            {
                double texel = OceanWorld.Spacing << i;
                double x = east / texel, z = north / texel;
                phase[i] = new Vector4((float)(x - Math.Floor(x / Size) * Size), (float)(z - Math.Floor(z / Size) * Size), Radius(i));
                var r = levels[i].filled;
                rect[i] = r.width == 0 ? new Vector4(1, 1, 0, 0) : new Vector4((float)(r.xMin * texel - east),
                    (float)(r.yMin * texel - north), (float)((r.xMax - 1) * texel - east), (float)((r.yMax - 1) * texel - north));
            }
            Shader.SetGlobalVectorArray(Phase, phase);
            Shader.SetGlobalVectorArray(Rect, rect);
            if (!raised) return;
            root.SetPositionAndRotation(inverse * new Vector3(0, -altitude, 0), inverse);
            var eye = observer + Vector3.up * altitude;
            for (int i = 0; i < blocks.Length; i++)
            {
                var (level, x, z) = seats[i];
                float step = OceanWorld.Spacing << level, w = step * Block(level);
                var low = new Vector3(x * w - step + observer.x, 0, z * w - step + observer.z);
                var high = low + new Vector3(w + 2 * step, 0, w + 2 * step);
                float far = Mathf.Max(Mathf.Abs(low.x), Mathf.Abs(high.x)) + Mathf.Max(Mathf.Abs(low.z), Mathf.Abs(high.z));
                low.y = -20 - far * far / 3.2e6f;
                high.y = Peak;
                // Most of the ranges stand past the far plane. Draw their bounds in
                // towards the eye, which leaves them in the same directions.
                var bounds = new Bounds();
                bounds.SetMinMax(low, high);
                bounds.Expand(120);
                float reach = (new Vector3(far, high.y + altitude, 0)).magnitude;
                float near = Mathf.Min(1, 6000 / reach);
                bounds.center = eye + (bounds.center - eye) * near;
                bounds.extents *= near;
                blocks[i].localBounds = bounds;
            }
        }

        void Forget()
        {
            Array.Clear(levels, 0, Levels);
            Array.Fill(rect, new Vector4(1, 1, 0, 0));
            Shader.SetGlobalVectorArray(Rect, rect);
        }

        void Follow(double east, double north, float above)
        {
            // Texels far smaller than a pixel would only spend time in fast flight.
            int finest = Mathf.Clamp(Mathf.FloorToInt(Mathf.Log(Mathf.Max(1, above) / 4500, 2)), 0, Levels - 1);
            int spent = 0;
            for (int i = Levels - 1; i >= 0; i--)
            {
                ref var level = ref levels[i];
                if (i < finest) { level.filled = default; continue; }
                double texel = OceanWorld.Spacing << i;
                level.x = (int)Math.Floor(east / texel / Chunk) * Chunk;
                level.z = (int)Math.Floor(north / texel / Chunk) * Chunk;
                var want = level.Wanted;
                if (want.Equals(level.filled)) continue;
                var keep = level.filled;
                keep.SetMinMax(Vector2Int.Max(keep.min, want.min), Vector2Int.Min(keep.max, want.max));
                bool fresh = keep.width <= 0 || keep.height <= 0;
                int cost = fresh ? Size * Size : Size * Size - keep.width * keep.height;
                if (spent > 0 && spent + cost > Budget) continue;
                spent += cost;
                if (fresh) Dispatch(i, level, want);
                else
                {
                    // One strip along each axis, and never a texel twice.
                    if (keep.xMin > want.xMin) Dispatch(i, level, new RectInt(want.xMin, want.yMin, keep.xMin - want.xMin, Size));
                    if (keep.xMax < want.xMax) Dispatch(i, level, new RectInt(keep.xMax, want.yMin, want.xMax - keep.xMax, Size));
                    if (keep.yMin > want.yMin) Dispatch(i, level, new RectInt(keep.xMin, want.yMin, keep.width, keep.yMin - want.yMin));
                    if (keep.yMax < want.yMax) Dispatch(i, level, new RectInt(keep.xMin, keep.yMax, keep.width, want.yMax - keep.yMax));
                }
                level.filled = want;
                level.shaded = false;
            }
        }

        void Dispatch(int index, in Level level, RectInt area)
        {
            double texel = OceanWorld.Spacing << index;
            double lat = level.x * texel / OceanWorld.Radius, lon = level.z * texel / OceanWorld.Radius + ReliefMap.Turn;
            double a = Math.Sin(lat), b = Math.Cos(lat), s = Math.Sin(lon), c = Math.Cos(lon);
            var p = new Unity.Mathematics.double3(a, b * c, b * s) * OceanWorld.Radius;
            var cell = Unity.Mathematics.math.floor(p / 1024);
            var rest = p - cell * 1024;
            Bind(kernel);
            fill.SetTexture(kernel, Heights, heights);
            fill.SetTexture(kernel, Covers, covers);
            fill.SetInts("_Origin", (int)cell.x, (int)cell.y, (int)cell.z, 0);
            fill.SetVector("_Rest", new Vector4((float)rest.x, (float)rest.y, (float)rest.z));
            fill.SetVector("_East", new Vector4((float)b, (float)(-a * c), (float)(-a * s)));
            fill.SetVector("_Up", new Vector4((float)a, (float)(b * c), (float)(b * s)));
            fill.SetVector("_North", new Vector4(0, (float)-s, (float)c));
            fill.SetVector("_Frame", new Vector4((float)a, (float)b, (float)texel));
            fill.SetInts("_Corner", area.xMin, area.yMin, index, Size);
            fill.SetInts("_Centre", level.x, level.z, 0, 0);
            fill.Dispatch(kernel, area.width / Chunk, area.height / Chunk, 1);
        }

        // The sun crawls. Light one level a frame, and only what has changed.
        void Relight()
        {
            var light = RenderSettings.sun;
            if (!light) return;
            var direction = Quaternion.Inverse(root.rotation) * -light.transform.forward;
            if (root.gameObject.activeSelf && Vector3.Angle(direction, sun) > .25f)
            {
                sun = direction;
                for (int i = 0; i < Levels; i++) levels[i].shaded = false;
            }
            for (int tries = 0; tries < Levels; tries++)
            {
                int i = next;
                next = (next + Levels - 1) % Levels;
                ref var level = ref levels[i];
                if (level.shaded || level.filled.width == 0) continue;
                for (int k = 0; k < Levels; k++)
                {
                    // An empty level sends the walk on to the next one.
                    var r = levels[k].filled;
                    windows[4 * k] = r.xMin; windows[4 * k + 1] = r.yMin; windows[4 * k + 2] = r.xMax - 1; windows[4 * k + 3] = r.yMax - 1;
                }
                fill.SetTexture(shade, Ground, heights);
                fill.SetTexture(shade, Shades, shades);
                fill.SetInts("_Windows", windows);
                fill.SetVector("_Sun", new Vector4(sun.x, sun.z, sun.y));
                fill.SetVector("_Frame", new Vector4(0, 0, OceanWorld.Spacing << i));
                fill.SetInts("_Corner", level.filled.xMin, level.filled.yMin, i, Size);
                fill.Dispatch(shade, Half / 8, Half / 8, 1);
                level.shaded = true;
                return;
            }
        }

        // The first-person camera shades only what its depth prepass drew, and the
        // clouds march wherever that depth is still open. The ranges must stay out
        // of it, or no cloud could stand before a summit.
        sealed class Depth : ScriptableRenderPass
        {
            sealed class Data { public RendererListHandle ranges; }

            internal Depth() => renderPassEvent = RenderPassEvent.AfterRenderingOpaques;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<Data>("Range depth", out var data);
                data.ranges = graph.CreateRendererList(new RendererListDesc(Tag, frame.Get<UniversalRenderingData>().cullResults,
                    frame.Get<UniversalCameraData>().camera) { renderQueueRange = RenderQueueRange.all, sortingCriteria = SortingCriteria.CommonOpaque });
                builder.UseRendererList(data.ranges);
                builder.UseAllGlobalTextures(true);
                // Colour is untouched. Naming it keeps the frame in one pass on a tiled GPU.
                builder.SetRenderAttachment(resources.activeColorTexture, 0);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture);
                builder.SetRenderFunc(static (Data data, RasterGraphContext context) => context.cmd.DrawRendererList(data.ranges));
            }
        }

        void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (root && root.gameObject.activeSelf && camera.TryGetComponent(out UniversalAdditionalCameraData data))
                data.scriptableRenderer.EnqueuePass(depth);
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            Shader.SetGlobalVector(Datum, Vector4.zero);
            Forget();
            nodes.Dispose();
            falls.Dispose();
            apron.Dispose();
            columns.Dispose();
            foreach (var map in new[] { heights, covers, shades, globe }) Object.Destroy(map);
            if (root)
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true)) Object.Destroy(filter.sharedMesh);
            if (root) Object.Destroy(root.gameObject);
            CoreUtils.Destroy(surface);
        }
    }
}
