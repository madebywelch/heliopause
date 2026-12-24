#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// The terrain is baked into scene-referenced assets. No runtime generation or physics cooking on Update.
public static class ShoreBuilder
{
    const string Root = "Assets/Heliopause/Shore/";
    const float DeckGround = -1.10f;
    const float SeaLevel = -1.65f;
    static readonly Vector2 Stair = new(4f, -3.32f);
    static readonly Vector2 Probe = new(15f, 9f);

    public static OpenOcean BuildOcean(Transform parent)
    {
        var water = new Geometry();
        // A fine grid at the hull falls off to a coarse horizon in every direction.
        float Distance(float t) => 21 * t + 475 * Pow(t, 5);
        water.Grid(256, 256, (u, v) => new Vector3(Distance(2 * u - 1), 0, Distance(2 * v - 1)), false);
        var ocean = water.Bake("Open ocean", parent, Surface("Breakers", false, true), false);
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

    public static void Build(Transform parent)
    {
        var coast = new GameObject("Basalt shelf").transform;
        coast.SetParent(parent, false);
        var stone = Surface("Basalt", true);
        var sea = Surface("Breakers", false);

        var shelf = new Geometry();
        shelf.Grid(264, 256, (u, v) =>
        {
            float x = u < .1f ? Lerp(-82, -33, u * 10) : Lerp(-33, 27, (u - .1f) / .9f);
            float q = v * 2 - 1;
            float z = 29 * q + 56 * Pow(Abs(q), 13) * Sign(q);
            return new Vector3(x, Ground(x, z), z);
        }, true);
        shelf.Bake("Tide pools", coast, stone, true);

        var formations = new Geometry();
        var ledges = new Geometry();
        var gravel = new Geometry();
        var random = new System.Random(6918);
        float Range(float low, float high) => Lerp(low, high, (float)random.NextDouble());
        // Low lava plates eroded into elongated, split blocks, with tidal channels in between.
        for (int i = 0; i < 870; i++)
        {
            float x = Range(-33, 24);
            float z = Range(-30, 30);
            float r = .13f + 1.85f * Pow(Range(0, 1), 4);
            if (Clearance(x, z) < r * 1.7f) continue;
            float h = r * Range(.11f, .41f);
            if (x > 0 && Abs(z) < 14) h *= .62f;
            var position = new Vector3(x, Ground(x, z) - .05f, z);
            var mesh = h > .15f ? ledges : gravel;
            mesh.Rock(random, position, r, r * Range(.48f, 1.18f), h, Range(-.65f, .28f), 10);
        }

        // Inland lava flows form continuous escarpments with broad plateaus.
        // Higher, more distant ridges taper away into the valley on the right.
        for (int band = 0; band < 3; band++)
        {
            int ridge = band;
            formations.Grid(462, 31, (u, v) => Cliff(u, v, ridge), false);
        }
        foreach (float side in new[] { -1f, 1f })
        {
            for (int i = 0; i < 120; i++)
            {
                float x = Range(-50, 52);
                float z = side * Range(41, 77);
                float r = Range(2, 10);
                float height = 2 + Range(3, 10) * InverseLerp(53, -32, x) * InverseLerp(25, 54, Abs(z));
                formations.Rock(random, new(x, -3, z), r, r * .82f, height, Range(-.5f, .1f), 14);
            }
        }
        // Small chips catch the wet rim light without adding bumps to the walking collider.
        for (int i = 0; i < 220; i++)
        {
            float centerX = Range(-20, 20);
            float centerZ = Range(-24, 24);
            for (int chip = 0; chip < 7; chip++)
            {
                float x = centerX + Range(-1, 1);
                float z = centerZ + Range(-.53f, .53f);
                if (Clearance(x, z) < .41f) continue;
                float r = Range(.045f, .23f);
                gravel.Rock(random, new(x, Ground(x, z) - .009f, z), r, r * .53f, r * .38f,
                    Range(-.75f, .75f), 6);
            }
        }
        // Detached columns below the inland cliff, isolated from the walking area.
        for (int i = 0; i < 48; i++)
        {
            float z = Range(-90, 90);
            float x = Range(-56, -39);
            float high = 5 + Noise(21, z, .042f) * 9;
            for (int j = 0; j < 6; j++)
            {
                float radius = Range(.55f, 2.55f);
                formations.Rock(random, new(x + Range(-3, 3), -2, z + Range(-4, 4)),
                    radius, radius * .79f, high * Range(.69f, 1.07f), Range(-.55f, .48f), 13);
            }
        }
        // The centre pinnacle is on the outbound heading. The starboard channel
        // stays open along x = 7, clear of the landing gear and instrument trail.
        ledges.Pinnacle(new(0, -1.70f, 22), 2.20f, 9.8f, 931);
        ledges.Pinnacle(new(-14, -1.58f, 19), 1.92f, 6.45f, 101);
        ledges.Pinnacle(new(-22, -1.24f, 27), 2.57f, 10.4f, 307);
        ledges.Bake("Lava benches", coast, stone, true);
        formations.Bake("Fractured basalt", coast, stone, true);
        gravel.Bake("Scree", coast, stone, false);

        var ocean = new Geometry();
        ocean.Grid(246, 312, (u, v) =>
        {
            float q = v * 2 - 1;
            return new Vector3(10 + 69 * u + 275 * Pow(u, 6), SeaLevel, 64 * q + 300 * Pow(Abs(q), 7) * Sign(q));
        }, false);
        ocean.Bake("Undertow", coast, sea, false);

        var barrier = new GameObject("Survey perimeter");
        barrier.transform.SetParent(coast, false);
        void Limit(Vector3 center, Vector3 size)
        {
            var wall = barrier.AddComponent<BoxCollider>();
            wall.center = center;
            wall.size = size;
        }
        Limit(new(-30.5f, 4, 0), new(1, 16, 52));
        Limit(new(18.5f, 4, 0), new(1, 16, 52));
        Limit(new(-6, 4, 25.5f), new(50, 16, 1));
        Limit(new(-6, 4, -25.5f), new(50, 16, 1));
    }

    static float Noise(float x, float z, float freq) => PerlinNoise(52.8f + x * freq, 33.17f + z * freq);

    static Vector3 Cliff(float u, float v, int ridge)
    {
        float z = (u - .5f) * 215;
        float level = Min(v * 1.12f, 1);
        float shelf = InverseLerp(.893f, 1f, v);
        float seed = 17.3f * ridge;
        float basin = SmoothStep(1, .38f, InverseLerp(-38 + seed, 27 + seed, z));
        float roll = Noise(3 + seed, z, .029f) * 5 + Noise(seed, z, .072f) * 2.7f;
        float ridgeHeight = (6 + ridge * 11) * basin + roll
            + Noise(seed, z, .26f) * 1.65f + Noise(seed, z, .77f) * .37f;
        float spurs = Noise(seed + 3, z, .016f) * Noise(seed - 5, z, .064f);
        ridgeHeight += (spurs - .25f) * (6 + 11 * ridge)
            + (Noise(seed, z, .49f) - .5f) * 2.1f;
        float y = Lerp(-3, ridgeHeight, level) - shelf * 3;
        float tilt = z * .075f + y + seed;
        float bed = Floor(tilt * .57f + Noise(seed, z, .083f)) * .52f;
        float ribs = Noise(tilt * .12f, z, .23f) * 2.3f + Noise(tilt * .65f, z, .67f) * .63f;
        float turn = (Noise(seed, z, .024f) - .5f) * 13 + Noise(seed, z, .072f) * 4;
        float x = -47 - ridge * 23 + turn + ribs - bed - shelf * 26;
        return new Vector3(Min(x, -32), y, z);
    }

    // Distance from the landing pad and the approach to the field probe.
    static float Clearance(float x, float z)
    {
        var offset = new Vector2(x, z) - Stair;
        var path = Probe - Stair;
        var nearest = path * Clamp01(Vector2.Dot(offset, path) / path.sqrMagnitude);
        float approach = (offset - nearest).magnitude - 1.32f;
        float pad = Max(Abs(x - .5f) - 4, Abs(z + .5f) - 7.5f);
        return Min(approach, pad);
    }

    static float Ground(float x, float z)
    {
        float relief = (Noise(x, z, .14f) - .48f) * .63f + (Noise(x, z, .45f) - .50f) * .18f
                       + (Noise(x, z, 1.4f) - .5f) * .068f;
        float inland = InverseLerp(-9, -42, x);
        float elevation = inland * inland * (3 + Noise(x, z, .08f) * 7);
        float depth = Max(0, x - 18) * (.19f + .23f * Noise(x, z, .30f));
        float weight = SmoothStep(0, 1, Clearance(x, z) * .56f);
        // Each foot lands on a different broad stone. Leave a level contact patch
        // around the pad and blend back to grade before the bottom stair.
        var foot = Heliopause.LandingGear.Feet[(z > 0 ? 0 : 2) + (x > 0 ? 1 : 0)];
        float padX = x - foot.x;
        float padZ = z - foot.z;
        float offset = z > 0 ? (x > 0 ? .057f : -.046f) : (x > 0 ? -.031f : .028f);
        float radius = Sqrt(padX * padX + padZ * padZ);
        float stone = SmoothStep(offset, 0, InverseLerp(1.05f, z > 0 ? 2.60f : 2.02f, radius));
        return DeckGround + stone + weight * (relief + elevation - depth);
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

    static Material Surface(string name, bool rock, bool afloat = false)
    {
        var material = MaterialAsset(afloat ? "Open ocean" : name, name);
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
        if (afloat) OpenOcean.Configure(material);
        if (rock) material.SetVector("_Porch", new Vector4(Stair.x - .76f, .32f, Stair.y, 0));
        material.SetTexture("_Squall", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Heliopause/Art/Squall.png"));
        if (rock) Map("_BaseMap", "seaside_rock_diff_2k", true);
        Map("_Micro", "seaside_rock_nor_gl_2k", false);
        Map("_Height", "rocks_ground_01_disp_1k", false);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    sealed class Geometry
    {
        readonly List<Vector3> vertices = new();
        readonly List<Color32> weather = new();
        readonly List<int> indices = new();

        void Add(Vector3 point, float shade, float wetness)
        {
            vertices.Add(point);
            weather.Add(new Color(shade, wetness, 0, 1));
        }

        void Quad(int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(c); indices.Add(d); indices.Add(a);
        }

        public void Grid(int nx, int nz, Func<float, float, Vector3> point, bool terrain)
        {
            for (int z = 0; z <= nz; z++)
                for (int x = 0; x <= nx; x++)
                {
                    var p = point((float)x / nx, (float)z / nz);
                    float puddle = terrain
                        ? .43f + (Noise(p.x, p.z, .42f) - .5f) * .80f + (DeckGround - p.y) * 1.15f
                        : 0;
                    Add(p, 1, puddle);
                    if (x == 0 || z == 0) continue;
                    int k = vertices.Count - 1;
                    Quad(k - nx - 2, k - 1, k, k - nx - 1);
                }
        }

        public void Pinnacle(Vector3 origin, float radius, float height, int seed)
        {
            // Split columnar basalt around a solid core. The same faces are used
            // for rendering, walking and hull contact, including the eroded crown.
            var random = new System.Random(seed);
            float Sample() => (float)random.NextDouble();
            Rock(random, origin, radius * .77f, radius * .68f, height, .33f, 18);
            for (int ring = 1; ring <= 2; ring++)
            {
                int count = 10 * ring;
                for (int i = 0; i < count; i++)
                {
                    float a = (i + Sample() * .52f) * 2 * PI / count;
                    float r = radius * (ring * .50f + .14f * Sample());
                    var point = origin + new Vector3(Cos(a) * r, 0, Sin(a) * r * .78f);
                    float width = radius * Lerp(.15f, .37f, Sample());
                    float crown = (ring == 1 ? .77f : .29f) + .12f * Sin(a) - Sample() * .15f;
                    Rock(random, point, width, width * .90f, height * crown, .34f, 8);
                }
            }
        }

        public void Rock(System.Random random, Vector3 origin, float rx, float rz, float h, float yaw, int count)
        {
            float Range(float low, float high) => Lerp(low, high, (float)random.NextDouble());
            int first = vertices.Count;
            float c = Cos(yaw), s = Sin(yaw);
            float baseShade = Range(.62f, 1);
            float slope = Range(-.22f, .22f);
            for (int i = 0; i < count; i++)
            {
                float a = (i + Range(-.21f, .21f)) * 2 * PI / count;
                float dx = Cos(a), dz = Sin(a);
                float radial = Range(.84f, 1.06f) / Pow(Pow(dx, 4) + Pow(dz, 4), .25f);
                float x = rx * dx * radial;
                float z = rz * dz * radial;
                float y = h * (1 + slope * dx + Range(-.095f, .095f));
                Vector3 radialVector = new(c * x - s * z, 0, s * x + c * z);
                Add(origin + radialVector * 1.12f - Vector3.up * (.13f + h * .65f), .14f, 0);
                Add(origin + radialVector + Vector3.up * y * .78f, baseShade * .59f, 0);
                Add(origin + radialVector * .96f + Vector3.up * y * .965f, baseShade * .82f, 0);
                Add(origin + radialVector * Range(.73f, .92f) + Vector3.up * y, baseShade, .11f);
            }
            int peak = vertices.Count;
            Add(origin + Vector3.up * h * Range(.98f, 1.12f), baseShade, .20f);
            for (int i = 0; i < count; i++)
            {
                int a = first + i * 4, b = first + ((i + 1) % count) * 4;
                for (int j = 0; j < 3; j++) Quad(a + j, a + j + 1, b + j + 1, b + j);
                indices.Add(a + 3); indices.Add(peak); indices.Add(b + 3);
            }
        }

        public GameObject Bake(string name, Transform parent, Material material, bool solid)
        {
            string path = Root + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetColors(weather);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            // Allow the ocean's vertex displacement to cross the original flat bounding plane.
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(0, 4, 0));
            mesh.bounds = bounds;
            using (var asset = new SerializedObject(mesh))
            {
                asset.FindProperty("m_PreBakeTriangleCollisionMesh").boolValue = solid;
                asset.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (solid) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }
    }
}
#endif
