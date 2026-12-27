using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A broken lump of ground: twenty faces round twelve corners, each knocked in or
    // out of its place. The same numbers always give the same lump.
    static class Rubble
    {
        internal const int Vertices = 60, Top = 15; // The first fifteen belong to the upper side.
        static readonly Vector3[] corners = Corners();
        static readonly int[] faces = Faces();

        static Vector3[] Corners()
        {
            var at = new Vector3[12];
            at[0] = Vector3.up;
            at[11] = Vector3.down;
            for (int k = 0; k < 10; k++)
            {
                float turn = Mathf.PI * (k < 5 ? .4f * k : .4f * k + .2f);
                at[1 + k] = new Vector3(.894f * Mathf.Cos(turn), k < 5 ? .447f : -.447f, .894f * Mathf.Sin(turn));
            }
            return at;
        }

        static int[] Faces()
        {
            var list = new List<int>();
            for (int k = 0; k < 5; k++) list.AddRange(new[]{ 0, 1 + (k + 1) % 5, 1 + k });
            for (int k = 0; k < 5; k++)
            {
                int next = (k + 1) % 5;
                list.AddRange(new[]{ 1 + k, 1 + next, 6 + k, 6 + k, 1 + next, 6 + next, 11, 6 + k, 6 + next });
            }
            return list.ToArray();
        }

        internal static float Chance(int world, int id, int k) => OceanWorld.SiteSeed(world, id, k) * (1f / 4294967296f);

        internal static void Lump(List<Vector3> points, List<Vector3> normals, List<int> indices, Vector3 at, Quaternion turn, Vector3 half, int world, int id)
        {
            Span<Vector3> corner = stackalloc Vector3[12];
            for (int i = 0; i < 12; i++) corner[i] = at + turn * Vector3.Scale(half, corners[i] * (.72f + .56f * Chance(world, id, 20 + i)));
            for (int f = 0; f < faces.Length; f += 3)
            {
                Vector3 a = corner[faces[f]], b = corner[faces[f + 1]], c = corner[faces[f + 2]];
                var n = Vector3.Cross(b - a, c - a).normalized;
                Vertex(a); Vertex(b); Vertex(c);
                void Vertex(Vector3 p)
                {
                    indices.Add(points.Count);
                    points.Add(p);
                    normals.Add((n + .8f * (p - at).normalized).normalized);
                }
            }
        }
    }
}
