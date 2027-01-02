using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

public static partial class ShoreBuilder
{
    internal sealed partial class Geometry
    {
        // Grade, ore and the direction across its bands, for rock that is not
        // the country rock. The basalt shader reads them from TEXCOORD0.
        readonly List<Vector4> tags = new();

        // A streamed mesh always has the same channels. The resident drawer keeps
        // the layout of a pooled mesh and draws noise if it changes. Unity hands a
        // missing TEXCOORD1 the channel before it, which would read as living turf.
        struct Corner
        {
            public Vector3 point, normal;
            public Color32 weather;
            public Vector4 tag;
            public Color32 bare;
        }

        static readonly VertexAttributeDescriptor[] layout =
        {
            new(VertexAttribute.Position), new(VertexAttribute.Normal),
            new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4)
        };
        Corner[] corners = System.Array.Empty<Corner>();
        int[] order = System.Array.Empty<int>();
        Bounds bounds;
        bool folded;

        // Everything that the card needs, worked out on whatever thread cut the
        // rock, with the same normals that the mesh would find for itself.
        public bool Pack()
        {
            int n = vertices.Count;
            if (n == 0) return true;
            bool surface = false;
            if (corners.Length < n) corners = new Corner[NextPowerOfTwo(n)];
            if (order.Length < indices.Count) order = new int[NextPowerOfTwo(indices.Count)];
            indices.CopyTo(order);
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            for (int i = 0; i < n; i++)
            {
                corners[i] = new Corner { point = vertices[i], weather = weather[i], tag = tags[i] };
                low = Vector3.Min(low, vertices[i]);
                high = Vector3.Max(high, vertices[i]);
                if (tags[i].x < -1) high.y = Max(high.y, vertices[i].y - tags[i].z);
            }
            for (int i = 0; i < indices.Count; i += 3)
            {
                ref var a = ref corners[order[i]];
                ref var b = ref corners[order[i + 1]];
                ref var c = ref corners[order[i + 2]];
                var across = Vector3.Cross(b.point - a.point, c.point - a.point);
                float areaSquared = across.sqrMagnitude;
                if (!float.IsFinite(areaSquared)) return false;
                surface |= areaSquared > 0;
                a.normal += across;
                b.normal += across;
                c.normal += across;
            }
            // Keep triangle numbers for ore hits while any rock stands. When
            // the last piece folds, PhysX would discard every face in the cook.
            if (!surface)
            {
                if (!folded) return false;
                Clear();
                return true;
            }
            for (int i = 0; i < n; i++) corners[i].normal = corners[i].normal.normalized;
            bounds.SetMinMax(low, high);
            return true;
        }

