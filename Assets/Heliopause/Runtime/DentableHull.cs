using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Only the fixed Hull mesh is deformable. Glazing, hatch and suspension have
    // independent geometry and retain their original clearance and animation.
    public sealed class DentableHull : MonoBehaviour
    {
        MeshFilter skin;
        Mesh original, damaged;
        Panel panel;

        public void Dent(Vector3 worldPoint, Vector3 inwardNormal, float severity, bool rupture=false)
        {
            if (!Application.isPlaying || !float.IsFinite(severity) || severity <= 0 ||
                !float.IsFinite(worldPoint.sqrMagnitude) || !float.IsFinite(inwardNormal.sqrMagnitude) ||
                inwardNormal.sqrMagnitude < .000001f) return;

            if (panel == null)
            {
                var hull = transform.Find("Hull");
                if (!hull || !hull.TryGetComponent(out skin) || !skin.sharedMesh)
                {
                    Debug.LogError("Hull.fbx requires a readable Hull mesh. Rebuild the scene with Shipyard.", this);
                    return;
                }
                original = ShipDetail.PhysicalMesh(skin);
                if (!original.isReadable)
                {
                    Debug.LogError("Enable Read/Write on Hull.fbx in Shipyard.", this);
                    return;
                }
                panel = new Panel(skin, original);
            }

            var hit = skin.transform.InverseTransformPoint(worldPoint);
            var inward = skin.transform.InverseTransformDirection(inwardNormal).normalized;
            if (!panel.Strike(hit, inward, Mathf.Clamp01(severity),rupture)) return;

            if (!damaged)
            {
                damaged = Instantiate(original);
                damaged.name = "Deformed hull";
            }
            panel.Upload(damaged);
            skin.sharedMesh = damaged;
        }

        public void RestoreHull()
        {
            if (skin && damaged && skin.sharedMesh == damaged) skin.sharedMesh = original;
            if (damaged) Destroy(damaged);
            damaged = null;
            panel = null;
        }

        void OnDestroy() => RestoreHull();

        sealed class Panel
        {
            readonly List<Vector3> rest = new(), vertices = new(), normals = new();
            readonly List<Vector4> tangents = new();
            readonly List<Vector2> uv = new();
            readonly List<int>[] indices;
            readonly Dictionary<(int, int), int> midpoints = new();
            readonly Matrix4x4 toShip;
            readonly float units;
            readonly bool[] painted;
            readonly int alloy;
            Vector3 center, direction;
            float radius, depth, edgeSquared;

            public Panel(MeshFilter skin, Mesh mesh)
            {
                // Hull.fbx shares an origin with the ship, with a half-turn on the root.
                toShip = Matrix4x4.Rotate(Quaternion.Euler(0,180,0)) *
                    skin.transform.parent.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                units = 1 / toShip.MultiplyVector(Vector3.right).magnitude;
                mesh.GetVertices(rest);
                vertices.AddRange(rest);
                mesh.GetNormals(normals);
                mesh.GetTangents(tangents);
                mesh.GetUVs(0, uv);
                indices = new List<int>[mesh.subMeshCount];
                painted = new bool[indices.Length];
                var materials = skin.GetComponent<MeshRenderer>().sharedMaterials;
                alloy = Array.FindIndex(materials, m => m && m.name == "HullAlloy");
                for (int i = 0; i < indices.Length; i++)
                {
                    indices[i] = new List<int>();
                    mesh.GetTriangles(indices[i], i);
                    painted[i] = materials[i] && materials[i].name is "HullIvory" or "HullBone" or "HullOrange" or "HullDark";
                }
            }

            public bool Strike(Vector3 hit, Vector3 inward, float severity,bool rupture)
            {
                center = hit;
                direction = inward;
                radius = (.36f + 1.02f * severity) * units;
                depth = (.024f + .32f * severity) * units;
                float spacing = Mathf.Max(.038f * units, radius / 14);
                edgeSquared = spacing * spacing;
                midpoints.Clear();
                for (int i = 0; i < indices.Length; i++)
                {
                    var tris = indices[i];
                    for (int j = tris.Count - 3; j >= 0; j -= 3)
                        Refine(tris, j);
                }

                bool moved = false;
                for (int i = 0; i < rest.Count; i++)
                {
                    var point = rest[i];
                    if ((point - hit).sqrMagnitude >= radius * radius) continue;
                    var previous = vertices[i] - point;
                    var delta = Shift(point, previous);
                    if (delta.sqrMagnitude < 1e-14f) continue;
                    moved = true;
                    vertices[i] += delta;
                    // Carry each imported hard edge through the local deformation.
                    // Rebuilding normals globally would smooth the machined bevels.
                    var n = normals[i];
                    var a = Vector3.Cross(n, Mathf.Abs(n.y) < .9f ? Vector3.up : Vector3.right).normalized;
                    var b = Vector3.Cross(n, a);
                    float step = .003f * units;
                    var da = a * step + Shift(point + a * step, previous) - delta;
                    var db = b * step + Shift(point + b * step, previous) - delta;
                    var normal = Vector3.Cross(da / step, db / step).normalized;
                    if (Vector3.Dot(normal, n) <= 0) continue;
                    normals[i] = normal;
                    if (tangents.Count == 0) continue;
                    var t = tangents[i];
                    var tangent = Vector3.ProjectOnPlane(t, normal).normalized;
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, t.w);
                }
                if (moved && alloy >= 0) ExposeMetal(rupture);
                return moved;
            }

            Vector3 Shift(Vector3 p, Vector3 previous)
            {
                var offset = p - center;
                float r = offset.magnitude / radius;
                if (r >= 1) return Vector3.zero;
                // The pressure liner and the moving door pocket are rigid. Fade to
                // zero before reaching their outer faces, even after repeated hits.
                var ship = toShip.MultiplyPoint3x4(p);
                float clearance = Mathf.Max(Mathf.Abs(ship.x) - 1.72f,
                    Mathf.Max(Mathf.Abs(ship.y - 1.17f) - 1.30f, Mathf.Abs(ship.z + .25f) - 4.42f));
                if (ship.x > 1.35f)
                {
                    float hatch = Mathf.Abs(ship.z + 3.965f) - 1.335f;
                    float port = Mathf.Max(Mathf.Abs(ship.z + .825f) - 1.26f, Mathf.Abs(ship.y - 1.425f) - .66f);
                    clearance = Mathf.Min(clearance, Mathf.Min(hatch, port));
                }
                // The forward canopy and four engine throats have separate renderers.
                float canopy = Mathf.Max(Mathf.Abs(ship.z - 4.89f) - 1.1f, .94f - ship.y);
                clearance = Mathf.Min(clearance, Mathf.Min(canopy, ship.z + 7.58f));
                float weight = Mathf.SmoothStep(0, 1, clearance / .26f);
                if (weight <= 0) return Vector3.zero;
                float bowl = 1 - Mathf.SmoothStep(0, 1, r / .79f);
                float lip = Mathf.Max(0, 1 - Mathf.Abs(r - .79f) / .21f);
                // Fold paint at the compression ring and keep the impact cavity continuous.
                var local = offset / units;
                float ridge = Mathf.Abs(Mathf.Sin(local.x*14+local.y*8-local.z*9));
                float crease = ridge * ridge * Mathf.Sin(local.y*21-local.x*6+local.z*11);
                float amount = depth * weight * (bowl*(1+.19f*crease) - .145f*lip*lip);
                var sum = previous + direction * amount;
                return Vector3.ClampMagnitude(sum, .36f * units * weight) - previous;
            }

            // Most large panels are just two triangles. Bisect their longest edge
            // near a strike so the dent can fall anywhere, including mid-panel.
            void Refine(List<int> tris, int j)
            {
                int a = tris[j], b = tris[j + 1], c = tris[j + 2];
                var low = Vector3.Min(rest[a], Vector3.Min(rest[b], rest[c]));
                var high = Vector3.Max(rest[a], Vector3.Max(rest[b], rest[c]));
                var closest = Vector3.Max(low, Vector3.Min(center, high));
                if ((closest - center).sqrMagnitude > radius * radius) return;
                float ab = (rest[a] - rest[b]).sqrMagnitude;
                float bc = (rest[b] - rest[c]).sqrMagnitude;
                float ca = (rest[c] - rest[a]).sqrMagnitude;
                if (ab <= edgeSquared && bc <= edgeSquared && ca <= edgeSquared) return;
                if (bc > ab && bc >= ca) (a,b,c) = (b,c,a);
                else if (ca > ab) (a,b,c) = (c,a,b);
                int m = Midpoint(a,b);
                tris[j] = a;
                tris[j + 1] = m;
                tris[j + 2] = c;
                int next = tris.Count;
                tris.Add(m);
                tris.Add(b);
                tris.Add(c);
                Refine(tris, j);
                Refine(tris, next);
            }

            int Midpoint(int a, int b)
            {
                var key = a < b ? (a,b) : (b,a);
                if (midpoints.TryGetValue(key, out int m)) return m;
                m = rest.Count;
                midpoints.Add(key, m);
                rest.Add((rest[a] + rest[b]) * .5f);
                vertices.Add((vertices[a] + vertices[b]) * .5f);
                normals.Add((normals[a] + normals[b]).normalized);
                if (uv.Count > 0) uv.Add((uv[a] + uv[b]) * .5f);
                if (tangents.Count > 0) tangents.Add(tangents[a]);
                return m;
            }

            void ExposeMetal(bool rupture)
            {
                for (int i = 0; i < indices.Length; i++)
                {
                    if (!painted[i]) continue;
                    var tris = indices[i];
                    for (int j = tris.Count - 3; j >= 0; j -= 3)
                    {
                        int a = tris[j], b = tris[j + 1], c = tris[j + 2];
                        var scar = (rest[a] + rest[b] + rest[c]) / 3 - center;
                        if (scar.sqrMagnitude > .115f * radius * radius ||
                            (rest[a] - vertices[a]).sqrMagnitude < depth * depth * .055f) continue;
                        for (int k = 0; k < 3; k++)
                        {
                            if(!rupture || scar.sqrMagnitude>.023f*radius*radius) indices[alloy].Add(tris[j + k]);
                            tris[j + k] = tris[tris.Count - 3 + k];
                        }
                        tris.RemoveRange(tris.Count - 3, 3);
                    }
                }
            }

            public void Upload(Mesh mesh)
            {
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                if (uv.Count > 0) mesh.SetUVs(0, uv);
                if (tangents.Count > 0) mesh.SetTangents(tangents);
                for (int i = 0; i < indices.Length; i++)
                    mesh.SetTriangles(indices[i], i, false);
                mesh.RecalculateBounds();
            }
        }
    }
}
