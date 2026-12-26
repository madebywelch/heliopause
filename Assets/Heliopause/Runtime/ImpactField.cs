using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Session scars live in the same double-precision arc coordinates as the
    // streamed terrain. Only their ship-relative projections reach the GPU.
    [AutoStaticsCleanup]
    public static partial class ImpactField
    {
        const int Visible = 16, Tile = IslandStream.Side, Region = 4096;
        const double Period = 2 * Math.PI * Radius;
        const float Reach = 1.6f; // 1.46 / (1 - .085) bounds the rough rim.
        public static event Action<int,double,double,float> Changed;

        // CrewSession owns the replica and detaches it when the session ends.
        [NoAutoStaticsCleanup] internal static CrewTerrain Network;

        internal readonly struct Scar
        {
            internal readonly double east, north;
            internal readonly float depth, radius, length, seed;
            internal readonly Vector2 axis;
            internal float Extent => length + Reach * radius;

            internal Scar(int world, double east, double north, float depth, float radius, Vector2 axis, float length)
            {
                this.east = east;
                this.north = north;
                this.depth = depth;
                this.radius = radius;
                this.axis = axis;
                this.length = length;
                seed = SiteSeed(world, (int)Math.Floor(east), (int)Math.Floor(north)) * (1f / 4294967296f);
            }

            internal bool Near(double x, double z, float margin)
            {
                float a = (float)(x - east), b = (float)Wrap(z - north);
                float back = Mathf.Clamp(-(a * axis.x + b * axis.y), 0, length);
                a += axis.x * back;
                b += axis.y * back;
                float range = radius * Reach + margin;
                return a * a + b * b <= range * range;
            }

            // Accumulate only over the capsule's bounds. Each lattice node
            // receives each strike once, in the same order as point sampling.
            internal bool Rasterize(double x, double z, float[] field)
            {
                double a = east - x, b = Wrap(north - z);
                float r = radius * Reach;
                int left = Math.Max(0, (int)Math.Floor(a - Math.Max(0, axis.x * length) - r));
                int right = Math.Min(Tile, (int)Math.Ceiling(a - Math.Min(0, axis.x * length) + r));
                int low = Math.Max(0, (int)Math.Floor(b - Math.Max(0, axis.y * length) - r));
                int high = Math.Min(Tile, (int)Math.Ceiling(b - Math.Min(0, axis.y * length) + r));
                if (left > right || low > high) return false;
                bool moved = false;
                float ignored = 0;
                for (int j = low; j <= high; j++)
                for (int i = left; i <= right; i++)
                {
                    ref float height = ref field[j * (Tile + 1) + i];
                    Sample(x + i, z + j, ref height, ref ignored);
                    moved |= height != 0;
                }
                return moved;
            }

            // The contact point is the deepest end. The approach extends
            // backwards and narrows as it rises to undisturbed ground.
            internal void Sample(double x, double z, ref float offset, ref float intensity)
            {
                float a = (float)(x - east), b = (float)Wrap(z - north);
                float back = Mathf.Clamp(-(a * axis.x + b * axis.y), 0, length);
                float t = back / Mathf.Max(length, .001f);
                float cut = Ramp(t / .62f);
                float width = radius * (1 - .56f * cut);
                var q = new Vector2(a + axis.x * back, b + axis.y * back) / width;
                if (q.sqrMagnitude >= Reach * Reach) return;
                // Mirror the GPU profile for the regional mesh and scoured rock.
                float r = q.magnitude * (1 + .085f * Mathf.Sin(4 * q.x + 6 * seed) * Mathf.Sin(5 * q.y - 4 * seed));
                float bowl = Mathf.Clamp01(1 - r * r);
                float rim = 1 - Ramp(Mathf.Abs(r - 1.04f) / .42f);
                float fade = 1 - .54f * cut - .23f * t;
                float bank = .28f * rim * (1 + .30f * Mathf.Clamp(Vector2.Dot(q,axis), -1, 1));
                offset += depth * fade * (bank - bowl * bowl);
                intensity = Mathf.Max(intensity, Mathf.Clamp01((bowl + .70f * rim) * Mathf.Sqrt(fade)));
            }

            static float Ramp(float t)
            {
                t = Mathf.Clamp01(t);
                return t * t * (3 - 2 * t);
            }
        }

        // Index marks only in affected tiles. Ordinary terrain samples avoid
        // scanning a planet's history even after long flights and revisits.
        sealed class Surface
        {
            internal readonly List<Scar> marks = new();
            internal readonly Dictionary<(int,int), List<int>> tiles = new();
            internal readonly Dictionary<(int,int), List<int>> regions = new();

            internal void Add(in Scar scar)
            {
                marks.Add(scar);
                Index(scar, scar.north);
                if (scar.north + Region >= Period * .5) Index(scar, scar.north - Period);
                if (scar.north - Region <= -Period * .5) Index(scar, scar.north + Period);
            }

            void Index(in Scar scar, double z)
            {
                var region = (Page(scar.east), Page(z));
                if (!regions.TryGetValue(region, out var near)) regions.Add(region, near = new List<int>(4));
                near.Add(marks.Count - 1);
                float r = scar.Extent;
                if (Math.Abs(z) - r > Period * .5) return;
                int x0 = Cell(scar.east - r), x1 = Cell(scar.east + r);
                int z0 = Cell(z - r), z1 = Cell(z + r);
                for (int i = x0; i <= x1; i++)
                for (int j = z0; j <= z1; j++)
                {
                    if (!tiles.TryGetValue((i,j), out var ids)) tiles.Add((i,j), ids = new List<int>(4));
                    ids.Add(marks.Count - 1);
                }
            }
        }

        [NoAutoStaticsCleanup] static readonly Dictionary<(int,uint), Surface> planets = new();
        [NoAutoStaticsCleanup] static readonly Vector4[] impacts = new Vector4[Visible], furrows = new Vector4[Visible];
        [NoAutoStaticsCleanup] static readonly float[] distances = new float[Visible];
        static Surface Current => ForWorld(World);
        static Surface ForWorld(int world) => planets.Count != 0 && planets.TryGetValue((world,Seed(world)), out var p) ? p : null;
        public static int Count => Current?.marks.Count ?? 0;
        public static void Reset()
        {
            if (planets.Count == 0) return;
            Span<bool> dirty = stackalloc bool[WorldCount];
            dirty.Clear();
            foreach (var key in planets.Keys) dirty[key.Item1] = true;
            planets.Clear();
            for (int i = 0; i < WorldCount; i++)
                if (dirty[i]) Changed?.Invoke(i, 0, 0, float.PositiveInfinity);
        }

        static int Page(double coordinate) => (int)Math.Floor(coordinate / Region);
        static int Cell(double coordinate) => (int)Math.Floor(coordinate / Tile);
        static double Wrap(double z) => Math.Abs(z) <= Period * .5 ? z : Math.IEEERemainder(z, Period);

        static float Read(int world, double east, double north, out float intensity)
        {
            float offset = intensity = 0;
            var surface = ForWorld(world);
            if (surface == null || !surface.tiles.TryGetValue((Cell(east), Cell(Wrap(north))), out var ids)) return 0;
            foreach (int i in ids) surface.marks[i].Sample(east, north, ref offset, ref intensity);
            return offset;
        }

        internal static bool Rasterize(double east, double north, float[] field)
        {
            var surface = Current;
            if (surface == null) return false;
            bool moved = false;
            // Across the meridian the longitude period is not a multiple
            // of the tile width. Preserve insertion order on that seam too.
            if (north < -Period * .5 || north + Tile > Period * .5)
            {
                Array.Clear(field, 0, field.Length);
                foreach (var scar in surface.marks) moved |= scar.Rasterize(east, north, field);
                return moved;
            }
            if (!surface.tiles.TryGetValue((Cell(east), Cell(north)), out var ids)) return false;
            Array.Clear(field, 0, field.Length);
            foreach (int id in ids) moved |= surface.marks[id].Rasterize(east, north, field);
            return moved;
        }

        public static float Sample(double east, double north) => Read(World, east, north, out _);

        // Off-stream contact must agree with the one-metre triangles cut
        // into the four-metre bed by IslandStream.ImpactPatch.
        internal static float Contact(int world, double east, double north, ref float dx, ref float dz)
        {
            if (planets.Count == 0 || world != World && Network == null) return 0;
            double x = Math.Floor(east), z = Math.Floor(north);
            if (!Intersects(world, x, z, x + 1, z + 1)) return 0;
            float u = (float)(east - x), v = (float)(north - z);
            float b = Read(world, x + 1, z, out _), c = Read(world, x, z + 1, out _);
            if (u + v <= 1)
            {
                float a = Read(world, x, z, out _);
                dx += (b - a) * Spacing;
                dz += (c - a) * Spacing;
                return a + u * (b - a) + v * (c - a);
            }
            float d = Read(world, x + 1, z + 1, out _);
            dx += (d - c) * Spacing;
            dz += (d - b) * Spacing;
            return d + (u - 1) * (d - c) + (v - 1) * (d - b);
        }

        public static float Intensity(double east, double north)
        {
            Read(World, east, north, out float value);
            return value;
        }

        public static bool Intersects(double x0, double z0, double x1, double z1) =>
            Intersects(World, x0, z0, x1, z1);

        internal static bool Intersects(int world, double x0, double z0, double x1, double z1)
        {
            var surface = ForWorld(world);
            if (surface == null) return false;
            double x = (x0 + x1) * .5, z = (z0 + z1) * .5;
            double dx = Math.Abs(x1 - x0) * .5, dz = Math.Abs(z1 - z0) * .5;
            float margin = (float)Math.Sqrt(dx * dx + dz * dz);
            double centre = Wrap(z);
            if (dx > Tile || dz > Tile || Math.Abs(centre) + dz >= Period * .5)
            {
                foreach (var scar in surface.marks)
                    if (scar.Near(x, z, margin)) return true;
                return false;
            }
            int xmax = Cell(x + dx), zmax = Cell(centre + dz);
            for (int i = Cell(x - dx); i <= xmax; i++)
            for (int j = Cell(centre - dz); j <= zmax; j++)
            {
                if (!surface.tiles.TryGetValue((i,j), out var ids)) continue;
                foreach (int id in ids)
                    if (surface.marks[id].Near(x, z, margin)) return true;
            }
            return false;
        }

        public static bool Strike(double east, double north, Vector3 velocity, Vector3 normal,
            float penetration, float impulse = 0, bool gear = false, bool scrape = false) =>
            Strike(World, east, north, velocity, normal, penetration, impulse, gear, scrape);

        internal static bool Strike(int world, double east, double north, Vector3 velocity, Vector3 normal,
            float penetration, float impulse, bool gear, bool scrape)
        {
            if (!double.IsFinite(east) || !double.IsFinite(north) || Math.Abs(east) > Math.PI * Radius * .5 ||
                !float.IsFinite(velocity.sqrMagnitude) || !float.IsFinite(normal.sqrMagnitude) ||
                !float.IsFinite(penetration) || !float.IsFinite(impulse) || normal.sqrMagnitude < .01f) return false;
            normal.Normalize();
            float speed = -Vector3.Dot(velocity, normal);
            var drift = new Vector2(velocity.x, velocity.z);
            float run = drift.magnitude;
            if (speed <= HullDamage.ShearSpeed && !(scrape && speed > 0 && run >= 9 && impulse > 0)) return false;
            if (!TryLand(world, east, north, out float deck, out _)) return false;

            // Convert incident velocity and plastic travel to a bounded cut.
            // The same blow displaces less bedrock than unconsolidated soil.
            float compaction = Substrate(world, east, north, deck + LandingGear.Feet[0].y, normal).y;
            float load = impulse > 0 ? Mathf.Min(impulse, speed * 1.25f) : speed;
            float crush = .055f * Mathf.Max(0, speed - HullDamage.ShearSpeed)
                + .042f * Mathf.Sqrt(load * speed) + .48f * Mathf.Clamp(penetration, 0, 2);
            float plough = .024f * run * Mathf.Min(1, load / 3);
            float depth = Mathf.Min(5, (.085f + crush + plough) * (gear ? .56f : 1) * (1 - .44f * compaction));
            float radius = Mathf.Clamp(1.85f + 3.5f * Mathf.Sqrt(depth) + .10f * speed, 3, 16.5f);
            float length = Mathf.Min(49, run * (.46f + .29f * run / Mathf.Max(1, speed + run)));
            var axis = run > .001f ? drift / run : Vector2.right;
            float previous = Read(world, east, north, out float intensity);
            // Adjacent solver contacts from a single skid must not bore
            // arbitrarily deep holes through the same patch of ground.
            if (intensity > .52f && (scrape || -previous >= .56f * depth)) return false;
            north = Wrap(north);
            if (Network != null && !Network.Host)
                return Network.Propose(world, east, north, velocity, normal, penetration, impulse, gear, scrape);
            var mark = new Scar(world, east, north, depth, radius, axis, length);
            if (Network != null && !Network.Commit(world, mark)) return false;
            Apply(world, mark);
            return true;
        }

        // Authoritative replay takes exactly the same path as a local hit.
        // Do not re-run the strike solver or publish another request here.
        internal static void Apply(int world, in Scar mark)
        {
            var surface = ForWorld(world);
            if (surface == null) planets.Add((world,Seed(world)), surface = new Surface());
            surface.Add(mark);
            Changed?.Invoke(world, mark.east, mark.north, mark.Extent);
        }

        // The shader needs only the nearest visible cuts. Query the local
        // region and its neighbours, independent of distant or off-world hits.
        static int Collect(double east, double north, Vector3 observer)
        {
            int count = 0;
            var surface = Current;
            if (surface == null) return 0;
            int px = Page(east + observer.x), pz = Page(Wrap(north + observer.z));
            for (int i = px - 1; i <= px + 1; i++)
            for (int j = pz - 1; j <= pz + 1; j++)
            {
                if (!surface.regions.TryGetValue((i,j), out var ids)) continue;
                foreach (int id in ids)
                {
                    var scar = surface.marks[id];
                    float x = (float)(scar.east - east), z = (float)Wrap(scar.north - north);
                    float dx = x - observer.x, dz = z - observer.z;
                    float distance = dx * dx + dz * dz;
                    if (distance > Region * Region || (count == Visible && distance >= distances[count - 1])) continue;
                    int slot = Mathf.Min(count, Visible - 1);
                    while (slot > 0 && distances[slot - 1] > distance)
                    {
                        distances[slot] = distances[slot - 1];
                        impacts[slot] = impacts[slot - 1];
                        furrows[slot] = furrows[slot - 1];
                        slot--;
                    }
                    distances[slot] = distance;
                    impacts[slot] = new Vector4(x, z, scar.depth, scar.radius);
                    furrows[slot] = new Vector4(scar.axis.x, scar.axis.y, scar.length, scar.seed);
                    if (count < Visible) count++;
                }
            }
            return count;
        }

        public static void Upload(double east, double north, Vector3 observer)
        {
            int count = Collect(east, north, observer);
            Shader.SetGlobalInteger("_ImpactCount", count);
            if (count == 0) return;
            Shader.SetGlobalVectorArray("_Impact", impacts);
            Shader.SetGlobalVectorArray("_Furrow", furrows);
        }
    }
}
