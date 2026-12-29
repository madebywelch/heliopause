using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        // Only broken faces need a metre lattice. Its diagonals follow the
        // original four-metre triangles, so their two piecewise-linear heights
        // can be added exactly, including on an independently loaded tile edge.
        sealed class ImpactPatch
        {
            const int Row = Side + 1;
            readonly int[] vertex = new int[Row * Row];
            readonly List<Vector3> points = new(), normals = new();
            readonly List<Vector4> cover = new();
            // Bedrock as the soil solver has it. One where a hole is dry below the sea, a
            // little more on the walls of the hole itself, and two for a clod. Then
            // nothing, where dug ground has more than two, and the metres by which the
            // ground was raised.
            readonly List<Vector4> broken = new();
            // The height that the last change has yet to take away, its slope before it
            // and the time of the change after it.
            readonly List<Vector4> lean = new();
            readonly List<Vector4> tags = new(); // Ore in a clod, as in ShoreBuilder.Geometry
            readonly float[] rock = new float[Stride * Stride];
            readonly List<Color32> colors = new();
            readonly List<int> indices = new();

            public static float Delta(float[] field, float x, float z)
            {
                int i = Mathf.Min((int)x, Side - 1), j = Mathf.Min((int)z, Side - 1);
                return Triangle(field, j * Row + i, Row, x - i, z - j);
            }

            float[] samples = new float[Row * Row];

            // What was seen until now is where the new ground starts from. The clock is
            // read on the main thread, and the tile gets all of it with its new mesh.
            internal sealed class Memory
            {
                public float[] before;
                public float since;
                float[] spare;
                float lag, stirred;
                bool live;

                public void Open(Cell cell)
                {
                    (before, since, lag, stirred) = (cell.before, cell.since, cell.Lag, ImpactField.Stirred);
                    live = cell.changed && Time.time - stirred < ImpactField.Ease;
                }

                public void Clear() => (before, since) = (null, float.NegativeInfinity);

                public void Renew(float[] old)
                {
                    if (!live) { before = null; return; }
                    var next = spare ?? new float[Row * Row];
                    spare = null;
                    if (old == null) System.Array.Clear(next, 0, next.Length);
                    else if (before == null) System.Array.Copy(old, next, old.Length);
                    else for (int i = 0; i < old.Length; i++) next[i] = old[i] + lag * (before[i] - old[i]);
                    (before, since) = (next, stirred);
                }

                public void Publish(Cell cell)
                {
                    if (cell.before != before) spare ??= cell.before;
                    (cell.before, cell.since) = (before, since);
                }
            }

            // Past belongs to a tile that people have already seen, or else it is null.
            public bool Sample(int x0, int z0, List<GroundStroke> strokes, ref float[] cuts, Memory past = null)
            {
                bool moved = false;
                if (strokes.Count > 0)
                {
                    System.Array.Clear(samples, 0, samples.Length);
                    foreach (var stroke in strokes) moved |= stroke.Rasterize(x0 * (double)Side, z0 * (double)Side, samples);
                }
                if (!moved)
                {
                    // A tile with holes keeps an empty field. That is not a change.
                    bool restore = cuts != null && System.Array.Exists(cuts, v => v != 0);
                    cuts = null;
                    if (past != null) past.before = null;
                    return restore;
                }
                var old = cuts;
                if (old != null && System.MemoryExtensions.SequenceEqual<float>(old, samples)) return false;
                past?.Renew(old);
                cuts = samples;
                samples = old ?? new float[Row * Row];
                return true;
            }

            static bool Broken(float[] before, float[] cuts, int x, int z)
            {
                for (int j = z; j <= z + Spacing; j++)
                for (int i = x; i <= x + Spacing; i++)
                    if (cuts[j * Row + i] != 0 || before != null && before[j * Row + i] != 0) return true;
                return false;
            }

            // Pierced marks the squares that the volume draws instead.
            public void Fill(Cell cell, Memory past, int x0, int z0, float[] cuts, List<GroundStroke> strokes, bool[] pierced,
                Vector3[] basePoints, Vector3[] baseNormals, Color32[] baseColors)
            {
                System.Array.Fill(vertex, -1);
                points.Clear();
                normals.Clear();
                cover.Clear();
                broken.Clear();
                lean.Clear();
                colors.Clear();
                indices.Clear();
                System.Array.Fill(rock, -1);
                var (before, since) = (past.before, past.since);
                float Late(int x, int z) => before[z * Row + x] - cuts[z * Row + x];
                // The slope is one-sided along the edge of the tile.
                Vector4 Lean(int x, int z)
                {
                    int left = Mathf.Max(x - 1, 0), right = Mathf.Min(x + 1, Side), low = Mathf.Max(z - 1, 0), high = Mathf.Min(z + 1, Side);
                    return new Vector4((Late(right, z) - Late(left, z)) / (right - left), (Late(x, high) - Late(x, low)) / (high - low), Late(x, z), since);
                }

                float Rock(int k)
                {
                    if (rock[k] < 0) rock[k] = GroundMatter.Bedrock(cell.world, x0 * (double)Side + basePoints[k].x,
                        z0 * (double)Side + basePoints[k].z, basePoints[k].y, baseNormals[k]);
                    return rock[k];
                }

                float Cut(int x, int z)
                {
                    if (x >= 0 && z >= 0 && x <= Side && z <= Side) return cuts[z * Row + x];
                    float shift = 0, ignored = 0;
                    foreach (var stroke in strokes) stroke.Sample(x0 * (double)Side + x, z0 * (double)Side + z, ref shift, ref ignored);
                    return shift;
                }

                int At(int x, int z)
                {
                    int slot = z * Row + x;
                    if (vertex[slot] >= 0) return vertex[slot];
                    int i = Mathf.Min(x / Spacing, Quads - 1), j = Mathf.Min(z / Spacing, Quads - 1);
                    float u = x / (float)Spacing - i, v = z / (float)Spacing - j;
                    int a = j * Stride + i, b = a + 1, c = a + Stride;
                    if (u + v > 1)
                    {
                        a += Stride + 1;
                        (b, c) = (c, b);
                        u = 1 - u;
                        v = 1 - v;
                    }
                    float w = 1 - u - v;
                    float y = w * basePoints[a].y + u * basePoints[b].y + v * basePoints[c].y;
                    var normal = w * baseNormals[a] + u * baseNormals[b] + v * baseNormals[c];
                    normal.x -= .5f * normal.y * (Cut(x + 1, z) - Cut(x - 1, z));
                    normal.z -= .5f * normal.y * (Cut(x, z + 1) - Cut(x, z - 1));
                    points.Add(new Vector3(x, y + cuts[slot], z));
                    normals.Add(normal.normalized);
                    colors.Add(w * (Color)baseColors[a] + u * (Color)baseColors[b] + v * (Color)baseColors[c]);
                    if (!cell.reserve)
                    {
                        cover.Add(w * cell.cover[a] + u * cell.cover[b] + v * cell.cover[c]);
                        bool late = before != null;
                        broken.Add(new Vector4(cuts[slot] == 0 ? 0 : w * Rock(a) + u * Rock(b) + v * Rock(c),
                            y <= -OpenOcean.Draft ? 0 : cuts[slot] < -.3f ? 1.3f : 1, 0, cuts[slot]));
                        lean.Add(late ? Lean(x, z) : Vector4.zero);
                    }
                    return vertex[slot] = points.Count - 1;
                }

                bool wreck = Wreck.Near(x0 * (double)Side, z0 * (double)Side, Side);
                bool Within(int i) => Wreck.Inside(x0 * (double)Side + points[i].x, points[i].y, z0 * (double)Side + points[i].z);
                bool Room(int i) => Wreck.Room(x0 * (double)Side + points[i].x, points[i].y, z0 * (double)Side + points[i].z);
                int Halfway(int a, int b)
                {
                    points.Add(.5f * (points[a] + points[b]));
                    normals.Add((normals[a] + normals[b]).normalized);
                    colors.Add(Color32.Lerp(colors[a], colors[b], .5f));
                    if (!cell.reserve)
                    {
                        cover.Add(.5f * (cover[a] + cover[b]));
                        broken.Add(.5f * (broken[a] + broken[b]));
                        lean.Add(.5f * (lean[a] + lean[b]));
                    }
                    return points.Count - 1;
                }

                // Leave the cabin of a buried ship open. Triangles across its
                // skin are halved until the ragged edge fits inside the wall.
                void Triangle(int a, int b, int c, int level)
                {
                    if (wreck)
                    {
                        int hidden = (Within(a) ? 1 : 0) + (Within(b) ? 1 : 0) + (Within(c) ? 1 : 0);
                        cell.hollow |= hidden > 0;
                        if (hidden == 3) return;
                        if (hidden > 0 && level > 0)
                        {
                            int d = Halfway(a, b), e = Halfway(b, c), f = Halfway(c, a);
                            Triangle(a, d, f, level - 1);
                            Triangle(d, b, e, level - 1);
                            Triangle(f, e, c, level - 1);
                            Triangle(d, e, f, level - 1);
                            return;
                        }
                        if (hidden > 0 && (Room(a) || Room(b) || Room(c))) return;
                    }
                    indices.Add(a); indices.Add(b); indices.Add(c);
                }

                for (int z = 0; z < Side; z += Spacing)
                for (int x = 0; x < Side; x += Spacing)
                {
                    if (pierced != null && pierced[z / Spacing * Quads + x / Spacing]) continue;
                    int step = Broken(before, cuts, x, z) ? 1 : Spacing;
                    for (int j = z; j < z + Spacing; j += step)
                    for (int i = x; i < x + Spacing; i += step)
                    {
                        int a = At(i, j), b = At(i + step, j), c = At(i, j + step), d = At(i + step, j + step);
                        // Down to an eighth of a metre, on untouched ground as well.
                        Triangle(a, c, b, step > 1 ? 5 : 3);
                        Triangle(b, c, d, step > 1 ? 5 : 3);
                    }
                }
            }

            // Clods lie where the stroke threw them: a few slabs of sod on the
            // bank and many small crumbs beyond it. The same planet, place and
            // stroke always scatter the same ones, so nobody has to send them.
            public bool Strew(Cell cell, Memory past, int tx, int tz, float[] cuts, List<GroundStroke> strokes,
                System.Func<float, float, float> bed, System.Func<double, float, double, Vector4> ore)
            {
                points.Clear();
                normals.Clear();
                cover.Clear();
                broken.Clear();
                lean.Clear();
                tags.Clear();
                colors.Clear();
                indices.Clear();
                cell.lumps.Clear();
                double x0 = tx * (double)Side, z0 = tz * (double)Side;
                foreach (var mark in strokes)
                {
                    if (mark.op == GroundStroke.Op.Scar || mark.depth <= 0) continue;
                    int count = Mathf.Min(420, (int)((mark.Girth + .5f * mark.length) * (22 + 40 * mark.Thrown)));
                    int seed = (int)(mark.seed * 1e9f);
                    // Sand runs. It holds together in a few damp crumbs at most.
                    bool sand = SandAt(cell.world, mark.east, mark.north).share > .5f;
                    if (sand) count /= 4;
                    for (int i = 0; i < count; i++)
                    {
                        float U(int k) => Rubble.Chance(cell.world, seed + i, k);
                        bool sod = i % 14 == 0 && !sand;
                        float along = mark.length * U(1), angle = 2 * Mathf.PI * U(2), u = U(3);
                        float size = sod ? .30f + .50f * U(4) : .05f + (sand ? .2f : .50f) * Mathf.Pow(U(4), 4);
                        // Heavy pieces stay on the bank. Light ones fly on.
                        float away = mark.Girth * .92f + (sod ? .55f * u * mark.reach : mark.reach * (.05f + 2.4f * u * u) * (1.2f - size));
                        double east = mark.east - mark.axis.x * along + Mathf.Cos(angle) * away;
                        double north = mark.north - mark.axis.y * along + Mathf.Sin(angle) * away;
                        float x = (float)(east - x0), z = (float)ImpactField.Wrap(cell.world, north - z0);
                        if (x < 0 || z < 0 || x >= Side || z >= Side || points.Count > 60000) continue;
                        float y = bed(x, z), before = y - Delta(cuts, x, z);
                        if (before < -.4f || Wreck.Active && Wreck.Inside(east, y, north)) continue;
                        cell.lumps.Add(new Vector2(x, z));
                        var green = cell.cover[Mathf.Min((int)z / Spacing, Quads - 1) * Stride + Mathf.Min((int)x / Spacing, Quads - 1)];
                        float stone = GroundMatter.Bedrock(cell.world, east, north, before, Vector3.up);
                        sod &= stone < .5f;
                        var turn = Quaternion.Euler((sod ? 50 : 180) * (U(5) - .5f), angle * Mathf.Rad2Deg, (sod ? 60 : 180) * (U(6) - .5f));
                        var half = new Vector3(size * (.4f + .25f * U(7)), size * (sod ? .22f + .14f * U(8) : .28f + .2f * U(8)), size * (.35f + .25f * U(9)));
                        Rubble.Lump(points, normals, indices, new Vector3(x, y + half.y * (sod ? .45f : .2f), z), turn, half, cell.world, seed + i);
                        // A lump goes up and down with the ground under it.
                        float late = past.before == null ? 0 : Delta(past.before, x, z) - Delta(cuts, x, z);
                        // It came from somewhere in the hole, which may cut a body of ore.
                        float from = mark.radius * .6f * U(11), deep = mark.depth * (.15f + .7f * U(12));
                        double e = mark.east - mark.axis.x * along + Mathf.Cos(angle) * from, n = mark.north - mark.axis.y * along + Mathf.Sin(angle) * from;
                        var tag = sod || sand ? default : ore(e, deep, n);
                        var shade = new Color(.72f + .22f * U(10), .16f, 1);
                        for (int k = 0; k < Rubble.Vertices; k++)
                        {
                            // Bare earth is shaded as soil instead of bedrock. A
                            // sod keeps its turf, which was not turned over.
                            bool turf = sod && k < Rubble.Top;
                            colors.Add(shade);
                            cover.Add(turf ? green : new Vector4(0, .10f, 0, .95f));
                            broken.Add(new Vector4(turf ? -1 : stone, turf ? 1 : 2, 0, 0));
                            lean.Add(new Vector4(0, 0, late, past.before == null ? 0 : past.since));
                            tags.Add(tag);
                        }
                    }
                }
                return points.Count > 0;
            }

            public void Upload(Mesh mesh, bool covered, bool tagged = false)
            {
                // Without the old layout, whose leftovers would throw its corners about.
                mesh.Clear(false);
                if (points.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                if (tagged) mesh.SetUVs(0, tags);
                if (covered)
                {
                    mesh.SetUVs(1, cover);
                    mesh.SetUVs(2, broken);
                    mesh.SetUVs(3, lean);
                }
                mesh.SetTriangles(indices, 0);
                mesh.UploadMeshData(false);
            }

            // A clod that lay on ground which is gone goes with it.
            public void Sink(Cell cell)
            {
                bool moved = false;
                for (int k = 0; k < cell.lumps.Count; k++)
                {
                    var at = cell.lumps[k];
                    if (float.IsNaN(at.x) || !GroundLedger.Disturbed(cell.x * (double)Side + at.x, cell.z * (double)Side + at.y)) continue;
                    if (!moved) cell.clods.GetVertices(points);
                    moved = true;
                    cell.lumps[k] = new Vector2(float.NaN, 0);
                    int first = k * Rubble.Vertices;
                    for (int i = 0; i < Rubble.Vertices; i++) points[first + i] = points[first];
                }
                if (moved) cell.clods.SetVertices(points);
            }
        }
    }
}
