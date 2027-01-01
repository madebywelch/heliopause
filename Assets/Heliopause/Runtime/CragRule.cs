using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;
using static Unity.Mathematics.math;

namespace Heliopause
{
    struct Crag
    {
        internal double east, north;
        internal float height;     // Of its root above the datum
        internal float ground;     // Of the soil it stands in, there
        internal quaternion turn;
        internal float size, tone, wet;
        internal float2 grade;     // Of the ground it stands in
        internal int form;
        internal readonly float Reach => size * CragShapes.Forms[form].Reach;
        internal readonly float High => size * CragShapes.Forms[form].High;
    }

    // Where great rock stands on Vesper, and why. Place and seed alone decide it, so
    // everybody meets the same rocks and no save holds them.
    // 1. The land is a pile of lava flows. Where a slope cuts the hard heart of one,
    //    or the ground itself makes a step, columns break out for a short stretch.
    //    Soil hides the rest, so the next stretch is higher or lower on the hill.
    // 2. What frost and roots take from a wall lies below it, large blocks farthest.
    // 3. Crests lose their soil first. What was least jointed stays as a tor. On flat
    //    ground only the last stumps of a flow are left.
    // 4. A stream and the surf carry off the soil and round the blocks they cannot move.
    // 5. Where a stream runs deep along its bank it undercuts the rock there.
    static class CragRule
    {
        internal const int Side = 128;
        const int Step = 16, Row = Side / Step + 3;
        const int Plot = 32, Plots = Side / Plot, Margin = 3; // Plots around a square whose seats may crowd out its own
        const float Flow = 30; // Thickness of one lava flow, metres

        // The square of a trial, middle and half its side. Tests set it.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static (double east, double north, float half)? Trial;

        // Only a trial grows them. Journeys of 0460 and 0461 already fly on land 3 and
        // keep it as it is, so that revision alone must not bring rocks.
        internal static bool Grow(int world) => world == 0 && Highland(world) && Trial != null;

        static bool Within(double east, double north) => Trial is not { } t ||
            System.Math.Abs(east - t.east) < t.half && System.Math.Abs(north - t.north) < t.half;

        // The ground of the contact tiles, before anybody dug in it.
        static float Bed(double east, double north)
        {
            double u = System.Math.Floor(east / Spacing), v = System.Math.Floor(north / Spacing);
            float s = (float)(east / Spacing - u), t = (float)(north / Spacing - v);
            float At(int i, int j) => IntactHeight(0, (u + i) * Spacing, (v + j) * Spacing, 0);
            float right = At(1, 0), top = At(0, 1);
            return s + t <= 1 ? At(0, 0) * (1 - s - t) + s * right + t * top : At(1, 1) * (s + t - 1) + (1 - s) * top + (1 - t) * right;
        }

        static float Field(double east, double north, float wave, float salt)
        {
            var p = PointOn(0, east / RadiusOf(0), north / RadiusOf(0)) / wave;
            return Noise(RotateBand(p) + new Vector3(salt, 3 * salt, 7 * salt));
        }

        // Which flow the ground lies in: whole numbers are the hard hearts. The pile
        // has been warped a little since.
        static float Layer(double east, double north, float height) => (height + 14 * Field(east, north, 420, 5)) / Flow;

        // A place where rock may break out, one at most in each plot of the world.
        struct Seat
        {
            internal double east, north;
            internal float grade, share, rank, room;
            internal float2 fall; // Downhill
            internal bool wall, flat;
            internal uint own;
        }