        // Hand the packed rock to a mesh. Two copies, and nothing to work out.
        public void Upload(Mesh mesh)
        {
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            int n = vertices.Count;
            mesh.SetVertexBufferParams(n, layout);
            mesh.SetVertexBufferData(corners, 0, 0, n, 0, quiet);
            mesh.SetIndexBufferParams(indices.Count, IndexFormat.UInt32);
            mesh.SetIndexBufferData(order, 0, 0, indices.Count, quiet);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Count) { vertexCount = n, bounds = bounds }, quiet);
            mesh.bounds = bounds;
        }

        // The last part of a tile can select a different set of copper faces
        // without uploading the stationary rock again.
        internal void CopyOrder(int first, int[] target) => indices.CopyTo(first, target, 0, target.Length);

        public int Corners => indices.Count;
        public void Trim(int points, int corners)
        {
            vertices.RemoveRange(points, vertices.Count - points);
            weather.RemoveRange(points, weather.Count - points);
            tags.RemoveRange(points, tags.Count - points);
            indices.RemoveRange(corners, indices.Count - corners);
        }

        // Append whole faces from a settled block. No triangle crosses a
        // block boundary, so its indices need only a constant offset.
        internal void CopyFaces(Geometry source, int start, int end, int first, int limit)
        {
            int offset = vertices.Count - start;
            for (int i = start; i < end; i++)
            {
                vertices.Add(source.vertices[i]);
                weather.Add(source.weather[i]);
                tags.Add(source.tags[i]);
            }
            for (int i = first; i < limit; i++) indices.Add(source.indices[i] + offset);
        }

        // Plain basalt has no grade or band direction. Keep the material
        // number zero for aim and collision. See RockLift in ContactSurface.
        internal void Falling(int from, int to, float since, float lift, float speed)
        {
            for (int i = from; i < to; i++) tags[i] = new Vector4(-2 - since, 0, -lift, -speed);
        }

        // Carry a piece along with the ground, or fold it up below.
        public void Move(int from, int to, float shift, bool gone)
        {
            folded |= gone && from < to;
            for (int i = from; i < to; i++)
                vertices[i] = gone ? vertices[from] + Vector3.down * (i == from ? 3 : 0) : vertices[i] + Vector3.up * shift;
        }

        // Both hemispheres of a unit vector folded into one square.
        internal static Vector2 Fold(Vector3 n)
        {
            float sum = Abs(n.x) + Abs(n.y) + Abs(n.z);
            var p = new Vector2(n.x, n.z) / sum;
            return n.y >= 0 ? p : new Vector2((1 - Abs(p.y)) * Sign(p.x), (1 - Abs(p.x)) * Sign(p.y));
        }

        List<List<Vector3>> faces = new(), carved = new();
        readonly Stack<List<Vector3>> spare = new();
        readonly List<Vector3> rim = new();
        readonly List<float> turns = new();

        List<Vector3> Face() => spare.Count > 0 ? spare.Pop() : new List<Vector3>(8);

        // Corners that the last block has beyond its plain cut. They do not count
        // against the budget of a tile, or finer stones would mean fewer.
        public int Extra { get; private set; }

        // Rock breaks along planes. Start from a leaning block between its joints
        // and strike flat faces off it. No two blocks of a planet are the same.
        // A rooted one is a part of the bed below, so its foot reaches under the
        // lowest ground beneath it. False means that the ground falls too far.
        public bool Shard(ref uint state, Vector3 centre, Vector3 a, Vector3 b, Vector3 c, int cuts, float wear,
            float shade, float grade, int ore, Vector3 across, Geometry skin, float swell = .085f, bool rooted = false, bool thumbed = false, bool loose = false, bool plain = false, bool slab = false)
        {
            bool rubble = loose && ore == (int)Heliopause.Matter.Copper;
            bool chipped = loose && !plain && ore is (int)Heliopause.Matter.Copper or (int)Heliopause.Matter.Quartz;
            Extra = 0;
            float Lean(ref uint s, float most) => most * (2 * Heliopause.Strata.Draw(ref s) - 1);
            float x1 = Lean(ref state, .42f), z1 = Lean(ref state, .42f), taper = .05f + .38f * Heliopause.Strata.Draw(ref state), skew = Lean(ref state, .3f);
            // A flat slab leans as steeply as a tall one, not farther out.
            x1 *= Min(1, b.magnitude / a.magnitude);
            z1 *= Min(1, b.magnitude / c.magnitude);
            float foot = 0;
            Vector3 Corner(Vector3 p)
            {
                float narrow = 1 - taper * .5f * (p.y + 1);
                return new Vector3(p.x * narrow + x1 * p.y + skew * p.z, p.y * (1 + .3f * skew * p.x) - (p.y < 0 ? foot : 0), p.z * narrow + z1 * p.y);
            }
            if (rooted)
            {
                // A deeper foot also lies farther along the lean. Look again.
                float hang = 1;
                for (int pass = 0; pass < 7 && hang > .03f; pass++)
                {
                    hang = 0;
                    // Close enough for every fold of the ground under a long slab.
                    for (int i = 0; i < 25; i++)
                    {
                        var p = Corner(new Vector3(i % 5 * .5f - 1, -1, i / 5 * .5f - 1));
                        p = centre + a * p.x + b * p.y + c * p.z;
                        hang = Max(hang, p.y - ground(p.x, p.z) + .08f);
                    }
                    foot += hang / b.y;
                }
                if (hang > .03f || foot * b.y > 4) return false;
            }
            for (int axis = 0; axis < 3; axis++)
            for (int side = -1; side <= 1; side += 2)
            {
                var face = Face();
                for (int k = 0; k < 4; k++)
                {
                    var p = Vector3.zero;
                    p[axis] = side;
                    p[(axis + 1) % 3] = k is 0 or 3 ? -1 : 1;
                    p[(axis + 2) % 3] = k < 2 ? -1 : 1;
                    face.Add(Corner(p));
                }
                faces.Add(face);
            }
            for (int i = 0; i < cuts; i++)
            {
                float z = 2 * Heliopause.Strata.Draw(ref state) - 1, turn = 2 * PI * Heliopause.Strata.Draw(ref state);
                // Nothing is struck off the foot of a rooted block.
                if (rooted) z = Abs(z);
                float flat = Sqrt(1 - z * z);
                var n = new Vector3(flat * Cos(turn), z, flat * Sin(turn));
                float support = Abs(n.x) + Abs(n.y) + Abs(n.z);
                Cut(n, support * (1 - wear * (.55f + .45f * Heliopause.Strata.Draw(ref state))));
            }

            if (slab)
            {
                // Plane off one long edge and break the two ends obliquely.
                Cut(new Vector3(0, 1, .64f), .52f);
                Cut(new Vector3(1, .25f, .48f), .97f);
                Cut(new Vector3(-1, .18f, -.56f), 1.02f);
            }

            if (chipped)
            {
                // Five cuts leave most of the joint block. Strike a ring of leaning
                // flakes off it, so that no side and no long edge of it survives.
                foreach (var face in faces) Extra -= face.Count;
                float round = 2 * PI * Heliopause.Strata.Draw(ref state);
                for (int i = 0; i < 7; i++)
                {
                    float turn = round + 2 * PI / 7 * (i + .7f * Heliopause.Strata.Draw(ref state)), y = .30f + .52f * Heliopause.Strata.Draw(ref state);
                    float flat = Sqrt(1 - y * y);
                    var n = new Vector3(flat * Cos(turn), y, flat * Sin(turn));
                    Cut(n, (Abs(n.x) + Abs(n.y) + Abs(n.z)) * (.48f + .20f * Heliopause.Strata.Draw(ref state)));
                }
                foreach (var face in faces) Extra += face.Count;
            }

            var fold = Fold(across.normalized);
            // The quarter tells the shader that this is a loose piece.
            var tag = new Vector4(grade, rubble || slab ? ore + .25f : ore, fold.x, fold.y);
            int start = vertices.Count, firstIndex = indices.Count;
            bool broken = skin != null && rooted && ore == (int)Heliopause.Matter.Copper;
            if (broken)
                foreach (var face in faces)
                {
                    var copy = Face();
                    copy.AddRange(face);
                    hull.Add(copy);
                }
            bool quartz = rooted && ore == (int)Heliopause.Matter.Quartz;
            var growth = quartz ? b + a * x1 + c * z1 : Vector3.zero;
            Vector3 stripe = Vector3.zero;
            int front = 0, end = 0, worn = 0, wornEnd = 0;
            Vector3 sum = Vector3.zero;
            foreach (var face in faces)
            {
                int first = vertices.Count;
                foreach (var p in face)
                {
                    // Dust and shadow gather at the foot of a block.
                    // Wear down projecting corners of loose stones without extra
                    // cuts, which would spend the tile budget on fewer stones.
                    var q = loose && !chipped ? p / Max(1, .85f * p.magnitude) : p;
                    Add(centre + a * q.x + b * q.y + c * q.z, shade * (.80f + .20f * p.y), 0);
                    sum += vertices[^1];
                    tags[^1] = tag;
                }
                // Cuts leave corners that lie in one line, so three of them do not say
                // which way a face looks. All of them together do.
                Vector3 root = vertices[first], normal = Vector3.zero, middle = Vector3.zero;
                for (int k = first; k < vertices.Count; k++)
                {
                    middle += vertices[k] - centre;
                    if (k > first + 1) normal += Vector3.Cross(vertices[k - 1] - root, vertices[k] - root);
                }
                bool turned = Vector3.Dot(normal, middle) < 0;
                for (int k = first + 2; k < vertices.Count; k++)
                {
                    indices.Add(first);
                    indices.Add(turned ? k : k - 1);
                    indices.Add(turned ? k - 1 : k);
                }
                int skinStart = quartz && skin != null ? skin.Count : 0;
                if (skin != null && rooted && ore == (int)Heliopause.Matter.Iron)
                    skin.IronFace(vertices, first, centre, across.normalized, turned, tag);
                else if (!broken) skin?.Weather(vertices, first, centre, swell * Min(1.2f, a.magnitude + b.magnitude + c.magnitude), turned, tag, thumbed,
                    thumbed ? .11f : Max(.34f, .19f * (a.magnitude + b.magnitude + c.magnitude)));
                if (quartz)
                {
                    // The fan normal includes area. Its cross with the growth
                    // direction picks the broadest side and runs across it.
                    var width = Vector3.Cross(normal, growth);
                    if (width.sqrMagnitude > stripe.sqrMagnitude)
                    {
                        stripe = width;
                        front = first;
                        end = vertices.Count;
                        worn = skinStart;
                        wornEnd = skin?.Count ?? 0;
                    }
                }
                face.Clear();
                spare.Push(face);
            }
            if (end > front)
            {
                stripe.Normalize();
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                for (int i = front; i < end; i++)
                {
                    float u = Vector3.Dot(vertices[i] - centre, stripe);
                    low = Min(low, u);
                    high = Max(high, u);
                }
                // Keep the stripe in the same place when the weathered mesh replaces the solid.
                void Stripe(Geometry mesh, int from, int to)
                {
                    for (int i = from; i < to; i++)
                    {
                        float u = InverseLerp(low, high, Vector3.Dot(mesh.vertices[i] - centre, stripe));
                        var color = mesh.weather[i];
                        // Alpha below .9 still means rock. Unmarked rock stays at .75.
                        color.a = (byte)RoundToInt(191 * u);
                        mesh.weather[i] = color;
                    }
                }
                Stripe(this, front, end);
                if (skin != null) Stripe(skin, worn, wornEnd);
            }
            faces.Clear();
            if (broken) Break(Heliopause.Strata.Hash(state, 57), centre, a, b, c, new Vector4(grade, ore + .4f, fold.x, fold.y), skin,
                swell * Min(1.2f, a.magnitude + b.magnitude + c.magnitude));

            // Taper and wear can twist a face so one triangle disagrees with
            // the whole fan. Wind the solid from inside the finished block.
            if (vertices.Count == start) return true;
            var inside = sum / (vertices.Count - start);
            for (int i = firstIndex; i < indices.Count; i += 3)
            {
                var root = vertices[indices[i]];
                int j = indices[i + 1], k = indices[i + 2];
                var normal = Vector3.Cross(vertices[j] - root, vertices[k] - root);
                if (Vector3.Dot(normal, root - inside) < 0)
                {
                    indices[i + 1] = k;
                    indices[i + 2] = j;
                }
            }
            return true;
        }

        readonly List<List<Vector3>> hull = new();
        readonly Vector3[] hearts = new Vector3[5];

        // Weathered copper ore falls apart along its joints. Part the finished
        // block into five pieces that meet in open grooves, each with its own
        // broken faces. Only the eye sees them, the solid stays as it was cut.
        // The shade tells the shader how near a joint lies, for the green crust.
        void Break(uint seed, Vector3 centre, Vector3 a, Vector3 b, Vector3 c, Vector4 tag, Geometry skin, float swell)
        {
            float Draw() => Heliopause.Strata.Draw(ref seed);
            float round = 2 * PI * Draw();
            for (int i = 0; i < 4; i++)
            {
                float turn = round + .5f * PI * (i + .6f * Draw()), away = .35f + .4f * Draw();
                hearts[i] = new Vector3(away * Cos(turn), -.1f + .7f * Draw(), away * Sin(turn));
            }
            hearts[4] = new Vector3(.3f * Draw() - .15f, .8f, .3f * Draw() - .15f);
            for (int i = 0; i < hearts.Length; i++)
            {
                var heart = hearts[i];
                // As large as weathering leaves other rock, and one piece
                // stands a little proud of the next.
                float proud = swell * (.9f + .6f * Draw());
                var grow = Vector3.one + proud * new Vector3(1 / a.magnitude, 1 / b.magnitude, 1 / c.magnitude);
                foreach (var side in hull)
                {
                    var face = Face();
                    foreach (var p in side) face.Add(Vector3.Scale(p, grow));
                    faces.Add(face);
                }
                for (int j = 0; j < hearts.Length; j++)
                    if (j != i) Cut((hearts[j] - heart).normalized, Joint(heart, hearts[j], Vector3.zero));
                for (int j = 0; j < hearts.Length; j++)
                {
                    float deep = .06f + .12f * Draw();
                    if (j == i) continue;
                    // A deep groove below the crown would leave it standing like a table.
                    if (i == 4 || j == 4) deep *= .4f;
                    var outward = heart + hearts[j];
                    outward.y = Max(.2f, outward.y);
                    Strike((outward.normalized + (hearts[j] - heart).normalized).normalized, deep);
                }
                for (int k = 0; k < 3; k++)
                {
                    float turn = 2 * PI * Draw(), y = .15f + .6f * Draw(), deep = .05f + .15f * Draw();
                    var n = new Vector3(Cos(turn), y, Sin(turn)) + .8f * heart;
                    Strike(n.normalized, deep);
                }
                foreach (var face in faces)
                {
                    Vector3 middle = Vector3.zero, normal = Vector3.zero;
                    foreach (var p in face) middle += p / face.Count;
                    for (int k = 0; k < face.Count; k++)
                        normal += Vector3.Cross(face[k] - middle, face[(k + 1) % face.Count] - middle);
                    // The heart lies inside its piece. Axes that turn the other
                    // way round mirror the block and with it every face.
                    bool turned = Vector3.Dot(normal, middle - heart) < 0 ^ Vector3.Dot(Vector3.Cross(a, b), c) < 0;
                    int first = skin.vertices.Count, count = face.Count;
                    void Point(Vector3 p)
                    {
                        float gap = 1;
                        for (int j = 0; j < hearts.Length; j++) if (j != i) gap = Min(gap, Joint(heart, hearts[j], p));
                        skin.Add(centre + a * p.x + b * p.y + c * p.z, Lerp(.66f, .98f, gap / .24f), 0);
                        skin.tags[^1] = tag;
                    }
                    foreach (var p in face) Point(p);
                    Point(middle);
                    for (int k = 0; k < count; k++)
                    {
                        int next = first + (k + 1) % count;
                        skin.indices.Add(first + count);
                        skin.indices.Add(turned ? next : first + k);
                        skin.indices.Add(turned ? first + k : next);
                    }
                    face.Clear();
                    spare.Push(face);
                }
                faces.Clear();
            }
            foreach (var side in hull) { side.Clear(); spare.Push(side); }
            hull.Clear();
        }

        // How far a point of one piece lies from the joint with another.
        static float Joint(Vector3 heart, Vector3 other, Vector3 p) =>
            Vector3.Dot((other - heart).normalized, .5f * (heart + other) - p);

        // Take a flake of this depth off the part that stands above the ground.
        // The foot is wider, and measured there the cut would stay buried.
        void Strike(Vector3 n, float deep)
        {
            float most = float.NegativeInfinity;
            foreach (var face in faces)
                for (int k = 0; k < face.Count; k++)
                {
                    Vector3 p = face[k], q = face[(k + 1) % face.Count];
                    if (p.y >= 0) most = Max(most, Vector3.Dot(p, n));
                    if (p.y >= 0 != q.y >= 0) most = Max(most, Vector3.Dot(Vector3.Lerp(p, q, p.y / (p.y - q.y)), n));
                }
            if (most > float.NegativeInfinity) Cut(n, most - deep);
        }

        // Slice only the visible skin. The solid, its seat in the ground and
        // the random stream that places the next block stay exactly as cut.
        readonly List<Vector3> slab = new();

        void IronFace(List<Vector3> block, int from, Vector3 heart, Vector3 axis, bool turned, Vector4 tag)
        {
            // Both sides of every edge meet the same bedding planes. Vary the
            // thickness of the flags and leave a short bevel at each joint.
            float Joint(int i) => .48f * i + .105f * Sin(i * 2.43f + heart.x + heart.z);
            float Depth(Vector3 p) => Vector3.Dot(p - heart, axis);
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int k = from; k < block.Count; k++)
            {
                float d = Depth(block[k]);
                low = Min(low, d);
                high = Max(high, d);
            }
            void Clip(List<Vector3> source, int start, List<Vector3> dest, float plane, bool above)
            {
                dest.Clear();
                for (int k = start; k < source.Count; k++)
                {
                    var p = source[k];
                    var q = source[k + 1 == source.Count ? start : k + 1];
                    float a = Depth(p) - plane, b = Depth(q) - plane;
                    if (above ? a >= 0 : a <= 0) dest.Add(p);
                    if (a * b < 0) dest.Add(Vector3.LerpUnclamped(p, q, a / (a - b)));
                }
            }
            for (int i = FloorToInt((low - .105f) / .48f); Joint(i) <= high; i++)
            {
                float left = Joint(i), right = Joint(i + 1);
                if (right <= low) continue;
                float rise = .065f + .075f * Sin(4.1f * i + heart.z);
                void Point(Vector3 p)
                {
                    float d = Depth(p);
                    float lip = Clamp01(Min(d - left, right - d) / .045f);
                    // Chip the ends along the bed, keeping each layer in its plane.
                    var outwards = p - heart - axis * d;
                    float chip = Sin(5 * p.x + 3 * p.y) * Sin(7 * p.z - 4 * p.y);
                    float offset = Lerp(-.052f, rise + .055f * chip, lip);
                    p += outwards * (offset / Max(.48f, outwards.magnitude));
                    // A shallow bed can run almost parallel to the crown.
                    // Break that skyline too, continuously across the joints.
                    p.y += .065f * chip + .045f * Sin(3.3f * p.x - 2.7f * p.z + heart.y);
                    Add(p, .53f + .34f * lip + .11f * chip, 0);
                    tags[^1] = tag;
                }
                void Strip(float lo, float hi)
                {
                    if (hi <= low || lo > high) return;
                    Clip(block, from, slab, lo, true);
                    Clip(slab, 0, rim, hi, false);
                    if (rim.Count < 3) return;
                    var middle = Vector3.zero;
                    foreach (var p in rim) middle += p / rim.Count;
                    int first = vertices.Count;
                    Point(middle);
                    for (int k = 0; k < rim.Count; k++)
                    {
                        var p = rim[k];
                        var q = rim[(k + 1) % rim.Count];
                        int steps = CeilToInt((p - q).magnitude / .38f);
                        for (int j = 0; j < steps; j++) Point(Vector3.Lerp(p, q, (float)j / steps));
                    }
                    for (int k = first + 1; k < vertices.Count; k++)
                    {
                        int next = k + 1 == vertices.Count ? first + 1 : k + 1;
                        indices.Add(first);
                        indices.Add(turned ? next : k);
                        indices.Add(turned ? k : next);
                    }
                }
                Strip(left, left + .045f);
                Strip(left + .045f, right - .045f);
                Strip(right - .045f, right);
            }
        }

        // Frost and rain have been at the faces that the eye sees. Swell each
        // one outward between its edges, so the plain block stays inside it and
        // boots still meet stone where they should. Points on an edge depend on
        // their place alone, so neighbouring faces close.
        void Weather(List<Vector3> block, int from, Vector3 heart, float swell, bool turned, Vector4 tag, bool thumbed, float span)
        {
            rim.Clear();
            var middle = Vector3.zero;
            for (int k = from; k < block.Count; k++)
            {
                Vector3 p = block[k], q = block[k + 1 < block.Count ? k + 1 : from];
                middle += p / (block.Count - from);
                int steps = CeilToInt((q - p).magnitude / span);
                for (int i = 0; i < steps; i++) rim.Add(Vector3.Lerp(p, q, (float)i / steps));
            }
            int first = vertices.Count, n = rim.Count;
            void Point(Vector3 p, float open)
            {
                // Crossed waves of no common length stand in for noise. A tile
                // has tens of thousands of these points.
                float broad = .5f + .25f * (Sin(p.x * 3.7f + 1.9f * Sin(p.y * 2.3f + p.z)) + Sin(p.z * 4.1f + 1.6f * Sin(p.x * 1.9f - p.y * 2.7f)));
                float fine = .5f + .5f * Sin(p.x * 13.1f + 3 * broad + p.y * 7.3f) * Sin(p.z * 11.7f - p.y * 9.1f);
                if (thumbed)
                {
                    // Air burned shallow hollows out of it. The stone keeps the ridges.
                    float bowl = Sin(p.x * 11 + 2 * Sin(p.y * 7)) * Sin(p.y * 12 + 2 * Sin(p.z * 6)) + Sin(p.z * 10 + 2 * Sin(p.x * 8));
                    p += (p - heart).normalized * (swell * (.05f + .30f * open + .9f * Abs(bowl)));
                    Add(p, .55f + .24f * Abs(bowl), 0);
                    tags[^1] = tag;
                    return;
                }
                p += (p - heart).normalized * (swell * (.05f + .30f * open + Lerp(.55f, 1.1f, open) * broad + .55f * fine));
                Add(p, .66f + .34f * fine, 0);
                tags[^1] = tag;
            }
            foreach (var p in rim) Point(p, 0);
            foreach (var p in rim) Point(Vector3.Lerp(p, middle, .42f), 1);
            Point(middle, 1);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n, a = first + i, b = first + j, c = b + n, d = a + n;
                if (turned) (a, b, c, d) = (b, a, d, c);
                Quad(a, b, c, d);
                indices.Add(d); indices.Add(c); indices.Add(first + 2 * n);
            }
        }

        void Cut(Vector3 n, float reach)
        {
            rim.Clear();
            foreach (var face in faces)
            {
                var kept = Face();
                for (int k = 0; k < face.Count; k++)
                {
                    Vector3 p = face[k], q = face[(k + 1) % face.Count];
                    float s = Vector3.Dot(p, n) - reach, t = Vector3.Dot(q, n) - reach;
                    if (s <= 0) kept.Add(p);
                    if (s <= 0 == t <= 0) continue;
                    // Interpolate from the kept end on both faces so a shared
                    // corner stays bit-identical through subsequent cuts.
                    var edge = s <= 0 ? Vector3.LerpUnclamped(p, q, s / (s - t))
                                      : Vector3.LerpUnclamped(q, p, t / (t - s));
                    kept.Add(edge);
                    bool known = false;
                    foreach (var r in rim) known |= (r - edge).sqrMagnitude < 1e-8f;
                    if (!known) rim.Add(edge);
                }
                face.Clear();
                spare.Push(face);
                if (kept.Count > 2) carved.Add(kept);
                else { kept.Clear(); spare.Push(kept); }
            }
            (faces, carved) = (carved, faces);
            carved.Clear();
            if (rim.Count < 3) return;
            var middle = Vector3.zero;
            foreach (var p in rim) middle += p / rim.Count;
            var u = Vector3.Cross(n, Abs(n.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var v = Vector3.Cross(n, u);
            // A cap has a handful of corners. Put them in order around it.
            turns.Clear();
            var cap = Face();
            foreach (var p in rim)
            {
                float turn = Atan2(Vector3.Dot(p - middle, v), Vector3.Dot(p - middle, u));
                int at = turns.Count;
                while (at > 0 && turns[at - 1] > turn) at--;
                turns.Insert(at, turn);
                cap.Insert(at, p);
            }
            faces.Add(cap);
        }
    }
}
