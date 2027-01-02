using System;
using System.Collections.Generic;
using Heliopause;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
#if UNITY_EDITOR
using UnityEditor;
#endif

[Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
public static partial class ShoreBuilder
{
    public static readonly Vector2 Stair = new(4f, -3.32f);
    const float DeckGround = -1.096f;

    static Shelf sampled;
    static uint sampledSeed;

    static Shelf LandingShelf
    {
        get
        {
            uint seed = OceanWorld.Seed(0);
            if (sampled == null || sampledSeed != seed)
            {
                sampled = new Shelf(seed);
                sampledSeed = seed;
            }
            return sampled;
        }
    }

    internal static float SurfaceHeight(float x, float z) => LandingShelf.Ground(x, z);
    internal static Vector2 LandingPath => LandingShelf.route;

    public static Vector3 RecorderPosition => Recorder(OceanWorld.Seed(0));

    public static Vector3 Recorder(uint seed)
    {
        // Sample the sheltered arc within walking distance of the starboard steps.
        var site = new System.Random(unchecked((int)(seed ^ 0x7a51153du)));
        float angle = Lerp(-.72f, .78f, (float)site.NextDouble());
        float reach = Lerp(12.5f, 17.8f, (float)site.NextDouble());
        return new Vector3(reach * Cos(angle), DeckGround, reach * Sin(angle));
    }

#if UNITY_EDITOR
    const string Root = "Assets/Heliopause/Shore/";

    public static OpenOcean BuildOcean(Transform parent)
    {
        var water = new Geometry();
        // A fine grid at the hull falls off to a coarse horizon in every direction.
        float Distance(float t) => 21 * t + 475 * Pow(t, 5);
        water.Grid(256, 256, (u, v) => new Vector3(Distance(2 * u - 1), 0, Distance(2 * v - 1)), false);
        var ocean = WaterGrid(parent, water);
        ocean.transform.localPosition = Vector3.down * OpenOcean.Draft;
        var controller = ocean.AddComponent<OpenOcean>();
        var spray = new GameObject("Spindrift");
        spray.transform.SetParent(ocean.transform, false);
        var particles = controller.spray = spray.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = .85f;
        main.maxParticles = 300;
        var emission = particles.emission;
        emission.enabled = false;
        var shape = particles.shape;
        shape.enabled = false;
        var fade = new Gradient();
        fade.alphaKeys = new[] { new GradientAlphaKey(1, .20f), new GradientAlphaKey(0, 1) };
        var tint = particles.colorOverLifetime;
        tint.enabled = true;
        tint.color = fade;
        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = MaterialAsset("Spray", "Spray");
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return controller;
    }

    static GameObject WaterGrid(Transform parent, Geometry water)
    {
        const string name = "Open ocean";
        string path = Root + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            mesh = new Mesh { name = name };
            AssetDatabase.CreateAsset(mesh, path);
        }
        water.Fill(mesh);
        // Wave crests and drive depressions displace the flat grid in the shader.
        var bounds = mesh.bounds;
        bounds.Expand(new Vector3(0, 12, 0));
        mesh.bounds = bounds;
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        var ocean = new GameObject(name);
        ocean.transform.SetParent(parent, false);
        ocean.AddComponent<MeshFilter>().sharedMesh = mesh;
        ocean.AddComponent<MeshRenderer>().sharedMaterial = MaterialAsset(name, "Breakers");
        return ocean;
    }

    public static void Build(Transform parent)
    {
        var coast = new GameObject("Basalt shelf").transform;
        coast.SetParent(parent, false);
        var stone = Stone();
        foreach (var name in new[] { "Tide pools", "Lava benches", "Fractured basalt", "Scree" })
        {
            var layer = new GameObject(name);
            layer.transform.SetParent(coast, false);
            layer.AddComponent<MeshFilter>();
            layer.AddComponent<MeshRenderer>().sharedMaterial = stone;
            if (name != "Scree") layer.AddComponent<MeshCollider>();
        }
        coast.gameObject.AddComponent<BasaltShelf>();
    }

    public static Material MaterialAsset(string name, string shaderName)
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Root + shaderName + ".shader");
        if (!shader) throw new InvalidOperationException("Import " + shaderName + ".shader before building the shore.");
        string path = Root + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    static Material Stone()
    {
        var material = MaterialAsset("Basalt", "Basalt");
        void Map(string field, string file, bool srgb)
        {
            string asset = Root + file + ".jpg";
            if (AssetImporter.GetAtPath(asset) is not TextureImporter importer)
                throw new InvalidOperationException("Missing shore texture " + asset);
            if (importer.sRGBTexture != srgb || importer.anisoLevel != 4)
            {
                importer.sRGBTexture = srgb;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }
            material.SetTexture(field, AssetDatabase.LoadAssetAtPath<Texture2D>(asset));
        }
        Map("_BaseMap", "seaside_rock_diff_2k", true);
        Map("_Micro", "seaside_rock_nor_gl_2k", false);
        Map("_Height", "rocks_ground_01_disp_1k", false);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }
