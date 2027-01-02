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
        const int Coarsest = 128;
        static readonly int Focus = Shader.PropertyToID("_TerrainFocus"), Bands = Shader.PropertyToID("_RegionalBands");
        // Steps in each band before the spacing doubles, and those in the last.
        // A dune is a tenth the width of a headland, so sand needs twice the grid.
        static readonly int[] Coarse = { 24, 20, 24, 24, 24, 64 }, Fine = { 24, 64, 48, 48, 48, 40 };
        readonly Mesh grid, sand;
        readonly MeshFilter shown;
        readonly GroundRelief relief = new();
        readonly Material surface;
        readonly Transform root;

        static (float position, float step) Axis(int i, int[] bands)
        {
            // A 4 m core matches the contact lattice. The coarse bands end at
            // 96, 256, 640, 1408 and 2944 m, the fine ones at 96, 608, 1376, 2912
            // and 5984 m. The last band then runs to 11 km, as far as the maps
            // of GroundRelief hold the ground in full.
            int distance = 0, steps = Math.Abs(i), spacing = OceanWorld.Spacing;
            for (int band = 0; band < 5; band++)
            {
                int n = Math.Min(steps, bands[band]);
                distance += n * spacing;
                steps -= n;
                if (steps == 0) break;
                spacing *= 2;
            }
            return (Math.Sign(i) * (distance + steps * spacing), spacing);
        }

        public RegionalTerrain(Material rock)
        {
            root = new GameObject("Regional topography") { layer = Sightlines.Landscape }.transform;
            // Its own shader. As a branch of the shore rock it doubled the time to compile both.
            surface = new Material(rock) { name = "Regional rock", shader = Resources.Load<Shader>("RegionalRock"), renderQueue = 2501 };
            // The first Ochre update is already a live flight frame, even in orbit.
            grid = Grid(Coarse);
            sand = Grid(Fine);
            shown = root.gameObject.AddComponent<MeshFilter>();
            var renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            root.gameObject.SetActive(false);
        }

        struct GridVertex
        {
            public Vector3 position;
            public Vector2 step;
        }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };

        static Mesh Grid(int[] bands)
        {
            int half = 0;
            foreach (int n in bands) half += n;
            int width = 2 * half + 1;
            // Both directions use the same band boundaries and spacing.
            Span<(float position, float step)> axis = stackalloc (float, float)[width];
            for (int i = 0; i < width; i++) axis[i] = Axis(i - half, bands);

            var data = Mesh.AllocateWritableMeshData(1);
            var gridData = data[0];
            gridData.SetVertexBufferParams(width * width, Layout);
            gridData.SetIndexBufferParams(6 * (width - 1) * (width - 1), IndexFormat.UInt32);
            var vertices = gridData.GetVertexData<GridVertex>();
            var indices = gridData.GetIndexData<int>();
            int count = 0;
            for (int j = 0; j < width; j++)
            for (int i = 0; i < width; i++)
            {
                int k = j * width + i;
                var x = axis[i];
                var z = axis[j];
                vertices[k] = new GridVertex
                {
                    position = new Vector3(x.position, 0, z.position),
                    step = new Vector2(x.step, z.step)
                };
                if (i == 0 || j == 0) continue;
                indices[count++] = k - width - 1;
                indices[count++] = k - 1;
                indices[count++] = k - width;
                indices[count++] = k - width;
                indices[count++] = k - 1;
                indices[count++] = k;
            }
            gridData.subMeshCount = 1;
            gridData.SetSubMesh(0, new SubMeshDescriptor(0, count, MeshTopology.Triangles));
            var mesh = new Mesh { name = "Planet approach grid" };
            Mesh.ApplyAndDisposeWritableMeshData(data, mesh);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(22800, 1800, 22800));
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Update(double east, double north, float height, Quaternion inverse, bool dunes, bool ranges, Vector3 observer = default)
        {
            AirlessGround.Dress(surface, true);
            bool visible = !ranges && height - OceanWorld.Rise < 5600;
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!ranges && height < 6400 && OceanWorld.HasAir(OceanWorld.World)) relief.Update(east, north, observer, !visible);
            if (!visible && !ranges) return;
            shown.sharedMesh = dunes ? sand : grid;
            Shader.SetGlobalVector(Bands, dunes ? new Vector4(96, 160) : new Vector4(48, 128));
            static float Phase(double d) => (float)(d - Math.Floor(d / Coarsest) * Coarsest);
            // Move the grid and its culling bounds together. Snapping each
            // ring in planet coordinates keeps rock stationary as we walk.
            Shader.SetGlobalVector(Focus, new Vector4(Phase(east + observer.x), Phase(north + observer.z), height));
            root.SetPositionAndRotation(inverse * new Vector3(observer.x, -height, observer.z), inverse);
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Focus, Vector4.zero);
            relief.Dispose();
            Object.Destroy(surface);
            Object.Destroy(grid);
            Object.Destroy(sand);
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