        static bool Take(int x, int z, out Seat seat)
        {
            seat = default;
            var random = new Unity.Mathematics.Random(SiteSeed(0, x, z) ^ 0x5bd1e995u | 1);
            double e = (x + (double)random.NextFloat()) * Plot, n = (z + (double)random.NextFloat()) * Plot;
            float rank = random.NextFloat(), room = random.NextFloat(42, 58);
            float wide = Field(e, n, 74, 11), stand = Field(e, n, 95, 23) + .5f * (Field(e, n, 31, 29) - .5f);
            // Some hills are full of rock and the next one is all turf.
            float rare = .9f * (.5f - Field(e, n, 560, 17));
            bool open = wide > .34f + rare, kept = stand > .55f + .5f * rare;
            if (!open && !kept) return false;
            var land = ReliefMap.Sample(e, n, 0);
            float h = land.height;
            if (h < 2.2f || land.flow > .5f && h - land.floor < 2.5f) return false;

            float2 Grade(float far, out float mean)
            {
                float right = IntactHeight(0, e + far, n, 0), left = IntactHeight(0, e - far, n, 0);
                float top = IntactHeight(0, e, n + far, 0), low = IntactHeight(0, e, n - far, 0);
                mean = (right + left + top + low) / 4;
                return float2(right - left, top - low) / (2 * far);
            }
            float2 slope = Grade(7, out _);
            float grade = length(slope), broad = length(Grade(28, out float around)), bare = h - around;
            float layer = Layer(e, n, h), flow = round(layer);
            // Not every flow was thick enough to cool into columns.
            bool heart = Hash(unchecked((uint)(int)flow * 2654435769u + Seed(0))) <= .75f && abs(layer - flow) * Flow < 9;
            bool wall = open && grade > .12f && (heart || grade - broad > .10f);
            bool crest = bare > .7f;
            if (!wall && (!kept || grade > .3f || !crest && !heart)) return false;
            seat = new Seat { east = e, north = n, grade = grade, fall = grade > 1e-4f ? -slope / grade : float2(0, 1),
                share = wall ? wide : stand, rank = rank, room = room, wall = wall, flat = !crest, own = random.NextUInt() | 1 };
            return true;
        }

