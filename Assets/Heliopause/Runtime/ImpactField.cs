using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Every change to the ground, on every world, as an ordered list of strokes
    // in the same double-precision arc coordinates as the streamed terrain. Only
    // their ship-relative projections reach the GPU.
    [AutoStaticsCleanup]
    public static partial class ImpactField
    {
        const int Visible = 16, Tile = IslandStream.Side, Region = 4096;
        const double Period = 2 * Math.PI * Radius;
        // Strokes that already meet on one tile before near twins are combined.
        const int Crowded = 24;
        // 29 bytes each. A save or a late join stays below a quarter megabyte.
        internal const int Limit = 8192;
        public static event Action<int,double,double,float> Changed;

        // CrewSession owns the replica and detaches it when the session ends.
        [NoAutoStaticsCleanup] internal static CrewTerrain Network;

        // Index marks only in affected tiles. Ordinary terrain samples avoid
        // scanning a planet's history even after long flights and revisits.
        sealed class Surface
        {
            internal readonly List<GroundStroke> marks = new();
            internal readonly Dictionary<(int,int), List<int>> tiles = new();
            internal readonly Dictionary<(int,int), List<int>> regions = new();
            readonly List<float> rock = new();

            // Bedrock where a stroke ended, looked up once for the shader.
            internal float Rock(int world, int id)
            {
                while (rock.Count <= id) rock.Add(-1);
                if (rock[id] >= 0) return rock[id];
                var mark = marks[id];
                if (!TryLand(world, mark.east, mark.north, out float deck, out var normal)) return rock[id] = 0;
                return rock[id] = GroundMatter.Bedrock(world, mark.east, mark.north, deck + LandingGear.Feet[0].y, normal);
            }

            // The owner of the ground chose the slot. Everybody else, a save
            // included, puts the stroke exactly there and decides nothing.
            internal void Put(int slot, in GroundStroke stroke)
            {
                if (slot == marks.Count) marks.Add(stroke);
                else marks[slot] = stroke;
                if (slot < rock.Count) rock[slot] = -1;
                Index(stroke, slot);
            }

            void Index(in GroundStroke stroke, int id)
            {
                Index(stroke, stroke.north, id);
                if (stroke.north + Region >= Period * .5) Index(stroke, stroke.north - Period, id);
                if (stroke.north - Region <= -Period * .5) Index(stroke, stroke.north + Period, id);
            }

            // Replacing a stroke can leave it listed on a tile it no longer
            // reaches. Sampling tests the distance again, so that costs nothing.
            static void List(Dictionary<(int,int), List<int>> map, (int,int) key, int id)
            {
                if (!map.TryGetValue(key, out var ids)) map.Add(key, ids = new List<int>(4));
                if (!ids.Contains(id)) ids.Add(id);
            }

            void Index(in GroundStroke stroke, double z, int id)
            {
                List(regions, (Page(stroke.east), Page(z)), id);
                float r = stroke.Extent;
                if (Math.Abs(z) - r > Period * .5) return;
                int x0 = Cell(stroke.east - r), x1 = Cell(stroke.east + r);
                int z0 = Cell(z - r), z1 = Cell(z + r);
                for (int i = x0; i <= x1; i++)
                for (int j = z0; j <= z1; j++) List(tiles, (i,j), id);
            }

            // Where a new stroke belongs: in the place of one that it replaces
            // or adds to, or at the end.
            internal int Choose(int world, in GroundStroke stroke, out GroundStroke mark)
            {
                mark = stroke;
                if (!tiles.TryGetValue((Cell(stroke.east), Cell(stroke.north)), out var ids)) return marks.Count;
                foreach (int id in ids) if (stroke.Replaces(marks[id])) return id;
                if (ids.Count < Crowded) return marks.Count;
                // Digging the same hole all day must not grow the list all day.
                foreach (int id in ids)
                    if (marks[id].Absorbs(world, stroke, out mark)) return id;
                mark = stroke;
                return marks.Count;
            }
        }

        [NoAutoStaticsCleanup] static readonly Dictionary<(int,uint), Surface> planets = new();
        [NoAutoStaticsCleanup] static readonly Vector4[] impacts = new Vector4[Visible], furrows = new Vector4[Visible], spoils = new Vector4[Visible];
        [NoAutoStaticsCleanup] static readonly float[] distances = new float[Visible];
        static Surface Current => ForWorld(World);
        static Surface ForWorld(int world) => planets.Count != 0 && planets.TryGetValue((world,Seed(world)), out var p) ? p : null;
        public static int Count => Current?.marks.Count ?? 0;
        public static void Reset()
        {
            Wreck.Clear();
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
        internal static double Wrap(double z) => Math.Abs(z) <= Period * .5 ? z : Math.IEEERemainder(z, Period);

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
                foreach (var mark in surface.marks) moved |= mark.Rasterize(east, north, field);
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
                foreach (var mark in surface.marks)
                    if (mark.Near(x, z, margin)) return true;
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

            // Convert incident velocity and plastic travel to a shallow cut.
            // The same blow displaces less bedrock than unconsolidated soil.
            // A hard strike never comes here, ProximityFlight ploughs instead.
            float compaction = Substrate(world, east, north, deck + LandingGear.Feet[0].y, normal).y;
            float load = impulse > 0 ? Mathf.Min(impulse, speed * 1.25f) : speed;
            float crush = .055f * Mathf.Max(0, speed - HullDamage.ShearSpeed)
                + .042f * Mathf.Sqrt(load * speed) + .48f * Mathf.Clamp(penetration, 0, 2);
            float plough = .024f * run * Mathf.Min(1, load / 3);
            float depth = (.085f + crush + plough) * (gear ? .56f : 1) * (1 - .44f * compaction);
            float radius = Mathf.Max(3, 1.85f + 3.5f * Mathf.Sqrt(depth) + .10f * speed);
            float length = run * (.46f + .29f * run / Mathf.Max(1, speed + run));
            var axis = run > .001f ? drift / run : Vector2.right;
            float previous = Read(world, east, north, out float intensity);
            // Adjacent solver contacts from a single skid must not bore
            // arbitrarily deep holes through the same patch of ground.
            if (intensity > .52f && (scrape || -previous >= .56f * depth)) return false;
            return Lay(world, new GroundStroke(GroundStroke.Op.Scar, world, east, Wrap(north), depth, radius, axis, length)) != Laid.Refused;
        }

        internal enum Laid { Refused, Asked, Done }

        // A guest asks the host, who owns the ground, and sees the change when
        // it comes back in the shared order.
        internal static Laid Lay(int world, in GroundStroke stroke)
        {
            if (!stroke.Valid) return Laid.Refused;
            if (Network != null && !Network.Host) return Network.Propose(world, stroke) ? Laid.Asked : Laid.Refused;
            var surface = ForWorld(world);
            int slot = 0;
            var mark = stroke;
            if (surface != null) slot = surface.Choose(world, stroke, out mark);
            if (slot == Strokes(world) && Total() >= Limit) return Laid.Refused;
            Apply(world, slot, mark);
            Network?.Accepted(world, slot, mark);
            return Laid.Done;
        }

        internal static int Strokes(int world) => ForWorld(world)?.marks.Count ?? 0;

        static int Total()
        {
            int total = 0;
            for (int i = 0; i < WorldCount; i++) total += Strokes(i);
            return total;
        }

        internal static IEnumerable<(int world, int slot, GroundStroke stroke)> Everything()
        {
            for (int i = 0; i < WorldCount; i++)
                if (ForWorld(i) is Surface surface)
                    for (int k = 0; k < surface.marks.Count; k++) yield return (i, k, surface.marks[k]);
        }

        internal static IEnumerable<GroundStroke> Around(int x, int z)
        {
            var surface = Current;
            if (surface != null && surface.tiles.TryGetValue((x, Cell(Wrap(z * (double)Tile))), out var ids))
                foreach (int id in ids) yield return surface.marks[id];
        }

        // The ground is the same but what stands in it has changed.
        internal static void Refresh(int world, double east, double north, float radius) =>
            Changed?.Invoke(world, east, Wrap(north), radius);

        // The stroke that holds a hull resting here.
        internal static bool TryPress(int world, double east, double north, float radius, out GroundStroke press)
        {
            press = default;
            var surface = ForWorld(world);
            double best = radius * radius;
            if (surface == null || !surface.tiles.TryGetValue((Cell(east), Cell(Wrap(north))), out var ids)) return false;
            foreach (int id in ids)
            {
                var mark = surface.marks[id];
                double dx = mark.east - east, dz = Wrap(mark.north - north), d = dx * dx + dz * dz;
                if (mark.op != GroundStroke.Op.Press || d >= best) continue;
                best = d;
                press = mark;
            }
            return press.Valid;
        }

        // Replicas, saves and local strokes all take this path.
        internal static bool Has(int world, int slot, in GroundStroke stroke) =>
            ForWorld(world) is Surface surface && slot < surface.marks.Count && surface.marks[slot].Equals(stroke);

        internal static void Apply(int world, int slot, in GroundStroke stroke)
        {
            var surface = ForWorld(world);
            if (surface == null) planets.Add((world,Seed(world)), surface = new Surface());
            var old = slot < surface.marks.Count ? surface.marks[slot] : stroke;
            surface.Put(slot, stroke);
            double dx = old.east - stroke.east, dz = Wrap(old.north - stroke.north);
            Changed?.Invoke(world, stroke.east, stroke.north, Mathf.Max(stroke.Extent, old.Extent) + (float)Math.Sqrt(dx * dx + dz * dz));
        }

        // Base64 keeps a long history compact inside the JSON journey.
        internal static string Capture()
        {
            using var bytes = new System.IO.MemoryStream();
            using var w = new System.IO.BinaryWriter(bytes);
            foreach (var (world, _, stroke) in Everything())
            {
                w.Write((byte)world);
                stroke.Write(w);
            }
            return Convert.ToBase64String(bytes.ToArray());
        }

        internal static bool Parse(string saved, List<(int, GroundStroke)> into)
        {
            if (string.IsNullOrEmpty(saved)) return true; // Journeys written before strokes.
            const int size = GroundStroke.Bytes + 1;
            var bytes = new byte[saved.Length];
            if (!Convert.TryFromBase64String(saved, bytes, out int length) || length % size != 0 || length > size * Limit) return false;
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(bytes, 0, length));
            for (int left = length / size; left > 0; left--)
            {
                int world = r.ReadByte();
                if (world >= WorldCount) return false;
                var stroke = GroundStroke.Read(r, world);
                if (!stroke.Valid) return false;
                into?.Add((world, stroke));
            }
            return true;
        }

        internal static void Restore(string saved)
        {
            Reset();
            var strokes = new List<(int world, GroundStroke stroke)>();
            if (!Parse(saved, strokes)) return;
            foreach (var (world, stroke) in strokes) Apply(world, Strokes(world), stroke);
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
                    var mark = surface.marks[id];
                    float x = (float)(mark.east - east), z = (float)Wrap(mark.north - north);
                    float dx = x - observer.x, dz = z - observer.z;
                    float distance = dx * dx + dz * dz;
                    if (distance > Region * Region || (count == Visible && distance >= distances[count - 1])) continue;
                    int slot = Mathf.Min(count, Visible - 1);
                    while (slot > 0 && distances[slot - 1] > distance)
                    {
                        distances[slot] = distances[slot - 1];
                        impacts[slot] = impacts[slot - 1];
                        furrows[slot] = furrows[slot - 1];
                        spoils[slot] = spoils[slot - 1];
                        slot--;
                    }
                    distances[slot] = distance;
                    impacts[slot] = new Vector4(x, z, mark.depth, mark.radius);
                    furrows[slot] = new Vector4(mark.axis.x, mark.axis.y, mark.length, mark.seed);
                    spoils[slot] = new Vector4((float)mark.op - (float)GroundStroke.Op.Scar + .9f * surface.Rock(World, id), mark.swell, mark.reach, mark.enter);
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
            Shader.SetGlobalVectorArray("_Spoil", spoils);
        }
    }
}
