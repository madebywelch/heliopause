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
            // Bedrock as the soil solver has it, and one where a hole is dry below the sea.
            readonly List<Vector2> broken = new();
            readonly float[] rock = new float[Stride * Stride];
            readonly List<Color32> colors = new();
            readonly List<int> indices = new();

            public static float Delta(float[] field, float x, float z)
            {
                int i = Mathf.Min((int)x, Side - 1), j = Mathf.Min((int)z, Side - 1);
                return Triangle(field, j * Row + i, Row, x - i, z - j);
            }

            float[] samples = new float[Row * Row];

            public bool Sample(Cell cell)
            {
                double east = cell.x * (double)Side, north = cell.z * (double)Side;
                if (!ImpactField.Rasterize(east, north, samples))
                {
                    bool restore = cell.cuts != null;
                    cell.cuts = null;
                    return restore;
                }
                var old = cell.cuts;
                if (old != null && System.MemoryExtensions.SequenceEqual<float>(old, samples)) return false;
                cell.cuts = samples;
                samples = old ?? new float[Row * Row];
                return true;
            }

            static bool Broken(float[] field, int x, int z)
            {
                for (int j = z; j <= z + Spacing; j++)
                for (int i = x; i <= x + Spacing; i++)
                    if (field[j * Row + i] != 0) return true;
                return false;
            }

            public void Fill(Cell cell, Vector3[] basePoints, Vector3[] baseNormals, Color32[] baseColors)
            {
                System.Array.Fill(vertex, -1);
                points.Clear();
                normals.Clear();
                cover.Clear();
                broken.Clear();
                colors.Clear();
                indices.Clear();
                System.Array.Fill(rock, -1);

                float Rock(int k)
                {
                    if (rock[k] < 0) rock[k] = GroundMatter.Bedrock(cell.world, cell.x * (double)Side + basePoints[k].x,
                        cell.z * (double)Side + basePoints[k].z, basePoints[k].y, baseNormals[k]);
                    return rock[k];
                }

                float Cut(int x, int z) => x < 0 || z < 0 || x > Side || z > Side
                    ? ImpactField.Sample(cell.x * (double)Side + x, cell.z * (double)Side + z)
                    : cell.cuts[z * Row + x];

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
                    points.Add(new Vector3(x, y + cell.cuts[slot], z));
                    normals.Add(normal.normalized);
                    colors.Add(w * (Color)baseColors[a] + u * (Color)baseColors[b] + v * (Color)baseColors[c]);
                    if (!cell.reserve)
                    {
                        cover.Add(w * cell.cover[a] + u * cell.cover[b] + v * cell.cover[c]);
                        broken.Add(new Vector2(cell.cuts[slot] == 0 ? 0 : w * Rock(a) + u * Rock(b) + v * Rock(c), y > -OpenOcean.Draft ? 1 : 0));
                    }
                    return vertex[slot] = points.Count - 1;
                }

                bool wreck = Wreck.Near(cell.x * (double)Side, cell.z * (double)Side, Side);
                bool Within(int i) => Wreck.Inside(cell.x * (double)Side + points[i].x, points[i].y, cell.z * (double)Side + points[i].z);
                int Halfway(int a, int b)
                {
                    points.Add(.5f * (points[a] + points[b]));
                    normals.Add((normals[a] + normals[b]).normalized);
                    colors.Add(Color32.Lerp(colors[a], colors[b], .5f));
                    if (!cell.reserve)
                    {
                        cover.Add(.5f * (cover[a] + cover[b]));
                        broken.Add(.5f * (broken[a] + broken[b]));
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
                    }
                    indices.Add(a); indices.Add(b); indices.Add(c);
                }

                for (int z = 0; z < Side; z += Spacing)
                for (int x = 0; x < Side; x += Spacing)
                {
                    int step = Broken(cell.cuts, x, z) ? 1 : Spacing;
                    for (int j = z; j < z + Spacing; j += step)
                    for (int i = x; i < x + Spacing; i += step)
                    {
                        int a = At(i, j), b = At(i + step, j), c = At(i, j + step), d = At(i + step, j + step);
                        Triangle(a, c, b, 3);
                        Triangle(b, c, d, 3);
                    }
                }
                if (points.Count > 65535) cell.mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                cell.mesh.SetVertices(points);
                cell.mesh.SetNormals(normals);
                cell.mesh.SetColors(colors);
                if (!cell.reserve)
                {
                    cell.mesh.SetUVs(1, cover);
                    cell.mesh.SetUVs(2, broken);
                }
                cell.mesh.SetTriangles(indices, 0);
            }

            // Generate fragments from intact bedrock to preserve the tile's
            // random sequence. Each then rides on the displaced surface in one
            // piece, or goes under where the ground was turned over.
            public void Settle(Cell cell, List<(int first, float x, float z)> rocks)
            {
                var mesh = cell.outcrops;
                mesh.GetVertices(points);
                for (int k = 0; k < rocks.Count; k++)
                {
                    var (first, x, z) = rocks[k];
                    int end = k + 1 < rocks.Count ? rocks[k + 1].first : points.Count;
                    double east = cell.x * (double)Side + x, north = cell.z * (double)Side + z;
                    float shift = ImpactField.Sample(east, north);
                    bool gone = ImpactField.Intensity(east, north) > .42f;
                    if (shift == 0 && !gone) continue;
                    for (int i = first; i < end; i++)
                        points[i] = gone ? points[first] + Vector3.down * 3 : points[i] + Vector3.up * shift;
                }
                mesh.SetVertices(points);
                mesh.RecalculateNormals();
            }

            // Clods lie where the stroke threw them: a few slabs of sod on the
            // bank and many small crumbs beyond it. The same planet, place and
            // stroke always scatter the same ones, so nobody has to send them.
            public bool Strew(Cell cell, System.Func<float, float, float> bed)
            {
                points.Clear();
                normals.Clear();
                cover.Clear();
                broken.Clear();
                colors.Clear();
                indices.Clear();
                double x0 = cell.x * (double)Side, z0 = cell.z * (double)Side;
                foreach (var mark in ImpactField.Around(cell.x, cell.z))
                {
                    if (mark.op == GroundStroke.Op.Scar || mark.depth <= 0) continue;
                    int count = Mathf.Min(420, (int)((mark.radius + .5f * mark.length) * (22 + 40 * mark.swell)));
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
                        float away = mark.radius * .92f + (sod ? .55f * u * mark.reach : mark.reach * (.05f + 2.4f * u * u) * (1.2f - size));
                        double east = mark.east - mark.axis.x * along + Mathf.Cos(angle) * away;
                        double north = mark.north - mark.axis.y * along + Mathf.Sin(angle) * away;
                        float x = (float)(east - x0), z = (float)ImpactField.Wrap(north - z0);
                        if (x < 0 || z < 0 || x >= Side || z >= Side || points.Count > 60000) continue;
                        float y = bed(x, z), before = y - Delta(cell.cuts, x, z);
                        if (before < -.4f || Wreck.Active && Wreck.Inside(east, y, north)) continue;
                        var green = cell.cover[Mathf.Min((int)z / Spacing, Quads - 1) * Stride + Mathf.Min((int)x / Spacing, Quads - 1)];
                        float stone = GroundMatter.Bedrock(cell.world, east, north, before, Vector3.up);
                        sod &= stone < .5f;
                        var turn = Quaternion.Euler((sod ? 50 : 180) * (U(5) - .5f), angle * Mathf.Rad2Deg, (sod ? 60 : 180) * (U(6) - .5f));
                        var half = new Vector3(size * (.4f + .25f * U(7)), size * (sod ? .22f + .14f * U(8) : .28f + .2f * U(8)), size * (.35f + .25f * U(9)));
                        Rubble.Lump(points, normals, indices, new Vector3(x, y + half.y * (sod ? .45f : .2f), z), turn, half, cell.world, seed + i);
                        var shade = new Color(.72f + .22f * U(10), .16f, 1);
                        for (int k = 0; k < Rubble.Vertices; k++)
                        {
                            // Bare earth is shaded as soil instead of bedrock. A
                            // sod keeps its turf, which was not turned over.
                            bool turf = sod && k < Rubble.Top;
                            colors.Add(shade);
                            cover.Add(turf ? green : new Vector4(0, .10f, 0, .95f));
                            broken.Add(new Vector2(turf ? -1 : stone, turf ? 1 : 2));
                        }
                    }
                }
                return points.Count > 0;
            }

            public void Upload(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(1, cover);
                mesh.SetUVs(2, broken);
                mesh.SetTriangles(indices, 0);
                mesh.UploadMeshData(false);
            }
        }
    }
}
