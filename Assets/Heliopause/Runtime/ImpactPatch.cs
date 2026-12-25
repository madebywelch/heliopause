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
                if (!ImpactField.Intersects(east, north, east + Side, north + Side))
                {
                    bool restore = cell.cuts != null;
                    cell.cuts = null;
                    return restore;
                }
                bool cut = false;
                System.Array.Clear(samples, 0, samples.Length);
                for (int z = 0; z < Side; z += Spacing)
                for (int x = 0; x < Side; x += Spacing)
                {
                    if (!ImpactField.Intersects(east + x, north + z, east + x + Spacing, north + z + Spacing)) continue;
                    for (int j = z; j <= z + Spacing; j++)
                    for (int i = x; i <= x + Spacing; i++)
                    {
                        float delta = ImpactField.Sample(east + i, north + j);
                        samples[j * Row + i] = delta;
                        cut |= delta != 0;
                    }
                }
                var old = cell.cuts;
                if (old == null ? !cut : System.MemoryExtensions.SequenceEqual<float>(old, samples)) return false;
                cell.cuts = cut ? samples : null;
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
                colors.Clear();
                indices.Clear();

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
                    if (!cell.reserve) cover.Add(w * cell.cover[a] + u * cell.cover[b] + v * cell.cover[c]);
                    return vertex[slot] = points.Count - 1;
                }

                for (int z = 0; z < Side; z += Spacing)
                for (int x = 0; x < Side; x += Spacing)
                {
                    int step = Broken(cell.cuts, x, z) ? 1 : Spacing;
                    for (int j = z; j < z + Spacing; j += step)
                    for (int i = x; i < x + Spacing; i += step)
                    {
                        int a = At(i, j), b = At(i + step, j), c = At(i, j + step), d = At(i + step, j + step);
                        indices.Add(a); indices.Add(c); indices.Add(b);
                        indices.Add(b); indices.Add(c); indices.Add(d);
                    }
                }
                cell.mesh.SetVertices(points);
                cell.mesh.SetNormals(normals);
                cell.mesh.SetColors(colors);
                if (!cell.reserve) cell.mesh.SetUVs(1, cover);
                cell.mesh.SetTriangles(indices, 0);
            }

            // Generate fragments from intact bedrock to preserve the tile's
            // random sequence, then carry them with the displaced surface.
            public void Settle(Cell cell)
            {
                var mesh = cell.outcrops;
                mesh.GetVertices(points);
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    p.y += ImpactField.Sample(cell.x * (double)Side + p.x, cell.z * (double)Side + p.z);
                    points[i] = p;
                }
                mesh.SetVertices(points);
                mesh.RecalculateNormals();
            }
        }
    }
}