        // Concurrent squares fill every entry before reading either array.
        [System.ThreadStatic, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static float[] heights;
        [System.ThreadStatic, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static Seat[] candidates;
        [System.ThreadStatic, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static List<Lode> lodes;

        internal static void Lay(int x0, int z0, List<Crag> into)
        {
            int first = into.Count;
            double east = x0 * (double)Side, north = z0 * (double)Side;
            var random = new Unity.Mathematics.Random(SiteSeed(0, x0, z0) | 1);
            var ground = heights ??= new float[Row * Row];
            for (int j = 0; j < Row; j++)
            for (int i = 0; i < Row; i++)
            {
                double e = east + (i - 1) * Step, n = north + (j - 1) * Step;
                ground[j * Row + i] = IntactHeight(0, e, n, 0);
            }

            float Height(float x, float z)
            {
                float u = x / Step + 1, v = z / Step + 1;
                int i = clamp((int)u, 0, Row - 2), j = clamp((int)v, 0, Row - 2), n = j * Row + i;
                return lerp(lerp(ground[n], ground[n + 1], u - i), lerp(ground[n + Row], ground[n + Row + 1], u - i), v - j);
            }
            float2 Slope(float x, float z) => float2(Height(x + 6, z) - Height(x - 6, z), Height(x, z + 6) - Height(x, z - 6)) / 12;

            // Sunk to the lowest side of its foot, less a share on a slope.
            void Set(int form, float x, float z, float size, quaternion turn, float sunk, float wet, float tone)
            {
                double e = east + x, n = north + z;
                if (!Within(e, n)) return;
                float reach = .55f * size * CragShapes.Forms[form].Reach, root = Bed(e, n), low = root;
                if (reach > .5f) for (int k = 0; k < 4; k++) low = min(low, Bed(e + (k - 1) % 2 * reach, n + (k - 2) % 2 * reach));
                into.Add(new Crag { east = e, north = n, height = lerp(root, low, .7f) - sunk, ground = root, turn = turn, size = size, form = form,
                    grade = Slope(x, z), wet = wet, tone = tone });
            }

            static quaternion Turned(float angle) => Unity.Mathematics.quaternion.RotateY(angle);

            // Fallen pieces, soil to their waist. Small ones stay near the foot.
            void Spill(ref Unity.Mathematics.Random plot, float2 at, float size, float wet, float tone)
            {
                var lying = mul(Turned(plot.NextFloat(2 * PI)), Unity.Mathematics.quaternion.Euler(plot.NextFloat(-.6f, .6f), 0, plot.NextFloat(-.6f, .6f)));
                Set(CragShapes.FirstBlock + plot.NextInt(CragShapes.Blocks), at.x, at.y, size, lying, size * plot.NextFloat(.15f, .85f), wet, tone);
            }

            // Often a second, shorter stretch lies higher or lower on the same hill.
            void Outcrop(in Seat seat, float2 at)
            {
                var plot = new Unity.Mathematics.Random(seat.own);
                float extent = plot.NextFloat(6, 16);
                Stretch(ref plot, seat, at, extent, 1);
                if (plot.NextFloat() > .65f) return;
                float2 along = float2(-seat.fall.y, seat.fall.x);
                float off = plot.NextFloat(10, 18) * (plot.NextBool() ? 1 : -1);
                Stretch(ref plot, seat, at + off * seat.fall + plot.NextFloat(-9, 9) * along, 6, .75f);
            }

            void Stretch(ref Unity.Mathematics.Random plot, in Seat seat, float2 at, float extent, float share)
            {
                float2 fall = seat.fall, along = float2(-fall.y, fall.x);
                float tone = plot.NextFloat();
                // The steeper the hill, the more of the flow it has laid open. No wall
                // stands higher than the hill behind it, or it would be a fence.
                float bared = clamp(1.8f + 17 * seat.grade, 3, 10) * share * plot.NextFloat(.75f, 1.2f);
                for (float s = -extent; ;)
                {
                    float size = plot.NextFloat(.5f, 1.2f), half = .5f * CragShapes.WallLength * size, middle = s + .75f * half;
                    if (middle + half > min(20, extent + 6)) break;
                    // It comes out of the turf at one end and goes under at the other.
                    float show = bared * plot.NextFloat(.5f, 1.15f) * (1 - .7f * pow(abs(middle) / (extent + 6), 2));
                    int form = CragShapes.Walls - 1;
                    while (form > 0 && .9f * size * CragShapes.Forms[CragShapes.FirstWall + form].High < show) form--;
                    form += CragShapes.FirstWall;
                    float2 p = at + middle * along + plot.NextFloat(-3.5f, 3.5f) * fall;
                    var facing = mul(Turned(plot.NextFloat(-.45f, .45f)), Unity.Mathematics.quaternion.LookRotation(float3(fall.x, 0, fall.y), up()));
                    Set(form, p.x, p.y, size, facing, max(.3f, .95f * size * CragShapes.Forms[form].High - show), .35f, tone);
                    // Here and there a stretch has fallen out.
                    s += 2 * half * plot.NextFloat(.65f, 1) + (plot.NextFloat() < .35f ? plot.NextFloat(3, 7) : 0);
                }
                for (int k = 3 + plot.NextInt(9); k > 0; k--)
                {
                    float run = plot.NextFloat(), bulk = plot.NextFloat();
                    Spill(ref plot, at + fall * (3 + 19 * run * run) + along * (plot.NextFloat(-1, 1) * (extent + 3)),
                        (.4f + 1.4f * bulk * bulk) * (.7f + .5f * run), .35f, tone);
                }
                for (int k = 6 + plot.NextInt(10); k > 0; k--)
                    Spill(ref plot, at + fall * plot.NextFloat(1.8f, 11) + along * (plot.NextFloat(-1, 1) * (extent + 1)), plot.NextFloat(.13f, .34f), .35f, tone);
            }

            void Stand(in Seat seat, float2 at)
            {
                var plot = new Unity.Mathematics.Random(seat.own);
                float tone = plot.NextFloat();
                // The middle of a stand kept the highest rock.
                float worth = saturate((seat.share - .52f) * 3.5f + plot.NextFloat(-.2f, .2f)) * (seat.flat ? .7f : 1);
                int form = clamp((int)((1 - worth) * CragShapes.Tors), 0, CragShapes.Tors - 1);
                float size = plot.NextFloat(.8f, 1.2f), reach = size * CragShapes.Forms[form].Reach;
                Set(form, at.x, at.y, size, Turned(plot.NextFloat(2 * PI)), plot.NextFloat(.04f, .2f) * size * CragShapes.Forms[form].High, .1f, tone);
                // What stood beside it was more jointed and is lower and deeper in the soil.
                for (int k = plot.NextInt(0, 4); k > 0; k--)
                {
                    int small = min(form + 1 + plot.NextInt(4), CragShapes.Tors - 1);
                    float bulk = plot.NextFloat(.5f, 1.1f), way = plot.NextFloat(2 * PI);
                    float2 p = at + (reach + bulk * CragShapes.Forms[small].Reach * plot.NextFloat(.5f, 1) + plot.NextFloat(0, 7)) * float2(cos(way), sin(way));
                    if (Height(p.x, p.y) < 1.5f) continue;
                    Set(small, p.x, p.y, bulk, Turned(plot.NextFloat(2 * PI)), plot.NextFloat(.1f, .55f) * bulk * CragShapes.Forms[small].High, .1f, tone);
                }
                for (int k = plot.NextInt(6, 16); k > 0; k--)
                {
                    float way = plot.NextFloat(2 * PI), bulk = plot.NextFloat();
                    Spill(ref plot, at + reach * plot.NextFloat(.8f, 2.3f) * float2(cos(way), sin(way)), .15f + 1.05f * bulk * bulk * bulk, .1f, tone);
                }
            }

            // Of two seats too close to each other the stronger one stays, whichever
            // square asks. So every stretch ends before the next begins.
            const int Many = Plots + 2 * Margin;
            var seats = candidates ??= new Seat[Many * Many];
            for (int j = 0; j < Many; j++)
            for (int i = 0; i < Many; i++) Take(x0 * Plots + i - Margin, z0 * Plots + j - Margin, out seats[j * Many + i]);
            for (int j = Margin; j < Margin + Plots; j++)
            for (int i = Margin; i < Margin + Plots; i++)
            {
                var seat = seats[j * Many + i];
                if (seat.own == 0) continue;
                bool crowded = false;
                foreach (var other in seats)
                {
                    if (other.own == 0 || other.rank <= seat.rank) continue;
                    double de = other.east - seat.east, dn = other.north - seat.north;
                    crowded |= de * de + dn * dn < other.room * other.room;
                }
                if (crowded) continue;
                var at = float2((float)(seat.east - east), (float)(seat.north - north));
                if (seat.wall) Outcrop(seat, at); else Stand(seat, at);
            }

            const int Bar = 8;

            // Metres of the bed above the running water, on the triangles of both.
            float Rise(float2 p, out float water)
            {
                var column = RiverTriangle(east + p.x, north + p.y);
                water = column.y - OpenOcean.Draft;
                return column.x - water;
            }

            // Walk down the bank to the waterline. Only the plot that holds the
            // place there sets a ledge, so no two plots set the same one.
            void Ledge(int i, int j, float2 at, uint own)
            {
                float2 fall = default;
                for (int k = 0; k < 4; k++)
                {
                    const float far = 3;
                    float2 grade = float2(Rise(at + float2(far, 0), out _) - Rise(at - float2(far, 0), out _),
                        Rise(at + float2(0, far), out _) - Rise(at - float2(0, far), out _)) / (2 * far);
                    float steep = length(grade);
                    if (steep < .04f) return;
                    fall = -grade / steep;
                    at += fall * clamp(Rise(at, out _) / steep, -5, 5);
                }
                if (any(int2(floor(at / Bar)) != int2(i, j)) || abs(Rise(at, out float water)) > .12f) return;
                double e = east + at.x, n = north + at.y;
                if (!Within(e, n) || Field(e, n, 48, 37) < .46f) return;
                // A shallow point gathers gravel. A spit has no bank, a chute no still line.
                float2 along = float2(-fall.y, fall.x);
                float back = Rise(at - 5 * fall, out _);
                Rise(at - 4 * along, out float above);
                Rise(at + 4 * along, out float below);
                if (back < .25f || Rise(at + 5 * fall, out _) > -.4f || abs(above - below) > .4f) return;

                var plot = new Unity.Mathematics.Random(own ^ 0x2545f491u | 1);
                // Lean it with the land behind, so that its back stays in the turf.
                var turn = mul(Unity.Mathematics.quaternion.LookRotation(float3(fall.x, 0, fall.y), up()),
                    mul(Turned(plot.NextFloat(-.2f, .2f)), Unity.Mathematics.quaternion.RotateX(clamp(.1f * (back - .55f), -.03f, .1f))));
                into.Add(new Crag { east = e, north = n, height = water + plot.NextFloat(-.1f, .1f), ground = water, turn = turn,
                    size = plot.NextFloat(.85f, 1.2f), form = CragShapes.FirstLedge + plot.NextInt(CragShapes.Ledges),
                    wet = .7f, tone = saturate(Field(e, n, 140, 41)) });
            }

            for (int j = 0; j < Side / Bar; j++)
            for (int i = 0; i < Side / Bar; i++)
            {
                float x = (i + random.NextFloat()) * Bar, z = (j + random.NextFloat()) * Bar, chance = random.NextFloat();
                uint own = random.NextUInt() | 1;
                float h = Height(x, z);
                if (h < -1.5f) continue;
                var land = ReliefMap.Sample(east + x, north + z, 0);
                if (land.standing > 0 && abs(land.height - land.standing) < 3) Ledge(i, j, float2(x, z), own);
                bool surf = h < 1.6f && length(Slope(x, z)) > .10f && Field(east + x, north + z, 47, 61) > .5f;
                bool stream = h > .3f && land.flow > .55f && h - land.floor < 1.7f && Field(east + x, north + z, 26, 53) > .42f;
                // Beyond the last turf, frost lifts broken basalt through patches of soil.
                // Use the plot's own dice so the shore and stream stones stay put.
                if (!surf && !stream)
                {
                    if (ReliefMap.Revision != 4 || chance > .24f || h < 2.2f ||
                        land.flow > .5f && h - land.floor < 2.5f || length(Slope(x, z)) > .3f ||
                        Field(east + x, north + z, 32, 71) < .46f) continue;
                    double lat = (east + x) / RadiusOf(0), lon = (north + z) / RadiusOf(0);
                    var zone = WorldClimate.Zone(0, lat, lon, h);
                    if (PlantLine.Hold(3, PlantLine.Warmth(0, zone, PointOn(0, lat, lon))) > 0) continue;

                    var frost = new Unity.Mathematics.Random(own);
                    float shade = frost.NextFloat(), scale = frost.NextFloat(.55f, 1.65f);
                    Spill(ref frost, float2(x, z), scale, .1f, shade);
                    for (int k = frost.NextInt(2, 6); k > 0; k--)
                    {
                        float2 offset = frost.NextFloat2Direction() * frost.NextFloat(1, 3);
                        Spill(ref frost, float2(x, z) + scale * offset, scale * frost.NextFloat(.14f, .55f), .1f, shade);
                    }
                    continue;
                }
                if (chance > .55f) continue;
                var plot = new Unity.Mathematics.Random(own);
                int stones = plot.NextInt(1, 5);
                float2 at = float2(x, z);
                float tone = plot.NextFloat();
                for (int k = 0; k < stones; k++)
                {
                    float size = (k == 0 ? .7f : .3f) + 1.5f * pow(plot.NextFloat(), 3);
                    var lying = mul(Unity.Mathematics.quaternion.RotateY(plot.NextFloat(2 * PI)), Unity.Mathematics.quaternion.RotateX(plot.NextFloat(-.25f, .25f)));
                    Set(CragShapes.FirstBoulder + plot.NextInt(CragShapes.Boulders), at.x, at.y, size, lying, size * plot.NextFloat(0, .3f), .8f, tone);
                    sincos(plot.NextFloat(2 * PI), out float s, out float c);
                    at += size * plot.NextFloat(1.1f, 1.9f) * float2(c, s);
                }
            }
            if (into.Count > first) ClearOre(into, first, east + Side / 2, north + Side / 2);
        }

        static void ClearOre(List<Crag> rocks, int first, double east, double north)
        {
            const float tool = 1.5f;
            // Fallen blocks can roll past the square. Gather covers the girth of each lode.
            float range = 0;
            for (int i = first; i < rocks.Count; i++)
            {
                var rock = rocks[i];
                range = max(range, (float)length(double2(rock.east - east, rock.north - north)) + rock.Reach + tool);
            }
            Strata.Gather(0, east, north, range, lodes ??= new List<Lode>());
            foreach (var body in lodes)
            {
                if (body.ore is not (Matter.Iron or Matter.Graphite or Matter.Quartz or Matter.Copper) ||
                    !PulseVeins.Outcrop(0, body, out double x, out double z)) continue;
                for (int i = rocks.Count - 1; i >= first; i--)
                {
                    var rock = rocks[i];
                    double dx = rock.east - x, dz = rock.north - z, reach = rock.Reach + tool;
                    if (dx * dx + dz * dz <= reach * reach) rocks.RemoveAt(i);
                }
            }
        }
    }
}
