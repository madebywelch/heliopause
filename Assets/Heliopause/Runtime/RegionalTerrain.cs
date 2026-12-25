using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // The physical grid covers the ship's immediate surroundings. A single
    // concentric grid samples the same spherical field on the GPU beyond it.
    // Each successive band doubles spacing and snaps to its own world lattice.
    sealed class RegionalTerrain : IDisposable
    {
        const int Half = 143, Width = 2 * Half + 1;
        const int Coarsest = 128;
        static readonly int Focus = Shader.PropertyToID("_TerrainFocus");
        readonly Mesh grid;
        readonly Material surface;
        readonly Transform root;

        static (float position, float step) Axis(int i)
        {
            // A 4 m core matches the contact lattice. The first two bands
            // end at 96 and 256 m, then at 640, 1408 and 2944 m.
            int distance = 0, steps = Math.Abs(i), spacing = OceanWorld.Spacing;
            for (int band = 0; band < 5; band++)
            {
                int n = Math.Min(steps, band == 1 ? 20 : 24);
                distance += n * spacing;
                steps -= n;
                if (steps == 0) break;
                spacing *= 2;
            }
            return (Math.Sign(i) * (distance + steps * spacing), spacing);
        }

        public RegionalTerrain(Material rock)
        {
            root = new GameObject("Regional topography").transform;
            surface = new Material(rock) { name = "Regional rock", renderQueue = 2501 };
            surface.SetInt("_RockSource", (int)BlendMode.SrcAlpha);
            surface.SetInt("_RockDest", (int)BlendMode.OneMinusSrcAlpha);
            surface.SetShaderPassEnabled("DepthOnly", false);
            var vertices = new Vector3[Width * Width];
            var steps = new Vector2[vertices.Length];
            var indices = new int[6 * (Width - 1) * (Width - 1)];
            int n = 0;
            for (int j = 0; j < Width; j++)
            for (int i = 0; i < Width; i++)
            {
                int k = j * Width + i;
                var x = Axis(i - Half);
                var z = Axis(j - Half);
                vertices[k] = new Vector3(x.position, 0, z.position);
                steps[k] = new Vector2(x.step, z.step);
                if (i == 0 || j == 0) continue;
                indices[n++] = k - Width - 1;
                indices[n++] = k - 1;
                indices[n++] = k - Width;
                indices[n++] = k - Width;
                indices[n++] = k - 1;
                indices[n++] = k;
            }
            grid = new Mesh
            {
                name = "Planet approach grid", indexFormat = IndexFormat.UInt32,
                vertices = vertices, uv = steps, triangles = indices,
                bounds = new Bounds(Vector3.zero, new Vector3(13600, 720, 13600))
            };
            grid.UploadMeshData(true);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = grid;
            var renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            root.gameObject.SetActive(false);
        }

        public void Update(double east, double north, float height, Quaternion inverse, Vector3 observer = default)
        {
            bool visible = height < 5600;
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible) return;
            static float Phase(double d) => (float)(d - Math.Floor(d / Coarsest) * Coarsest);
            // Move the grid and its culling bounds together. Snapping each
            // ring in planet coordinates keeps rock stationary as we walk.
            Shader.SetGlobalVector(Focus, new Vector4(Phase(east + observer.x), Phase(north + observer.z), height,
                (float)Math.Cos(east / OceanWorld.Radius)));
            root.SetPositionAndRotation(inverse * new Vector3(observer.x, -height, observer.z), inverse);
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Focus, Vector4.zero);
            Object.Destroy(surface);
            Object.Destroy(grid);
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
