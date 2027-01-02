using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // Vesper's river tree and climate, baked once by Tools/Relief/bake.c. The
    // game ships the result: a bake depends on floating point order, and every
    // machine must stand on the same planet. Nothing here changes during play.
    [NoAutoStaticsCleanup]
    static class ReliefMap
    {
        // Longitude of the baked map that lies at the session's meridian: a
        // drowned coast below a snowy range. Turning about the axis keeps the climate.
        internal const double Turn = 1.46;
        const uint Bake = 54;
        internal static double Radius => OceanWorld.RadiusOf(0);

        static NativeArray<ReliefNode> nodes;
        static NativeArray<uint> apron;
        internal static NativeArray<RiverFalls> Falls { get; private set; }
        static readonly Dictionary<int2,RiverFalls> cascades = new();
        internal static bool Cascade(double east,double north,out RiverFalls falls) =>
            cascades.TryGetValue(int2(floor(double2(east,RiverFalls.Wrap(north,Radius))/IslandStream.Side)),out falls);

        static NativeArray<float2> columns;
        // Revision zero is the ground of every journey before schema 14.
        // Keep generation seeds independent of this choice. They determine
        // the identities of trees, ore camps and wind, including in old saves.
        // Revision 5 adds solid crags and river ledges to the same river beds.
        // Keep the full revision in saves and crew messages, even for preview flights.
        internal const int Crags = 5;
        internal const int Current = Crags;
        internal static int SurfaceRevision => Revision == Crags ? 4 : Revision;
        static int DefaultTerrain => LandingSite.Varied ? LandingSite.PreviewTerrain : 2;
        internal static int Revision { get; private set; }
        internal static float Mean { get; private set; }
#if UNITY_EDITOR
        // Editor reload and preview changes can bypass Weather.SelectTerrain.
        internal static event Action<int> BeforeChange;
        internal static void Drain(int world) => BeforeChange?.Invoke(world);
        internal static int NewFlight { get; set; } = DefaultTerrain;
#else
        internal static int NewFlight => DefaultTerrain;
#endif

        internal static void Use(int revision)
        {
            if (revision is < 0 or > Current) throw new ArgumentOutOfRangeException(nameof(revision));
            if (revision == Revision) return;
            // Read the asset on the main thread before any worker can sample it.
            if (revision != 0) Load(revision);
            else Release();
            Revision = revision;
            Mean = SurfaceRevision == 4 ? WorldClimate.Base(0) : 0;
            generation++;
            LandingSite.ForgetTerrain();
            LifeAtlas.Forget();
        }

        // Resizing a pre-schema-5 save surveys its original ground. The
        // crew menu may inspect this file while a new world streams behind it.
        [ThreadStatic] static bool resizing;
        internal readonly struct OriginalSurvey : IDisposable
        {
            readonly bool previous;
            internal OriginalSurvey(bool original)
            {
                previous = resizing;
                resizing = original;
            }
            public void Dispose() => resizing = previous;
        }
        internal static bool Covers(int world) => world == 0 && Revision != 0 &&
            !resizing && OceanWorld.Seed(0) == OceanWorld.DefaultSeed(0);

        // Only used under Covers(0) on river beds. A worker never reads the
        // mutable stream. Both a ground job and a miss give the same vertex.
        static int generation;
        [ThreadStatic] static (int x, int z, Vector2 value, int generation)[] vertices;
        internal static Vector2 RiverPoint(int x, int z, Relief.Terrain? survey = null)
        {
            const int slots = 8192;
            vertices ??= new (int, int, Vector2, int)[slots];
            ref var slot = ref vertices[((x / OceanWorld.Spacing) * 73 + (z / OceanWorld.Spacing) * 1021) & (slots - 1)];
            if (survey.HasValue || slot.generation != generation || slot.x != x || slot.z != z)
            {
                var point = survey ?? Sample(x, z, OceanWorld.Spacing);
                slot = (x, z, new Vector2(point.height, point.standing), generation);
            }
            return slot.value;
        }

        [ThreadStatic] static (long key, Vector3 valley, int revision)[] floors;
        internal static Vector3 ValleyFloor(long x, long z, int stride)
        {
            const int slots = 4096;
            floors ??= new (long, Vector3, int)[slots];
            long key = x << 32 ^ (z & 0xffffffffL);
            ref var slot = ref floors[(int)((x * 73 + z * 1021) & (slots - 1))];
            if (slot.revision != Revision || slot.key != key)
            {
                var t = Sample(x * (double)stride, z * (double)stride, 160);
                slot = (key, new Vector3(t.floor, t.flow, t.cut), Revision);
            }
            return slot.valley;
        }

        internal static NativeArray<ReliefNode> Nodes => nodes;
        internal static NativeArray<uint> Apron => apron;
        internal static NativeArray<float2> Columns => columns;

        static Relief Job(float width, NativeArray<double2> points, NativeArray<Relief.Terrain> ground)
        {
            return new Relief {
#if UNITY_EDITOR
                reach = Freshwater.Origin + double3(0,0,Turn * Radius),
#endif
                domain = SurfaceRevision == 4 ? (float4)OceanWorld.Domain(0) : default, mean = Mean,
                revision = SurfaceRevision, falls = Falls, nodes = nodes, apron = apron, columns = columns, points = points, ground = ground,
                radius = (float)Radius, cell = (float)(Radius * PI_DBL / (2 * Relief.N)), width = max(width, OceanWorld.Spacing) };
        }

        internal static Relief.Terrain Sample(double east, double north, float width)
        {
            var job = Job(width, default, default);
            Relief.Point(ref job, east, north + Turn * Radius, out var sample);
            return sample;
        }

        // Spread a whole tile or chart over the worker threads.
        internal static void Sample(NativeArray<double2> points, NativeArray<Relief.Terrain> ground, float width)
        {
            for (int i = 0; i < points.Length; i++) points[i] += double2(0, Turn * Radius);
            Job(width, points, ground).Schedule(points.Length, 32).Complete();
        }

        // For points that count east and north from the baked map already.
        internal static JobHandle Schedule(NativeArray<double2> points, NativeArray<Relief.Terrain> ground, JobHandle after) =>
            Job(0, points, ground).Schedule(points.Length, 64, after);

        static void Load(int revision)
        {
            string name = revision == 1 ? "Vesper" : "Vesper2";
            var asset = Resources.Load<TextAsset>(name);
            if (!asset) throw new InvalidDataException($"Missing terrain resource {name}.");
            const int cells = 6 * Relief.N * Relief.N;
            var planes = new byte[8 * cells];
            try
            {
                using var file = new GZipStream(new MemoryStream(asset.bytes), CompressionMode.Decompress);
                for (int n = 0, read; n < planes.Length; n += read)
                    if ((read = file.Read(planes, n, planes.Length - n)) == 0) throw new InvalidDataException($"{name} is cut short.");
            }
            finally { Resources.UnloadAsset(asset); }

            // Validate the incoming planes before discarding the only expanded map.
            Release();
            apron = new(6 * Relief.M * Relief.M, Allocator.Persistent);
            columns = new(Relief.M, Allocator.Persistent);
            for (int i = 0; i < Relief.M; i++)
            {
                double t = tan(((i - Relief.G + .5) * 2 / Relief.N - 1) * (PI_DBL / 4)), whole = floor(t * 2048) / 2048;
                columns[i] = float2((float)whole, (float)(t - whole));
            }
            nodes = new(cells, Allocator.Persistent);
            new Border { apron = apron }.Schedule(apron.Length, 4096).Complete();
            using var source = new NativeArray<byte>(planes, Allocator.TempJob);
            new Expand { apron = apron, planes = source, nodes = nodes, radius = Radius }.Schedule(cells, 4096).Complete();
            // Both river surfaces index this buffer by drainage edge. Leave
            // the entries empty for revision 4 to preserve its original beds.
            Falls = new(revision is 4 or Crags ? cells/32 : 1, Allocator.Persistent);
            if (revision == Crags)
            {
                new RiverFalls.Locate { nodes=nodes, sites=Falls, radius=Radius }.Schedule(Falls.Length,64).Complete();
                foreach(var site in Falls)
                {
                    if(site.centre.w==0) continue;
                    var origin=site.Origin;
                    int2 lo=int2(floor((origin-40)/IslandStream.Side)), hi=int2(floor((origin+40)/IslandStream.Side));
                    for(int x=lo.x;x<=hi.x;x++)
                    for(int z=lo.y;z<=hi.y;z++) cascades[int2(x,z)]=site;
                }
            }
#if UNITY_EDITOR
            // A batch survey in Edit Mode never enters the player's quit path.
            UnityEditor.EditorApplication.quitting += Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Release;
#endif
        }

        internal static void Release()
        {
            LavaTubes.Forget();
            if (!nodes.IsCreated) return;
#if UNITY_EDITOR
            Drain(0);
            UnityEditor.EditorApplication.quitting -= Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Release;
#endif
            Revision = 0;
            cascades.Clear();
            Falls.Dispose();
            nodes.Dispose();
            apron.Dispose();
            columns.Dispose();
        }

        static double3 Direction(int face, double u, double v)
        {
            double a = tan(u * (PI_DBL / 4)), b = tan(v * (PI_DBL / 4));
            return normalize(face switch
            {
                0 => double3(1, a, b), 1 => double3(-1, a, b),
                2 => double3(a, 1, b), 3 => double3(a, -1, b),
                4 => double3(a, b, 1), _ => double3(a, b, -1)
            });
        }

        // Every face carries a rim of its neighbours' cells, so a window that
        // crosses an edge of the cube reads the same list.
        [BurstCompile(CompileSynchronously = true)]
        struct Border : IJobParallelFor
        {
            [WriteOnly] public NativeArray<uint> apron;

            static int Axis(double a, double b) => clamp((int)((atan(a / b) * (4 / PI_DBL) + 1) * .5 * Relief.N), 0, Relief.N - 1);

            public void Execute(int k)
            {
                const int n = Relief.N;
                int face = k / (Relief.M * Relief.M), j = k / Relief.M % Relief.M - Relief.G, i = k % Relief.M - Relief.G;
                if (i < 0 || j < 0 || i >= n || j >= n)
                {
                    var d = Direction(face, (i + .5) * 2 / n - 1, (j + .5) * 2 / n - 1);
                    var a = abs(d);
                    face = a.x >= a.y && a.x >= a.z ? (d.x > 0 ? 0 : 1) : a.y >= a.z ? (d.y > 0 ? 2 : 3) : (d.z > 0 ? 4 : 5);
                    (i, j) = face < 2 ? (Axis(d.y, a.x), Axis(d.z, a.x)) : face < 4 ? (Axis(d.x, a.y), Axis(d.z, a.y)) : (Axis(d.x, a.z), Axis(d.y, a.z));
                }
                apron[k] = (uint)((face * n + j) * n + i);
            }
        }

        // Planes: height, river width, flood plain (16 bit), moisture, outflow (8 bit).
        [BurstCompile(CompileSynchronously = true)]
        struct Expand : IJobParallelFor
        {
            [ReadOnly] public NativeArray<uint> apron;
            [ReadOnly] public NativeArray<byte> planes;
            [WriteOnly] public NativeArray<ReliefNode> nodes;
            public double radius;

            readonly uint Word(int plane, int cell)
            {
                int at = 2 * (plane * (6 * Relief.N * Relief.N) + cell);
                return planes[at] | (uint)planes[at + 1] << 8;
            }

            public void Execute(int t)
            {
                const int n = Relief.N, cells = 6 * n * n;
                int face = t / (n * n), j = t / n % n, i = t % n;
                uint h = unchecked((uint)t + Bake * 7919u);
                h = (h ^ (h >> 16)) * 0x7feb352du; h = (h ^ (h >> 15)) * 0x846ca68bu; h ^= h >> 16;
                float u = ((h & 1023) / 1023f - .5f) * .62f, v = ((h >> 10 & 1023) / 1023f - .5f) * .62f;
                // Whole eighths of a metre keep differences between cells exact.
                var p = round(Direction(face, (i + .5 + u) * 2 / n - 1, (j + .5 + v) * 2 / n - 1) * (radius * 8)) / 8;
                float height = Word(0, t) * .125f - 1024, high = height, low = height;
                uint outflow = planes[7 * cells + t], next = (uint)t, k = 0;
                for (int b = -1; b <= 1; b++)
                for (int a = -1; a <= 1; a++)
                {
                    if (a == 0 && b == 0) continue;
                    uint near = apron[(face * Relief.M + j + b + Relief.G) * Relief.M + i + a + Relief.G];
                    float e = max(Word(0, (int)near) * .125f - 1024, 0);
                    high = max(high, e);
                    low = min(low, e);
                    if (k++ == outflow) next = near;
                }
                nodes[t] = new ReliefNode
                {
                    x = (float)p.x, y = (float)p.y, z = (float)p.z, height = height, width = Word(1, t) | Word(2, t) << 16,
                    pack = (uint)clamp((high - max(height, 0) + .3f * (high - low)) * 8, 0, 65535) << 16 | (uint)clamp((high - low) * 8, 0, 65535),
                    next = next | (uint)planes[6 * cells + t] << 24
                };
            }
        }
    }
}
