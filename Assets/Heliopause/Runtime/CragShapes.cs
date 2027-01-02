using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // The great rocks of Vesper, cut once from fixed seeds. Lava that cools slowly
    // shrinks into upright columns, five or six sided, across the way it lost its
    // heat. Below they are slender and even, above them the same flow broke into
    // blunt blocks. Weather opens the joints, lifts off the blocks and rounds what
    // stays. After Goehring and Morris, Scaling of columnar joints in basalt, 2008.
    sealed class CragShapes : IDisposable
    {
        internal enum Kind { Tor, Wall, Block, Boulder, Ledge }

        internal readonly struct Form
        {
            internal readonly Kind Kind;
            internal readonly float High, Reach; // Above its root and around it, metres
            internal Form(Kind kind, float high, float reach) => (Kind, High, Reach) = (kind, high, reach);
        }

        internal const int Levels = 3, Tors = 6, Walls = 4, Blocks = 4, Boulders = 4, Ledges = 3;
        internal const int FirstWall = Tors, FirstBlock = FirstWall + Walls, FirstBoulder = FirstBlock + Blocks, FirstLedge = FirstBoulder + Boulders, Count = FirstLedge + Ledges;
        // One wall covers this much of the rim it breaks from.
        internal const float WallLength = 14;

        // Known before any shape is cut, so that the rule can place them.
        internal static readonly Form[] Forms =
        {
            new(Kind.Tor, 12.5f, 6.4f), new(Kind.Tor, 9.5f, 5.6f), new(Kind.Tor, 7, 6.2f), new(Kind.Tor, 5.2f, 3.8f), new(Kind.Tor, 4, 4.4f), new(Kind.Tor, 3.2f, 3),
            new(Kind.Wall, 9, 10), new(Kind.Wall, 7.5f, 9.5f), new(Kind.Wall, 6, 9), new(Kind.Wall, 4.6f, 8.5f),
            new(Kind.Block, 1.5f, 1.5f), new(Kind.Block, 1.3f, 1.9f), new(Kind.Block, 1.2f, 1.7f), new(Kind.Block, 1, 1.3f),
            new(Kind.Boulder, .85f, 1), new(Kind.Boulder, .72f, 1), new(Kind.Boulder, .95f, 1), new(Kind.Boulder, .66f, 1),
            new(Kind.Ledge, 1.15f, 5.8f), new(Kind.Ledge, 1.05f, 5.8f), new(Kind.Ledge, 1.25f, 5.8f)
        };

        sealed class Cut
        {
            internal readonly List<Vector3> points = new(), normals = new();
            internal readonly List<float3> straight = new(); // Corners before the rock was bent
            internal readonly List<Color32> tint = new(); // Open sky, worn edge, way from the middle of its block east and north
            internal readonly List<int> faces = new();
        }

        // One block between its joints: an outline seen from above, its ends, how
        // the upper one leans and how far its edges are worn.
        struct Drum
        {
            internal float2[] rim;
            internal float2 middle, lean;
            internal float low, high, wear, seam, taper; // Worn at the top, worn at the foot, narrower at the top by this share
            internal bool open; // Its underside can be seen

            internal readonly float Top(float2 p) => high + dot(lean, p - middle);
            internal readonly bool Holds(float3 p)
            {
                if (p.y < low || p.y > Top(p.xz)) return false;
                for (int i = 0; i < rim.Length; i++)
                {
                    float2 a = rim[i], b = rim[(i + 1) % rim.Length] - a, q = p.xz - a;
                    if (b.x * q.y - b.y * q.x < 0) return false;
                }
                return true;
            }
        }

        readonly Cut[,] cuts = new Cut[Count, Levels + 1];
        readonly Mesh[,] meshes = new Mesh[Count, Levels + 1];
        readonly Task cutting;
        Task baking;
        int made;

        internal CragShapes() => cutting = Task.Run(() => Parallel.For(0, Count, form =>
        {
            for (int level = 0; level < Levels; level++) cuts[form, level] = Shape(form, level);
            if (form < FirstBlock) cuts[form, Contact] = Shape(form, 1, contact: true);
        }));

        internal Mesh this[int form, int level] => meshes[form, level];

        // A few meshes in each frame, then their contact shapes on another thread.
        internal bool Ready(bool now)
        {
            if (made == MeshCount && baking.IsCompleted) { baking.GetAwaiter().GetResult(); return true; }
            if (!now && !cutting.IsCompleted) return false;
            cutting.GetAwaiter().GetResult();
            for (int step = 0; made < MeshCount && (now || step < 6); step++, made++)
            {
                int form = made % Count, level = made / Count;
                var cut = cuts[form, level];
                var mesh = new Mesh { name = $"Crag {form}.{level}" };
                mesh.SetVertices(cut.points);
                mesh.SetNormals(cut.normals);
                mesh.SetColors(cut.tint);
                // Tools and scanners read grade and ore of a rock here. It bears none.
                mesh.SetUVs(0, new Vector2[cut.points.Count]);
                mesh.SetTriangles(cut.faces, 0);
                mesh.UploadMeshData(false);
                meshes[form, level] = mesh;
                cuts[form, level] = null;
            }
            if (made < MeshCount) return false;
            if (baking == null)
            {
                var solid = new EntityId[Count];
                for (int form = 0; form < Count; form++) solid[form] = Collider(form).GetEntityId();
                baking = Task.Run(() => { foreach (var id in solid) Physics.BakeMesh(id, false); });
            }
            if (now) baking.Wait();
            return baking.IsCompleted;
        }

        // Physics uses the middle mesh with unsealed joints and the same foot depth.
        const int Contact = Levels, MeshCount = Count * Levels + FirstBlock;
        internal Mesh Collider(int form) => meshes[form, form < FirstBlock ? Contact : 1];

        internal int Triangles(int form, int level) => (int)meshes[form, level].GetIndexCount(0) / 3;

        static Cut Shape(int form, int level, bool contact = false)
        {
            var random = new Unity.Mathematics.Random(7919u * (uint)form + 101);
            var cut = new Cut();
            if (Forms[form].Kind == Kind.Boulder) { Pebble(cut, form, level); return cut; }
            var drums = Forms[form].Kind switch
            {
                Kind.Tor => Tor(ref random, form),
                Kind.Wall => Wall(ref random, form),
                Kind.Ledge => Ledge(ref random, form),
                _ => Fallen(ref random, form)
            };
            if (level == 2 && Forms[form].Kind != Kind.Block) drums = Merge(drums);
            bool seal = !contact && form < FirstBlock;
            bool joined = false;
            for (int i = 0; i < drums.Count; i++)
            {
                bool continues = seal && i + 1 < drums.Count && !drums[i + 1].open && drums[i + 1].low == drums[i].high;
                Carve(cut, drums[i], level, form, joined, continues);
                joined = continues;
            }
            Shade(cut, drums);
            // A dark triangle can still be the only thing hiding the sky.
            // The dark under a ledge is seen from the water.
            if (!seal && Forms[form].Kind != Kind.Ledge) Hollow(cut);
            return cut;
        }

        // The cell of one crack pattern around a site, less half the open joint.
        static float2[] Cell(List<float2> sites, int own, float gap, float edge)
        {
            var rim = new List<float2> { float2(-edge, -edge), float2(edge, -edge), float2(edge, edge), float2(-edge, edge) };
            var next = new List<float2>();
            for (int k = 0; k < sites.Count; k++)
            {
                if (k == own) continue;
                float2 way = sites[k] - sites[own];
                float far = length(way), limit = .5f * (far - gap);
                if (far > 3 * edge) continue;
                way /= far;
                next.Clear();
                for (int i = 0; i < rim.Count; i++)
                {
                    float2 a = rim[i], b = rim[(i + 1) % rim.Count];
                    float da = dot(a, way) - limit, db = dot(b, way) - limit;
                    if (da <= 0) next.Add(a);
                    if (da < 0 != db < 0) next.Add(lerp(a, b, da / (da - db)));
                }
                (rim, next) = (next, rim);
                if (rim.Count < 3) return null;
            }
            // Corners closer than a hand would only fray the edge.
            for (int i = rim.Count - 1; i >= 0 && rim.Count > 3; i--)
                if (distance(rim[i], rim[(i + 1) % rim.Count]) < .16f * edge) rim.RemoveAt(i);
            var outline = new float2[rim.Count];
            for (int i = 0; i < outline.Length; i++) outline[i] = rim[i] + sites[own];
            return outline;
        }

        static List<float2> Lattice(ref Unity.Mathematics.Random random, float2 half, float pitch, float stray)
        {
            var sites = new List<float2>();
            int row = 0;
            for (float z = -half.y - pitch; z <= half.y + pitch; z += .866f * pitch, row++)
            for (float x = -half.x - pitch + .5f * pitch * (row & 1); x <= half.x + pitch; x += pitch)
                sites.Add(float2(x, z) + stray * pitch * random.NextFloat2(-1, 1));
            return sites;
        }

        // What is left of a flow on a crest: blunt pillars around two or three high ones.
        static List<Drum> Tor(ref Unity.Mathematics.Random random, int form)
        {
            float high = Forms[form].High, reach = Forms[form].Reach;
            float pitch = lerp(1.9f, 3.1f, saturate((high - 3) / 9));
            var sites = Lattice(ref random, reach, pitch, .34f);
            var peaks = new float3[3];
            float turn = random.NextFloat(2 * PI);
            for (int i = 0; i < 3; i++)
            {
                sincos(turn + i * 2.1f + random.NextFloat(-.6f, .6f), out float s, out float c);
                peaks[i] = float3((i == 0 ? .15f : .55f) * reach * float2(c, s), i == 0 ? 1 : random.NextFloat(.35f, .85f)).xzy;
            }
            // One set of cracks ran straighter than the other, so the pillars are
            // longer one way, and all of them lean as the flow did.
            var beds = Beds(ref random, high, 2.6f, 6);
            float2 lean = random.NextFloat2(-.30f, .30f);
            var drums = new List<Drum>();
            for (int k = 0; k < sites.Count; k++) sites[k] *= float2(1.18f, .80f);
            for (int k = 0; k < sites.Count; k++)
            {
                float2 p = sites[k];
                float top = 0;
                foreach (var peak in peaks)
                    top = max(top, peak.y * (1 - pow(saturate(distance(p, peak.xz) / (reach * (.55f + .5f * peak.y))), 2.2f)));
                top *= high * random.NextFloat(.70f, 1);
                if (length(p) > reach || top < .10f * high) continue;
                if (Cell(sites, k, .022f * pitch, 1.4f * pitch) is { } rim) Stack(drums, ref random, rim, p, top, beds, .07f * pitch, .03f * pitch, lean, .20f, .12f);
            }
            return drums;
        }

        static float WallDepth(float high) => 1.25f * high + 1;

        // The lattice extends a row past the wall to close the last cells. Bend
        // the last slabs into the soil, keeping their feet fixed. Ease the outer
        // corners inside the clearance circle even after wear and swell. A hard
        // clamp would flatten whole triangles against the edge.
        static float3 FitWall(float3 p, Form form)
        {
            float depth = WallDepth(form.High);
            float fold = smoothstep(.35f * depth, depth - 1, -p.z);
            p.y = lerp(p.y, -4.5f, .8f * fold);
            float radius = length(p.xz), start = form.Reach - 2;
            if (radius > start)
            {
                float excess = radius - start;
                p.xz *= (start + 2 * excess / (2 + excess)) / radius;
            }
            return p;
        }

        // A rim: slender columns below and a hard blunt cap above. Behind it the back of
        // the flow runs down into the hill in broken steps, so one can walk up there.
        static List<Drum> Wall(ref Unity.Mathematics.Random random, int form)
        {
            float high = Forms[form].High, half = .5f * WallLength + .6f, cap = high * random.NextFloat(.56f, .70f), bay = random.NextFloat(2 * PI);
            var drums = new List<Drum>();
            float Front(float x) => 1.6f + 1.15f * sin(.52f * x + bay) + .5f * sin(1.3f * x + 2 * bay);
            // The skyline of the rim falls and rises along it.
            float Crest(float x) => high * (.78f + .22f * sin(.43f * x + 3 * bay));

            // Neighbouring blocks share the dip of the flow. At three metres
            // between centres even a modest change in dip can leave a waist-high
            // step, so the breaks are small. Keep the upper slope walkable.
            const float dip = .35f;
            float Back(float z) => .78f * high + dip * z;
            void Slab(float2[] rim, float2 p, float offset)
            {
                drums.Add(new Drum { rim = rim, middle = p, low = -4.5f,
                    high = Back(p.y) + offset, lean = float2(0, dip), wear = .09f, seam = .03f });
            }

            var sites = Lattice(ref random, float2(half, 2.4f), 1.3f, .22f);
            var beds = Beds(ref random, cap, 2.4f, 5);
            for (int k = 0; k < sites.Count; k++)
            {
                float2 p = sites[k];
                float back = Front(p.x) - p.y;
                if (abs(p.x) > half || back < 0 || back > 3.2f) continue;
                // Those at the face have lost their upper drums, one here and two there.
                float top = cap;
                if (random.NextFloat() < .5f * saturate(1.2f - back)) top *= random.NextFloat(.12f, .9f);
                if (Cell(sites, k, .022f, 1.5f) is not { } rim) continue;
                if (top > Back(p.y)) Slab(rim, p, 0);
                else Stack(drums, ref random, rim, p, top, beds, .07f, .02f, default, .10f, .03f);
            }

            float deep = WallDepth(high);
            const float pitch = 3;
            sites = Lattice(ref random, float2(half, deep), pitch, .33f);
            beds = Beds(ref random, high, 2.6f, 4.5f);
            for (int k = 0; k < sites.Count; k++)
            {
                float2 p = sites[k];
                float back = Front(p.x) - p.y;
                if (abs(p.x) > half || p.y < -deep - .5f * pitch || (p.y > 0 && back < 1)) continue;
                if (Cell(sites, k, .05f, 3.4f) is not { } rim) continue;
                if (p.y <= 0)
                {
                    Slab(rim, p, random.NextFloat(-.07f, .07f));
                    continue;
                }
                float top = Crest(p.x) * random.NextFloat(.9f, 1);
                int first = drums.Count;
                Stack(drums, ref random, rim, p, top, beds, .22f, .05f, default, .16f, .06f);
                // It rests on the columns and shows its underside where it hangs over.
                for (int i = drums.Count - 1; i >= first; i--)
                {
                    var drum = drums[i];
                    if (drum.high <= cap + .3f) { drums.RemoveAt(i); continue; }
                    if (drum.low < cap) (drum.low, drum.open) = (cap - .05f, true);
                    drums[i] = drum;
                }
            }
            // Even a single wall can make up the entire run. Step its ends down
            // below the root, because the soil falls away on the lower side.
            // Do this after jointing so the centre keeps its original breaks.
            for (int i = drums.Count - 1; i >= 0; i--)
            {
                var drum = drums[i];
                float x = abs(drum.middle.x);
                // A cap goes with the columns that carry its outer side.
                if (drum.open && x > .33f * half) { drums.RemoveAt(i); continue; }
                float end = pow(saturate(unlerp(.35f * half, half, x)), 1.25f);
                if (drum.open || end <= 0) continue;
                float stray = .25f * sin(5 * drum.middle.x + 3 * drum.middle.y + bay) * saturate(4 * end);
                float top = lerp(drum.middle.y > 0 ? cap : Back(drum.middle.y), -1.5f, end) + stray;
                if (drum.high <= top) continue;
                if (top < drum.low + .3f) drums.RemoveAt(i);
                else
                {
                    drum.high = top;
                    drums[i] = drum;
                }
            }
            return drums;
        }

        // The bank of a stream. Its root lies on the water and its front looks over it.
        // The stream has eaten the jointed foot of a flow and left the sound cap
        // hanging. The foot goes on below the bed, so nothing opens under it.
        static List<Drum> Ledge(ref Unity.Mathematics.Random random, int form)
        {
            const float half = 3.6f, round = 4.2f, under = .5f, dip = .14f, foot = -3.5f;
            float high = Forms[form].High, bay = random.NextFloat(2 * PI);
            float Front(float x) => 1.1f + .45f * sin(.9f * x + bay) + .2f * sin(2.1f * x + 2 * bay);
            var drums = new List<Drum>();
            // The cap dips back into the turf, and its ends step down to the water.
            // A row further back would lie level with the soil and show only thin corners.
            var sites = Lattice(ref random, float2(half, round), 2.3f, .3f);
            for (int k = 0; k < sites.Count; k++)
            {
                float2 p = sites[k];
                float drop = .4f * smoothstep(.45f * half, half, abs(p.x)) + random.NextFloat(-.05f, .05f) - dip * (p.y - 1);
                if (length(p) > round || p.y < -1.2f || p.y > Front(p.x) || Cell(sites, k, .05f, 2.6f) is not { } rim) continue;
                drums.Add(new Drum { rim = rim, middle = p, low = under - drop, high = high - drop,
                    lean = float2(random.NextFloat(-.04f, .04f), dip), wear = .14f, seam = .06f, taper = .04f, open = true });
            }
            int caps = drums.Count;
            sites = Lattice(ref random, float2(half + 1, 3), 1.1f, .25f);
            for (int k = 0; k < sites.Count; k++)
            {
                float2 p = sites[k];
                float roof = foot;
                bool back = false; // An arm's length behind the edge of the cap
                for (int i = 0; i < caps; i++)
                {
                    float y = drums[i].low + .01f;
                    if (drums[i].Holds(float3(p.x, y, p.y))) roof = drums[i].low + .12f;
                    back |= drums[i].Holds(float3(p.x, y, p.y + .9f));
                }
                // Further back the turf covers it.
                if (roof == foot || !back || p.y < -2.5f || Cell(sites, k, .03f, 1.3f) is not { } rim) continue;
                drums.Add(new Drum { rim = rim, middle = p, low = foot, high = roof, wear = .05f, seam = .03f });
            }
            // Lower beds that the water has laid bare but not yet broken.
            sites = Lattice(ref random, float2(half, 3), 1.9f, .3f);
            for (int k = 0; k < sites.Count; k++)
            {
                float2 p = sites[k];
                float ahead = p.y - Front(p.x), top = random.NextFloat(.04f, .28f);
                if (random.NextFloat() > .45f || ahead < 0 || ahead > 1.5f || length(p) > round || Cell(sites, k, .06f, 2.2f) is not { } rim) continue;
                drums.Add(new Drum { rim = rim, middle = p, low = foot, high = top,
                    lean = random.NextFloat2(-.05f, .05f), wear = .12f, seam = .05f, taper = .05f });
            }
            return drums;
        }

        // Pieces of the same columns and blocks, as they came down.
        static List<Drum> Fallen(ref Unity.Mathematics.Random random, int form)
        {
            float high = Forms[form].High, pitch = form % 2 == 0 ? 2.6f : 2.2f;
            var sites = Lattice(ref random, 3, pitch, .3f);
            int own = 0;
            for (int k = 1; k < sites.Count; k++) if (lengthsq(sites[k]) < lengthsq(sites[own])) own = k;
            var rim = Cell(sites, own, .1f, 2.4f);
            for (int i = 0; i < rim.Length; i++) rim[i] -= sites[own];
            return new List<Drum> { new() { rim = rim, low = -high, high = high, open = true, wear = .15f, seam = .13f, taper = .12f, lean = random.NextFloat2(-.28f, .28f) } };
        }

        static List<float> Beds(ref Unity.Mathematics.Random random, float high, float least, float most)
        {
            var beds = new List<float>();
            for (float y = random.NextFloat(.3f, 1) * least; y < high; y += random.NextFloat(least, most)) beds.Add(y);
            return beds;
        }

        // Cross joints cut a column into drums. Each has settled a little by itself.
        static void Stack(List<Drum> drums, ref Unity.Mathematics.Random random, float2[] rim, float2 middle, float top, List<float> beds, float wear, float seam, float2 lean, float tilt, float taper)
        {
            float low = -4.5f;
            for (int i = 0; i <= beds.Count; i++)
            {
                float high = i < beds.Count ? beds[i] + random.NextFloat(-.12f, .12f) : top;
                bool last = high > top - .55f;
                if (last) high = top;
                float2 shift = low < 0 ? 0 : seam * random.NextFloat2(-1, 1);
                float size = low < 0 ? 1 : random.NextFloat(.95f, 1) * (1 - taper * saturate(low / 9));
                var own = new float2[rim.Length];
                for (int k = 0; k < own.Length; k++) own[k] = middle + shift + size * (rim[k] - middle);
                drums.Add(new Drum { rim = own, middle = middle + shift, low = low, high = high,
                    wear = last ? wear : seam, seam = seam, taper = last ? taper : 0, lean = last ? lean + tilt * random.NextFloat2(-1, 1) : default });
                if (last) return;
                low = high;
            }
        }

        // From far off a stack is one pillar.
        static List<Drum> Merge(List<Drum> drums)
        {
            var whole = new List<Drum>();
            foreach (var drum in drums)
            {
                if (whole.Count == 0 || drum.open || drum.low != whole[^1].high) { whole.Add(drum); continue; }
                var pillar = whole[^1];
                (pillar.high, pillar.lean, pillar.wear, pillar.taper) = (drum.high, drum.lean, drum.wear, drum.taper);
                whole[^1] = pillar;
            }
            return whole;
        }

        // The slow swell of old rock. It runs through a whole outcrop, so blocks that
        // touch stay in touch.
        static float3 Swell(float3 p, int form, bool fine)
        {
            float3 q = p * .23f + 17 * form, near = p * .75f + 31;
            float3 d = .34f * float3(noise.snoise(q), .4f * noise.snoise(q + 31), noise.snoise(q + 67));
            d += .11f * float3(noise.snoise(near), .7f * noise.snoise(near + 43), noise.snoise(near + 87));
            if (fine) d += .05f * float3(noise.snoise(p * 2.3f + 5), noise.snoise(p * 2.3f + 43), noise.snoise(p * 2.3f + 87));
            return d;
        }

        static void Carve(Cut cut, in Drum drum, int level, int form, bool joined, bool continues)
        {
            // Full shapes have their upright edges worn off as well.
            var rim = new List<float2>();
            for (int i = 0; i < drum.rim.Length; i++)
            {
                float2 a = drum.rim[i];
                if (level > 0) { rim.Add(a); continue; }
                float2 back = drum.rim[(i + drum.rim.Length - 1) % drum.rim.Length] - a, on = drum.rim[(i + 1) % drum.rim.Length] - a;
                rim.Add(a + back * min(.3f, 1.3f * drum.wear / length(back)));
                rim.Add(a + on * min(.3f, 1.3f * drum.wear / length(on)));
            }
            int n = rim.Count;
            float2 middle = 0;
            foreach (var p in rim) middle += p / n;
            float narrow = 1e3f;
            for (int i = 0; i < n; i++) narrow = min(narrow, distance(middle, .5f * (rim[i] + rim[(i + 1) % n])));
            float wear = min(drum.wear, .3f * (drum.high - drum.low)), seam = min(drum.seam, .3f * (drum.high - drum.low));
            float inset = 1 - .9f * wear / max(.2f, narrow), nip = 1 - .9f * seam / max(.2f, narrow), tip = 1 - drum.taper;

            // Ease the first groove where the soil can meet the joint.
            if (continues && drum.low < 0) inset = lerp(inset, 1, .75f);

            // Height, whether it hangs from the leaning top, size, and wear.
            var rings = new List<float4>();
            if (level < 2) rings.Add(float4(drum.low, 0, nip, 1));
            rings.Add(float4(level < 2 ? drum.low + seam : drum.low, 0, 1, .25f));
            if (level == 0)
            {
                float from = max(drum.low + seam, -1), tall = drum.high - wear - from;
                int steps = (int)(tall / 1.15f);
                for (int i = 1; i <= steps; i++) rings.Add(float4(from + tall * i / (steps + 1), (float)i / (steps + 1), lerp(1, tip, (float)i / (steps + 1)), 0));
            }
            if (level < 2) rings.Add(float4(drum.high - wear, 1, tip, .25f));
            rings.Add(float4(drum.high, 1, tip * (level < 2 ? inset : .97f), 1));

            int first = cut.points.Count;
            foreach (var ring in rings)
                foreach (var p in rim)
                {
                    float2 at = middle + ring.z * (p - middle);
                    Add(float3(at.x, ring.x + ring.y * dot(drum.lean, at - drum.middle), at.y), ring.w, normalizesafe(p - middle));
                }
            // Stack preserves corner order. Reuse the lower lip after swelling,
            // with separate normals so the worn groove still catches light.
            if (joined)
                for (int i = first; i < first + n; i++)
                {
                    cut.points[i] = cut.points[i - n];
                    cut.straight[i] = cut.straight[i - n];
                }
            // Continue the full width of the foot down a steep hillside. Do
            // this after FitWall so the fold cannot pull the far edge back up.
            if (form < FirstBlock && drum.low < 0)
                for (int i = first; i < first + n; i++)
                {
                    var foot = cut.points[level < 2 ? i + n : i];
                    foot.y = -Forms[form].Reach - 4.5f;
                    cut.points[i] = foot;
                }
            for (int r = 1; r < rings.Count; r++)
            for (int i = 0; i < n; i++)
            {
                int a = first + (r - 1) * n + i, b = first + (r - 1) * n + (i + 1) % n, c = a + n, d = b + n;
                cut.faces.AddRange(new[] { a, c, d, a, d, b });
            }
            if (!continues)
            {
                int upper = cut.points.Count;
                Add(float3(middle.x, drum.Top(middle) + .3f * wear, middle.y), .3f, 0);
                for (int i = 0; i < n; i++) cut.faces.AddRange(new[] { upper, upper - n + (i + 1) % n, upper - n + i });
            }
            if (drum.open)
            {
                int under = cut.points.Count;
                Add(float3(middle.x, drum.low, middle.y), .3f, 0);
                for (int i = 0; i < n; i++) cut.faces.AddRange(new[] { under, first + i, first + (i + 1) % n });
            }
            Smooth(cut, first);

            void Add(float3 p, float worn, float2 way)
            {
                cut.straight.Add(p);
                float3 point = p + Swell(p, form, level == 0);
                cut.points.Add(Forms[form].Kind == Kind.Wall ? FitWall(point, Forms[form]) : point);
                cut.tint.Add(new Color32(255, (byte)(255 * worn), Packed(way.x), Packed(way.y)));
            }
        }

        static byte Packed(float way) => (byte)(127.5f + 127 * clamp(way, -1, 1));

        // Large faces win, so they stay flat and only the worn edge between them turns.
        static void Smooth(Cut cut, int first)
        {
            var sum = new Vector3[cut.points.Count - first];
            int from = cut.faces.Count;
            while (from > 0 && cut.faces[from - 3] >= first) from -= 3;
            for (int i = from; i < cut.faces.Count; i += 3)
            {
                int a = cut.faces[i], b = cut.faces[i + 1], c = cut.faces[i + 2];
                var n = Vector3.Cross(cut.points[b] - cut.points[a], cut.points[c] - cut.points[a]);
                n *= n.magnitude;
                sum[a - first] += n; sum[b - first] += n; sum[c - first] += n;
            }
            foreach (var n in sum) cut.normals.Add(n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up);
        }

        // How much sky a corner sees past the other blocks: dark in the open joints
        // and under the cap.
        static void Shade(Cut cut, List<Drum> drums)
        {
            Span<float3> ways = stackalloc float3[] { default, float3(0, .7f, 0), float3(.6f, .25f, 0), float3(-.6f, .25f, 0), float3(0, .25f, .6f), float3(0, .25f, -.6f) };
            for (int i = 0; i < cut.points.Count; i++)
            {
                float3 p = cut.straight[i], n = cut.normals[i];
                float hidden = 0;
                foreach (var way in ways)
                {
                    float3 to = normalize(n + way);
                    for (int step = 0; step < 3; step++)
                    {
                        float far = step == 0 ? .16f : step == 1 ? .5f : 1.3f;
                        bool met = false;
                        foreach (var drum in drums)
                        {
                            if (!drum.Holds(p + to * far)) continue;
                            met = true;
                            break;
                        }
                        if (!met) continue;
                        hidden += step == 0 ? 1 : step == 1 ? .75f : .4f;
                        break;
                    }
                }
                var tint = cut.tint[i];
                tint.r = (byte)(255 * (1 - .82f * hidden / ways.Length));
                cut.tint[i] = tint;
            }
        }

        // Nobody looks at the faces that two blocks turn to each other.
        static void Hollow(Cut cut)
        {
            int kept = 0;
            for (int i = 0; i < cut.faces.Count; i += 3)
            {
                bool seen = false;
                for (int k = 0; k < 3; k++) seen |= cut.tint[cut.faces[i + k]].r > 66;
                if (!seen) continue;
                for (int k = 0; k < 3; k++) cut.faces[kept++] = cut.faces[i + k];
            }
            cut.faces.RemoveRange(kept, cut.faces.Count - kept);
        }

        // What a stream or the surf has rolled for years: the space between a few old
        // joints, worn until no edge is left.
        static void Pebble(Cut cut, int form, int level)
        {
            var random = new Unity.Mathematics.Random(6151u * (uint)form + 29);
            var planes = new float4[9];
            for (int i = 0; i < planes.Length; i++) planes[i] = float4(random.NextFloat3Direction(), random.NextFloat(.78f, 1.02f));
            var half = float3(1, Forms[form].High, random.NextFloat(.68f, .9f));
            var (points, faces) = DuneRocks.Sphere(level == 0 ? 3 : level == 1 ? 2 : 1);
            foreach (var way in points)
            {
                float3 d = way;
                float sum = 0;
                foreach (var plane in planes) sum += pow(max(0, dot(plane.xyz, d)) / plane.w, 7);
                float r = pow(sum + .35f, -1f / 7) * (1 + .05f * noise.snoise(d * 1.7f + 9 * form));
                cut.points.Add(half * d * r);
                cut.tint.Add(new Color32(255, 60, Packed(d.x), Packed(d.z)));
            }
            cut.faces.AddRange(faces);
            Smooth(cut, 0);
        }

        public void Dispose()
        {
            cutting.Wait();
            baking?.Wait();
            foreach (var mesh in meshes) if (mesh) UnityEngine.Object.Destroy(mesh);
        }
    }
}
