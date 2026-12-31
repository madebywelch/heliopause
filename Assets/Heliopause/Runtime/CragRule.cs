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
    //    a wall of columns breaks out along the hill, always at the height of that flow.
    // 2. What frost and roots take from a wall lies below it, large blocks farthest.
    // 3. Crests and spurs lose their soil first. What was least jointed stays as a tor.
    // 4. A stream and the surf carry off the soil and round the blocks they cannot move.
    static class CragRule
    {
        internal const int Side = 128;
        const int Step = 16, Row = Side / Step + 3;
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

        internal static void Lay(int x0, int z0, List<Crag> into)
        {
            double east = x0 * (double)Side, north = z0 * (double)Side;
            var random = new Unity.Mathematics.Random(SiteSeed(0, x0, z0) | 1);
            var ground = new float[Row * Row];
            var layer = new float[Row * Row];
            for (int j = 0; j < Row; j++)
            for (int i = 0; i < Row; i++)
            {
                double e = east + (i - 1) * Step, n = north + (j - 1) * Step;
                float h = ground[j * Row + i] = IntactHeight(0, e, n, 0);
                layer[j * Row + i] = Layer(e, n, h);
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
                for (int k = 0; k < 4; k++) low = min(low, Bed(e + (k - 1) % 2 * reach, n + (k - 2) % 2 * reach));
                into.Add(new Crag { east = e, north = n, height = lerp(root, low, .7f) - sunk, turn = turn, size = size, form = form,
                    grade = Slope(x, z), wet = wet, tone = tone });
            }

            quaternion Tumble(float most) => mul(Unity.Mathematics.quaternion.RotateY(random.NextFloat(2 * PI)),
                Unity.Mathematics.quaternion.Euler(random.NextFloat(-most, most), 0, random.NextFloat(-most, most)));

            void Rim(int n, float x, float z)
            {
                float a = layer[n], b = layer[n + 1], c = layer[n + Row], d = layer[n + Row + 1];
                float least = min(min(a, b), min(c, d)), most = max(max(a, b), max(c, d));
                for (int flow = (int)ceil(least); flow <= most; flow++)
                {
                    // Not every flow was thick enough to cool into columns.
                    if (Hash(unchecked((uint)flow * 2654435769u + Seed(0))) > .62f) continue;
                    float2 from = default, to = default;
                    int met = 0;
                    void Cross(float p, float q, float2 u, float2 v)
                    {
                        if (p < flow == q < flow) return;
                        var at = lerp(u, v, (flow - p) / (q - p));
                        if (met++ == 0) from = at; else to = at;
                    }
                    Cross(a, b, float2(0, 0), float2(1, 0));
                    Cross(b, d, float2(1, 0), float2(1, 1));
                    Cross(c, d, float2(0, 1), float2(1, 1));
                    Cross(a, c, float2(0, 0), float2(0, 1));
                    float span = distance(from, to) * Step;
                    // The draws come first, so that one gap does not change the next wall.
                    float draw = random.NextFloat(), tone = random.NextFloat(), pick = random.NextFloat();
                    if (met < 2 || span < 5) continue;
                    float2 at = float2(x, z) + .5f * Step * (from + to), fall = -Slope(at.x, at.y);
                    float grade = length(fall);
                    float share = Field(east + at.x, north + at.y, 74, 11 + flow);
                    if (grade < .09f || share < .50f) continue;
                    fall /= grade;
                    float size = clamp((span + 2.5f) / CragShapes.WallLength, .7f, 1.4f);
                    // The steeper the hill, the more of the flow it has laid open.
                    int form = CragShapes.FirstWall + clamp((int)(3.6f - 9 * grade + pick), 0, CragShapes.Walls - 1);
                    var facing = Unity.Mathematics.quaternion.LookRotation(float3(fall.x, 0, fall.y), up());
                    // It comes out of the turf at one end of its stretch and goes under at the other.
                    float buried = .72f * (1 - smoothstep(.50f, .66f, share)) * size * CragShapes.Forms[form].High;
                    Set(form, at.x, at.y, size, facing, .3f + buried, .35f, tone);
                    int blocks = 2 + (int)(6 * draw);
                    for (int k = 0; k < blocks; k++)
                    {
                        float run = random.NextFloat(), bulk = random.NextFloat();
                        float2 foot = at + fall * (3.2f + 17 * run * run) + float2(-fall.y, fall.x) * (random.NextFloat(-.6f, .6f) * span);
                        float piece = (.45f + .95f * bulk * bulk) * (.75f + .5f * run);
                        Set(CragShapes.FirstBlock + random.NextInt(CragShapes.Blocks), foot.x, foot.y, piece, Tumble(.5f),
                            piece * random.NextFloat(.1f, .5f), .35f, tone);
                    }
                }
            }

            for (int j = 1; j < Row - 2; j++)
            for (int i = 1; i < Row - 2; i++) Rim(j * Row + i, (i - 1) * Step, (j - 1) * Step);

            const int Plot = 32;
            for (int j = 0; j < Side / Plot; j++)
            for (int i = 0; i < Side / Plot; i++)
            {
                float x = (i + random.NextFloat(.15f, .85f)) * Plot, z = (j + random.NextFloat(.15f, .85f)) * Plot;
                float pick = random.NextFloat(), tone = random.NextFloat(), chance = random.NextFloat(), turn = random.NextFloat(2 * PI);
                uint own = random.NextUInt() | 1;
                double e = east + x, n = north + z;
                float h = Height(x, z), grade = length(Slope(x, z));
                if (h < 2.2f || grade > .5f) continue;
                float bare = (4 * h - Height(x + Step, z) - Height(x - Step, z) - Height(x, z + Step) - Height(x, z - Step)) / 4;
                float stand = Field(e, n, 95, 23) + .5f * (Field(e, n, 31, 29) - .5f) + .09f * clamp(bare, -1, 1.5f);
                if (stand + .10f * (chance - .5f) < .745f) continue;
                if (ReliefMap.Sample(e, n, 0).flow > .5f) continue;
                // The middle of a stand kept the highest rock.
                float worth = saturate((stand - .71f) * 5 + .35f * (pick - .5f));
                int form = clamp((int)((1 - worth) * CragShapes.Tors), 0, CragShapes.Tors - 1);
                var plot = new Unity.Mathematics.Random(own);
                float size = plot.NextFloat(.85f, 1.2f);
                Set(form, x, z, size, Unity.Mathematics.quaternion.RotateY(turn), .25f, .1f, tone);
                // Its neighbours follow the joint that runs through all of them.
                float strike = 2 * PI * Field(e, n, 900, 41);
                float2 along = float2(cos(strike), sin(strike));
                int others = plot.NextInt(1, 4);
                float side = plot.NextBool() ? 1 : -1, reach = size * CragShapes.Forms[form].Reach;
                for (int k = 0; k < others; k++, side = -side)
                {
                    int small = min(form + 1 + plot.NextInt(3), CragShapes.Tors - 1);
                    float far = reach + CragShapes.Forms[small].Reach + plot.NextFloat(-1.5f, 4) + k / 2 * 7;
                    float2 at = float2(x, z) + side * far * along + plot.NextFloat(-3, 3) * float2(-along.y, along.x);
                    if (Height(at.x, at.y) < 1.5f) continue;
                    Set(small, at.x, at.y, plot.NextFloat(.7f, 1.15f), Unity.Mathematics.quaternion.RotateY(turn + k * PI / 3), .25f, .1f, tone);
                }
                for (int k = plot.NextInt(3, 8); k > 0; k--)
                {
                    float a = plot.NextFloat(2 * PI), r = reach * plot.NextFloat(.9f, 2.1f), piece = .4f + .8f * pow(plot.NextFloat(), 2);
                    var lying = mul(Unity.Mathematics.quaternion.RotateY(plot.NextFloat(2 * PI)), Unity.Mathematics.quaternion.Euler(plot.NextFloat(-.4f, .4f), 0, plot.NextFloat(-.4f, .4f)));
                    Set(CragShapes.FirstBlock + plot.NextInt(CragShapes.Blocks), x + r * cos(a), z + r * sin(a), piece, lying, piece * plot.NextFloat(.2f, .6f), .1f, tone);
                }
            }

            const int Bar = 8;
            for (int j = 0; j < Side / Bar; j++)
            for (int i = 0; i < Side / Bar; i++)
            {
                float x = (i + random.NextFloat()) * Bar, z = (j + random.NextFloat()) * Bar, chance = random.NextFloat();
                uint own = random.NextUInt() | 1;
                float h = Height(x, z);
                if (h < -1.5f) continue;
                var land = ReliefMap.Sample(east + x, north + z, 0);
                bool surf = h < 1.6f && length(Slope(x, z)) > .10f && Field(east + x, north + z, 47, 61) > .5f;
                bool stream = h > .3f && land.flow > .55f && h - land.floor < 1.7f && Field(east + x, north + z, 26, 53) > .42f;
                if (!surf && !stream || chance > .55f) continue;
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
        }
    }
}
