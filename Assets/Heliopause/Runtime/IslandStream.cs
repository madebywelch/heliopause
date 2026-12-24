using UnityEngine;
using UnityEngine.Experimental.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A sliding grid of reusable, local-space basalt meshes. Water-only cells
    // cache their coordinates too, so empty ocean incurs no recurring mesh work.
    sealed class IslandStream
    {
        const int RadiusInCells = 3, Width = RadiusInCells * 2 + 1;
        const int Quads = 32, Stride = Quads + 1, Side = Quads * Spacing;
        const int Padded = Stride + 2, AtlasSize = Stride * Width;
        static readonly int FloorAtlas = Shader.PropertyToID("_FloorAtlas");
        static readonly int FloorOrigin = Shader.PropertyToID("_FloorOrigin");

        sealed class Cell
        {
            public int x = int.MinValue, z, world;
            public uint seed;
            public Mesh mesh, outcrops;
            public MeshCollider collider, rock;
            public bool land;
        }
        readonly Cell[] cells = new Cell[Width * Width];
        readonly Vector3[] points = new Vector3[Stride * Stride];
        readonly Vector3[] normals = new Vector3[Stride * Stride];
        readonly Color32[] colors = new Color32[Stride * Stride];
        readonly float[] heights = new float[Padded * Padded];
        readonly ShoreBuilder.Geometry fractures;
        readonly Texture2D floor;
        readonly float[] atlas = new float[AtlasSize * AtlasSize];
        readonly int[] indices = new int[6 * Quads * Quads];
        readonly Material basalt;
        readonly Transform root;
        readonly RegionalTerrain region;

        public IslandStream(Material material)
        {
            basalt = material;
            region = new RegionalTerrain(material);
            fractures = new ShoreBuilder.Geometry(Ground, streamed: true);
            floor = new Texture2D(AtlasSize, AtlasSize, GraphicsFormat.R32_SFloat, TextureCreationFlags.None)
            {
                name = "Coastal bathymetry", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            System.Array.Fill(atlas, -100f);
            Shader.SetGlobalTexture(FloorAtlas, floor);
            root = new GameObject("Volcanic islands").transform;
            FloorProbe = Probe;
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
        static int AtlasSlot(int x, int z) => Slot(x) * Stride + Slot(z) * Stride * AtlasSize;

        // Query only published data from the current world. A gap during
        // prefetch or a world handover falls back to the analytical sampler.
        bool Probe(double east, double north, out float ground)
        {
            ground = 0;
            if (!double.IsFinite(east) || !double.IsFinite(north)) return false;
            int x = (int)System.Math.Floor(east / Side), z = (int)System.Math.Floor(north / Side);
            var cell = cells[Slot(z) * Width + Slot(x)];
            if (cell.x != x || cell.z != z || cell.world != World || cell.seed != Seed(World)) return false;
            float u = (float)((east - x * (double)Side) / Spacing);
            float v = (float)((north - z * (double)Side) / Spacing);
            int i = Mathf.Min((int)u, Quads - 1), j = Mathf.Min((int)v, Quads - 1);
            int n = AtlasSlot(x, z) + j * AtlasSize + i;
            ground = Triangle(atlas, n, AtlasSize, u - i, v - j);
            return true;
        }

        static float Triangle(float[] field, int n, int stride, float u, float v)
        {
            float right = field[n + 1], top = field[n + stride];
            return u + v <= 1
                ? field[n] * (1 - u - v) + u * right + v * top
                : field[n + stride + 1] * (u + v - 1) + (1 - u) * top + (1 - v) * right;
        }

        public void Update(double east, double north, float altitude, Quaternion inverse, Vector3 velocity)
        {
            region.Update(east, north, altitude, inverse);
            bool active = altitude < 640;
            if (root.gameObject.activeSelf != active) root.gameObject.SetActive(active);
            // Start the approach before the surface emerges from the cloud.
            if (!active && (altitude >= 2500 || velocity.y >= 0)) return;
            root.SetPositionAndRotation(inverse * (Vector3.down * altitude), inverse);
            int x = (int)System.Math.Floor(east / Side), z = (int)System.Math.Floor(north / Side);
            var offset = new Vector2((float)(east - x * (double)Side), (float)(north - z * (double)Side));
            Shader.SetGlobalVector(FloorOrigin, new Vector4(offset.x, offset.y, 1 + Slot(x), 1 + Slot(z)));

            // Keep landing contact immediate, even on an intersection of four
            // cells. Spend the remaining budget nearest the projected track.
            var lead = Vector2.ClampMagnitude(new Vector2(velocity.x, velocity.z) * .8f, Side * 1.5f);
            uint seed = Seed(World);
            int remaining = 2;
            var first = (cell: (Cell)null, i: 0, j: 0, distance: float.MaxValue);
            var second = first;
            for (int dz = -RadiusInCells; dz <= RadiusInCells; dz++)
            for (int dx = -RadiusInCells; dx <= RadiusInCells; dx++)
            {
                int i = x + dx, j = z + dz;
                var cell = cells[Slot(j) * Width + Slot(i)];
                var delta = new Vector2(dx * Side, dz * Side) - offset;
                if (cell.world != World || cell.seed != seed || cell.x != i || cell.z != j)
                {
                    if (cell.land) cell.collider.gameObject.SetActive(false);
                    if (cell.x != int.MinValue)
                    {
                        // Do not draw the previous coast in a reused slot while
                        // a newly visible tile waits for its streaming budget.
                        int start = AtlasSlot(i, j);
                        for (int row = 0; row < Stride; row++)
                            System.Array.Fill(atlas, -100f, start + row * AtlasSize, Stride);
                    }
                    cell.x = int.MinValue;
                    cell.land = false;
                    const int margin = 18;
                    if (altitude > 180 || delta.x > margin || delta.y > margin
                        || delta.x < -Side - margin || delta.y < -Side - margin)
                    {
                        float d = (delta + Vector2.one * (Side * .5f) - lead).sqrMagnitude;
                        if (d < first.distance)
                        {
                            second = first;
                            first = (cell, i, j, d);
                        }
                        else if (d < second.distance) second = (cell, i, j, d);
                        continue;
                    }
                    Build(cell, i, j);
                    remaining--;
                }
                if (cell.land) cell.collider.transform.localPosition = new Vector3(delta.x, 0, delta.y);
            }

            void Prepare(Cell cell, int i, int j)
            {
                if (cell == null || remaining <= 0) return;
                Build(cell, i, j);
                remaining--;
                if (cell.land) cell.collider.transform.localPosition =
                    new Vector3((i - x) * Side - offset.x, 0, (j - z) * Side - offset.y);
            }
            Prepare(first.cell, first.i, first.j);
            Prepare(second.cell, second.i, second.j);
            if (remaining < 2)
            {
                floor.SetPixelData(atlas, 0);
                floor.Apply(false);
            }
        }

        void Build(Cell cell, int x, int z)
        {
            cell.x = x;
            cell.z = z;
            cell.world = World;
            cell.seed = Seed(World);
            int slot = AtlasSlot(x, z);
            float highest = float.MinValue;
            for (int j = 0; j < Padded; j++)
            for (int i = 0; i < Padded; i++)
            {
                double east = x * (double)Side + (i - 1) * Spacing;
                double north = z * (double)Side + (j - 1) * Spacing;
                float y = Height(east, north);
                heights[j * Padded + i] = y;
                highest = Mathf.Max(highest, y);
                if (i <= 0 || j <= 0 || i > Stride || j > Stride) continue;
                // The breakers sample this ring of neighbouring tiles directly.
                // Include the survey island in the depth map, without spawning a
                // second copy of its separately generated collision geometry.
                bool shelf = World == 0 && east * east + north * north < ShelfRadius * ShelfRadius;
                atlas[slot + (j - 1) * AtlasSize + i - 1] = shelf
                    ? ShoreBuilder.SurfaceHeight((float)east, (float)north) : y;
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
                int k = j * Stride + i, n = (j + 1) * Padded + i + 1;
                float y = heights[n];
                var normal = new Vector3(heights[n - 1] - heights[n + 1], 2 * Spacing,
                    heights[n - Padded] - heights[n + Padded]).normalized;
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
            Outcrops(cell);
            cell.collider.gameObject.SetActive(true);
            cell.land = true;
        }

        // Use the exact diagonal of the just-built collider for every rock
        // root. The padded rim supports fractures that overhang a cell edge.
        float Ground(float x, float z)
        {
            float u = Mathf.Clamp(x / Spacing + 1, 0, Padded - 1);
            float v = Mathf.Clamp(z / Spacing + 1, 0, Padded - 1);
            int i = Mathf.Min((int)u, Padded - 2), j = Mathf.Min((int)v, Padded - 2);
            return Triangle(heights, j * Padded + i, Padded, u - i, v - j);
        }

        void Outcrops(Cell cell)
        {
            fractures.Clear();
            var random = new System.Random(unchecked((int)SiteSeed(World, cell.x, cell.z)));
            float Unit() => (float)random.NextDouble();
            var geology = Geology(World);
            var province = Province((cell.x + .5) * Side, (cell.z + .5) * Side);
            // Wind and brine bury all but the most exposed fragments. The
            // walls of volcanic valleys reveal resistant vertical joints.
            bool sediment = province is Landform.SaltFlats or Landform.Dunes;
            bool columns = province is Landform.Calderas or Landform.Rifts;
            bool bedding = province == Landform.Folds;
            bool ejecta = province == Landform.ImpactBasins;
            // Waves undermine shallow slopes. Exposed ledges shed fragments
            // along the regional bedding. Leave smooth terraces clear to land.
            const int vertexBudget = 4500;
            for (int i = 0; i < 120 && fractures.Count < vertexBudget; i++)
            {
                float x = Side * Unit(), z = Side * Unit();
                float h = Ground(x, z);
                if (h < -1.3f) continue;
                float dx = Ground(x + 1, z) - Ground(x - 1, z);
                float dz = Ground(x, z + 1) - Ground(x, z - 1);
                float grade = .5f * Mathf.Sqrt(dx * dx + dz * dz);
                float shore = 1 - Mathf.Clamp01(Mathf.Abs(h) / 6);
                if (grade > .3f || (grade < .06f && shore < .1f)) continue;
                var p = Point((cell.x * Side + x) / Radius, (cell.z * Side + z) / Radius);
                float joint = Noise(RotateBand(p) * .023f);
                if (joint + .32f * shore + .45f * grade < (sediment ? .98f : .64f)) continue;
                float yaw = Mathf.Atan2(-dx, dz) + (ejecta ? 3.1f : .35f) * (Unit() - .5f);
                float size = .8f + (joint + .21f * shore) * (.85f + 1.66f * Unit());
                if (sediment) size *= .47f;
                float edge = Mathf.Min(Mathf.Min(x, Side - x), Mathf.Min(z, Side - z));
                size = Mathf.Min(size, .66f * (Spacing + edge));
                float rise = size * (1.07f - .57f * geology.z) * (.6f + Unit());
                rise *= columns ? 1.35f : bedding || sediment ? .43f : 1;
                if (!bedding && !sediment && joint > .76f && Unit() < (columns ? .48f : .18f))
                {
                    var centre = new Vector3(x, h - rise * .24f, z);
                    fractures.Stack(random, centre, size * .63f, rise * 1.8f, yaw);
                    continue;
                }

                // Split the ledge into a low fan of overlapping beds, with
                // individually grounded fragments along its exposed toe.
                float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
                for (int k = 0; k < 4; k++)
                {
                    float along = k == 0 ? 0 : size * (2.7f * Unit() - 1.35f);
                    float down = k == 0 ? 0 : size * (.42f + Unit() * .47f);
                    float px = x + c * along - s * down, pz = z + s * along + c * down;
                    if (px < 0 || px > Side || pz < 0 || pz > Side) continue;
                    float radius = k == 0 ? size : size * (.17f + .41f * Unit());
                    float height = rise * (k == 0 ? 1 : .2f + .34f * Unit());
                    var basePoint = new Vector3(px, Ground(px, pz) - height * .21f, pz);
                    float breadth = (bedding ? .19f : ejecta ? .65f : .34f) + .33f * Unit();
                    fractures.Rock(random, basePoint, radius, radius * breadth, height,
                        yaw + .38f * (Unit() - .5f), k == 0 ? 10 : 7);
                }
            }
            if (fractures.Count == 0)
            {
                if (cell.rock) cell.rock.gameObject.SetActive(false);
                return;
            }
            if (!cell.rock)
            {
                var rocks = new GameObject("Fractured basalt");
                rocks.transform.SetParent(cell.collider.transform, false);
                cell.outcrops = new Mesh { name = "Exposed beds" };
                rocks.AddComponent<MeshFilter>().sharedMesh = cell.outcrops;
                rocks.AddComponent<MeshRenderer>().sharedMaterial = basalt;
                cell.rock = rocks.AddComponent<MeshCollider>();
            }
            cell.rock.sharedMesh = null;
            fractures.Fill(cell.outcrops);
            cell.rock.sharedMesh = cell.outcrops;
            cell.rock.gameObject.SetActive(true);
        }

        public void Dispose()
        {
            region.Dispose();
            if (FloorProbe == Probe) FloorProbe = null;
            Shader.SetGlobalTexture(FloorAtlas, null);
            Shader.SetGlobalVector(FloorOrigin, Vector4.zero);
            Object.Destroy(floor);
            foreach (var cell in cells)
            {
                if (cell.mesh) Object.Destroy(cell.mesh);
                if (cell.outcrops) Object.Destroy(cell.outcrops);
            }
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
