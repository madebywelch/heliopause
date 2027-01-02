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
        static double PeriodOf(int world) => 2 * Math.PI * RadiusOf(world);
        // Strokes that already meet on one tile before near twins are combined.
        const int Crowded = 24;
        internal const int Limit = 8192;
        const float Rim = 1.5f; // Metres that a floor lies below the land around it, to be another ground.
        public static event Action<int,double,double,float> Changed;
        // The picture of the ground follows a change over this many seconds, so it
        // slumps and swells instead of jumping. Boots and wheels stand on the new
        // ground at once.
        internal const float Ease = .4f;
        internal static float Stirred { get; private set; } = float.NegativeInfinity;
        // Ground that comes from a save or a long list has lain like that all along.
        internal static void Still() => Stirred = float.NegativeInfinity;
        // One of many small steps while a hull is pulled out. What stands on the
        // ground follows with the first and the last of them.
        internal static bool Slumping { get; set; }
        // Ground under a hull on its way out, which that hull does not rest on. Its
        // tiles are laid one in a frame, and all of them are seen to move from the
        // same moment on, when the last one is there.
        internal static bool Calm { get; private set; }
        const float Laying = .1f;
        // A shallow rut behind a hull that still slides. Its tiles are built on another
        // thread and are seen to move once they are there, as above.
        internal static bool Trailing { get; private set; }

        // Index marks only in affected tiles. Ordinary terrain samples avoid
        // scanning a planet's history even after long flights and revisits.
        sealed class Surface
        {
            internal readonly List<GroundStroke> marks = new();
            internal readonly Dictionary<(int,int), List<int>> tiles = new();
            internal readonly Dictionary<(int,int), List<int>> regions = new();
            readonly List<float> rock = new();
            // How far below the land the floor was that a hull came to rest on.
            // Somebody may have dug there. It follows from the order of the log.
            internal readonly Dictionary<int, float> sunk = new();

            // Bedrock where a stroke ended, looked up once for the shader.
            internal float Rock(int world, int id)
            {
                while (rock.Count <= id) rock.Add(-1);
                if (rock[id] >= 0) return rock[id];
                var mark = marks[id];
                // The land as it was made. The side of a hole is steep, but its
                // soil is no rock for that.
                float H(int a, int b) => IntactHeight(world, mark.east + a * Spacing, mark.north + b * Spacing, 0);
                var normal = new Vector3(H(-1, 0) - H(1, 0), 2 * Spacing, H(0, -1) - H(0, 1)).normalized;
                return rock[id] = GroundMatter.Bedrock(world, mark.east, mark.north, H(0, 0), normal);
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
                double period = PeriodOf(stroke.world);
                Index(stroke, stroke.north, id);
                if (stroke.north + Region >= period * .5) Index(stroke, stroke.north - period, id);
                if (stroke.north - Region <= -period * .5) Index(stroke, stroke.north + period, id);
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
                if (Math.Abs(z) - r > PeriodOf(stroke.world) * .5) return;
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
        // A new flight starts on whole ground, without craters and without pits.
        public static void Reset() => GroundLog.Reset();

        internal static void Clear()
        {
            Wreck.Clear();
            if (planets.Count == 0) return;
            Span<bool> dirty = stackalloc bool[WorldCount];
            dirty.Clear();
            foreach (var key in planets.Keys) dirty[key.Item1] = true;
            planets.Clear();
            Version++;
            for (int i = 0; i < WorldCount; i++)
                if (dirty[i]) Changed?.Invoke(i, 0, 0, float.PositiveInfinity);
        }

        static int Page(double coordinate) => (int)Math.Floor(coordinate / Region);
        static int Cell(double coordinate) => (int)Math.Floor(coordinate / Tile);
        internal static double Wrap(int world, double z)
        {
            double period = PeriodOf(world);
            return Math.Abs(z) <= period * .5 ? z : Math.IEEERemainder(z, period);
        }
        // Around the world underfoot.
        internal static double Wrap(double z) => Wrap(World, z);

        static float Read(int world, double east, double north, out float intensity)
        {
            float offset = intensity = 0;
            var surface = ForWorld(world);
            if (surface == null || !surface.tiles.TryGetValue((Cell(east), Cell(Wrap(world, north))), out var ids)) return 0;
            foreach (int i in ids) surface.marks[i].Sample(east, north, ref offset, ref intensity);
            return offset;
        }

        public static float Sample(double east, double north) => Read(World, east, north, out _);
        internal static float Sample(int world, double east, double north) => Read(world, east, north, out _);

        // Off-stream contact must agree with the one-metre triangles cut
        // into the four-metre bed by IslandStream.ImpactPatch.
        internal static float Contact(int world, double east, double north, ref float dx, ref float dz)
        {
            if (planets.Count == 0 || world != World && GroundLog.Network == null) return 0;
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

        public static float Intensity(double east, double north) => Intensity(World, east, north);

        internal static float Intensity(int world, double east, double north)
        {
            Read(world, east, north, out float value);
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
            double centre = Wrap(world, z);
            if (dx > Tile || dz > Tile || Math.Abs(centre) + dz >= PeriodOf(world) * .5)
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
            if (!double.IsFinite(east) || !double.IsFinite(north) || Math.Abs(east) > Math.PI * RadiusOf(world) * .5 ||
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
            return Lay(world, new GroundStroke(GroundStroke.Op.Scar, world, east, north, depth, radius, axis, length)) != Laid.Refused;
        }

        internal enum Laid { Refused, Asked, Done }

        // A guest asks the host, who owns the ground, and sees the change when
        // it comes back in the shared order.
        internal static Laid Lay(int world, in GroundStroke stroke)
        {
            if (!stroke.Valid) return Laid.Refused;
            if (GroundLog.Guest) return GroundLog.Network.Propose(world, stroke) ? Laid.Asked : Laid.Refused;
            var surface = ForWorld(world);
            int slot = 0;
            var mark = stroke;
            if (surface != null) slot = surface.Choose(world, stroke, out mark);
            if (GroundLog.Full || slot == Strokes(world) && Total() >= Limit) return Laid.Refused;
            GroundStroke? held = slot < Strokes(world) && mark.Replaces(surface.marks[slot]) ? surface.marks[slot] : null;
            List<GroundChange> cuts = null;
            bool floor = false;
            GroundLedger.PrepareTube(world, stroke.east, stroke.north, stroke.Extent);
            if (GroundLedger.Opened(world, stroke.east, stroke.north, stroke.Extent))
            {
                float sunk = held == null ? GroundLedger.Sunk(world, stroke, out float least) : least = surface.sunk.GetValueOrDefault(slot);
                cuts = GroundLog.Deepen(world, stroke, held, sunk);
                floor = least > Rim;
            }
            // There a hull on its way out leaves nothing behind until it is gone. Then
            // its whole hole is cut at once.
            if (floor && stroke.Opening) return Laid.Done;
            // On the floor of a pit only the volume changes. The turf round its rim
            // keeps its shape, and the record that holds the hull says no more.
            if (floor && (held != null || mark.op == GroundStroke.Op.Press)) mark = mark.Quiet(world);
            if (!floor || held != null || mark.op == GroundStroke.Op.Press) GroundLog.Take(new GroundRecord(world, slot, mark));
            if (cuts != null) foreach (var cut in cuts) GroundLedger.Submit(world, cut);
            return Laid.Done;
        }

        internal static int Strokes(int world) => ForWorld(world)?.marks.Count ?? 0;

        static int Total()
        {
            int total = 0;
            for (int i = 0; i < WorldCount; i++) total += Strokes(i);
            return total;
        }

        [NoAutoStaticsCleanup] static readonly List<int> found = new();

        // The strokes that reach a tile or the metre around it, in their order. A
        // thread that builds the tile reads this copy while new ones arrive.
        internal static void Gather(double east, double north, List<GroundStroke> into) =>
            Gather(World, east, north, into);

        internal static void Gather(int world, double east, double north, List<GroundStroke> into)
        {
            into.Clear();
            var surface = ForWorld(world);
            if (surface == null) return;
            // Across the meridian the longitude period is not a multiple of the
            // tile width.
            double half = PeriodOf(world) * .5;
            if (north - 1 < -half || north + Tile + 1 > half)
            {
                foreach (var mark in surface.marks)
                    if (mark.Near(east + Tile * .5, north + Tile * .5, Tile * .71f + 2)) into.Add(mark);
                return;
            }
            found.Clear();
            for (int i = Cell(east - 1); i <= Cell(east + Tile + 1); i++)
            for (int j = Cell(north - 1); j <= Cell(north + Tile + 1); j++)
                if (surface.tiles.TryGetValue((i, j), out var ids))
                    foreach (int id in ids) if (!found.Contains(id)) found.Add(id);
            found.Sort();
            foreach (int id in found) into.Add(surface.marks[id]);
        }

        // The strokes around a point that dug out more than they piled up.
        internal static bool Dug(double east, double north, float range, List<GroundStroke> into)
        {
            into.Clear();
            var surface = Current;
            if (surface == null) return false;
            foreach (var mark in surface.marks)
                if (mark.depth > 0 && mark.Near(east, north, range)) into.Add(mark);
            return into.Count > 0;
        }

        // Counts up with every change, so that a reader knows when to look again.
        internal static int Version { get; private set; }

        // The ground is the same but what stands in it has changed.
        internal static void Refresh(int world, double east, double north, float radius, bool calm = false)
        {
            GroundLedger.Struck(world, east, Wrap(world, north), radius, false);
            Calm = calm;
            Changed?.Invoke(world, east, Wrap(world, north), radius);
            Calm = false;
        }

        // The stroke that holds a hull resting here.
        internal static bool TryPress(int world, double east, double north, float radius, out GroundStroke press) =>
            TryPress(world, east, north, radius, out press, out _);

        internal static bool TryPress(int world, double east, double north, float radius, out GroundStroke press, out float sunk)
        {
            press = default;
            sunk = 0;
            var surface = ForWorld(world);
            double best = radius * radius;
            if (surface == null || !surface.tiles.TryGetValue((Cell(east), Cell(Wrap(world, north))), out var ids)) return false;
            foreach (int id in ids)
            {
                var mark = surface.marks[id];
                double dx = mark.east - east, dz = Wrap(world, mark.north - north), d = dx * dx + dz * dz;
                if (mark.op != GroundStroke.Op.Press || d >= best) continue;
                best = d;
                press = mark;
                sunk = surface.sunk.GetValueOrDefault(id);
            }
            return press.Valid;
        }

        // GroundLog hands over every stroke in its turn.
        internal static void Apply(int world, int slot, in GroundStroke stroke, bool hidden=false)
        {
            var surface = ForWorld(world);
            if (surface == null) planets.Add((world,Seed(world)), surface = new Surface());
            bool known = slot < surface.marks.Count;
            var old = known ? surface.marks[slot] : stroke;
            // One of the states between the first movement of a hull and its hole.
            bool step = known && stroke.Opening && old.Opening;
            if (!known || !stroke.Opening)
            {
                surface.sunk.Remove(slot);
                if (stroke.op == GroundStroke.Op.Press)
                {
                    GroundLedger.PrepareTube(world, stroke.east, stroke.north, stroke.Extent);
                    if (GroundLedger.Opened(world, stroke.east, stroke.north, stroke.Extent))
                        surface.sunk.Add(slot, GroundLedger.Sunk(world, stroke, out _));
                }
            }
            surface.Put(slot, stroke);
            if(!hidden) Version++;
            double dx = old.east - stroke.east, dz = Wrap(world, old.north - stroke.north);
            float reach = Mathf.Max(stroke.Extent, old.Extent) + (float)Math.Sqrt(dx * dx + dz * dz);
            GroundLedger.Struck(world, stroke.east, stroke.north, reach, true, step);
            if(hidden) return;
            Slumping = step;
            Calm = stroke.Opening || old.Opening;
            // The volume beside a pit has no memory and changes in one frame, so the
            // tiles there change with it. Eased, they would stand apart until then.
            bool waits = GroundLedger.Waits(world, stroke.east, stroke.north, reach);
            Trailing = !known && !waits && stroke.op == GroundStroke.Op.Furrow && stroke.depth is > 0 and <= ProximityFlight.BellyDepth;
            Stirred = waits ? float.NegativeInfinity : Time.time + (Calm || Trailing ? Laying : 0);
            Changed?.Invoke(world, stroke.east, stroke.north, reach);
            Slumping = Calm = Trailing = false;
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
                    float kind = (float)mark.op - (float)GroundStroke.Op.Scar + .9f * surface.Rock(World, id);
                    var furrow = new Vector4(mark.axis.x, mark.axis.y, mark.length, mark.seed);
                    if (mark.op == GroundStroke.Op.Press)
                    {
                        // The heap that still stands. Cracks open in it with the first
                        // movement and go under as it sinks.
                        // Sand runs together as fast as it opens.
                        float held = mark.enter, strain = Mathf.SmoothStep(0, 1, (1 - held) / .05f) * Mathf.SmoothStep(0, 1, held / .4f) *
                            (GroundMatter.Sandy(World, mark.east, mark.north) ? .1f : .85f);
                        Show(new Vector4(x, z, strain, mark.radius), new Vector4(kind, held * mark.swell, mark.reach, 1));
                        if (!mark.Opening) continue;
                        mark = mark.Vacate(World);
                        kind++;
                        Show(new Vector4(x, z, (1 - held) * mark.depth, mark.radius), new Vector4(kind, (1 - held) * mark.swell, mark.reach, mark.Taper));
                        continue;
                    }
                    Show(new Vector4(x, z, mark.depth, mark.radius), new Vector4(kind, mark.swell, mark.reach, mark.Taper));

                    void Show(Vector4 impact, Vector4 spoil)
                    {
                        if (count == Visible && distance >= distances[count - 1]) return;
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
                        impacts[slot] = impact;
                        furrows[slot] = furrow;
                        spoils[slot] = spoil;
                        if (count < Visible) count++;
                    }
                }
            }
            return count;
        }

        public static void Upload(double east, double north, Vector3 observer)
        {
            int count = Collect(east, north, observer);
            Shader.SetGlobalVector("_GroundClock", new Vector4(Time.time, 1 / Ease));
            Shader.SetGlobalInteger("_ImpactCount", count);
            if (count == 0) return;
            Shader.SetGlobalVectorArray("_Impact", impacts);
            Shader.SetGlobalVectorArray("_Furrow", furrows);
            Shader.SetGlobalVectorArray("_Spoil", spoils);
        }
    }
}
