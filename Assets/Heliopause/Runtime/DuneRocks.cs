using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Sandstone boulders, ledges and gravel of the dune provinces, and the sand
    // the wind banks against them. Shapes are made once from fixed seeds. Each
    // contact tile keeps a list of pieces that the GPU places, and a plain mesh of
    // the larger ones for collision.
    sealed class DuneRocks : IDisposable
    {
        public enum Kind { Boulder, Block, Stone, Ledge, Drift }
        const int Kinds = 5, Shapes = 10, Ribs = 13, Courses = 15, Rings = 7, Spokes = 28;
        // Subdivisions of an icosahedron in each of the three sizes of loose rock.
        static readonly int[] Detail = { 3, 2, 1 };
        static readonly int Range = Shader.PropertyToID("_PieceRange"), Tile = Shader.PropertyToID("_PieceTile"),
            Pieces = Shader.PropertyToID("_Pieces");

        struct Corner
        {
            public Vector3 p;
            public float shade;
            public Vector3 n;
            public float spare;
        }

        struct Piece
        {
            public Vector3 p;
            public float yaw;
            public Vector3 size;
            public float shape, shift, sand, reach, lean;
        }

        // What stands on one tile.
        public sealed class Rubble : IDisposable
        {
            readonly List<Piece>[] lists = new List<Piece>[Kinds];
            readonly int[] first = new int[Kinds], count = new int[Kinds];
            readonly List<Vector3> hull = new();
            readonly List<int> faces = new();
            Vector2[] bare = Array.Empty<Vector2>(); // Stays zero
            readonly List<(int faces, Vector3 root)> solids = new(); // Where the faces of each begin
            GraphicsBuffer buffer;
            Piece[] all = Array.Empty<Piece>();

            readonly bool footprintsOnly;

            public Rubble(bool footprintsOnly = false)
            {
                this.footprintsOnly = footprintsOnly;
                for (int k = 0; k < Kinds; k++) lists[k] = new List<Piece>();
            }

            public int Colliding => faces.Count;

            public void Clear()
            {
                for (int k = 0; k < Kinds; k++)
                {
                    lists[k].Clear();
                    count[k] = 0;
                }
                hull.Clear();
                faces.Clear();
                solids.Clear();
            }

            // Root, half extents, turn and tilt. Solid pieces also block a boot. A piece
            // that is gone is still asked for, or all that follow would be others.
            public void Add(Kind kind, Vector3 root, Vector3 size, float yaw, float lean, int shape, float shift, float reach, bool solid, bool gone = false)
            {
                if (gone) return;
                // Consume the same random draws even without a renderer. Each
                // solid owns one footprint, ledges offset from their root.
                if (solid) solids.Add((faces.Count, root));
                if (footprintsOnly) return;
                shape %= Shapes;
                lists[(int)kind].Add(new Piece { p = root, size = size, yaw = yaw, lean = lean, shape = shape,
                    shift = shift, reach = reach, sand = kind == Kind.Drift ? 1 : 0 });
                if (solid) AddHull(kind, root, size, yaw, lean, shape);
            }

            // Loose basalt uses the very same Sphere(1) corners and order as
            // the shader. Expand only the quarters within walking distance.
            public void AddStones(Rubble quarter)
            {
                foreach (var piece in quarter.lists[(int)Kind.Stone])
                    AddHull(Kind.Stone, piece.p, piece.size, piece.yaw, piece.lean, (int)piece.shape);
            }

            void AddHull(Kind kind, Vector3 root, Vector3 size, float yaw, float lean, int shape)
            {
                int start = hull.Count;
                var turn = Matrix4x4.Rotate(Quaternion.Euler(0, -yaw * Mathf.Rad2Deg, 0) * Quaternion.Euler(lean * Mathf.Rad2Deg, 0, 0));
                var (points, order) = kind == Kind.Ledge ? (slab, slabFaces) : (stones[shape], stoneFaces);
                foreach (var p in points) hull.Add(root + turn.MultiplyPoint3x4(Vector3.Scale(p, size)));
                foreach (int i in order) faces.Add(start + i);
            }

            // Takes away every piece whose ground is gone. True if one of them
            // was in the way of a boot.
            public bool Sink(List<Vector3> footprints, Func<float, float, bool> gone)
            {
                int taken = 0;
                for (int k = 0; k < Kinds; k++) taken += lists[k].RemoveAll(piece => gone(piece.p.x, piece.p.z));
                if (!footprintsOnly)
                {
                    if (taken == 0) return false;
                    Upload();
                }
                int kept = solids.Count;
                for (int i = solids.Count - 1; i >= 0; i--)
                {
                    var (first, root) = solids[i];
                    if (!gone(root.x, root.z)) continue;
                    int count = (i + 1 < solids.Count ? solids[i + 1].faces : faces.Count) - first;
                    faces.RemoveRange(first, count);
                    solids.RemoveAt(i);
                    footprints.RemoveAt(i);
                    for (int n = i; n < solids.Count; n++) solids[n] = (solids[n].faces - count, solids[n].root);
                }
                return solids.Count != kept;
            }

            public void Upload()
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
                int total = 0;
                for (int k = 0; k < Kinds; k++)
                {
                    first[k] = total;
                    count[k] = lists[k].Count;
                    total += count[k];
                }
                if (total == 0) return;
                if (all.Length < total) all = new Piece[Mathf.NextPowerOfTwo(total)];
                for (int k = 0; k < Kinds; k++) lists[k].CopyTo(all, first[k]);
                if (buffer == null || buffer.count < all.Length)
                {
                    buffer?.Release();
                    buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, all.Length, 48);
                }
                buffer.SetData(all, 0, 0, total);
            }

            public void Fill(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(hull);
                // Tools and scanners read grade and ore of a rock here. It bears none.
                if (bare.Length < hull.Count) bare = new Vector2[Mathf.NextPowerOfTwo(hull.Count)];
                mesh.SetUVs(0, bare, 0, hull.Count);
                mesh.SetTriangles(faces, 0);
            }

            public void Draw(DuneRocks rocks, Vector2 tile, Bounds bounds, float distance)
            {
                var block = rocks.block;
                for (int k = 0; k < Kinds; k++)
                {
                    if (count[k] == 0 || k == (int)Kind.Stone && distance > StoneReach) continue;
                    var (corners, start, order) = rocks.parts[k];
                    block.SetBuffer(Pieces, buffer);
                    block.SetVector(Range, new Vector4(first[k], corners, start, 0));
                    block.SetVector(Tile, tile);
                    Graphics.RenderPrimitivesIndexed(new RenderParams(rocks.material)
                    {
                        matProps = block, worldBounds = bounds, receiveShadows = true, layer = Sightlines.Landscape,
                        shadowCastingMode = k == (int)Kind.Drift ? ShadowCastingMode.Off : ShadowCastingMode.On
                    }, MeshTopology.Triangles, order, order.count, 0, count[k]);
                }
            }

            public void Dispose() => buffer?.Release();
        }

        public const float StoneReach = 110;
        // Collision shapes: the coarsest boulder of each kind and a plain slab.
        static readonly Vector3[][] stones = new Vector3[Shapes][];
        static int[] stoneFaces;
        readonly float[] stoneRadius = new float[Shapes];
        internal float StoneRadius(int shape) => stoneRadius[shape % Shapes];
        internal float MaxStoneRadius { get; private set; }
        static readonly Vector3[] slab = { new(-.5f, -1, -1), new(.5f, -1, -1), new(-.5f, 0, -1), new(.5f, 0, -1),
            new(-.5f, -1, 0), new(.5f, -1, 0), new(-.5f, 0, 0), new(.5f, 0, 0) };
        static readonly int[] slabFaces = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 2, 6, 3, 3, 6, 7, 0, 1, 4, 1, 5, 4, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };

        readonly Material material;
        readonly MaterialPropertyBlock block = new();
        readonly GraphicsBuffer corners;
        readonly (int corners, int first, GraphicsBuffer order)[] parts = new (int, int, GraphicsBuffer)[Kinds];

        public DuneRocks(Material rock)
        {
            var all = new List<Corner>();
            var orders = new int[Kinds][];
            var spans = new (int corners, int first)[Kinds];
            for (int k = 0; k < Kinds; k++)
            {
                spans[k].first = all.Count;
                if (k < Detail.Length)
                {
                    var (points, faces) = Sphere(Detail[k]);
                    orders[k] = faces;
                    for (int s = 0; s < Shapes; s++) Boulder(all, points, s);
                }
                else if (k == (int)Kind.Ledge)
                    for (int s = 0; s < Shapes; s++) orders[k] = Ledge(all, s);
                else
                    for (int s = 0; s < Shapes; s++) orders[k] = Drift(all);
                spans[k].corners = (all.Count - spans[k].first) / Shapes;
            }
            int coarse = (int)Kind.Stone;
            stoneFaces = orders[coarse];
            for (int s = 0; s < Shapes; s++)
            {
                stones[s] = new Vector3[spans[coarse].corners];
                for (int i = 0; i < stones[s].Length; i++)
                {
                    var p = all[spans[coarse].first + s * stones[s].Length + i].p;
                    stones[s][i] = p;
                    stoneRadius[s] = Mathf.Max(stoneRadius[s], p.magnitude);
                }
                MaxStoneRadius = Mathf.Max(MaxStoneRadius, stoneRadius[s]);
            }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var shader = Resources.Load<Shader>("DuneRocks");
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("DuneRocks is missing or unsupported. The desert keeps invisible stones.");
                return;
            }
            material = new Material(shader);
            material.CopyMatchingPropertiesFromMaterial(rock);
            corners = new GraphicsBuffer(GraphicsBuffer.Target.Structured, all.Count, 32);
            corners.SetData(all);
            material.SetBuffer("_Corners", corners);
            for (int k = 0; k < Kinds; k++)
            {
                var order = new GraphicsBuffer(GraphicsBuffer.Target.Index, orders[k].Length, 4);
                order.SetData(orders[k]);
                parts[k] = (spans[k].corners, spans[k].first, order);
            }
        }

        public void Draw(Rubble rubble, Vector2 tile, Bounds bounds, float distance)
        {
            if (material) rubble.Draw(this, tile, bounds, distance);
        }

        internal static (List<Vector3>, int[]) Sphere(int level)
        {
            float t = (1 + Mathf.Sqrt(5)) / 2;
            var points = new List<Vector3> { new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
                new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1) };
            for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
            var faces = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            for (int k = 0; k < level; k++)
            {
                var middle = new Dictionary<(int, int), int>();
                int Half(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (middle.TryGetValue(key, out int i)) return i;
                    points.Add(((points[a] + points[b]) * .5f).normalized);
                    return middle[key] = points.Count - 1;
                }
                var next = new List<int>(4 * faces.Count);
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2], ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = next;
            }
            return (points, Outward(points, faces));
        }

        // Unity takes a face seen clockwise as its front.
        static int[] Outward(List<Vector3> points, List<int> faces)
        {
            for (int i = 0; i < faces.Count; i += 3)
            {
                Vector3 a = points[faces[i]], b = points[faces[i + 1]], c = points[faces[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0) (faces[i + 1], faces[i + 2]) = (faces[i + 2], faces[i + 1]);
            }
            return faces.ToArray();
        }

        // A block broken along its beds and joints, then rounded by the sand: the
        // space inside a few planes, with worn edges, grooves and dents.
        static void Boulder(List<Corner> all, List<Vector3> points, int shape)
        {
            var random = new System.Random(7919 * shape + 17);
            float Unit() => (float)random.NextDouble();
            var planes = new List<Vector4>();
            void Cut(Vector3 n, float d) => planes.Add(new Vector4(n.x, n.y, n.z, d));
            Cut(new Vector3(.24f * (Unit() - .5f), 1, .24f * (Unit() - .5f)).normalized, .62f + .3f * Unit());
            Cut(new Vector3(.2f * (Unit() - .5f), -1, .2f * (Unit() - .5f)).normalized, .8f);
            int sides = 5 + random.Next(4);
            for (int i = 0; i < sides; i++)
            {
                float a = (i + .7f * (Unit() - .5f)) * 6.2832f / sides;
                Cut(new Vector3(Mathf.Cos(a), .55f * (Unit() - .35f), Mathf.Sin(a)).normalized, .72f + .30f * Unit());
            }
            for (int i = 0; i < 3; i++)
            {
                float a = 6.2832f * Unit();
                Cut(new Vector3(Mathf.Cos(a), .7f + .5f * Unit(), Mathf.Sin(a)).normalized, .82f + .16f * Unit());
            }
            float wear = 9 + 9 * Unit(), bed = .19f + .12f * Unit(), phase = Unit();
            var salt = new Vector3(31 * shape + 3, 17 * shape + 5, 5 * shape + 11);
            float Groove(float y)
            {
                float line = y / bed + phase, near = Mathf.Abs(line - Mathf.Round(line)) * bed;
                return Mathf.Exp(-near * near / .0011f) * Hash(unchecked((uint)Mathf.RoundToInt(line) * 40503u + (uint)shape));
            }
            float Reach(Vector3 d)
            {
                float sum = 0;
                foreach (var plane in planes)
                {
                    float facing = plane.x * d.x + plane.y * d.y + plane.z * d.z;
                    if (facing > 0) sum += Mathf.Pow(facing / plane.w, wear);
                }
                float r = Mathf.Pow(sum, -1 / wear);
                float side = 1 - d.y * d.y;
                r -= .085f * side * Groove(r * d.y);
                return r * (1 + .17f * (Noise(d * 2.3f + salt) - .5f) + .09f * (Noise(d * 6.1f + salt) - .5f) + .045f * (Noise(d * 14 + salt) - .5f));
            }
            foreach (var d in points)
            {
                var u = Vector3.Cross(d, Mathf.Abs(d.y) < .9f ? Vector3.up : Vector3.right).normalized * .035f;
                var v = Vector3.Cross(d, u);
                Vector3 At(Vector3 q) { q.Normalize(); return q * Reach(q); }
                var p = At(d);
                var n = Vector3.Cross(At(d + u) - At(d - u), At(d + v) - At(d - v)).normalized;
                if (Vector3.Dot(n, d) < 0) n = -n;
                float shade = Mathf.Lerp(.50f, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.8f, .25f, p.y)));
                all.Add(new Corner { p = p, n = n, shade = shade * (1 - .5f * (1 - d.y * d.y) * Groove(p.y)) });
            }
        }

        // One length of a hard bed. Its front is a stack of thin courses, each
        // broken at its own joints, with a hollow below. x runs along the cliff, the
        // front faces +z and the back is lost in the wall.
        static int[] Ledge(List<Corner> all, int shape)
        {
            var random = new System.Random(6151 * shape + 29);
            float Unit() => (float)random.NextDouble();
            int stack = 3 + random.Next(2);
            var top = new float[stack + 1];
            for (int i = 1; i <= stack; i++) top[i] = top[i - 1] + .6f + .8f * Unit();
            for (int i = 1; i < stack; i++) top[i] /= top[stack];
            top[stack] = 1;
            var course = new float[stack];
            var joints = new float[stack, 6];
            var set = new float[stack, 7];
            for (int i = 0; i < stack; i++)
            {
                // Upper courses overhang the lower ones.
                course[i] = .10f * i / stack + .10f * (Unit() - .5f);
                float x = -.5f;
                for (int j = 0; j < 6; j++) joints[i, j] = x += .12f + .22f * Unit();
                for (int j = 0; j < 7; j++) set[i, j] = .13f * (Unit() - .6f);
            }
            float Front(float x, float y)
            {
                int i = 0;
                while (i < stack - 1 && y > top[i + 1]) i++;
                int j = 0;
                while (j < 6 && x > joints[i, j]) j++;
                float gap = Mathf.Min(y - top[i], top[i + 1] - y) * 6, crack = 1;
                for (int q = 0; q < 6; q++) crack = Mathf.Min(crack, Mathf.Abs(x - joints[i, q]) * 26);
                float z = course[i] + set[i, j] - .07f * (1 - Mathf.SmoothStep(0, 1, gap)) - .05f * (1 - Mathf.SmoothStep(0, 1, crack));
                return z + .05f * (Noise(new Vector3(9 * x + 40 * shape, 5 * y, 3)) - .5f) - .16f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.43f, .5f, Mathf.Abs(x)));
            }
            int first = all.Count;
            var points = new List<Vector3>();
            for (int v = 0; v < Courses; v++)
            for (int u = 0; u < Ribs; u++)
            {
                float x = u / (Ribs - 1f) - .5f, uneven = .16f * (Noise(new Vector3(6 * x + 20 * shape, 2 * v, 9)) - .5f);
                // Two rows on top, the face, and one under the hollow.
                points.Add(v == 0 ? new Vector3(x, -.25f, -1) : v == 1 ? new Vector3(x, uneven, -.45f)
                    : v == Courses - 1 ? new Vector3(x, -1.05f, -1)
                    : new Vector3(x, -(v - 2) / (Courses - 4f) + uneven * (v == 2 ? 1 : 0), Front(x, Mathf.Clamp((v - 2) / (Courses - 4f), .004f, .996f))));
            }
            var faces = new List<int>();
            var normals = new Vector3[points.Count];
            for (int v = 1; v < Courses; v++)
            for (int u = 1; u < Ribs; u++)
            {
                int d = v * Ribs + u, c = d - 1, b = d - Ribs, a = b - 1;
                foreach (var (i, j, k) in new[] { (a, b, c), (b, d, c) })
                {
                    faces.Add(i); faces.Add(j); faces.Add(k);
                    var n = Vector3.Cross(points[j] - points[i], points[k] - points[i]);
                    normals[i] += n; normals[j] += n; normals[k] += n;
                }
            }
            // The rows run from the back over the top and down, so one test of the
            // winding serves every face.
            bool flip = Vector3.Dot(normals[Ribs + Ribs / 2], Vector3.up) < 0;
            if (flip)
                for (int i = 0; i < faces.Count; i += 3) (faces[i + 1], faces[i + 2]) = (faces[i + 2], faces[i + 1]);
            for (int i = 0; i < points.Count; i++)
            {
                int v = i / Ribs;
                float y = (v - 2) / (Courses - 4f), depth = v < 2 ? 1 : Mathf.InverseLerp(-.26f, .10f, points[i].z);
                all.Add(new Corner { p = points[i], n = (flip ? -1 : 1) * normals[i].normalized,
                    shade = Mathf.Lerp(.42f, 1, depth) * (v > 1 ? Mathf.Lerp(1, .55f, y * y) : 1) });
            }
            return faces.ToArray();
        }

        // Sand banked against a stone: a thin collar all round and a tail in the lee,
        // which runs along +x.
        static int[] Drift(List<Corner> all)
        {
            var faces = new List<int>();
            for (int ring = 0; ring < Rings; ring++)
            for (int k = 0; k < Spokes; k++)
            {
                float a = 6.2832f * k / Spokes, lee = Mathf.Max(0, Mathf.Cos(a)), s = ring / (Rings - 1f);
                float reach = Mathf.Lerp(1.45f, 4.6f, lee * lee * lee);
                // It sinks away under the stone, so that no part shows through a dent.
                float r = Mathf.Lerp(.35f, reach, s), t = Mathf.Clamp01((reach - r) / (reach - .8f)), high = .55f + 1.7f * lee * lee;
                float fall = high * t * t - 1.5f * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, .9f, r))), slope = t < 1 ? 2 * high * t / (reach - .8f) : 0;
                all.Add(new Corner { p = new Vector3(r * Mathf.Cos(a), fall, r * Mathf.Sin(a)),
                    n = new Vector3(slope * Mathf.Cos(a), 1, slope * Mathf.Sin(a)).normalized, shade = 1 });
                if (ring == 0) continue;
                int d = ring * Spokes + k, c = ring * Spokes + (k + Spokes - 1) % Spokes;
                faces.AddRange(new[] { c - Spokes, c, d - Spokes, d - Spokes, c, d });
            }
            // Counted clockwise from above.
            for (int i = 0; i < faces.Count; i += 3) (faces[i + 1], faces[i + 2]) = (faces[i + 2], faces[i + 1]);
            return faces.ToArray();
        }

        public void Dispose()
        {
            corners?.Release();
            foreach (var part in parts) part.order?.Release();
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
