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
        readonly Material surface, distantStone;
        readonly Transform root, escarpment;
        readonly MeshFilter[] ridges, copies;
        readonly Vector3 datum;
        readonly Texture2D turf;
        static readonly int ShelfTurf = Shader.PropertyToID("_ShelfTurf");

        // The landing shelf is a non-uniform square lattice. Filter its
        // actual vertex cover into a map so the grass stays put as individual
        // blades disappear. This reads the mesh once, without reclassifying soil.
        static Texture2D ShelfCover(Mesh mesh)
        {
            const int size = 256;
            var cover = new System.Collections.Generic.List<Vector4>(mesh.vertexCount);
            mesh.GetUVs(1, cover);
            var points = mesh.vertices;
            int width = Mathf.RoundToInt(Mathf.Sqrt(points.Length));
            if (width<2 || width*width!=points.Length || cover.Count!=points.Length) return null;
            var map = new Texture2D(size, size, TextureFormat.R8, true, true)
            {
                name = "Survey shelf turf", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            var pixels = map.GetPixelData<byte>(0);
            var index = new int[size];
            var fraction = new float[size];
            int cell = 0;
            for (int i = 0; i < size; i++)
            {
                float x = ((i+.5f)/size*2-1)*OceanWorld.ShelfRadius;
                while (cell<width-2 && points[cell+1].x<x) cell++;
                index[i] = cell;
                fraction[i] = Mathf.InverseLerp(points[cell].x, points[cell+1].x, x);
            }
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                int a = index[i]+width*index[j], b = a+width;
                float turf0 = Mathf.Lerp(cover[a].x, cover[a+1].x, fraction[i]);
                float turf1 = Mathf.Lerp(cover[b].x, cover[b+1].x, fraction[i]);
                float grass = Mathf.Lerp(turf0, turf1, fraction[j]);
                pixels[i+size*j] = (byte)(255*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.078f,.48f,grass)));
            }
            map.Apply(true, true);
            return map;
        }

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

        public RegionalTerrain(Material rock, Transform shelf, Vector3 seaOrigin)
        {
            root = new GameObject("Regional topography").transform;
            surface = new Material(rock) { name = "Regional rock", renderQueue = 2501 };
            surface.SetInt("_RockSource", (int)BlendMode.SrcAlpha);
            surface.SetInt("_RockDest", (int)BlendMode.OneMinusSrcAlpha);
            surface.SetShaderPassEnabled("DepthOnly", false);
            // Borrow just the generated escarpment meshes. The large shelf,
            // gravel and all physics remain owned by the landing site.
            datum = seaOrigin;
            var bed = shelf.Find("Tide pools").GetComponent<MeshFilter>().sharedMesh;
            if (bed) turf = ShelfCover(bed);
            Shader.SetGlobalTexture(ShelfTurf, turf ? turf : Texture2D.blackTexture);
            ridges = new[] { shelf.Find("Lava benches").GetComponent<MeshFilter>(),
                shelf.Find("Fractured basalt").GetComponent<MeshFilter>() };
            distantStone = new Material(surface) { name = "Distant survey escarpment", renderQueue = 2502 };
            distantStone.SetFloat("_ShelfProxy", 1);
            escarpment = new GameObject("Distant headland").transform;
            escarpment.SetParent(root, false);
            copies = new MeshFilter[ridges.Length];
            for (int i = 0; i < ridges.Length; i++)
            {
                var layer = new GameObject("Basalt silhouette");
                layer.transform.SetParent(escarpment, false);
                copies[i] = layer.AddComponent<MeshFilter>();
                var ridge = layer.AddComponent<MeshRenderer>();
                ridge.sharedMaterial = distantStone;
                ridge.shadowCastingMode = ShadowCastingMode.Off;
                ridge.receiveShadows = false;
                ridge.lightProbeUsage = LightProbeUsage.Off;
            }
            escarpment.gameObject.SetActive(false);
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
            var site = OceanWorld.Point(east / OceanWorld.Radius, north / OceanWorld.Radius);
            var anchor = datum - new Vector3(site.x, height, site.z);
            float range = (anchor - observer).sqrMagnitude;
            bool nearSite = OceanWorld.World == 0 && site.sqrMagnitude < 3600 * 3600 &&
                range >= 300 * 300 && range < 3500 * 3500;
            if (escarpment.gameObject.activeSelf != nearSite) escarpment.gameObject.SetActive(nearSite);
            if (!nearSite) return;
            escarpment.localPosition = anchor - new Vector3(observer.x, -height, observer.z);
            for (int i = 0; i < copies.Length; i++)
                if (copies[i].sharedMesh != ridges[i].sharedMesh) copies[i].sharedMesh = ridges[i].sharedMesh;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Focus, Vector4.zero);
            Shader.SetGlobalTexture(ShelfTurf, null);
            if (turf) Object.Destroy(turf);
            Object.Destroy(distantStone);
            Object.Destroy(surface);
            Object.Destroy(grid);
            if (root) Object.Destroy(root.gameObject);
        }
    }
}
