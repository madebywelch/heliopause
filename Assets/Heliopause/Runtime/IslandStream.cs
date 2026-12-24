using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A sliding grid of reusable, local-space basalt meshes. Water-only cells
    // cache their coordinates too, so empty ocean incurs no recurring mesh work.
    sealed class IslandStream
    {
        const int RadiusInCells = 3, Width = RadiusInCells * 2 + 1;
        const int Quads = 32, Stride = Quads + 1, Side = Quads * Spacing;
        sealed class Cell
        {
            public int x = int.MinValue, z, world;
            public Mesh mesh;
            public MeshCollider collider;
            public bool land;
        }
        readonly Cell[] cells = new Cell[Width * Width];
        readonly Vector3[] points = new Vector3[Stride * Stride];
        readonly Vector3[] normals = new Vector3[Stride * Stride];
        readonly Color32[] colors = new Color32[Stride * Stride];
        readonly float[] heights = new float[(Stride + 2) * (Stride + 2)];
        readonly int[] indices = new int[6 * Quads * Quads];
        readonly Material basalt;
        readonly Transform root;

        public IslandStream(Material material)
        {
            basalt = material;
            root = new GameObject("Volcanic islands").transform;
            for (int i = 0; i < cells.Length; i++) cells[i] = new Cell();
            int k = 0;
            for (int j = 0; j < Quads; j++)
            for (int i = 0; i < Quads; i++)
            {
                int a = j * Stride + i;
                indices[k++] = a;
                indices[k++] = a + Stride;
                indices[k++] = a + 1;
                indices[k++] = a + 1;
                indices[k++] = a + Stride;
                indices[k++] = a + Stride + 1;
            }
        }

        static int Slot(int i) => (i % Width + Width) % Width;

        public void Update(double east, double north, float altitude, Quaternion inverse)
        {
            bool active = altitude < 640;
            if (root.gameObject.activeSelf != active) root.gameObject.SetActive(active);
            if (!active) return;
            root.SetPositionAndRotation(inverse * (Vector3.down * altitude), inverse);
            int x = (int)System.Math.Floor(east / Side), z = (int)System.Math.Floor(north / Side);
            // Never delay the contact cell. Load distant rings under the marine haze.
            int budget = 2;
            for (int ring = 0; ring <= RadiusInCells; ring++)
            for (int dz = -ring; dz <= ring; dz++)
            for (int dx = -ring; dx <= ring; dx++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;
                int i = x + dx, j = z + dz;
                var cell = cells[Slot(j) * Width + Slot(i)];
                if (cell.world != World || cell.x != i || cell.z != j)
                {
                    if (cell.land) cell.collider.gameObject.SetActive(false);
                    cell.land = false;
                    if (budget <= 0 && ring != 0) continue;
                    Build(cell, i, j);
                    budget--;
                }
                if (cell.land)
                    cell.collider.transform.localPosition = new Vector3((float)(i * (double)Side - east),
                        0, (float)(j * (double)Side - north));
            }
        }

        void Build(Cell cell, int x, int z)
        {
            cell.x = x;
            cell.z = z;
            cell.world = World;
            const int padded = Stride + 2;
            float highest = float.MinValue;
            for (int j = 0; j < padded; j++)
            for (int i = 0; i < padded; i++)
            {
                float y = Sample(x * (double)Side + (i - 1) * Spacing, z * (double)Side + (j - 1) * Spacing);
                heights[j * padded + i] = y;
                highest = Mathf.Max(highest, y);
            }
            if (highest < -2) return;
            if (!cell.mesh)
            {
                var island = new GameObject("Ocean island");
                island.transform.SetParent(root, false);
                cell.mesh = new Mesh { name = "Island surface" };
                island.AddComponent<MeshFilter>().sharedMesh = cell.mesh;
                island.AddComponent<MeshRenderer>().sharedMaterial = basalt;
                cell.collider = island.AddComponent<MeshCollider>();
            }
            // The extra border provides matching normals across independently loaded edges.
            for (int j = 0; j < Stride; j++)
            for (int i = 0; i < Stride; i++)
            {
                int k = j * Stride + i, n = (j + 1) * padded + i + 1;
                float y = heights[n];
                var normal = new Vector3(heights[n - 1] - heights[n + 1], 2 * Spacing,
                    heights[n - padded] - heights[n + padded]).normalized;
                points[k] = new Vector3(i * Spacing, y, j * Spacing);
                normals[k] = normal;
                colors[k] = new Color(.57f + normal.y * .35f, .20f + .38f * Mathf.Clamp01(.6f - y), 1);
            }
            cell.collider.sharedMesh = null;
            cell.mesh.vertices = points;
            cell.mesh.normals = normals;
            cell.mesh.colors32 = colors;
            cell.mesh.triangles = indices;
            cell.collider.sharedMesh = cell.mesh;
            cell.collider.gameObject.SetActive(true);
            cell.land = true;
        }

        public void Dispose()
        {
            foreach (var cell in cells) if (cell.mesh) Object.Destroy(cell.mesh);
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