#endif

    // Short-range geology around the survey landing. All distances are metres
    // in the same rotating tangent frame as the far terrain and the sea.
    sealed class Shelf
    {
        public readonly Vector2 route;
        readonly float offsetX, offsetZ, coastAngle, shore, grade;
        readonly System.Random random;
        float Range(float low, float high) => Lerp(low, high, (float)random.NextDouble());

        public Shelf(uint seed)
        {
            var target = Recorder(seed);
            route = new Vector2(target.x, target.z) - Stair;
            random = new System.Random(unchecked((int)seed));
            offsetX = Range(-187, 187);
            offsetZ = Range(-187, 187);
            coastAngle = Range(-.4f,.4f);
            shore = Range(23, 33);
            grade = Range(.73f, 1.17f);
        }

        // Smooth lattice noise. Sample in site coordinates so changing the mesh
        // density never changes where a feature is grounded.
        float Noise(float x, float z, float scale) =>
            OceanWorld.Noise(new Vector3(offsetX + x * scale, offsetZ + z * scale, 0));

        // Erosion leaves a broad, low shelf between the vessel and the beacon.
        float Clearance(float x, float z)
        {
            var offset = new Vector2(x, z) - Stair;
            var nearest = route * Clamp01(Vector2.Dot(offset, route) / route.sqrMagnitude);
            float approach = (offset - nearest).magnitude - 1.6f;
            float pad = new Vector2(x, (z + .55f) * .55f).magnitude - 5.9f;
            return Min(approach, pad);
        }

        public float Ground(float x, float z)
        {
            float weight = SmoothStep(0, 1, Clearance(x, z) * .33f);
            if (weight <= 0) return DeckGround;
            float across = x + z * coastAngle;
            float bend = (Noise(x, z, .037f) - .5f) * 13 + (Noise(z, x, .14f) - .5f) * 2;
            float relief = (Noise(x, z, .12f) - .5f) * .55f + (Noise(x, z, .39f) - .5f) * .14f
                          + (Noise(x, z, 1.4f) - .5f) * .052f;
            float inland = SmoothStep(0, 1, InverseLerp(-8, -72, across + bend));
            float escarpment = inland * grade * (11 + Noise(z, x, .017f) * 29 + Noise(x, z, .08f) * 6);
            // Intersecting faults cut gullies across the broad slope.
            float gullies = Abs(Noise(x - 2 * bend, 2 * z + bend, .056f) - .47f);
            escarpment += inland * (7 * (gullies - .16f) - 1.2f * (1 - SmoothStep(0, 1, 11 * gullies)));
            // Thin tilted lava beds erode together along the source flow.
            float bed = escarpment * .55f + z * .051f + Noise(x, z, .13f);
            escarpment += inland * (SmoothStep(0, 1, (bed - Floor(bed) - .4f) * 5) - (bed - Floor(bed))) * 1.65f;
            float subtidal = Max(0, across - shore + bend) * (.25f + .19f * Noise(x, z, .15f));
            float rim = Sqrt(x*x + z*z) + 25 * (Noise(x, z, .021f) - .5f);
            float height = DeckGround + weight * (relief + escarpment - subtidal);
            return Lerp(height, -9, SmoothStep(0, 1, InverseLerp(83, 131, rim)));
        }

        public Geometry Terrain()
        {
            var terrain = new Geometry();
            // Increase tessellation close to the player without stitching seams.
            float Axis(float f)
            {
                float t = 2 * f - 1;
                return 36 * t + 110 * t * t * t * t * t;
            }
            terrain.Grid(312, 312, (u,v) =>
            {
                float x = Axis(u), z = Axis(v);
                return new Vector3(x, Ground(x, z), z);
            }, true);
            return terrain;
        }

        public void Fractures(Geometry benches, Geometry cliffs)
        {
            // A fractured dyke runs inland from the exposed headland.
            // Its retreat follows the coast angle and the local fault strike.
            float distance = Range(21.7f, 34);
            float strike = coastAngle + Range(-.39f, .39f);
            float step = Range(4.75f, 7.1f);
            float crest = Range(8.8f, 12.6f);
            for (int i = 0; i < 10; i++)
            {
                float x = distance * coastAngle - i * step + Range(-1.3f, 1.3f);
                float z = distance + strike * x + Range(-.55f, .55f);
                float radius = Range(1.68f, 3.3f);
                if (Clearance(x,z) < radius*1.6f) continue;
                float h = crest * Range(.43f, 1.11f);
                benches.Stack(random, new(x, Ground(x,z) - .65f, z), radius, h, strike);
            }

            // Broken remnants concentrate on elevated strata and the exposed
            // ends of the island. Reject deep-water and steep unsupported roots.
            for (int i = 0; i < 330; i++)
            {
                float x = Range(-105, 65), z = Range(-106, 106);
                float r = Range(.69f, 3.6f);
                if ((x > -35 && Abs(z) < 40) || Clearance(x,z) < r * 2) continue;
                float y = Ground(x, z);
                if (y < -2.2f || !Stable(x, z, r, .68f)) continue;
                float fault = Noise(x + z * coastAngle, z * .55f, .079f);
                if (fault < .32f) continue;
                float h = (.63f + r * 3.25f) * (.52f + fault);
                var root = new Vector3(x, y - h * .22f, z);
                if (r > 2.4f && fault > .58f)
                    cliffs.Stack(random, root, r, h, coastAngle);
                else
                    cliffs.Rock(random, root, r, r * Range(.62f,1.13f), h, coastAngle, 11);
            }
        }

        // Loose rock collects at the foot of a slope. Test the footprint, not
        // just the centre, to reject stones astride a ledge or a drainage cut.
        bool Stable(float x, float z, float r, float grade)
        {
            float d = Max(.55f,r);
            float left = Ground(x - d,z), right = Ground(x + d,z);
            float back = Ground(x,z - d), front = Ground(x,z + d);
            float range = Max(Max(left,right),Max(back,front)) - Min(Min(left,right),Min(back,front));
            return range < 2 * d * grade;
        }

        public void Talus(Geometry benches, Geometry gravel)
        {
            for (int i = 0; i < 1320; i++)
            {
                float x = Range(-42, 36), z = Range(-40, 40);
                float r = .14f + 1.9f * Pow(Range(0, 1), 4);
                if (Clearance(x, z) < r * 1.72f) continue;
                float y = Ground(x, z);
                if (y < -2.1f || y > .32f || !Stable(x, z, r, .24f) || Noise(x,z,.22f) < .31f) continue;
                float h = r * Range(.14f, .53f);
                var layer = h > .14f ? benches : gravel;
                layer.Rock(random, new(x, y - h * .19f, z), r, r * Range(.46f, 1.12f),
                    h, coastAngle + Range(-.52f, .38f), 10);
            }
            for (int i = 0; i < 250; i++)
            {
                float centerX = Range(-24, 24), centerZ = Range(-26, 26);
                for (int chip = 0; chip < 7; chip++)
                {
                    float x = centerX + Range(-1, 1), z = centerZ + Range(-.53f, .53f);
                    if (Clearance(x, z) < .4f || Ground(x, z) > .13f || !Stable(x, z, .2f, .20f)) continue;
                    float r = Range(.045f, .2f);
                    gravel.Rock(random, new(x, Ground(x, z) - .009f, z), r, r * .53f,
                        r * .38f, coastAngle + Range(-.75f, .75f), 6);
                }
            }
        }
    }

    internal static void Generate(Transform coast, uint seed)
    {
        var site = new Shelf(seed);
        var terrain = site.Terrain();
        var benches = new Geometry(terrain.Bed);
        var cliffs = new Geometry(terrain.Bed);
        var scree = new Geometry(terrain.Bed);
        site.Fractures(benches, cliffs);
        site.Talus(benches, scree);
        void Install(string name, Geometry geometry)
        {
            var layer = coast.Find(name);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            geometry.Fill(mesh, geometry == terrain);
            layer.GetComponent<MeshFilter>().sharedMesh = mesh;
            if (layer.TryGetComponent<MeshCollider>(out var collider))
                collider.sharedMesh = mesh;
        }
        Install("Tide pools", terrain);
        Install("Lava benches", benches);
        Install("Fractured basalt", cliffs);
        Install("Scree", scree);
    }

    internal sealed partial class Geometry
    {
        readonly Func<float, float, float> ground;
        readonly bool streamed;
        public Geometry(Func<float, float, float> ground = null, bool streamed = false)
        {
            this.ground = ground;
            this.streamed = streamed;
        }

        public int Count => vertices.Count;

        public void Clear()
        {
            folded = false;
            vertices.Clear();
            weather.Clear();
            indices.Clear();
            tags.Clear();
        }

        readonly List<Vector3> vertices = new();
        readonly List<Color32> weather = new();
        readonly List<int> indices = new();

        void Add(Vector3 point, float shade, float wetness)
        {
            vertices.Add(point);
            // The alpha tells the shader a loose rock from the ground it lies on.
            weather.Add(new Color(shade, wetness, streamed ? 1 : 0, streamed ? .75f : 1));
            tags.Add(default);
        }

        void Quad(int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(c); indices.Add(d); indices.Add(a);
        }

        int stride;

        // Use the triangles under the rock, not the continuous source field.
        // On a coarse, steep slope the difference can exceed half a metre.
        public float Bed(float x, float z)
        {
            int Cell(float p, int step, int axis, int size)
            {
                int lo = 0, hi = size - 1;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;
                    if (vertices[mid * step][axis] < p) lo = mid;
                    else hi = mid;
                }
                return lo;
            }
            int i = Cell(x, 1, 0, stride) + stride * Cell(z, stride, 2, vertices.Count / stride);
            var a = vertices[i];
            var b = vertices[i + stride];
            var c = vertices[i + stride + 1];
            var d = vertices[i + 1];
            float u = InverseLerp(a.x, d.x, x);
            float v = InverseLerp(a.z, b.z, z);
            return v >= u ? a.y*(1-v) + b.y*(v-u) + c.y*u
                          : a.y*(1-u) + c.y*v + d.y*(u-v);
        }

        public void Grid(int nx, int nz, Func<float, float, Vector3> point, bool terrain)
        {
            stride = nx + 1;
            for (int z = 0; z <= nz; z++)
                for (int x = 0; x <= nx; x++)
                {
                    var p = point((float)x / nx, (float)z / nz);
                    float puddle = terrain
                        ? .46f + (DeckGround - p.y) * 1.15f
                        : 0;
                    Add(p, 1, puddle);
                    if (x == 0 || z == 0) continue;
                    int k = vertices.Count - 1;
                    Quad(k - nx - 2, k - 1, k, k - nx - 1);
                }
        }

        public void Stack(System.Random random, Vector3 origin, float radius, float height, float yaw, float tone = 1)
        {
            float Sample() => (float)random.NextDouble();
            Rock(random, origin, radius * .72f, radius * .68f, height, yaw, 12, tone);
            float slope = Sample() * 2 * PI;
            for (int ring = 1; ring <= 2; ring++)
            {
                int count = 6 * ring;
                for (int i = 0; i < count; i++)
                {
                    float a = (i + .2f * Sample()) * 2 * PI / count + yaw;
                    float r = radius * (ring * .56f + .15f * Sample());
                    var point = origin + new Vector3(Cos(a) * r, 0, Sin(a) * r * .82f);
                    float width = radius * Lerp(.24f, .37f, Sample());
                    float crown = (ring == 1 ? .79f : .40f) + .16f * Sin(a + slope) - Sample() * .14f;
                    Rock(random, point, width, width * .91f, height * crown, yaw, 6, tone);
                }
            }
        }

        public void Rock(System.Random random, Vector3 origin, float rx, float rz, float h, float yaw, int count, float tone = 1, bool shelf = false)
        {
            float Range(float low, float high) => Lerp(low, high, (float)random.NextDouble());
            int first = vertices.Count;
            float c = Cos(yaw), s = Sin(yaw);
            float baseShade = tone * Range(.80f, 1);
            float slope = Range(-.35f, .35f) * (shelf ? .25f : 1);
            float column = shelf ? 1 : InverseLerp(.47f, 2.6f, h / rx);
            for (int i = 0; i < count; i++)
            {
                float a = (i + Range(-.21f, .21f)) * 2 * PI / count;
                float dx = Cos(a), dz = Sin(a);
                float radial = Range(.73f, 1.08f) / Pow(Pow(dx, 4) + Pow(dz, 4), .25f);
                float x = rx * dx * radial;
                float z = rz * dz * radial;
                float y = h * (1 + (slope * dx + Range(-.16f, .095f)) * (1 - .68f * column));
                Vector3 radialVector = new(c * x - s * z, 0, s * x + c * z);
                // Extend the downhill face into the hillside, including on the
                // far side of a steep fault where the centre height is too high.
                var root = origin + radialVector * 1.32f;
                root.y = Min(root.y - .13f - h * .46f, ground(root.x, root.z) - .18f);
                Add(root, baseShade * .59f, 0);
                // Talus spreads out at the foot. Vertical cooling joints leave
                // the taller columns with a broad, gently tilted crown.
                float ledge = Lerp(.38f, .63f, column);
                float taper = Lerp(.69f, .87f, column);
                Add(origin + radialVector * 1.035f + Vector3.up * y * ledge, baseShade * .78f, 0);
                Add(origin + radialVector * taper + Vector3.up * y * .83f, baseShade * .9f, 0);
                Add(origin + radialVector * (taper * Range(.51f + .28f * column, .93f)) + Vector3.up * y, baseShade, .11f);
            }
            int peak = vertices.Count;
            Add(origin + Vector3.up * h * Range(.98f, 1.12f - .09f * column), baseShade, .20f);
            for (int i = 0; i < count; i++)
            {
                int a = first + i * 4, b = first + ((i + 1) % count) * 4;
                // A wide basal edge may span an entire drainage cut.
                var left = vertices[a];
                var right = vertices[b];
                int spans = CeilToInt(4 * new Vector2(left.x - right.x, left.z - right.z).magnitude);
                for (int j = 1; j < spans; j++)
                {
                    var probe = Vector3.Lerp(left, right, (float)j / spans);
                    float protrusion = probe.y - ground(probe.x, probe.z) + .18f;
                    if (protrusion <= 0) continue;
                    left.y -= protrusion;
                    right.y -= protrusion;
                }
                vertices[a] = left;
                vertices[b] = right;
                for (int j = 0; j < 3; j++) Quad(a + j, a + j + 1, b + j + 1, b + j);
                indices.Add(a + 3); indices.Add(peak); indices.Add(b + 3);
            }
        }

        public void Fill(Mesh mesh, bool terrain = false)
        {
            mesh.Clear();
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetColors(weather);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            // Only the continuous shelf can carry soil. Talus, dykes and the
            // water mesh deliberately omit the habitat channel.
            if (!terrain) return;
            var normals = mesh.normals;
            var cover = new Vector4[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                var p = vertices[i];
                cover[i] = Habitat.Sample(p.x, p.z, p.y, normals[i]).Cover;
            }
            mesh.SetUVs(1, cover);
        }
    }
}
